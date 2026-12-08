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
//   - every bundle and source map states charset=utf-8 (#141);
//   - the page lists the files each shared bundle is built from (#124: IBundleUrls' Files, ResolvedFiles on net48);
//   - cache-busting (#142): each bundle at its rendered ?v= may be cached for a year; at a stale ?v= or with none, and
//     its source map, must be revalidated.
// Then, across targets: every bundle named by a path ("~/...") is served at the same path (below each target's base),
// ~/bundles/dragon ran the same files in the same order, every bundle and map has the same Content-Type, and every
// shared bundle is built from the same files in the same order.
// Last, on targets with a "touch" file (the source of ~/Content/theme that target reads, absolute or relative to the
// repo root; targets may share one):
// a rule is appended to each file, and every such target must render a new ?v= and integrity for ~/Content/theme alone,
// serving the new rule at the new URL with that integrity, and no longer caching the old URL. The files are restored,
// and each target must render its original URL and integrity again: the version comes from the bytes, on both hosts.
import { createHash } from 'node:crypto';
import { readFile, writeFile } from 'node:fs/promises';
import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { chromium, request } from 'playwright';

const targets = JSON.parse(process.argv[2] ?? process.env.E2E_TARGETS ?? '[]');
if (targets.length === 0) {
  console.error('usage: node check.mjs \'[{"name":"...","url":"http://host/base/"}]\'');
  process.exit(2);
}

const failures = [];
const fail = (target, message) => failures.push(`[${target.name}] ${message}`);
const bundlePaths = {};
const dragonVersions = {};
const bundleFiles = {};
const keptCss = {};
const renderedTags = {};
const contentTypes = {};

const repoRoot = fileURLToPath(new URL('../../', import.meta.url));
const touchedBundle = '~/Content/theme';
const touchRule = '\n.dragon-e2e-touch { color: #010203; }\n';
const year = 31536000;

// How long, in seconds, a shared cache may reuse the response without asking the server (RFC 9111 section 4.2.1), or
// null when the response gives no explicit lifetime: a cache may then choose its own from Last-Modified.
function freshness(headers) {
  const directives = (headers['cache-control'] ?? '').toLowerCase().split(',').map(d => d.trim());
  if (directives.includes('no-store') || directives.includes('no-cache')) return 0;
  for (const name of ['s-maxage', 'max-age']) {
    const directive = directives.find(d => d.startsWith(`${name}=`));
    if (directive) return Number(directive.slice(name.length + 1));
  }
  if (headers.expires === undefined) return null;
  const expires = Date.parse(headers.expires);
  if (Number.isNaN(expires)) return 0; // an invalid Expires means already expired
  const date = Date.parse(headers.date ?? '');
  return Math.round((expires - (Number.isNaN(date) ? Date.now() : date)) / 1000);
}

const describeCaching = headers =>
  `Cache-Control ${JSON.stringify(headers['cache-control'] ?? null)}, Expires ${JSON.stringify(headers.expires ?? null)}`;

// The URL a page renders for the current build: it never serves other bytes, so caches (a CDN included) may keep it.
// System.Web sends a year's Expires, ASP.NET Core max-age plus immutable; either will do.
function expectCachedForAYear(target, what, response) {
  if (response.status() !== 200) { fail(target, `${what} returned ${response.status()}`); return; }
  const headers = response.headers();
  const seconds = freshness(headers);
  const isPrivate = (headers['cache-control'] ?? '').toLowerCase().includes('private');
  if (seconds === null || seconds < year - 86400 || isPrivate) {
    fail(target, `${what} should be cacheable by any cache for a year (${describeCaching(headers)})`);
  }
}

// Any other URL of a bundle serves whatever the current build is, so a cache must revalidate it: kept, it would serve
// old bytes after a rebuild, which the page's new integrity then rejects.
function expectRevalidated(target, what, response) {
  if (response.status() !== 200) { fail(target, `${what} returned ${response.status()}`); return; }
  const headers = response.headers();
  if (freshness(headers) !== 0) fail(target, `${what} must be revalidated, not cached (${describeCaching(headers)})`);
}

function withVersion(url, version) {
  const result = new URL(url);
  if (version === null) result.searchParams.delete('v');
  else result.searchParams.set('v', version);
  return result.href;
}

// The bytes are UTF-8, and a script or stylesheet sent without a charset is decoded by the page's encoding instead.
function expectUtf8(target, what, response) {
  const contentType = (response.headers()['content-type'] ?? '').toLowerCase().replace(/\s+/g, '');
  contentTypes[target.name][what] = contentType;
  if (!contentType.includes('charset=utf-8')) fail(target, `${what}: Content-Type ${JSON.stringify(contentType)} has no charset=utf-8`);
}

const sri = bytes => `sha384-${createHash('sha384').update(bytes).digest('base64')}`;

