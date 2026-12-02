// Embed check (issue #843): the review widget at /embed/review, framed by pages of another origin, in Chromium.
// A sample page (samples/embed/index.html) is served from two local ports. The first is listed in Embed:AllowedOrigins
// (the app is started with Embed__AllowedOrigins__0=http://localhost:5101): its iframe must show the form, and the form
// must work, which proves the live connection runs inside a frame of another site. The second is not listed: Chromium must
// refuse to show the widget there (frame-ancestors). The main site's own pages must be refused in a frame of the listed page too.
// The app is reached as 127.0.0.1 and the sample pages as localhost, so the frame is truly of another site, as a partner's is.
//   cd tools/a11y && BASE_URL=http://localhost:5038 node embed-check.mjs
import { chromium } from 'playwright';
import { createServer } from 'node:http';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { dirname, join } from 'node:path';

const base = (process.env.BASE_URL ?? 'http://localhost:5038').replace(/\/$/, '');
const appUrl = base.replace('//localhost', '//127.0.0.1');
const listedPort = Number.parseInt(process.env.EMBED_LISTED_PORT ?? '5101', 10);
const unlistedPort = Number.parseInt(process.env.EMBED_UNLISTED_PORT ?? '5102', 10);
const samplePath = join(dirname(fileURLToPath(import.meta.url)), '..', '..', 'samples', 'embed', 'index.html');
const sample = readFileSync(samplePath, 'utf8');
// The widget's address in the sample, as the page names it; its origin is swapped for the app under test below.
const shipped = /<iframe[^>]*\ssrc="([^"]+)"/.exec(sample)?.[1] ?? '';
if (new URL(shipped, 'https://invalid.example').pathname !== '/embed/review') throw new Error('the sample page no longer frames /embed/review');

// The sample page as shipped, with its address pointed at the app under test; /main.html frames a page of the app that no site may frame.
const pages = {
  '/': sample.replaceAll(shipped, appUrl + '/embed/review'),
  '/main.html': sample.replaceAll(shipped, appUrl + '/review'),
};
const serve = port => new Promise(resolve => {
  const server = createServer((request, response) => {
    const html = pages[request.url === '/index.html' ? '/' : request.url];
    response.writeHead(html ? 200 : 404, { 'content-type': 'text/html; charset=utf-8' });
    response.end(html ?? 'not found');
  });
  server.listen(port, 'localhost', () => resolve(server));
});

const servers = [await serve(listedPort), await serve(unlistedPort)];
const browser = await chromium.launch({ ...(process.env.CHROMIUM_PATH ? { executablePath: process.env.CHROMIUM_PATH } : {}),
  args: ['--test-third-party-cookie-phaseout'] });
const problems = [];
const wait = { timeout: 15000 };

// Opens a sample page and returns what the browser said about frames.
async function open(port, path = '/') {
  const context = await browser.newContext();
  const page = await context.newPage();
  const refused = [];
  page.on('console', message => { if (/frame-ancestors|X-Frame-Options/i.test(message.text())) refused.push(message.text()); });
  await page.goto(`http://localhost:${port}${path}`, { waitUntil: 'load' });
  return { page, context, refused };
}

async function step(name, run) {
  try { await run(); console.log(`ok   ${name}`); }
  catch (error) { problems.push(name); console.log(`FAIL ${name}: ${String(error.message ?? error).split('\n')[0]}`); }
}

await step('a listed site shows the widget form in its iframe', async () => {
  const { page, context, refused } = await open(listedPort);
  try {
    const widget = page.frameLocator('#review-widget');
    await widget.locator('#e-key').waitFor({ state: 'visible', ...wait });
    await widget.getByRole('heading', { name: 'Start a review' }).waitFor(wait);
    if (refused.length > 0) throw new Error('the browser refused the frame: ' + refused[0]);
    for (const id of ['#e-query', '#e-inclusion', '#e-objective', '#e-start']) await widget.locator(id).waitFor({ state: 'visible', ...wait });
    if ((await widget.locator('#e-key').getAttribute('type')) !== 'password') throw new Error('the key field is not a password field');
  } finally { await context.close(); }
});

await step('the form works inside the frame: an empty key is refused in words', async () => {
  const { page, context } = await open(listedPort);
  try {
    const widget = page.frameLocator('#review-widget');
    await widget.locator('#e-start').waitFor({ state: 'visible', ...wait });
    await widget.locator('#e-query').fill('agent loops');
    await widget.locator('#e-inclusion').fill('Agent architecture');
    // The live connection opens after the page; the click is repeated until the answer shows, as a visitor would.
    for (let i = 0; i < 20 && !(await widget.locator('#e-errors').isVisible()); i++) {
      await widget.locator('#e-start').click(wait);
      await page.waitForTimeout(500);
    }
    await widget.locator('#e-errors').getByText('own Mistral API key').first().waitFor({ state: 'visible', ...wait });
    if ((await widget.locator('#e-query').inputValue()) !== 'agent loops') throw new Error('what the visitor typed was lost');
  } finally { await context.close(); }
});

await step('a site that is not listed gets no widget; the browser blocks the frame (CSP)', async () => {
  const { page, context, refused } = await open(unlistedPort);
  try {
    await page.waitForTimeout(3000);
    const widget = page.frames().find(f => f !== page.mainFrame());
    const shown = widget ? await widget.locator('#e-key').count() : 0;
    if (shown > 0) throw new Error('the widget form was shown on a site that is not listed');
    if (!refused.some(text => /frame-ancestors/.test(text))) throw new Error('Chromium did not report a frame-ancestors refusal; it said: ' + JSON.stringify(refused));
  } finally { await context.close(); }
});

await step('no other page of the app can be framed, not even by a listed site', async () => {
  const { page, context, refused } = await open(listedPort, '/main.html');
  try {
    await page.waitForTimeout(3000);
    const inner = page.frames().find(f => f !== page.mainFrame());
    if (inner && (await inner.locator('main#main').count()) > 0) throw new Error('the New review page was shown in a frame');
    if (refused.length === 0) throw new Error('Chromium did not report a refusal for the New review page');
  } finally { await context.close(); }
});

await browser.close();
for (const server of servers) server.close();
if (problems.length > 0) { console.error(`\n${problems.length} embed check(s) failed.`); process.exit(1); }
console.log('\nThe widget is shown to the listed site and to no other.');
