// Development only: requires Edge, Windows certificate tools and Playwright.
// Publish artifacts/pwa-stage4 before running. No production data is used.
const path = require('path');
process.chdir(path.resolve(__dirname, '..'));
const { chromium } = require(process.env.C4K_PLAYWRIGHT_MODULE || path.resolve('artifacts/browser-probe/node_modules/playwright'));
const { spawn, execFileSync } = require('child_process');
const fs = require('fs');
(async () => {
  const directory = path.resolve('artifacts/mobile-test-' + Date.now());
  fs.mkdirSync(directory, { recursive: true });
  const qbit = require('http').createServer((request, response) => {
    if (request.url === '/api/v2/app/version') response.end('v5.3.0');
    else if (request.url === '/api/v2/torrents/info') { response.setHeader('Content-Type', 'application/json'); response.end('[]'); }
    else { response.statusCode = 404; response.end(); }
  });
  await new Promise(resolve => qbit.listen(0, '127.0.0.1', resolve));
  fs.writeFileSync(path.join(directory, 'automation.json'), JSON.stringify({ Enabled: false, QbitUrl: 'http://127.0.0.1:' + qbit.address().port, Username: 'fixture', PasswordProtected: '', Provider: 'https://invalid.example/manifest.json', NewDirectory: path.join(directory, 'incomplete') }));
  let processHandle, browser;
  let checks = 0;
  const check = (condition, description) => { if (!condition) throw Error(description); checks++; };
  const start = async () => {
    processHandle = spawn(path.resolve('artifacts/pwa-stage4/C4K.App.exe'), [], {
      env: { ...process.env, C4K_DATA_DIR: directory, C4K_MEDIA_ROOT: directory, C4K_ADDON_PORT: '49164', C4K_ADMIN_PORT: '49165', C4K_PUBLIC_URL: 'http://127.0.0.1:49164' },
      windowsHide: true, stdio: ['ignore', fs.openSync(path.join(directory, 'stdout.txt'), 'a'), fs.openSync(path.join(directory, 'stderr.txt'), 'a')]
    });
    for (let i = 0; i < 80; i++) {
      if (processHandle.exitCode !== null) throw Error('Host failed: ' + fs.readFileSync(path.join(directory, 'stderr.txt'), 'utf8'));
      try { if ((await fetch('http://127.0.0.1:49164/health/live')).ok) return; } catch {}
      await new Promise(resolve => setTimeout(resolve, 100));
    }
    throw Error('Host start timeout');
  };
  const stop = () => new Promise(resolve => { processHandle.once('exit', resolve); processHandle.kill(); });
  try {
    execFileSync('powershell', ['-NoProfile', '-File', 'scripts/Enable-MobileAccess.ps1', '-Address', '127.0.0.1', '-Port', '49166', '-DataDirectory', directory, '-TrustCurrentUser'], { windowsHide: true, stdio: 'pipe' });
    await start();
    browser = await chromium.launch({ channel: 'msedge', headless: true });
    const context = await browser.newContext({ viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true });
    const local = 'http://127.0.0.1:49165', remote = 'https://127.0.0.1:49166';
    // Node's request stack does not use the Windows root store. Trust exactly
    // the fixture CA; certificate chain and hostname validation stay enabled.
    const rootDer = fs.readFileSync(path.join(directory, 'certificates/C4K-Mobile-Root-CA.crt'));
    const rootPem = '-----BEGIN CERTIFICATE-----\n' + rootDer.toString('base64').match(/.{1,64}/g).join('\n') + '\n-----END CERTIFICATE-----\n';
    const send = async (url, options = {}) => {
      const cookies = (await context.cookies(url)).map(cookie => cookie.name + '=' + cookie.value).join('; ');
      return new Promise((resolve, reject) => {
        const body = options.data === undefined ? undefined : JSON.stringify(options.data);
        const transport = require(url.startsWith('https:') ? 'https' : 'http');
        const req = transport.request(url, { method: options.method || 'GET', ca: rootPem,
          checkServerIdentity: (_, certificate) => require('tls').checkServerIdentity(new URL(url).hostname, certificate),
          headers: { ...options.headers, ...(cookies ? { Cookie: cookies } : {}), ...(body ? { 'Content-Type': 'application/json', 'Content-Length': Buffer.byteLength(body) } : {}) }
        }, response => {
          const chunks = []; response.on('data', chunk => chunks.push(chunk));
          response.on('end', () => resolve({ status: () => response.statusCode, headers: () => response.headers, json: async () => JSON.parse(Buffer.concat(chunks).toString('utf8')) }));
        });
        req.on('error', reject); if (body) req.write(body); req.end();
      });
    };
    const request = { get: (url, options) => send(url, options), post: (url, options) => send(url, { ...options, method: 'POST' }), fetch: send };
    const headers = { 'X-C4K-Admin': '1' };
    const localRequest = async (method, route, data) => request.fetch(local + '/admin/api/' + route, { method, headers, data });
    check((await request.get(remote + '/admin/api/status', { headers })).status() === 401, 'TLS API requires session beyond constant header');
    check((await request.get(remote + '/admin/', { headers: { Host: 'attacker.example:49166' } })).status() === 404, 'TLS Host restricted');
    check((await request.get('http://127.0.0.1:49164/admin/')).status() === 404, 'HTTP addon still rejects administration');
    check((await request.post(remote + '/admin/api/session/pair', { headers, data: { code: '00000000', name: 'fixture' } })).status() === 403, 'Pair requires exact Origin');
    const page = await context.newPage(); const errors = []; page.on('pageerror', error => errors.push(error.message));
    await page.goto(remote + '/admin/'); await page.waitForURL('**/admin/pair');
    check(await page.evaluate(() => isSecureContext), 'TLS trusted without bypass');
    const invite = await (await localRequest('POST', 'mobile/invite')).json();
    await page.locator('#code').fill(invite.code); await page.locator('#device-name').fill('Android fixture');
    await page.getByRole('button', { name: 'Conectar celular', exact: true }).click();
    await page.waitForURL('**/admin/'); await page.waitForSelector('.connection-banner[data-state=online]');
    await page.evaluate(() => navigator.serviceWorker.ready); await page.waitForFunction(() => navigator.serviceWorker.controller);
    const cookie = (await context.cookies()).find(cookie => cookie.name === '__Host-C4K-Mobile');
    check(cookie && cookie.secure && cookie.httpOnly && cookie.sameSite === 'Strict', 'Session cookie protections');
    check(!fs.readFileSync(path.join(directory, 'mobile-sessions.json'), 'utf8').includes(cookie.value), 'Cookie token not stored in plaintext');
    const session = await (await request.get(remote + '/admin/api/session', { headers })).json();
    const csrfHeaders = { ...headers, Origin: remote, 'X-C4K-CSRF': session.csrf };
    check((await request.post(remote + '/admin/api/session/pair', { headers: { ...headers, Origin: remote }, data: { code: invite.code, name: 'replay' } })).status() === 400, 'Invite replay rejected');
    check((await request.post(remote + '/admin/api/network', { headers: { ...headers, Origin: remote }, data: { publicUrl: 'http://127.0.0.1:49164' } })).status() === 403, 'Mutation requires CSRF');
    check((await request.post(remote + '/admin/api/network', { headers: { ...csrfHeaders, Origin: 'https://evil.example' }, data: { publicUrl: 'http://127.0.0.1:49164' } })).status() === 403, 'Mutation rejects foreign Origin');
    fs.writeFileSync(path.join(directory, 'sample.mp4'), Buffer.alloc(256));
    check((await request.post(remote + '/admin/api/media', { headers: csrfHeaders, data: { type: 'movie', metaId: 'c4k:mobile-test', videoId: 'c4k:mobile-test', title: 'Mobile fixture', fileName: 'sample.mp4' } })).status() === 200, 'Authenticated CSRF-protected mutation works');
    const registered = (await (await request.get(remote + '/admin/api/status', { headers })).json()).media[0];
    check((await request.fetch(remote + '/admin/api/media/' + registered.id, { method: 'DELETE', headers: csrfHeaders })).status() === 200 && !fs.existsSync(path.join(directory, 'sample.mp4')), 'Authenticated physical fixture deletion works');
    check((await request.get(remote + '/admin/api/mobile', { headers })).status() === 403, 'Device management only from PC');
    check((await request.get(remote + '/admin/api/status', { headers: { ...headers, Origin: 'https://evil.example' } })).status() === 403, 'Cross-origin read rejected');
    check(!(await request.get(remote + '/admin/api/status', { headers })).headers()['access-control-allow-origin'], 'No administrative CORS wildcard');
    check((await request.get('http://127.0.0.1:49164/mobile-ca.crt')).headers()['content-type'] === 'application/x-x509-ca-cert', 'Only public root is downloadable');
    await stop(); await start();
    check((await request.get(remote + '/admin/api/status', { headers })).status() === 200, 'Mobile session survives server restart');
    const deviceState = await (await localRequest('GET', 'mobile')).json();
    check(deviceState.devices.length === 1 && deviceState.devices[0].name === 'Android fixture', 'PC lists paired device');
    await localRequest('DELETE', 'mobile/devices/' + deviceState.devices[0].id);
    check((await request.get(remote + '/admin/api/status', { headers })).status() === 401, 'PC revocation immediately denies API');
    await page.reload(); await page.waitForURL('**/admin/pair');
    check(await page.locator('#code').isVisible(), 'Revoked PWA returns to pairing and clears previous document');
    const secondInvite = await (await localRequest('POST', 'mobile/invite')).json();
    await page.locator('#code').fill(secondInvite.code); await page.getByRole('button', { name: 'Conectar celular', exact: true }).click();
    await page.waitForURL('**/admin/'); await page.waitForSelector('.connection-banner[data-state=online]');
    await page.getByRole('button', { name: 'Sair deste celular', exact: true }).click(); await page.waitForURL('**/admin/pair');
    check(!(await context.cookies()).some(cookie => cookie.name === '__Host-C4K-Mobile'), 'Logout removes cookie');
    check((await (await localRequest('GET', 'mobile')).json()).devices.length === 0, 'Logout revokes server session');
    const cachedUrls = await page.evaluate(async () => (await Promise.all((await caches.keys()).map(async name => (await (await caches.open(name)).keys()).map(request => new URL(request.url).pathname)))).flat());
    check(cachedUrls.length === 9 && !cachedUrls.some(url => url.includes('/api/') || url.includes('/pair')), 'Only static shell cached, no sessions or pairing');
    check(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), 'Pairing mobile viewport has no overflow');
    check(!errors.length, 'No JS/CSP execution errors: ' + errors.join(';'));
    await page.screenshot({ path: path.join(directory, 'pair-mobile.png'), fullPage: true });
    await page.goto(local + '/admin/#settings');
    await page.getByRole('button', { name: 'Gerar código para celular', exact: true }).waitFor();
    check(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), 'PC setup instructions and fingerprint wrap at mobile width');
    check(!errors.length, 'Local setup UI has no JS errors');
    console.log('PASS: ' + checks + ' mobile HTTPS/session/browser checks; normal certificate validation. Fixtures: ' + directory);
  } finally {
    if (browser) await browser.close();
    if (processHandle && processHandle.exitCode === null) await stop();
    await new Promise(resolve => qbit.close(resolve));
    const tls = fs.existsSync(path.join(directory, 'mobile-tls.json')) ? JSON.parse(fs.readFileSync(path.join(directory, 'mobile-tls.json'), 'utf8')) : {};
    for (const thumb of [tls.CertificateThumbprint, tls.RootThumbprint].filter(Boolean)) {
      if (!/^[A-F0-9]{40}$/.test(thumb)) throw Error('Invalid fixture certificate ID');
      for (const store of ['My', 'Root']) {
        try { execFileSync('certutil', ['-user', '-delstore', store, thumb], { windowsHide: true, stdio: 'pipe' }); }
        catch { /* A leaf certificate is never added to the Root store. */ }
      }
    }
  }
})().catch(error => { console.error(error); process.exitCode = 1; });
