'use strict';
const assert=require('node:assert/strict'),{verifyPackage}=require('./release-package-policy.cjs');
const valid={name:'intech-api',package_type:'container',owner:{login:'intech-digital'},visibility:'private'};
assert.equal(verifyPackage(valid,'intech-api').repositoryMetadata,null);
assert.equal(verifyPackage({...valid,repository:{full_name:'intech-digital/intech-enterprise-platform'}},'intech-api').visibility,'private');
for(const change of [{visibility:'public'},{visibility:'internal'},{owner:{login:'personal'}},{name:'unrelated'},{package_type:'npm'},{repository:{full_name:'intech-digital/unrelated'}}])assert.throws(()=>verifyPackage({...valid,...change},'intech-api'));
assert.throws(()=>verifyPackage(null,'intech-api'));
console.log('PASS: 9 release package policy assertions; missing optional repository metadata accepted, identity/visibility/mismatched linkage rejected.');
