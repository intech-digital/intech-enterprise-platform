import importlib.util,ipaddress,pathlib,re,sys,unittest,tempfile,secrets,types,json,copy,subprocess,os
from unittest.mock import patch,Mock
root=pathlib.Path(__file__).resolve().parents[1];sys.path.insert(0,str(root/'infrastructure/staging'))
from configure import STAGING_SCHEMAS,certificate_authority,tls,openssl
from networking import choose,validate_proxy_reservation
from recovery import crypt,maintenance_limits
from manage import Project
from configure import Refused
import restore_runtime
from prepare_baseline_rc6 import observed_drift

class StagingConfigurationTests(unittest.TestCase):
    def test_host_recovery_scope_requires_actual_bounded_cgroup(self):
        with tempfile.TemporaryDirectory(prefix='intech-cgroup-') as d:
            base=pathlib.Path(d);group='/intech-staging-maintenance-'+'a'*32+'.scope';directory=base/group.lstrip('/');directory.mkdir()
            for name,value in [('cpu.max','10000 100000'),('memory.max',str(512*1024**2)),('pids.max','128')]: (directory/name).write_text(value)
            report=maintenance_limits(group,base);self.assertEqual(report['cpuCap'],0.1);self.assertEqual(report['memoryCapBytes'],512*1024**2)
    def test_shared_or_unbounded_recovery_scope_is_rejected(self):
        with tempfile.TemporaryDirectory(prefix='intech-cgroup-') as d:
            base=pathlib.Path(d);group='/intech-staging-maintenance-'+'a'*32+'.scope';directory=base/group.lstrip('/');directory.mkdir()
            with self.assertRaises(Refused):maintenance_limits('/system.slice/unrelated.service',base)
            for cpu,memory,pids in [('max 100000',str(512*1024**2),'128'),('20000 100000',str(512*1024**2),'128'),('10000 100000','max','128'),('10000 100000',str(1024**3),'128'),('10000 100000',str(512*1024**2),'max')]:
                for name,value in [('cpu.max',cpu),('memory.max',memory),('pids.max',pids)]: (directory/name).write_text(value)
                with self.subTest(cpu=cpu,memory=memory,pids=pids),self.assertRaises(Refused):maintenance_limits(group,base)
    def restore_cleanup_fixture(self):
        instance='a'*32;proof='d'*32;image='sha256:'+'b'*64;identity='c'*64
        project=types.SimpleNamespace(instance=instance,name='intech-staging',variables={'API_IMAGE':'ghcr.io/intech-digital/intech-api@'+image},env={},record=Mock(),containers=Mock(),compose=Mock(),health=Mock(),runtime=Mock(),preserved=Mock())
        active={'instance':instance,'proofInstance':proof,'proofProject':'intech-staging-recovery-'+proof,'sourceFingerprints':{'synthetic.table':'1:hash'},'restoredDatabase':'intech_staging_'+proof}
        metadata={'labels':{'com.intech.restore.source':instance,'com.intech.instance':proof,'com.docker.compose.project':active['proofProject']},'image':image,'ports':None}
        return project,active,metadata,identity,image
    def test_restore_cleanup_refuses_foreign_ownership_before_mutation(self):
        project,active,metadata,identity,image=self.restore_cleanup_fixture();metadata['labels']['com.intech.restore.source']='e'*32
        with patch('restore_runtime.execute',side_effect=[(identity+'\n').encode(),json.dumps(metadata).encode()]) as docker:
            with self.assertRaises(Refused):restore_runtime.cleanup(project,active)
        project.compose.assert_not_called();self.assertEqual(docker.call_count,2)
    def test_restore_cleanup_removes_only_proof_container_and_resumes_original_services(self):
        project,active,metadata,identity,image=self.restore_cleanup_fixture()
        with patch('restore_runtime.execute',side_effect=[(identity+'\n').encode(),json.dumps(metadata).encode(),image.encode(),b'',b'']) as docker,patch('restore_runtime.fingerprint',return_value=active['sourceFingerprints']):restore_runtime.cleanup(project,active)
        project.compose.assert_called_once_with('up','-d','--no-deps','--no-recreate','--wait','--wait-timeout','120','intech-api','intech-worker')
        self.assertEqual([call.args[0] for call in docker.call_args_list if call.args[0][1] in ['stop','rm']],[['docker','stop','--time','30',identity],['docker','rm',identity]])
        self.assertEqual(active['status'],'FINISHED');project.preserved.assert_called_once()
    def test_changed_original_data_is_retained_and_reported_as_refused(self):
        project,active,metadata,identity,image=self.restore_cleanup_fixture()
        with patch('restore_runtime.execute',side_effect=[(identity+'\n').encode(),json.dumps(metadata).encode(),image.encode(),b'',b'']),patch('restore_runtime.fingerprint',return_value={'synthetic.table':'2:changed'}):
            with self.assertRaises(Refused):restore_runtime.cleanup(project,active)
        report=next(call.args[1] for call in project.record.call_args_list if call.args[0]=='runtime-restore-finished')
        self.assertEqual(report['status'],'REFUSED');self.assertFalse(report['originalDatabaseFingerprintsUnchanged']);self.assertTrue(report['originalStackResumed']);self.assertEqual(active['status'],'FAILED')
    def test_project_certificate_chain_passes_strict_verification_and_checks_hostname(self):
        with tempfile.TemporaryDirectory(prefix='intech-ca-') as d:
            directory=pathlib.Path(d);certificate_authority(directory);tls(directory,'gateway','DNS:localhost')
            openssl('verify','-x509_strict','-purpose','sslserver','-verify_hostname','localhost','-CAfile',directory/'ca.crt',directory/'gateway.crt')
            result=subprocess.run([os.environ.get('INTECH_OPENSSL','openssl'),'verify','-x509_strict','-verify_hostname','other.invalid','-CAfile',str(directory/'ca.crt'),str(directory/'gateway.crt')],capture_output=True)
            self.assertNotEqual(result.returncode,0)
    def preservation_case(self,mutate):
        before={'id':'a'*64,'name':'synthetic-existing','project':'synthetic-other','state':'running','health':'healthy','restartCount':0,'startedAt':'synthetic','image':'sha256:'+'b'*64,'networks':{},'ports':{},'limits':{},'mounts':[{'Source':'/synthetic/a','Destination':'/data','RW':False},{'Source':'/synthetic/b','Destination':'/config','RW':False}]}
        after=copy.deepcopy(before);mutate(after)
        with tempfile.TemporaryDirectory(prefix='intech-preservation-') as d:
            directory=pathlib.Path(d);(directory/'existing-systems-baseline.json').write_text(json.dumps({'containers':{'output':[before]}}))
            project=self.resource_project(False)
            with patch('manage.ROOT',directory),patch('manage.inspect',return_value=[after]):return project.preserved()
    def test_docker_mount_order_does_not_change_preservation_result(self):
        report=self.preservation_case(lambda item:item['mounts'].reverse());self.assertTrue(report['matched'])
    def test_mount_source_mode_destination_and_removal_still_block_operations(self):
        for key,value in [('Source','/synthetic/other'),('Destination','/other'),('RW',True)]:
            with self.subTest(field=key),self.assertRaises(Refused):self.preservation_case(lambda item:item['mounts'][0].update({key:value}))
        with self.assertRaises(Refused):self.preservation_case(lambda item:item['mounts'].pop())
    def test_rc6_baseline_accepts_only_the_reviewed_network_fields(self):
        baseline={'id':'a'*64,'name':'other','project':'other','state':'running','health':'healthy','restartCount':0,
                  'startedAt':'old','image':'sha256:'+'b'*64,'networks':{'net':{'EndpointID':'old','IPAddress':'old','Gateway':'gateway'}},
                  'mounts':[],'ports':{},'limits':{}}
        current=copy.deepcopy(baseline)
        current['startedAt']='new'
        current['networks']['net'].update(EndpointID='new',IPAddress='new')
        self.assertEqual(observed_drift([baseline],{baseline['id']:current}),
                         {'startedAt':1,'networks':1,'EndpointID':1,'IPAddress':1})
        current['networks']['net']['Gateway']='unexpected'
        with self.assertRaises(Refused):observed_drift([baseline],{baseline['id']:current})
    def resource_project(self,local):
        project=Project.__new__(Project);project.local=local;project.directory=root
        project.state={'resourceBudget':{'storageGiB':40}};project.record=lambda name,value:None
        return project
    def test_ephemeral_rehearsal_headroom_does_not_relax_shared_server_threshold(self):
        usage=types.SimpleNamespace(total=100*1024**3,used=85*1024**3,free=15*1024**3)
        with patch('manage.shutil.disk_usage',return_value=usage),patch('manage.sys.stderr'):
            report=self.resource_project(True).resource_check()
            self.assertFalse(report['diskUtilizationGuardEnforced'])
            with self.assertRaises(Refused):self.resource_project(False).resource_check()
    def test_insufficient_absolute_backup_headroom_blocks_both_targets(self):
        usage=types.SimpleNamespace(total=10*1024**3,used=9*1024**3,free=1024**3)
        with patch('manage.shutil.disk_usage',return_value=usage),patch('manage.sys.stderr'):
            for local in [True,False]:
                with self.subTest(local=local),self.assertRaises(Refused):self.resource_project(local).resource_check()
    def test_application_role_grants_cover_all_mapped_application_schemas(self):
        schemas={'public'}
        for module in ['Intech.BuildingBlocks','Intech.Sales','Intech.Notifications']:
            for file in (root/'src/backend'/module).rglob('*.cs'):
                if 'Migrations' in file.parts or 'obj' in file.parts or 'bin' in file.parts:continue
                text=file.read_text(encoding='utf-8-sig')
                schemas.update(re.findall(r'ToTable\(\s*"[^"]+"\s*,\s*"([a-z_]+)"',text))
                schemas.update(re.findall(r'HasDefaultSchema\(\s*"([a-z_]+)"',text))
        self.assertTrue(schemas.issubset(set(STAGING_SCHEMAS)), 'Application schema missing from least-privilege provisioning')
        self.assertIn('reporting',schemas)
    def test_network_selection_excludes_actual_docker_and_vpn_pools(self):
        occupied=[ipaddress.ip_network('10.0.0.0/8'),ipaddress.ip_network('172.28.0.0/16')]
        plan=choose(occupied);nets=[ipaddress.ip_network(value) for value in plan.values()]
        self.assertEqual(len(nets),3)
        for candidate in nets:
            self.assertTrue(all(not candidate.overlaps(old) for old in occupied))
            self.assertTrue(all(candidate==other or not candidate.overlaps(other) for other in nets))
    def test_fixed_proxy_address_is_outside_dynamic_allocation_range(self):
        edge=ipaddress.ip_network(choose([])['edgeSubnet']);proxy=edge.network_address+3
        dynamic=ipaddress.ip_network(str(edge.network_address+128)+'/25')
        validate_proxy_reservation(str(edge),str(dynamic),str(proxy))
    def test_proxy_inside_dynamic_pool_is_rejected_before_deployment(self):
        with self.assertRaises(ValueError):validate_proxy_reservation('10.250.0.0/24','10.250.0.0/24','10.250.0.3')
    def test_exhausted_approved_rfc1918_candidates_fail_closed(self):
        with self.assertRaises(ValueError):choose([ipaddress.ip_network('10.0.0.0/8'),ipaddress.ip_network('172.16.0.0/12')])
    def test_backup_authentication_rejects_ciphertext_tampering_before_restore(self):
        with tempfile.TemporaryDirectory(prefix='intech-crypto-') as d:
            directory=pathlib.Path(d);private=directory/'secrets';private.mkdir()
            (private/'backup-encryption-password').write_text(secrets.token_urlsafe(48))
            source=directory/'synthetic.bin';source.write_bytes(secrets.token_bytes(4096));encrypted=directory/'encrypted.enc';restored=directory/'restored.bin'
            project=types.SimpleNamespace(directory=directory,private=private)
            crypt(project,source,encrypted);crypt(project,encrypted,restored,True);self.assertEqual(source.read_bytes(),restored.read_bytes())
            restored.unlink();damaged=bytearray(encrypted.read_bytes());damaged[-1]^=1;encrypted.write_bytes(damaged)
            with self.assertRaises(Exception):crypt(project,encrypted,restored,True)
            self.assertFalse(restored.exists())

