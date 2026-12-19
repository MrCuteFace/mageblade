"""
make_icons.py - renders MageBlade's UI icons as engraved arcane medallions.

    python Tools/Icons/make_icons.py            # all icons -> Assets/MageBlade/Resources/UI/Icons
    python Tools/Icons/make_icons.py --sheet    # also writes a contact sheet to Tools/Icons/sheet.png
    python Tools/Icons/make_icons.py --hud      # HUD pieces only (bar frame, dash pips)

Each icon = a glyph (vector shapes, union/cut) lit as bevelled enamel in its
element's palette, over a dark disc with a silvered rim and a faint rune band.
Glyph space: x right, y up, -1..1 (keep glyphs inside ~0.62).
"""
import math, os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy import ndimage

S = 1024            # working resolution
OUT = 256           # exported size
ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
DST = os.path.join(ROOT, "Assets", "MageBlade", "Resources", "UI", "Icons")

# ---------------------------------------------------------------- palettes
#            light        mid          dark         glow
PAL = {
    "arcane": ("#efe2ff", "#b48cff", "#5a32b8", "#a878ff"),
    "frost":  ("#f2fdff", "#9fe2ff", "#2f7fc0", "#7fd8ff"),
    "storm":  ("#fffbe0", "#ffd760", "#b8781a", "#ffd24a"),
    "fire":   ("#fff3c4", "#ff9a3c", "#b8341a", "#ff7a2a"),
    "blood":  ("#ffd0d6", "#ff4a62", "#8a0f24", "#ff3a58"),
    "steel":  ("#ffffff", "#c9c6e0", "#5d5a80", "#c0b4ff"),
    "gold":   ("#fff6cc", "#ffcf5a", "#a8701a", "#ffc94a"),
    "spirit": ("#e6fff6", "#7ff0cc", "#1f8a74", "#5fffd0"),
    "life":   ("#ffe0e6", "#ff7a92", "#a01c3c", "#ff6a8a"),
    "mana":   ("#e4f4ff", "#58b7ff", "#1c4f9e", "#58b7ff"),
}

def hexc(h):
    h = h.lstrip("#")
    return np.array([int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4)])

# ---------------------------------------------------------------- pen
class Pen:
    """Draws glyph shapes into an 'L' mask. Coordinates in glyph space."""
    def __init__(self):
        self.img = Image.new("L", (S, S), 0)
        self.d = ImageDraw.Draw(self.img)
        self.fill = 255
        self.tf = [(1.0, 0.0, 0.0, 0.0)]   # stack of (scale, rot, dx, dy)

    # transforms ------------------------------------------------
    def push(self, s=1.0, rot=0.0, dx=0.0, dy=0.0):
        self.tf.append((s, math.radians(rot), dx, dy)); return self
    def pop(self): self.tf.pop()
    def _xf(self, x, y):
        for s, r, dx, dy in reversed(self.tf):
            c, sn = math.cos(r), math.sin(r)
            x, y = (x * c - y * sn) * s + dx, (x * sn + y * c) * s + dy
        return x, y
    def _scale(self):
        k = 1.0
        for s, _, _, _ in self.tf: k *= s
        return k
    def P(self, x, y):
        x, y = self._xf(x, y)
        return ((x + 1) * 0.5 * S, (1 - (y + 1) * 0.5) * S)
    def W(self, w): return max(1, w * self._scale() * 0.5 * S)

    # modes -------------------------------------------------------
    def cut(self): self.fill = 0; return self
    def add(self): self.fill = 255; return self

    # shapes -------------------------------------------------------
    def poly(self, *pts):
        self.d.polygon([self.P(pts[i], pts[i + 1]) for i in range(0, len(pts), 2)], fill=self.fill)
    def circle(self, x, y, r):
        n = 64
        self.d.polygon([self.P(x + r * math.cos(t), y + r * math.sin(t)) for t in np.linspace(0, 2 * math.pi, n, endpoint=False)], fill=self.fill)
    def line(self, x0, y0, x1, y1, w, caps=True):
        a, b = self.P(x0, y0), self.P(x1, y1)
        ww = self.W(w)
        self.d.line([a, b], fill=self.fill, width=int(round(ww)))
        if caps:
            for p in (a, b):
                self.d.ellipse([p[0] - ww / 2, p[1] - ww / 2, p[0] + ww / 2, p[1] + ww / 2], fill=self.fill)
    def polyline(self, pts, w):
        for i in range(0, len(pts) - 2, 2):
            self.line(pts[i], pts[i + 1], pts[i + 2], pts[i + 3], w)
    def ring(self, x, y, r, w):
        self.arc(x, y, r, 0, 180, w); self.arc(x, y, r, 180, 360, w)
    def arc(self, x, y, r, a0, a1, w, taper=False):
        """stroke from angle a0 to a1 (degrees, ccw). taper: width shrinks toward both ends"""
        n = max(8, int(abs(a1 - a0) / 3))
        ts = np.linspace(math.radians(a0), math.radians(a1), n)
        outer, inner = [], []
        for i, t in enumerate(ts):
            k = 1.0
            if taper:
                u = i / (n - 1)
                k = math.sin(math.pi * u) ** 0.6
            hw = w / 2 * k
            outer.append(self.P(x + (r + hw) * math.cos(t), y + (r + hw) * math.sin(t)))
            inner.append(self.P(x + (r - hw) * math.cos(t), y + (r - hw) * math.sin(t)))
        self.d.polygon(outer + inner[::-1], fill=self.fill)
    def crescent(self, x, y, r, thick, rot=0.0):
        """a blade-wave crescent opening to the left, pointing right (rot deg ccw)"""
        self.push(1, rot, x, y)
        self.arc(0, 0, r, -70, 70, thick, taper=True)
        self.pop()
    def star(self, x, y, r_out, r_in, n, rot=90.0):
        pts = []
        for i in range(n * 2):
            r = r_out if i % 2 == 0 else r_in
            t = math.radians(rot) + i * math.pi / n
            pts += [x + r * math.cos(t), y + r * math.sin(t)]
        self.poly(*pts)

    def mask(self):
        return np.asarray(self.img, dtype=np.float32) / 255.0

