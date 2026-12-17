#!/usr/bin/env python3
"""Select unused RFC1918 subnets from actual Docker pools and host routes."""
import ipaddress, json, os, subprocess, sys
def run(args):return subprocess.check_output(args,text=True,stderr=subprocess.DEVNULL).strip()
def occupied(excluded_names=None,excluded_devs=None):
    excluded_names=set(excluded_names or []);excluded_devs=set(excluded_devs or [])
    result=[];ids=run(['docker','network','ls','-q']).splitlines()
    if ids:
        for line in run(['docker','network','inspect','--format','{{json .Name}}|{{json .IPAM.Config}}',*ids]).splitlines():
            name,configs=line.split('|',1)
            if json.loads(name) in excluded_names:continue
            for item in json.loads(configs) or []:
                if item.get('Subnet'):result.append(ipaddress.ip_network(item['Subnet'],strict=False))
    if os.name=='nt':
        routes=json.loads(run(['powershell.exe','-NoProfile','-Command','Get-NetRoute -AddressFamily IPv4 | Select-Object -ExpandProperty DestinationPrefix | ConvertTo-Json -Compress']))
        routes=[routes] if isinstance(routes,str) else routes
    else:routes=[r.get('dst') for r in json.loads(run(['ip','-j','route','show','table','all'])) if r.get('dev') not in excluded_devs]
    for route in routes:
        if not route or route in ['default','0.0.0.0/0','::/0']:continue
        try:result.append(ipaddress.ip_network(route,strict=False))
        except ValueError:continue
    return result
def choose(existing):
    selected=[]
    candidates=[f'10.{second}.{third}.0/24' for second in [250,251,252,253] for third in range(0,256)]
    candidates += [f'172.{second}.{third}.0/24' for second in range(28,32) for third in range(0,256)]
    for value in candidates:
        candidate=ipaddress.ip_network(value)
        if all(candidate.version!=other.version or not candidate.overlaps(other) for other in [*existing,*selected]):selected.append(candidate)
        if len(selected)==3:return {'edgeSubnet':str(selected[0]),'dataSubnet':str(selected[1]),'ingressSubnet':str(selected[2])}
    raise ValueError('No unused reviewed private subnet set')
def validate_proxy_reservation(edge,dynamic,proxy):
    edge=ipaddress.ip_network(edge);dynamic=ipaddress.ip_network(dynamic);proxy=ipaddress.ip_address(proxy)
    if not dynamic.subnet_of(edge) or proxy not in edge or proxy in dynamic:raise ValueError('Proxy address is not reserved outside dynamic allocation')
if __name__=='__main__':
    try:print(json.dumps(choose(occupied())))
    except Exception:print('REFUSED: network inventory or free subnet selection unavailable.',file=sys.stderr);sys.exit(2)