class LanAccessTests(unittest.TestCase):
    def test_lan_configuration_backup_contains_receipt_and_exact_port_overlay(self):
        from recovery import configuration_archive
        import io,tarfile
        with tempfile.TemporaryDirectory() as d:
            directory=pathlib.Path(d);private=directory/'secrets';private.mkdir()
            files=['release.env','ownership.json','compose.yml','lan-access.json','lan.overlay.yaml']
            for name in files:(directory/name).write_text('synthetic-'+name)
            project=types.SimpleNamespace(directory=directory,private=private,local=True,access={'mode':'LanTls'})
            with tarfile.open(fileobj=io.BytesIO(configuration_archive(project))) as tar:
                self.assertEqual(set(tar.getnames()),set(files));self.assertEqual(tar.extractfile('lan.overlay.yaml').read(),b'synthetic-lan.overlay.yaml')
            (directory/'lan.overlay.yaml').unlink()
            with self.assertRaises(Refused):configuration_archive(project)
    def test_restored_api_proof_cannot_replace_live_lan_application_for_testers(self):
        project=types.SimpleNamespace(access={'mode':'LanTls'},validate=Mock(),compose=Mock())
        with patch('restore_runtime.Project',return_value=project),self.assertRaises(Refused):restore_runtime.begin()
        project.validate.assert_not_called();project.compose.assert_not_called()
    def candidate(self):return {'gitCommit':'d'*40,'version':'v0.1.0-rc.3','productionReady':False,'repository':'https://github.com/intech-digital/intech-enterprise-platform','migrations':{'synthetic':['unchanged']},'images':[{'name':'intech-'+name,'visibility':'private','pull':'PASS','digest':'sha256:'+'e'*64,'immutable':'ghcr.io/intech-digital/intech-'+name+'@sha256:'+'e'*64} for name in ['api','web','worker','maintenance']]}
    def test_candidate_upgrade_keeps_exact_schema_and_private_image_targets(self):
        from upgrade import candidate
        value=self.candidate();refs=candidate(value,{'version':'v0.1.0-rc.2','migrations':value['migrations']},'d'*40)
        self.assertEqual(set(refs),{'API_IMAGE','WEB_IMAGE','WORKER_IMAGE','MAINTENANCE_IMAGE'})
        value['version']='v0.1.0-rc.4';self.assertEqual(set(candidate(value,{'version':'v0.1.0-rc.3','migrations':value['migrations']},'d'*40)),set(refs))
    def test_candidate_upgrade_rejects_schema_revision_or_image_target_drift(self):
        from upgrade import candidate
        current={'version':'v0.1.0-rc.2','migrations':self.candidate()['migrations']}
        for key,value in [('gitCommit','a'*40),('migrations',{'synthetic':['changed']}),('version','v0.1.0-rc.2'),('productionReady',True),('repository','https://github.com/foreign/repository')]:
            manifest=self.candidate();manifest[key]=value
            with self.subTest(field=key),self.assertRaises(Refused):candidate(manifest,current,'d'*40)
        for change in [{'visibility':'public'},{'immutable':'ghcr.io/foreign/intech-api@sha256:'+'e'*64},{'pull':'FAIL'},{'digest':'latest'}]:
            manifest=self.candidate();manifest['images'][0].update(change)
            with self.subTest(image=change),self.assertRaises(Refused):candidate(manifest,current,'d'*40)
    def receipt(self):return {'approved':True,'mode':'LanTls','instance':'a'*32,'machineIdSha256':'b'*64,'address':'192.168.20.15','sourceNetworks':['192.168.20.0/24','100.64.0.0/10']}
    def test_approved_lan_keeps_exact_bindings_and_host_allowlist(self):
        from access import lan_receipt
        access=lan_receipt(self.receipt(),'a'*32,'b'*64)
        self.assertEqual(access['bindings'],['127.0.0.1','192.168.20.15']);self.assertEqual(access['allowedHosts'],'192.168.20.15;localhost')
    def test_lan_receipt_rejects_foreign_ownership_public_and_unbounded_networks(self):
        from access import lan_receipt
        for patch_value in [{'approved':False},{'instance':'c'*32},{'machineIdSha256':'c'*64},{'address':'0.0.0.0'},{'address':'8.8.8.8'},{'sourceNetworks':['0.0.0.0/0']},{'sourceNetworks':['10.0.0.0/8']},{'sourceNetworks':[]},{'sourceNetworks':['192.168.21.0/24']},{'sourceNetworks':['192.168.20.0/24','192.168.20.0/24']}]:
            receipt=self.receipt();receipt.update(patch_value)
            with self.subTest(patch=patch_value),self.assertRaises((Refused,ValueError)):lan_receipt(receipt,'a'*32,'b'*64)
    def test_no_lan_receipt_keeps_loopback_default(self):
        from access import read_access
        with tempfile.TemporaryDirectory() as d:self.assertEqual(read_access(pathlib.Path(d),{}),{'mode':'LoopbackTls','origin':'https://localhost:18081','allowedHosts':'localhost','bindings':['127.0.0.1']})
    def test_lan_gateway_preserves_host_and_restricts_source_networks(self):
        from access import lan_receipt,render_gateway
        access=lan_receipt(self.receipt(),'a'*32,'b'*64);template=(root/'infrastructure/release/proxy.https.conf.template').read_text()
        gateway=render_gateway(template,access,'172.25.0.1')
        for expected in ['map $host $approved_host { default 0; localhost 1; 192.168.20.15 1; }','if ($approved_host = 0) { return 444; }','proxy_set_header Host $host;','allow 192.168.20.0/24;','allow 100.64.0.0/10;','deny all;','ssl_protocols TLSv1.2 TLSv1.3;']:self.assertIn(expected,gateway)
        self.assertNotIn('${PUBLIC_HOST}',gateway);self.assertNotIn('proxy_set_header Host localhost;',gateway)

if __name__=='__main__':unittest.main()
