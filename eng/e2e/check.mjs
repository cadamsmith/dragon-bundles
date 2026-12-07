// Browser checks for samples/Mvc5Site (IIS) and samples/CoreSite (Kestrel). See docs/testing.md.
//
//   node check.mjs '[{"name":"core","url":"http://localhost:5080/"}, ...]'
//   (or set E2E_TARGETS to the same JSON, which avoids shell quoting on Windows)
//
// For each target, in headless Chromium:
//   - the page is sent with X-Frame-Options: SAMEORIGIN;
//   - the page loads with no console errors and no failed or >= 400 responses (a rejected SRI hash is a console error
//     and a blocked resource);
//   - every bundle script ran (window.dragonReady) and the bundled CSS applied, including the image a rewritten url()
//     points at;
//   - every script bundle's source map resolves the way devtools resolves it: sourceMappingURL relative to the
//     script, each "sources" entry relative to the map, all 200.
//   - ~/bundles/dragon (a {version} token) ran its matched files and none of the near-misses next to them.
//   - paths listed in a target's "forbidden" (files under a SourceRoot no bundle needs) are 404s.
//   - ~/bundles/kept-urls (RebaseUrls = false) serves its url() exactly as written, the same bytes on every target.
// Then, across targets: every bundle named by a path ("~/...") is served at the same path (below each target's base),
// and ~/bundles/dragon ran the same files in the same order.
import { chromium } from 'playwright';

const targets = JSON.parse(process.argv[2] ?? process.env.E2E_TARGETS ?? '[]');
if (targets.length === 0) {
  console.error('usage: node check.mjs \'[{"name":"...","url":"http://host/base/"}]\'');
  process.exit(2);
}

const failures = [];
const fail = (target, message) => failures.push(`[${target.name}] ${message}`);
const bundlePaths = {};
const dragonVersions = {};
const keptCss = {};

