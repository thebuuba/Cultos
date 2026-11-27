// Runs the shipped page against intercepted requests; never connects to a user's console.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { chromium } = require(process.env.CULTO_PLAYWRIGHT_MODULE || 'playwright');
const root = path.resolve(__dirname, '../../..');
const folder = path.join(root, '.tools/mobile-contextual');
const commands = [], errors = [];
const state = {
  planName: 'Culto del sábado', liveTitle: 'Bienvenida', preparedTitle: 'Juan 3:16', preparedKind: 'Bible',
  liveKind: 'Text', liveBody: 'Bienvenidos a la casa del Señor', liveReference: '',
  liveCueId: 'welcome', preparedCueId: 'reading', hasOutput: true, hasExternalOutput: false,
  isBlackout: false, isBackground: false, isPaused: false, canPause: false,
  volume: 70, position: 0, duration: 0, visualTitle: 'Bienvenida', audioTitle: 'Sin audio', canReturnToMedia: false,
  order: [{ id: 'welcome', title: 'Bienvenida', kind: 'Text', announcer: 'María Pérez' },
    { id: 'reading', title: 'Juan 3:16', kind: 'Bible' }, { id: 'video', title: 'Somos un pueblo', kind: 'Video' }],
  buttons: [{ id: 'custom', label: 'Lectura', color: '#A78BFA', action: 'cue', cueId: 'reading' }],
  scenes: [{ id: 'logo', label: 'Logo', kind: 'logo', available: true, active: false },
    { id: 'blackout', label: 'Negro', kind: 'blackout', available: true, active: false },
    { id: 'video', label: 'Video', kind: 'video', available: true, active: false, detail: 'Somos un pueblo' },
    { id: 'youtube', label: 'YouTube', kind: 'youtube', available: false, active: false }]
};
let stopped = false;
(async () => {
  const browser = await chromium.launch({ headless: true, channel: 'chrome' });
  try {
    const page = await browser.newPage({ viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true });
    page.setDefaultTimeout(6000);
    page.on('pageerror', error => errors.push(error.message));
    await page.route('http://culto.test/**', async route => {
      const url = new URL(route.request().url());
      if (url.pathname === '/') return route.fulfill({ contentType: 'text/html', body: fs.readFileSync(path.join(root, 'src/Culto.Remote/wwwroot/index.html')) });
      if (/^\/assets\/(jsQR|qr-scanner)\.js$/.test(url.pathname)) return route.fulfill({ contentType: 'application/javascript', body: fs.readFileSync(path.join(root, 'src/Culto.Remote/wwwroot', path.basename(url.pathname))) });
      if (url.pathname.startsWith('/assets/lexend-')) return route.fulfill({ contentType: 'font/ttf', body: fs.readFileSync(path.join(root, 'src/Culto.Desktop/Assets/Fonts', url.pathname.includes('semibold') ? 'Lexend-SemiBold.ttf' : 'Lexend-Regular.ttf')) });
      assert.equal(route.request().headers().authorization, undefined, 'IP access must not acquire a bearer token');
      if (stopped) return route.fulfill({ status: 503 });
      if (url.pathname === '/api/state') return route.fulfill({ json: state });
      if (url.pathname.startsWith('/api/thumbnail/')) return route.fulfill({ contentType: 'image/png', body: Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aD1sAAAAASUVORK5CYII=', 'base64') });
      if (url.pathname === '/api/catalog') return route.fulfill({ json: [{ id: 'library-audio', title: 'Alabanza', kind: 'Audio' }] });
      if (url.pathname === '/api/command') {
        const command = route.request().postDataJSON(); commands.push(command);
        if (command.action === 'prepare') {
          assert.equal(command.cueId, 'library-audio'); assert.equal(command.preserveOther, undefined);
          Object.assign(state, { preparedCueId: 'library-audio', preparedKind: 'Audio', preparedTitle: 'Alabanza' });
        }
        return route.fulfill({ json: { success: true, message: 'Confirmado' } });
      }
      return route.fulfill({ status: 404 });
    });
    await page.goto('http://culto.test/');
    await page.waitForFunction(() => document.getElementById('connection').textContent === 'Conectado');
    assert.equal(await page.locator('#view-live').count(), 1, 'Focused live view is missing');
    const refresh = async patch => {
      Object.assign(state, patch);
      await page.evaluate(async () => { if (polling) await polling; await refresh(true); });
    };
    const show = async name => {
      const before = commands.length;
      await page.locator('#tab-' + name).click();
      for (const view of ['live', 'order', 'search', 'scenes']) {
        assert.equal(await page.locator('#view-' + view).isVisible(), view === name, 'Wrong active view: ' + view);
        assert.equal(await page.locator('#tab-' + view).getAttribute('aria-selected'), String(view === name));
      }
      assert.equal(commands.length, before, 'Navigation must never send a projection command');
    };
    assert.equal(await page.locator('#view-live').isVisible(), true);
    for (const view of ['order', 'search', 'scenes']) assert.equal(await page.locator('#view-' + view).isVisible(), false);
    assert.equal(await page.locator('#playback-panel').isVisible(), false, 'Static text has no useful transport');
    assert.equal(await page.locator('#prepared-preserve').isVisible(), false, 'No audio exists to preserve behind the prepared reading');
    assert.equal(await page.locator('#sequence-previous').isDisabled(), true);
    assert.equal(await page.locator('#sequence-next').isEnabled(), true);
    await show('order');
    await page.locator('#tab-order').focus();
    await refresh({ planName: 'Culto actualizado desde la PC' });
    assert.equal(await page.locator('#view-order').isVisible(), true, 'Polling resets navigation');
    assert.equal(await page.locator('#tab-order').evaluate(el => document.activeElement === el), true, 'Polling steals keyboard focus');
    assert.equal(await page.locator('#plan-name').textContent(), state.planName);
    await show('live');

    // Audio/video may be prepared before playback; volume remains available without transport.
    for (const preparedKind of ['Video', 'Audio']) {
      await refresh({ hasOutput: false, preparedKind });
      assert.equal(await page.locator('#volume').isVisible(), true, 'Prepared media needs a volume control before projection');
      assert.equal(await page.locator('#transport-controls').isVisible(), false);
      assert.equal(await page.locator('#prepared-preserve').isVisible(), false, 'Nothing on screen can be preserved without output');
    }
    await refresh({ hasOutput: true, preparedKind: 'Bible' });

    // Secondary actions must match the actual image/audio channels; search results prepare first.
    await show('scenes');
    const preserveLogo = page.locator('#scenes .preserve-action[data-scene-id="logo"]');
    const preserveVideo = page.locator('#scenes .preserve-action[data-scene-id="video"]');
    assert.equal(await preserveLogo.isVisible(), false, 'A static screen has no audio for a logo to preserve');
    assert.equal(await preserveVideo.isVisible(), true, 'A video can supply audio behind the existing static screen');
    await show('order');
    assert.equal(await page.locator('#order [data-preserve-kind="video"]').isVisible(), true);
    assert.equal(await page.locator('#order [data-preserve-kind="bible"]').isVisible(), false);
    await show('search');
    await page.locator('#source-videos').click();
    const catalogPrepare = page.locator('#catalog-results [data-action="prepare"]');
    await catalogPrepare.waitFor();
    assert.equal(await page.locator('#catalog-results .preserve-action').count(), 0);
    assert.equal(await page.locator('#catalog-results [data-action="library"]').count(), 0, 'Search must not project directly');
    await refresh({ hasOutput: false });
    assert.equal(await catalogPrepare.isEnabled(), true, 'Preparation is available before any output exists');
    await catalogPrepare.click();
    await page.waitForFunction(() => !pending && !document.getElementById('view-live').hidden);
    assert.equal(commands.at(-1).action, 'prepare'); assert.equal(commands.at(-1).preserveOther, undefined);
    assert.equal(state.hasOutput, false, 'Preparation must not activate the output');
    assert.equal(await page.locator('#prepared-title').textContent(), 'Alabanza');
    await page.locator('#prepared-project').click();
    await page.waitForFunction(() => !pending);
    assert.equal(commands.at(-1).action, 'project'); assert.equal(commands.at(-1).cueId, 'library-audio');
    await refresh({ preparedKind: 'Bible', preparedCueId: 'reading', preparedTitle: 'Juan 3:16' });
    await refresh({ hasOutput: true, liveKind: 'Video', canPause: true, duration: 120 });
    await show('scenes');
    assert.equal(await preserveLogo.isVisible(), true, 'A running video supplies audio that a logo can preserve');
    assert.equal(await preserveVideo.isVisible(), false);
    await show('order');
    assert.equal(await page.locator('#order [data-preserve-kind="video"]').isVisible(), false);
    assert.equal(await page.locator('#order [data-preserve-kind="bible"]').isVisible(), true);
    await show('live');
    assert.equal(await page.locator('#prepared-preserve').isVisible(), true);
    await refresh({ liveKind: 'WindowCapture', canPause: false, duration: 0 });
    assert.equal(await page.locator('#prepared-preserve').isVisible(), false, 'YouTube audio cannot be preserved as local media');
    await show('scenes');
    assert.equal(await preserveLogo.isVisible(), false);
    assert.equal(await preserveVideo.isVisible(), false);
    await refresh({ liveKind: 'Text' });
    await show('live');

    // Private PC notes must not leak their title or become remotely projectable.
    await refresh({ preparedKind: 'Note', preparedTitle: 'Información pastoral confidencial', preparedCueId: 'private-note' });
    assert.equal(await page.locator('#prepared-project').isDisabled(), true);
    assert.doesNotMatch(await page.locator('#prepared-panel').textContent(), /Información pastoral confidencial/);
    assert.match(await page.locator('#prepared-hint').textContent(), /nota/i);
    await refresh({ preparedKind: 'Bible', preparedTitle: 'Juan 3:16', preparedCueId: 'reading' });
    assert.equal(await page.locator('#prepared-project').isEnabled(), true);

    // Order boundaries and content navigation use the same established commands.
    await refresh({ liveCueId: 'video', liveKind: 'Text' });
    assert.equal(await page.locator('#sequence-previous').isEnabled(), true);
    assert.equal(await page.locator('#sequence-next').isDisabled(), true);
    const originalOrder = state.order;
    await refresh({ order: [{ id: 'welcome', title: 'Bienvenida', kind: 'Text' }, { id: 'clock', title: 'Reloj', kind: 'Text' },
      { id: 'reading', title: 'Juan 3:16', kind: 'Bible' }], liveCueId: 'welcome', navigationCueId: 'clock' });
    assert.equal(await page.locator('#sequence-previous').isEnabled(), true, 'An overlay can advance the PC cursor while the projected cue stays unchanged');
    assert.match(await page.locator('#sequence-hint').textContent(), /Juan 3:16/);
    assert.equal(await page.locator('#order .cue[data-cue-id="welcome"]').getAttribute('aria-current'), 'true');
    assert.notEqual(await page.locator('#order .cue[data-cue-id="clock"]').getAttribute('aria-current'), 'true', 'The navigation cursor must not claim to be the live projection');
    await refresh({ liveCueId: 'outside-plan' });
    assert.equal(await page.locator('#sequence-controls').isVisible(), true, 'The PC cursor remains navigable when the live content is outside the order');
    await refresh({ order: originalOrder, navigationCueId: null });
    await refresh({ liveCueId: 'library-reading', liveKind: 'Bible' });
    assert.equal(await page.locator('#sequence-previous').isEnabled(), true);
    assert.equal(await page.locator('#sequence-next').isEnabled(), true);
    await page.locator('#sequence-next').click();
    await page.waitForFunction(() => !pending);
    assert.equal(commands.at(-1).action, 'next');
    await page.locator('#sequence-previous').click();
    await page.waitForFunction(() => !pending);
    assert.equal(commands.at(-1).action, 'previous');
    await page.waitForFunction(() => document.getElementById('notice').hidden, null, { timeout: 4500 });
    await refresh({});
    assert.equal(await page.locator('#notice').isVisible(), false, 'Polling must not restart or restore successful confirmations');
    await refresh({ programTitlePage: 0 });
    assert.equal(await page.locator('#program-title-controls').isVisible(), true);
    assert.equal(await page.locator('#program-title-next').isEnabled(), true);
    assert.equal(await page.locator('#sequence-controls').isVisible(), false, 'Program title navigation takes precedence');
    await refresh({ programTitlePage: null, isBlackout: true });
    assert.equal(await page.locator('#sequence-controls').isVisible(), false);
    await refresh({ isBlackout: false, isBackground: true });
    assert.equal(await page.locator('#sequence-controls').isVisible(), false);

    await refresh({ isBackground: false, liveKind: 'Video', liveTitle: 'Somos un pueblo', liveCueId: 'video', duration: 180, position: 42, canPause: true });
    assert.equal(await page.locator('#playback-panel').isVisible(), true);
    assert.equal(await page.locator('#transport-controls').isVisible(), true);
    assert.equal(await page.locator('#position-field').isVisible(), true);
    await page.locator('#pause').click();
    await page.waitForFunction(() => !pending);
    assert.equal(commands.at(-1).action, 'pause');
    await page.locator('[data-action="restart"]').first().click();
    await page.waitForFunction(() => !pending);
    assert.equal(commands.at(-1).action, 'restart');
    await page.locator('#position').evaluate(slider => { slider.value = 250; slider.dispatchEvent(new Event('change', { bubbles: true })); });
    await page.waitForFunction(() => !pending);
    assert.equal(commands.at(-1).action, 'seek'); assert.equal(commands.at(-1).value, 0.25);
    fs.mkdirSync(folder, { recursive: true });
    await page.waitForFunction(() => document.getElementById('notice').hidden, null, { timeout: 4500 });
    await page.screenshot({ path: path.join(folder, 'live-video-390.png'), fullPage: true });

    await refresh({ liveKind: 'WindowCapture', liveTitle: 'YouTube', duration: 0, position: 0, canPause: false });
    assert.equal(await page.locator('#youtube-hint').isVisible(), true);
    assert.equal(await page.locator('#transport-controls').isVisible(), false);
    assert.equal(await page.locator('#position-field').isVisible(), false);
    assert.equal(await page.locator('#pause').isDisabled(), true);
    await page.screenshot({ path: path.join(folder, 'live-youtube-390.png'), fullPage: true });
    await refresh({ duration: 180, canPause: true, canReturnToMedia: true, audioTitle: 'Pista en segundo plano' });
    assert.equal(await page.locator('#transport-controls').isVisible(), true, 'Background media must remain controllable behind YouTube');
    assert.equal(await page.locator('#return-media').isVisible(), true);
    assert.equal(await page.locator('#pause').isEnabled(), true);
    assert.equal(await page.locator('#pause').textContent(), 'Pausar', 'Background audio stays controllable even while YouTube is visible');
    await refresh({ hasOutput: false, canPause: false, duration: 0, canReturnToMedia: false });
    assert.equal(await page.locator('#transport-controls').isVisible(), false);
    assert.equal(await page.locator('#return-media').isVisible(), false);
    assert.equal(await page.locator('#sequence-controls').isVisible(), false);

    await refresh({ hasOutput: true, liveKind: 'Text', liveTitle: 'Bienvenida', liveCueId: 'welcome', visualTitle: 'Bienvenida', audioTitle: 'Sin audio' });
    for (const width of [320, 390, 540, 1024]) {
      await page.setViewportSize({ width, height: 844 });
      for (const view of ['live', 'order', 'search', 'scenes']) {
        await show(view);
        if (view === 'search') {
          await page.locator('#source-videos').click();
          await page.locator('#catalog-results button').first().waitFor();
        }
        const geometry = await page.evaluate(view => {
          window.scrollTo(0, document.documentElement.scrollHeight);
          const tabs = [...document.querySelectorAll('[role="tab"]')].map(el => { const r = el.getBoundingClientRect(); return { width: r.width, height: r.height, top: r.top, bottom: r.bottom }; });
          const controls = [...document.querySelectorAll('#view-' + view + ' button,#view-' + view + ' input,#view-' + view + ' select')].filter(el => el.getClientRects().length);
          const last = controls.at(-1)?.getBoundingClientRect();
          return { overflow: document.documentElement.scrollWidth > innerWidth, tabs, lastBottom: last?.bottom, viewport: innerHeight };
        }, view);
        assert.equal(geometry.overflow, false, `Horizontal overflow: ${view} at ${width}`);
        assert.equal(geometry.tabs.length, 4);
        for (const tab of geometry.tabs) { assert.ok(tab.width >= 44 && tab.height >= 44, `Small navigation target at ${width}`); assert.ok(tab.top >= 0 && tab.bottom <= geometry.viewport + 1, `Navigation outside viewport at ${width}`); }
        const navTop = Math.min(...geometry.tabs.map(tab => tab.top));
        if (navTop > geometry.viewport / 2 && geometry.lastBottom !== undefined)
          assert.ok(geometry.lastBottom <= navTop, `Navigation covers the last ${view} control at ${width}`);
        await page.evaluate(() => window.scrollTo(0, 0));
        await page.screenshot({ path: path.join(folder, `${view}-${width}.png`), fullPage: true });
      }
    }
    await page.setViewportSize({ width: 390, height: 844 });
    await show('live');
    stopped = true;
    await page.evaluate(() => refresh());
    assert.equal(await page.locator('#connection').textContent(), 'Sin conexión');
    assert.equal(await page.locator('#connection-tools').isVisible(), true, 'Reconnect and QR controls remain available offline');
    assert.equal(await page.locator('#notice').isVisible(), false, 'Generic disconnection must not duplicate the connection panel in a floating notice');
    assert.equal(await page.locator('#blackout').isDisabled(), true);
    const beforeOfflineNavigation = commands.length;
    await show('order'); await show('live');
    assert.equal(commands.length, beforeOfflineNavigation);
    await page.screenshot({ path: path.join(folder, 'live-offline-390.png'), fullPage: true });
    stopped = false; await page.evaluate(() => refresh());
    assert.equal(await page.locator('#blackout').isEnabled(), true);
    assert.equal(await page.locator('#connection-tools').isVisible(), false);
    assert.deepEqual(errors, []);
    console.log('PASS contextual mobile: navigation/focus, private notes, contextual preserve actions, prepared volume, expiring confirmations, sequence/media/YouTube controls, offline access and responsive screenshots at 320/390/540/1024px');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
