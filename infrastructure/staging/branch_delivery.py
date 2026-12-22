#!/usr/bin/env python3
"""Poll a Private delivery record and replace only an owned environment's app images."""
import base64
import fcntl
import hashlib
import json
import os
import pathlib
import re
import secrets
import sys
import time
import urllib.request

from configure import require, write
from manage import ROOT, PRESERVATION_FIELDS, Project, exclusive, execute, inspect, preservation_value
from production import HISTORY

DIRECTORY = ROOT / 'delivery'
REPOSITORY = 'intech-digital/intech-enterprise-platform'
BRANCHES = {'staging': 'develop', 'production': 'main'}
APPS = ('intech-api', 'intech-worker', 'intech-web', 'intech-nginx')
IMAGES = {'intech-api': 'API_IMAGE', 'intech-web': 'WEB_IMAGE',
          'intech-worker': 'WORKER_IMAGE', 'intech-maintenance': 'MAINTENANCE_IMAGE'}


def hex_id(value, size):
    return isinstance(value, str) and re.fullmatch(f'[a-f0-9]{{{size}}}', value)


def locked_file(path):
    verify_private_file(path)
    return path.read_bytes()


def verify_private_file(path):
    require(path.is_file() and path.resolve() == path and path.stat().st_uid == 0 and path.stat().st_mode & 0o077 == 0)


def replace(target, data):
    require(target.resolve() == target)
    previous = target.stat() if target.exists() else None
    temporary = target.with_name(target.name + '.' + secrets.token_hex(8) + '.tmp')
    try:
        write(temporary, data, previous.st_mode & 0o777 if previous else 0o600)
        if previous:
            os.chown(temporary, previous.st_uid, previous.st_gid)
        os.replace(temporary, target)
    finally:
        if temporary.is_file():
            temporary.unlink()


def github_token():
    credential = json.loads(locked_file(DIRECTORY / 'git-auth.json'))
    if credential.get('kind') == 'fine-grained-token':
        token = locked_file(DIRECTORY / 'github-token').decode().strip()
        require(re.fullmatch(r'github_pat_[A-Za-z0-9_]+', token))
        return token
    require(credential.get('kind') == 'app' and type(credential.get('appId')) is int and
            type(credential.get('installationId')) is int)
    private_key = DIRECTORY / 'github-app.pem'
    verify_private_file(private_key)
    def base64url(data):
        return base64.urlsafe_b64encode(data).rstrip(b'=').decode()
    now = int(time.time())
    header = base64url(b'{"alg":"RS256","typ":"JWT"}')
    claim = base64url(json.dumps({'iss':credential['appId'],'iat':now-30,'exp':now+300}).encode())
    unsigned = (header + '.' + claim).encode()
    signature = execute(['/usr/bin/openssl','dgst','-sha256','-sign',str(private_key)],input=unsigned,timeout=10)
    request = urllib.request.Request(
        'https://api.github.com/app/installations/' + str(credential['installationId']) + '/access_tokens',
        data=json.dumps({'repositories':[REPOSITORY.split('/')[1]],'permissions':{'contents':'read'}}).encode(),
        headers={'Authorization':'Bearer '+unsigned.decode()+'.'+base64url(signature),
                 'Accept':'application/vnd.github+json','X-GitHub-Api-Version':'2022-11-28','Content-Type':'application/json'},
        method='POST')
    class NoRedirect(urllib.request.HTTPRedirectHandler):
        def redirect_request(self, req, fp, code, msg, headers, newurl):
            return None
    with urllib.request.build_opener(NoRedirect()).open(request,timeout=12) as response:
        result=json.load(response)
    require(result['permissions'].get('contents') == 'read' and re.fullmatch(r'[A-Za-z0-9_.-]+', result['token']))
    return result['token']


def git(args):
    env = {'PATH': os.environ['PATH'], 'HOME': str(DIRECTORY), 'GIT_TERMINAL_PROMPT': '0',
           'GIT_SSH_COMMAND': f'/usr/bin/ssh -F {DIRECTORY}/ssh.conf'}
    prefix = ['/usr/bin/git', '--git-dir', str(DIRECTORY / 'repository.git')]
    if (DIRECTORY / 'git-auth.json').is_file():
        requirement = 'https://github.com/' + REPOSITORY + '.git'
        require(execute([*prefix,'remote','get-url','origin'],env,timeout=10).decode().strip() == requirement)
        env.update({'GIT_CONFIG_GLOBAL':'/dev/null','GIT_CONFIG_SYSTEM':'/dev/null',
                    'GIT_ASKPASS':str(DIRECTORY / 'operator' / 'delivery-askpass.sh')})
        if args[0] in ('fetch','ls-remote'):
            env['INTECH_DELIVERY_TOKEN'] = github_token()
        prefix += ['-c','credential.helper=','-c','http.followRedirects=false']
    return execute([*prefix,*args], env, timeout=40).decode()


