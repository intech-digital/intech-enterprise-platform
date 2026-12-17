#!/usr/bin/env python3
"""Run one authorized synthetic Staging backup/restore in a bounded transient scope."""
import argparse,json,re,secrets,subprocess,sys
from manage import Project,ROOT,require

def scope_command(unit,arguments):
    require(re.fullmatch(r'intech-staging-maintenance-[a-f0-9]{32}\.scope',unit))
    return ['systemd-run','--scope','--quiet','--collect','--unit='+unit,'--property=CPUQuota=10%','--property=CPUQuotaPeriodSec=100ms','--property=MemoryMax=512M','--property=MemorySwapMax=0','--property=TasksMax=128','--property=RuntimeMaxSec=240s','--',*arguments]

def main():
    parser=argparse.ArgumentParser();parser.add_argument('operation',choices=['backup','restore']);args=parser.parse_args()
    try:
        project=Project(ROOT/'staging');project.validate();project.preserved()
        unit='intech-staging-maintenance-'+secrets.token_hex(16)+'.scope'
        command=scope_command(unit,['python3',str(ROOT/'scripts/staging/recovery.py'),args.operation])
        result=subprocess.run(command,capture_output=True,timeout=260)
        sys.stdout.buffer.write(result.stdout);sys.stderr.buffer.write(result.stderr)
        return result.returncode
    except Exception as error:
        print(json.dumps({'status':'REFUSED','operation':'bounded-recovery','errorClass':type(error).__name__}));return 2

if __name__=='__main__':sys.exit(main())
