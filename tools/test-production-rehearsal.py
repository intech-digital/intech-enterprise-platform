"""Exercise Production flags with a disposable, isolated schema-only stack."""
import json
import os
import pathlib
import re
import secrets
import sys

ROOT = pathlib.Path(__file__).resolve().parents[1]
sys.path.insert(0,str(ROOT/'infrastructure'/'staging'))
from configure import configure, require
from manage import Project, execute
from networking import choose, occupied
from production import DEPENDENCIES, RELEASE_IMAGES, SERVICES, HISTORY


MIGRATION_PROJECTS = {'core': 'Intech.BuildingBlocks', 'sales': 'Intech.Sales', 'notifications': 'Intech.Notifications'}


def migration_inventory(project):
    applied = {}
    for module, table in HISTORY.items():
        directory = ROOT / 'src' / 'backend' / MIGRATION_PROJECTS[module] / 'Migrations'
        expected = sorted(identifier for source in directory.glob('*.cs')
                          for identifier in re.findall(r'\[Migration\("([^"]+)"\)\]', source.read_text(encoding='utf-8-sig')))
        applied[module] = project.pg_owner(f'SELECT "MigrationId" FROM {table} ORDER BY "MigrationId";').decode().splitlines()
        require(bool(expected) and applied[module] == expected)
    return applied


def main():
    # Align the file ownership of bind-mounted TLS/DB credentials with the
    # runtime service UIDs, as in the existing Linux Staging rehearsal.
    if os.name != 'nt':
        require(os.geteuid()==0)
    instance=secrets.token_hex(16)
    directory=ROOT/'.local'/'phase10'/('production-'+instance)
    directory.parent.mkdir(parents=True,exist_ok=True)
    require(not execute(['docker','ps','-q','--filter','label=com.docker.compose.project=intech-production']).strip())
    nets=choose(occupied())
    configure(directory,instance,nets['edgeSubnet'],nets['dataSubnet'],nets['ingressSubnet'],local=True,production=True)
    tag=os.environ.get('INTECH_PRODUCTION_REHEARSAL_TAG','v0.1.0-rc.1')
    require(tag in ('v0.1.0-rc.1','production-isolated-rehearsal'))
    refs={key:'intech-local/'+name+':'+tag for name,key in RELEASE_IMAGES.items()}
    for key,tag in zip(DEPENDENCIES,('postgres:17.12-patched','redis:7.4.12-patched','storage:rustfs1.0.7-patched'),strict=True):
        refs[key]=execute(['docker','image','inspect','intech-local/intech-'+tag,'--format','{{.Id}}']).decode().strip()
    with (directory/'release.env').open('a') as stream:stream.writelines(f'{key}={value}\n' for key,value in refs.items())
    project=Project(directory,local=True,production=True)
    try:
        project.validate();project.network_check()
        project.compose('up','-d','--pull','never','--wait','--wait-timeout','150',*SERVICES)
        status=project.maintenance('migrate')
        project.revoke_history_writes()
        applied = migration_inventory(project)
        require([status[key] for key in ('coreMigrations','salesMigrations','notificationMigrations')]
                == [len(applied[module]) for module in ('core', 'sales', 'notifications')])
        require(all(status[key]==0 for key in ('users','customers','opportunities')))
        for table in HISTORY.values():
            grant=project.pg_owner("SELECT has_table_privilege('intech_app', '"+table+"', 'INSERT');").decode().strip()
            require(grant=='f')
        storage=project.maintenance('storage-smoke')['storage']
        require(storage['AnonymousDenied'] is True and storage['TestObjectRemoved'] is True)
        fingerprint=project.maintenance('storage-fingerprint')['storage']
        require(fingerprint['Objects']==0)
        project.compose('up','-d','--pull','never','--wait','--wait-timeout','150')
        project.health()
        running=project.runtime()
        require(len(running)==7)
        evidence={'status':'PASS','environment':'Production','disposable':True,'services':len(running),
                  'coreMigrations':status['coreMigrations'],'salesMigrations':status['salesMigrations'],
                  'notificationMigrations':status['notificationMigrations'],'migrations':applied,'businessRows':0,
                  'anonymousStorageDenied':True,'temporaryObjectRemoved':True,'loopbackPort':18080}
        (ROOT/'artifacts').mkdir(exist_ok=True)
        (ROOT/'artifacts'/'production-rehearsal.json').write_text(json.dumps(evidence),encoding='utf-8')
        print(json.dumps(evidence))
    finally:
        if project.containers():project.compose('stop','--timeout','15')


if __name__=='__main__':
    try:main()
    except Exception as error:
        import traceback
        frames=[{'file':pathlib.Path(item.filename).name,'line':item.lineno}
                for item in traceback.extract_tb(error.__traceback__)]
        print(json.dumps({'status':'FAIL','errorClass':type(error).__name__,'frames':frames}),file=sys.stderr)
        sys.exit(2)
