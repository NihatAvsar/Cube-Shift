#!/usr/bin/env python3
"""Author, inspect and rebuild Cube Shift's original 'Contact Atlas' score and foley.

Python 3 standard library only. No downloaded samples, plugins, generated voices or MIDI assets.
All pitch, timing, resonators and envelopes are below. 'verify' only reads the existing bank.
"""
from array import array
import argparse
import math
from pathlib import Path
import struct
import sys
import wave

ROOT = Path(__file__).resolve().parents[2]
BANK = ROOT / "Assets/Audio/Resources/CubeShiftSound/contact-atlas.bytes"
RATE = 24_000
BEAT = 0.6                    # 100 BPM, 4/4, eight bars. All stems share the same transport.
LOOP_SAMPLES = 32 * 14_400
CHUNK = 4_800
TRACKS = ("Room", "Escapement", "Beacon", "RollA", "RollB", "RollC",
          "Click", "Back", "Select", "Fall", "Win", "Ice", "Jump", "Fracture",
          "Switch", "Reject", "Undo", "Turntable")
HEADER = struct.Struct("<4sII")
ENTRY = struct.Struct("<IIIhH")  # samples, absolute offset, payload bytes, initial value, step index
STEP = (7,8,9,10,11,12,13,14,16,17,19,21,23,25,28,31,34,37,41,45,50,55,60,
        66,73,80,88,97,107,118,130,143,157,173,190,209,230,253,279,307,337,371,408,
        449,494,544,598,658,724,796,876,963,1060,1166,1282,1411,1552,1707,1878,2066,
        2272,2499,2749,3024,3327,3660,4026,4428,4871,5358,5894,6484,7132,7845,
        8630,9493,10442,11487,12635,13899,15289,16818,18500,20350,22385,24623,
        27086,29794,32767)
INDEX = (-1,-1,-1,-1,2,4,6,8)
TAU = math.tau


def empty(n):
    return array("f", [0.0]) * n


def hz(midi):
    return 440.0 * 2.0 ** ((midi - 69) / 12.0)


