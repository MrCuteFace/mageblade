"""
MAGEBLADE soundtrack — original score, written as code.

Renders with FluidSynth + the MuseScore_General soundfont (MIT) and writes OGG files
into Assets/MageBlade/Resources/Music:

  menu.ogg            "Embers of the Arena"   72 BPM, 16 bars, loop
  combat_base.ogg     "Steel Feeds the Storm" 110 BPM, 32 bars, loop  (strings, choir, harp)
  combat_drums.ogg      ... same length, sample-aligned            (timpani, taiko, toms)
  combat_heroic.ogg     ... same length, sample-aligned            (horns, high strings, brass)
  boss.ogg            "The Hollow King"       132 BPM, 32 bars, loop
  sting_victory.ogg   short fanfare
  sting_defeat.ogg    short lament

Seamless loops: each loop is rendered three times back to back and the middle pass is kept,
so reverb/release tails from the previous pass are already present at the loop point.

Usage:  python compose.py   (paths below; requires mido, numpy, scipy, ffmpeg on PATH)
"""
import os
import subprocess

import mido
import numpy as np
from scipy.io import wavfile

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(PROJECT, "Assets", "MageBlade", "Resources", "Music")
TOOLS = r"D:\Unity\Builds\MusicTools"
FLUIDSYNTH = os.path.join(TOOLS, "fluidsynth", "fluidsynth-v2.6.1-win10-x64-cpp11", "bin", "fluidsynth.exe")
SF2 = os.path.join(TOOLS, "MuseScore_General.sf2")
WORK = os.path.join(TOOLS, "work")
SR = 44100
TPB = 480  # ticks per beat

# ---------------------------------------------------------------- GM programs
STRINGS, STRINGS2, TREM, PIZZ, CELLO, CBASS = 48, 49, 44, 45, 42, 43
CHOIR, OOHS = 52, 53
HORN, TROMBONE, TRUMPET, TUBA, BRASS = 60, 57, 56, 58, 61
TIMPANI, HARP, CELESTA, BELLS, TAIKO = 47, 46, 8, 14, 116
FLUTE, OBOE = 73, 68
DRUMS = 9  # channel
KICK, SNARE, LOWTOM, MIDTOM, HITOM, CRASH, CHINA, RIDE = 36, 38, 41, 45, 48, 49, 52, 51

NOTE = {"C": 0, "C#": 1, "Db": 1, "D": 2, "D#": 3, "Eb": 3, "E": 4, "F": 5, "F#": 6, "Gb": 6,
        "G": 7, "G#": 8, "Ab": 8, "A": 9, "A#": 10, "Bb": 10, "B": 11}


def n(name):
    """'D4' -> MIDI number (C4 = 60)."""
    i = 2 if len(name) > 2 and name[1] in "#b" else 1
    return 12 * (int(name[i:]) + 1) + NOTE[name[:i]]


# chord name -> (root pitch class name, quality)
def chord_tones(ch):
    root = ch.rstrip("m") if not ch.endswith("maj") else ch
    minor = ch.endswith("m") and not ch.endswith("maj")
    r = NOTE[root]
    return r, [0, 3 if minor else 4, 7]


