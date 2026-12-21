// Clicks through the shop page in a real browser and checks what the player would see. Run after building the preview:
//   node preview/check.mjs <dw_bootstrap.js> [folder for screenshots]
// Needs Playwright with Chromium.
import { createRequire } from 'node:module';
import { spawn } from 'node:child_process';
const { chromium } = createRequire(import.meta.url)('playwright');
const [boot, shots] = process.argv.slice(2);
const dll = new URL('bin/Release/net10.0/DeadworksManaged.Tests.dll', import.meta.url).pathname;
let failed = 0, port = 8300;
const servers = [];
const browser = await chromium.launch();
const sleep = ms => new Promise(r => setTimeout(r, ms));
const id = x => `[data-id="${x}"]`;

async function scene(name, query, act) {
  const url = `http://localhost:${++port}`;
  const server = spawn('dotnet', [dll, boot, port], { stdio: ['ignore', 'pipe', 'pipe'] });
  servers.push(server);
  let log = '';
  server.stdout.on('data', d => log += d); server.stderr.on('data', d => log += d);
  for (let i = 0; i < 100 && !log.includes('Preview on'); i++) await sleep(100);
  const page = await browser.newPage({ viewport: { width: 1920, height: 1080 } });
  const checks = [];
  const s = {
    page,
    state: async () => (await fetch(url + '/state')).json(),
    set: q => fetch(`${url}/do?${q}`),
    ok: (what, good, detail = '') => { checks.push(`  ${good ? 'PASS' : 'FAIL'}  ${what}${good ? '' : ' - ' + detail}`); if (!good) failed++; },
    until: async (what, test, ms = 9000) => { // waits for something to become true
      const end = Date.now() + ms;
      while (Date.now() < end) { if (await test().catch(() => false)) return s.ok(what, true); await sleep(60); }
      s.ok(what, false, JSON.stringify(await s.state()));
    },
    text: x => page.locator(id(x)).innerText(),
    click: async x => { const b = await (typeof x === 'string' ? page.locator(id(x)) : x).boundingBox(); await page.mouse.click(b.x + b.width / 2, b.y + b.height / 2); },
    result: () => page.locator('[data-id^="res"]').last().innerText(),
    // the name on the card in the middle of the reel, read off the screen
    middle: () => page.evaluate(() => {
      const f = document.querySelector('[data-id="frame"]').getBoundingClientRect(), x = f.x + f.width / 2;
      const cards = [...document.querySelector('[data-id^="strip"]').children].map(c => ({ off: Math.abs(c.getBoundingClientRect().x + c.getBoundingClientRect().width / 2 - x), name: [...c.querySelectorAll('span')].at(-1).textContent }));
      return cards.sort((a, b) => a.off - b.off)[0];
    }),
    shot: n => shots && page.screenshot({ path: `${shots}/${n}.png` }),
  };
  try {
    await page.goto(`${url}/?${query}`);
    await s.until('the page opens', () => page.evaluate(() => +getComputedStyle(document.querySelector('[data-id="stage"]')).opacity === 1));
    await act(s);
    const bad = await page.evaluate(() => Panorama.problems.filter(p => !p.startsWith('a caption was lost')));
    s.ok('nothing the game would refuse', bad.length === 0, bad.join('; '));
    // Text must stay inside the slip, the button and the cards.
    const spills = await page.evaluate(() => [...document.querySelectorAll('[data-id^="res"] span, [data-id="spin"] span, [data-id^="pool"] span')].filter(e => {
      const box = e.closest('[data-id^="res"],[data-id="spin"],[data-id^="pool"]').getBoundingClientRect(), t = e.getBoundingClientRect();
      return t.width && (t.left < box.left - 12 || t.right > box.right + 12 || t.bottom > box.bottom + 14 || t.top < box.top - 14);
    }).map(e => e.textContent));
    s.ok('no text spills out', spills.length === 0, spills.join('; '));
  } catch (e) { s.ok('ran to the end', false, e.message.split('\n')[0]); }
  if (log.includes('xception')) s.ok('server side had no errors', false, log);
  const lost = await page.evaluate(() => Panorama.dropped).catch(() => '?');
  await page.close(); server.kill();
  console.log(`${name}  (messages lost: ${lost})\n${checks.join('\n')}`);
}

const spins = async (s, price, souls) => {
  await s.click('spin');
  await s.until('the button says it is spinning', async () => (await s.text('spinT')) === 'SPINNING...');
  await s.until('the item arrives', async () => (await s.state()).given.length > 0);
  const st = await s.state();
  await s.until('the slip names the item', async () => (await s.result()).includes(st.last.toUpperCase()), 2500);
  const mid = await s.middle();
  s.ok('the reel stopped on that item, centred', mid.name === st.last && mid.off < 1.5, JSON.stringify(mid) + st.last);
  s.ok('paid exactly the price', st.souls === souls - price, st.souls);
};