def tone(out, start, duration, frequency, gain, attack, decay, partials, sweep=0, wrap=False):
    """Damped oscillator modes. Sweep in Hz/sec; integrate frequency to preserve phase."""
    first = round(start * RATE)
    count = round(duration * RATE)
    for multiple, strength, decay_scale in partials:
        freq = frequency * multiple
        if freq + abs(sweep * duration * multiple) >= RATE * 0.46:
            continue
        angle = TAU * freq / RATE
        bend = math.pi * sweep * multiple / (RATE * RATE)
        strike = 1.0
        strike_step = math.exp(-1.0 / (RATE * attack))
        ring = 1.0
        ring_step = math.exp(-1.0 / (RATE * decay * decay_scale))
        tail = max(1, min(round(RATE * 0.032), count // 6))
        last = count if wrap else min(count, len(out) - first)
        for j in range(max(0, last)):
            k = first + j
            if wrap and k >= len(out):
                k %= len(out)
            if k < 0:
                continue
            # A release at the exact end also prevents a crackle on very short UI cues.
            release = min(1.0, max(0.0, (count - 1 - j) / tail))
            out[k] += gain * strength * (1.0 - strike) * ring * release * math.sin(j * (angle + bend*j))
            strike *= strike_step
            ring *= ring_step


def brush(out, start, duration, gain, seed, decay, band=0.16, wrap=False):
    """Damped band-limited friction, distinct from a white-noise/gamepad click."""
    first = round(start * RATE)
    n = round(duration * RATE)
    smooth = slow = 0.0
    state = seed & 0xffffffff
    ring = 1.0
    step = math.exp(-1.0 / (RATE * decay))
    for j in range(n):
        k = first + j
        if k >= len(out):
            if not wrap:
                break
            k %= len(out)
        state = (1664525 * state + 1013904223) & 0xffffffff
        value = state * (2.0 / 4294967296.0) - 1.0
        smooth += band * (value - smooth)
        slow += 0.045 * (smooth - slow)
        env = min(1.0, j / 26.0, (n - 1 - j) / 150.0)
        out[k] += gain * env * ring * (smooth - slow)
        ring *= step


# Relative mode frequency, strength and decay time. Each instrument has a distinct contact.
FELT = ((1,.77,1), (2.002,.16,.46), (3.012,.09,.22), (4.98,.045,.13))
GLASS = ((1,.77,1), (2.011,.15,.68), (2.997,.11,.4), (5.08,.065,.21))
RUBBER = ((1,.68,1), (2,.28,.73), (3.005,.12,.41))
PLATE = ((1,.49,1), (1.486,.33,.68), (2.72,.27,.38), (4.61,.12,.25))
WOOD = ((1,.63,1), (1.608,.34,.58), (2.92,.16,.22))


def make_score():
    room, teeth, beacon = (empty(LOOP_SAMPLES) for _ in range(3))
    # A downbeat has a little felt dyad instead of a bright repeating tick. Voicings breathe
    # independently of the melodic track, so hearing a single stem is musically complete.
    chords = ((38,(53,57,60,64)), (34,(53,57,62,65)), (41,(53,57,60,67)),
              (36,(52,55,62,64)), (43,(53,58,62,69)), (38,(53,57,62,65)),
              (34,(53,57,62,64)), (45,(52,55,59,62)))
    for bar, (bass, chord) in enumerate(chords):
        beat0 = bar * 4
        start = beat0 * BEAT
        for i, key in enumerate(chord):
            tone(room, start + .018 + .032*i, 2.71 - .06*i, hz(key), (.29,.22,.18,.125)[i],
                 .038 + .004*i, 1.07 + .04*i, FELT, wrap=True)
        # Low rounded reed/reed-octave gives the bed body even on a phone.
        tone(room, start + .025, 1.07, hz(bass), .52, .024, .53, RUBBER, wrap=True)
        after = (1.75 if bar in (1,6) else 2.5 if bar in (3,7) else 2.25)
        tone(room, (beat0+after)*BEAT, .82, hz(bass+(7 if bar%2 else 12)), .24,
             .022,.39,RUBBER,wrap=True)
        tone(room,(beat0+3.42)*BEAT,.59,hz(chord[1]),.085,.036,.32,FELT,wrap=True)
        # A tiny mechanical clave, in 3+3+2 groupings. Less density on alternate bar endings.
        for j, (off, low, gain) in enumerate(((.05,83,.34),(1.55,92,.24),(3.02,111,.26))):
            if bar in (3,7) and j==2:
                continue
            at = (beat0+off)*BEAT
            tone(teeth,at,.165,low,gain,.005,.072,WOOD,sweep=-119,wrap=True)
            brush(teeth,at+.003,.07,.19,bar*111+j+43,.025,band=.34,wrap=True)
        for j, off in enumerate((.76,1.27,2.30,2.79,3.54)):
            if (bar+j)%4==0:
                continue
            at = (beat0+off)*BEAT
            tone(teeth,at,.070,713+71*(j%3),.065,.0022,.027,PLATE,wrap=True)
            brush(teeth,at+.003,.048,.16,bar*73+j+125,.020,band=.65,wrap=True)
    # Call, missing beat, answer. The second half echoes an octave lower, then leaves
    # almost a full beat of space before the top of the loop. Echo tails wrap naturally.
    phrase = ((.52,69,.40),(1.28,65,.27),(2.73,64,.32),(4.63,62,.39),(6.46,69,.25),
              (8.56,72,.40),(9.31,69,.25),(11.03,67,.37),(13.56,64,.30),(14.59,62,.18),
              (16.43,65,.41),(17.20,62,.28),(18.62,57,.33),(20.87,62,.32),(22.56,65,.29),
              (24.56,69,.36),(25.32,65,.26),(27.07,64,.30),(28.85,62,.29),(30.34,59,.21))
    for beat, key, amp in phrase:
        at = beat * BEAT
        tone(beacon,at,1.32,hz(key),amp,.008,.52,GLASS,wrap=True)
        tone(beacon,at+.43,1.0,hz(key),amp*.20,.024,.38,FELT,wrap=True)
    return [normalize(x,peak) for x,peak in zip((room,teeth,beacon),(.86,.78,.77))]


def normalize(samples, target):
    peak = max(abs(x) for x in samples)
    if peak <= 0:
        raise ValueError("silent instrument")
    scale = target/peak
    return array("h", (max(-32767,min(32767,round(32767*x*scale))) for x in samples))


def effect(name):
    durations = {"RollA":.15,"RollB":.155,"RollC":.16,"Click":.098,"Back":.17,"Select":.19,
                 "Fall":.66,"Win":1.48,"Ice":.30,"Jump":.39,"Fracture":.47,"Switch":.27,
                 "Reject":.23,"Undo":.38,"Turntable":.335}
    out = empty(round(durations[name]*RATE))
    if name.startswith("Roll"):
        k = ord(name[-1])-65
        # A small double contact (heel and settling corner). Same object, three weights.
        tone(out,.002,.105,118+5*k,.61,.0019,.038,WOOD,sweep=-280)
        tone(out,.030+.003*k,.11,181-9*k,.31,.002,.032,RUBBER,sweep=-135)
        brush(out,.005,.081,.29,7919+k,.028,band=.42)
        brush(out,.038,.043,.19,54+k,.019,band=.65)
    elif name in ("Click","Back","Select"):
        keys = {"Click":(74,), "Back":(71,64), "Select":(74,81)}[name]
        for i,key in enumerate(keys):
            tone(out,.003+i*.055,.14 if i else .1,hz(key),.49 if i else .36,.0028,.043,GLASS)
        brush(out,.001,.038,.11,911,.01,band=.5)
    elif name=="Fall":
        tone(out,.004,.53,330,.4,.012,.30,RUBBER,sweep=-485)
        tone(out,.052,.54,196,.32,.020,.30,WOOD,sweep=-248)
        brush(out,.06,.55,.21,499,.29,band=.18)
    elif name=="Win":
        # A short, original D(add9) answer rather than an unrelated stock fanfare.
        for i,(at,key) in enumerate(((.008,62),(.112,69),(.264,74),(.452,76),(.682,78),(.686,69))):
            tone(out,at,min(.78,1.47-at),hz(key),.31 if i<4 else .23,.005,.37,GLASS)
        tone(out,.67,.78,hz(50),.29,.021,.38,RUBBER)
    elif name=="Ice":
        brush(out,.002,.27,.67,1021,.13,band=.38)
        tone(out,.025,.24,1063,.095,.012,.11,GLASS,sweep=-210)
        tone(out,.10,.18,1411,.045,.012,.085,GLASS,sweep=132)
    elif name=="Jump":
        tone(out,.004,.28,159,.46,.010,.16,RUBBER,sweep=1130)
        tone(out,.146,.23,hz(74),.17,.009,.10,GLASS)
        brush(out,.018,.19,.15,9901,.11,band=.30)
    elif name=="Fracture":
        for i,(at,base) in enumerate(((.002,157),(.024,333),(.059,451),(.123,288),(.206,514))):
            tone(out,at,.18,base,.40/(1+.42*i),.002,.045,PLATE,sweep=-170)
            brush(out,at,.14,.36/(1+.20*i),533+i*81,.043,band=.52)
    elif name=="Switch":
        tone(out,.001,.115,148,.49,.0019,.048,WOOD)
        tone(out,.055,.208,hz(73),.27,.004,.075,GLASS)
        brush(out,.003,.063,.28,553,.024,band=.72)
    elif name=="Turntable":
        # A bearing turns, then two differently voiced detents settle into a quarter-turn.
        tone(out,.004,.185,133,.27,.012,.112,PLATE,sweep=365)
        brush(out,.008,.186,.25,7331,.086,band=.34)
        for at,f,g in ((.105,244,.32),(.192,183,.48)):
            tone(out,at,.132,f,g,.002,.043,WOOD)
            brush(out,at+.002,.052,.20,8181,.019,band=.64)
    elif name=="Reject":
        for at,f in ((.003,147),(.092,130.8)):
            tone(out,at,.126,f,.38,.003,.055,WOOD)
    elif name=="Undo":
        for at,f in ((.004,hz(69)),(.092,hz(64)),(.171,hz(62))):
            tone(out,at,.205,f,.31,.009,.088,GLASS)
    else:
        raise ValueError(name)
    # Taper edges exactly; ADPCM quantization may leave a residue of a few PCM units.
    for i in range(min(len(out),round(.012*RATE))):
        out[-1-i] *= i / (.012*RATE)
    peak = {"Ice":.60,"Click":.67,"Back":.73,"Select":.71,"Reject":.66,"Win":.91}.get(name,.83)
    return normalize(out,peak)


def advance(pred, index, code):
    step = STEP[index]
    delta = (step>>3) + ((step>>2) if code&1 else 0) + ((step>>1) if code&2 else 0) + (step if code&4 else 0)
    pred = max(-32768,min(32767,pred+(-delta if code&8 else delta)))
    index = max(0,min(88,index+INDEX[code&7]))
    return pred,index


def encode(samples):
    # One seeded predictor per track. Header allows direct seek to each cue; sequential
    # decode retains predictor across main-thread upload chunks, including odd boundaries.
    pred, index = int(samples[0]),0
    data = bytearray(len(samples)//2)
    for i in range(1,len(samples)):
        delta = samples[i]-pred
        code = 8 if delta<0 else 0
        delta = abs(delta)
        step = STEP[index]
        for bit, level in ((4,step),(2,step>>1),(1,step>>2)):
            if delta>=level:
                delta-=level
                code|=bit
        pred,index = advance(pred,index,code)
        off = i-1
        data[off//2] |= code << (4*(off&1))
    return data


def decode(data, count, pred, index):
    out = array("h",[pred])
    for j in range(count-1):
        code = (data[j//2] >> (4*(j&1))) & 15
        pred,index = advance(pred,index,code)
        out.append(pred)
    return out


def render():
    scores = make_score()
    tracks = scores + [effect(name) for name in TRACKS[3:]]
    table, body = bytearray(),bytearray()
    offset = HEADER.size + len(tracks)*ENTRY.size
    for pcm in tracks:
        payload = encode(pcm)
        table += ENTRY.pack(len(pcm),offset+len(body),len(payload),pcm[0],0)
        body.extend(payload)
    return HEADER.pack(b"CSB1",RATE,len(tracks))+table+body


def read_bank(blob):
    if len(blob)<HEADER.size or HEADER.unpack_from(blob)!=(b"CSB1", RATE,len(TRACKS)):
        raise ValueError("wrong header")
    pcm_tracks = []
    cursor = HEADER.size+ENTRY.size*len(TRACKS)
    for i in range(len(TRACKS)):
        n,offset,size,pred,index = ENTRY.unpack_from(blob,HEADER.size+i*ENTRY.size)
        if (offset!=cursor or size!=n//2 or not 0<n<=LOOP_SAMPLES or
            offset+size>len(blob) or index>88 or (i<3 and n!=LOOP_SAMPLES) or (i>=3 and n>RATE*2)):
            raise ValueError(f"bad bounds on track {i}")
        pcm_tracks.append(decode(memoryview(blob)[offset:offset+size],n,pred,index))
        cursor += size
    if cursor != len(blob):
        raise ValueError("trailing data")
    return pcm_tracks


def verify(blob, verbose=True):
    tracks = read_bank(blob)
    for i,(name,x) in enumerate(zip(TRACKS,tracks)):
        peak = max(map(abs,x))/32768
        rms = math.sqrt(sum(v*v for v in x)/len(x))/32768
        dc = abs(sum(x)/len(x))/32768
        seam = abs(x[0]-x[-1])/32768
        if not (.12<peak<.95 and .012<rms<.6 and dc<.009):
            raise ValueError(f"{name}: unexpected level (peak {peak}, rms {rms}, DC {dc})")
        if i<3:
            if seam>=.020:
                raise ValueError(f"{name}: discontinuous loop: {seam}")
        elif abs(x[0])>12 or abs(x[-1])>60:
            raise ValueError(f"{name}: cue edge residue too high: {x[0]}, {x[-1]}")
        if verbose:
            print(f"{name:10s} {len(x)/RATE:6.3f}s  pk {peak:.4f}  RMS {rms:.4f}  DC {dc:.5f}  edge {seam:.5f}")
    if len(blob)>800_000 or LOOP_SAMPLES%CHUNK:
        raise ValueError("size/chunk budget")
    return tracks


def export_preview(path, tracks):
    # Identical per-source gains to the runtime; no mastering gain or post-processing.
    # Menu -> selection -> active play -> objective near completion -> pause -> win.
    n = RATE*27
    design = ((0,(.59,.045,.34)),(4,(.57,.2363,.1804)),(7,(.57,.31,.10)),
              (14,(.51,.24,.24)),(19,(.63,.025,.08)),(22,(.55,.085,.32)))
    out = empty(n)
    weights = list(design[0][1]); target = weights[:]; section=0
    mix_rate = 1-math.exp(-3.0/(1.25*RATE))
    for i in range(n):
        if section+1<len(design) and i>=design[section+1][0]*RATE:
            section+=1; target=design[section][1]
        for k in range(3):
            weights[k]+=(target[k]-weights[k])*mix_rate
            out[i] += tracks[k][i%LOOP_SAMPLES]/32768*weights[k]*.55*.72
    cues = ((4,"Click"),(7,"Select"),(8.4,"RollA"),(8.76,"RollB"),(9.1,"RollC"),
            (9.7,"Switch"),(10.5,"Ice"),(10.92,"Jump"),(12.4,"Fracture"),
            (13.2,"Turntable"),(14.1,"Reject"),(15.2,"Undo"),(17.3,"Fall"),(19.1,"Back"),(22.05,"Win"))
    priorities={"Win":4,"Fall":3,"RollA":0,"RollB":0,"RollC":0,"Ice":1,"Reject":1}
    active=[(round(at*RATE),tracks[TRACKS.index(name)],.84+.04*priorities.get(name,2)) for at,name in cues]
    for start,x,w in active:
        for j,v in enumerate(x):
            tick=start+j
            if tick>=n: break
            denom=max(1,sum(weight for at,samples,weight in active if at<=tick<at+len(samples)))
            out[tick] += v/32768*.42*.86*w/denom
    pcm = array("h",(round(max(-1,min(1,x))*32767) for x in out))
    if sys.byteorder=="big": pcm.byteswap()
    with wave.open(str(path),"wb") as w:
        w.setparams((1,2,RATE,len(pcm),"NONE","not compressed"))
        w.writeframes(pcm.tobytes())
    print(f"Wrote 27s reference to {path} (mixed peak {max(map(abs,out)):.3f}).")


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action",choices=("build","verify","reproduce","preview"))
    parser.add_argument("--bank",type=Path,default=BANK)
    parser.add_argument("--output",type=Path,help="preview WAV output path (outside the checked-in bank)")
    args=parser.parse_args()
    if args.action=="build":
        blob=render(); verify(blob); args.bank.write_bytes(blob)
    else:
        blob=args.bank.read_bytes(); tracks=verify(blob)
        if args.action=="reproduce" and blob!=render():
            raise SystemExit("generated bytes differ")
        if args.action=="preview":
            if not args.output: parser.error("preview requires --output")
            export_preview(args.output,tracks)
    print(f"PASS: {len(TRACKS)} tracks; {len(blob):,} bytes; {LOOP_SAMPLES:,} aligned score frames.")
if __name__=="__main__":
    main()
