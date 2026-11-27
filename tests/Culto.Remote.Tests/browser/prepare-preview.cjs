// Browser interaction against the shipped page; projection commands stay in this mock.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { chromium, webkit } = require(process.env.CULTO_PLAYWRIGHT_MODULE || 'playwright');
const root = path.resolve(__dirname, '../../..');
const captures = path.join(root, '.tools/mobile-prepare');
fs.mkdirSync(captures, { recursive: true });
const png = fs.readFileSync(path.join(__dirname, 'fixtures/eleva-qr.png'));
const items = {
  bible: { id: '11111111-1111-1111-1111-111111111111', title: 'Juan 3:16', kind: 'Bible', body: 'Porque de tal manera amó Dios al mundo,\nque ha dado a su Hijo unigénito.' },
  hymns: { id: '22222222-2222-2222-2222-222222222222', title: '120 · Himno de prueba', kind: 'Text', body: 'Primera estrofa\nSegunda estrofa\nÚltima estrofa' },
  videos: { id: '33333333-3333-3333-3333-333333333333', title: 'Ofrenda de gratitud — video del culto', kind: 'Video' }
};
(async () => {
  for (const [name, engine] of [['Android', chromium], ['iPhone', webkit]]) {
    const browser = await engine.launch({ headless: true, ...(name === 'Android' ? { channel: 'chrome' } : {}) });
    try {
      const page = await browser.newPage({ viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true });
      page.setDefaultTimeout(5000);
      let state = { planName: 'Culto del domingo', hasOutput: true, liveCueId: 'live', liveKind: 'Text', liveTitle: 'Bienvenidos', liveBody: 'Bienvenidos', preparedTitle: 'Nada preparado', preparedCueId: null, order: [], scenes: [], buttons: [], volume: 60 };
      const commands = [], thumbnails = [], errors = [];
      let failPrepare = false, rejectProject = false, releasePrepare;
      page.on('pageerror', error => errors.push(error.message));
      await page.route('http://eleva.test/**', async route => {
        const url = new URL(route.request().url());
        if (url.pathname === '/') return route.fulfill({ contentType: 'text/html', body: fs.readFileSync(path.join(root, 'src/Culto.Remote/wwwroot/index.html')) });
        if (url.pathname.startsWith('/assets/')) {
          const file = path.basename(url.pathname);
          const asset = file.endsWith('.js') ? path.join(root, 'src/Culto.Remote/wwwroot', file) : path.join(root, 'src/Culto.Desktop/Assets/Fonts', file.includes('semibold') ? 'Lexend-SemiBold.ttf' : 'Lexend-Regular.ttf');
          return route.fulfill({ contentType: file.endsWith('.js') ? 'application/javascript' : 'font/ttf', body: fs.readFileSync(asset) });
        }
        if (url.pathname === '/api/state') return route.fulfill({ json: state });
        if (url.pathname === '/api/catalog') {
          const source = url.searchParams.get('source');
          return route.fulfill({ json: source === 'videos' ? [items.videos, { ...items.videos, id: '44444444-4444-4444-4444-444444444444', title: 'Video sin miniatura' }] : [items[source]] });
        }
        if (url.pathname.startsWith('/api/thumbnail/')) {
          thumbnails.push(url.pathname);
          return route.fulfill(url.pathname.endsWith(items.videos.id) ? { contentType: 'image/png', body: png } : { status: 404 });
        }
        if (url.pathname === '/api/command') {
          const command = route.request().postDataJSON(); commands.push(command);
          if (command.action === 'prepare') {
            if (failPrepare) return route.fulfill({ json: { success: false, message: 'El archivo no está disponible.' } });
            if (releasePrepare === true) await new Promise(resolve => { releasePrepare = resolve; });
            const item = Object.values(items).find(item => item.id === command.cueId);
            state = { ...state, preparedCueId: item.id, preparedTitle: item.title, preparedKind: item.kind, preparedBody: item.body, preparedReference: item.kind === 'Bible' ? item.title : null };
          }
          if (command.action === 'project') {
            if (rejectProject) return route.fulfill({ json: { success: false, message: 'Lo preparado cambió en la PC.' } });
            state = { ...state, liveCueId: state.preparedCueId, liveTitle: state.preparedTitle, liveKind: state.preparedKind, liveBody: state.preparedBody };
          }
          return route.fulfill({ json: { success: true, message: command.action === 'prepare' ? 'Contenido preparado.' : 'Proyectado.' } });
        }
        return route.fulfill({ status: 404 });
      });
      await page.goto('http://eleva.test/');
      await page.waitForFunction(() => connected);
      await page.locator('#tab-search').click();
      await page.locator('#catalog-query').fill('Juan 3:16');
      await page.waitForSelector('#catalog-results button');
      assert.equal(await page.locator('#catalog-results button').first().textContent(), 'Preparar', 'Search results must prepare before projecting');
      await page.locator('#catalog-results button').first().click();
      await page.waitForFunction(() => !pending && activeView === 'live');
      assert.equal(commands.at(-1).action, 'prepare');
      assert.equal(state.liveCueId, 'live', 'Preparing must keep the live output');
      assert.equal(await page.locator('#prepared-body').textContent(), items.bible.body);
      assert.equal(await page.locator('#prepared-panel').evaluate(el => el === document.activeElement), true, 'Focus follows the confirmed preview');
      assert.equal(await page.locator('#prepared-project').isEnabled(), true);
      await page.screenshot({ path: path.join(captures, name + '-bible.png'), fullPage: true });
      rejectProject = true;
      await page.locator('#prepared-project').click();
      await page.waitForFunction(() => !pending);
      assert.equal(commands.at(-1).cueId, items.bible.id, 'Projection must identify the reviewed content');
      assert.equal(state.liveCueId, 'live');
      assert.match(await page.locator('#notice').textContent(), /cambió/);
      rejectProject = false;
      await page.locator('#prepared-project').click();
      await page.waitForFunction(() => !pending);
      assert.equal(state.liveCueId, items.bible.id);

      await page.locator('#tab-search').click();
      await page.locator('#source-hymns').click();
      await page.waitForSelector('#catalog-results button');
      failPrepare = true;
      await page.locator('#catalog-results button').first().click();
      await page.waitForFunction(() => !pending);
      assert.equal(await page.evaluate(() => activeView), 'search', 'Failed preparation must not navigate or replace the preview');
      assert.equal(state.preparedCueId, items.bible.id);
      failPrepare = false; releasePrepare = true;
      await page.locator('#catalog-results button').first().click();
      await page.waitForFunction(() => pending);
      await page.locator('#tab-order').click();
      while (typeof releasePrepare !== 'function') await page.waitForTimeout(20);
      releasePrepare(); releasePrepare = null;
      await page.waitForFunction(() => !pending);
      assert.equal(await page.evaluate(() => activeView), 'order', 'A late confirmation must not steal the selected tab');
      await page.locator('#tab-live').click();
      assert.equal(await page.locator('#prepared-body').textContent(), items.hymns.body);

      await page.locator('#tab-search').click();
      await page.locator('#source-videos').click();
      await page.waitForSelector('#catalog-results .media-thumbnail img');
      await page.waitForFunction(() => document.querySelector('#catalog-results .media-thumbnail img').naturalWidth > 0);
      await page.waitForFunction(() => document.querySelectorAll('#catalog-results .media-thumbnail img')[1].hidden);
      assert.ok(thumbnails.every(url => /^\/api\/thumbnail\/[0-9a-f-]+$/.test(url)));
      for (const width of [320, 390, 540]) {
        await page.setViewportSize({ width, height: 844 });
        assert.equal(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), true, 'No horizontal scrolling at ' + width);
      }
      await page.setViewportSize({ width: 390, height: 844 });
      await page.screenshot({ path: path.join(captures, name + '-videos.png'), fullPage: true });
      await page.locator('#catalog-results button').first().click();
      await page.waitForFunction(() => !pending && activeView === 'live');
      assert.equal(await page.locator('#prepared-body').isVisible(), false);
      await page.waitForFunction(() => document.querySelector('#prepared-media img').naturalWidth > 0);
      assert.equal(state.liveCueId, items.bible.id, 'Preparing a video must not start playback');
      const requested = thumbnails.length;
      await page.evaluate(() => refresh(true));
      assert.equal(thumbnails.length, requested, 'Polling must not recreate the same thumbnail');
      state = { ...state, preparedMediaKey: 'changed-media-same-id' };
      await page.evaluate(() => refresh(true));
      await page.waitForFunction(() => document.querySelector('#prepared-media img').src.includes('changed-media-same-id'));
      assert.equal(thumbnails.length, requested + 1, 'Changing media under the same cue ID must refresh the thumbnail');
      await page.screenshot({ path: path.join(captures, name + '-prepared-video.png'), fullPage: true });
      state = { ...state, preparedKind: 'Note', preparedBody: 'PRIVATE NOTE', preparedReference: 'PRIVATE REF' };
      await page.evaluate(() => refresh(true));
      assert.equal(await page.locator('#prepared-body').textContent(), '');
      assert.equal(await page.locator('#prepared-media').isVisible(), false);
      assert.equal(await page.locator('#prepared-project').isEnabled(), false);
      assert.deepEqual(errors, []);
      console.log(name + ': preparation, preview, explicit projection, thumbnails, failure and tab-race checks passed');
    } finally { await browser.close(); }
  }
})().catch(error => { console.error(error); process.exitCode = 1; });
