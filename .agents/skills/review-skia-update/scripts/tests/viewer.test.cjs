const { readFileSync } = require('node:fs');
const { join } = require('node:path');
const { createContext, runInContext } = require('node:vm');
const { test } = require('node:test');
const assert = require('node:assert/strict');

const source = readFileSync(join(__dirname, '../../../../../scripts/infra/docs/skia-sync.html'), 'utf8')
  .split('<!--INJECT_DATA_HERE-->')[1].split('<script>')[1].split('</script>')[0]
  .replace('      const tabDefinitions', '      Object.assign(globalThis, { loadPublishedReview, showFreshness, parseLocalReview });\n      const tabDefinitions');
const skia = 'a'.repeat(40);
const companion = 'b'.repeat(40);
const meta = { repo: 'dotnet/skia', skiaPrNumber: 123, skiasharpPrNumber: 456,
  shas: { prHead: skia, companionHead: companion } };

function viewer(fetch) {
  const context = createContext({ fetch, AbortSignal, document: { addEventListener() {} } });
  runInContext(source, context);
  return context;
}

test('PR-only and exact links resolve the same validated revisions', async () => {
  const requests = [];
  const context = viewer(async url => {
    requests.push(url);
    return { ok: true, json: async () => url.endsWith('latest.json')
      ? { report: `${skia}-${companion}.json` } : { meta } };
  });
  assert.equal((await context.loadPublishedReview(new URLSearchParams('pr=123'))).meta, meta);
  assert.equal((await context.loadPublishedReview(
    new URLSearchParams(`pr=123&skia=${skia}&skiasharp=${companion}`))).meta, meta);
  assert.equal(requests.length, 3);
  await assert.rejects(() => context.loadPublishedReview(new URLSearchParams('pr=123&skia=abc')));
  assert.equal(requests.length, 3);
});

test('a stale known head wins over a throttled request, but a match alone cannot verify freshness', async () => {
  let head = 'c'.repeat(40);
  const context = viewer(async url => url.endsWith('/123')
    ? { ok: true, json: async () => ({ head: { sha: head } }) }
    : { ok: false, status: 429 });
  const status = {};
  await context.showFreshness(status, meta);
  assert.match(status.textContent, /Out of date: Skia PR head changed/);
  head = skia;
  await context.showFreshness(status, meta);
  assert.match(status.textContent, /Could not verify current PR heads/);
});

test('an explicitly selected JSON report needs no network and raw evidence is rejected', () => {
  const context = viewer(() => assert.fail('opening a local report must not fetch'));
  const sections = Object.fromEntries(['generatedFiles', 'upstreamIntegrity', 'interopIntegrity', 'depsAudit',
    'companionPr'].map(section => [section, {}]));
  const report = { meta: { ...meta, schemaVersion: '1.0' }, ...sections };
  assert.equal(context.parseLocalReview(JSON.stringify(report)).meta.skiaPrNumber, 123);
  assert.throws(() => context.parseLocalReview(JSON.stringify({ meta })), /validated Skia review/);
});
