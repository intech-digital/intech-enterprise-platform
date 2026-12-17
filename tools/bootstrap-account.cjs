'use strict';
const fs=require('fs'),path=require('path'),crypto=require('crypto');
const root=path.resolve(__dirname,'..');fs.mkdirSync(path.join(root,'.local'),{recursive:true});
fs.writeFileSync(path.join(root,'.local/bootstrap-account.json'),JSON.stringify({username:'local-director',password:crypto.randomBytes(24).toString('base64url')},null,2),{flag:'wx',mode:0o600});
console.log('Created private Local bootstrap input; read with an editor. No credential values displayed.');
