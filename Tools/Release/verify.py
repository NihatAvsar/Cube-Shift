#!/usr/bin/env python3
"""Reproducible Cube Shift release gates. No private SDK, license, account, network or signing keys are provisioned."""
import argparse
import json
import os
from pathlib import Path
import platform
import re
import shutil
import subprocess
import sys
import tempfile
import time

ROOT = Path(__file__).resolve().parents[2]
# Exit 0 alone is not evidence of a completed Play Mode coroutine: an import,
# license handoff, premature -quit or partial replay must never be called a pass.
def native_evidence(logfile,markers,failed_marker=None):
    if not logfile.is_file():return False
    marks=[re.compile(x) for x in markers];met=[False]*len(marks)
    with logfile.open(encoding='utf-8-sig',errors='replace') as source:
        for line in source:
            if failed_marker and failed_marker in line:return False
            for i,regex in enumerate(marks):
                if not met[i] and regex.search(line):met[i]=True
    return bool(marks) and all(met)

def player_evidence(executable,target):
    """Check engine companions and x64 executable format, not that the game launched."""
    def present(p):return p.is_file() and p.stat().st_size>0
    if not present(executable):return False
    with executable.open('rb') as data:
        head=data.read(64)
        if len(head)<64:return False
        if target=='windows':
            if head[:2]!=b'MZ':return False
            offset=int.from_bytes(head[60:64],'little')
            if offset<64 or offset+6>executable.stat().st_size:return False
            data.seek(offset)
            if data.read(6)!=bytes.fromhex('504500006486'):return False
            engine='UnityPlayer.dll'
        elif target=='linux':
            if head[:6]!=bytes.fromhex('7f454c460201') or head[18:20]!=bytes.fromhex('3e00'):return False
            engine='UnityPlayer.so'
        else:return False
    folder=executable.parent/'CubeShift_Data'
    return present(executable.parent/engine) and any(present(folder/key) for key in ('globalgamemanagers','data.unity3d'))

