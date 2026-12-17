import importlib.util,ipaddress,pathlib,re,sys,unittest,tempfile,secrets,types,json,copy,subprocess,os
from unittest.mock import patch
root=pathlib.Path(__file__).resolve().parents[1];sys.path.insert(0,str(root/'infrastructure/staging'))
from configure import STAGING_SCHEMAS,certificate_authority,tls,openssl
from networking import choose,validate_proxy_reservation
from recovery import crypt
from manage import Project
from configure import Refused

class StagingConfigurationTests(unittest.TestCase):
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

if __name__=='__main__':unittest.main()