# ---------------------------------------------------------------- glyph parts
def sword(p, s=1.0, rot=-45, dx=0, dy=0, guard=True):
    p.push(s, rot, dx, dy)
    p.poly(-0.07, -0.20, 0.07, -0.20, 0.07, 0.48, 0.0, 0.66, -0.07, 0.48)           # blade
    if guard:
        p.poly(-0.24, -0.20, 0.24, -0.20, 0.20, -0.27, -0.20, -0.27)                 # crossguard
        p.line(0, -0.27, 0, -0.48, 0.07)                                              # grip
        p.circle(0, -0.53, 0.065)                                                     # pommel
    p.cut(); p.line(0, -0.14, 0, 0.46, 0.018, caps=False); p.add()                    # fuller
    p.pop()

def heart(p, s=1.0, dx=0, dy=0):
    p.push(s, 0, dx, dy)
    p.circle(-0.2, 0.12, 0.25); p.circle(0.2, 0.12, 0.25)
    p.poly(-0.44, 0.04, 0.44, 0.04, 0.0, -0.52)
    p.pop()

def orb(p, s=1.0, dx=0, dy=0):
    p.push(s, 0, dx, dy)
    p.circle(0, 0, 0.36)
    p.cut(); p.circle(0, 0, 0.29); p.add()
    p.circle(0, 0, 0.2)
    p.cut(); p.circle(-0.07, 0.07, 0.07); p.add()
    p.pop()

def gem(p, s=1.0, dx=0, dy=0, rot=0):
    p.push(s, rot, dx, dy)
    p.poly(0, 0.55, 0.32, 0.15, 0, -0.55, -0.32, 0.15)
    p.cut()
    p.line(-0.32, 0.15, 0.32, 0.15, 0.025, caps=False)
    p.line(0, 0.55, -0.1, 0.15, 0.022, caps=False); p.line(0, 0.55, 0.1, 0.15, 0.022, caps=False)
    p.line(-0.1, 0.15, 0, -0.55, 0.022, caps=False); p.line(0.1, 0.15, 0, -0.55, 0.022, caps=False)
    p.add(); p.pop()

def bolt(p, s=1.0, dx=0, dy=0, rot=0):
    p.push(s, rot, dx, dy)
    p.poly(0.12, 0.62, -0.30, -0.02, -0.04, -0.02, -0.16, -0.62, 0.32, 0.10, 0.06, 0.10)
    p.pop()

def flame(p, s=1.0, dx=0, dy=0):
    p.push(s, 0, dx, dy)
    pts = []
    for i in range(60):
        t = i / 59 * 2 * math.pi
        # teardrop with a flicker: wide bottom, pointed top
        r = 0.34
        x = r * math.sin(t) * (1 - 0.25 * math.cos(t))
        y = -0.2 + 0.36 * (-math.cos(t)) * 1.0
        if y > -0.05:
            x *= 1 - min(1, (y + 0.05) / 0.5) * 0.75
            y = -0.05 + (y + 0.05) * 2.2
        pts += [x, y]
    p.poly(*pts)
    p.poly(0.12, 0.05, 0.36, 0.38, 0.22, -0.05)            # side tongues
    p.poly(-0.14, 0.0, -0.32, 0.28, -0.24, -0.1)
    p.cut()
    p.poly(-0.12, -0.42, 0.12, -0.42, 0.13, -0.25, 0.04, 0.05, 0.0, 0.18, -0.06, 0.02, -0.14, -0.22)
    p.add()
    p.poly(-0.07, -0.40, 0.07, -0.40, 0.07, -0.28, 0.0, -0.08, -0.07, -0.26)
    p.pop()

def snowflake(p, s=1.0, dx=0, dy=0):
    p.push(s, 0, dx, dy)
    for i in range(6):
        a = math.radians(90 + i * 60)
        c, sn = math.cos(a), math.sin(a)
        p.line(c * 0.08, sn * 0.08, c * 0.58, sn * 0.58, 0.065)
        for d, L in ((0.3, 0.17), (0.46, 0.1)):
            bx, by = c * d, sn * d
            for sg in (1, -1):
                b = a + sg * math.radians(55)
                p.line(bx, by, bx + math.cos(b) * L, by + math.sin(b) * L, 0.05)
    p.star(0, 0, 0.14, 0.07, 6)
    p.pop()

def drop(p, s=1.0, dx=0, dy=0):
    p.push(s, 0, dx, dy)
    p.circle(0, -0.14, 0.32)
    p.poly(-0.29, -0.02, 0.29, -0.02, 0, 0.58)
    p.cut(); p.arc(0, -0.14, 0.2, 200, 250, 0.06); p.add()
    p.pop()

def shield(p, s=1.0, dx=0, dy=0):
    p.push(s, 0, dx, dy)
    p.poly(-0.42, 0.48, 0.42, 0.48, 0.42, 0.05, 0.0, -0.58, -0.42, 0.05)
    p.cut()
    p.poly(-0.32, 0.38, 0.32, 0.38, 0.32, 0.07, 0.0, -0.44, -0.32, 0.07)
    p.add()
    p.poly(-0.035, 0.38, 0.035, 0.38, 0.035, -0.44, -0.035, -0.44)
    p.poly(-0.32, 0.17, 0.32, 0.17, 0.32, 0.11, -0.32, 0.11)
    p.pop()

def chevrons(p, s=1.0, dx=0, dy=0, n=2, rot=0):
    p.push(s, rot, dx, dy)
    for i in range(n):
        x = -0.28 + i * 0.32
        p.polyline([x - 0.16, 0.36, x + 0.16, 0.0, x - 0.16, -0.36], 0.11)
    p.pop()

def spiral(p, s=1.0, dx=0, dy=0, turns=2.2, rot=0):
    p.push(s, rot, dx, dy)
    n = 220
    for i in range(n):
        u0, u1 = i / n, (i + 1) / n
        r0, r1 = 0.06 + 0.5 * u0, 0.06 + 0.5 * u1
        t0, t1 = u0 * turns * 2 * math.pi, u1 * turns * 2 * math.pi
        p.line(r0 * math.cos(t0), r0 * math.sin(t0), r1 * math.cos(t1), r1 * math.sin(t1), 0.035 + 0.045 * u0)
    p.pop()

