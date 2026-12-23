#!/usr/bin/env python3
"""Render the shipped Cube Shift boards to a standalone SVG contact sheet (no solution data)."""
from __future__ import annotations

import argparse
from pathlib import Path
import sys
from xml.sax.saxutils import escape
import xml.etree.ElementTree as ET

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
sys.path.insert(0, str(ROOT/'Tools'/'CampaignQA'))
from level_data import (ANY, BRIDGE, BUTTON, DOOR, FACES, PLATE, TURNTABLE, load_asset)

OUT = ROOT/'Docs'/'campaign-atlas.svg'
CHAPTERS = (
    ('The Relay Yard', '#6DE7D2', 'Directions and first contacts'),
    ('Switchworks', '#F6C075', 'Crossings and linked mechanisms'),
    ('Prism Exchange', '#B9ABFF', 'Switch networks and orientation'),
    ('The Glassway', '#85CAFA', 'Fragile routes and clever returns'),
    ('Last Light', '#FFA5A3', 'Multi-stage endgame circuits'),
)
ROMAN = ('I','II','III','IV','V')
WIDTH, MARGIN, GAP = 1920,64,16
CARD_W = (WIDTH - 2*MARGIN - 4*GAP) / 5
CARD_H = 231
SECTION_H = 568
TOP = 288
FOOTER = 60
NS = 'http://www.w3.org/2000/svg'

KIND_LABELS = ('Void','Floor','Start','Exit','Cracked tile','Dry landing','Button','Gate',
               'Spring','Spring landing','Ice','Ice','Ice landing','Pressure plate','Bridge','Fuse tile','Turntable')
FCS = ('','#EEF1F5','#87BDFB','#F4A0A1','#F5D68A','#88DCAD','#B9ABFF')
PANEL = '#14202E'
TILES = ('#293A4B','#3D5062','#536779','#657989')
RIMS = ('#45596C','#6F8496','#91A1AA','#B6C1CB')
# These glyphs are meant to survive a monochrome print. Nothing relies only on hue.
# A spring is a coil, not an upward arrow: its launch direction depends on the roll.
ICONS = {
    'floor':'',
    'start':'<path d="M5 15 10 4l5 11-5-2z" fill="#9AE8C1" stroke="#152D2C" stroke-width="1.2"/>',
    'exit':'<path d="m10 2.8 7.2 7.2-7.2 7.2L2.8 10z M10 6l4 4-4 4-4-4z" fill="none" stroke="#C1F7E4" stroke-width="1.5"/>',
    'crack':'<path d="m9 2.5-2 6 4 1-3.4 7.8 M10.4 9.5l4.5 2.1" fill="none" stroke="#FFAD7F" stroke-width="1.8" stroke-linejoin="round"/>',
    'fuse':'<path d="m5 4.5 10 .1 M15.5 5.4v3 M15.5 12v3.4h-9 M4.5 14v-3 M4.5 7.5V5.6 M13.7 4l-3.2 5 1.6 1.1-4.2 6" fill="none" stroke="#FFBE8F" stroke-width="1.45" stroke-linecap="round" stroke-linejoin="round"/>',
    'button':'<circle cx="10" cy="10" r="5.8" stroke="#F6CF7E" fill="none" stroke-width="1.5"/><circle cx="10" cy="10" r="2.6" fill="#F6CF7E"/>',
    'door':'<path d="M4.7 16V5h10.6v11 M7 7v7m3-7v7m3-7v7" stroke="#F7CE83" fill="none" stroke-width="1.55"/>',
    'spring':'<path d="M4 15.2h12M5.2 12.7l8.7-2.2-7.9-2 8-2-7-1.8" fill="none" stroke="#9BEBAB" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round"/>',
    'ice':'<path d="m3.7 13.7 9.6-9.6m-6.4 11.7 9.3-9.3m-3 9.4 2.6-2.6" fill="none" stroke="#93DFFF" stroke-width="1.55" stroke-linecap="round"/>',
    'landing':'<circle cx="10" cy="10" r="4.5" fill="none" stroke="#C6D5E1" stroke-width="1.15" stroke-dasharray="2 1.4"/><circle cx="10" cy="10" r="1.15" fill="#D8E4EF"/>',
    'plate':'<path d="m10 4 6.2 6-6.2 6-6.2-6z m0 3.6 2.5 2.4-2.5 2.4-2.5-2.4z" fill="none" stroke="#D8ABF6" stroke-width="1.55"/>',
    'bridge-on':'<path d="M3.2 5.5h13.6M3.2 14.5h13.6M5.3 6v8m3-8v8m3.1-8v8m3-8v8" fill="none" stroke="#B5E5F3" stroke-width="1.5"/>',
    'bridge-off':'<path d="M3 5.5h14M3 14.5h14" stroke="#A4BBCF" fill="none" stroke-width="1.35" stroke-dasharray="2.8 2"/><path d="m7 8 6 4m0-4-6 4" fill="none" stroke="#AAC0D2" stroke-width="1.45"/>',
    'rotor':'<path d="M5 13a5.7 5.7 0 1 1 9.9-4.6" fill="none" stroke="#D4BCFF" stroke-width="1.8" stroke-linecap="round"/><path d="m12 6.9 4.8 1.5-3.1 3.8z" fill="#D4BCFF"/><circle cx="10" cy="10" r="1.5" fill="#D4BCFF"/>',
    'raised':'<path d="M4 14.6h10m-8-3.5h8m-3.7-3.5H14" fill="none" stroke="#E2EDF4" stroke-width="1.5" stroke-linecap="round"/>',
}
KIND_ICON = {1:'floor',2:'start',3:'exit',4:'crack',5:'landing',6:'button',7:'door',8:'spring',
             9:'landing',10:'ice',11:'ice',12:'landing',13:'plate',15:'fuse',16:'rotor'}