def synchronize():
    wanted = [f'refs/heads/{name}' for name in (*BRANCHES.values(), 'delivery/staging', 'delivery/production')]
    output = git(['ls-remote', '--refs', 'origin', *wanted])
    refs = dict(line.split('\t')[::-1] for line in output.splitlines())
    require(set(wanted[:2]).issubset(refs) and set(refs).issubset(wanted) and all(hex_id(sha, 40) for sha in refs.values()))
    git(['fetch', '--depth=1', '--no-tags', '--no-recurse-submodules', 'origin',
         *(f'+{ref}:refs/remotes/origin/{ref.removeprefix("refs/heads/")}' for ref in refs)])
    return refs


def verified_request(request, target, commit):
    source = request.get('source')
    require(request.get('repository') == REPOSITORY and request.get('target') == target and
            request.get('branch') == BRANCHES[target] and request.get('commit') == commit and
            hex_id(commit, 40) and hex_id(source, 40) and (target != 'staging' or source == commit))
    require(type(request.get('pull')) is int and request['pull'] > 0 and
            set(request['ci']) == {'foundation', 'packaging'} and all(type(n) is int and n > 0 for n in request['ci'].values()))
    manifest = request['manifest']
    require(manifest.get('gitCommit') == source and manifest.get('version') == 'ci-' + source and
            manifest.get('repository') == 'https://github.com/' + REPOSITORY and manifest.get('productionReady') is False)
    require(manifest['tests']['failed'] == manifest['tests']['skipped'] == 0 and
            manifest['rehearsal']['stagingTls'] is True and manifest['rehearsal']['sessionRecovery'] is True and
            manifest['rehearsal']['productionIsolated'] is True)
    images = manifest['images']
    require(len(images) == len(IMAGES) and {row['name'] for row in images} == set(IMAGES))
    for image in images:
        digest = image['digest']
        require(image['visibility'] == 'private' and image['pull'] == 'PASS' and digest.startswith('sha256:') and
                hex_id(digest[7:], 64) and image['immutable'] == 'ghcr.io/intech-digital/' + image['name'] + '@' + digest)
    return {IMAGES[image['name']]: image['immutable'] for image in images}


def inventory():
    return {row['id']: row for row in inspect(execute(['docker', 'ps', '-aq', '--no-trunc']).decode().splitlines())}


def unchanged(before, after):
    require(before.keys() == after.keys())
    for key, row in before.items():
        require(all(preservation_value(field, row[field]) == preservation_value(field, after[key][field])
                    for field in PRESERVATION_FIELDS))


def verify_historical(config, current, owned):
    baseline_path = ROOT / 'staging' / 'evidence' / 'preservation-rc.6.json'
    payload = locked_file(baseline_path)
    require(hashlib.sha256(payload).hexdigest() == config['preservationSha256'])
    baseline = json.loads(payload)
    original = ROOT / 'existing-systems-baseline.json'
    require(baseline['originalSha256'] == hashlib.sha256(original.read_bytes()).hexdigest())
    historical = {row['id']: row for row in baseline['containers']['output'] if row['project'] not in owned}
    external = {key: row for key, row in current.items() if row['project'] not in owned}
    require(historical.keys() <= external.keys())
    unchanged(historical, {key: external[key] for key in historical})


def verify_runtime(project, migrations):
    project.validate()
    project.health()
    project.runtime()
    database = project.pg_owner(
        "SELECT current_database() || '|' || shobj_description(oid,'pg_database') "
        "FROM pg_database WHERE datname=current_database();").decode().strip()
    require(database == project.database + '|intech-deployment:' + project.instance)
    require(set(migrations) == set(HISTORY))
    for module, table in HISTORY.items():
        require(project.pg_owner(f'SELECT "MigrationId" FROM {table} ORDER BY "MigrationId";')
                .decode().splitlines() == migrations[module])


def read_manifest(project):
    return json.loads((project.directory / 'release-manifest.json').read_bytes())


def verify_recovery(project):
    evidence = project.directory / 'evidence'
    backup = json.loads(locked_file(evidence / 'backup-latest.json'))
    restored = json.loads(locked_file(evidence / 'restore-latest.json'))
    require(backup['status'] == restored['status'] == 'PASS' and
            backup['instance'] == restored['instance'] == project.instance and
            restored['postgresTablesMatched'] > 0 and restored['restoredKeyDecryptsOriginalProof'] is True)


def project_for(target):
    production = target == 'production'
    return Project(ROOT / ('production/runtime' if production else 'staging'), production=production)


def project_images(project):
    return {key: project.variables[key] for key in IMAGES.values()}