def footprint(p, s=1.0, dx=0, dy=0, rot=0):
    p.push(s, rot, dx, dy)
    pts = []
    for i in range(48):                      # toe pad: egg, wider at the front
        t = i / 48 * 2 * math.pi
        x = 0.12 * math.cos(t) * (1.08 if math.sin(t) > 0 else 0.9); y = 0.06 + 0.17 * math.sin(t)
        pts += [x, y]
    p.poly(*pts)
    pts = []
    for i in range(48):                      # heel
        t = i / 48 * 2 * math.pi
        pts += [0.085 * math.cos(t), -0.22 + 0.075 * math.sin(t)]
    p.poly(*pts)
    p.pop()

def crescent_wave(p, s=1.0, dx=0, dy=0, rot=0):
    p.push(s, rot, dx, dy)
    p.arc(-0.22, 0, 0.56, -62, 62, 0.22, taper=True)
    p.pop()

def crystal(p, s=1.0, dx=0, dy=0, rot=0):
    p.push(s, rot, dx, dy)
    p.poly(0, 0.62, 0.17, 0.2, 0.11, -0.5, -0.11, -0.5, -0.17, 0.2)
    p.cut(); p.line(0, 0.62, 0, -0.5, 0.02, caps=False); p.add()
    p.pop()

def candle(p, s=1.0, dx=0, dy=0):
    p.push(s, 0, dx, dy)
    p.poly(-0.14, -0.56, 0.14, -0.56, 0.14, 0.12, -0.14, 0.12)
    p.poly(-0.14, 0.12, -0.04, 0.12, -0.08, -0.08)  # drip
    p.line(0, 0.12, 0, 0.2, 0.025)
    p.circle(0, 0.32, 0.09); p.poly(-0.08, 0.34, 0.08, 0.34, 0, 0.58)
    p.poly(-0.28, -0.56, 0.28, -0.56, 0.22, -0.64, -0.22, -0.64)
    p.pop()

def fang(p, s=1.0, dx=0, dy=0):
    p.push(s, 0, dx, dy)
    p.arc(0, 0.62, 0.62, 225, 315, 0.09)
    for x, h in ((-0.24, 0.62), (0.24, 0.62), (-0.07, 0.3), (0.07, 0.3)):
        p.poly(x - 0.1, 0.22, x + 0.1, 0.22, x, 0.22 - h)
    p.pop()

def chain_lightning(p, s=1.0, dx=0, dy=0):
    p.push(s, 0, dx, dy)
    pts = [-0.5, 0.42, -0.12, 0.2, -0.24, 0.02, 0.14, -0.18, 0.02, -0.3, 0.48, -0.46]
    for i in range(0, len(pts) - 2, 2):
        p.line(pts[i], pts[i + 1], pts[i + 2], pts[i + 3], 0.07)
    p.circle(-0.5, 0.42, 0.11); p.circle(0.48, -0.46, 0.11); p.circle(-0.18, 0.11, 0.07)
    p.pop()

def crown(p, s=1.0, dx=0, dy=0):
    p.push(s, 0, dx, dy)
    p.poly(-0.5, -0.32, 0.5, -0.32, 0.56, 0.3, 0.26, 0.02, 0.0, 0.42, -0.26, 0.02, -0.56, 0.3)
    p.cut(); p.poly(-0.5, -0.2, 0.5, -0.2, 0.5, -0.16, -0.5, -0.16); p.add()
    for x, y in ((-0.56, 0.36), (0.0, 0.5), (0.56, 0.36)): p.circle(x, y, 0.07)
    p.pop()

def wing(p, s=1.0, dx=0, dy=0, flip=False):
    p.push(s, 0, dx, dy)
    k = -1 if flip else 1
    for i, (L, a) in enumerate(((0.62, 30), (0.56, 12), (0.48, -6), (0.38, -24))):
        t = math.radians(a)
        x0, y0 = 0.0, -0.02 * i
        x1, y1 = k * L * math.cos(t), L * math.sin(t) - 0.02 * i
        p.push(1, 0, 0, 0)
        p.line(x0, y0, x1, y1, 0.13 - 0.02 * i)
        p.pop()
    p.pop()

def eye(p, s=1.0, dx=0, dy=0):
    p.push(s, 0, dx, dy)
    pts = []
    for i in range(60):
        t = i / 60 * 2 * math.pi
        pts += [0.56 * math.cos(t), 0.3 * math.sin(t) * abs(math.sin(t)) ** 0.2]
    p.poly(*pts)
    p.cut(); p.circle(0, 0, 0.2); p.add()
    p.circle(0, 0, 0.12)
    p.pop()

def coin(p, s=1.0, dx=0, dy=0):
    p.push(s, 0, dx, dy)
    p.circle(0, 0, 0.5)
    p.cut(); p.ring(0, 0, 0.41, 0.035); p.star(0, 0, 0.28, 0.12, 4, 90); p.add()
    p.pop()

def hourglass(p, s=1.0, dx=0, dy=0):
    p.push(s, 0, dx, dy)
    p.poly(-0.36, 0.56, 0.36, 0.56, 0.36, 0.48, -0.36, 0.48)
    p.poly(-0.36, -0.56, 0.36, -0.56, 0.36, -0.48, -0.36, -0.48)
    p.poly(-0.28, 0.48, 0.28, 0.48, 0.05, 0.0, 0.28, -0.48, -0.28, -0.48, -0.05, 0.0)
    p.cut(); p.poly(-0.2, 0.42, 0.2, 0.42, 0.0, 0.08); p.add()
    p.poly(-0.12, 0.34, 0.12, 0.34, 0.0, 0.12)
    p.pop()