const browser = await chromium.launch();
try {
  for (const target of targets) {
    const page = await browser.newPage();
    page.on('console', msg => { if (msg.type() === 'error') fail(target, `console error: ${msg.text()}`); });
    page.on('pageerror', err => fail(target, `page error: ${err.message}`));
    page.on('requestfailed', req => fail(target, `request failed: ${req.url()} (${req.failure()?.errorText})`));
    const images = [];
    page.on('response', res => {
      if (res.status() >= 400) fail(target, `HTTP ${res.status()}: ${res.url()}`);
      if (res.url().includes('dragon.svg')) images.push(res.status());
    });

    const response = await page.goto(target.url, { waitUntil: 'networkidle' });
    if (!response || response.status() !== 200) {
      fail(target, `page returned ${response?.status()}`);
      await page.close();
      continue;
    }

    // Clickjacking protection on the page (both samples send it).
    const frameOptions = response.headers()['x-frame-options'];
    if (frameOptions !== 'SAMEORIGIN') fail(target, `X-Frame-Options is ${JSON.stringify(frameOptions)}, expected SAMEORIGIN`);

    // Scripts ran (app.js sets this on DOMContentLoaded).
    const ready = await page.evaluate(() => window.dragonReady);
    if (ready !== 'hello, dragon') fail(target, `bundled scripts did not run (window.dragonReady = ${JSON.stringify(ready)})`);

    // {version} (#106): ~/bundles/dragon ran each dragon-x.y.z.js it matched, and none of the files next to them.
    const versions = await page.evaluate(() => ({ loaded: window.dragonVersions, wrong: window.dragonWrongFile }));
    if (!Array.isArray(versions.loaded) || versions.loaded.length === 0) fail(target, 'no dragon-{version}.js file ran');
    if (versions.wrong !== undefined) fail(target, `a file dragon-{version}.js must not match ran: ${versions.wrong}`);
    dragonVersions[target.name] = JSON.stringify(versions.loaded);

    // CSS applied: base.css sets body margin 0; layout.css gives h1 a background image via a rebased url().
    const style = await page.evaluate(() => ({
      margin: getComputedStyle(document.body).margin,
      background: getComputedStyle(document.querySelector('h1')).backgroundImage,
    }));
    if (style.margin !== '0px') fail(target, `base.css not applied (body margin ${style.margin})`);
    if (!style.background.includes('dragon.svg')) fail(target, `layout.css not applied (h1 background ${style.background})`);
    if (!images.includes(200)) fail(target, `the image layout.css points at was not loaded (statuses ${JSON.stringify(images)})`);

    // Bundle tags: every one carries integrity in production; record the path of each.
    const tags = await page.evaluate(() =>
      [...document.querySelectorAll('[data-bundle]')].map(el => ({
        name: el.getAttribute('data-bundle'),
        url: el.src || el.href,
        integrity: el.getAttribute('integrity'),
        script: el.tagName === 'SCRIPT',
      })));
    if (tags.length === 0) fail(target, 'no bundle tags on the page');
    const base = new URL(target.url).pathname.replace(/\/$/, '');
    bundlePaths[target.name] = {};
    for (const tag of tags) {
      if (!tag.integrity) fail(target, `${tag.name}: no integrity attribute`);
      const path = new URL(tag.url).pathname;
      if (!path.startsWith(base + '/')) fail(target, `${tag.name}: ${path} is not under the base ${base}/`);
      bundlePaths[target.name][tag.name] = path.slice(base.length);

      // Source maps, resolved as devtools resolves them.
      if (!tag.script) continue;
      const js = await (await page.request.get(tag.url)).text();
      const comment = js.match(/\/\/# sourceMappingURL=(\S+)\s*$/);
      if (!comment) { fail(target, `${tag.name}: no sourceMappingURL`); continue; }
      const mapUrl = new URL(comment[1], tag.url);
      const mapResponse = await page.request.get(mapUrl.href);
      if (mapResponse.status() !== 200) { fail(target, `${tag.name}: map ${mapUrl.pathname} returned ${mapResponse.status()}`); continue; }
      const map = await mapResponse.json();
      if (!Array.isArray(map.sources) || map.sources.length === 0) fail(target, `${tag.name}: map has no sources`);
      for (const source of map.sources ?? []) {
        const sourceUrl = new URL(source, mapUrl);
        const status = (await page.request.get(sourceUrl.href)).status();
        if (status !== 200) fail(target, `${tag.name}: map source ${sourceUrl.pathname} returned ${status}`);
      }
    }

    // RebaseUrls = false (#123): ~/bundles/kept-urls (not on the page) serves layout.css's url() exactly as written.
    // Rebased, it would read url(../Content/img/dragon.svg).
    const keptResponse = await page.request.get(new URL('bundles/kept-urls', target.url).href);
    keptCss[target.name] = await keptResponse.text();
    if (keptResponse.status() !== 200) fail(target, `~/bundles/kept-urls returned ${keptResponse.status()}`);
    else if (!keptCss[target.name].includes('url(../img/dragon.svg)')) {
      fail(target, `~/bundles/kept-urls: url() was rewritten (${keptCss[target.name].slice(0, 200)})`);
    }

    // A target reading bundle sources from outside wwwroot (SourceRoot, #122) serves only the folders the bundles need:
    // each path in "forbidden" exists under that root and must be a 404.
    for (const path of target.forbidden ?? []) {
      const status = (await page.request.get(new URL(path, target.url).href)).status();
      if (status !== 404) fail(target, `${path} must not be served, got ${status}`);
    }

    console.log(`[${target.name}] ${tags.length} bundle tags checked at ${target.url}`);
    await page.close();
  }
} finally {
  await browser.close();
}

// Same paths everywhere for bundles named by a path.
const names = Object.keys(bundlePaths);
for (const name of names.slice(1)) {
  for (const [bundle, path] of Object.entries(bundlePaths[names[0]])) {
    if (!bundle.startsWith('~/')) continue;
    const other = bundlePaths[name][bundle];
    if (other !== path) failures.push(`${bundle}: served at ${path} by ${names[0]} but ${other} by ${name}`);
  }
  // Same bytes for a bundle whose urls are kept as written.
  if (keptCss[name] !== keptCss[names[0]]) failures.push(`~/bundles/kept-urls: ${names[0]} and ${name} serve different CSS`);
  // Same files, same order, for the same {version} registration.
  if (dragonVersions[name] !== dragonVersions[names[0]]) {
    failures.push(`~/bundles/dragon: ran ${dragonVersions[names[0]]} on ${names[0]} but ${dragonVersions[name]} on ${name}`);
  }
}

if (failures.length > 0) {
  console.error(`\n${failures.length} failure(s):\n` + failures.map(f => `  - ${f}`).join('\n'));
  process.exit(1);
}

console.log(`\nAll browser checks passed for: ${names.join(', ')}`);
