#!/usr/bin/env python3
"""Enable or roll back the one-account Apple Push pilot on the owned Production gateway."""
import argparse
import ipaddress
import json
import os
import pathlib
import socket
import ssl
import stat
import sys
import tempfile
import uuid

from configure import Refused, require
from manage import ROOT, Project, exclusive, execute

APPLE = 'web.push.apple.com'
MARKER = '# BEGIN INTECH APPLE PUSH PILOT'
END = '# END INTECH APPLE PUSH PILOT\n'
CRL_MARKER = '  # BEGIN INTECH APPLE CERTIFICATE STATUS'
CRL_END = '  # END INTECH APPLE CERTIFICATE STATUS\n'
PILOT_SETTING = 'ApplePilotUserId'


def replace(path, content):
    require(path.is_file() and path.resolve() == path)
    current = path.stat()
    fd, temporary = tempfile.mkstemp(dir=path.parent)
    with os.fdopen(fd, 'wb') as stream:
        os.fchown(stream.fileno(), current.st_uid, current.st_gid)
        os.fchmod(stream.fileno(), stat.S_IMODE(current.st_mode))
        stream.write(content)
        stream.flush()
        os.fsync(stream.fileno())
    os.replace(temporary, path)


def configured_gateway(config, gateway, sources, enabled):
    for marker, end in ((MARKER, END), (CRL_MARKER, CRL_END)):
        if marker in config:
            require(config.count(marker) == config.count(end) == 1)
            before, tail = config.split(marker)
            _, after = tail.split(end)
            config = before + after
    if not enabled:
        return config
    require(config.endswith('\n') and config.count('http {\n') == 1)
    crl = f"""{CRL_MARKER}
  server {{
    listen {gateway}:8445;
    allow {sources};
    deny all;
    access_log off;
    proxy_connect_timeout 4s;
    proxy_read_timeout 6s;
    proxy_pass_request_headers off;
    proxy_pass_request_body off;
    proxy_set_header Content-Length '';
    if ($request_method != GET) {{ return 405; }}
    location = /apsecca11g1.crl {{
      if ($host != crl.apple.com) {{ return 421; }}
      proxy_pass http://crl.apple.com/apsecca11g1.crl;
    }}
    location = /COMODOECCCertificationAuthority.crl {{
      if ($host != crl.comodoca.com) {{ return 421; }}
      proxy_pass http://crl.comodoca.com/COMODOECCCertificationAuthority.crl;
    }}
    location / {{ return 404; }}
  }}
{CRL_END}"""
    config = config.replace('http {\n', 'http {\n' + crl, 1)
    return config + f"""{MARKER}
stream {{
    access_log off;
    resolver 127.0.0.11 valid=60s ipv6=off;
    resolver_timeout 3s;
    server {{
        listen {gateway}:8444;
        allow {sources};
        deny all;
        set $apple_push {APPLE}:443;
        proxy_pass $apple_push;
        proxy_connect_timeout 5s;
        proxy_timeout 20s;
    }}
}}
{END}"""


def test_relay(api, proxy):
    pid = execute(['docker', 'inspect', '--format', '{{.State.Pid}}', api]).decode().strip()
    require(pid.isdecimal() and int(pid) > 1)
    check = (
        'import socket,ssl,sys; '
        's=socket.create_connection((sys.argv[1],8444),timeout=6); '
        'ssl.create_default_context().wrap_socket(s,server_hostname=sys.argv[2]).close()'
    )
    execute(['nsenter', '-t', pid, '-n', sys.executable, '-c', check, str(proxy), APPLE], timeout=12)
    check_crls = """
import sys, urllib.request
urls = ('http://crl.apple.com/apsecca11g1.crl', 'http://crl.comodoca.com/COMODOECCCertificationAuthority.crl')
opener = urllib.request.build_opener(urllib.request.ProxyHandler({'http': f'http://{sys.argv[1]}:8445'}))
for url in urls:
    with opener.open(url, timeout=7) as response:
        data = response.read(524289)
        if response.status != 200 or response.geturl() != url or not (0 < len(data) <= 524288):
            raise RuntimeError('Certificate status relay unavailable')
"""
    execute(['nsenter', '-t', pid, '-n', sys.executable, '-c', check_crls, str(proxy)], timeout=17)


