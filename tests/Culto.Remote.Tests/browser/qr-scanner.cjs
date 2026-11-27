// The shipped page decodes real QR PNGs after its source host becomes unavailable.
// Fixtures were generated with qrcode 1.5.4, ECC M (URLs below are independent expectations).
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const http = require('node:http');
const { chromium, webkit } = require(process.env.CULTO_PLAYWRIGHT_MODULE || 'playwright');
const root = path.resolve(__dirname, '../../..');
const wwwroot = path.join(root, 'src/Culto.Remote/wwwroot');
const hostSource = fs.readFileSync(path.join(root, 'src/Culto.Remote/RemoteHost.cs'), 'utf8');
const csp = hostSource.match(/Headers\["Content-Security-Policy"\] = "([^"]+)"/)[1];
const captures = path.join(root, '.tools/mobile-qr');
fs.mkdirSync(captures, { recursive: true });
let stopped = false, assetRequests = 0;
const server = http.createServer((req, res) => {
  if (req.url.startsWith('/assets/')) assetRequests++;
  res.setHeader('Content-Security-Policy', csp);
  if (stopped) { res.writeHead(503); res.end(); return; }
  if (req.url === '/') {
    res.setHeader('Content-Type', 'text/html; charset=utf-8');
    res.end(fs.readFileSync(path.join(wwwroot, 'index.html')));
    return;
  }
  if (req.url === '/api/state') {
    res.setHeader('Content-Type', 'application/json');
    res.end(JSON.stringify({ planName: 'Culto', liveTitle: 'Bienvenida', preparedTitle: 'Lectura',
      hasOutput: true, volume: 60, position: 0, duration: 0, buttons: [], order: [], scenes: [] }));
    return;
  }
  const font = /^\/assets\/lexend-(regular|semibold)\.ttf$/.exec(req.url)?.[1];
  if (font) {
    res.setHeader('Content-Type', 'font/ttf');
    res.end(fs.readFileSync(path.join(root, 'src/Culto.Desktop/Assets/Fonts', font === 'regular' ? 'Lexend-Regular.ttf' : 'Lexend-SemiBold.ttf')));
    return;
  }
  const asset = /^\/assets\/(jsQR\.js|qr-scanner\.js)$/.exec(req.url)?.[1];
  if (asset && fs.existsSync(path.join(wwwroot, asset))) {
    res.setHeader('Content-Type', 'text/javascript; charset=utf-8');
    res.end(fs.readFileSync(path.join(wwwroot, asset))); return;
  }
  res.writeHead(404); res.end();
});
const fixtures = name => path.join(__dirname, 'fixtures', name);
(async () => {
  await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
  const base = 'http://127.0.0.1:' + server.address().port;
  try {
    for (const [name, engine, options] of [
      ['Android / Chromium', chromium, { channel: 'chrome' }], ['iPhone / WebKit', webkit, {}]
    ].filter(([name]) => !process.env.CULTO_TEST_CHROMIUM_ONLY || name.includes('Chromium'))) {
      const browser = await engine.launch({ headless: true, ...options });
      const context = await browser.newContext({ isMobile: true, hasTouch: true, viewport: { width: 390, height: 844 } });
      try {
        const page = await context.newPage(), errors = [];
        page.on('pageerror', error => errors.push(error.message));
        stopped = false;
        await page.goto(base);
        await page.waitForFunction(() => document.getElementById('connection').textContent === 'Conectado');
        await page.evaluate(() => document.fonts.ready);
        assert.equal(await page.locator('#connection-tools').isVisible(), false, 'QR reconnect controls stay hidden while connected');
        assert.equal(await page.evaluate(() => typeof window.ElevaQrScanner?.attach), 'function', 'The local QR reader must load under the production CSP');
        assert.equal(await page.evaluate(() => typeof window.jsQR), 'function', 'The offline decoder must load before disconnecting');
        stopped = true;
        await context.setOffline(true);
        await page.evaluate(() => refresh());
        await page.waitForFunction(() => document.getElementById('connection').textContent === 'Sin conexión');
        assert.equal(await page.locator('#scanQr').isVisible(), true);
        assert.equal(await page.locator('#scanQr svg').count(), 1, 'The disconnected page offers a visible QR icon');
        assert.equal(await page.locator('#qrPhoto').getAttribute('capture'), 'environment');
        await page.screenshot({ path: path.join(captures, name.split(' / ')[0] + '-disconnected.png'), fullPage: true });
        const beforeScan = assetRequests;

        const chooser = page.waitForEvent('filechooser');
        await page.locator('#scanQr').click();
        await (await chooser).setFiles([]);
        assert.equal(await page.locator('#scanQr').isEnabled(), true, 'Canceling camera capture must leave a usable retry');

        await page.locator('#qrPhoto').setInputFiles({ name: 'bad.png', mimeType: 'image/png', buffer: Buffer.from('not an image') });
        await page.waitForFunction(() => !document.getElementById('scanQr').disabled && !document.getElementById('qrStatus').hidden);
        assert.equal(page.url(), base + '/');
        const blankPng = await page.evaluate(() => {
          const canvas = document.createElement('canvas'); canvas.width = canvas.height = 80;
          const context = canvas.getContext('2d'); context.fillStyle = 'white'; context.fillRect(0, 0, 80, 80);
          return canvas.toDataURL('image/png').split(',')[1];
        });
        await page.locator('#qrPhoto').setInputFiles({ name: 'blank.png', mimeType: 'image/png', buffer: Buffer.from(blankPng, 'base64') });
        await page.waitForFunction(() => /No se encontró/.test(document.getElementById('qrStatus').textContent));
        await page.screenshot({ path: path.join(captures, name.split(' / ')[0] + '-qr-feedback.png'), fullPage: true });
        for (const fixture of ['external-qr.png', 'script-qr.png', 'credentials-qr.png', 'path-qr.png', 'query-qr.png']) {
          await page.locator('#qrPhoto').setInputFiles(fixtures(fixture));
          await page.waitForFunction(() => /CultoPro/.test(document.getElementById('qrStatus').textContent));
          assert.equal(page.url(), base + '/', fixture + ' must not navigate away');
          assert.equal(await page.locator('#scanQr').isEnabled(), true);
        }

        await context.route('http://192.168.23.45:18765/', route => route.fulfill({ contentType: 'text/html', body: '<title>Vinculado</title>' }));
        await page.locator('#qrPhoto').setInputFiles(fixtures('eleva-qr.png'));
        await page.waitForURL('http://192.168.23.45:18765/');
        assert.equal(assetRequests, beforeScan, 'Decoding must not fetch assets after disconnect');
        console.log('PASS ' + name + ': shipped disconnected page, native chooser, rejected QR links and real local decode without network');

        await context.setOffline(false);
        stopped = false; await page.goto(base);
        await page.waitForFunction(() => document.getElementById('connection').textContent === 'Conectado');
        stopped = true; await context.setOffline(true); await page.evaluate(() => refresh());
        await context.route('https://10.0.0.50:19443/', route => route.fulfill({ contentType: 'text/html', body: '<title>Vinculado</title>' }));
        await page.locator('#qrPhoto').setInputFiles(fixtures('eleva-token-qr.png'));
        await page.waitForURL('https://10.0.0.50:19443/#token=' + 'A'.repeat(64));
        assert.equal(errors.length, 0, errors.join('\n'));
        console.log('PASS ' + name + ': decoded HTTPS, changed address/port and token are preserved');
      } finally { await context.close(); await browser.close(); }
    }
  } finally { server.closeAllConnections(); await new Promise(resolve => server.close(resolve)); }
})().catch(error => { console.error(error); process.exitCode = 1; });
