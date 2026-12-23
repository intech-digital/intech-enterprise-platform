'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const { checkManifest, mergeFor } = require('./branch-delivery.cjs');
const { verifyBranchRun, verifyCompletedStagingRun } = require('./branch-ci-proof.cjs');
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

test('Serial runner delivery waits for every reusable CI job before publication', async () => {
  const run = { name: 'Branch Delivery', event: 'push', head_branch: 'develop', head_sha: sha, head_repository: repo };
  const names = ['foundation / backend', 'foundation / frontend', 'foundation / secrets', 'packaging / containers',
    'packaging / rehearsal (packaging)', 'packaging / rehearsal (staging)', 'packaging / rehearsal (production)'];
  const jobs = names.map(name => ({ name, status: 'completed', conclusion: 'success' }));
  const api = async route => route.includes('/jobs?') ? { jobs } : run;
  assert.deepEqual(await verifyBranchRun(api, repository, 'develop', sha, '123'), { foundation: 123, packaging: 123 });
  jobs[6].conclusion = 'failure';
  await assert.rejects(verifyBranchRun(api, repository, 'develop', sha, '123'));
});

test('Production reuses only a completed Staging run for the exact source commit', async () => {
  const run = { name: 'Branch Delivery', path: '.github/workflows/branch-delivery.yml', event: 'push',
    head_branch: 'develop', head_sha: sha, head_repository: repo, status: 'completed', conclusion: 'success' };
  const jobs = ['foundation / backend', 'foundation / frontend', 'foundation / secrets', 'packaging / containers',
    'packaging / rehearsal (packaging)', 'packaging / rehearsal (staging)', 'packaging / rehearsal (production)', 'queue']
    .map(name => ({ name, status: 'completed', conclusion: 'success' }));
  const api = async route => route.includes('/jobs?') ? { jobs } : run;
  const ci = { foundation: 456, packaging: 456 };
  assert.deepEqual(await verifyCompletedStagingRun(api, repository, sha, ci), ci);
  await assert.rejects(verifyCompletedStagingRun(api, repository, 'b'.repeat(40), ci));
  await assert.rejects(verifyCompletedStagingRun(api, repository, sha, { ...ci, packaging: 789 }));
  run.status = 'in_progress';
  await assert.rejects(verifyCompletedStagingRun(api, repository, sha, ci));
  run.status = 'completed';
  jobs.at(-1).conclusion = 'skipped';
  await assert.rejects(verifyCompletedStagingRun(api, repository, sha, ci));
  jobs.at(-1).conclusion = 'success';
  jobs[0].conclusion = 'failure';
  await assert.rejects(verifyCompletedStagingRun(api, repository, sha, ci));
});
