'use strict';

const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const { spawnSync } = require('node:child_process');

const image = 'rustfs/rustfs:1.0.7@sha256:d56a18b722567850f35bb11f9767d145809e5a98548d4fd3b20fd77318db8774';
const label = 'com.intech.synthetic.database';
const profile = 'com.intech.synthetic.profile';

function docker(args) {
  const result = spawnSync('docker', args, { encoding: 'utf8', windowsHide: true, stdio: ['ignore', 'pipe', 'pipe'] });
  if (result.status !== 0) throw new Error('Procurement Demo storage command failed');
  return result.stdout.trim();
}

function identity(database) {
  if (!/^intech_demo_[a-f0-9]{32}$/.test(database)) throw new Error('Unverified Demo storage target');
  const suffix = database.slice('intech_demo_'.length);
  return { name: 'intech-proc-demo-store-' + suffix, volume: 'intech-proc-demo-objects-' + suffix, bucket: 'proc-demo-' + suffix };
}

function find(database) {
  const ids = identity(database);
  const matches = docker(['ps', '-a', '--filter', 'name=^/' + ids.name + '$', '--format', '{{.Names}}']);
  if (!matches) return null;
  if (matches !== ids.name) throw new Error('Unexpected Demo storage container');
  const result = JSON.parse(docker(['inspect', '--format', '{{json .}}', ids.name]));
  if (result.Config.Labels[label] !== database || result.Config.Labels[profile] !== 'procurement-demo-storage' ||
      result.Config.Image !== image || !result.Mounts.some(mount => mount.Name === ids.volume &&
        mount.Type === 'volume' && mount.Destination === '/data') ||
      result.HostConfig.PortBindings['9000/tcp']?.length !== 1 ||
      result.HostConfig.PortBindings['9000/tcp'][0].HostIp !== '127.0.0.1') {
    throw new Error('Unverified Demo storage ownership');
  }
  const volume = JSON.parse(docker(['volume', 'inspect', '--format', '{{json .}}', ids.volume]));
  if (volume.Labels[label] !== database || volume.Labels[profile] !== 'procurement-demo-storage') {
    throw new Error('Unverified Demo storage volume');
  }
  return result;
}

async function prepare(database, directory) {
  const ids = identity(database);
  const environment = path.join(directory, 'procurement-objects.env');
  let container = find(database);
  if (!fs.existsSync(environment)) {
    if (container || docker(['volume', 'ls', '--filter', 'name=' + ids.volume, '--format', '{{.Name}}'])) {
      throw new Error('Demo storage credentials are missing for an existing volume');
    }
    fs.writeFileSync(environment, [
      'RUSTFS_ACCESS_KEY=' + crypto.randomBytes(16).toString('hex'),
      'RUSTFS_SECRET_KEY=' + crypto.randomBytes(32).toString('hex'),
      'RUSTFS_CONSOLE_ENABLE=false',
      'RUSTFS_OBS_LOGGER_LEVEL=error',
    ].join('\n') + '\n', { flag: 'wx', mode: 0o600 });
  }
  const credentials = /^RUSTFS_ACCESS_KEY=([a-f0-9]{32})\r?\nRUSTFS_SECRET_KEY=([a-f0-9]{64})\r?\nRUSTFS_CONSOLE_ENABLE=false\r?\nRUSTFS_OBS_LOGGER_LEVEL=error\r?\n$/.exec(fs.readFileSync(environment, 'utf8'));
  if (!credentials) throw new Error('Invalid private Demo storage configuration');
  if (!container) {
    if (!docker(['volume', 'ls', '--filter', 'name=' + ids.volume, '--format', '{{.Name}}'])) {
      docker(['volume', 'create', '--label', label + '=' + database,
        '--label', profile + '=procurement-demo-storage', ids.volume]);
    }
    const volume = JSON.parse(docker(['volume', 'inspect', '--format', '{{json .}}', ids.volume]));
    if (volume.Labels?.[label] !== database || volume.Labels?.[profile] !== 'procurement-demo-storage') {
      throw new Error('Unverified Demo storage volume');
    }
    docker(['run', '-d', '--name', ids.name, '--label', label + '=' + database, '--label',
      profile + '=procurement-demo-storage', '--memory', '1g', '--env-file', environment,
      '-p', '127.0.0.1::9000', '--mount', 'type=volume,source=' + ids.volume + ',target=/data', image, '/data']);
  } else if (!container.State.Running) {
    docker(['start', ids.name]);
  }
  container = find(database);
  const binding = container?.NetworkSettings.Ports['9000/tcp'];
  if (binding?.length !== 1 || binding[0].HostIp !== '127.0.0.1') throw new Error('Unverified running storage binding');
  const endpoint = 'http://127.0.0.1:' + binding[0].HostPort;
  for (let attempt = 0; attempt < 60; attempt++) {
    try {
      const response = await fetch(endpoint + '/health', { redirect: 'error', signal: AbortSignal.timeout(1000) });
      if (response.ok) return {
        Storage__Enabled: 'true', Storage__RuntimeVerified: 'true', Storage__Endpoint: endpoint,
        Storage__Bucket: ids.bucket, Storage__AccessKey: credentials[1], Storage__SecretKey: credentials[2],
      };
    } catch { /* The owned container is still starting. */ }
    await new Promise(resolve => setTimeout(resolve, 500));
  }
  throw new Error('Procurement Demo storage readiness failed');
}

function stop(database) {
  if (find(database)?.State.Running) docker(['stop', identity(database).name]);
}

module.exports = { prepare, stop };
