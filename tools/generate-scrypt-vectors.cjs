'use strict';
const fs=require('fs'),crypto=require('crypto'),path=require('path');
const passwords=['Synthetic-Ascii-2026!','Mật-khẩu-giả-Đặng-2026!','', 'ắ'.repeat(40)];
const vectors=passwords.map((password,i)=>{const salt=Buffer.alloc(16,i+1);return{password,hash:'scrypt:'+salt.toString('hex')+':'+crypto.scryptSync(password,salt,32).toString('hex')};});
fs.writeFileSync(path.resolve(__dirname,'../tests/fixtures/scrypt.synthetic.json'),JSON.stringify(vectors,null,2)+'\n');
console.log('Created four synthetic Node24 scrypt vectors from UTF-8 source, including Vietnamese. Values not displayed.');