class Song:
    def __init__(self, bpm, beats_per_bar=4):
        self.bpm = bpm
        self.bpb = beats_per_bar
        self.events = {}      # (channel) -> list of (tick, msg)
        self.programs = {}

    def program(self, ch, prog, vol=100, pan=64, reverb=60, chorus=0):
        self.programs[ch] = (prog, vol, pan, reverb, chorus)

    def note(self, ch, pitch, beat, dur, vel=90):
        if isinstance(pitch, str):
            pitch = n(pitch)
        t0 = int(round(beat * TPB))
        t1 = int(round((beat + dur) * TPB)) - 2
        ev = self.events.setdefault(ch, [])
        ev.append((t0, mido.Message("note_on", channel=ch, note=pitch, velocity=max(1, min(127, int(vel))))))
        ev.append((t1, mido.Message("note_off", channel=ch, note=pitch, velocity=0)))

    def chord(self, ch, pitches, beat, dur, vel=80):
        for p in pitches:
            self.note(ch, p, beat, dur, vel)

    def cc(self, ch, ctrl, value, beat):
        self.events.setdefault(ch, []).append((int(round(beat * TPB)), mido.Message("control_change", channel=ch, control=ctrl, value=value)))

    def save(self, path, channels=None, repeat=1, loop_beats=None, tail_beats=8):
        mid = mido.MidiFile(ticks_per_beat=TPB)
        meta = mido.MidiTrack()
        meta.append(mido.MetaMessage("set_tempo", tempo=mido.bpm2tempo(self.bpm), time=0))
        mid.tracks.append(meta)
        chans = channels if channels is not None else sorted(self.events.keys())
        loop_ticks = int(round((loop_beats or 0) * TPB))
        end_tick = 0
        for ch in chans:
            if ch not in self.events:
                continue
            tr = mido.MidiTrack()
            if ch in self.programs and ch != DRUMS:
                prog, vol, pan, rev, cho = self.programs[ch]
                tr.append(mido.Message("program_change", channel=ch, program=prog, time=0))
            if ch in self.programs:
                prog, vol, pan, rev, cho = self.programs[ch]
                for c, v in ((7, vol), (10, pan), (91, rev), (93, cho)):
                    tr.append(mido.Message("control_change", channel=ch, control=c, value=v, time=0))
            evs = []
            for k in range(repeat):
                evs += [(t + k * loop_ticks, m) for t, m in self.events[ch]]
            evs.sort(key=lambda e: (e[0], 0 if e[1].type == "note_off" else 1))
            last = 0
            for t, m in evs:
                tr.append(m.copy(time=t - last))
                last = t
            end_tick = max(end_tick, last)
            mid.tracks.append(tr)
        # pad the file so the renderer keeps the release/reverb tail
        meta.append(mido.MetaMessage("end_of_track", time=end_tick + int(tail_beats * TPB)))
        mid.save(path)

    def beats_to_sec(self, beats):
        return beats * 60.0 / self.bpm


# ---------------------------------------------------------------- rendering
def render(midi_path, wav_path, gain=0.6):
    subprocess.run([FLUIDSYNTH, "-ni", "-q", "-g", str(gain), "-r", str(SR), "-R", "1", "-C", "0",
                    "-F", wav_path, SF2, midi_path], check=True)
    sr, data = wavfile.read(wav_path)
    data = data.astype(np.float32)
    if data.dtype != np.float32 or np.abs(data).max() > 2:
        data /= 32768.0
    return data


def render_loop(song, name, channels, loop_beats):
    """Render 3 passes, keep the middle one -> sample-exact seamless loop."""
    os.makedirs(WORK, exist_ok=True)
    mp = os.path.join(WORK, name + ".mid")
    wp = os.path.join(WORK, name + "_raw.wav")
    song.save(mp, channels, repeat=3, loop_beats=loop_beats)
    data = render(mp, wp)
    L = int(round(song.beats_to_sec(loop_beats) * SR))
    if data.shape[0] < 3 * L:
        data = np.pad(data, ((0, 3 * L - data.shape[0]), (0, 0)))
    seg = data[L:2 * L].copy()
    # FluidSynth schedules events on 64-sample blocks, so passes are not bit-identical.
    # Crossfade the last 50 ms of the kept pass into the audio that originally led into
    # its first sample (end of pass 1): the loop point then flows exactly into seg[0].
    N = int(0.05 * SR)
    w = np.linspace(0.0, 1.0, N)[:, None]
    seg[-N:] = seg[-N:] * (1 - w) + data[L - N:L] * w
    return seg


def render_once(song, name, channels=None, tail_beats=10):
    os.makedirs(WORK, exist_ok=True)
    mp = os.path.join(WORK, name + ".mid")
    wp = os.path.join(WORK, name + "_raw.wav")
    song.save(mp, channels, repeat=1, tail_beats=tail_beats)
    data = render(mp, wp)
    # trim trailing silence
    mag = np.abs(data).max(axis=1)
    idx = np.nonzero(mag > 1e-4)[0]
    end = (idx[-1] + int(0.3 * SR)) if len(idx) else len(data)
    return data[:end]


