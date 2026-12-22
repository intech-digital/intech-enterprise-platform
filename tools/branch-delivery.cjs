'use strict';
const fs = require('node:fs');
const path = require('node:path');

const repository = 'intech-digital/intech-enterprise-platform';
const targets = { develop: 'staging', main: 'production' };
const shaPattern = /^[a-f0-9]{40}$/;
const images = ['intech-api', 'intech-maintenance', 'intech-web', 'intech-worker'];
const planFile = 'artifacts/delivery-plan.json';
const endpoint = '/repos/' + repository;

function mergeFor(pull, branch, sha) {
  return pull.merged === true && pull.merge_commit_sha === sha && pull.base?.ref === branch &&
    pull.base.repo?.full_name === repository && pull.head?.repo?.full_name === repository &&
    (branch !== 'main' || pull.head.ref === 'develop');
}

function checkManifest(manifest, sha) {
  const valid = shaPattern.test(sha) && manifest.gitCommit === sha && manifest.version === 'ci-' + sha &&
    manifest.repository === 'https://github.com/' + repository && manifest.productionReady === false &&
    manifest.tests?.failed === 0 && manifest.tests?.skipped === 0 && manifest.rehearsal?.stagingTls === true &&
    manifest.rehearsal?.sessionRecovery === true && manifest.rehearsal?.productionIsolated === true &&
    Object.keys(manifest.migrations || {}).sort().join('/') === 'core/notifications/sales' &&
    manifest.images?.map(image => image.name).sort().join('/') === images.join('/') &&
    manifest.images.every(image => image.visibility === 'private' && image.pull === 'PASS' &&
      /^sha256:[a-f0-9]{64}$/.test(image.digest) &&
      image.immutable === 'ghcr.io/intech-digital/' + image.name + '@' + image.digest);
  if (!valid) throw Error('Invalid immutable delivery manifest');
}

async function api(route, { method = 'GET', data, optional = false } = {}) {
  const response = await fetch('https://api.github.com' + endpoint + route, {
    method, headers: { Authorization: 'Bearer ' + process.env.GH_TOKEN,
      Accept: 'application/vnd.github+json', 'X-GitHub-Api-Version': '2022-11-28' },
    body: data && JSON.stringify(data), signal: AbortSignal.timeout(15000),
  });
  if (response.status === 404 && optional) return null;
  if (!response.ok) throw Error('Delivery GitHub API returned HTTP ' + response.status);
  return response.json();
}

async function head(branch) {
  return (await api('/git/ref/heads/' + branch)).object.sha;
}

async function plan(branch, sha) {
  const linked = await api('/commits/' + sha + '/pulls');
  let merge;
  for (const item of linked) {
    const pull = await api('/pulls/' + item.number);
    if (mergeFor(pull, branch, sha)) { merge = pull; break; }
  }
  if (!merge) {
    console.log('No eligible merged pull request. Deployment request was not created.');
    return null;
  }
  const workflows = ['Foundation CI', 'Packaging CI'];
  const deadline = Date.now() + 20 * 60 * 1000;
  while (Date.now() < deadline) {
    if (await head(branch) !== sha) return null;
    const runs = await api('/actions/runs?head_sha=' + sha + '&per_page=50');
    const checks = workflows.map(name => runs.workflow_runs.find(run => run.name === name &&
      run.event === 'push' && run.head_branch === branch && run.head_sha === sha &&
      run.head_repository?.full_name === repository));
    if (checks.some(run => run?.status === 'completed' && run.conclusion !== 'success')) throw Error('Required source CI failed');
    if (checks.every(run => run?.status === 'completed' && run.conclusion === 'success')) {
      return { branch, commit: sha, target: targets[branch], pull: merge.number, source: branch === 'main' ? merge.head.sha : sha,
        ci: { foundation: checks[0].id, packaging: checks[1].id } };
    }
    await new Promise(resolve => setTimeout(resolve, 15000));
  }
  throw Error('Timed out waiting for exact-source CI');
}

async function ledger(target) {
  const branch = 'delivery/' + target;
  const ref = await api('/git/ref/heads/' + branch, { optional: true });
  if (!ref) return { branch, previous: null, request: null };
  const file = await api('/contents/delivery.json?ref=' + ref.object.sha);
  return { branch, previous: ref.object.sha, request: JSON.parse(Buffer.from(file.content, 'base64').toString('utf8')) };
}

async function writeRequest(context) {
  const previous = await ledger(context.target);
  if (previous.request?.commit === context.commit) return;
  let manifest;
  if (context.target === 'staging') {
    manifest = JSON.parse(fs.readFileSync('artifacts/release-manifest.json'));
  } else {
    const staged = (await ledger('staging')).request;
    if (staged?.target !== 'staging' || staged.commit !== context.source) throw Error('Merge source has no matching Staging candidate');
    const [staging, production] = await Promise.all([api('/git/commits/' + context.source), api('/git/commits/' + context.commit)]);
    if (staging.tree.sha !== production.tree.sha) throw Error('Production source differs from the staged tree');
    manifest = staged.manifest;
  }
  checkManifest(manifest, context.source);
  const blob = await api('/git/blobs', { method: 'POST', data: {
    content: JSON.stringify({ ...context, repository, manifest }, null, 2), encoding: 'utf-8',
  } });
  const tree = await api('/git/trees', { method: 'POST', data: { tree: [
    { path: 'delivery.json', mode: '100644', type: 'blob', sha: blob.sha },
  ] } });
  const release = await api('/git/commits', { method: 'POST', data: {
    tree: tree.sha, parents: previous.previous ? [previous.previous] : [],
    message: 'Queue ' + context.target + ' for ' + context.commit,
  } });
  if (await head(context.branch) !== context.commit) return;
  if (previous.previous) await api('/git/refs/heads/' + previous.branch, { method: 'PATCH', data: { sha: release.sha, force: false } });
  else await api('/git/refs', { method: 'POST', data: { ref: 'refs/heads/' + previous.branch, sha: release.sha } });
  console.log('Delivery request queued for ' + context.target + ' at ' + context.commit);
}

async function main() {
  const branch = process.env.GITHUB_REF_NAME;
  const sha = process.env.GITHUB_SHA;
  const action = process.argv[2];
  if (process.env.GITHUB_REPOSITORY !== repository || process.env.GITHUB_EVENT_NAME !== 'push' ||
      !Object.hasOwn(targets, branch) || !shaPattern.test(sha)) throw Error('Untrusted delivery context');
  if (action === 'plan') {
    const result = await plan(branch, sha);
    if (result) {
      fs.mkdirSync(path.dirname(planFile), { recursive: true });
      fs.writeFileSync(planFile, JSON.stringify(result));
    }
    return;
  }
  if (action !== 'queue') throw Error('Unknown delivery operation');
  const result = JSON.parse(fs.readFileSync(planFile));
  if (result.branch !== branch || result.commit !== sha || result.target !== targets[branch]) throw Error('Delivery plan mismatch');
  const merged = await api('/pulls/' + result.pull);
  if (!mergeFor(merged, branch, sha) || result.source !== (branch === 'main' ? merged.head.sha : sha)) throw Error('Merge provenance mismatch');
  await writeRequest(result);
}

if (require.main === module) main().catch(error => { console.error(error.message); process.exitCode = 1; });
module.exports = { checkManifest, mergeFor };
