#!/usr/bin/env python3
"""Check bilingual authored text plus real Turkish glyph coverage in Unity's shipped TMP chain."""
from pathlib import Path
import ast
import re
import struct
import unicodedata

ROOT=Path(__file__).resolve().parents[2]
TMP=ROOT/"Assets/TextMesh Pro"
def check(test,message):
    if not test: raise ValueError(message)
def guid(path):return re.search(r"^guid: (\w+)",Path(str(path)+".meta").read_text(encoding="utf-8-sig"),re.M)[1]
def scalar(data,key):
    m=re.search(r"^  "+key+r": *(.*?) *$",data,re.M)
    check(m,key+" missing")
    value=m[1]
    return ast.literal_eval(value) if value.startswith('"') else value
def font_has(font):
    data=font.read_bytes()
    check(data[:4] in (b"\x00\x01\x00\x00",b"true",b"OTTO"),"Missing real LiberationSans font; run git lfs pull")
    u16=lambda o:struct.unpack_from(">H",data,o)[0]
    u32=lambda o:struct.unpack_from(">I",data,o)[0]
    directory={data[o:o+4]:u32(o+8) for o in range(12,12+u16(4)*16,16)}
    cmap=directory[b"cmap"];tabs=[]
    for o in range(cmap+4,cmap+4+u16(cmap+2)*8,8):
        platform,encoding=u16(o),u16(o+2)
        if platform==0 or platform==3 and encoding in (1,10):tabs.append(cmap+u32(o+4))
    def includes(cp):
        for base in tabs:
            format=u16(base)
            if format==12:
                for i in range(u32(base+12)):
                    start,end,g=struct.unpack_from(">III",data,base+16+i*12)
                    if start<=cp<=end and g+cp-start:return True
            if format==4 and cp<=65535:
                n=u16(base+6)//2
                endtab=base+14;starttab=endtab+2*n+2;deltab=starttab+2*n;offtab=deltab+2*n
                for i in range(n):
                    lo,hi=u16(starttab+i*2),u16(endtab+i*2)
                    if not lo<=cp<=hi:continue
                    off=u16(offtab+i*2);delta=u16(deltab+i*2)
                    if not off:
                        if (cp+delta)&65535:return True
                    else:
                        raw=u16(offtab+i*2+off+2*(cp-lo))
                        if raw and (raw+delta)&65535:return True
                    break
        return False
    return includes
def main():
    folder=TMP/"Resources/Fonts & Materials"
    primary=folder/"LiberationSans SDF.asset";fallback=folder/"LiberationSans SDF - Fallback.asset";font=TMP/"Fonts/LiberationSans.ttf"
    cfg=(TMP/"Resources/TMP Settings.asset").read_text(encoding="utf-8-sig")
    check(re.search(r"m_defaultFontAsset: \{[^}]*"+guid(primary),cfg),"TMP default asset link broken")
    check(re.search(r"m_FallbackFontAssetTable:[^\n]*\n  - \{[^}]*"+guid(fallback),primary.read_text(encoding="utf-8-sig")),"missing dynamic fallback")
    fd=fallback.read_text(encoding="utf-8-sig")
    check("m_AtlasPopulationMode: 1" in fd and re.search(r"m_SourceFontFile: \{[^}]*"+guid(font),fd),"fallback cannot populate from packaged TTF")
    has=font_has(font)
    alphabet=set("çÇğĞıİöÖşŞüÜ")
    seen=set(); longest=0
    for i in range(1,51):
        data=(ROOT/f"Assets/Levels/Level_{i:02}.asset").read_text(encoding="utf-8-sig")
        en,eh,tr,th=[scalar(data,k) for k in ("displayName","playerHint","displayNameTr","playerHintTr")]
        check(all(x.strip() for x in (en,eh,tr,th)),f"{i:02}: blank localized content")
        check(tr!=en and th!=eh,f"{i:02}: English text copied into Turkish field")
        check(tr not in seen,f"{i:02}: duplicate Turkish title");seen.add(tr)
        for text in (en,eh,tr,th):
            check(text==unicodedata.normalize("NFC",text) and "�" not in text,f"{i:02}: Unicode normalization")
            alphabet.update(x for x in text if not x.isspace())
        longest=max(longest,len(th))
    absent=[c for c in sorted(alphabet) if not has(ord(c))]
    check(not absent,"Missing display glyphs: "+repr(absent))
    print(f"PASS 50 EN/TR stage titles and hints; {len(alphabet)} distinct letters/punctuation backed by real TTF; all 12 Turkish case variants and Unity dynamic fallback links valid. Longest TR hint: {longest} characters.")
if __name__=="__main__":main()
