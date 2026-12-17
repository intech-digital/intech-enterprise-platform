"""Explicit project-owned LAN access; loopback remains the default."""
import ipaddress,json
from configure import require

PRIVATE=[ipaddress.ip_network(value) for value in ['10.0.0.0/8','172.16.0.0/12','192.168.0.0/16']]
VPN=ipaddress.ip_network('100.64.0.0/10')

def lan_receipt(value,instance,machine):
    require(value.get('approved') is True and value.get('mode')=='LanTls' and value.get('instance')==instance and value.get('machineIdSha256')==machine)
    address=ipaddress.ip_address(value['address']);require(address.version==4 and any(address in net for net in PRIVATE))
    networks=[ipaddress.ip_network(item,strict=True) for item in value['sourceNetworks']]
    require(bool(networks) and len(networks)==len(set(networks)) and len(networks)<=8)
    require(all(net.version==4 and (net.prefixlen>=16 and any(net.subnet_of(allowed) for allowed in PRIVATE) or net.subnet_of(VPN)) for net in networks))
    require(any(address in net for net in networks))
    return {'mode':'LanTls','address':str(address),'origin':'https://'+str(address)+':18081','allowedHosts':str(address)+';localhost','sourceNetworks':[str(net) for net in networks],'bindings':['127.0.0.1',str(address)]}

def read_access(directory,state):
    receipt=directory/'lan-access.json'
    if not receipt.exists():return {'mode':'LoopbackTls','origin':'https://localhost:18081','allowedHosts':'localhost','bindings':['127.0.0.1']}
    require(not receipt.is_symlink())
    return lan_receipt(json.loads(receipt.read_text()),state['instance'],state['machineIdSha256'])

def render_gateway(template,access,ingress_gateway):
    address=ipaddress.ip_address(access['address']);require(access['mode']=='LanTls' and any(address in net for net in PRIVATE))
    gateway=ipaddress.ip_address(ingress_gateway);require(gateway.version==4 and any(gateway in net for net in PRIVATE))
    template=template.replace('worker_processes auto;','worker_processes 1;')
    template=template.replace('http {','http {\n  map $host $approved_host { default 0; localhost 1; '+str(address)+' 1; }',1)
    template=template.replace("if ($host != '${PUBLIC_HOST}') { return 444; }","if ($approved_host = 0) { return 444; }")
    template=template.replace('server_name ${PUBLIC_HOST};','server_name '+str(address)+' localhost;')
    template=template.replace('proxy_set_header Host ${PUBLIC_HOST};','proxy_set_header Host $host;')
    rules='\n'.join('    allow '+str(ipaddress.ip_network(net,strict=True))+';' for net in access['sourceNetworks'])
    template=template.replace('listen 8443 ssl;','listen 8443 ssl;\n    allow 127.0.0.1;\n    allow '+str(gateway)+';\n'+rules+'\n    deny all;')
    return template.replace('${PUBLIC_HOST}',str(address)+':18081')
