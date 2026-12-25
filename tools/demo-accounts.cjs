'use strict';
const fs=require('node:fs'),path=require('node:path');
const members=require('../tests/fixtures/sales.synthetic.json').docs['cfg/staff'].members;
const procurementAccounts = require('../tests/fixtures/procurement-demo-accounts.json');
function accountHints(directory){
  if(!fs.existsSync(path.join(directory,'manifest.json')))throw Error('Demo setup is required.');
  const marker=path.join(directory,'review-auth-changed.json');let reviewed=null;
  if(fs.existsSync(marker)){
    try{const value=JSON.parse(fs.readFileSync(marker,'utf8'));if(value.synthetic!==true||value.username!=='director-demo')throw Error();reviewed=value.username;}
    catch{throw Error('Invalid Demo review marker.');}
  }
  // Only read the non-secret review marker; credentials and the database remain untouched.
  return members.map(m=>({username:m.username,field:m.username===reviewed?'changedPassword':'password',reviewChanged:m.username===reviewed}));
}
function formatHints(hints){
  return ['Demo: mở .local/demo/manifest.json, tìm accounts theo username; dùng trường được gợi ý bên dưới.',
    ...hints.map(a=>a.username+' -> '+a.field+(a.reviewChanged?' (đã đổi trong review)':' (mật khẩu khởi tạo)')),
    'Các tài khoản mua hàng dưới đây dùng trường password trong mục procurementAccounts:',
    ...procurementAccounts,
    'Đây là gợi ý từ marker review, không kiểm tra mật khẩu hoặc khóa trong database. Nếu tự đổi sau đó, dùng mật khẩu bạn đã đặt.',
    'Sai nhiều lần sẽ khóa tạm 5 phút; đợi hết khóa trước khi thử lại. setup/start không reset mật khẩu.'].join('\n');
}
module.exports={accountHints,formatHints};
