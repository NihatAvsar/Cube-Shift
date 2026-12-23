"""Tests the hand-authored diagram/localization compiler, not the game solver."""
import json
from pathlib import Path
import tempfile
import unittest
from uuid import uuid5

from build_campaign import (BASICS, NEW_ASSET_NAMESPACE, OUT, _rule, asset_text, ids,
                            legacy_guids, meta_text, parse, read_guid)
from build_atlas import audit
import check_text

MINI='''@ 01 | Riser
hint: Take the high door.
design: Tiny serializer fixture.
circuits:
a button mast Blue
A door mast Blue
map:
_aG
S.A
heights:
_12
001
'''
TR='''@ 01 | Basamak
ipucu: Üstteki kapıya çık.
'''


class AuthoringTests(unittest.TestCase):
    def fixture(self, english=MINI, turkish=TR):
        with tempfile.TemporaryDirectory() as d:
            en=Path(d)/'en.txt'; tr=Path(d)/'tr.txt'
            en.write_text(english,encoding='utf-8', newline="\n")
            tr.write_text(turkish,encoding='utf-8', newline="\n")
            return parse(en,tr)

    def test_north_is_up_and_ids_are_stable(self):
        b=self.fixture()[0]
        self.assertEqual(b.level_id,'Level_01');self.assertEqual((b.width,b.height,b.start),(3,2,(0,0)))
        self.assertEqual((b.tiles[1,1].kind,b.tiles[1,1].h,b.tiles[1,1].face),(6,1,2))
        self.assertEqual(b.tiles[2,1].h,2);self.assertNotIn((0,1),b.tiles)
        self.assertEqual(b.objectives,2);self.assertEqual(b.title_tr,'Basamak')

    def test_turkish_scalar_cannot_change_yaml_or_gameplay(self):
        b=self.fixture(turkish='@ 01 | Gözlük: "İz"\nipucu: Sağdan giriş: "ışıltı".\n')[0]
        txt=asset_text(b,2,'Right, Up')
        tr=next(line.split(': ',1)[1] for line in txt.splitlines() if line.startswith('  playerHintTr:'))
        self.assertEqual(json.loads(tr),'Sağdan giriş: "ışıltı".')
        self.assertIn('  parMoves: 2\n',txt);self.assertIn('  requiredObjectives: 2\n',txt)

    def test_bad_pairs_and_bad_glyphs_fail(self):
        mutations=[('A door mast Blue','A door other Blue'),('a button mast Blue','a button mast Teal'),
                   ('_aG','_?G'),('S.A','..A'),('001','01'),('_12','112')]
        for before,after in mutations:
            with self.subTest(after=after),self.assertRaises(ValueError):self.fixture(english=MINI.replace(before,after))

    def test_option_validation(self):
        self.assertEqual(_rule('p plate lift Red toggle once')[1].mode,2)
        self.assertTrue(_rule('p plate lift Red toggle once')[1].once)
        self.assertFalse(_rule('B bridge lift Red off')[1].active)
        for bad in ('p plate lift Red off','p bridge lift Red','p plate lift Red toggle twice','r plate lift Red activate'):
            with self.subTest(bad=bad),self.assertRaises(ValueError):_rule(bad)

    def test_masks_and_ranges(self):
        self.assertEqual(ids('1,5-7,50'),{1,5,6,7,50})
        for spec in ('0','51','7-5','1-2-3'):
            with self.subTest(spec=spec),self.assertRaises(ValueError):ids(spec)
        for need in ('nonexistent','ice','none button','button button'):
            with self.subTest(need=need),self.assertRaises(ValueError):self.fixture(english=MINI.replace('map:',f'need: {need}\nmap:'))
        self.assertEqual(BASICS['r'].kind,16)
        self.assertEqual(self.fixture(english=MINI.replace('map:','need: none\nmap:'))[0].objectives,0)

    def test_missing_translation_is_not_an_english_fallback(self):
        for tr in ('', '@ 01 | Tek\n','@ 02 | Farklı\nipucu: Buraya gel.\n',TR+TR):
            with self.subTest(tr=tr),self.assertRaises(ValueError):self.fixture(turkish=tr)
        with self.assertRaises(ValueError):self.fixture(turkish=TR.replace('Üstteki kapıya çık.','Take the high door.'))

    def test_original_asset_guids_and_new_deterministic_refs(self):
        boards=parse(); self.assertEqual([b.number for b in boards],list(range(1,51)))
        origin=legacy_guids(); seen=set()
        for b in boards:
            actual=read_guid(OUT/(b.level_id+'.asset.meta'))
            expected=origin[b.level_id] if b.number<=25 else uuid5(NEW_ASSET_NAMESPACE,b.level_id).hex
            self.assertEqual(actual,expected,b.level_id);self.assertNotIn(actual,seen);seen.add(actual)
            if b.number>25:self.assertIn('guid: '+actual+'\n',meta_text(b))

    def test_shipped_font_and_full_bilingual_round_trip(self):
        check_text.check()

    def test_svg_rejects_external_resources_and_unlabeled_cards(self):
        bad='<svg xmlns="http://www.w3.org/2000/svg"><use href="https://example.invalid/x"/></svg>'
        with self.assertRaises(ValueError):audit(bad,0)
        with self.assertRaises(ValueError):audit('<svg xmlns="http://www.w3.org/2000/svg"><g id="stage-01"/></svg>',1)
        with self.assertRaises(ValueError):audit('<svg xmlns="http://www.w3.org/2000/svg"><script/></svg>',0)


if __name__=='__main__':
    unittest.main()