// A page that fails the target on console errors (a rejected integrity is one) and failed requests.
async function checkedPage(target) {
  const page = await browser.newPage();
  page.on('console', msg => { if (msg.type() === 'error') fail(target, `console error: ${msg.text()}`); });
  page.on('pageerror', err => fail(target, `page error: ${err.message}`));
  page.on('requestfailed', req => fail(target, `request failed: ${req.url()} (${req.failure()?.errorText})`));
  return page;
}

const bundleTags = page => page.evaluate(() =>
  [...document.querySelectorAll('[data-bundle]')].map(el => ({
    name: el.getAttribute('data-bundle'),
    url: el.src || el.href,
    integrity: el.getAttribute('integrity'),
    script: el.tagName === 'SCRIPT',
  })));

// Renders the target's page until its bundle tags satisfy the predicate, then once more on a checked page, so the
// browser verifies the integrity of what it renders then. Pages rendered while a bundle rebuilds aren't checked: one
// can name the old build while the bundle already serves the new one. Returns the tags, or null after the timeout.
async function renderUntil(target, predicate, timeout = 30000) {
  const deadline = Date.now() + timeout;
  while (Date.now() < deadline) {
    const page = await browser.newPage();
    let tags = [];
    try {
      await page.goto(target.url);
      tags = await bundleTags(page);
    } catch {
      // the site is busy rebuilding: try again
    } finally {
      await page.close();
    }
    if (predicate(byName(tags))) {
      const checked = await checkedPage(target);
      try {
        await checked.goto(target.url, { waitUntil: 'networkidle' });
        const confirmed = byName(await bundleTags(checked));
        if (predicate(confirmed)) return confirmed;
      } finally {
        await checked.close();
      }
    }
    await new Promise(r => setTimeout(r, 500));
  }
  return null;
}

const byName = tags => Object.fromEntries(tags.map(tag => [tag.name, tag]));

