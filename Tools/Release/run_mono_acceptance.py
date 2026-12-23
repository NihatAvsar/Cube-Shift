#!/usr/bin/env python3
"""Optional managed TurnQA on Unity's bundled Linux x86-64 Mono (NOT Play Mode).

Türkçe kullanım (Linux x86-64, Python 3.10+):
  python3 -B Tools/Release/run_mono_acceptance.py --data /yol/Editor/Data --dotnet /yol/dotnet
  python3 -B Tools/Release/run_mono_acceptance.py --data /yol/Editor/Data --dotnet /yol/dotnet --graph /yol/hazir-graf --out /yol/yeni-kanit-klasoru

Yerel Unity 6000.4.9f1 Data dizini ve .NET 10 SDK dotnet çalıştırıcısı
gerekir; indirme, dotnet restore, Unity Editor veya lisans işlemi yapılmaz.
Varsayılan: tüm gerçek kaynak bağlantılı TurnQA; --graph ile önceden
üretilen 50 bölümün diferansiyel grafı da denetlenir. --out verilmezse
derleme/geçici kanıtlar otomatik silinir. --out yeni/boş, depo DIŞINDA
bir klasör olmalı. Windows/macOS veya yerel oyun render testi değildir."""
from __future__ import annotations

import argparse
from contextlib import contextmanager
import glob
import hashlib
import os
from pathlib import Path
import platform
import re
import subprocess
import sys
import tempfile
import time
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
PROJECT = ROOT / "Tools" / "TurnQA"
REFERENCE_NAMES = (
    "mscorlib", "System", "System.Core", "System.Numerics",
    "System.Numerics.Vectors", "System.IO.Compression",
    "System.IO.Compression.FileSystem", "System.Runtime.Serialization",
)
# This is only compiler metadata for C# records plus a runtime identity check;
# there is no duplicate game behavior and no edited source copy.
ENTRY = r"""
namespace System.Runtime.CompilerServices { internal sealed class IsExternalInit {} }
internal static class MonoAcceptanceEntry {
    static string CheckAssembly(System.Reflection.Assembly assembly, string root) {
        string path = System.IO.Path.GetFullPath(assembly.Location);
        string prefix = root.TrimEnd(System.IO.Path.DirectorySeparatorChar) + System.IO.Path.DirectorySeparatorChar;
        if (!path.StartsWith(prefix, System.StringComparison.Ordinal))
            throw new System.InvalidOperationException("Assembly escaped the supplied Mono bundle: " + assembly.GetName().Name);
        return path.Substring(prefix.Length);
    }
    public static int Main(string[] args) {
        var runtime = System.Type.GetType("Mono.Runtime");
        if(runtime == null) throw new System.InvalidOperationException("Expected bundled Mono, not .NET Core");
        string root = System.IO.Path.GetFullPath(System.Environment.GetEnvironmentVariable("CUBESHIFT_MONO_ROOT"));
        string core = CheckAssembly(typeof(object).Assembly, root);
        if (core != "lib/mono/net_4_x-linux/mscorlib.dll")
            throw new System.InvalidOperationException("Unexpected core profile: " + core);
        string vectors = CheckAssembly(typeof(System.Numerics.Vector3).Assembly, root);
        var version = runtime.GetMethod("GetDisplayName", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        if (version == null) throw new System.InvalidOperationException("Mono runtime identity unavailable");
        System.Console.WriteLine("MONO: " + version.Invoke(null, null));
        System.Console.WriteLine("CORE: " + core);
        System.Console.WriteLine("VECTORS: " + vectors);
        return Program.Main(args);
    }
}
"""


def require(condition, message):
    if not condition:
        raise ValueError(message)


