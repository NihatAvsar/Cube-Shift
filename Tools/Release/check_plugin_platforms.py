#!/usr/bin/env python3
"""Inspect the retained mobile SDK's native archive targets and actual payloads.
No Unity process, native SDK loading, Gradle/CocoaPods resolution, or network.
"""
import collections
import io
from pathlib import Path
import re
import struct
import sys
import zipfile

ROOT=Path(__file__).resolve().parents[2]
ANDROID="Assets/Plugins/Android/googlemobileads-unity.aar"
IOS="Assets/Plugins/iOS/unity-plugin-library.a"
OLD_TARGETS={"Android","Any","Editor","Linux","Linux64","LinuxUniversal","OSXIntel","OSXIntel64",
             "OSXUniversal","Web","WebStreamed","Win","Win64","WindowsStoreApps","iOS","tvOS"}


class ContractError(ValueError): pass


def need(ok,message):
    if not ok: raise ContractError(message)


def platform_data(text,where):
    # This installed vendor uses Unity's legacy serializedVersion: 1 dictionary.
    need("\nPluginImporter:\n  serializedVersion: 1\n" in text,where+": new/unsupported importer schema")
    start="  platformData:\n"; end="  userData:"
    need(text.count(start)==1 and text.count(end)==1,where+": missing or duplicated compatibility data")
    block=text.split(start,1)[1].split(end,1)[0]
    rows=re.findall(r"^    (\w+):\n      enabled: ([01])\n      settings:([^\n]*(?:\n        [^\n]*)*)",block,re.M)
    values={k:(flag=="1",settings) for k,flag,settings in rows}
    need(len(rows)==len(values) and set(values)==OLD_TARGETS,where+": missing, repeated or new target, review importer")
    return values


def expected_target(text,target,where):
    values=platform_data(text,where)
    enabled={k for k,(e,_) in values.items() if e}
    need(enabled=={target},where+": incorrect enabled platforms "+", ".join(sorted(enabled)))
    if target=="Android":
        need(re.search(r"\bCPU: AnyCPU\b",values[target][1]),where+": Android CPU filter incompatible with Java/managed archive")


def read_meta(path):
    return Path(str(path)+".meta").read_text(encoding="utf-8-sig")


def aar_info(blob):
    need(blob.startswith(b"PK\x03\x04"),"AAR isn't a ZIP (hydrate LFS if needed)")
    with zipfile.ZipFile(io.BytesIO(blob)) as archive:
        names=archive.namelist()
        need(archive.testzip() is None and {"AndroidManifest.xml","classes.jar"}<=set(names),
             "missing or damaged AAR manifest/classes")
        need(not any(re.search(r"(?i)^(?:jni/|.*\.(?:so|a|dll)$)",n) and not n.endswith("/") for n in names),
             "AAR now contains native code: review actual Android ABI coverage")
        with zipfile.ZipFile(io.BytesIO(archive.read("classes.jar"))) as jar:
            classes=[n for n in jar.namelist() if n.endswith(".class")]
            need(jar.testzip() is None and classes,"empty/damaged Android Java bytecode")
            for n in classes: need(jar.read(n).startswith(b"\xca\xfe\xba\xbe"),"non-class payload in Java archive")
    return len(classes)


def platform_histogram(archive):
    need(archive.startswith(b"!<arch>\n"),"fat slice not a static ar library")
    out=collections.Counter()
    p=8
    while p<len(archive):
        h=archive[p:p+60];need(len(h)==60 and h[-2:]==b"`\n","invalid ar member")
        length=int(h[48:58].strip());start=p+60;stop=start+length
        need(0<=length<=len(archive)-start,"ar member outside slice")
        member=archive[start:stop];name=h[:16].strip()
        if name.startswith(b"#1/"):
            n=int(name[3:]);need(0<=n<=len(member),"invalid ar filename length")
            member=member[n:]
        p=stop+(length%2)
        if member.startswith(b"\xcf\xfa\xed\xfe"): # little-endian Mach-O 64-bit
            need(len(member)>=32,"truncated Mach-O member")
            cpu,_,kind,count,cmd_bytes,_=struct.unpack_from("<IIIIII",member,4)
            need(kind==1 and 32+cmd_bytes<=len(member),"unexpected Mach-O object or truncated commands")
            pos=32;platform=[]
            for _ in range(count):
                need(pos+8<=32+cmd_bytes,"truncated Mach-O command")
                cmd,size=struct.unpack_from("<II",member,pos)
                need(size>=8 and pos+size<=32+cmd_bytes,"invalid Mach-O command size")
                if cmd==0x32: # LC_BUILD_VERSION, 2=iOS device / 7=iOS Simulator.
                    need(size>=24,"short build-version command")
                    platform.append(struct.unpack_from("<I",member,pos+8)[0])
                pos+=size
            need(pos==32+cmd_bytes and len(platform)==1,"missing unique Mach-O build platform")
            out[(cpu,platform[0])]+=1
    need(p==len(archive) and out,"missing/truncated native objects")
    return out


