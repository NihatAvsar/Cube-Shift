#!/usr/bin/env python3
"""Synthetic negative controls for gate metadata. These do NOT execute Unity or create a usable player."""
from pathlib import Path
import tempfile
import unittest
from verify import native_evidence, player_evidence

class EvidenceTests(unittest.TestCase):
    def setUp(self):
        self.session=tempfile.TemporaryDirectory(prefix="Atlas QA Türkçe-")
        self.addCleanup(self.session.cleanup)
        self.root=Path(self.session.name)
        self.log=self.root/'editör.log'

    def log_matches(self,text):
        self.log.write_text(text,encoding='utf-8-sig',newline='\n')
        return native_evidence(self.log,[r'\[CampaignQA\] PASS level 50 .*50 stage\(s\)',
                                       r'Certified personal routes: 50 stages'],failed_marker='[CampaignQA] FAIL')

    def test_no_stale_or_partial_pass(self):
        self.assertFalse(native_evidence(self.log,['anything']))
        self.assertFalse(self.log_matches('License client exited.\n'))
        self.assertFalse(self.log_matches('[CampaignQA] PASS level 50 turn 43; 1 stage(s). Certified personal routes: 1 stages'))
        self.assertFalse(self.log_matches('[CampaignQA] PASS level 50 turn 43; 50 stage(s).'))
        self.assertFalse(self.log_matches('Certified personal routes: 50 stages'))
        self.assertFalse(self.log_matches('[CampaignQA] PASS level 50 turn 43; 50 stage(s). Certified personal routes: 50 stages\n[CampaignQA] FAIL'))
        self.assertTrue(self.log_matches('[CampaignQA] PASS level 50 turn 43; 50 stage(s). Certified personal routes: 50 stages'))
        self.assertFalse(native_evidence(self.log,[]))

    def sample(self,platform):
        path=self.root/('CubeShift.exe' if platform=='windows' else 'CubeShift')
        header=bytearray(128)
        if platform=='windows':
            header[:2]=b'MZ';header[60:64]=(80).to_bytes(4,'little');header[80:86]=bytes.fromhex('504500006486')
        else:
            header[:6]=bytes.fromhex('7f454c460201');header[18:20]=bytes.fromhex('3e00')
        path.write_bytes(bytes(header))
        return path,header

    def check_target(self,platform):
        path,header=self.sample(platform)
        self.assertFalse(player_evidence(path,platform))
        engine=self.root/('UnityPlayer.dll' if platform=='windows' else 'UnityPlayer.so')
        engine.write_bytes(b'fixture');folder=self.root/'CubeShift_Data';folder.mkdir()
        payload=folder/'globalgamemanagers';payload.touch()
        self.assertFalse(player_evidence(path,platform))
        payload.write_bytes(b'fixture')
        self.assertTrue(player_evidence(path,platform))
        self.assertFalse(player_evidence(path,'unknown'))
        payload.rename(folder/'data.unity3d')
        self.assertTrue(player_evidence(path,platform))
        self.assertFalse(player_evidence(path,'linux' if platform=='windows' else 'windows'))
        if platform=='windows':
            altered=bytearray(header);altered[60:64]=(1_000_000).to_bytes(4,'little');path.write_bytes(altered)
            self.assertFalse(player_evidence(path,platform))
            header[84:86]=bytes.fromhex('4c01') # x86, not the x64 we advertised
        else:header[18:20]=bytes.fromhex('b700') # arm64, not x64
        path.write_bytes(header);self.assertFalse(player_evidence(path,platform))
        path.write_bytes(b'not a player');self.assertFalse(player_evidence(path,platform))
        path.unlink();self.assertFalse(player_evidence(path,platform))

    def test_windows_qualified_companions(self): self.check_target('windows')
    def test_linux_qualified_companions(self): self.check_target('linux')

if __name__=='__main__':unittest.main()