def digest(path):
    h = hashlib.sha256()
    with path.open("rb") as source:
        for chunk in iter(lambda: source.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def within(path, root):
    return path == root or root in path.parents


def explicit_file(path, label, *, executable=False):
    path = Path(path).expanduser().resolve()
    require(path.is_file(), f"Missing {label}; provide an installed local copy.")
    if executable:
        require(os.access(path, os.X_OK), f"{label} is not executable.")
    return path


def project_sources():
    """Read our deliberately simple source-linked csproj; fail if its schema drifts."""
    csproj = PROJECT / "TurnQA.csproj"
    doc = ET.parse(csproj).getroot()
    require(doc.tag == "Project" and doc.get("Sdk") == "Microsoft.NET.Sdk",
            "Unsupported TurnQA project; review the optional Mono runner for its new schema.")
    groups = list(doc)
    require(all(g.tag in ("PropertyGroup", "ItemGroup") and not g.attrib for g in groups),
            "Conditional/imported project items need explicit review in the Mono runner.")
    properties = {node.tag: (node.text or "").strip()
                  for group in doc.findall("PropertyGroup") for node in group}
    require(properties.get("TargetFramework") == "net10.0"
            and properties.get("EnableDefaultCompileItems", "true").lower() == "true"
            and not any(node.attrib for group in doc.findall("PropertyGroup") for node in group),
            "TurnQA target/default source rules changed. Review before using this extra runner.")
    require(all(node.tag == "Compile" and set(node.attrib) == {"Include"}
                for group in doc.findall("ItemGroup") for node in group),
            "Only explicit Compile Include source links are supported; do not silently omit new dependencies.")
    production = []
    for node in doc.iter("Compile"):
        pattern = node.attrib["Include"]
        require(";" not in pattern and "$" not in pattern,
                "Unsupported MSBuild source expression: " + pattern)
        linked = sorted(Path(p).resolve() for p in glob.glob(str(PROJECT / pattern), recursive=True))
        require(linked, "Source include matched nothing: " + pattern)
        for path in linked:
            require(path.is_file() and path.suffix == ".cs" and within(path, ROOT / "Assets" / "Scripts"),
                    "Expected a linked production C# file in Assets/Scripts.")
            production.append(path)
    tests = sorted(p.resolve() for p in PROJECT.rglob("*.cs")
                   if not {"obj", "bin"}.intersection(p.relative_to(PROJECT).parts))
    require(production and tests and len(set(production + tests)) == len(production + tests),
            "Empty, duplicate or ambiguous source list.")
    require(all(within(p, PROJECT) for p in tests), "Test source symlink escaped TurnQA.")
    symbols = properties.get("DefineConstants", "").replace("$(DefineConstants)", "").split(";")
    symbols = [s.strip() for s in symbols if s.strip()]
    require("ENABLE_INPUT_SYSTEM" in symbols and "DEVELOPMENT_BUILD" in symbols
            and all(re.fullmatch(r"[A-Za-z_][A-Za-z0-9_]*", s) for s in symbols),
            "Unsupported TurnQA preprocessor symbols.")
    warnings = [w.strip() for w in re.split(r"[,;]", properties.get("NoWarn", "").replace("$(NoWarn)", "")) if w.strip()]
    require(all(re.fullmatch(r"(?:CS)?\d+", w) for w in warnings), "Unsupported NoWarn property.")
    return csproj, production, tests, symbols, ",".join(w.replace("CS", "") for w in warnings)


def select_compiler(host):
    # Use an installed stable .NET 10 SDK next to the explicitly supplied dotnet.
    # Never run dotnet restore or choose an unrelated SDK from a global PATH.
    options = []
    for p in (host.parent / "sdk").glob("*/Roslyn/bincore/csc.dll"):
        v = p.parents[2].name
        if re.fullmatch(r"10\.\d+\.\d+", v):
            options.append((tuple(map(int, v.split("."))), p))
    require(options, "No installed stable .NET 10 SDK / Roslyn found beside --dotnet.")
    version, compiler = max(options)
    return ".".join(map(str, version)), compiler.resolve()


def graph_inputs(folder):
    if folder is None:
        return []
    require(folder.is_dir(), "--graph must be the complete pre-generated graph directory, not a single stage.")
    selected = []
    for number in range(1, 51):
        stem = f"Level_{number:02}.tsv"
        choices = [folder / (stem + ".gz"), folder / stem]
        files = [p for p in choices if p.is_file()]
        require(len(files) == 1, f"--graph requires exactly one {stem} or .gz.")
        selected.append(files[0])
    counts = sorted(folder.glob("graph-summary-*.tsv"))
    require(counts, "--graph missing the independent graph-summary-*.tsv manifest.")
    return selected + counts


def project_inputs():
    paths = [
        ROOT / "ProjectSettings" / "ProjectVersion.txt",
        ROOT / "Assets" / "Prefabs" / "CampaignRig.prefab",
        ROOT / "Assets" / "Prefabs" / "CampaignRig.prefab.meta",
        ROOT / "Assets" / "Scripts" / "LevelDesign" / "CampaignSceneEntry.cs.meta",
        *sorted((ROOT / "Assets" / "Levels").glob("Level_*.asset*")),
        *sorted((ROOT / "Assets" / "Prefabs" / "Tiles").glob("*.prefab*")),
        *sorted((ROOT / "Assets" / "Scripts" / "Tiles").glob("*.cs.meta")),
        *sorted((ROOT / "Assets" / "Scenes").glob("Level_*.unity*")),
        *sorted((ROOT / "Assets" / "Materials").rglob("*.mat*")),
        *sorted((ROOT / "Tools" / "CampaignQA").glob("*.tsv")),
    ]
    require(all(p.is_file() for p in paths), "Required authored source or oracle fixture is missing.")
    return paths


def snapshot(files):
    return [(role, name, path, digest(path)) for role, name, path in files]


def verify_unchanged(before):
    changed = [f"{role}:{name}" for role, name, path, old in before
               if not path.is_file() or digest(path) != old]
    require(not changed, "Inputs changed during acceptance; rerun against a frozen checkout: " + ", ".join(changed))


def fingerprint_text(rows):
    return "role\tsha256\tpath\n" + "".join(f"{r}\t{h}\t{n}\n" for r, n, _, h in rows)


def write_text(path, contents):
    path.write_text(contents, encoding="utf-8", newline="\n")


def rsp_quote(path):
    value = str(path)
    require(not any(c in value for c in ('"', '\n', '\r')),
            "Roslyn response path contains a quote or line break; choose a simpler scratch directory.")
    return '"' + value + '"'


@contextmanager
def scratch(output, data, host):
    def validate(p):
        require(not any(within(p, forbidden) for forbidden in (ROOT, data, host.parent)),
                "Acceptance output must be outside the project, Unity Data and dotnet installation.")
        require(not p.exists() or (p.is_dir() and not any(p.iterdir())),
                "--out must be a new or empty directory; existing evidence is not overwritten.")
    if output is None:
        with tempfile.TemporaryDirectory(prefix="cube-shift-mono-") as dirname:
            p = Path(dirname).resolve()
            validate(p)
            yield p
    else:
        p = output.expanduser().resolve()
        validate(p)
        p.mkdir(parents=True, exist_ok=True)
        yield p


def recorded_run(command, name, work, env, aliases, timeout):
    before = time.monotonic()
    def redact(text):
        for path, token in sorted(aliases.items(), key=lambda pair: len(str(pair[0])), reverse=True):
            text = text.replace(str(path), token)
        return text
    try:
        result = subprocess.run([str(x) for x in command], cwd=ROOT, env=env,
                                stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                                text=True, encoding="utf-8", errors="replace", timeout=timeout)
    except subprocess.TimeoutExpired as error:
        partial = error.stdout or ""
        if isinstance(partial, bytes):
            partial = partial.decode("utf-8", errors="replace")
        write_text(work / (name + ".log"), redact(partial))
        raise ValueError(f"{name} exceeded the {timeout:g}s timeout.") from error
    text = result.stdout or ""
    clean = redact(text)
    write_text(work / (name + ".log"), clean)
    if clean:
        print(clean, end="" if clean.endswith("\n") else "\n", flush=True)
    require(result.returncode == 0, f"{name} failed with exit code {result.returncode}; see diagnostics above.")
    print(f"{name}: passed in {time.monotonic() - before:.2f}s", flush=True)
    return text


def assert_runtime(text, bundle, fingerprinted):
    require(re.search(r"(?m)^MONO: .+$", text), "Bundled Mono identity was not emitted.")
    for role in ("CORE", "VECTORS"):
        match = re.search(rf"(?m)^{role}: (.+)$", text)
        require(match, "Missing assembly identity: " + role)
        actual = (bundle / match[1].strip()).resolve()
        require(within(actual, bundle) and actual in fingerprinted,
                "Runtime loaded an unfingerprinted assembly: " + role)
        print(f"{role} assembly SHA-256: {fingerprinted[actual]}", flush=True)


def accept(args):
    require(sys.platform.startswith("linux") and platform.machine().lower() in ("x86_64", "amd64"),
            "This optional runner is validated only on Linux x86-64 (bundled bin-linux64/mono).")
    data = args.data.expanduser().resolve()
    host = explicit_file(args.dotnet, "dotnet host", executable=True)
    bundle = (data / "MonoBleedingEdge").resolve()
    mono = explicit_file(bundle / "bin-linux64" / "mono", "bundled Linux Mono", executable=True)
    profile = (bundle / "lib" / "mono" / "net_4_x-linux").resolve()
    refs = [explicit_file(profile / (name + ".dll"), f"Mono profile assembly {name}") for name in REFERENCE_NAMES]
    require(within(mono, bundle) and all(within(p, bundle) for p in refs),
            "Bundled Mono/runtime references must not resolve outside the supplied bundle.")
    version, compiler = select_compiler(host)
    cp, production, tests, symbols, warnings = project_sources()
    graph = args.graph.expanduser().resolve() if args.graph else None
    gf = graph_inputs(graph)
    # The actual Vector3 implementation can come from the bundled GAC rather
    # than the reference-profile facade. Fingerprint both before execution.
    gac = sorted((bundle / "lib" / "mono" / "gac" / "System.Numerics").glob("*/System.Numerics.dll"))
    numerics = [p.resolve() for p in gac]
    files = [("project", str(cp.relative_to(ROOT)), cp),
             ("tool-source", str(Path(__file__).resolve().relative_to(ROOT)), Path(__file__).resolve())]
    files += [("production", str(p.relative_to(ROOT)), p) for p in production]
    files += [("test", str(p.relative_to(ROOT)), p) for p in tests]
    files += [("authored-input", str(p.relative_to(ROOT)), p) for p in project_inputs()]
    files += [("mono-profile", str(p.relative_to(bundle)), p) for p in refs]
    files += [("mono-gac", str(p.relative_to(bundle)), p) for p in numerics]
    files += [("tool", "bundled-mono/bin-linux64/mono", mono),
              ("tool", "dotnet-host", host), ("tool", f"sdk/{version}/Roslyn/csc.dll", compiler)]
    files += [("graph", p.name, p) for p in gf]
    before = snapshot(files)
    known = {p: h for role, _, p, h in before if role in ("mono-profile", "mono-gac")}
    project_version = (ROOT / "ProjectSettings" / "ProjectVersion.txt").read_text(encoding="utf-8-sig").splitlines()[0]
    print(f"Project targets {project_version}; compiler .NET SDK {version}; supplied Mono net_4_x-linux.", flush=True)
    print(f"Linking {len(production)} actual production sources and {len(tests)} actual test sources, no source-copy adaptation.", flush=True)
    with scratch(args.out, data, host) as out:
        write_text(out / "input-sha256.tsv", fingerprint_text(before))
        wrapper = out / "MonoAcceptanceEntry.cs"
        write_text(wrapper, ENTRY)
        exe = out / "TurnQAMono.exe"
        rsp = out / "compile.rsp"
        opts = ["/nologo", "/utf8output", "/target:exe", "/main:MonoAcceptanceEntry",
                "/langversion:latest", "/optimize+", "/deterministic+", "/nostdlib+",
                "/define:" + ",".join(symbols), "/out:" + rsp_quote(exe)]
        if warnings:
            opts.append("/nowarn:" + warnings)
        opts.extend("/reference:" + rsp_quote(p) for p in refs)
        opts.extend(rsp_quote(p) for p in production + tests + [wrapper])
        write_text(rsp, "\n".join(opts) + "\n")
        env = dict(os.environ)
        for key in ("MONO_PATH", "MONO_GAC_PREFIX", "MONO_ENV_OPTIONS", "MONO_CFG_DIR", "MONO_CONFIG_DIR",
                    "DOTNET_STARTUP_HOOKS", "DOTNET_ADDITIONAL_DEPS", "DOTNET_SHARED_STORE"):
            env.pop(key, None)
        env.update(DOTNET_ROOT=str(host.parent), DOTNET_ROOT_X64=str(host.parent), DOTNET_MULTILEVEL_LOOKUP="0",
                   DOTNET_CLI_HOME=str(out), DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1", DOTNET_NOLOGO="1",
                   DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_CLI_FORCE_UTF8_ENCODING="1", DOTNET_PROCESSOR_COUNT="1",
                   CUBESHIFT_MONO_ROOT=str(bundle))
        aliases = {ROOT: "<repo>", data: "<unity-data>", bundle: "<mono-bundle>",
                   host.parent: "<dotnet-home>", out: "<scratch>"}
        if graph is not None:
            aliases[graph] = "<graph>"
        try:
            try:
                recorded_run([host, compiler, "@" + str(rsp)], "compile", out, env, aliases, args.timeout)
            finally:
                # Do not preserve a response file containing operator-specific absolute paths.
                rsp.unlink(missing_ok=True)
            full = recorded_run([mono, exe], "default", out, env, aliases, args.timeout)
            assert_runtime(full, bundle, known)
            for marker in ("PASS: 50 serialized boards", "PASS: actual LevelBuilder.Start", "pre-commit 60 Hz sample boundaries"):
                require(marker in full, f"Default acceptance omitted its expected suite: {marker}")
            if graph is not None:
                result = recorded_run([mono, exe, "--graph", graph], "full-graph", out, env, aliases, args.timeout)
                assert_runtime(result, bundle, known)
                require(re.search(r"(?m)^PASS stage 01\.\.50:", result),
                        "Graph acceptance did not attest the entire 50-stage corpus.")
        finally:
            verify_unchanged(before)
        print("PASS: all source, authored-input and runtime-reference SHA-256 fingerprints unchanged.", flush=True)
        if args.out is not None:
            print("Explicit evidence folder contains input-sha256.tsv, compilation/run logs and the temporary test executable.")
    print("Managed acceptance only: no Unity Editor, player, license check, rendering, physical device or network action.")


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--data", required=True, type=Path, help="Local Linux Unity Editor/Data directory.")
    parser.add_argument("--dotnet", required=True, type=Path, help="Executable belonging to locally installed .NET 10 SDK.")
    parser.add_argument("--out", type=Path, help="Optional new/empty evidence directory outside repository/installations; default is temporary.")
    parser.add_argument("--graph", type=Path, help="Optional complete, pre-generated 50-stage differential graph directory (no generation/download).")
    parser.add_argument("--timeout", type=float, default=1800, help="Per subprocess timeout, seconds (default 1800).")
    args = parser.parse_args(argv)
    if not 1 <= args.timeout <= 86400:
        parser.error("--timeout must be 1–86400 seconds")
    try:
        accept(args)
    except (OSError, ValueError, ET.ParseError) as error:
        print("FAIL: " + str(error), file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