def write_ogg(data, name, quality=6):
    os.makedirs(OUT, exist_ok=True)
    wav = os.path.join(WORK, name + ".wav")
    wavfile.write(wav, SR, (np.clip(data, -1, 1) * 32767).astype(np.int16))
    ogg = os.path.join(OUT, name + ".ogg")
    subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-i", wav, "-c:a", "libvorbis", "-q:a", str(quality), ogg], check=True)
    print("  wrote", os.path.relpath(ogg, PROJECT), "%.1fs" % (len(data) / SR))


def normalize_group(stems, peak_db=-1.0):
    """One common gain for a group of stems so their *sum* peaks at peak_db."""
    total = sum(stems)
    peak = np.abs(total).max()
    g = (10 ** (peak_db / 20)) / max(peak, 1e-6)
    return [s * g for s in stems]


# ================================================================ COMBAT
def combat():
    s = Song(110)
    BASE = [0, 1, 2, 3]        # low strings, contrabass, choir, harp
    DRUM = [4, 5, DRUMS]       # timpani, taiko, kit
    HERO = [6, 7, 8]           # horns, high strings, brass section
    s.program(0, STRINGS, 108, 52, 70)
    s.program(1, CBASS, 100, 60, 50)
    s.program(2, CHOIR, 78, 70, 100, 30)
    s.program(3, HARP, 80, 80, 80)
    s.program(4, TIMPANI, 110, 64, 60)
    s.program(5, TAIKO, 96, 56, 50)
    s.program(DRUMS, 0, 92, 64, 50)
    s.program(6, HORN, 110, 50, 80)
    s.program(7, STRINGS2, 100, 76, 80)
    s.program(8, BRASS, 92, 64, 70)

    A = ["Dm", "Dm", "Bb", "Bb", "F", "F", "C", "A"]
    B = ["Gm", "Gm", "Dm", "Dm", "Bb", "C", "Dm", "A"]
    form = A + A + B + A             # 32 bars
    bars = len(form)

    def root_pitch(ch, octave):
        r, _ = chord_tones(ch)
        return 12 * (octave + 1) + r

    for bar, ch in enumerate(form):
        b0 = bar * 4
        r, iv = chord_tones(ch)
        section = bar // 8
        # ---------- BASE: driving low-string ostinato
        lo = root_pitch(ch, 2)
        pat = [0, 0, 12, 0, 7, 0, 12, 7]
        for i, off in enumerate(pat):
            vel = 96 if i in (0, 4) else 74
            if section == 0 and bar < 2:
                vel -= 16          # first bars ease in
            s.note(0, lo + off, b0 + i * 0.5, 0.48, vel)
        s.note(1, root_pitch(ch, 1), b0, 4, 84)
        # choir pad: close voicing around D4..A4
        tones = sorted(((r + i) % 12) + 60 for i in iv)
        tones = [t if t >= 57 else t + 12 for t in tones]
        s.chord(2, tones, b0, 4, 58 if section != 2 else 70)
        # harp: rising arpeggio in sections 2 and 4
        if section in (1, 3):
            arp = [tones[0] - 12, tones[1] - 12, tones[2] - 12, tones[0], tones[1], tones[2], tones[0] + 12, tones[1]]
            for i, p in enumerate(arp):
                s.note(3, p, b0 + i * 0.5, 0.9, 62 + (i % 4) * 4)

        # ---------- DRUMS
        s.note(4, root_pitch(ch, 2), b0, 1, 104)                     # timpani downbeat
        s.note(4, root_pitch(ch, 2) + 7 - 12, b0 + 2.5, 0.5, 82)
        for beat, vel in ((0, 110), (1.5, 78), (2, 96), (3, 88), (3.5, 70)):
            s.note(5, n("D3"), b0 + beat, 0.5, vel)                    # taiko groove
        s.note(DRUMS, KICK, b0, 0.5, 100)
        s.note(DRUMS, KICK, b0 + 2, 0.5, 88)
        s.note(DRUMS, LOWTOM, b0 + 1.5, 0.5, 70)
        s.note(DRUMS, MIDTOM, b0 + 3.5, 0.5, 64)
        if bar % 8 == 0:
            s.note(DRUMS, CRASH, b0, 2, 90)
        if bar % 8 == 7:                                                # phrase-end fill
            for k in range(8):
                s.note(DRUMS, SNARE, b0 + 2 + k * 0.25, 0.25, 60 + k * 7)
            for k in range(4):
                s.note(4, root_pitch(ch, 2), b0 + 2 + k * 0.5, 0.5, 80 + k * 8)

        # ---------- HEROIC: brass stabs everywhere, melodies in sections 2-4
        if section >= 1:
            s.chord(8, [t - 12 for t in tones], b0, 0.75, 80)
            s.chord(8, [t - 12 for t in tones], b0 + 2.5, 0.5, 66)

    # main theme (horns), 8 bars over the A progression; offset in beats from section start
    theme = [("D4", 0, 1.5), ("F4", 1.5, .5), ("A4", 2, 1), ("G4", 3, .5), ("F4", 3.5, .5),
             ("E4", 4, 1), ("D4", 5, 1), ("A3", 6, 2),
             ("D4", 8, 1.5), ("F4", 9.5, .5), ("Bb4", 10, 1.5), ("A4", 11.5, .5),
             ("G4", 12, 1), ("F4", 13, 1), ("D4", 14, 2),
             ("C5", 16, 1.5), ("A4", 17.5, .5), ("F4", 18, 1), ("A4", 19, 1),
             ("G4", 20, 1.5), ("F4", 21.5, .5), ("E4", 22, 2),
             ("E4", 24, 1), ("G4", 25, 1), ("C5", 26, 1), ("E5", 27, 1),
             ("D5", 28, 1.5), ("C#5", 29.5, .5), ("A4", 30, 2)]
    for p, b, d in theme:                     # section 2: horns alone
        s.note(6, p, 32 + b, d, 92)
    for p, b, d in theme:                     # section 4: horns + strings an octave up (tutti)
        s.note(6, p, 96 + b, d, 104)
        s.note(7, n(p) + 12, 96 + b, d, 88)
    # bridge melody (high strings) over B, horns hold chord roots
    bridge = [("G5", 0, 2), ("A5", 2, 1), ("Bb5", 3, 1),
              ("A5", 4, 1.5), ("G5", 5.5, .5), ("D5", 6, 2),
              ("F5", 8, 2), ("E5", 10, 1), ("D5", 11, 1),
              ("A5", 12, 4),
              ("Bb5", 16, 1.5), ("A5", 17.5, .5), ("G5", 18, 1), ("F5", 19, 1),
              ("G5", 20, 1.5), ("F5", 21.5, .5), ("E5", 22, 1), ("C5", 23, 1),
              ("D5", 24, 1), ("F5", 25, 1), ("A5", 26, 1), ("D6", 27, 1),
              ("C#6", 28, 2), ("E5", 30, 1), ("A5", 31, 1)]
    for p, b, d in bridge:
        s.note(7, p, 64 + b, d, 96)
    for i, ch in enumerate(B):
        s.note(6, root_pitch(ch, 3) + 7, 64 + i * 4, 2, 78)
        s.note(6, root_pitch(ch, 3), 64 + i * 4 + 2, 2, 74)

    loop = bars * 4
    print("combat: %d bars, %.1fs" % (bars, s.beats_to_sec(loop)))
    stems = [render_loop(s, "combat_" + nm, chs, loop) for nm, chs in (("base", BASE), ("drums", DRUM), ("heroic", HERO))]
    # the base layer plays alone in early waves, so it sits a little hotter in the balance
    stems[0] = stems[0] * (10 ** (4 / 20))
    stems = normalize_group(stems, -1.5)
    for nm, st in zip(("combat_base", "combat_drums", "combat_heroic"), stems):
        write_ogg(st, nm)