def scroll_cards(p, s=1.0, dx=0, dy=0):  # three fanned cards (Insight)
    p.push(s, 0, dx, dy)
    for rot, x in ((22, -0.2), (0, 0.0), (-22, 0.2)):
        p.push(1, rot, x, -0.04)
        p.poly(-0.17, -0.34, 0.17, -0.34, 0.17, 0.34, -0.17, 0.34)
        p.cut(); p.poly(-0.12, -0.29, 0.12, -0.29, 0.12, 0.29, -0.12, 0.29); p.add()
        p.star(0, 0, 0.1, 0.04, 4)
        p.pop()
    p.pop()

def dash_gem(p, s=1.0, dx=0, dy=0):
    """the HUD dash charge: a faceted frost diamond"""
    p.push(s, 0, dx, dy)
    p.poly(0, 0.62, 0.38, 0, 0, -0.62, -0.38, 0)
    p.cut()
    p.line(-0.38, 0, 0.38, 0, 0.03, caps=False)
    p.line(0, 0.62, 0, -0.62, 0.03, caps=False)
    p.add(); p.pop()

def mana_orb(p, s=1.0, dx=0, dy=0):
    """the mana pickup: a glowing orb with a bright core"""
    p.push(s, 0, dx, dy)
    p.circle(0, 0, 0.3)
    p.cut(); p.circle(-0.1, 0.1, 0.075); p.add()            # specular glint, like the orb's bright core
    p.pop()

def recharge(p, s=1.0, dx=0, dy=0, frac=0.7):
    """a cooldown sweep around something: arc + arrowhead"""
    p.push(s, 0, dx, dy)
    a1 = 90 + 360 * frac
    p.arc(0, 0, 0.56, 90, a1, 0.07)
    t = math.radians(a1)
    cx, cy = math.cos(t) * 0.56, math.sin(t) * 0.56
    tx, ty = -math.sin(t), math.cos(t); nx, ny = math.cos(t), math.sin(t)
    p.poly(cx + nx * 0.12, cy + ny * 0.12, cx - nx * 0.12, cy - ny * 0.12, cx + tx * 0.15, cy + ty * 0.15)
    p.pop()

def streaks(p, x0, x1, ys, w=0.05):
    for y in ys: p.line(x0, y, x1, y, w)

def sparkle(p, x, y, r):
    p.star(x, y, r, r * 0.28, 4)

def ring_of(p, n, r, size, fn):
    for i in range(n):
        a = math.radians(90 + i * 360 / n)
        fn(p, math.cos(a) * r, math.sin(a) * r, size, math.degrees(a))

# ---------------------------------------------------------------- icon book
# id -> (palette, draw fn)
def I(pal):
    def deco(f):
        BOOK[f.__name__] = (pal, f); return f
    return deco
BOOK = {}

# --- spells (HUD) + ember currency
@I("arcane")
def spell_wave(p):
    crescent_wave(p, 1.0, 0.16, 0)
    crescent_wave(p, 0.72, -0.2, 0)
@I("frost")
def spell_nova(p):
    snowflake(p, 1.0)
@I("storm")
def spell_skyfall(p):
    bolt(p, 1.0, 0, -0.02)
@I("steel")
def spell_sword(p):
    sword(p, 1.1, -45, 0, 0)
@I("frost")
def spell_dash(p):
    dash_gem(p, 0.95, 0.16, 0)
    streaks(p, -0.62, -0.26, (0.0,), 0.07); streaks(p, -0.56, -0.3, (0.24, -0.24))
@I("fire")
def ember(p):
    flame(p, 1.08, 0, 0.02)

# --- sanctum
@I("life")
def vigor(p):
    heart(p, 1.0, 0, 0.02)
    p.cut(); p.poly(-0.06, 0.28, 0.06, 0.28, 0.06, -0.2, -0.06, -0.2); p.poly(-0.2, 0.1, 0.2, 0.1, 0.2, -0.02, -0.2, -0.02); p.add()
@I("steel")
def edge(p):
    sword(p, 1.05, -45, 0.0, 0.0)
    sparkle(p, 0.36, 0.36, 0.16)
@I("arcane")
def arcana(p):
    orb(p, 1.15)
    sparkle(p, 0.42, 0.4, 0.12); sparkle(p, -0.44, -0.36, 0.09)
@I("mana")
def reservoir(p):
    p.arc(0, -0.06, 0.44, 200, 340, 0.08)                      # bowl
    p.poly(-0.42, -0.21, 0.42, -0.21, 0.26, -0.5, -0.26, -0.5)
    mana_orb(p, 1.0, 0, 0.2)
@I("frost")
def fleet(p):
    dash_gem(p, 0.62)
    recharge(p, 0.95, frac=0.5)
@I("gold")
def fortune(p):
    for a0 in (20, 200):
        p.arc(0, 0, 0.42, a0, a0 + 130, 0.11)
        t = math.radians(a0 + 130)
        cx, cy = math.cos(t) * 0.42, math.sin(t) * 0.42
        tx, ty = -math.sin(t), math.cos(t); nx, ny = math.cos(t), math.sin(t)
        p.poly(cx + nx * 0.17, cy + ny * 0.17, cx - nx * 0.17, cy - ny * 0.17, cx + tx * 0.2, cy + ty * 0.2)
    p.star(0, 0, 0.16, 0.05, 4)
@I("fire")
def tithe(p):
    flame(p, 0.78, -0.16, 0.06); flame(p, 0.62, 0.26, -0.06)
@I("arcane")
def insight(p):
    for rot, x in ((27, -0.3), (9, -0.1), (-9, 0.1), (-27, 0.3)):
        p.push(0.92, rot, x, -0.06)
        p.poly(-0.17, -0.34, 0.17, -0.34, 0.17, 0.34, -0.17, 0.34)
        p.cut(); p.poly(-0.12, -0.29, 0.12, -0.29, 0.12, 0.29, -0.12, 0.29); p.add()
        p.star(0, 0, 0.1, 0.04, 4)
        p.pop()
@I("spirit")
def wind(p):
    heart(p, 0.62, 0, -0.04)
    wing(p, 0.62, 0.2, 0.06); wing(p, 0.62, -0.2, 0.06, flip=True)

