#!/usr/bin/env python3
"""Run one authorized backup/restore in a bounded environment-specific scope."""
import argparse,json,re,secrets,subprocess,sys
from manage import Project,ROOT,require

def scope_command(unit,arguments):
    require(re.fullmatch(r'intech-(?:staging|production)-maintenance-[a-f0-9]{32}\.scope',unit))
    return ['systemd-run','--scope','--quiet','--collect','--unit='+unit,'--property=CPUQuota=10%','--property=CPUQuotaPeriodSec=100ms','--property=MemoryMax=512M','--property=MemorySwapMax=0','--property=TasksMax=128','--property=RuntimeMaxSec=240s','--',*arguments]

def main():
    parser=argparse.ArgumentParser();parser.add_argument('operation',choices=['backup','restore']);parser.add_argument('--production',action='store_true');args=parser.parse_args()
    try:
        project=Project(ROOT/'production'/'runtime' if args.production else ROOT/'staging',production=args.production)
        project.validate();project.preserved()
        profile='production' if args.production else 'staging'
        unit='intech-'+profile+'-maintenance-'+secrets.token_hex(16)+'.scope'
        command=scope_command(unit,['python3',str(__file__.replace('run_recovery.py','recovery.py')),args.operation,*(['--production'] if args.production else [])])
        result=subprocess.run(command,capture_output=True,timeout=260)
        sys.stdout.buffer.write(result.stdout);sys.stderr.buffer.write(result.stderr)
        return result.returncode
    except Exception as error:
        print(json.dumps({'status':'REFUSED','operation':'bounded-recovery','errorClass':type(error).__name__}));return 2

if __name__=='__main__':sys.exit(main())
