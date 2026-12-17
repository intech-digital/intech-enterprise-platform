import importlib.util,ipaddress,pathlib,re,sys,unittest,tempfile,secrets,types
root=pathlib.Path(__file__).resolve().parents[1];sys.path.insert(0,str(root/'infrastructure/staging'))
from configure import STAGING_SCHEMAS
from networking import choose,validate_proxy_reservation
from recovery import crypt

class StagingConfigurationTests(unittest.TestCase):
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
