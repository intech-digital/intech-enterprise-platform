'use strict';
const repository='intech-digital/intech-enterprise-platform';
function verifyPackage(value,name){
  if(!value||value.name!==name||value.package_type!=='container'||value.owner?.login!=='intech-digital'||value.visibility!=='private')throw Error('Package identity or visibility mismatch');
  // GitHub's documented package response does not require a repository field.
  if(value.repository&&value.repository.full_name!==repository)throw Error('Package linked to an unrelated repository');
  return {visibility:value.visibility,owner:value.owner.login,repositoryMetadata:value.repository?.full_name??null};
}
module.exports={verifyPackage};
