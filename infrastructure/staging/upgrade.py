#!/usr/bin/env python3
"""Replace only reviewed owned Staging binaries; never migrate/reset application data."""
import argparse,hashlib,json,os,pathlib,re,secrets,shutil,sys
from configure import require,write
from manage import Project,ROOT,exclusive,execute

KEYS={'intech-api':'API_IMAGE','intech-web':'WEB_IMAGE','intech-worker':'WORKER_IMAGE','intech-maintenance':'MAINTENANCE_IMAGE'}
APPROVED_UPGRADES={
    ('v0.1.0-rc.2','v0.1.0-rc.3'):{'LoopbackTls'},
    ('v0.1.0-rc.3','v0.1.0-rc.4'):{'LoopbackTls','LanTls'},
    ('v0.1.0-rc.4','v0.1.0-rc.6'):{'LoopbackTls','LanTls'},
}

def candidate(manifest,current,sha):
    require(re.fullmatch('[a-f0-9]{40}',sha) and manifest.get('gitCommit')==sha and (current.get('version'),manifest.get('version')) in APPROVED_UPGRADES and manifest.get('productionReady') is False)
    require(manifest.get('repository')=='https://github.com/intech-digital/intech-enterprise-platform' and manifest.get('migrations')==current['migrations'])
    images=manifest['images'];require(len(images)==4 and {image['name'] for image in images}==set(KEYS))
    refs={}
    for image in images:
        name=image['name'];require(image.get('visibility')=='private' and image.get('pull')=='PASS' and re.fullmatch('sha256:[a-f0-9]{64}',image['digest']))
        require(image['immutable']=='ghcr.io/intech-digital/'+name+'@'+image['digest']);refs[KEYS[name]]=image['immutable']
    return refs

def upgrade(project,file,sha,digest):
    require(not project.local)
    require(file.is_file() and not file.is_symlink() and file.resolve().is_relative_to(ROOT/'releases') and hashlib.sha256(file.read_bytes()).hexdigest()==digest)
    project.validate();project.preserved();project.runtime();project.resource_check()
    manifest_path=project.directory/'release-manifest.json';env_path=project.directory/'release.env'
    manifest_bytes=manifest_path.read_bytes();env_bytes=env_path.read_bytes();current=json.loads(manifest_bytes)
    manifest=json.loads(file.read_bytes());refs=candidate(manifest,current,sha)
    require(project.access['mode'] in APPROVED_UPGRADES[(current['version'],manifest['version'])])
    for ref in refs.values():
        execute(['docker','pull',ref],project.env,timeout=240)
        labels=json.loads(execute(['docker','image','inspect',ref,'--format','{{json .Config.Labels}}'],project.env))
        require(labels.get('org.opencontainers.image.revision')==sha and labels.get('org.opencontainers.image.source')==manifest['repository'] and labels.get('org.opencontainers.image.version')==manifest['version'])
    project.resource_check();history=project.directory/'release-history'/secrets.token_hex(16);history.mkdir(mode=0o700,parents=True)
    for path in [manifest_path,env_path]:require(not path.is_symlink());shutil.copy2(path,history/path.name)
    def replace(path,data):
        metadata=path.stat();temporary=path.with_name(path.name+'.upgrade-'+secrets.token_hex(16));write(temporary,data,metadata.st_mode&0o777);os.chown(temporary,metadata.st_uid,metadata.st_gid);os.replace(temporary,path)
    try:
        project.compose('stop','--timeout','30','intech-nginx')
        values={**project.variables,**refs};replace(env_path,''.join(key+'='+value+'\n' for key,value in values.items()));replace(manifest_path,file.read_bytes())
        updated=Project(project.directory);updated.validate();updated.compose('up','-d','--no-deps','--force-recreate','--wait','--wait-timeout','150','intech-api','intech-worker','intech-web','intech-nginx');updated.health();updated.runtime();updated.preserved()
        report={'status':'PASS','version':manifest['version'],'sourceCommit':sha,'previousReleaseFilesPreserved':True,'databaseMigrationsRun':False,'accountsReset':False,'volumesReplaced':False,'sharedInfrastructureModified':False};updated.record('candidate-upgrade',report);return report
    except Exception:
        replace(env_path,env_bytes);replace(manifest_path,manifest_bytes)
        restored=Project(project.directory);restored.validate();restored.compose('up','-d','--no-deps','--force-recreate','--wait','--wait-timeout','150','intech-api','intech-worker','intech-web','intech-nginx');restored.health();restored.runtime();restored.preserved();restored.record('candidate-upgrade',{'status':'REFUSED','previousCandidateRestored':True,'accessMode':restored.access['mode']});raise

if __name__=='__main__':
    parser=argparse.ArgumentParser();parser.add_argument('--manifest',required=True);parser.add_argument('--source-sha',required=True);parser.add_argument('--manifest-sha256',required=True);args=parser.parse_args()
    try:
        project=Project(ROOT/'staging')
        with exclusive(project):report=upgrade(project,pathlib.Path(args.manifest),args.source_sha,args.manifest_sha256)
        print(json.dumps(report))
    except Exception:print('REFUSED: candidate upgrade not accepted; inspect private evidence before retry.',file=sys.stderr);sys.exit(2)