await Promise.all([
  scene('Spin and browse', 'souls=20000', async s => {
    await spins(s, 800, 20000);
    await s.click('tab2'); await s.click('price4');
    await s.until('switching draw shows Spirit tier 4', async () => (await s.page.locator('[data-id^="pool"]').last().innerText()).includes('16 ITEMS'));
    await s.until('the price on the button follows', async () => (await s.text('costT')) === '6,400');
    await s.until('old pieces are gone', async () => await s.page.locator('[data-id="pools"] > *').count() === 1 && await s.page.locator('[data-id="results"] > *').count() === 1 && await s.page.locator('[data-id="reels"] > *').count() === 1);
    await s.shot('draw');
    await s.click('fast'); await s.until('fast reel turns on', async () => (await s.text('fastT')).endsWith('ON'));
    const at = Date.now();
    await s.click('spin');
    await s.until('a fast spin lands', async () => (await s.state()).phase !== 'Spinning' && (await s.result()).includes('YOU GOT') && (await s.state()).souls === 12800);
    s.ok('in under 3 seconds', Date.now() - at < 3000, Date.now() - at);
  }),
  scene('Spinning, then Corrupted', 'item=Refresher&corrupt=1&souls=6400', async s => {
    setTimeout(() => s.shot('spinning'), 1500);
    await spins(s, 6400, 6400);
    await s.until('the Corrupted stamp shows', async () => (await s.result()).includes('CORRUPTED') && await s.page.evaluate(() => +getComputedStyle(document.querySelector('[data-id^="stamp"]')).opacity === 1), 3000);
    await s.until('now too poor', async () => (await s.text('spinT')) === 'NOT ENOUGH SOULS');
    await sleep(400); await s.shot('corrupted');
  }),
  scene('Imbue', 'item=Echo Shard', async s => {
    await s.click('spin');
    await s.until('asks for an ability', async () => (await s.result()).includes('Pick the ability'));
    await sleep(500); await s.shot('imbue');
    await s.click(s.page.locator('[data-id^="ab"]').nth(1));
    await s.until('uses the one clicked', async () => (await s.state()).given[0]?.Ability === 1);
    await s.until('says so', async () => (await s.result()).includes('IMBUED INTO NAPALM'));
  }),
  scene('Full slots and scrap', 'own=9', async s => {
    s.ok('says the slots are full', (await s.text('spinT')) === 'ITEM SLOTS FULL', await s.text('spinT'));
    await s.click('scrapMode');
    await s.until('lists the items', async () => await s.page.locator('[data-id^="cell"]').count() === 9);
    const cell = s.page.locator('[data-id^="cell"]').first();
    await s.click(cell); await sleep(500);
    s.ok('one click keeps it', (await s.state()).items.length === 9);
    await s.shot('scrap');
    await s.click(cell);
    await s.until('the second click scraps it', async () => (await s.state()).items.length === 8);
    await s.until('and spinning works again', async () => (await s.text('spinT')) === 'SPIN');
  }),
  scene('Refund', 'item=Arctic Blast&souls=6400', async s => {
    await s.set('refuse=1'); await s.click('spin');
    await s.until('says the souls are back', async () => (await s.result()).includes('SOULS RETURNED'));
    s.ok('and they are', (await s.state()).souls === 6400);
    await s.shot('refund');
  }),
  scene('Close, reopen, lost screen', 'souls=5000', async s => {
    await s.click('spin'); await sleep(900); await s.click('close');
    await s.until('closing hands the item over', async () => (await s.state()).given.length === 1);
    await s.until('the page goes away', async () => await s.page.locator(id('stage')).count() === 0);
    await s.set('open=1');
    await s.until('it opens again', () => s.page.evaluate(() => +getComputedStyle(document.querySelector('[data-id="stage"]')).opacity === 1));
    await s.click('spin'); await sleep(1200); await s.set('resync=1');
    await s.until('a screen lost mid-spin comes back', async () => await s.page.locator(id('stage')).count() === 1);
    await s.until('and the spin still pays out', async () => (await s.state()).given.length === 2);
    await sleep(1500);
    s.ok('once', (await s.state()).given.length === 2 && (await s.state()).souls === 3400);
    await s.set('shop=0');
    await s.until('leaving the shop closes it', async () => await s.page.locator(id('stage')).count() === 0);
  }),
]);
await browser.close();
servers.forEach(p => p.kill());
console.log(failed ? `\n${failed} FAILED` : '\nAll passed');
process.exit(failed ? 1 : 0);
