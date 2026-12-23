#!/usr/bin/env python3
"""Check the EN/TR level strings, their serialized text, and reach of the shipped TMP font chain.

This checks the static atlas and dynamic font's actual Unicode glyph map, not a
font installed on this computer. A scalar/advance check is not a Unity render.
"""
from __future__ import annotations

import json
from pathlib import Path
import re
import struct
import unicodedata
from build_campaign import OUT, ROOT, parse, read_guid

TMP = ROOT/'Assets'/'TextMesh Pro'


def u16(data, p):
    return struct.unpack_from('>H', data, p)[0]


def u32(data, p):
    return struct.unpack_from('>I', data, p)[0]


class TrueType:
    """Only the Unicode cmap and basic advance widths needed for a localization smoke test."""
    def __init__(self, path):
        self.data = d = path.read_bytes()
        self.tables = {}
        for i in range(u16(d,4)):
            name, _, offset, length = struct.unpack_from('>4sIII',d,12+16*i)
            if offset+length>len(d):
                raise ValueError('invalid font table boundary')
            self.tables[name] = offset
        cmap = self.tables[b'cmap']
        self.unicode=[]
        for i in range(u16(d,cmap+2)):
            platform, encoding, offset = struct.unpack_from('>HHI',d,cmap+4+8*i)
            if (platform==0 or (platform==3 and encoding in (1,10))) and u16(d,cmap+offset) in (4,12):
                self.unicode.append(cmap+offset)
        if not self.unicode:
            raise ValueError('no supported Unicode cmap found')
        self.units=u16(d,self.tables[b'head']+18)
        self.num_widths=u16(d,self.tables[b'hhea']+34)

    def glyph(self, cp):
        d=self.data
        for p in self.unicode:
            fmt=u16(d,p)
            if fmt==12:
                lo,hi=0,u32(d,p+12)
                while lo<hi:
                    m=(lo+hi)//2
                    a,b,g=struct.unpack_from('>III',d,p+16+12*m)
                    if cp<a:hi=m
                    elif cp>b:lo=m+1
                    else:
                        if g+cp-a:return g+cp-a
                        break
            elif cp<=0xffff:
                n=u16(d,p+6)//2;end=p+14;start=end+2*n+2
                delta=start+2*n;offset=delta+2*n
                for i in range(n):
                    if cp>u16(d,end+2*i):continue
                    begin=u16(d,start+2*i)
                    if cp<begin:break
                    dr=u16(d,delta+2*i);ro=u16(d,offset+2*i)
                    if not ro:return (cp+dr)&65535
                    gid=u16(d,offset+2*i+ro+2*(cp-begin))
                    return (gid+dr)&65535 if gid else 0
        return 0

    def advance(self, char, size):
        index=min(self.glyph(ord(char)), self.num_widths-1)
        return size*u16(self.data,self.tables[b'hmtx']+4*index)/self.units


def wrapped(text,font,size=12,width=302):
    lines=1;at=0.
    for word in text.split():
        w=sum(font.advance(c,size) for c in word)
        if w>width:
            raise ValueError(f'single word will not fit compact hint field: {word}')
        if at and at+font.advance(' ',size)+w>width:
            lines+=1;at=w
        else:at+=w+(font.advance(' ',size) if at else 0)
    return lines


def check():
    boards=parse();texts=set();corpus=[]
    for b in boards:
        asset=(OUT/(b.level_id+'.asset')).read_text(encoding='utf-8')
        for name,value in (('displayName',b.title),('playerHint',b.hint),('displayNameTr',b.title_tr),('playerHintTr',b.hint_tr)):
            m=re.search(r'^  '+name+r': (.+)$',asset,re.M)
            if not m or json.loads(m[1])!=value:raise ValueError(f'{b.level_id}: stale field {name}')
            if not value or value!=value.strip() or not unicodedata.is_normalized('NFC',value) or '\ufffd' in value:
                raise ValueError(f'{b.level_id}: invalid localized scalar {name}')
            corpus.append(value)
        for text in (b.hint,b.hint_tr):
            if text.casefold() in texts:raise ValueError('duplicated player hint')
            texts.add(text.casefold())
    fonts=TMP/'Resources'/'Fonts & Materials'
    font_path=TMP/'Fonts'/'LiberationSans.ttf'
    main=fonts/'LiberationSans SDF.asset';fallback=fonts/'LiberationSans SDF - Fallback.asset'
    base=main.read_text(encoding='utf-8');fb=fallback.read_text(encoding='utf-8')
    default=(TMP/'Resources'/'TMP Settings.asset').read_text(encoding='utf-8')
    # Verify each resolved edge, not just the existence of a suitable TTF somewhere.
    def meta(p):return read_guid(Path(str(p)+'.meta'))
    def link(text,field,guid):
        return re.search(r'^  '+field+r': \{[^\n]*guid: '+guid+r'\b',text,re.M) is not None
    if not link(default,'m_defaultFontAsset',meta(main)):raise ValueError('unexpected default TMP font; update coverage probe')
    fallback_refs=re.search(r'(?ms)^  m_FallbackFontAssetTable:\s*\n((?:  - \{[^\n]*\}\n)+)',base)
    if not fallback_refs or meta(fallback) not in fallback_refs[1]:raise ValueError('dynamic Turkish fallback is not linked to default font')
    if not re.search(r'^  m_AtlasPopulationMode: 1$',fb,re.M) or not link(fb,'m_SourceFontFile',meta(font_path)):
        raise ValueError('fallback does not use the included runtime font')
    static={int(v) for v in re.findall(r'^    m_Unicode: (\d+)$',base,re.M)}
    font=TrueType(font_path)
    chars=sorted({ch for value in corpus for ch in value})
    tested=sorted(set(chars) | set('ÇçĞğİıÖöŞşÜü'))
    missing=[c for c in tested if ord(c) not in static and not font.glyph(ord(c))]
    if missing:raise ValueError('Missing glyphs in active chain: '+repr(missing))
    dynam=''.join(c for c in chars if ord(c) not in static)
    line_max=max(wrapped(h,font) for b in boards for h in (b.hint,b.hint_tr))
    print(f'PASS: {len(boards)} English + {len(boards)} Turkish titles and hints match shipped assets.')
    print(f'{len(chars)} distinct text characters and the full special Turkish alphabet are covered. Corpus dynamic fallback: {dynam!r}.')
    print(f'Compact width smoke (302 units, 12-unit minimum, no kerning): at most {line_max} lines. This is not an in-engine layout capture.')


if __name__=='__main__':
    check()
