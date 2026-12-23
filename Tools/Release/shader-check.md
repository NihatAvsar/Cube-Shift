# Optional standalone shader verification

The three project-native unlit URP shaders (CircuitSignalInk, FloorContact and
SignalShard) can also be checked without launching an Editor or a GPU. This
does not replace Unity's ShaderLab import, platform/variant generation,
shader-model 2.5 support, material blending/depth, pipeline pass selection,
linked stage interfaces, Android driver support or a rendered device test.

## Reproduce

Provide a conventional Microsoft [DirectXShaderCompiler](https://github.com/microsoft/DirectXShaderCompiler)
executable, Python 3.10+, and the **unmodified official** URP, Core and
URP-config directories matching the project's locked 17.4.0. The matching
official Unity 6000.4.9f1 distribution provides these under
`Editor/Data/Resources/PackageManager/BuiltInPackages`. Supply the package root
explicitly; the script refuses a different package version. It neither starts
Unity nor downloads, installs or edits any dependency.

```sh
python3 -B Tools/Release/check_shaders.py \
  --packages /path/to/BuiltInPackages \
  --dxc /path/to/dxc \
  --dxv /path/to/dxv \
  --spirv-val /path/to/spirv-val \
  --report /path/outside/the/project/shader-report.json
```

`--dxv` and `--spirv-val` are **optional** additional standalone validators;
omitting them is reflected in the result rather than counted as validation.
Only the HLSLPROGRAM blocks are read from the actual assets, with explicit
Unity vertex/fragment/target pragmas translated to ordinary command arguments.
The original include and shader bodies are retained. A new/unmodeled pragma
causes an actionable failure. Headers are exposed via read-only-use links or
unmodified scratch copies. The scratch shaders and binaries are removed on
exit. No generated shader code or vendor patch is committed.

All combinations use HLSL 2021, real URP platform/stage macros, the declared
(or default) Unity target macro, and DXC's own validation:

| Combination | Compiler output |
|:--|:--|
| Desktop D3D11 include path | DXIL vertex/pixel SM 6.0 |
| Desktop Vulkan | SPIR-V for Vulkan 1.1, SM 6.0 HLSL input |
| Mobile Vulkan precision | same SPIR-V target, with `SHADER_API_MOBILE` |
| Explicit native FP16 stress | same Vulkan target, mobile macro & SM 6.2 / `-enable-16bit-types` |

The desktop D3D11-*header* branch is **not** a D3D11 SM5 or legacy GPU
qualification: DXIL is modern DirectX shader bytecode. The FP16 stress path is
not a claim that Unity selects native FP16, nor that an Android GPU supports
its capabilities. The output parser checks container extents, shader kinds,
and actual SPIR-V entry-point execution models. A deliberately undefined
fragment symbol in a temporary copy must also be rejected for the expected
diagnostic, so an executable that does not actually compile cannot pass.

## Cloud reference run

Official Microsoft [DXC July 2025 package v1.8.2505.1](https://github.com/microsoft/DirectXShaderCompiler/releases/tag/v1.8.2505.1)
for Linux x86_64 (package SHA-256
`f2213da1fc99dc8778c8823078e16ba97c7f80f86a1d4520ab1adf4b462bc48c`;
self-reported library build `1.9(dev;4950-b106a961)`) and its included DXV.
Separately, the official Debian
[SPIRV-Tools package](https://packages.debian.org/trixie/amd64/spirv-tools/download)
reported v2025.1, with Debian package SHA-256
`2cc272ef1340cf0b47de6c5fcccaf91574d7a8f4061abb718d6c639463e85aab`.
Both archives were verified against their publishers and unpacked into cloud
scratch only, not installed in the OS or copied into this project.

- **24/24** entry-point compiles and **24/24** separate bytecode validator checks:
  6 DXV checks and 18 Vulkan 1.1 spirv-val checks.
- All three original shaders compiled both stages on all four combinations.
  The negative control failed as expected. Desktop paths emitted no warnings.
- On the mobile paths, the ordinary DXC invocation emits real precision
  diagnostics (not suppressed): 3,414 repeated URP header warning occurrences,
  including 12 constant-expression overflow warnings in vendor packing code;
  **14 project warning occurrences** (7 distinct sites/messages), all
  minimum-precision/half aliases in the explicit FP16 stress configuration.
  There are no remaining project warnings about losing precision in radial
  distance or chip derivative coverage: both calculations now use float
  through the bounded alpha and cast once at the final color output. Vertex
  color remains compact. The report keeps the precise diagnostics separately
  for vendor/project and prints project warnings; official headers are untouched.

A synthetic CPU rounding-boundary comparison checks normalized alpha over the
same formulas, not actual shader execution. With the prior early binary16
assignment and the new final-only binary16 output respectively:

| Numerical domain | Samples | Before: peak absolute alpha error | After |
|:--|--:|--:|--:|
| Radial contact UVs and actual intended opacity range | 66,564 | 0.00030514 | 0.00012191 |
| Chip signed distance, derivative width (including zero), compact vertex alpha | 60,030 | 0.00043296 | 0.00024375 |

All 126,594 outputs stayed bounded. These numbers isolate early-rounding effects;
the CPU model is not native floating-point, rasterization, multisampling or
phone-device evidence. Treat the optional FP16 result as a stress check, not a
reason to alter official headers or infer visually perfect edge coverage on phones.

This was a standalone compiler/bytecode validation run only. Native Unity
import, shader variant/linker behavior, mobile pixel appearance and GPU
performance remain separate release checks.
