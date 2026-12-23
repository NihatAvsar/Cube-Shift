#!/usr/bin/env python3
"""Produce real A- and B-band completions in addition to each board's S witness.

These are deliberately *test* routes. Nonoptimal routes can revisit a settled
state; an input that is rejected, rolled back after a fall, or sent after the
goal never contributes.
"""
from __future__ import annotations

import argparse
from pathlib import Path
import sys

ROOT=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(ROOT/'Tools'/'CampaignQA'))
from level_data import DIRS,load_asset,load_rules,parse_route
from model import Board,replay

TABLE=Path(__file__).with_name('rank-paths.tsv')
OPP={'U':'D','R':'L','D':'U','L':'R'}


def limit_a(par):
    return par+max(2,(par*35+99)//100)


def make(board,route):
    s=board.initial
    for i,move in enumerate(route):
        for direction in DIRS:
            there=board.advance(s,direction)
            if there is None or board.won(there):continue
            if board.advance(there,OPP[direction])!=s:continue
            loop=direction+OPP[direction]
            a=route[:i]+loop+route[i:]
            extra=limit_a(len(route))-len(route)
            b=route[:i]+loop*(extra//2+1)+route[i:]
            qa=replay(board,a);qb=replay(board,b)
            if not (len(route)<qa['manual_moves']<=limit_a(len(route))<qb['manual_moves']):
                raise ValueError('rank band or route length mismatch')
            return a,b
        s=board.advance(s,move)
        if s is None:raise ValueError('the authored S route contains an unsafe/blocked move')
    raise ValueError(board.level.name+': no reversible step on S route; author distinct A/B witnesses explicitly')


def rows():
    result=['level\tpar_moves\ta_limit\ta_moves\ta_route\tb_moves\tb_route']
    rules=load_rules(ROOT)
    for n in range(1,51):
        l=load_asset(ROOT/'Assets'/'Levels'/f'Level_{n:02}.asset')
        best=parse_route(l.solution);board=Board(l,rules)
        score=replay(board,best)
        if score['manual_moves']!=l.par:raise ValueError(l.name+': stale S route')
        a,b=make(board,best)
        result.append('\t'.join(map(str,(l.name,l.par,limit_a(l.par),len(a),a,len(b),b))))
    return '\n'.join(result)+'\n'


def main():
    ap=argparse.ArgumentParser(description=__doc__)
    ap.add_argument('--write',action='store_true',help='refresh the machine-readable witnesses')
    args=ap.parse_args();tsv=rows()
    if args.write:TABLE.write_text(tsv,encoding='utf-8',newline='\n')
    elif not TABLE.is_file() or TABLE.read_text(encoding='utf-8')!=tsv:
        sys.exit('Rank witnesses missing or stale; inspect the changed campaign, then rerun with --write.')
    print('PASS: 50 S replays and 100 actual winning A/B-band routes with no Undo, rejected inputs or post-victory moves.')


if __name__=='__main__':
    main()