# --- blade forms
@I("arcane")
def arcblade(p):
    sword(p, 1.05, -45)
    p.push(0.55, 0, -0.24, 0.26); crescent_wave(p, rot=135); p.pop()
@I("storm")
def stormcaller(p):
    bolt(p, 0.95, 0.04, -0.06)
    p.arc(0, 0.5, 0.36, 200, 340, 0.06); sparkle(p, -0.42, 0.34, 0.1)
@I("frost")
def frostwarden(p):
    shield(p, 1.0)
    p.push(0.36, 0, 0, 0.0); snowflake(p); p.pop()
@I("fire")
def cinderdancer(p):
    flame(p, 0.86, 0.08, 0.1)
    dash_gem(p, 0.42, -0.36, -0.34)
@I("blood")
def bloodsworn(p):
    sword(p, 1.0, 0, 0, 0.06)
    drop(p, 0.42, 0.3, -0.34)

# --- commons
@I("steel")
def whetstone(p):
    sword(p, 1.0, -45, -0.04, 0.04)
    p.push(1, -45, 0.26, -0.26); p.poly(-0.3, -0.07, 0.3, -0.07, 0.24, 0.07, -0.24, 0.07); p.pop()
@I("arcane")
def focus(p):
    orb(p, 1.0)
    for i in range(4):
        a = math.radians(45 + i * 90)
        p.line(math.cos(a) * 0.46, math.sin(a) * 0.46, math.cos(a) * 0.6, math.sin(a) * 0.6, 0.06)
@I("mana")
def attuned(p):
    sword(p, 0.95, -45, -0.12, 0.08)
    mana_orb(p, 0.7, 0.34, -0.34)
@I("spirit")
def boots(p):
    p.poly(-0.14, 0.5, 0.12, 0.5, 0.1, -0.12, 0.3, -0.2, 0.42, -0.3, 0.42, -0.46, -0.16, -0.46)
    p.circle(0.3, -0.33, 0.13)
    p.poly(-0.2, 0.56, 0.18, 0.56, 0.16, 0.44, -0.18, 0.44)
    wing(p, 0.42, -0.1, 0.3, flip=True)
    p.line(-0.32, 0.36, -0.52, 0.36, 0.05); p.line(-0.3, 0.12, -0.56, 0.12, 0.05); p.line(-0.32, -0.12, -0.5, -0.12, 0.05)
@I("life")
def vital(p):
    heart(p, 1.0, 0, 0.0)
    p.cut(); heart(p, 0.62, 0, 0.0); p.add()
    heart(p, 0.4, 0, 0.0)
@I("frost")
def quickdash(p):
    dash_gem(p, 0.7)
    recharge(p, 1.0, frac=0.72)
# --- rares
@I("frost")
def thirddash(p):
    # three separate charges, as the HUD shows them
    for x in (-0.46, 0.0, 0.46): dash_gem(p, 0.42, x, -0.04)
    p.push(1, 0, 0.42, 0.42); p.star(0, 0, 0.12, 0.035, 4); p.pop()
@I("blood")
def siphon(p):
    sword(p, 1.0, -45, -0.06, 0.06)
    drop(p, 0.42, 0.34, -0.32)
@I("mana")
def soulshards(p):
    mana_orb(p, 0.9, 0, 0.12)
    mana_orb(p, 0.55, -0.4, -0.3); mana_orb(p, 0.55, 0.4, -0.3)
@I("arcane")
def twinwave(p):
    crescent_wave(p, 0.9, 0.2, 0); crescent_wave(p, 0.9, -0.12, 0)
@I("frost")
def winters(p):
    snowflake(p, 0.86)
    p.ring(0, 0, 0.6, 0.05)
@I("storm")
def conduit(p):
    bolt(p, 0.62, -0.32, 0.0, 8); bolt(p, 0.7, 0.04, 0.06, 0); bolt(p, 0.62, 0.38, -0.04, -8)
@I("mana")
def overflow(p):
    shield(p, 1.0, 0, -0.04)
    mana_orb(p, 0.62, 0, 0.0)
# --- epics
@I("arcane")
def echo(p):
    sword(p, 0.85, -45, -0.18, -0.12)
    crescent_wave(p, 0.62, 0.3, 0.28, 45)
@I("storm")
def static(p):
    sword(p, 0.95, -45, -0.06, -0.06)
    p.push(0.5, 0, 0.32, 0.32); bolt(p); p.pop()
    p.push(0.36, 0, -0.42, 0.3); bolt(p, rot=20); p.pop()
@I("frost")
def shatter(p):
    crystal(p, 1.05, 0, 0)
    p.cut(); p.polyline([-0.2, 0.3, 0.04, 0.1, -0.06, -0.06, 0.2, -0.26], 0.05); p.add()
    for a in (20, 160, 250, 300):
        t = math.radians(a); p.poly(*[math.cos(t) * 0.48, math.sin(t) * 0.48, math.cos(t + 0.15) * 0.58, math.sin(t + 0.15) * 0.58, math.cos(t - 0.12) * 0.6, math.sin(t - 0.12) * 0.6])
@I("frost")
def frostdash(p):
    dash_gem(p, 0.7, 0.26, 0.2)
    for x, y, r in ((-0.12, -0.12, 0.22), (-0.42, -0.4, 0.16)):
        p.push(r, 0, x, y); snowflake(p); p.pop()
@I("fire")
def ignite(p):
    dash_gem(p, 0.62, -0.18, -0.06)
    streaks(p, -0.62, -0.42, (0.12, -0.24))
    flame(p, 0.62, 0.3, 0.12)
@I("blood")
def frenzy(p):
    fang(p, 1.0, 0, 0.02)
@I("blood")
def blood(p):
    candle(p, 1.0)
@I("mana")
def manafont(p):
    mana_orb(p, 1.45, 0, -0.04)
    p.line(0.38, 0.42, 0.62, 0.42, 0.07); p.line(0.5, 0.3, 0.5, 0.54, 0.07)
