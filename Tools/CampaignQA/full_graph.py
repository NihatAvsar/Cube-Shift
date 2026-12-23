#!/usr/bin/env python3
"""Export *temporary* exhaustive cases for the production C# differential runner.

No game state is injected at runtime. Every finite logical state here has a
shortest legal player input prefix, and every one of its four actual inputs
must be tested by the consumer. The committed golden solution is not read.
"""
from __future__ import annotations

import argparse
import concurrent.futures
import gzip
import io
import os
import sys
import tempfile
import time
from collections import Counter, deque
from dataclasses import asdict, dataclass
from pathlib import Path

from campaign_qa import stamp
from level_data import DIRS, load_asset, load_rules, validate
from model import Board, BudgetExceeded, Trace

ROOT=Path(__file__).resolve().parents[2]
HEADER="id\tprefix\tanchor\tU\tR\tD\tL\n"


@dataclass
class Stats:
    level: str
    anchors: int
    terminals: int
    block: int
    recover: int
    move: int
    win: int
    max_prefix: int
    cpu_seconds: float
    wall_seconds: float
    gzip_bytes: int


def fingerprint(board, state):
    """Stable cross-language contract. Last direction is implicit in the prefix/input."""
    x,z,faces,mask,cells=stamp(board,state).split("\t")
    return f"{x},{z},{board.heights[state.pos]}:{faces}:{mask}:{cells}"


def enumerate_cases(board, limit, emit):
    # No Board.search_state projection here: full orientation, all objective
    # and presentation flags, all per-tile mutations and last move direction.
    # Elapsed time, unbounded move count, and the entire historical undo stack
    # are NOT claimed as finite puzzle states. Expected counter=prefix length.
    # The recoverability/undo suites test history semantics separately.
    seed=(board.initial,"-")
    visited={seed}
    terminals=set()
    queue=deque([(board.initial,"")])
    cached={board.initial:fingerprint(board,board.initial)}
    actions=Counter()
    anchors=longest=0
    emit(HEADER)
    while queue:
        current,prefix=queue.popleft()
        row=[str(anchors),prefix or "-",cached[current]]
        longest=max(longest,len(prefix))
        for d in DIRS:
            after=board.advance(current,d)
            if after is None:
                # Ask the normal transition to explain the failure. This
                # distinguishes an immediate wall rejection from a real input
                # that starts, falls some physical steps later, and rolls back.
                tr=Trace()
                if board.advance(current,d,tr) is not None: raise AssertionError("nondeterministic transition")
                if tr.reason.startswith("blocked:"): outcome="BLOCK"
                elif tr.reason.startswith("fell:"): outcome="RECOVER"
                else: raise AssertionError("missing negative result: "+tr.reason)
                row.append(outcome+"|=")
            else:
                value=cached.get(after)
                if value is None:
                    value=cached[after]=fingerprint(board,after)
                full=(after,d)
                if board.won(after):
                    outcome="WIN"
                    if full not in terminals and len(visited)+len(terminals)>=limit:
                        raise BudgetExceeded(f"{board.level.name}: full-state budget {limit:,}; coverage INCOMPLETE")
                    terminals.add(full)
                else:
                    outcome="MOVE"
                    if full not in visited:
                        if len(visited)+len(terminals)>=limit:
                            raise BudgetExceeded(f"{board.level.name}: full-state budget {limit:,}; coverage INCOMPLETE")
                        visited.add(full)
                        queue.append((after,prefix+d))
                row.append(outcome+"|"+value)
            actions[outcome]+=1
        emit("\t".join(row)+"\n")
        anchors+=1
    if anchors!=len(visited) or sum(actions.values())!=4*anchors or not terminals:
        raise AssertionError("incomplete full-state graph")
    return anchors,len(terminals),actions,longest