def main(argv=None):
    ap=argparse.ArgumentParser(description=__doc__)
    ap.add_argument('--python-only',action='store_true',help='Only the offline Python model/content/static gates; explicitly excludes production C#')
    ap.add_argument('--dotnet',default='dotnet',help='Path/name of .NET 10 SDK host')
    ap.add_argument('--deep',action='store_true',help='Rebuild every observable transition in a temporary directory and compare against the real C# controller')
    ap.add_argument('--unity',type=Path,help='Optional licensed matching Editor executable. Runs the native import, audio and all 50 Play Mode proofs in this checkout.')
    ap.add_argument('--strict-input',action='store_true',help='With --unity: require visible-camera hold-survey coverage and two closely timed real Input System taps (regular >=60 Hz update cadence recommended).')
    ap.add_argument('--build',choices=['windows','linux'],help='Explicitly build a local desktop player after the licensed gates')
    ap.add_argument('--native-logs',type=Path,help='Write distinct native Editor logs here (defaults to ignored Builds/QA)')
    ap.add_argument('--native-timeout',type=int,default=7200,help='Maximum seconds per licensed Editor process (default: 7200); an import/license stall is a failure, not a pass')
    ap.add_argument('--report',type=Path,help='Optional JSON result path (no machine name, private paths or credentials)')
    args=ap.parse_args(argv)
    if args.python_only and (args.unity or args.build or args.deep):ap.error('--python-only cannot run --deep, --unity or --build')
    if args.native_timeout<30:ap.error('--native-timeout must allow at least 30 seconds')
    if args.strict_input and not args.unity:ap.error('--strict-input requires --unity')
    if args.build and not args.unity:ap.error('--build requires --unity and target support')
    if args.unity and not args.unity.is_file():ap.error('--unity must name an existing, licensed Editor executable')
    dot=shutil.which(args.dotnet)
    if dot:dot=str(Path(dot).resolve())
    if not args.python_only and not dot:ap.error('.NET 10 SDK not found; provide --dotnet, or explicitly select --python-only')
    py=[sys.executable,'-B']
    steps=[]
    context=dict(os.environ,PYTHONDONTWRITEBYTECODE='1',PYTHONUTF8='1',PYTHONIOENCODING='utf-8',DOTNET_CLI_FORCE_UTF8_ENCODING='1',DOTNET_NOLOGO='1',DOTNET_CLI_TELEMETRY_OPTOUT='1')
    def call(name,cmd,kind,failfast=True,overrides=None):
        print(f'\n== {name} [{kind}] ==',flush=True)
        start=time.monotonic()
        try:
            result=subprocess.run([str(c) for c in cmd],cwd=ROOT,env=({**context,**overrides} if overrides else context),
                                  timeout=args.native_timeout if kind.startswith('licensed') else None)
        except subprocess.TimeoutExpired:
            steps.append(dict(name=name,gate=kind,code=124,seconds=round(time.monotonic()-start,3)))
            raise RuntimeError(f'{name} exceeded {args.native_timeout}s; no valid pass.') from None
        steps.append(dict(name=name,gate=kind,code=result.returncode,seconds=round(time.monotonic()-start,3)))
        if result.returncode and failfast:raise RuntimeError(f'{name} failed ({result.returncode})')
        return result.returncode
    def script(name,path,*options):call(name,py+[path,*options],'Python / no engine')
    def cs(name,project,*opts):
        call(name,[dot,'run','--project',project,'-c','Release',*(('--',*opts) if opts else ())],'actual C# / controlled host')
    status=0
    try:
        if sys.version_info<(3,10):raise RuntimeError('Python 3.10 or newer is required.')
        if not args.python_only:call('SDK version',[dot,'--version'],'toolchain')
        call('Release-gate negative controls (log/build/hierarchy)',py+['-m','unittest','discover','-s','Tools/Release','-p','test_*.py'],'Python / no engine')
        script('Portable Git paths, UTF-8 and CRLF fixture','Tools/Release/check_portability.py')
        script('51 shipping entries and direct references','Tools/Release/check_project.py')
        script('Reachable import references, hierarchy ownership and resource keys','Tools/Release/check_asset_graph.py')
        script('Mobile plugin archive identities and platform importer boundaries','Tools/Release/check_plugin_platforms.py')
        script('Bilingual fields, font graph and actual glyphs','Tools/Release/check_locales.py')
        script('Player-facing cover source','Tools/Release/make_cover.py','--check')
        script('Board authoring regressions','Tools/Content/test_authoring.py')
        script('Serialized content matches sources','Tools/Content/build_campaign.py')
        script('Bilingual length/fit audit','Tools/Content/check_text.py')
        script('SVG atlas freshness','Tools/Content/build_atlas.py')
        script('Mechanics / controlled design variants','Tools/Content/design_checks.py')
        script('Reachable A and B score bands','Tools/Content/rank_witnesses.py')
        script('Teaching examples','Tools/Content/teaching_checks.py')
        script('Pacing diagnostics','Tools/Content/pacing_checks.py')
        call('Independent solver / negative controls',py+['-m','unittest','discover','-s','Tools/CampaignQA','-p','test_*.py'],'Python / no engine')
        script('All S minima, route state and alternative input data','Tools/CampaignQA/campaign_qa.py','check',
               '--proof','Tools/CampaignQA/proof.md','--oracle','Tools/CampaignQA/turns.tsv','--probes','Tools/CampaignQA/probes.tsv','--verify-proof')
        script('Coordinate, orientation and link invariants','Tools/CampaignQA/invariants.py')
        script('Commitment/failure recovery','Tools/CampaignQA/recovery.py','--report','Tools/CampaignQA/recovery.md','--witness','Tools/CampaignQA/recovery.tsv','--verify')
        script('Quantized audio bank measurements','Tools/Audio/clockwork.py','verify')
        script('Bank regenerates bit-for-bit','Tools/Audio/clockwork.py','reproduce')
        if not args.python_only:
            cs('Progress, input, camera, art, locale and old records','Tools/ProgressQA/ProgressQA.csproj')
            call('Bilingual cold startup without installed Turkish culture data',[dot,'run','-c','Release','--no-build','--project','Tools/ProgressQA/ProgressQA.csproj','--','--minimal-locale'],'actual C# / invariant globalization',overrides={'DOTNET_SYSTEM_GLOBALIZATION_INVARIANT':'1'})
            cs('Opt-in local capture statistics, bounded lifecycle and measurement semantics','Tools/PerfQA/PerfQA.csproj')
            cs('Optional projected grid swipes and screen-space fallback','Tools/SwipeQA/SwipeQA.csproj')
            cs('Chapter-break ads, fake SDK only; no network','Tools/AdQA/AdQA.csproj')
            cs('Decoded audio, scheduling and bounded gain','Tools/Audio/Tests/SoundChecks.csproj')
            cs('All actual controller/builder and in-flight interruption simulations','Tools/TurnQA/TurnQA.csproj')
        if args.deep:
            with tempfile.TemporaryDirectory(prefix='cubeshift-graph-') as tmp:
                script('Independent observable full-state graph','Tools/CampaignQA/full_graph.py','--from','1','--to','50','--workers','1','--out',tmp)
                cs('Every physical transition + real rollbacks','Tools/TurnQA/TurnQA.csproj','--graph',tmp)
        if args.unity:
            base=[str(args.unity.resolve()),'-batchmode','-nographics','-projectPath',str(ROOT)]
            logs=(args.native_logs or ROOT/'Builds'/'QA').resolve();logs.mkdir(parents=True,exist_ok=True)
            # Unique files prevent a stale prior log from satisfying a new release.
            token=str(time.time_ns())
            def native(label,slug,method,kind,markers,options=(),artifact=None,failed_marker=None):
                logfile=logs/(slug+'-'+token+'.log')
                print(f'Native log: {logfile}',flush=True)
                call(label,base+['-logFile',logfile,'-executeMethod',method,*options],kind)
                if (not native_evidence(logfile,markers,failed_marker) or
                    artifact is not None and not player_evidence(artifact,args.build)):
                    steps[-1]['code']=125
                    raise RuntimeError(f'{label} exited 0 without its required completion evidence. See {logfile.name}.')
            # The Play Mode runners exit themselves; -quit would terminate before a result.
            native('Native asset import / shared rig','import','CubeShift.EditorTools.CampaignReleaseChecks.Check',
                   'licensed Unity Editor',[r'\[CUBE RELEASE\] PASS: 50 imported boards'],['-quit'])
            native('Native audio/FX lifecycle','audio','CubeShift.Audio.Editor.ContactAtlasCheck.RunBatch',
                   'licensed Unity Play Mode',[r'Contact Atlas LIVE PASS:'])
            padmarkers=[r'\[CampaignPadQA\] PASS']
            if args.strict_input:
                padmarkers.extend([r'Native hold-survey, ownership and resume passed\.',r'Native late input pair and independent Undo passed\.'])
            native('Native virtual gamepad and focus gates','pad','CubeShift.EditorTools.CampaignPadQA.Run',
                   'licensed Unity Play Mode / virtual device',padmarkers,
                   ['-cubeQAStrictInput','-cubeQAPadWindow'] if args.strict_input else (),failed_marker='[CampaignPadQA] FAIL')
            native('Native full campaign / menus','campaign','CubeShift.EditorTools.CampaignQAReplay.Run',
                   'licensed Unity Play Mode',[r'\[CampaignQA\] PASS level 50 .*50 stage\(s\)',r'Certified personal routes: 50 stages'],
                   ['-cubeQAFrom','1','-cubeQATo','50'],failed_marker='[CampaignQA] FAIL')
            if args.build:
                osname='Windows' if args.build=='windows' else 'Linux'
                target='StandaloneWindows64' if args.build=='windows' else 'StandaloneLinux64'
                artifact=ROOT/'Builds'/osname/('CubeShift.exe' if args.build=='windows' else 'CubeShift')
                native('Desktop player','build','CubeShift.EditorTools.CampaignReleaseChecks.Build'+osname,
                       'licensed Unity build',[r'\[CUBE RELEASE\] '+target+r' player ready:'],['-quit'],artifact)
    except (RuntimeError,OSError,KeyboardInterrupt) as problem:
        print(f'FAIL: {problem}',file=sys.stderr);status=1
    if args.report:
        report={'ok':not status,'python':platform.python_version(),'native_editor_requested':bool(args.unity),
                'desktop_build_requested':args.build,'deep_graph_requested':args.deep,'python_only':args.python_only,'gates':steps}
        args.report.parent.mkdir(parents=True,exist_ok=True)
        args.report.write_text(json.dumps(report,indent=2,ensure_ascii=False)+'\n',encoding='utf-8',newline='\n')
    print(f'\n{"PASS" if not status else "FAIL"}: {len(steps)} gates run. '
          +(('Native Editor requested; see individual results.' if args.unity else 'No licensed Unity Editor or player executed.')),flush=True)
    return status

if __name__=='__main__':sys.exit(main())
