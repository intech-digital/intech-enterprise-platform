'use strict';
const fs=require('node:fs'),path=require('node:path');
function counters(project){
  const dir=path.join('tests/backend',project,'TestResults'),file=fs.readdirSync(dir).filter(n=>n.startsWith('phase09-gate_')).sort().at(-1);if(!file)throw Error('No final TRX');
  const source=fs.readFileSync(path.join(dir,file),'utf8'),match=source.match(/<Counters\s+([^>]+)\/>/);if(!match)throw Error('No counters');
  const a=Object.fromEntries([...match[1].matchAll(/(\w+)="([^"]+)"/g)].map(m=>[m[1],+m[2]]));
  return{passed:a.passed,failed:a.failed,total:a.total,skipped:a.total-a.executed,evidence:path.join(dir,file)};
}
const read=p=>JSON.parse(fs.readFileSync('artifacts/'+p,'utf8').replace(/^\ufeff/,''));
const unit=counters('Intech.UnitTests'),integration=counters('Intech.IntegrationTests');
if(unit.passed!==148||integration.passed!==114||unit.failed||integration.failed||unit.skipped||integration.skipped)throw Error('Final test mismatch');
const suites={unit,integration,frontend:{passed:30,failed:0,skipped:0,evidence:'Final Vitest command: 7 files / 30 tests, observed terminal output'},browser:{health:2,core:2,salesAutomationNotificationQA:22,passed:26,failed:0,skipped:0,evidence:'Final Playwright commands: 2 + 2 + 22 passed, observed terminal output'}};
const summary={
  phase:'09',verifiedAt:new Date().toISOString(),acceptance:'PASS LOCAL verified QA scope; full system and Production not accepted',
  baseline:{reportedPass:305,backendPreflightExecuted:{unit:148,integration:105,failed:0,skipped:0}},final:{passed:318,failed:0,skipped:0,suites},newUniqueTests:13,
  defects:{verifiedP0:0,verifiedP1:0,fixedP2:4,openP2:1,openP3Review:2},
  packages:{P090:'PASS LOCAL',P09A:'PASS LOCAL bounded review',P09B:'PASS LOCAL tested coverage',P09C:'PARTIAL',P09D:'PASS LOCAL',P09E:'PASS LOCAL',P09F:'PASS LOCAL subset; full source PARTIAL',P09G:'PASS LOCAL',P09H:'PASS LOCAL contracts; native/device PARTIAL',P09I:'PASS LOCAL characterization',P09J:'PARTIAL',P09K:'PASS LOCAL PostgreSQL/components; full DR PARTIAL',P09L:'PASS LOCAL preparation; UAT PENDING'},
  checks:{lockedRestore:'PASS',build:'PASS 0 warnings/errors',frontendCiTypecheckLintBuild:'PASS',npmAudit:'PASS 0 vulnerabilities',nugetAudit:'PASS 0 vulnerabilities',sourceGitleaks:'PASS',repositoryUtf8PrivacyGuard:'PASS',efModels:'PASS 5 contexts',applicationIdempotentSQL:'PASS',workerAndLegacyCliSmokes:'PASS',apiPublishExclusion:read('phase09-publish-guard.json'),remoteGithubActions:'NOT RUN no HEAD/remote',gitHistoryScan:'NOT RUN no HEAD',actualEmployees:'NOT RUN',externalDelivery:'NOT RUN',businessUat:'PENDING',phase07:'DEFERRED',phase08:'PARTIAL',phase10:'NOT STARTED'},
  actualMigration:{validation:read('phase09-actual-validation.json'),rerun:read('phase09-actual-rerun.json'),reconciliation:read('phase09-actual-reconciliation.json'),previousRestore:read('phase09-restored-reconciliation.json'),newRestore:read('phase09-new-restored-reconciliation.json'),backup:read('phase09-application-backup.json'),backupDuration:read('phase09-application-backup-duration.json'),sourceRedisRequests:0,actualIdentityActivation:false},
  storage:read('phase09-storage-runtime.json'),pwa:read('phase09-native-notification.json'),
  accessibility:{desktop:read('phase09-accessibility-desktop.json'),mobile:read('phase09-accessibility-mobile.json'),independentReview:false,fullWcag:'NOT VERIFIED'},
  performance:{report:'artifacts/phase09-performance.json',syntheticOnly:true,noProductionSla:true,dependenciesRecovery:read('phase09-dependency-recovery.json')},
  preservation:{source:read('phase09-preservation.json'),quiescentDatabases:read('phase09-database-preservation.json'),originalDemoFullFingerprint:'FAIL retained: notifications.policies and reporting.alert_issues; historic causality not proven'},
  demo:read('phase09-demo-health.json'),protectedDataInTrackedReports:false
};
fs.writeFileSync('artifacts/phase09-summary.json',JSON.stringify(summary,null,2));
console.log('PASS: safe machine-readable QA summary generated; 318 unique tests; independent blockers retained.');