def f(x):
    return f'{x:.2f}'.rstrip('0').rstrip('.') if x else '0'


def text(x,y,content,style,extra=''):
    return f'<text x="{f(x)}" y="{f(y)}" class="{style}"{extra}>{escape(str(content))}</text>'


def use(icon):
    ident='ic-'+icon
    return f'<use href="#{ident}" xlink:href="#{ident}"/>'


def icon_for(t):
    return ('bridge-on' if t.active else 'bridge-off') if t.kind==BRIDGE else KIND_ICON[t.kind]


def tile_hint(t, letter):
    label=KIND_LABELS[t.kind]
    parts=[f'{t.xy[0]}, {t.xy[1]}: {label}',f'height {t.height}']
    if letter:
        parts.append('circuit '+letter)
    if t.kind in (BUTTON,PLATE):
        parts.append(('any bottom face' if t.face==ANY else 'requires '+FACES[t.face].lower()+' underneath'))
    if t.kind==PLATE:
        parts += [('raise','lower','toggle')[t.mode], 'single use' if t.single else 'reusable']
    if t.kind==BRIDGE:
        parts.append('initially traversable' if t.active else 'initially down')
    return '; '.join(parts)


def cell(t, px, py, size, letter):
    hi=min(3,t.height)
    parts=[f'<g transform="translate({f(px)} {f(py)}) scale({f(size/20)})"><title>{escape(tile_hint(t,letter))}</title>',
           f'<rect x=".65" y=".65" width="18.7" height="18.7" rx="2.2" fill="{TILES[hi]}" stroke="{RIMS[hi]}" stroke-width=".75"/>']
    if hi:
        parts += [f'<path d="M{f(2.7+j*2)} 16.6v-3.1" stroke="#D2DEE8" stroke-width=".8"/>' for j in range(hi)]
    if icon_for(t)!='floor':
        parts.append(use(icon_for(t)))
    if letter:
        parts.append('<rect x=".7" y=".7" width="6" height="6" rx="1" fill="#101B27"/>')
        parts.append(f'<text x="3.6" y="5.8" text-anchor="middle" class="wire">{letter}</text>')
    if t.kind in (BUTTON,PLATE) and t.face!=ANY:
        parts.append(f'<rect x="13" y="13" width="6.4" height="6.4" rx="1" fill="{FCS[t.face]}"/>')
        parts.append(f'<text x="16.2" y="18.25" text-anchor="middle" class="face">{FACES[t.face][0]}</text>')
    parts.append('</g>')
    return ''.join(parts)


