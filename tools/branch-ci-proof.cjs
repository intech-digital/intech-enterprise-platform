'use strict';
const requiredJobs = ['foundation / backend', 'foundation / frontend', 'foundation / secrets',
  'packaging / containers', 'packaging / rehearsal (packaging)', 'packaging / rehearsal (staging)',
  'packaging / rehearsal (production)'];

async function verifyBranchRun(api, repository, branch, sha, id) {
  if (!/^[1-9][0-9]*$/.test(id || '')) throw Error('Missing branch CI run');
  const url = '/repos/' + repository + '/actions/runs/' + id;
  const run = await api(url);
  if (run.name !== 'Branch Delivery' || run.event !== 'push' || run.head_branch !== branch ||
      run.head_sha !== sha || run.head_repository?.full_name !== repository) throw Error('Wrong branch CI run');
  const { jobs } = await api(url + '/jobs?per_page=100');
  if (!requiredJobs.every(name => jobs.some(job => job.name === name && job.status === 'completed' && job.conclusion === 'success')))
    throw Error('Required exact-source branch CI jobs have not passed');
  return { foundation: Number(id), packaging: Number(id) };
}
module.exports = { verifyBranchRun };
