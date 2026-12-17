'use strict';
// Explicit read-only regeneration from the two reviewed PURE legacy modules.
// Never loads runtime.js, auth, env, databases or network adapters.
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const legacy = process.argv[2];
if (!legacy) throw new Error('Pass the read-only legacy repository path.');
const seedPath = path.join(legacy, 'scripts/seed/business-data.js');
const mailPath = path.join(legacy, 'public/mailtpl.js');
const { buildSeed } = require(seedPath);
const Mail = require(mailPath);
const fixture = { synthetic: true, schemaVersion: 3, asOf: '2026-12-16', docs: buildSeed('2026-12-16').docs };
const staff = fixture.docs['cfg/staff'].members;
const deals = Object.entries(fixture.docs).filter(([k]) => k.startsWith('deals/')).map(([k, v]) => ({ id: k.slice(6), ...v }));
const targets = fixture.docs['cfg/targets'];
const RealDate = Date;
global.Date = class extends RealDate { constructor(...args) { super(...(args.length ? args : ['2026-12-16T01:00:00Z'])); } static now() { return RealDate.parse('2026-12-16T01:00:00Z'); } };
try {
  const names = staff.filter(x => x.role === 'sale').map(x => x.name);
  const periods = ['2026-01-31', '2026-06-30', '2026-12-16'].map(asOf => ({ asOf, sales: Mail.salesStats(deals, targets, names, asOf), team: Mail.teamStats(deals, targets, names, fixture.docs['cfg/app'], asOf), blocks: Mail.blockStats(Mail.teamStats(deals, targets, names, fixture.docs['cfg/app'], asOf), fixture.docs['cfg/mail']) }));
  const golden = { synthetic: true, evidence: { seedSha256: crypto.createHash('sha256').update(fs.readFileSync(seedPath)).digest('hex'), mailSha256: crypto.createHash('sha256').update(fs.readFileSync(mailPath)).digest('hex'), frozenUtc: '2026-12-16T01:00:00Z' }, periods };
  for (const [file, content] of [['sales.synthetic.json', fixture], ['sales-kpi.golden.json', golden]]) {
    fs.writeFileSync(path.join(__dirname, '../tests/fixtures', file), JSON.stringify(content, null, 2) + '\n', { flag: 'wx' });
  }
  process.stdout.write('Created new synthetic Sales fixture and legacy KPI golden; existing fixtures unchanged.\n');
} finally { global.Date = RealDate; }