@I("steel")
def ironskin(p):
    # a breastplate: reads as armour, not as the (mana) shield
    p.poly(-0.5, 0.42, -0.2, 0.52, -0.12, 0.36, 0.12, 0.36, 0.2, 0.52, 0.5, 0.42,
           0.42, 0.0, 0.34, -0.36, 0.0, -0.56, -0.34, -0.36, -0.42, 0.0)
    p.cut()
    p.line(0, 0.3, 0, -0.5, 0.03, caps=False)                       # centre ridge
    p.arc(0, 0.62, 0.62, 237, 303, 0.03)                            # chest line
    p.line(-0.32, -0.16, 0.32, -0.16, 0.03, caps=False); p.line(-0.26, -0.32, 0.26, -0.32, 0.03, caps=False)
    p.add()
    for x in (-0.36, 0.36): p.circle(x, 0.3, 0.035)
@I("frost")
def phantom(p):
    p.ring(0.1, 0, 0.3, 0.06)                                  # the enemy dashed through
    dash_gem(p, 0.58, 0.1, 0)
    streaks(p, -0.62, -0.28, (0.0,), 0.06); streaks(p, -0.58, -0.32, (0.2, -0.2))
@I("frost")
def echonova(p):
    snowflake(p, 0.5)
    p.ring(0, 0, 0.42, 0.05); p.ring(0, 0, 0.58, 0.035)
@I("arcane")
def gale(p):
    crescent_wave(p, 1.0, 0.0, 0)
    p.line(-0.6, 0.0, 0.2, 0.0, 0.05); p.poly(0.18, 0.1, 0.42, 0.0, 0.18, -0.1)
@I("blood")
def vampspell(p):
    orb(p, 0.85, -0.06, 0.08)
    drop(p, 0.4, 0.34, -0.36)
@I("storm")
def thunderstep(p):
    dash_gem(p, 0.6, -0.22, -0.16)
    p.push(0.55, 0, 0.28, 0.24); bolt(p); p.pop()
@I("arcane")
def orbit(p):
    orb(p, 0.5)
    p.arc(0, 0, 0.46, 100, 200, 0.035); p.arc(0, 0, 0.46, 280, 380, 0.035)
    sword(p, 0.72, 180, -0.44, 0.1, guard=False); sword(p, 0.72, 0, 0.44, -0.1, guard=False)
@I("frost")
def glacial(p):
    for x, h in ((-0.32, 0.6), (0.0, 0.95), (0.32, 0.7)):
        p.push(h * 0.75, 0, x, -0.2 + h * 0.1); crystal(p); p.pop()
    p.poly(-0.58, -0.5, 0.58, -0.5, 0.5, -0.42, -0.5, -0.42)
@I("mana")
def overcharge(p):
    mana_orb(p, 0.95, -0.16, -0.14)
    crescent_wave(p, 0.6, 0.26, 0.24, 45)
# --- legendaries
@I("storm")
def tempest(p):
    crown(p, 0.9, 0, 0.12)
    p.push(0.5, 0, 0, -0.36); bolt(p); p.pop()
@I("frost")
def abszero(p):
    snowflake(p, 1.0)
    p.cut(); p.circle(0, 0, 0.12); p.add()
    p.ring(0, 0, 0.12, 0.04)
@I("fire")
def phoenix(p):
    wing(p, 1.0, 0.04, 0.06); wing(p, 1.0, -0.04, 0.06, flip=True)
    flame(p, 0.62, 0, -0.18)
@I("gold")
def bladestorm(p):
    sword(p, 0.95, -45, 0, 0); sword(p, 0.95, 45, 0, 0)
    p.arc(0, 0, 0.6, 20, 70, 0.05); p.arc(0, 0, 0.6, 200, 250, 0.05)

# --- dark altar
@I("blood")
def a_blood(p):
    p.ring(0, 0, 0.5, 0.05)
    p.star(0, 0, 0.5, 0.2, 5, 90)
    p.cut(); p.star(0, 0, 0.38, 0.15, 5, 90); p.add()
    drop(p, 0.3, 0, -0.02)
@I("fire")
def a_tithe(p):
    p.poly(-0.44, -0.3, 0.44, -0.3, 0.3, -0.56, -0.3, -0.56)      # brazier
    p.poly(-0.06, -0.56, 0.06, -0.56, 0.06, -0.66, -0.06, -0.66)
    flame(p, 0.78, 0, 0.22)
@I("life")
def a_rest(p):
    heart(p, 0.8, 0, 0.08)
    p.arc(0, -0.08, 0.6, 205, 335, 0.06)
@I("gold")
def a_gamble(p):
    coin(p, 1.0)
@I("steel")
def a_will(p):
    # reroll: two chasing arrows
    for a0 in (20, 200):
        p.arc(0, 0, 0.42, a0, a0 + 130, 0.11)
        t = math.radians(a0 + 130)
        cx, cy = math.cos(t) * 0.42, math.sin(t) * 0.42
        tx, ty = -math.sin(t), math.cos(t)
        nx, ny = math.cos(t), math.sin(t)
        p.poly(cx + nx * 0.17, cy + ny * 0.17, cx - nx * 0.17, cy - ny * 0.17, cx + tx * 0.2, cy + ty * 0.2)

# ---------------------------------------------------------------- render
def blur(a, sigma):
    return ndimage.gaussian_filter(a, sigma)

