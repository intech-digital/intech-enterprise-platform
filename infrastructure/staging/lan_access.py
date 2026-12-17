#!/usr/bin/env python3
"""Enable approved LAN/VPN test access on owned Staging only; preserve prior files."""
import argparse,copy,hashlib,ipaddress,json,os,pathlib,secrets,shutil,socket,sys
from access import lan_receipt,render_gateway
from configure import openssl,require,write
from manage import Project,ROOT,exclusive,execute

def replace(path,content):
    require(path.is_file() and not path.is_symlink());metadata=path.stat();temporary=path.with_name(path.name+'.lan-'+secrets.token_hex(16))
    write(temporary,content,metadata.st_mode&0o777)
    os.chown(temporary,metadata.st_uid,metadata.st_gid);os.replace(temporary,path)

def enable(project,address,networks):
    require(not project.local and project.access['mode']=='LoopbackTls')
    require(json.loads((project.directory/'release-manifest.json').read_text())['version']=='v0.1.0-rc.3')
    value={'approved':True,'mode':'LanTls','instance':project.instance,'machineIdSha256':project.state['machineIdSha256'],'address':address,'sourceNetworks':networks}
    access=lan_receipt(value,project.instance,project.state['machineIdSha256'])
    assigned=json.loads(execute(['ip','-j','-4','address','show']).decode())
    require(any(info.get('local')==address for interface in assigned if interface['ifname']!='lo' for info in interface.get('addr_info',[])))
    with socket.socket() as probe:probe.bind((address,18081))
    project.validate();project.preserved();project.resource_check();project.runtime()
    history=project.directory/'access-history'/secrets.token_hex(16);history.mkdir(parents=True,mode=0o700)
    names=['config.json','migration-config.json','gateway.conf','gateway.crt'];original={}
    for name in names:
        target=project.private/name;require(target.is_file() and not target.is_symlink());original[name]=target.read_bytes();shutil.copy2(target,history/name)
    write(history/'before-sha256.json',json.dumps({name:hashlib.sha256(data).hexdigest() for name,data in original.items()}))
    key_hash=hashlib.sha256((project.private/'gateway.key').read_bytes()).hexdigest()
    csr=history/'gateway-lan.csr';cert=history/'gateway-lan.crt';ext=history/'gateway-lan.ext'
    write(ext,'basicConstraints=critical,CA:FALSE\nkeyUsage=critical,digitalSignature,keyEncipherment\nextendedKeyUsage=serverAuth\nsubjectKeyIdentifier=hash\nauthorityKeyIdentifier=keyid:always,issuer\nsubjectAltName=DNS:localhost,IP:'+address+'\n')
    openssl('req','-new','-key',project.private/'gateway.key','-out',csr,'-subj','/CN=INTECH Staging LAN')
    openssl('x509','-req','-in',csr,'-CA',project.private/'ca.crt','-CAkey',project.private/'ca.key','-set_serial','0x'+secrets.token_hex(16),'-out',cert,'-days','90','-sha256','-extfile',ext)
    for kind,host in [('-verify_hostname','localhost'),('-verify_ip',address)]:openssl('verify','-x509_strict','-purpose','sslserver',kind,host,'-CAfile',project.private/'ca.crt',cert)
    require(hashlib.sha256((project.private/'gateway.key').read_bytes()).hexdigest()==key_hash)
    overlay=project.directory/'lan.overlay.yaml';receipt=project.directory/'lan-access.json';require(not overlay.exists() and not receipt.exists())
    template=(pathlib.Path(__file__).parent.parent/'release/proxy.https.conf.template').read_text()
    gateway=render_gateway(template,access,str(ipaddress.ip_network(project.variables['INGRESS_SUBNET']).network_address+1))
    changed=False
    try:
        project.compose('stop','--timeout','30','intech-nginx');changed=True
        for name in ['config.json','migration-config.json']:
            config=json.loads(original[name]);config['AllowedHosts']=access['allowedHosts'];config['Deployment'].update({'AccessMode':'LanTls','PublicOrigin':access['origin'],'LanAccessApproved':True,'LanAddress':address})
            replace(project.private/name,json.dumps(config,indent=2))
        replace(project.private/'gateway.conf',gateway);replace(project.private/'gateway.crt',cert.read_bytes())
        write(overlay,(pathlib.Path(__file__).parent/'lan.overlay.yaml').read_bytes());write(receipt,json.dumps(value,indent=2))
        current=Project(project.directory);current.validate();current.compose('up','-d','--no-deps','--force-recreate','--wait','--wait-timeout','120','intech-api','intech-worker')
        current.compose('up','-d','--no-deps','--force-recreate','--wait','--wait-timeout','120','intech-nginx');current.health();current.runtime();current.preserved()
        report={'status':'PASS','mode':'LanTls','loopbackRetained':True,'publicInternetBinding':False,'sourceNetworkAllowlist':True,'gatewayKeyUnchanged':True,'priorFilesPreserved':True,'databaseMigrationsRun':False,'credentialsReset':False,'sharedInfrastructureModified':False}
        current.record('lan-access',report);return report
    except Exception:
        if changed:
            for name,data in original.items():replace(project.private/name,data)
            for target in [receipt,overlay]:
                if target.exists():require(not target.is_symlink());target.unlink()
            restored=Project(project.directory);restored.validate();restored.compose('up','-d','--no-deps','--force-recreate','--wait','--wait-timeout','120','intech-api','intech-worker','intech-nginx');restored.health();restored.runtime();restored.preserved();restored.record('lan-access',{'status':'REFUSED','previousLoopbackConfigurationRestored':True})
        raise

if __name__=='__main__':
    parser=argparse.ArgumentParser();parser.add_argument('--address',required=True);parser.add_argument('--source-network',action='append',required=True);args=parser.parse_args()
    try:
        project=Project(ROOT/'staging')
        with exclusive(project):report=enable(project,args.address,args.source_network)
        print(json.dumps(report))
    except Exception:print('REFUSED: LAN access not accepted; private evidence retained; inspect current state before retry.',file=sys.stderr);sys.exit(2)
