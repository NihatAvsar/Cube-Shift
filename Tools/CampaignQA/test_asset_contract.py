"""Reference-valid but game-invalid serialized edits a solver cannot spot from maps alone."""
import sys
import tempfile
import unittest
from pathlib import Path

HERE=Path(__file__).resolve().parent
sys.path.insert(0,str(HERE))
import asset_contract as ac
from level_data import DataError

ROOT=HERE.parents[1]
TILES=ROOT/"Assets/Prefabs/Tiles"


class ArtifactBindings(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.rig=(ROOT/"Assets/Prefabs/CampaignRig.prefab").read_text(encoding="utf-8-sig")

    def test_shipping_levels_are_leveldata_not_lookalikes(self):
        level_guid=ac.check_rig(ROOT)
        files=sorted((ROOT/"Assets/Levels").glob("Level_*.asset"))
        self.assertEqual(len(files),50)
        for file in files: ac.check_level_file(file,level_guid)

    def test_swapping_to_an_existing_real_prefab_is_not_enough(self):
        want=ac.meta(TILES/"Goal_BehindDoor.prefab")
        other=ac.meta(TILES/"NormalTile.prefab")
        with self.assertRaisesRegex(DataError,"goalTilePrefab"):
            ac.check_rig(ROOT,self.rig.replace(want,other))

    def test_same_named_goal_component_with_wrong_script_guid(self):
        goal=(TILES/"Goal_BehindDoor.prefab").read_text(encoding="utf-8-sig")
        good=ac.meta(ROOT/"Assets/Scripts/Tiles/GoalTile.cs")
        wrong=ac.meta(ROOT/"Assets/Scripts/Tiles/NormalTile.cs")
        with self.assertRaisesRegex(DataError,"wrong asset/object"):
            ac.check_tile(ROOT,"Goal_BehindDoor","GoalTile",5044548460666677484,goal.replace(good,wrong))

    def test_hidden_persistent_button_callback_invalidates_proof(self):
        base=(TILES/"RIGHT_Yellow_OpensDoor.prefab").read_text(encoding="utf-8-sig")
        changed=base.replace("m_Calls: []","m_Calls:\n      - m_MethodName: CustomEffect",1)
        with self.assertRaisesRegex(DataError,"persistent Unity event"):
            ac.check_tile(ROOT,"RIGHT_Yellow_OpensDoor","ButtonTile",4846048572936071369,changed)

    def test_correct_front_label_on_rear_side_is_not_a_valid_face(self):
        changed=self.rig.replace("m_LocalPosition: {x: 0, y: 0, z: 0.506}","m_LocalPosition: {x: 0, y: 0, z: -0.506}")
        with self.assertRaisesRegex(DataError,"Front_Green: painted on the wrong world axis"):
            ac.check_rig(ROOT,changed)

    def test_valid_other_colour_material_is_not_accepted(self):
        mats=ROOT/"Assets/Materials/Player"
        changed=self.rig.replace(ac.meta(mats/"Face_Blue.mat"),ac.meta(mats/"Face_Red.mat"))
        with self.assertRaisesRegex(DataError,"Top_Blue: renderer"):
            ac.check_rig(ROOT,changed)

    def test_right_pose_visual_but_wrong_logical_colour(self):
        changed=self.rig.replace("currentRightFace: 3","currentRightFace: 2")
        with self.assertRaisesRegex(DataError,"Right_Yellow: logical spawn colour"):
            ac.check_rig(ROOT,changed)

    def test_personal_notebook_cannot_read_the_designers_route_at_runtime(self):
        with tempfile.TemporaryDirectory() as tmp:
            root=Path(tmp); runtime=root/"Assets/Scripts"; editor=runtime/"UI/Editor"
            editor.mkdir(parents=True)
            (editor/"Witness.cs").write_text("var witness = level.VerifiedSolution;", encoding="utf-8", newline="\n")
            (runtime/"Notebook.cs").write_text("// never use level.VerifiedSolution for a ribbon", encoding="utf-8", newline="\n")
            ac.check_no_shipping_solution_reads(root)
            (runtime/"Notebook.cs").write_text("var ribbon = level.VerifiedSolution;", encoding="utf-8", newline="\n")
            with self.assertRaisesRegex(DataError,"shipping gameplay reads"):
                ac.check_no_shipping_solution_reads(root)

    def test_leveldata_lookalike_rejected_even_if_map_fields_parse(self):
        guid=ac.meta(ROOT/"Assets/Scripts/LevelDesign/LevelData.cs")
        wrong=ac.meta(ROOT/"Assets/Scripts/Tiles/GoalTile.cs")
        text=(ROOT/"Assets/Levels/Level_01.asset").read_text(encoding="utf-8-sig")
        with tempfile.TemporaryDirectory() as tmp:
            path=Path(tmp)/"lookalike.asset"
            path.write_text(text.replace(guid,wrong), encoding="utf-8", newline="\n")
            with self.assertRaisesRegex(DataError,"wrong asset/object"):
                ac.check_level_file(path,guid)


if __name__=="__main__": unittest.main()