def render(name):
    pal_name, fn = BOOK[name]
    light, mid, dark, glow = (hexc(c) for c in PAL[pal_name])
    p = Pen(); p.push(1.1); fn(p)
    g = p.mask()

    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32)
    u = (xx + 0.5) / S * 2 - 1
    v = 1 - (yy + 0.5) / S * 2
    r = np.sqrt(u * u + v * v)
    px = 2.0 / S                                           # one pixel in glyph units

    def disc(rad): return np.clip((rad - r) / px * 0.5 + 0.5, 0, 1)

    # --- backplate: dark enamel disc, faintly tinted toward the element at the centre
    R_DISC, R_RIM0, R_RIM1 = 0.80, 0.80, 0.90
    base = np.zeros((S, S, 3), np.float32)
    t = np.clip(r / R_DISC, 0, 1)[..., None]
    c_in = dark * 0.30 + np.array([0.045, 0.035, 0.085]) * 0.7
    c_out = np.array([0.025, 0.02, 0.045])
    base[:] = c_in * (1 - t ** 1.6) + c_out * t ** 1.6
    # subtle radial noise/texture so the enamel isn't flat
    rng = np.random.default_rng(abs(hash(name)) % (2 ** 31))
    noise = blur(rng.standard_normal((S, S)).astype(np.float32), 2.2)
    noise = noise / (np.abs(noise).max() + 1e-6)
    base *= (1 + 0.10 * noise)[..., None]

    # rune band: ticks + thin inner ring, tinted
    band = np.zeros((S, S), np.float32)
    bp = Pen()
    bp.ring(0, 0, 0.745, 0.008)
    for i in range(48):
        a = math.radians(i * 7.5)
        L = 0.035 if i % 4 else 0.06
        bp.line(math.cos(a) * 0.765, math.sin(a) * 0.765, math.cos(a) * (0.765 + L), math.sin(a) * (0.765 + L), 0.009, caps=False)
    band = bp.mask() * disc(R_RIM0)
    base = base * (1 - band[..., None] * 0.6) + (mid * 0.55)[None, None, :] * band[..., None] * 0.6

    # inner glow behind the glyph
    halo = blur(g, 34) * 1.6 + blur(g, 90) * 0.9
    base += glow[None, None, :] * np.clip(halo, 0, 1)[..., None] * 0.55 * disc(R_DISC)[..., None]

    # --- rim: bevelled dark silver with a violet sheen, lit from the top-left
    rim_mask = disc(R_RIM1) - disc(R_RIM0) * 0.0
    rim_t = np.clip((r - R_RIM0) / (R_RIM1 - R_RIM0), 0, 1)
    rim_h = np.sin(rim_t * math.pi)                                    # rounded profile
    ang = np.arctan2(v, u)
    lightdir = math.radians(125)
    facing = np.cos(ang - lightdir)                                    # +1 toward the light
    slope = np.cos(rim_t * math.pi)                                    # inner half faces in, outer half out
    lit = 0.45 + 0.55 * (facing * -slope * 0.5 + 0.5) * rim_h + 0.25 * rim_h
    rim_col = np.array([0.42, 0.38, 0.56])[None, None, :] * lit[..., None]
    rim_col += np.array([0.9, 0.86, 1.0])[None, None, :] * (np.clip(facing * -slope, 0, 1) ** 8 * rim_h)[..., None] * 0.6
    ring_only = np.clip(disc(R_RIM1) - disc(R_RIM0), 0, 1)
    col = base * disc(R_RIM0)[..., None] + rim_col * ring_only[..., None]
    # thin dark separations either side of the rim
    for rr in (R_RIM0, R_RIM1 - 0.004):
        sep = np.clip(1 - np.abs(r - rr) / (px * 2.5), 0, 1)
        col *= (1 - sep * 0.7)[..., None]
    alpha = disc(R_RIM1)

    # --- glyph: dark outline, then bevelled enamel
    gb = g > 0.5
    outline = np.clip(blur(ndimage.binary_dilation(gb, iterations=12).astype(np.float32), 1.5), 0, 1)
    col = col * (1 - outline[..., None] * 0.85) + np.array([0.02, 0.015, 0.03]) * outline[..., None] * 0.85

    inside = ndimage.distance_transform_edt(gb).astype(np.float32)
    bevel_w = 16.0
    h = np.clip(inside / bevel_w, 0, 1)
    h = h * h * (3 - 2 * h)
    h = blur(h, 1.2)
    gy, gx = np.gradient(h)
    nx, ny, nz = -gx * 9, gy * 9, np.ones_like(h)
    nl = np.sqrt(nx * nx + ny * ny + nz * nz)
    nx, ny, nz = nx / nl, ny / nl, nz / nl
    L = np.array([-0.45, 0.55, 0.70]); L /= np.linalg.norm(L)
    diff = np.clip(nx * L[0] + ny * L[1] + nz * L[2], 0, 1)
    Hh = L + np.array([0, 0, 1.0]); Hh /= np.linalg.norm(Hh)
    spec = np.clip(nx * Hh[0] + ny * Hh[1] + nz * Hh[2], 0, 1) ** 40

    # vertical gradient across the glyph's own bounds: light top, dark bottom
    ys = np.where(gb.any(axis=1))[0]
    y0, y1 = (ys.min(), ys.max()) if len(ys) else (0, S)
    gt = np.clip((yy - y0) / max(1, y1 - y0), 0, 1)[..., None]
    enamel = light * (1 - gt) * 0.55 + mid * 0.45 + dark * gt * 0.55
    enamel = np.clip(enamel, 0, 1)
    shade = 0.55 + 0.6 * diff
    gcol = enamel * shade[..., None] + spec[..., None] * 0.55
    # inner edge highlight (where the bevel starts) for an engraved-metal read
    edge = np.clip(1 - np.abs(inside - 2.5) / 2.5, 0, 1) * gb
    gcol += light * (edge * 0.25)[..., None]
    gcol = np.clip(gcol, 0, 1.2)
    ga = np.clip(blur(g, 0.8), 0, 1)
    col = col * (1 - ga[..., None]) + gcol * ga[..., None]

    # outer bloom around the glyph (additive, inside the disc)
    bloom = np.clip(blur(g, 10) - g, 0, 1) * 0.35
    col += glow * bloom[..., None] * disc(R_RIM0)[..., None]

    rgba = np.dstack([np.clip(col, 0, 1), alpha])
    img = Image.fromarray((rgba * 255 + 0.5).astype(np.uint8), "RGBA")
    return img.resize((OUT, OUT), Image.LANCZOS)

# ---------------------------------------------------------------- HUD pieces
def rim_shade(d_out, width, light_facing):
    """bevelled rim colour from distance-to-outer-edge (px) and how much the edge faces the light"""
    t = np.clip(d_out / width, 0, 1)
    h = np.sin(t * math.pi)
    slope = np.cos(t * math.pi)
    lit = 0.45 + 0.55 * (light_facing * slope * 0.5 + 0.5) * h + 0.25 * h
    col = np.array([0.42, 0.38, 0.56])[None, None, :] * lit[..., None]
    col += np.array([0.9, 0.86, 1.0])[None, None, :] * (np.clip(light_facing * slope, 0, 1) ** 8 * h)[..., None] * 0.6
    return col, (t > 0) & (t < 1)

