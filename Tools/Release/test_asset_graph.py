#!/usr/bin/env python3
"""Deliberately damage a real imported-format scene graph in memory; never writes project assets."""
import re
import unittest
from check_asset_graph import hierarchy,play_camera,visible_layers
from check_project import RIG,SCENES,documents,ProjectError

class LayoutNegatives(unittest.TestCase):
    def test_problem_is_not_just_a_file_id_that_exists(self):
        name=SCENES/'Level_01.unity';original=documents(name)
        self.assertEqual(2,hierarchy(name,original))
        root=next(i for i,(k,_) in original.items() if k==1660057539)
        edits=[
            (1000,'component: {fileID: 1002}','component: {fileID: 1001}'), # both valid IDs, but component ownership is duplicated
            (1002,'m_GameObject: {fileID: 1000}','m_GameObject: {fileID: 1001}'),
            (1001,'m_Father: {fileID: 0}','m_Father: {fileID: 1001}'),
            (root,'- {fileID: 1001}','- {fileID: 1000}'), # GO is NOT a scene transform
            (1001,'m_Children: []','m_Children:\n  - {fileID: 1002}'),
            (1000,'  - component: {fileID: 1002}\n',''),
        ]
        for obj,before,after in edits:
            with self.subTest(obj=obj,swap=before):
                changed=dict(original);kind,body=changed[obj];self.assertIn(before,body)
                changed[obj]=(kind,body.replace(before,after))
                with self.assertRaises(ProjectError):hierarchy(name,changed)

    def test_real_rig_rejects_subtree_detached_from_parent(self):
        original=documents(RIG)
        self.assertGreater(hierarchy(RIG,original),30)
        child,(kind,body)=next((i,v) for i,v in original.items()
                               if v[0] in (4,224) and re.search(r'm_Father: \{fileID: [1-9]',v[1]))
        changed=dict(original);changed[child]=(kind,re.sub(r'm_Father: \{fileID: [1-9][0-9]*\}','m_Father: {fileID: 0}',body))
        with self.assertRaises(ProjectError):hierarchy(RIG,changed)

class RenderNegatives(unittest.TestCase):
    def test_real_rig_visibility(self):
        original=documents(RIG);play_camera(original)
        cam,body=next((i,b) for i,(k,b) in original.items() if k==20)
        holder=int(re.search(r'm_GameObject: \{fileID: (\d+)\}',body)[1])
        parent=next(i for i,(k,b) in original.items() if k==1 and '  m_Name: CampaignRig\n' in b)
        listener=next(i for i,(k,_) in original.items() if k==81)
        for obj,before,after in [
            (holder,'m_TagString: MainCamera','m_TagString: Untagged'),
            (holder,'m_IsActive: 1','m_IsActive: 0'),(parent,'m_IsActive: 1','m_IsActive: 0'),
            (cam,'m_Enabled: 1','m_Enabled: 0'),(cam,'orthographic: 1','orthographic: 0'),
            (cam,'m_TargetTexture: {fileID: 0}','m_TargetTexture: {fileID: 10}'),
            (cam,'m_TargetDisplay: 0','m_TargetDisplay: 1'),(cam,'    width: 1','    width: 0'),
            (cam,'far clip plane: 1000','far clip plane: 0.1'),
            (cam,'m_Bits: 4294967295','m_Bits: 1'),(listener,'m_Enabled: 1','m_Enabled: 0')]:
            with self.subTest(obj=obj,field=before):
                modified=dict(original);k,b=modified[obj];self.assertIn(before,b)
                modified[obj]=(k,b.replace(before,after))
                with self.assertRaises(ProjectError):play_camera(modified)

    def test_each_gameplay_layer_is_required_from_both_renderer_paths(self):
        for key in ('m_OpaqueLayerMask','m_TransparentLayerMask'):
            for n in (0,1,8,7,0xfffffff7,0xfffffffe):
                with self.subTest(key=key,mask=n):
                    with self.assertRaises(ProjectError):
                        visible_layers(f'  {key}:\n    serializedVersion: 2\n    m_Bits: {n}',key,'fixture')
            for n in (9,41,0xffffffff):
                visible_layers(f'  {key}:\n    serializedVersion: 2\n    m_Bits: {n}',key,'fixture')

if __name__=='__main__':unittest.main()