def apply(target, request, refs, config, staged_tree):
    production = target == 'production'
    project = project_for(target)
    peer = project_for('staging' if production else 'production')
    with exclusive(project), exclusive(peer):
        current = read_manifest(project)
        desired = request['manifest']
        require(current['migrations'] == desired['migrations'])
        verify_recovery(project)
        verify_runtime(project, current['migrations'])
        verify_runtime(peer, read_manifest(peer)['migrations'])
        project.resource_check()
        before = inventory()
        owned = {project.name: project.instance, peer.name: peer.instance}
        require(all(row['instance'] == owned[row['project']] for row in before.values() if row['project'] in owned))
        verify_historical(config, before, owned)
        preserved = {key: row for key, row in before.items() if row['project'] != project.name}
        if production:
            stage = json.loads(locked_file(DIRECTORY / 'staging-applied.json'))
            require(stage['source'] == request['source'] and stage['tree'] == staged_tree and
                    stage['images'] == refs and project_images(peer) == refs and read_manifest(peer) == desired)
        for ref in refs.values():
            if not production:
                execute(['docker','pull',ref],project.env,timeout=100)
            labels = json.loads(execute(['docker','image','inspect',ref,'--format','{{json .Config.Labels}}'],project.env))
            require(labels.get('org.opencontainers.image.revision') == request['source'] and
                    labels.get('org.opencontainers.image.version') == desired['version'] and
                    labels.get('org.opencontainers.image.source') == desired['repository'])
        project.resource_check()
        source_ref = f'refs/heads/{BRANCHES[target]}'
        require(git(['ls-remote','--refs','origin',source_ref]).split() == [request['commit'], source_ref])

        manifest_file = project.directory / 'release-manifest.json'
        env_file = project.directory / 'release.env'
        old_manifest = locked_file(manifest_file)
        old_env = locked_file(env_file)
        if project_images(project) != refs or current != desired:
            history = project.directory / 'release-history' / secrets.token_hex(16)
            history.mkdir(parents=True, mode=0o700)
            write(history / manifest_file.name, old_manifest)
            write(history / env_file.name, old_env)
            try:
                replace(env_file, ''.join(key+'='+value+'\n' for key, value in {**project.variables, **refs}.items()).encode())
                replace(manifest_file, json.dumps(desired, indent=2).encode())
                updated = project_for(target)
                updated.validate()
                updated.compose('up','-d','--no-deps','--pull','never','--force-recreate','--wait','--wait-timeout','150',*APPS)
                verify_runtime(updated, desired['migrations'])
                unchanged(preserved, {key: row for key, row in inventory().items() if row['project'] != project.name})
            except Exception:
                replace(env_file, old_env)
                replace(manifest_file, old_manifest)
                restored = project_for(target)
                restored.validate()
                restored.compose('up','-d','--no-deps','--pull','never','--force-recreate','--wait','--wait-timeout','150',*APPS)
                verify_runtime(restored, current['migrations'])
                raise
        replace(DIRECTORY / (target+'-applied.json'), json.dumps({
            'commit': request['commit'], 'source': request['source'], 'tree': staged_tree, 'images': refs,
        }).encode())
        print(json.dumps({'status':'PASS','target':target,'sourceCommit':request['source'],'targetCommit':request['commit'],
                          'preservedContainerCount':len(preserved)}), flush=True)


def main():
    config = json.loads(locked_file(DIRECTORY / 'config.json'))
    require(set(config['enabledTargets']).issubset(BRANCHES) and hex_id(config['preservationSha256'], 64))
    with (DIRECTORY / 'poll.lock').open('a') as lock:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        upstream = synchronize()
        for target, branch in BRANCHES.items():
            ref = upstream.get('refs/heads/delivery/' + target)
            commit = upstream.get('refs/heads/' + branch)
            if target not in config['enabledTargets'] or not ref or not commit:
                continue
            request = json.loads(git(['show', ref + ':delivery.json']))
            if request.get('commit') != commit:
                continue
            refs = verified_request(request, target, commit)
            tree = git(['show','-s','--format=%T',commit]).strip()
            receipt = DIRECTORY / (target + '-applied.json')
            if receipt.exists() and json.loads(locked_file(receipt)).get('commit') == commit:
                continue
            apply(target, request, refs, config, tree)


if __name__ == '__main__':
    try:
        main()
    except Exception as error:
        trace = sys.exc_info()[2]
        while trace.tb_next:
            trace = trace.tb_next
        print(json.dumps({'status':'REFUSED','errorClass':type(error).__name__,
                          'operator':pathlib.Path(trace.tb_frame.f_code.co_filename).name,'line':trace.tb_lineno}), file=sys.stderr)
        sys.exit(2)