const browser = await chromium.launch();
const api = await request.newContext();
let chromiumUserAgent;
try {
  const probe = await browser.newPage();
  chromiumUserAgent = await probe.evaluate(() => navigator.userAgent);
  await probe.close();

  for (const target of targets) {
    const page = await checkedPage(target);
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

    // The files each shared bundle is built from, as the page lists them (#124).
    const files = await page.evaluate(() => document.getElementById('bundle-files')?.textContent);
    try {
      bundleFiles[target.name] = JSON.parse(files ?? 'null') ?? {};
      if (Object.keys(bundleFiles[target.name]).length === 0) fail(target, 'the page lists no bundle files');
      for (const [bundle, list] of Object.entries(bundleFiles[target.name])) {
        if (!Array.isArray(list) || list.length === 0) fail(target, `${bundle}: no files listed`);
      }
    } catch (e) {
      bundleFiles[target.name] = {};
      fail(target, `the page's bundle files aren't JSON: ${e.message}`);
    }

    // CSS applied: base.css sets body margin 0; layout.css gives h1 a background image via a rebased url().
    const style = await page.evaluate(() => ({
      margin: getComputedStyle(document.body).margin,
      background: getComputedStyle(document.querySelector('h1')).backgroundImage,
    }));
    if (style.margin !== '0px') fail(target, `base.css not applied (body margin ${style.margin})`);
    if (!style.background.includes('dragon.svg')) fail(target, `layout.css not applied (h1 background ${style.background})`);
    if (!images.includes(200)) fail(target, `the image layout.css points at was not loaded (statuses ${JSON.stringify(images)})`);

    // Bundle tags: every one carries integrity in production; record the path of each.
    const tags = await bundleTags(page);
    if (tags.length === 0) fail(target, 'no bundle tags on the page');
    renderedTags[target.name] = byName(tags);
    const base = new URL(target.url).pathname.replace(/\/$/, '');
    bundlePaths[target.name] = {};
    contentTypes[target.name] = {};
    for (const tag of tags) {
      if (!tag.integrity) fail(target, `${tag.name}: no integrity attribute`);
      const path = new URL(tag.url).pathname;
      if (!path.startsWith(base + '/')) fail(target, `${tag.name}: ${path} is not under the base ${base}/`);
      bundlePaths[target.name][tag.name] = path.slice(base.length);

      // Cache-busting: only the rendered ?v= may be kept.
      const current = await page.request.get(tag.url);
      expectUtf8(target, tag.name, current);
      expectCachedForAYear(target, `${tag.name} at its rendered ?v=`, current);
      expectRevalidated(target, `${tag.name} at a stale ?v=`, await page.request.get(withVersion(tag.url, 'stale')));
      expectRevalidated(target, `${tag.name} without ?v=`, await page.request.get(withVersion(tag.url, null)));

      // Source maps, resolved as devtools resolves them.
      if (!tag.script) continue;
      const js = await current.text();
      const comment = js.match(/\/\/# sourceMappingURL=(\S+)\s*$/);
      if (!comment) { fail(target, `${tag.name}: no sourceMappingURL`); continue; }
      const mapUrl = new URL(comment[1], tag.url);
      const mapResponse = await page.request.get(mapUrl.href);
      if (mapResponse.status() !== 200) { fail(target, `${tag.name}: map ${mapUrl.pathname} returned ${mapResponse.status()}`); continue; }
      // A map is named after its bundle, not versioned, so it must be revalidated too.
      expectRevalidated(target, `${tag.name}: map ${mapUrl.pathname}`, mapResponse);
      expectUtf8(target, `${tag.name} (map)`, mapResponse);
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

  // Cache-busting across hosts (#142): a changed source changes that bundle's URL, and only that one.
  const touching = targets.filter(t => t.touch && renderedTags[t.name]?.[touchedBundle]);
  for (const target of targets.filter(t => t.touch && !touching.includes(t))) {
    fail(target, `has a touch file but rendered no ${touchedBundle} tag`);
  }
  if (touching.length > 0) {
    const originals = new Map();
    for (const file of new Set(touching.map(t => resolve(repoRoot, t.touch)))) originals.set(file, await readFile(file));
    try {
      for (const [file, bytes] of originals) await writeFile(file, Buffer.concat([bytes, Buffer.from(touchRule)]));
      for (const target of touching) {
        const before = renderedTags[target.name];
        const after = await renderUntil(target, tags => tags[touchedBundle]?.url !== before[touchedBundle].url);
        if (!after) { fail(target, `${touchedBundle}: still rendered at ${before[touchedBundle].url} after its source changed`); continue; }

        for (const [name, tag] of Object.entries(before)) {
          if (name === touchedBundle) continue;
          if (after[name]?.url !== tag.url || after[name]?.integrity !== tag.integrity) {
            fail(target, `${name}: rendered as ${after[name]?.url} (was ${tag.url}) though none of its files changed`);
          }
        }

        const changed = after[touchedBundle];
        if (changed.integrity === before[touchedBundle].integrity) fail(target, `${touchedBundle}: new URL, same integrity`);
        const fresh = await api.get(changed.url);
        expectCachedForAYear(target, `${touchedBundle} at its new ?v=`, fresh);
        const body = await fresh.body();
        if (!body.toString().includes('dragon-e2e-touch')) fail(target, `${touchedBundle}: the new URL doesn't serve the change`);
        if (sri(body) !== changed.integrity) fail(target, `${touchedBundle}: the new integrity doesn't match the bytes served`);
        // The browser must get the bytes the integrity names, whatever it sends. System.Web varies bundle responses by
        // User-Agent, so ask as Chromium does too, and say which build each request got.
        const probes = [
          ['as Chromium', { 'user-agent': chromiumUserAgent, accept: 'text/css,*/*;q=0.1', 'accept-encoding': 'gzip, deflate, br, zstd' }],
          ['with Chromium\'s User-Agent alone', { 'user-agent': chromiumUserAgent }],
          ['with another User-Agent', { 'user-agent': 'dragon-e2e' }],
        ];
        for (const [label, headers] of probes) {
          const probed = await api.get(changed.url, { headers });
          const hash = sri(await probed.body());
          const build = hash === changed.integrity ? 'the new build'
            : hash === before[touchedBundle].integrity ? 'the OLD build' : `neither build (${hash})`;
          console.log(`[${target.name}] ${touchedBundle} at its new ?v= ${label}: ${build}; ${describeCaching(probed.headers())}, ` +
            `Vary ${JSON.stringify(probed.headers().vary ?? null)}, Age ${JSON.stringify(probed.headers().age ?? null)}`);
          if (hash !== changed.integrity) fail(target, `${touchedBundle}: the new ?v= ${label} serves ${build}, not the bytes its integrity names`);
        }
        expectRevalidated(target, `${touchedBundle} at its old ?v=`,
          await api.get(before[touchedBundle].url));
        console.log(`[${target.name}] ${touchedBundle} moved to ${new URL(changed.url).search} after a source change`);
      }
    } finally {
      for (const [file, bytes] of originals) await writeFile(file, bytes);
    }

    // Same bytes, same version: the original URL and integrity come back.
    for (const target of touching) {
      const original = renderedTags[target.name][touchedBundle];
      const restored = await renderUntil(target, tags =>
        tags[touchedBundle]?.url === original.url && tags[touchedBundle]?.integrity === original.integrity);
      if (!restored) fail(target, `${touchedBundle}: not rendered at ${original.url} again once its source was restored`);
      else console.log(`[${target.name}] ${touchedBundle} back at ${new URL(original.url).search}`);
    }
  }
} finally {
  await api.dispose();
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
  // Same Content-Type for every bundle and map that both serve.
  for (const [what, type] of Object.entries(contentTypes[names[0]])) {
    const other = contentTypes[name][what];
    if (other !== undefined && other !== type) failures.push(`${what}: Content-Type ${type} on ${names[0]} but ${other} on ${name}`);
  }
  // Same files, same order, for every bundle both register.
  for (const [bundle, list] of Object.entries(bundleFiles[names[0]] ?? {})) {
    const other = bundleFiles[name]?.[bundle];
    if (JSON.stringify(other) !== JSON.stringify(list)) {
      failures.push(`${bundle}: built from ${JSON.stringify(list)} on ${names[0]} but ${JSON.stringify(other)} on ${name}`);
    }
  }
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
