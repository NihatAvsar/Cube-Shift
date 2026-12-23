# Clone and retained mobile SDK smoke

## Verified in an isolated local cloud checkout

- All **54** Git LFS pointers are unchanged between the original HEAD and
  release candidate index. All 54 hydrated project files and matching local
  LFS objects were checked by SHA-256 and size (7,853,978 bytes). This includes
  the seven original font payloads and their uppercase extension.
- A new disposable local Git clone, with LFS smudge disabled and verified
  payloads copied only to its isolated object cache, reproduced the old HEAD
  failure: 53/54 hydrated; the uppercase `Electronic Highway Sign.TTF`
  remained an LFS pointer. Applying the candidate's `*.TTF lfs` attributes
  fix then invoking actual `git lfs checkout` hydrated **54/54** with exact
  content identities and no unexpected working-tree changes.
- No network Git/LFS push, remote object change or owner device action
  occurred. The clean clone exercise proves local object/attribute
  distributability. It does not establish future remote availability,
  authentication, subscription/quota or CDN delivery.

## Platform-specific SDK archives

The vendor's inherited legacy importer metadata enabled both the Android
AAR and iOS static library for Editor, Windows x86/x64, Linux and macOS.
Only their compatibility enable flags were corrected; original files,
metadata GUIDs, vendor labels, CPU fields and Android/iOS targets are
preserved. This follows the Unity 6
[plug-in platform configuration](https://docs.unity3d.com/6000.0/Documentation/Manual/plug-in-inspector.html)
and [Android AAR](https://docs.unity3d.com/6000.0/Documentation/Manual/AndroidAARPlugins.html)
conventions. The installed Google Ads Editor sources have no direct need to
load either native archive into the Editor. The corresponding official
[EDM 1.2.187 Version Handler](https://github.com/googlesamples/unity-jar-resolver/blob/v1.2.187/source/VersionHandlerImpl/src/VersionHandlerImpl.cs)
skips a single current asset without explicit platform/.NET targeting
labels (these files have the inherited version/export labels only).

```sh
python3 -B Tools/Release/check_plugin_platforms.py
```

Measured static results:

- **Android:** the retained AAR is a valid ZIP archive with a manifest,
  resources and an intact `classes.jar` containing 196 class-file entries.
  There are no embedded JNI .so files in this particular AAR. It is now
  compatible only with Android, without introducing an ABI filter.
- **iOS:** the archived Mach-O objects report 32 x86_64 iOS Simulator
  objects and 32 ARM64 physical iOS objects. The file is now compatible
  only with iOS. This archive does **not** provide ARM64 Simulator objects,
  a Windows library or a Linux library. Native iOS builds are not qualified.
- Android/iOS managed SDK facades remain platform-specific; the vendor's
  Unity placeholders and External Dependency Manager stay Editor-only.
  All five deliberately wrong target/archive fixtures were rejected.
- The Android project is configured ARM64 and minimum API 26, with target
  API auto-selected by the installed Android tools. The existing Gradle
  templates request Maven Android Ads 25.3.0 and UMP 4.0.0 plus AndroidX
  dependencies. The package lock has registry and builtin dependencies,
  no external local/file package references. Gradle resolution, actual
  architecture of transitive Maven binaries, Android device consent,
  ads, signing credentials, target API compliance and remote registry
  availability require separate qualification. No ad account, API ID,
  consent record, keystore or signing information was changed.

## Inherited assets and scope

The existing Google Mobile Ads and External Dependency Manager license
texts remain in place (Apache 2.0). Existing TMP font license notes have
also been retained. The old example-only Electronic Highway Sign TTF has
no separate license text located alongside it; this audit does not attest
broader rights in third-party example assets or change them. No new
proprietary SDK binary, font, or vendor source was added.

The production Resources calls (campaign atlas, audio bank, signal-shard
shader, contact and circuit materials) are covered by the targeted asset
graph. A whole-tree scan also identified inherited unused TMP example
material references to HDRP metadata and two unresolved example texture
references, the TMP Settings optional default sprite reference, and
unresolved Editor-only SDK placeholder prefab references. No production
sprite markup or Editor ad use was identified. These are not a demonstrated
campaign failure, but the targeted graph does not qualify arbitrary vendor
examples; real Unity import and build logs can still reveal issues.

## Fresh recipient smoke

1. Ensure Git LFS is installed and configured before fetching/cloning the
   authorized repository. In the fresh checkout, run `git lfs pull`,
   `git lfs ls-files -l` (hydrated files should be marked `*`), then
   `python3 -B Tools/Release/check_portability.py` and the platform gate above.
   Use only the repository/remote already authorized by its owner.
2. Run the standard release verification with .NET 10. This permits offline
   source/asset checks after the actual dependencies are present.
3. In a licensed Unity **6000.4.9f1** checkout, import with the correct
   Build Support installed, use the documented native release verification,
   then build separately for Windows x64 and Linux x64. Inspect the build
   output: no Android AAR or iOS static archive should be shipped as a
   desktop-compatible native plug-in. Exercise MainMenu and normal stage
   completion offline.
4. Separately build Android with the correct SDK/NDK/OpenJDK/Maven access
   and test the physical device's game input, offline flow, audio and
   optional ads using authorized configuration/test facilities. Do not
   interpret the static gate as an APK/AAB or a monetization qualification.

This report is a source/archive/metadata and clean local clone audit only.
No licensed engine or Android/iOS/desktop binary was produced here.