def pilot_account(project):
    result = project.pg_owner(
        """SELECT "Id" FROM identity.users
           WHERE "NormalizedUsername"='ADMIN' AND "Role"='director'
           AND "Active" AND NOT "MustChangePassword";"""
    ).decode().splitlines()
    require(len(result) == 1)
    return str(uuid.UUID(result[0]))


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('operation', choices=('enable', 'disable'))
    parser.add_argument('revision')
    args = parser.parse_args()
    enabled = args.operation == 'enable'
    require(len(args.revision) == 40 and all(c in '0123456789abcdef' for c in args.revision))
    project = Project(ROOT / 'production/runtime', production=True)
    with exclusive(project):
        project.validate()
        project.health()
        running = {item['service']: item for item in project.runtime()}
        config_path = project.private / 'config.json'
        gateway_path = project.private / 'gateway.conf'
        before_config, before_gateway = config_path.read_bytes(), gateway_path.read_bytes()
        config = json.loads(before_config)
        settings = config['Notifications']
        require(settings['Transport'] == 'Disabled' and settings['WorkerEnabled'] is False)
        proxy = ipaddress.IPv4Address(project.state['trustedProxy'])
        sources = ipaddress.IPv4Network(project.state['edgeDynamicRange'])
        require(proxy == ipaddress.IPv4Address(config['Deployment']['TrustedProxy']) and proxy not in sources and sources.is_private)
        if enabled:
            for service in ('intech-api', 'intech-web', 'intech-nginx'):
                revision = execute(['docker', 'image', 'inspect', running[service]['image'], '--format',
                                    '{{index .Config.Labels "org.opencontainers.image.revision"}}']).decode().strip()
                require(revision == args.revision)
            require(project.pg_owner(
                "SELECT has_table_privilege('intech_app','audit.events','SELECT') "
                "AND has_table_privilege('intech_app','audit.events','INSERT') "
                "AND has_table_privilege('intech_app','notifications.subscriptions','SELECT') "
                "AND has_table_privilege('intech_app','notifications.subscriptions','INSERT') "
                "AND has_table_privilege('intech_app','notifications.subscriptions','UPDATE');"
            ).strip() == b't')
            with socket.create_connection((APPLE, 443), timeout=6) as tcp:
                with ssl.create_default_context().wrap_socket(tcp, server_hostname=APPLE):
                    pass
            settings[PILOT_SETTING] = pilot_account(project)
        elif PILOT_SETTING in settings:
            del settings[PILOT_SETTING]
        gateway = configured_gateway(before_gateway.decode(), proxy, sources, enabled).encode()
        gateway_id = running['intech-nginx']['id']
        execute(['docker', 'exec', '-i', gateway_id, 'sh', '-c',
                 'umask 077; cat >/tmp/apple-pilot-nginx.conf && nginx -t -c /tmp/apple-pilot-nginx.conf; result=$?; rm -f /tmp/apple-pilot-nginx.conf; exit $result'],
                input=gateway)

        def restart():
            project.compose('up', '-d', '--no-deps', '--pull', 'never', '--force-recreate',
                            '--wait', '--wait-timeout', '120', 'intech-api', 'intech-nginx')
            project.health()
            return {item['service']: item for item in project.runtime()}

        changed = gateway != before_gateway or settings.get(PILOT_SETTING) != json.loads(before_config)['Notifications'].get(PILOT_SETTING)
        if changed:
            try:
                replace(gateway_path, gateway)
                replace(config_path, json.dumps(config, indent=2).encode() + b'\n')
                running = restart()
                if enabled:
                    test_relay(running['intech-api']['id'], proxy)
            except Exception:
                replace(gateway_path, before_gateway)
                replace(config_path, before_config)
                restart()
                raise
        elif enabled:
            test_relay(running['intech-api']['id'], proxy)
        print(json.dumps({'status': 'PASS', 'applePushPilot': enabled, 'relayTlsVerified': enabled}))


if __name__ == '__main__':
    try:
        main()
    except (Refused, OSError, ValueError, KeyError, RuntimeError, TimeoutError) as error:
        trace = sys.exc_info()[2]
        while trace.tb_next:
            trace = trace.tb_next
        print(json.dumps({'status': 'REFUSED', 'errorClass': type(error).__name__,
                          'operator': pathlib.Path(trace.tb_frame.f_code.co_filename).name,
                          'line': trace.tb_lineno}), file=sys.stderr)
        sys.exit(2)
