#!/usr/bin/env python3
"""Encoding/checkout portability gate for the project's own tools, independent of an installed OS locale.

Emulates CP1254 defaults only for pathlib text operations inside a disposable fixture.
It deliberately does NOT claim that Windows, Unity, Android or a physical device ran.
"""
from collections import defaultdict
from pathlib import Path, PureWindowsPath
import ast
import runpy
import shutil
import subprocess
import sys
import tempfile
import unicodedata
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[2]
TEXT_ENCODINGS = {"utf-8", "utf8", "utf-8-sig", "ascii"}
CONTROL = {"bin", "obj", "__pycache__"}
RESERVED = {"CON", "PRN", "AUX", "NUL", *(f"COM{x}" for x in "123456789¹²³"), *(f"LPT{x}" for x in "123456789¹²³")}


def require(ok, reason):
    if not ok:
        raise ValueError(reason)


def text_contract():
    count = operations = 0
    for path in sorted((ROOT/"Tools").rglob("*.py")):
        if CONTROL.intersection(path.relative_to(ROOT/"Tools").parts):
            continue
        # Encode/decode policies must be visible in the callers rather than depend on
        # whichever terminal happened to launch them. verify.py's transport is audited too.
        tree = ast.parse(path.read_text(encoding="utf-8-sig"), filename=str(path))
        count += 1
        for node in ast.walk(tree):
            if not isinstance(node, ast.Call) or not isinstance(node.func, ast.Attribute):
                continue
            kwargs = {k.arg:k.value for k in node.keywords}
            name = node.func.attr
            def literal(key):
                value = kwargs.get(key)
                return value.value if isinstance(value, ast.Constant) else None
            context = f"{path.relative_to(ROOT)}:{node.lineno}"
            if name in ("read_text", "write_text"):
                operations += 1
                require(literal("encoding") in TEXT_ENCODINGS, context + ": use explicit UTF-8/ASCII encoding")
                if name == "write_text":
                    require(literal("newline") == "\n", context + ": generated text must use LF")
            elif name == "run" and isinstance(node.func.value, ast.Name) and node.func.value.id == "subprocess":
                if literal("text") is True or literal("universal_newlines") is True:
                    operations += 1
                    require(literal("encoding") == "utf-8", context + ": text subprocess needs explicit UTF-8")
    print(f"PASS: {operations} explicit text I/O contracts across {count} project tool scripts.")


def windows_paths():
    # Read index names as bytes, not the locale's or Git's quoted display of those names.
    # This respects LFS/historical vendored assets without rewriting any of them.
    if not shutil.which("git") or not (ROOT/".git").exists():
        print("SKIP: Git index path/attribute checks (not an indexed checkout).")
        return
    names = subprocess.check_output(["git","ls-files","-z"],cwd=ROOT).decode("utf-8").split("\0")[:-1]
    canonical = defaultdict(set)
    for name in names:
        require("\\" not in name, f"backslash in Git path: {name}")
        pure = PureWindowsPath(name)
        for part in pure.parts:
            require(part and not part.endswith((" ",".")) and
                    not any(ord(c)<32 or c in '<>:"|?*' for c in part) and
                    part.partition(".")[0].upper() not in RESERVED, f"invalid Windows path: {name}")
        canonical[unicodedata.normalize("NFC",name).casefold()].add(name)
        require(not (name.startswith("Tools/") and CONTROL.intersection(name.split("/"))),
                f"generated dependency/test output tracked: {name}")
    collisions = [sorted(v) for v in canonical.values() if len(v)>1]
    require(not collisions, f"Windows case/Unicode path collisions: {collisions}")
    fonts = sorted(n for n in names if Path(n).suffix.casefold() in (".ttf",".otf"))
    for name in fonts:
        data = (ROOT/name).read_bytes()
        require(data[:4] in (b"\x00\x01\x00\x00",b"true",b"OTTO"), f"Missing true font {name}; run git lfs pull")
        attr = subprocess.check_output(["git","check-attr","-z","filter","--",name],cwd=ROOT).split(b"\0")
        require(len(attr)==4 and attr[1:3]==[b"filter",b"lfs"], f"LFS filter missing for {name}")
    print(f"PASS: {len(names)} indexed files, no Windows path/case collision or tracked build cache; {len(fonts)} hydrated LFS fonts (including uppercase extension).")


def fixture():
    tmpbase = ROOT/"Assets/TextMesh Pro"
    # Only the actual files required by the two previously locale-broken tools.
    paths = [ROOT/"Tools/Release/check_locales.py",ROOT/"Tools/Release/make_cover.py",ROOT/"Tools/CampaignQA/level_data.py",
             ROOT/"Docs/cover.svg", tmpbase/"Resources/TMP Settings.asset"]
    for name in ("LiberationSans SDF.asset","LiberationSans SDF - Fallback.asset"):
        p = tmpbase/"Resources/Fonts & Materials"/name
        paths.extend((p,Path(str(p)+".meta")))
    font = tmpbase/"Fonts/LiberationSans.ttf"
    paths.extend((font,Path(str(font)+".meta")))
    paths.extend(sorted((ROOT/"Assets/Levels").glob("Level_*.asset")))
    require(len([x for x in paths if x.parent==ROOT/"Assets/Levels"])==50,"fixture requires all 50 stages")

    raw_read,raw_write = Path.read_text,Path.write_text
    def legacy_read(self, encoding=None, errors=None, **kwargs):
        return raw_read(self,encoding=encoding if encoding not in (None,"locale") else "cp1254",errors=errors,**kwargs)
    def legacy_write(self, data, encoding=None, errors=None, newline=None):
        return raw_write(self,data,encoding=encoding if encoding not in (None,"locale") else "cp1254",
                         errors=errors,newline=newline if newline is not None else "\r\n")
    def execute(script,*args):
        with patch.object(sys,"argv",[str(script),*args]):
            try: runpy.run_path(str(script),run_name="__main__")
            except SystemExit as end:
                if end.code not in (None,0): raise ValueError(f"{script.name}: {end.code}") from end

    with tempfile.TemporaryDirectory(prefix="Cube Shift Türkçe-") as scratch:
        base = Path(scratch)
        for p in paths:
            target = base/p.relative_to(ROOT)
            target.parent.mkdir(parents=True,exist_ok=True)
            contents = p.read_bytes()
            if p!=font:
                # Stronger than shipping .gitattributes: every fixture text file has checkout CRLF.
                contents=contents.replace(b"\r\n",b"\n").replace(b"\n",b"\r\n")
            target.write_bytes(contents)
        reference=(ROOT/"Docs/cover.svg").read_bytes().replace(b"\r\n",b"\n")
        with patch.object(Path,"read_text",legacy_read),patch.object(Path,"write_text",legacy_write):
            require(base.joinpath("Docs/cover.svg").read_bytes().count(b"\r\n")>0,"fixture not CRLF")
            execute(base/"Tools/Release/check_locales.py")
            execute(base/"Tools/Release/make_cover.py","--check")
            execute(base/"Tools/Release/make_cover.py")
        generated=(base/"Docs/cover.svg").read_bytes()
        require(generated==reference and b"\r" not in generated,"legacy locale changed generated UTF-8/LF cover bytes")
        print("PASS: actual locale/TTF and cover checks in simulated CP1254 + CRLF fixture; cover regenerates byte-exact UTF-8/LF at a Turkish/spaced path.")


if __name__=="__main__":
    text_contract()
    windows_paths()
    fixture()
