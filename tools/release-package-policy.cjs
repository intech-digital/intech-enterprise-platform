'use strict';
const repository='intech-digital/intech-enterprise-platform';
function verifyPackage(value,name){
  if(!value||value.name!==name||value.package_type!=='container'||value.owner?.login!=='intech-digital'||value.visibility!=='private')throw Error('Package identity or visibility mismatch');
  // GitHub's documented package response does not require a repository field.
  if(value.repository&&value.repository.full_name!==repository)throw Error('Package linked to an unrelated repository');
  return {visibility:value.visibility,owner:value.owner.login,repositoryMetadata:value.repository?.full_name??null};
}
function decideTags(shaDigest,rcDigest){
  for(const digest of [shaDigest,rcDigest])if(digest!==null&&!/^sha256:[a-f0-9]{64}$/.test(digest))throw Error('Invalid registry digest');
  if(rcDigest!==null&&rcDigest!==shaDigest)throw Error('Immutable candidate tag conflicts with source tag');
  return {pushSha:shaDigest===null,pushRc:rcDigest===null};
}
module.exports={verifyPackage,decideTags};
