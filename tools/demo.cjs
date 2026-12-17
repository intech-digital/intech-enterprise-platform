'use strict';
const path=require('node:path'),runtime=require('./sales-demo-runtime.cjs');const file=path.join(runtime.root,'.local/demo/manifest.json');
(async()=>{const command=process.argv[2];if(command==='setup')await runtime.prepare(file);else if(command==='start')await runtime.serve(file);else if(command==='stop')runtime.stop(file);else throw Error('Usage: node tools/demo.cjs setup|start|stop');})().catch(()=>{console.error('Demo command failed safely. Existing data/configuration was not reset; inspect only project-owned resources.');process.exitCode=1;});