def hud_frame():
    """9-slice bar frame: bevelled rim, transparent centre. 96x48, border 16."""
    W, H, R, RIM = 96 * 4, 48 * 4, 16 * 4, 6 * 4
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32) + 0.5
    qx = np.maximum(np.abs(xx - W / 2) - (W / 2 - R), 0)
    qy = np.maximum(np.abs(yy - H / 2) - (H / 2 - R), 0)
    sd = np.sqrt(qx * qx + qy * qy) - R                     # <0 inside the rounded rect
    d_out = -sd                                             # distance from the outer edge, inward
    # which way the rim surface faces: gradient of the sdf, lit from the top-left
    gy, gx = np.gradient(sd)
    n = np.sqrt(gx * gx + gy * gy) + 1e-6
    facing = (-gx / n) * -0.6 + (-gy / n) * 0.8              # top-left edges face the light
    col, _ = rim_shade(d_out, RIM, facing)
    a_out = np.clip(d_out + 0.5, 0, 1)
    a_in = np.clip(RIM - d_out + 0.5, 0, 1)
    alpha = a_out * a_in
    for rr in (0.0, RIM):
        sep = np.clip(1 - np.abs(d_out - rr) / 3.0, 0, 1)
        col *= (1 - sep * 0.7)[..., None]
        alpha = np.maximum(alpha, sep * 0.9 * a_out)
    img = Image.fromarray((np.dstack([np.clip(col, 0, 1), alpha]) * 255 + 0.5).astype(np.uint8), "RGBA")
    return img.resize((96, 48), Image.LANCZOS)

def hud_pip(full, pal="frost"):
    """dash charge: a frost gem in a dark socket (full) or the empty socket. 64x64."""
    p = Pen()
    p.push(1.0); p.poly(0, 0.78, 0.5, 0, 0, -0.78, -0.5, 0); p.pop()
    sock = p.mask()
    g = Pen(); g.poly(0, 0.66, 0.42, 0, 0, -0.66, -0.42, 0)
    gem_m = g.mask()
    light, mid, dark, glow = (hexc(c) for c in PAL[pal])
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32)
    # socket: rim-lit dark metal
    inside = ndimage.distance_transform_edt(sock > 0.5).astype(np.float32)
    rim = np.clip(1 - inside / 40.0, 0, 1)
    col = np.zeros((S, S, 3), np.float32) + np.array([0.04, 0.03, 0.07])
    col += np.array([0.42, 0.38, 0.56]) * (rim ** 1.5)[..., None] * 0.9
    col *= (0.75 + 0.25 * np.clip(1 - yy / S, 0, 1))[..., None]
    alpha = np.clip(blur(sock, 1.0), 0, 1)
    if full:
        gi = ndimage.distance_transform_edt(gem_m > 0.5).astype(np.float32)
        h = np.clip(gi / 60.0, 0, 1)
        gy_, gx_ = np.gradient(blur(h, 2))
        nx, ny = -gx_ * 30, gy_ * 30
        nz = np.ones_like(h); nl = np.sqrt(nx * nx + ny * ny + nz * nz)
        Ld = np.array([-0.45, 0.55, 0.7]); Ld /= np.linalg.norm(Ld)
        diff = np.clip((nx * Ld[0] + ny * Ld[1] + nz * Ld[2]) / nl, 0, 1)
        # facets: split the diamond into 4 tinted quadrants for a cut-gem read
        u = xx / S * 2 - 1; v = 1 - yy / S * 2
        facet = np.where(u * 0.6 + v * 0.8 > 0, 1.15, 0.8) * np.where(u - v * 0.3 > 0, 0.92, 1.05)
        gcol = (light * 0.5 + mid * 0.5) * (0.55 + 0.6 * diff)[..., None] * facet[..., None]
        ga = np.clip(blur(gem_m, 1.0), 0, 1)
        col = col * (1 - ga[..., None]) + np.clip(gcol, 0, 1.2) * ga[..., None]
        col += glow * np.clip(blur(gem_m, 26) - gem_m, 0, 1)[..., None] * 0.6 * alpha[..., None]
    img = Image.fromarray((np.dstack([np.clip(col, 0, 1), alpha]) * 255 + 0.5).astype(np.uint8), "RGBA")
    return img.resize((64, 64), Image.LANCZOS)

def main():
    os.makedirs(DST, exist_ok=True)
    if "--hud" in sys.argv:
        hud_frame().save(os.path.join(DST, "hud_frame.png"))
        hud_pip(True).save(os.path.join(DST, "pip_full.png"))
        hud_pip(False).save(os.path.join(DST, "pip_empty.png"))
        hud_pip(True, "gold").save(os.path.join(DST, "rank_full.png"))       # Sanctum rank pips
        print("hud pieces")
        return
    only = [a for a in sys.argv[1:] if not a.startswith("--")]
    names = only or list(BOOK)
    imgs = []
    for n in names:
        im = render(n)
        im.save(os.path.join(DST, n + ".png"))
        imgs.append((n, im))
        print("icon", n)
    if "--sheet" in sys.argv:
        cols = 8
        cell = 150
        rows = (len(imgs) + cols - 1) // cols
        sheet = Image.new("RGBA", (cols * cell, rows * cell), (14, 10, 26, 255))
        d = ImageDraw.Draw(sheet)
        for i, (n, im) in enumerate(imgs):
            x, y = (i % cols) * cell, (i // cols) * cell
            sheet.alpha_composite(im.resize((120, 120), Image.LANCZOS), (x + 15, y + 4))
            d.text((x + 6, y + 128), n, fill=(200, 190, 230, 255))
        sheet.save(os.path.join(os.path.dirname(__file__), "sheet.png"))

if __name__ == "__main__":
    main()
