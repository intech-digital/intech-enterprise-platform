'use strict';
// New synthetic fixture following the reviewed legacy docs contract; no passwords or Redis access.
const fs = require('fs'), path = require('path');
const docs = {};
const members = Array.from({ length: 12 }, (_, i) => ({ key: 'fixture-user-' + i, username: 'fixture-user-' + i,
  name: 'Synthetic User ' + i, role: i === 0 ? 'director' : 'sale', co: i === 0 ? 'BGD' : i % 2 ? 'ISV' : 'INSTI', active: true }));
docs['cfg/staff'] = { members };
for (let i = 0; i < 24; i++) docs['customers/fixture-' + i] = { name: 'Synthetic Customer ' + i, unit: i % 2 ? 'ISV' : 'INSTI', sale: members[1 + i % 11].name, email: 'fixture-' + i + '@example.invalid' };
const stages = ['moi','khao_sat','bao_gia','cham_soc','thuong_thao','ket_thuc','trung','mat','khong_cs'];
for (let i = 0; i < 45; i++) docs['deals/fixture-' + i] = { name: 'Synthetic Opportunity ' + i, cid: 'fixture-' + i % 24,
  unit: i % 2 ? 'ISV' : 'INSTI', stage: stages[i % stages.length], value: 1000000 + i * 100000,
  sale: members[1 + i % 11].name, stageAt: '2026-12-01', nextDate: '2026-12-15',
  quotes: [], cares: [], log: [], intake: { value: 1000000 + i * 100000, request: 'Synthetic request' } };
docs['cfg/mail'] = { enabled: false }; docs['cfg/app'] = { dueDays: 3, staleDays: 30, slowHours: 24 };
const output = path.resolve(__dirname, '../tests/fixtures/business.synthetic.json');
fs.mkdirSync(path.dirname(output), { recursive: true });
fs.writeFileSync(output, JSON.stringify({ synthetic: true, schemaVersion: 1, docs }, null, 2) + '\n', { flag: 'wx' });
console.log('Synthetic fixture created: 24 customers, 45 opportunities, 12 users; no credentials.');