def card(level, number, x, y, accent):
    tag=f'stage-{number:02}'
    channels={k:chr(65+i) for i,k in enumerate(sorted({t.link for t in level.tiles if t.link}))}
    elevations=max(t.height for t in level.tiles)+1
    roles=sorted({KIND_LABELS[t.kind] for t in level.tiles if t.kind not in (1,2,3,5,9,12)})
    desc=(f'North-up board diagram of {level.title}. {level.width} columns, {level.height} rows, '
          f'{len(level.tiles)} occupied cells. Mechanics: {", ".join(roles) or "plain rolling"}. No route is shown.')
    s=[f'<g id="{tag}" transform="translate({f(x)} {f(y)})" role="img" aria-labelledby="{tag}-title {tag}-desc">',
       f'<title id="{tag}-title">Level {number:02}: {escape(level.title)}</title><desc id="{tag}-desc">{escape(desc)}</desc>',
       f'<rect width="{f(CARD_W)}" height="{CARD_H}" rx="11" fill="{PANEL}" stroke="#344657"/>',
       f'<rect x="13" y="13" width="37" height="25" rx="5" fill="#0C1724" stroke="{accent}" stroke-opacity=".55"/>',
       text(31.5,31.0,f'{number:02}','index',f' fill="{accent}" text-anchor="middle"'),
       text(60,31,level.title,'card-title'),
       f'<rect x="13" y="49" width="{f(CARD_W-26)}" height="144" rx="5" fill="#0D1722"/>',
       f'<rect x="13" y="49" width="{f(CARD_W-26)}" height="144" rx="5" fill="url(#dots)"/>']
    w,h=level.width,level.height
    step=min((CARD_W-52)/w,126/h,30)
    ox=(CARD_W-step*w)*.5
    oy=49+(144-h*step)*.5
    for t in sorted(level.tiles,key=lambda v:(-v.xy[1],v.xy[0])):
        s.append(cell(t,ox+t.xy[0]*step,oy+(h-1-t.xy[1])*step,step,channels.get(t.link,'')))
    s.append(text(16,216.5,f'{w} × {h}   /   {len(level.tiles)} tiles','spec'))
    if channels:
        tail=f'{len(channels)} circuit'+('s' if len(channels)!=1 else '')
    elif elevations>1:
        tail=f'{elevations} elevations'
    else:
        tail='unwired'
    s.append(text(CARD_W-16,216.5,tail,'spec',' text-anchor="end"'))
    s.append('</g>')
    return '\n'.join(s)


