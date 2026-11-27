// Real browser inputs against the shipped page; no requests reach the user's console.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { chromium, webkit } = require(process.env.CULTO_PLAYWRIGHT_MODULE || 'playwright');
const root = path.resolve(__dirname, '../../..');
const pageFile = path.join(root, 'src/Culto.Remote/wwwroot/index.html');
const captures = path.join(root, '.tools/mobile-search');
fs.mkdirSync(captures, { recursive: true });
(async () => {
  for (const [name, engine] of [['Android', chromium], ['iPhone', webkit]]) {
    const browser = await engine.launch({ headless: true, ...(name === 'Android' ? { channel: 'chrome' } : {}) });
    try {
      const page = await browser.newPage({ viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true });
      page.setDefaultTimeout(5000);
      const queries = [], commands = [], errors = [];
      const state = { planName: 'Culto', hasOutput: false, order: [], scenes: [], buttons: [], volume: 60 };
      const catalog = new Map();
      let online = true, releaseOld, releaseTimeout;
      page.on('pageerror', error => errors.push(error.message));
      await page.route('http://eleva.test/**', async route => {
        const url = new URL(route.request().url());
        if (url.pathname === '/') return route.fulfill({ contentType: 'text/html', body: fs.readFileSync(pageFile) });
        if (url.pathname.startsWith('/assets/')) {
          const filename = path.basename(url.pathname);
          if (filename.endsWith('.js')) {
            const script = path.join(root, 'src/Culto.Remote/wwwroot', filename);
            return route.fulfill({ contentType: 'application/javascript', body: fs.readFileSync(script) });
          }
          return route.fulfill({ contentType: 'font/ttf', body: fs.readFileSync(path.join(root, 'src/Culto.Desktop/Assets/Fonts', filename.includes('semibold') ? 'Lexend-SemiBold.ttf' : 'Lexend-Regular.ttf')) });
        }
        if (!online) return route.fulfill({ status: 503 });
        if (url.pathname === '/api/state') return route.fulfill({ json: state });
        if (url.pathname.startsWith('/api/thumbnail/')) return route.fulfill({ contentType: 'image/png', body: Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aD1sAAAAASUVORK5CYII=', 'base64') });
        if (url.pathname === '/api/command') {
          const command = route.request().postDataJSON(); commands.push(command);
          assert.equal(command.action, 'prepare'); assert.equal(command.preserveOther, undefined);
          const item = catalog.get(command.cueId); assert.ok(item, 'Preparation must reference a returned catalog ID');
          Object.assign(state, { preparedCueId: item.id, preparedTitle: item.title, preparedKind: item.kind,
            preparedBody: item.body || '', preparedReference: item.kind === 'Bible' ? item.title : '' });
          return route.fulfill({ json: { success: true } });
        }
        if (url.pathname === '/api/catalog') {
          const q = url.searchParams.get('q'), source = url.searchParams.get('source'); queries.push({ q, source });
          if (q === 'viejo') await new Promise(resolve => { releaseOld = resolve; });
          if (q === 'timeout') await new Promise(resolve => { releaseTimeout = resolve; });
          const item = { id: source + '-' + q, title: q || source, kind: source === 'bible' ? 'Bible' : source === 'videos' ? 'Video' : 'Text', body: source === 'bible' ? 'Texto del pasaje' : null };
          catalog.set(item.id, item);
          return route.fulfill({ json: [item] }).catch(() => {});
        }
        return route.fulfill({ status: 404 });
      });
      await page.goto('http://eleva.test/');
      await page.waitForFunction(() => connected);
      await page.locator('#tab-search').click();
      assert.equal(await page.locator('[data-catalog-source]').count(), 3, 'Sources must be directly selectable');
      assert.equal(await page.locator('#catalog-source select').count(), 0);
      await page.locator('#source-hymns').click();
      await page.waitForFunction(() => document.getElementById('catalog-results').textContent.includes('hymns'));
      const beforeTyping = queries.length;
      await page.locator('#catalog-query').pressSequentially('120', { delay: 40 });
      assert.equal(queries.length, beforeTyping, 'Typing should be debounced');
      await page.waitForFunction(() => document.getElementById('catalog-results').textContent.includes('120'));
      assert.deepEqual(queries.at(-1), { source: 'hymns', q: '120' });
      assert.equal(queries.length, beforeTyping + 1);
      assert.equal(commands.length, 0, 'Search must never project automatically');

      await page.locator('#source-bible').click();
      await page.locator('#catalog-query').fill('Juan');
      await page.locator('#bible-chapter').fill('3');
      await page.locator('#bible-chapter').press('Enter');
      assert.equal(await page.locator('#bible-verse').evaluate(el => el === document.activeElement), true);
      await page.locator('#bible-verse').fill('16');
      await page.waitForFunction(() => document.getElementById('catalog-results').textContent.includes('Juan 3:16'));
      assert.deepEqual(queries.at(-1), { source: 'bible', q: 'Juan 3:16' });
      for (const id of ['bible-chapter', 'bible-verse']) {
        assert.equal(await page.locator('#' + id).getAttribute('inputmode'), 'numeric');
        assert.equal(await page.locator('#' + id).getAttribute('type'), 'text');
      }
      assert.equal(await page.locator('#bible-verse').evaluate(el => el === document.activeElement), true, 'Results must not dismiss the numeric keyboard');
      await page.screenshot({ path: path.join(captures, name + '-bible.png'), fullPage: true });
      await page.locator('#catalog-query').fill('Salmos 23:1');
      await page.waitForFunction(() => document.getElementById('catalog-results').textContent.includes('Salmos 23:1'));
      assert.deepEqual(queries.at(-1), { source: 'bible', q: 'Salmos 23:1' }, 'A new full reference must not reuse previous chapter/verse fields');
      assert.equal(await page.locator('#bible-chapter').inputValue(), '');
      assert.equal(await page.locator('#bible-verse').inputValue(), '');
      await page.locator('#catalog-query').fill('de tal manera');
      await page.waitForFunction(() => document.getElementById('catalog-results').textContent.includes('de tal manera'));
      assert.deepEqual(queries.at(-1), { source: 'bible', q: 'de tal manera' });

      await page.locator('#source-videos').click();
      await page.locator('#catalog-query').fill('viejo');
      await page.waitForFunction(() => document.getElementById('catalog-status').textContent === 'Buscando…');
      while (!releaseOld) await page.waitForTimeout(25);
      await page.locator('#catalog-query').fill('nuevo');
      releaseOld();
      assert.doesNotMatch(await page.locator('#catalog-results').textContent(), /viejo/);
      await page.waitForFunction(() => document.getElementById('catalog-results').textContent.includes('nuevo'));
      assert.deepEqual(queries.at(-1), { source: 'videos', q: 'nuevo' });
      const liveBeforePrepare = await page.locator('#live-title').textContent();
      await page.locator('#catalog-results [data-action="prepare"]').click();
      await page.waitForFunction(() => !pending && !document.getElementById('view-live').hidden);
      assert.equal(commands.length, 1); assert.equal(commands[0].action, 'prepare'); assert.equal(commands[0].cueId, 'videos-nuevo');
      assert.equal(commands[0].preserveOther, undefined);
      assert.equal(await page.locator('#prepared-title').textContent(), 'nuevo');
      assert.equal(await page.locator('#live-title').textContent(), liveBeforePrepare, 'Preparation must not claim an active projection');
      assert.equal(state.hasOutput, false);
      await page.locator('#tab-search').click();

      // Switching sources invalidates work even while its debounce is pending.
      await page.locator('#catalog-query').fill('cancelar');
      await page.locator('#source-hymns').click();
      await page.waitForFunction(() => document.getElementById('catalog-results').textContent.includes('120'));
      assert.equal(queries.some(item => item.q === 'cancelar'), false);
      assert.equal(await page.locator('#catalog-query').inputValue(), '120');
      await page.locator('#catalog-query').fill('timeout');
      await page.waitForFunction(() => document.getElementById('catalog-status').textContent === 'No se pudo buscar', null, { timeout: 7000 });
      assert.equal(await page.locator('#connection').textContent(), 'Conectado', 'Catalog timeout must not disconnect the working console');
      releaseTimeout();
      await page.locator('#catalog-query').fill('120');
      await page.waitForFunction(() => document.getElementById('catalog-results').textContent.includes('120'));
      for (const width of [320, 390, 540]) {
        await page.setViewportSize({ width, height: 844 });
        assert.equal(await page.evaluate(() => document.documentElement.scrollWidth > innerWidth), false);
        for (const source of ['bible', 'videos', 'hymns']) {
          const rect = await page.locator('#source-' + source).boundingBox();
          assert.ok(rect.width >= 44 && rect.height >= 44);
        }
      }
      await page.screenshot({ path: path.join(captures, name + '-hymns.png'), fullPage: true });
      online = false; await page.evaluate(() => refresh());
      assert.equal(await page.locator('#connection-tools').isVisible(), true);
      assert.equal(await page.locator('#scanQr').isEnabled(), true);
      assert.equal(await page.locator('#qrPhoto').getAttribute('capture'), 'environment');
      await page.locator('#catalog-query').fill('sin red');
      const offlineCount = queries.length; await page.waitForTimeout(400);
      assert.equal(queries.length, offlineCount);
      online = true; await page.locator('#retry').click();
      await page.waitForFunction(() => connected);
      assert.equal(await page.locator('#connection-tools').isVisible(), false);
      await page.waitForFunction(() => document.getElementById('catalog-results').textContent.includes('sin red'));
      assert.equal(commands.length, 1, 'Reconnect must not project or repeat commands');
      assert.deepEqual(errors, []);
      console.log('PASS ' + name + ': live search, source buttons, numeric Bible fields, stale responses, reconnect and touch layout');
    } finally { await browser.close(); }
  }
})().catch(error => { console.error(error); process.exitCode = 1; });
