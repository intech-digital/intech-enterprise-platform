'use strict';
const fs = require('fs'), path = require('path'), crypto = require('crypto');
const root = path.resolve(__dirname, '..');
const secret = crypto.randomBytes(24).toString('hex');
const envPath = path.join(root, '.local/compose.env');
const configPath = path.join(root, 'src/backend/Intech.Api/appsettings.Local.json');
if (fs.existsSync(envPath) || fs.existsSync(configPath)) {
  if (!fs.existsSync(envPath) || !fs.existsSync(configPath)) throw Error('Partial Local setup; inspect files privately. No overwrite performed.');
  console.log('Local configuration exists; preserved.');
} else {
  fs.mkdirSync(path.dirname(envPath), { recursive: true });
  fs.writeFileSync(envPath, 'INTECH_POSTGRES_PASSWORD=' + secret + '\n', { flag: 'wx', mode: 0o600 });
  fs.writeFileSync(configPath, JSON.stringify({ ConnectionStrings: { Postgres: 'Host=127.0.0.1;Port=55432;Database=intech_foundation;Username=intech_local;Password=' + secret + ';Timeout=3;Command Timeout=3' }, Redis: { Enabled: true, Host: '127.0.0.1', Port: 56379 } }, null, 2), { flag: 'wx', mode: 0o600 });
  console.log('Created private Local configuration; no credential values displayed.');
}
