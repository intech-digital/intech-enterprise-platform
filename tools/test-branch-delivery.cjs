'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const { checkManifest, mergeFor } = require('./branch-delivery.cjs');
const repository = 'intech-digital/intech-enterprise-platform';
const sha = 'a'.repeat(40);
const repo = { full_name: repository };
const pull = { merged: true, merge_commit_sha: sha, base: { ref: 'main', repo }, head: { ref: 'develop', repo } };

test('Production is queued only for an actual same-repository develop merge', () => {
  assert.ok(mergeFor(pull, 'main', sha));
  assert.ok(!mergeFor({ ...pull, merged: false }, 'main', sha));
  assert.ok(!mergeFor({ ...pull, head: { ...pull.head, ref: 'feature/other' } }, 'main', sha));
  assert.ok(!mergeFor({ ...pull, head: { ...pull.head, repo: { full_name: 'fork/repository' } } }, 'main', sha));
  assert.ok(!mergeFor(pull, 'main', 'b'.repeat(40)));
});

test('Staging accepts a merged same-repository feature PR only on develop', () => {
  const candidate = { ...pull, base: { ref: 'develop', repo }, head: { ref: 'feature/example', repo } };
  assert.ok(mergeFor(candidate, 'develop', sha));
  assert.ok(!mergeFor(candidate, 'main', sha));
});

test('Delivery accepts only the exact tested Private image digests', () => {
  const digest = 'sha256:' + 'b'.repeat(64);
  const manifest = {
    gitCommit: sha, version: 'ci-' + sha, repository: 'https://github.com/' + repository, productionReady: false,
    tests: { failed: 0, skipped: 0 }, rehearsal: { stagingTls: true, sessionRecovery: true, productionIsolated: true },
    migrations: { core: ['core'], notifications: ['notifications'], sales: ['sales'] },
    images: ['intech-api', 'intech-maintenance', 'intech-web', 'intech-worker'].map(name => ({
      name, digest, visibility: 'private', pull: 'PASS', immutable: 'ghcr.io/intech-digital/' + name + '@' + digest,
    })),
  };
  assert.doesNotThrow(() => checkManifest(manifest, sha));
  assert.throws(() => checkManifest({ ...manifest, gitCommit: 'c'.repeat(40) }, sha));
  manifest.images[0].immutable = 'ghcr.io/intech-digital/intech-api:latest';
  assert.throws(() => checkManifest(manifest, sha));
});