# ================================================================ BOSS
def boss():
    s = Song(132)
    s.program(0, STRINGS, 112, 50, 60)
    s.program(1, CBASS, 104, 64, 40)
    s.program(2, CHOIR, 104, 70, 100, 20)
    s.program(3, TUBA, 100, 58, 50)
    s.program(4, TIMPANI, 116, 64, 60)
    s.program(5, TAIKO, 104, 60, 50)
    s.program(6, TROMBONE, 106, 46, 70)
    s.program(7, BELLS, 84, 80, 90)
    s.program(8, TREM, 86, 84, 70)
    s.program(DRUMS, 0, 100, 64, 40)

    prog = ["Dm", "Dm", "Eb", "Dm", "Bb", "C", "Eb", "A"]   # phrygian bII for menace
    form = prog * 4
    for bar, ch in enumerate(form):
        b0 = bar * 4
        r, iv = chord_tones(ch)
        half = bar // 16
        lo = 36 + r if r < 8 else 24 + r
        # relentless 8th-note low strings with accents in 3+3+2
        for i in range(8):
            vel = 104 if i in (0, 3, 6) else 76
            s.note(0, lo + (12 if i in (3, 6) else 0), b0 + i * 0.5, 0.45, vel)
        s.note(1, lo - 12, b0, 4, 92)
        # brass riff: root - root - b2 - root with a stab on the "and" of 3
        for beat, off, d, vel in ((0, 0, 1, 104), (1.5, 0, 0.5, 92), (2, 1, 1, 100), (3.5, 0, 0.5, 96)):
            s.note(3, lo - 12 + off, b0 + beat, d, vel)
            s.note(6, lo + off, b0 + beat, d, vel - 6)
        # tremolo strings sustain (second half)
        if half == 1:
            tones = sorted(((r + i) % 12) + 62 for i in iv)
            s.chord(8, tones, b0, 4, 70)
        # percussion
        s.note(4, lo, b0, 1, 112)
        s.note(4, lo, b0 + 1.5, 0.5, 90)
        s.note(4, lo + 7 - 12 if lo + 7 - 12 > 36 else lo + 7, b0 + 3, 1, 98)
        for beat, vel in ((0, 120), (0.75, 80), (1.5, 96), (2, 110), (2.75, 80), (3.5, 100)):
            s.note(5, n("D3"), b0 + beat, 0.25, vel)
        s.note(DRUMS, KICK, b0, 0.5, 110)
        s.note(DRUMS, KICK, b0 + 1.5, 0.5, 90)
        s.note(DRUMS, KICK, b0 + 2, 0.5, 104)
        if bar % 4 == 0:
            s.note(DRUMS, CRASH, b0, 2, 100)
            s.note(7, n("D5"), b0, 4, 96)          # funeral bell toll
            s.note(7, n("D4"), b0, 4, 80)
        if bar % 8 == 7:
            for k in range(16):
                s.note(DRUMS, [HITOM, MIDTOM, LOWTOM, LOWTOM][k // 4], b0 + k * 0.25, 0.25, 70 + k * 3)

    # choir chant: wordless, long tones, first half low, second half soaring
    chant = [("D4", 0, 4), ("F4", 4, 4), ("G4", 8, 2), ("F4", 10, 2), ("E4", 12, 4),
             ("D4", 16, 4), ("E4", 20, 4), ("Eb4", 24, 4), ("C#4", 28, 4)]
    for rep in range(2):
        for p, b, d in chant:
            s.note(2, p, rep * 32 + b, d, 84)
    soar = [("A4", 0, 4), ("D5", 4, 4), ("Eb5", 8, 2), ("D5", 10, 2), ("Bb4", 12, 4),
            ("C5", 16, 2), ("D5", 18, 2), ("F5", 20, 4), ("Eb5", 24, 4), ("C#5", 28, 2), ("E5", 30, 2)]
    for rep in range(2):
        for p, b, d in soar:
            s.note(2, p, 64 + rep * 32 + b, d, 100)
            s.note(2, n(p) - 12, 64 + rep * 32 + b, d, 84)

    loop = len(form) * 4
    print("boss: %d bars, %.1fs" % (len(form), s.beats_to_sec(loop)))
    data = render_loop(s, "boss", None, loop)
    write_ogg(normalize_group([data], -1.0)[0], "boss")


# ================================================================ MENU
def menu():
    s = Song(72)
    s.program(0, HARP, 96, 48, 90)
    s.program(1, OOHS, 70, 76, 110, 40)
    s.program(2, CELLO, 104, 58, 90)
    s.program(3, CELESTA, 64, 90, 100)
    s.program(4, TIMPANI, 80, 64, 70)
    s.program(5, CBASS, 76, 64, 70)
    prog = ["Dm", "Bb", "Gm", "A", "Dm", "F", "C", "A"]
    form = prog * 2
    for bar, ch in enumerate(form):
        b0 = bar * 4
        r, iv = chord_tones(ch)
        tones = sorted(((r + i) % 12) + 57 for i in iv)
        # gentle harp arpeggio, 8ths
        arp = [tones[0] - 12, tones[2] - 12, tones[0], tones[1], tones[2], tones[1], tones[0], tones[2] - 12]
        for i, p in enumerate(arp):
            s.note(0, p, b0 + i * 0.5, 1.4, 58 + (6 if i == 0 else 0))
        s.chord(1, tones, b0, 4, 52)
        s.note(5, 36 + r if r < 6 else 24 + r, b0, 4, 60)
        if bar % 2 == 1:
            s.note(3, tones[2] + 12, b0 + 3, 1, 46)
    # solo cello melody over the second pass
    mel = [("A3", 0, 2), ("D4", 2, 1), ("E4", 3, 1), ("F4", 4, 3), ("D4", 7, 1),
           ("G4", 8, 2), ("F4", 10, 1), ("E4", 11, 1), ("E4", 12, 4),
           ("F4", 16, 2), ("A4", 18, 2), ("C5", 20, 2), ("A4", 22, 2),
           ("G4", 24, 2), ("E4", 26, 1), ("G4", 27, 1), ("A4", 28, 4)]
    for p, b, d in mel:
        s.note(2, p, 32 + b, d, 82)
    s.note(4, n("D2"), 60, 4, 50)   # soft swell into the loop point
    loop = len(form) * 4
    print("menu: %d bars, %.1fs" % (len(form), s.beats_to_sec(loop)))
    data = render_loop(s, "menu", None, loop)
    write_ogg(normalize_group([data], -3.0)[0], "menu")


# ================================================================ STINGS
def stings():
    v = Song(96)
    v.program(0, TRUMPET, 110, 56, 80)
    v.program(1, HORN, 106, 70, 80)
    v.program(2, CHOIR, 96, 64, 100)
    v.program(3, TIMPANI, 110, 64, 70)
    v.program(4, STRINGS, 100, 64, 80)
    v.program(DRUMS, 0, 100, 64, 60)
    fan = [("D5", 0, .5), ("D5", .5, .25), ("D5", .75, .25), ("F#5", 1, 1), ("A5", 2, 1), ("D6", 3, 3)]
    for p, b, d in fan:
        v.note(0, p, b, d, 104)
        v.note(1, n(p) - 12, b, d, 96)
    v.chord(2, ["D4", "F#4", "A4", "D5"], 3, 4, 96)
    v.chord(4, ["D3", "A3", "F#4", "A4"], 3, 4, 92)
    for k in range(12):
        v.note(3, n("D2") if k % 2 == 0 else n("A1"), k * 0.25, 0.25, 70 + k * 3)
    v.note(3, n("D2"), 3, 2, 120)
    v.note(DRUMS, CRASH, 3, 3, 110)
    write_ogg(normalize_group([render_once(v, "sting_victory")], -1.5)[0], "sting_victory")

    d = Song(60)
    d.program(0, CHOIR, 100, 64, 110)
    d.program(1, CELLO, 104, 50, 100)
    d.program(2, CBASS, 100, 70, 90)
    d.program(3, TIMPANI, 100, 64, 80)
    d.program(DRUMS, 0, 90, 64, 90)
    d.chord(0, ["A3", "D4", "F4"], 0, 2, 84)
    d.chord(0, ["G3", "Bb3", "D4"], 2, 2, 80)
    d.chord(0, ["F3", "A3", "D4"], 4, 4, 76)
    for p, b, dd in (("A3", 0, 1), ("G3", 1, 1), ("F3", 2, 1), ("E3", 3, 1), ("D3", 4, 4)):
        d.note(1, p, b, dd, 90)
    d.note(2, n("D2"), 4, 4, 92)
    d.note(3, n("D2"), 0, 1, 104)
    d.note(3, n("D2"), 4, 2, 96)
    d.note(DRUMS, CHINA, 4, 4, 70)
    write_ogg(normalize_group([render_once(d, "sting_defeat")], -2.0)[0], "sting_defeat")


if __name__ == "__main__":
    import sys
    which = sys.argv[1:] or ["combat", "boss", "menu", "stings"]
    for w in which:
        print("==", w)
        globals()[w]()