def export(path, root, output, limit, no_write=False):
    start=time.monotonic();cpu=time.process_time()
    lv=load_asset(path)
    issues=validate(lv)
    if issues: raise ValueError(lv.name+": "+"; ".join(issues))
    b=Board(lv,load_rules(root))
    size=0
    if no_write:
        anchors,terms,a,depth=enumerate_cases(b,limit,lambda x:None)
    else:
        target=output/(lv.name+".tsv.gz")
        # Publish each COMPLETE stage atomically; the C# side may start reading
        # earlier finished shards while another stage is being generated.
        fd,part=tempfile.mkstemp(prefix="."+lv.name+"-",suffix=".partial",dir=output)
        try:
            with os.fdopen(fd,"wb") as raw, gzip.GzipFile(filename="",mode="wb",compresslevel=3,fileobj=raw,mtime=0) as g, io.TextIOWrapper(g,encoding="utf-8",newline="\n") as stream:
                anchors,terms,a,depth=enumerate_cases(b,limit,stream.write)
            os.replace(part,target)
            size=target.stat().st_size
        finally:
            Path(part).unlink(missing_ok=True)
    return Stats(lv.name,anchors,terms,a["BLOCK"],a["RECOVER"],a["MOVE"],a["WIN"],depth,
                 round(time.process_time()-cpu,3),round(time.monotonic()-start,3),size)


def _worker(args):
    return export(*args)


def line(s):
    print(f"{s.level} READY: {s.anchors:,} nonterminal + {s.terminals:,} terminal states; "
          f"{4*s.anchors:,} inputs (BLOCK {s.block}, RECOVER {s.recover}, MOVE {s.move}, WIN {s.win}); "
          f"max shortest prefix {s.max_prefix}; {s.wall_seconds:.3f}s wall, {s.cpu_seconds:.3f}s CPU, "
          f"{s.gzip_bytes:,} bytes",flush=True)


def main(argv=None):
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("--from",dest="first",type=int,default=1)
    p.add_argument("--to",dest="last",type=int,default=50)
    p.add_argument("--out",type=Path,help="DEDICATED temporary directory outside the checkout")
    p.add_argument("--stats-only",action="store_true",help="enumerate fully without writing fixtures")
    p.add_argument("--workers",type=int,choices=(1,2),default=1)
    p.add_argument("--limit",type=int,default=1_000_000,help="full observable states per stage; limit failure != pass")
    opt=p.parse_args(argv)
    if not 1<=opt.first<=opt.last<=50: p.error("require 1 <= --from <= --to <= 50")
    if not opt.out and not opt.stats_only: p.error("choose --out outside the checkout, or --stats-only")
    out=opt.out.resolve() if opt.out else None
    if out and (out==ROOT or ROOT in out.parents): p.error("large temporary fixtures must not be written into the project")
    first=time.monotonic()
    results=[]
    try:
        if out and not opt.stats_only: out.mkdir(parents=True,exist_ok=True)
        args=[(ROOT/"Assets/Levels"/f"Level_{n:02}.asset",ROOT,out,opt.limit,opt.stats_only) for n in range(opt.first,opt.last+1)]
        if opt.workers==1:
            for a in args:
                s=export(*a);line(s);results.append(s)
        else:
            with concurrent.futures.ProcessPoolExecutor(max_workers=opt.workers) as pool:
                for s in pool.map(_worker,args):
                    line(s);results.append(s)
        if out and not opt.stats_only:
            name=out/f"graph-summary-{opt.first:02}-{opt.last:02}.tsv"
            keys=list(asdict(results[0]))
            name.write_text("\t".join(keys)+"\n"+"".join("\t".join(str(asdict(s)[k]) for k in keys)+"\n" for s in results),encoding="utf-8", newline="\n")
        print(f"PASS exporter only: {len(results)} stage(s), {sum(s.anchors for s in results):,} nonterminal states, "
              f"{sum(s.terminals for s in results):,} distinct terminal states, {4*sum(s.anchors for s in results):,} classified inputs; "
              f"{time.monotonic()-first:.3f}s wall / {sum(s.cpu_seconds for s in results):.3f}s stage CPU. "
              "Export is NOT a C# or Unity playback result.")
        return 0
    except (ValueError,OSError,BudgetExceeded) as e:
        print("FAIL: "+str(e),file=sys.stderr);return 1


if __name__=="__main__": sys.exit(main())
