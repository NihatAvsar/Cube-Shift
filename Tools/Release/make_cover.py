#!/usr/bin/env python3
"""Spoiler-free README diagram from the actual Quarter Deck asset, not a Unity screenshot."""
from pathlib import Path
import argparse, html, sys
ROOT=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(ROOT/"Tools/CampaignQA"))
from level_data import load_asset,START,GOAL,BUTTON,DOOR,TURNTABLE
def art():
    level=load_asset(ROOT/"Assets/Levels/Level_28.asset")
    layers=[]
    for t in level.tiles:
        x,z=t.xy
        # Nearer rows and positive-X cells draw last. Bounds are fitted to the plate below.
        cx=(x-z)*36;cy=(x+z)*14-t.height*24
        layers.append((x+z,x,z,cx,cy,t.kind))
    left=min(i[3]-36 for i in layers);right=max(i[3]+36 for i in layers)
    top=min(i[4]-63 for i in layers);bottom=max(i[4]+43 for i in layers)
    scale=min(435/(right-left),264/(bottom-top))
    tx=775-(left+right)*scale/2;ty=168-(top+bottom)*scale/2
    out=['''<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1040 365" role="img" aria-labelledby="t d">
<title id="t">Cube Shift · Atlas</title>
<desc id="d">İzometrik bir bölüm şeması. Küp başlangıçta; bakır döner tabla ve yeşil kilit ona eşlik ediyor. Bu bir oyun ekran görüntüsü değildir.</desc>
<rect width="1040" height="365" rx="22" fill="#101e27"/>
<path d="M526 28v305" stroke="#324854" stroke-width="1"/>
<g fill="none" stroke="#233b46" stroke-width="1"><path d="M548 86h468m-468 172h468m-382-216v236m306-236v236" stroke-dasharray="2 7"/></g>
<g font-family="DejaVu Sans,Arial,sans-serif">
<text x="42" y="55" fill="#77dfc8" font-size="16" font-weight="700" letter-spacing="3">ATLAS  /  BULMACA</text>
<text x="37" y="139" fill="#f1f5eb" font-size="84" font-weight="800" letter-spacing="-5">CUBE</text>
<text x="37" y="213" fill="#f1f5eb" font-size="84" font-weight="800" letter-spacing="-5">SHIFT</text>
<rect x="43" y="239" width="33" height="3" rx="1" fill="#77dfc8"/>
<text x="42" y="279" fill="#c3d1cf" font-size="21">Bir sonraki yüzü düşün.</text>
<text x="42" y="329" fill="#91a7ad" font-size="16" letter-spacing="1.5">50 BÖLÜM   /   5 KISIM</text>
</g>''',f'<g transform="translate({tx:.2f} {ty:.2f}) scale({scale:.4f})" stroke-linejoin="round">']
    def poly(points,color,stroke="#182d38"):
        return f'<polygon points="{" ".join(f"{x:.1f},{y:.1f}" for x,y in points)}" fill="{color}" stroke="{stroke}" stroke-width="1.4"/>'
    for _,x,z,cx,cy,k in sorted(layers):
        A=(cx-34,cy);B=(cx,cy-13);C=(cx+34,cy);D=(cx,cy+13)
        out+= [poly([A,D,(D[0],D[1]+12),(A[0],A[1]+12)],"#425c68"),
               poly([D,C,(C[0],C[1]+12),(D[0],D[1]+12)],"#283e4d"),
               poly([A,B,C,D],{START:"#80c9bf",TURNTABLE:"#da9564",BUTTON:"#8ece9f",DOOR:"#639681",GOAL:"#eccd89"}.get(k,"#8199a0"))]
        out+= [f'<path d="m{cx-24:.1f} {cy+10:.1f} 8 3" fill="none" stroke="#8fb9b4" stroke-width="1.7"/>']
        if k==TURNTABLE:
            out.append(f'<g transform="translate({cx} {cy}) scale(1 .43)" fill="none" stroke="#553d38" stroke-width="3"><path d="M-12 5a14 14 0 1 1 24 1l-6-2m6 2 3-6"/><circle r="2" fill="#553d38"/></g>')
        if k==GOAL:out.append(poly([(cx-16,cy),(cx,cy-6),(cx+16,cy),(cx,cy+6)],"#fff3bf","#9a824d"))
        if k==BUTTON:out.append(f'<ellipse cx="{cx}" cy="{cy}" rx="11" ry="4.5" fill="#447966" stroke="#c3f4c2" stroke-width="2"/>')
        if k==DOOR:
            out.extend([poly([(cx-18,cy-4),(cx+8,cy-14),(cx+8,cy-44),(cx-18,cy-34)],"#5d9c85"),poly([(cx+8,cy-14),(cx+19,cy-10),(cx+19,cy-40),(cx+8,cy-44)],"#365e59")])
        if k==START:
            hi=28
            out.extend([poly([(cx-25,cy-4),(cx,cy+6),(cx,cy+6-hi),(cx-25,cy-4-hi)],"#66ba93"),
                poly([(cx,cy+6),(cx+25,cy-4),(cx+25,cy-4-hi),(cx,cy+6-hi)],"#e2bb64"),
                poly([(cx-25,cy-4-hi),(cx,cy-14-hi),(cx+25,cy-4-hi),(cx,cy+6-hi)],"#70bbd4")])
            # Color is redundant: these are the same die-face pip counts as BoardSymbols.
            for px,py in [(-8,-2),(8,2)]:
                out.append(f'<ellipse cx="{cx+px}" cy="{cy-4-hi+py}" rx="2.3" ry="1.2" fill="#25586b"/>')
            for side,count in [(-1,5),(1,4)]:
                dots=[(.26,.26),(.72,.26),(.26,.73),(.72,.73)]
                if count==5:dots.append((.5,.5))
                for u,v in dots:
                    px=cx+side*(25*u);py=cy+6-10*u-hi*v
                    out.append(f'<ellipse cx="{px:.2f}" cy="{py:.2f}" rx="1.55" ry="1.9" fill="#32453e"/>')
    out+=['''</g><path d="M557 295h450" stroke="#324854"/><text x="558" y="328" font-size="14" letter-spacing="1.7" fill="#8da5ad" font-family="DejaVu Sans,Arial,sans-serif">BÖLÜM ŞEMASI  /  28</text><text x="1006" y="328" text-anchor="end" font-size="15" fill="#e0d9c3" font-family="DejaVu Sans,Arial,sans-serif">Döner Güverte</text></svg>''']
    return "\n".join(out)+"\n"
if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("--check",action="store_true");args=p.parse_args()
    target=ROOT/"Docs/cover.svg";svg=art()
    if args.check:
        if not target.exists() or target.read_text(encoding="utf-8-sig")!=svg: raise SystemExit("Cover out of date.")
    else:target.write_text(svg, encoding="utf-8", newline="\n")
