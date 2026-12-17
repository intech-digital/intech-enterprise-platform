export const classificationOptions=[{value:'urgent',label:'Gấp'},{value:'potential',label:'Tiềm năng'},{value:'not_urgent',label:'Chưa gấp'}];
export const classificationLabel=(value:string|null|undefined)=>classificationOptions.find(o=>o.value===value)?.label||'Chưa phân loại';
