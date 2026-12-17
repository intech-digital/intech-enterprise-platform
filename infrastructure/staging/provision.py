#!/usr/bin/env python3
"""Provision only the approved new project root; no daemon or shared-service changes."""
import hashlib,json,os,pathlib,subprocess,time
ROOT=pathlib.Path('/opt/intech-enterprise-platform')
def provision(approval):
    if os.name!='posix' or os.geteuid()!=0:raise RuntimeError('root_required')
    machine=hashlib.sha256(pathlib.Path('/etc/machine-id').read_bytes().strip()).hexdigest()
    if approval.get('machineIdSha256')!=machine or approval.get('expectedHostname')!=os.uname().nodename or approval.get('operator')!=os.environ.get('SUDO_USER'):raise RuntimeError('identity_mismatch')
    if approval.get('stagingApproved') is not True or approval.get('resourceBudgetApproved') is not True or approval.get('budget')!={'cpu':4,'memoryGiB':8,'storageGiB':40}:raise RuntimeError('budget_not_approved')
    if ROOT.exists() or ROOT.is_symlink() or ROOT.resolve()!=ROOT:raise RuntimeError('existing_root_requires_review')
    uid=int(os.environ['SUDO_UID']);gid=int(os.environ['SUDO_GID']);ROOT.mkdir(mode=0o700);os.chown(ROOT,uid,gid)
    for relative in ['scripts','scripts/staging','scripts/release','production','data','data/staging','data/production','backups','backups/staging','backups/production','releases','logs','docs']:
        directory=ROOT/relative;directory.mkdir(mode=0o700);os.chown(directory,uid,gid)
    approval={**approval,'provisionedAt':time.time(),'dockerEngineId':subprocess.check_output(['docker','info','--format','{{.ID}}'],text=True).strip()}
    fd=os.open(ROOT/'approval.json',os.O_WRONLY|os.O_CREAT|os.O_EXCL,0o600)
    with os.fdopen(fd,'w') as f:json.dump(approval,f,indent=2)
    os.chown(ROOT/'approval.json',uid,gid)
    return {'status':'PASS','directoriesProvisioned':14,'productionStarted':False,'sharedInfrastructureModified':False}
