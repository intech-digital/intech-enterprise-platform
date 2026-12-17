'use strict';
const {test}=require('node:test'),assert=require('node:assert/strict'),fs=require('node:fs'),os=require('node:os'),path=require('node:path'),crypto=require('node:crypto');
const {accountHints,formatHints}=require('./demo-accounts.cjs');
function fixture(t){const directory=fs.mkdtempSync(path.join(os.tmpdir(),'intech-demo-hints-'));t.after(()=>{for(const file of ['manifest.json','review-auth-changed.json']){const p=path.join(directory,file);if(fs.existsSync(p))fs.unlinkSync(p);}fs.rmdirSync(directory);});return directory;}
test('account guidance never reads credentials or modifies private files',t=>{
  const directory=fixture(t),file=path.join(directory,'manifest.json'),secret=crypto.randomBytes(32).toString('hex');
  // An unreadable-as-JSON manifest proves guidance only consults the existence of this private file.
  fs.writeFileSync(file,secret);const before=fs.readFileSync(file),output=formatHints(accountHints(directory));
  assert.match(output,/director-demo -> password \(mật khẩu khởi tạo\)/);assert.equal(output.includes(secret),false);assert.deepEqual(fs.readFileSync(file),before);
});
test('existing director review directs users to changedPassword without resetting any account',t=>{
  const directory=fixture(t);fs.writeFileSync(path.join(directory,'manifest.json'),'private fixture');
  const marker=path.join(directory,'review-auth-changed.json');fs.writeFileSync(marker,JSON.stringify({synthetic:true,username:'director-demo'}));const before=fs.readFileSync(marker);
  const output=formatHints(accountHints(directory));assert.match(output,/director-demo -> changedPassword/);assert.match(output,/admin-demo -> password/);assert.match(output,/không kiểm tra mật khẩu hoặc khóa/);assert.deepEqual(fs.readFileSync(marker),before);
});
test('malformed or unrecognized review markers fail without echoing private input',t=>{
  const directory=fixture(t);fs.writeFileSync(path.join(directory,'manifest.json'),'private fixture');const marker=path.join(directory,'review-auth-changed.json'),secret=crypto.randomBytes(32).toString('hex');
  for(const contents of [secret,JSON.stringify({synthetic:true,username:secret})]){fs.writeFileSync(marker,contents);assert.throws(()=>accountHints(directory),{message:'Invalid Demo review marker.'});}
});