def ios_info(blob):
    need(len(blob)>=8,"missing fat library")
    magic,count=struct.unpack_from(">II",blob)
    need(magic==0xcafebabe and count==2,"expected installed SDK's two Mach-O fat slices; review new architecture")
    need(8+20*count<=len(blob),"truncated fat archive index")
    out=collections.Counter()
    for i in range(count):
        cpu,_,offset,size,_=struct.unpack_from(">IIIII",blob,8+20*i)
        need(offset>=8+count*20 and size>0 and offset+size<=len(blob),"fat slice outside archive")
        hist=platform_histogram(blob[offset:offset+size])
        need(all(tag[0]==cpu for tag in hist),"Mach-O object CPU differs from enclosing fat slice")
        out.update(hist)
    need(set(out)=={(0x1000007,7),(0x100000c,2)},"unexpected native target ABI; review SDK packaging")
    return out


def reject(action,description):
    try: action()
    except (ContractError,ValueError,zipfile.BadZipFile,struct.error): return
    raise ContractError("negative-control escaped: "+description)


def main():
    try:
        android=ROOT/ANDROID;ios=ROOT/IOS
        android_meta,ios_meta=read_meta(android),read_meta(ios)
        expected_target(android_meta,"Android",ANDROID)
        expected_target(ios_meta,"iOS",IOS)
        java_classes=aar_info(android.read_bytes());apple=ios_info(ios.read_bytes())
        # Retained platform-specific managed SDK facades are for their actual
        # target; ordinary cross-platform managed API assemblies are unchanged.
        for part,target in (("Android","Android"),("Ump.Android","Android"),("iOS","iOS"),
                            ("Ump.iOS","iOS"),("Unity","Editor"),("Ump.Unity","Editor")):
            path=ROOT/"Assets/GoogleMobileAds"/("GoogleMobileAds."+part+".dll")
            expected_target(read_meta(path),target,path.name)
            need(path.read_bytes().startswith(b"MZ"),path.name+": not a hydrated PE assembly")
        for path in (ROOT/"Assets/ExternalDependencyManager/Editor").rglob("*.dll"):
            meta=read_meta(path)
            # EDM importer has a smaller dictionary (not the mobile vendor's
            # legacy all-platform schema); all listed targets except Editor off.
            block=meta.split("  platformData:\n",1)[-1].split("  userData:",1)[0]
            rows=re.findall(r"^    (\w+):\n      enabled: ([01])$",block,re.M)
            need(rows and len(dict(rows))==len(rows) and {k for k,v in rows if v=="1"}=={"Editor"},
                 path.name+": EDM must remain editor-only")
        # Real payload patterns, not merely checking file extensions or names.
        reject(lambda:expected_target(android_meta.replace("Editor:\n      enabled: 0","Editor:\n      enabled: 1"),"Android",ANDROID),"desktop-enabled mobile AAR")
        reject(lambda:expected_target(ios_meta.replace("Any:\n      enabled: 0","Any:\n      enabled: 1"),"iOS",IOS),"Any Platform on Mach-O")
        reject(lambda:expected_target(android_meta.replace("Android:\n      enabled: 1","Android:\n      enabled: 0"),"Android",ANDROID),"disabled Android AAR")
        reject(lambda:aar_info(b"version https://git-lfs.github.com/spec/v1\n"),"unhydrated AAR")
        reject(lambda:ios_info(b"version https://git-lfs.github.com/spec/v1\n"),"unhydrated iOS archive")
        print(f"PASS Android-only Java AAR: {java_classes} checked class files, no bundled JNI ABI library; managed Android APIs target Android only.")
        print(f"PASS iOS-only Mach-O: {apple[0x1000007,7]} x86_64 simulator and {apple[0x100000c,2]} ARM64 device objects; no ARM64 simulator, Windows or Linux native binary.")
        print("PASS editor SDK isolation and 5 deliberately wrong archive/target controls. This is not a Unity import or platform build.")
        return 0
    except (ContractError,ValueError,OSError,zipfile.BadZipFile,struct.error) as e:
        print("FAIL: "+str(e),file=sys.stderr);return 1


if __name__=="__main__": sys.exit(main())