def document(levels, only=None):
    sections=range(5) if only is None else [only-1]
    height=TOP + len(sections)*SECTION_H + FOOTER
    s=[f'<svg xmlns="{NS}" xmlns:xlink="http://www.w3.org/1999/xlink" width="{WIDTH}" height="{height}" viewBox="0 0 {WIDTH} {height}" role="img" aria-labelledby="atlas-title atlas-desc">',
       '<title id="atlas-title">Cube Shift: campaign field atlas</title>',
       '<desc id="atlas-desc">A spoiler-free contact sheet of the authored boards, read north-up. Every card is a floor-plan diagram, not a Unity screenshot. There are no solution routes or move sequences. Distinct glyphs identify tile functions; circuit letters and face initials supplement color. Individual cards and tiles have text descriptions.</desc>',
       '<defs><style>text{font-family:system-ui,-apple-system,"Segoe UI","DejaVu Sans",sans-serif}.kicker{font-size:14px;font-weight:700;letter-spacing:2.4px;fill:#A6C8D2}.headline{font-size:55px;font-weight:730;letter-spacing:-1.7px;fill:#EDF6FA}.dek{font-size:19px;fill:#B7C7D6}.key{font-size:17px;fill:#D6E3EC;font-weight:550}.fine{font-size:15px;fill:#A8BCCB}.chapter{font-size:28px;font-weight:700;fill:#F1F7FA}.chapnote{font-size:16px;fill:#ACC0CF}.index{font-size:17px;font-weight:740}.card-title{font-size:19px;font-weight:650;fill:#F1F7FA}.spec{font-size:14px;fill:#B0C2D0}.wire{font-size:5.5px;font-weight:750;fill:#EEF6FA}.face{font-size:5.5px;font-weight:800;fill:#16222C}</style>',
       '<pattern id="dots" width="12" height="12" patternUnits="userSpaceOnUse"><circle cx="6" cy="6" r=".66" fill="#34495A"/></pattern>']
    s.extend(f'<g id="ic-{name}">{body}</g>' for name,body in ICONS.items())
    s.extend(['</defs>',f'<rect width="{WIDTH}" height="{height}" fill="#0B141F"/>',
        text(MARGIN,38,'CUBE SHIFT   /   FIELD NOTES','kicker'),text(MARGIN,98,'Campaign atlas','headline'),
        text(MARGIN,137,'Authored floor plans, north up. Read the starting board just as a player would see it, without a solution overlay.','dek'),
        text(WIDTH-MARGIN,65,('LEVELS 01—50' if only is None else f'CHAPTER {ROMAN[only-1]}'),'kicker',' text-anchor="end"'),
        text(WIDTH-MARGIN,94,'BOARD DIAGRAMS   /   NOT SCREENSHOTS','fine',' text-anchor="end"'),
        f'<path d="M{MARGIN} 152H{WIDTH-MARGIN}" stroke="#395063" stroke-width="1"/>'])
    legends = (('start','Start'),('exit','Exit'),('button','Button'),('door','Gate'),('plate','Pressure plate'),('bridge-on','Bridge: up'),('bridge-off','Bridge: down'),
               ('crack','Cracked tile'),('fuse','Fuse tile'),('ice','Ice'),('spring','Spring'),('rotor','Turntable'),('landing','Dry landing'),('raised','Raised terrain'))
    pitch=(WIDTH - 2*MARGIN)/7
    for i,(icon,label) in enumerate(legends):
        x=MARGIN+(i%7)*pitch; y=165+(i//7)*35
        s.extend([f'<g transform="translate({f(x)} {y}) scale(1.25)"><rect x=".5" y=".5" width="19" height="19" rx="3" fill="#293A4B" stroke="#52687B"/>{use(icon)}</g>',
                  text(x+34,y+18.8,label,'key')])
    s.append(text(MARGIN,260,'A/B/C in the upper-left identify linked parts within each board. Lower-right W/B/R/Y/G/P = required bottom face. Pale floor and short edge marks indicate elevation.','fine'))
    for row_i,i in enumerate(sections):
        name,accent,summary=CHAPTERS[i]; y=TOP+row_i*SECTION_H
        s.append(f'<g id="chapter-{i+1}" aria-label="Chapter {ROMAN[i]}: {escape(name)}">')
        s.append(f'<rect x="{MARGIN}" y="{y}" width="9" height="44" rx="4" fill="{accent}"/>')
        s.append(text(MARGIN+27,y+15,f'CHAPTER {ROMAN[i]}   /   LEVELS {i*10+1:02}—{i*10+10:02}','kicker',f' style="fill:{accent}"'))
        s.append(text(MARGIN+27,y+46,name,'chapter'))
        s.append(text(WIDTH-MARGIN,y+37,summary,'chapnote',' text-anchor="end"'))
        for j,lvl in enumerate(levels[10*i:10*i+10]):
            s.append(card(lvl,10*i+j+1,MARGIN+(j%5)*(CARD_W+GAP),y+64+(j//5)*(CARD_H+GAP),accent))
        s.append('</g>')
    by=height-46
    s.extend([f'<path d="M{MARGIN} {by-7}H{WIDTH-MARGIN}" stroke="#395063"/>',
              text(MARGIN,by+21,'CUBE SHIFT   /   CAMPAIGN FIELD ATLAS','kicker'),
              text(WIDTH-MARGIN,by+20,'Source: shipped LevelData assets  •  +X right / +Z up  •  no external assets','fine',' text-anchor="end"'),'</svg>'])
    return '\n'.join(s)+'\n'


def audit(svg, count):
    root=ET.fromstring(svg)
    ids=[e.attrib['id'] for e in root.iter() if 'id' in e.attrib]
    if len(ids)!=len(set(ids)):
        raise ValueError('duplicate SVG IDs')
    allowed=set(ids)
    cards=[e for e in root.findall('.//{'+NS+'}g') if e.get('id','').startswith('stage-')]
    if len(cards)!=count or any(not e.findtext('{'+NS+'}title') or not e.findtext('{'+NS+'}desc') for e in cards):
        raise ValueError('incomplete accessible board labels')
    for el in root.iter():
        if el.tag.split('}')[-1] in ('image','script','foreignObject','a'):
            raise ValueError('SVG must stay static and self-contained')
        for k,v in el.attrib.items():
            if k.endswith('href') and (not v.startswith('#') or v[1:] not in allowed):
                raise ValueError('external or dangling SVG reference')


def main():
    ap=argparse.ArgumentParser(description=__doc__)
    ap.add_argument('--write',action='store_true',help='write the requested atlas; default is a drift check')
    ap.add_argument('--chapter', type=int, choices=range(1,6),help='one chapter only; requires a different --output')
    ap.add_argument('--output',type=Path,default=OUT)
    args=ap.parse_args()
    if args.chapter and args.output.resolve()==OUT.resolve():
        ap.error('choose a separate --output for one chapter')
    levels=[load_asset(ROOT/'Assets'/'Levels'/f'Level_{i:02}.asset') for i in range(1,51)]
    out=document(levels,args.chapter)
    audit(out,10 if args.chapter else 50)
    if args.write:
        args.output.parent.mkdir(parents=True,exist_ok=True)
        args.output.write_text(out,encoding='utf-8',newline='\n')
    elif not args.output.is_file() or args.output.read_text(encoding='utf-8')!=out:
        sys.exit('Atlas is missing or stale. Review the assets and rerun with --write.')
    print(f'PASS: {10 if args.chapter else 50} labeled diagrams; no external assets, script, bitmap or solution paths.')


if __name__=='__main__':
    main()
