'use strict';
const requiredJobs = ['foundation / backend', 'foundation / frontend', 'foundation / secrets',
  'packaging / containers', 'packaging / rehearsal (packaging)', 'packaging / rehearsal (staging)',
  'packaging / rehearsal (production)'];

async function verifyBranchRun(api, repository, branch, sha, id, { requireQueue = false } = {}) {
  if (!/^[1-9][0-9]*$/.test(id || '')) throw Error('Missing branch CI run');
  const url = '/repos/' + repository + '/actions/runs/' + id;
  const run = await api(url);
  if (run.name !== 'Branch Delivery' || run.event !== 'push' || run.head_branch !== branch ||
      run.head_sha !== sha || run.head_repository?.full_name !== repository) throw Error('Wrong branch CI run');
  const { jobs } = await api(url + '/jobs?per_page=100');
  const names = requireQueue ? [...requiredJobs, 'queue'] : requiredJobs;
  if (!names.every(name => jobs.some(job => job.name === name && job.status === 'completed' && job.conclusion === 'success')))
    throw Error('Required exact-source branch CI jobs have not passed');
  return { foundation: Number(id), packaging: Number(id) };
}

async function verifyCompletedStagingRun(api, repository, sha, ci) {
  if (!Number.isSafeInteger(ci?.foundation) || ci.foundation !== ci.packaging || ci.foundation < 1)
    throw Error('Invalid Staging CI receipt');
  const url = '/repos/' + repository + '/actions/runs/' + ci.foundation;
  const run = await api(url);
  if (run.status !== 'completed' || run.conclusion !== 'success' ||
      run.path !== '.github/workflows/branch-delivery.yml') throw Error('Staging delivery run did not succeed');
  return verifyBranchRun(route => route === url ? run : api(route), repository, 'develop', sha, String(ci.foundation), { requireQueue: true });
}

module.exports = { verifyBranchRun, verifyCompletedStagingRun };
