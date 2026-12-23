"""Sculpts the cast: one miniature per Explorer sheet, and the Guardian.

    tools/blender/build.sh figure            every figure, side by side
    tools/blender/build.sh figure guide      just one

Heroic proportions, as tabletop miniatures have them: a head a quarter of the height,
big hands, big boots, so a face and a gesture still read at the size of a pawn. Every
figure is told apart by its silhouette — a hat, a tool, a stance — since the coat's
colour belongs to the player's seat.

Each part carries a material named for what it is (Skin, Coat, Steel…); the game
paints by that name (scripts/Presentation/Miniature.cs).

Axes: Blender's, the figure faces -Y, its left hand is on +X, origin on the ground
between the feet.
"""

import argparse
import math
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from sculpt import (Sculpture, Shape, V, ball, blade, blend, box, carve, cells, curve, drum, frame,  # noqa: E402
                    join, keep, lathe, limb, noise, norm, plate, ring, rope, side, slab, turn, unit, wrap)

L, R = 1, -1


# ── Anatomy ──────────────────────────────────────────────────────────────────

REST = {
    "pelvis": (0, 0, 0.80), "chest": (0, 0.005, 1.08), "neck": (0, 0.015, 1.25), "head": (0, -0.02, 1.44),
    "look": (0, 0, 0),
    "shoulder": {L: (0.2, 0.015, 1.18), R: (-0.2, 0.015, 1.18)},
    "elbow": {L: (0.31, 0.03, 0.97), R: (-0.31, 0.03, 0.97)},
    "wrist": {L: (0.31, -0.08, 0.80), R: (-0.31, -0.08, 0.80)},
    "hip": {L: (0.095, 0, 0.78), R: (-0.095, 0, 0.78)},
    "knee": {L: (0.13, -0.035, 0.45), R: (-0.13, -0.035, 0.45)},
    "ankle": {L: (0.14, 0.02, 0.12), R: (-0.14, 0.02, 0.12)},
    "toe": {L: 18, R: -18},
    "build": 1.0, "belly": 0.0, "bust": 0.0,
}


class Body:
    """The figure under the clothes: every garment is cut from these forms."""

    def __init__(self, **pose):
        p = {k: (dict(v) if isinstance(v, dict) else v) for k, v in REST.items()}
        for k, v in pose.items():
            if isinstance(p.get(k), dict):
                p[k].update(v)
            else:
                p[k] = v
        self.p = p
        b = p["build"]
        pelvis, chest, neck = V(p["pelvis"]), V(p["chest"]), V(p["neck"])
        self.neck, self.head_at, self.look = neck, V(p["head"]), turn(*p["look"])

        spine = [
            ball(chest + V(0, 0, 0.03), (0.165 * b, 0.115 * b, 0.13)),
            ball((chest + pelvis) / 2, (0.125 * b, 0.1 * b, 0.14)),
            ball(pelvis, (0.145 * b, 0.11 * b, 0.1)),
            limb(V(p["shoulder"][L]) - V(0.03, 0, 0), V(p["shoulder"][R]) + V(0.03, 0, 0), 0.07 * b),
        ]
        if p["belly"]:
            spine.append(ball((chest + pelvis * 1.6) / 2.6 + V(0, -0.045, 0), 0.105 + 0.075 * p["belly"]))
        if p["bust"]:
            spine += [ball(chest + V(0.062 * s, -0.082, 0.01), 0.058 * p["bust"]) for s in (L, R)]
        self.torso = blend(*spine, k=0.07)
        self.throat = limb(neck - V(0, 0, 0.05), self.head_at - V(0, -0.02, 0.06), 0.058 * b, 0.052 * b)

        self.arm, self.leg, self.boot, self.sole = {}, {}, {}, {}
        for s in (L, R):
            sh, el, wr = (V(p[j][s]) for j in ("shoulder", "elbow", "wrist"))
            hip, knee, ankle = (V(p[j][s]) for j in ("hip", "knee", "ankle"))
            self.arm[s] = blend(ball(sh, 0.078 * b), limb(sh, el, 0.068 * b, 0.055 * b), limb(el, wr, 0.056 * b, 0.04), k=0.03)
            self.leg[s] = blend(limb(hip, knee, 0.095 * b, 0.07), limb(knee, ankle, 0.072, 0.058), k=0.04)
            self.boot[s], self.sole[s] = boot(ankle, knee, p["toe"][s])
            setattr(self, "LR"[s < 0], {"shoulder": sh, "elbow": el, "wrist": wr, "hip": hip, "knee": knee, "ankle": ankle})

    def of(self, s):
        return self.L if s == L else self.R


def boot(ankle, knee, yaw):
    """A stout boot: shaft, turned cuff, thick sole."""
    low = V(ankle[0], ankle[1], ankle[2] - 0.12)
    foot = blend(ball((0, 0.035, 0.06), (0.058, 0.062, 0.058)),
                 limb((0, -0.01, 0.075), (0, -0.125, 0.052), 0.062, 0.05),
                 ball((0, -0.14, 0.05), (0.062, 0.062, 0.048)), k=0.04)
    foot = keep(foot, side((0, 0, 0.004), (0, 0, -1)))
    sole = wrap(foot, 0.009, slab((0, 0, 0.012), (0, 0, 1), 0.014))
    heel = blend(sole, box((0, 0.055, 0.014), (0.05, 0.035, 0.014), 0.005), k=0.008)
    rot = turn(0, 0, yaw)
    up = unit(V(knee) - V(ankle))
    shaft = drum(V(ankle) - up * 0.05, V(ankle) + up * 0.15, 0.076, 0.094, 0.015)
    cuff = ring(V(ankle) + up * 0.14, 0.086, 0.018, axis=up, squash=1.5)
    crease = ring(V(ankle) + up * 0.02, 0.082, 0.007, axis=up)
    return blend(carve(blend(foot.place(low, rot), shaft, k=0.04), crease, k=0.02), cuff, k=0.006), heel.place(low, rot)


def fist(wrist, along, grip, s=1.0):
    """A closed hand and where whatever it holds runs through it."""
    u = unit(along)
    v = V(grip)
    v = unit(v - u * float(v @ u))
    w = np.cross(u, v)
    wr = V(wrist)
    c = wr + u * 0.05 * s
    palm = blend(limb(wr - u * 0.01, c, 0.034 * s, 0.038 * s), limb(c - v * 0.026 * s, c + v * 0.026 * s, 0.035 * s), k=0.02)
    fingers = [rope([c + (v * (i - 1.5) * 0.026 + u * 0.026) * s, c + (v * (i - 1.5) * 0.025 + u * 0.056 + w * 0.028) * s,
                     c + (v * (i - 1.5) * 0.024 + u * 0.044 + w * 0.066) * s, c + (v * (i - 1.5) * 0.024 + u * 0.006 + w * 0.068) * s],
                    [0.016 * s, 0.0165 * s, 0.0155 * s, 0.014 * s], k=0.01) for i in range(4)]
    thumb = rope([c + (v * 0.034 - u * 0.02 + w * 0.012) * s, c + (v * 0.05 + w * 0.046) * s, c + (v * 0.03 + u * 0.026 + w * 0.086) * s],
                 [0.02 * s, 0.018 * s, 0.015 * s], k=0.01)
    return blend(palm, join(*fingers), thumb, k=0.007), c + (u * 0.018 + w * 0.032) * s, v


def palm(wrist, along, up, s=1.0):
    """An open hand, palm facing `up`, fingers a little curled: it carries something."""
    u = unit(along)
    n = V(up)
    n = unit(n - u * float(n @ u))
    v = np.cross(n, u)
    wr = V(wrist)
    c = wr + u * 0.05 * s
    base = blend(limb(wr - u * 0.01, c, 0.034 * s, 0.03 * s), limb(c - v * 0.026 * s, c + v * 0.026 * s, 0.028 * s), k=0.02)
    fingers = [rope([c + (v * (i - 1.5) * 0.025 + u * 0.025) * s, c + (v * (i - 1.5) * 0.029 + u * 0.07 + n * 0.008) * s,
                     c + (v * (i - 1.5) * 0.03 + u * 0.1 + n * 0.035) * s], [0.016 * s, 0.015 * s, 0.013 * s], k=0.01) for i in range(4)]
    thumb = rope([c + (v * 0.034 - u * 0.02) * s, c + (v * 0.07 + n * 0.02) * s, c + (v * 0.075 + u * 0.03 + n * 0.045) * s],
                 [0.02 * s, 0.017 * s, 0.014 * s], k=0.01)
    return blend(base, join(*fingers), thumb, k=0.007), c + n * 0.032 * s


# ── Heads ────────────────────────────────────────────────────────────────────

def head(sc, b, skin="Skin", hair="Hair", jaw=1.0, nose=1.0, soft=False, brow=0.0, patch=None, mouth="set", eyes=True):
    """A head with a painted miniature's face. Returns `put`, which sets a shape given in
    the head's own space (centre of the skull at the origin) onto the figure."""
    def put(shape):
        return shape.place(b.head_at, b.look)

    cheek = 0.05 if soft else 0.044
    skull = blend(
        ball((0, 0.015, 0.035), (0.132, 0.145, 0.142)),
        ball((0, -0.03, -0.065), (0.1 * jaw, 0.1, 0.09)),
        ball((0, -0.095, -0.118), (0.042 * jaw, 0.036, 0.032)),
        *[ball((0.066 * s, -0.088, -0.028), cheek) for s in (L, R)],
        k=0.05)
    sockets = [ball((0.053 * s, -0.142, 0.024), (0.04, 0.03, 0.03)) for s in (L, R)]
    skull = carve(skull, *sockets, k=0.03)
    if not soft:
        skull = blend(skull, *[limb((0.02 * s, -0.128, 0.052), (0.088 * s, -0.104, 0.058), 0.017, 0.013) for s in (L, R)], k=0.025)
    snout = blend(limb((0, -0.128, 0.032), (0, -0.158 - 0.018 * nose, -0.016), 0.015, 0.022 * nose),
                  *[ball((0.019 * s * nose, -0.146, -0.022), 0.014 * nose) for s in (L, R)], k=0.014)
    skull = blend(skull, snout, k=0.018)
    ears = [ball((0.133 * s, 0.012, 0.008), (0.018, 0.03, 0.04), turn(0, 0, 18 * s)) for s in (L, R)]
    skull = blend(skull, *ears, k=0.012)

    lips = {
        "set": [(-0.036, -0.126, -0.074), (0, -0.142, -0.07), (0.036, -0.126, -0.074)],
        "smile": [(-0.046, -0.118, -0.062), (0, -0.142, -0.079), (0.046, -0.118, -0.062)],
        "smirk": [(-0.034, -0.126, -0.076), (0, -0.142, -0.075), (0.046, -0.118, -0.058)],
        "shout": [(-0.03, -0.128, -0.078), (0, -0.14, -0.08), (0.03, -0.128, -0.078)],
    }[mouth]
    if mouth == "shout":
        skull = carve(skull, ball((0, -0.142, -0.08), (0.036, 0.03, 0.024)), k=0.008)
        sc.add("Mouth", "Pupil", put(ball((0, -0.108, -0.08), (0.034, 0.02, 0.022))), voxel=0.004, tris=150)
        sc.add("Teeth", "Eye", put(keep(ball((0, -0.114, -0.08), (0.032, 0.02, 0.022)), side((0, 0, -0.069), (0, 0, -1)))), voxel=0.003, tris=150)
    else:
        skull = carve(skull, rope(curve(lips, 4), 0.0055), k=0.008)
    if soft:
        sc.add("Lips", "Lips", put(blend(limb((-0.015, -0.1325, -0.08), (0.015, -0.1325, -0.08), 0.0085),
                                         limb((-0.014, -0.1335, -0.07), (0.014, -0.1335, -0.07), 0.0058), k=0.005)), voxel=0.003, tris=260)

    if eyes:
        # Heavy upper lids: the look of someone who has seen a temple before.
        lids = []
        for s in (L, R):
            if patch == s:
                continue
            at = V(0.053 * s, -0.112, 0.022)
            lids.append(keep(ball(at, 0.0375), side(at + V(0, 0, (0.021 if soft else 0.015) - 0.005 * brow), (-0.35 * s * (0.4 + brow), 0.35, -1))))
            sc.add(f"Eye{s}", "Eye", put(ball(at, (0.034, 0.034, 0.033))), voxel=0.004, tris=260)
            sc.add(f"Iris{s}", "Pupil", put(ball(at + V(-0.004 * s, -0.0245, -0.001), (0.0165, 0.0135, 0.0185))), voxel=0.003, tris=160)
            sc.add(f"Glint{s}", "Eye", put(ball(at + V(-0.004 * s + 0.006, -0.0375, 0.007), 0.0045)), voxel=0.002, tris=40)
            angry = 0.016 * brow
            sc.add(f"Brow{s}", hair, put(rope([(0.016 * s, -0.143, 0.066 - angry), (0.052 * s, -0.143, 0.078), (0.092 * s, -0.116, 0.066 + angry * 0.4)],
                                              [0.009, 0.0115, 0.006] if not soft else [0.006, 0.007, 0.004], k=0.01)), voxel=0.004, tris=180)
        skull = blend(skull, *lids, k=0.008)
    sc.add("Head", skin, put(skull), voxel=0.0052, tris=3600,
           # Blue: the flush a painter glazes on nose, cheeks and ears.
           shade=lambda P: 1 - flush((P - b.head_at) @ b.look))
    sc.add("Neck", skin, b.throat, tris=300)
    return put


def flush(Q):
    out = np.zeros(len(Q), dtype=np.float32)
    for c, r in (((0, -0.17, -0.015), 0.045), ((0.075, -0.115, -0.03), 0.05), ((-0.075, -0.115, -0.03), 0.05), ((0.14, 0.01, 0.0), 0.05), ((-0.14, 0.01, 0.0), 0.05)):
        out = np.maximum(out, np.exp(-(norm(Q - V(c)) / r) ** 2 * 1.4))
    return out


def locks(points, radii, k=0.02):
    """Hair or beard: several strands melted together, combed with fine grooves."""
    return blend(*[rope(curve(p, 5), list(np.interp(np.linspace(0, 1, (len(p) - 1) * 5 + 1), np.linspace(0, 1, len(r)), r)), k=0.01)
                   for p, r in zip(points, radii)], k=k)


def cap_of_hair(top=0.02, front=0.03, back=-0.1, thick=0.022):
    """Hair lying on the skull, cut along a line that drops towards the nape."""
    shell = ball((0, 0.02, 0.04), (0.132 + thick, 0.145 + thick, 0.142 + thick))
    line = side((0, -0.1, 0.07 + front), (0, -0.62, -0.78))
    nape = side((0, 0.1, back), (0, 0, -1))
    combed = shell.bump(lambda P: 0.005 * np.sin(np.arctan2(P[:, 0], P[:, 2] + 0.3) * 60) * (P[:, 2] > -0.1), 0.006)
    return keep(combed, line, nape, k=0.02)


def moustache(width=0.07, droop=0.02, r=0.017):
    return blend(*[rope(curve([(0.006 * s, -0.158, -0.044), (0.036 * s, -0.152, -0.05), (width * s, -0.122, -0.05 - droop)], 5), list(np.linspace(r, 0.005, 11)), k=0.01) for s in (L, R)], k=0.012)


def beard(length=0.08, width=0.1, seed=0):
    """A full beard hung on the jaw, in locks."""
    strands, radii = [], []
    for i in range(-4, 5):
        a = i / 4
        strands.append([(0.108 * a, -0.075 - 0.035 * (1 - abs(a)), -0.055 + 0.03 * abs(a)),
                        (width * a, -0.105 - 0.032 * (1 - abs(a)), -0.11 + 0.02 * abs(a)),
                        (width * 0.75 * a + 0.008 * math.sin(i * 2.3 + seed), -0.11 - 0.02 * (1 - abs(a)), -0.12 - length * (1 - 0.45 * abs(a)))])
        radii.append([0.026, 0.028, 0.009])
    return carve(locks(strands, radii, k=0.016), ball((0, -0.15, -0.072), (0.036, 0.03, 0.013)), k=0.01)


# ── Hats ─────────────────────────────────────────────────────────────────────

def bend(shape, g, by):
    """Moves the shape up by `g(x, y)`: a brim that curls."""
    def f(P):
        Q = P.copy()
        Q[:, 2] -= g(P[:, 0], P[:, 1])
        return shape(Q) * 0.8
    return Shape(f, shape.lo - V(0, 0, by), shape.hi + V(0, 0, by))


def brimmed(crown=0.135, brim=0.25, curl=0.9, dip=0.35, pinch=True, r0=0.145, r1=0.12):
    """A felt hat: returns the hat and its ribbon."""
    body = lathe([(0, 0.0), (r0, 0.0), (r0 - 0.004, 0.05), (r1, crown), (r1 - 0.04, crown + 0.02), (0, crown + 0.02)], 0.008)
    if pinch:
        body = carve(body, ball((0, 0.01, crown + 0.055), (0.03, 0.12, 0.05)),
                     *[ball((0.115 * s, -0.1, crown - 0.005), (0.04, 0.07, 0.055)) for s in (L, R)], k=0.035)
    shade = lathe([(0, -0.004), (brim, -0.004), (brim, 0.004), (0, 0.004)], 0.0065)
    shade = bend(shade, lambda x, y: curl * x * x - dip * np.maximum(-y, 0) ** 2 * 1.2, 0.08)
    hat = blend(body, shade, k=0.03)
    return hat, wrap(body, 0.007, slab((0, 0, 0.032), (0, 0, 1), 0.019))


# ── Clothes ──────────────────────────────────────────────────────────────────

def creased(shape, amount=0.006, scale=(9, 9, 22), seed=0):
    """Cloth: soft folds, tighter one way than the other."""
    k = V(scale)
    return shape.bump(lambda P: amount * noise(P * k, 1.0, seed), amount)


def skirt(centre, top, bottom, r0, r1, folds=9, amp=0.022, opening=0.0, squash=0.82, sway=(0, 0), thick=0.011, phase=0.0, facing=-90, flare=0.8):
    """A hanging cloth — coat tails, a robe, a cape — in folds that deepen on the way down.
    `opening` is how many degrees are left open, centred on `facing`."""
    cx, cy = centre
    span = top - bottom
    reach = max(r0, r1) + amp + 0.05
    slope = math.sqrt(1 + ((r1 - r0) / span) ** 2)

    def f(P):
        t = np.clip((top - P[:, 2]) / span, 0, 1)
        x = P[:, 0] - cx - sway[0] * t * t
        y = (P[:, 1] - cy - sway[1] * t * t) / squash
        a = np.arctan2(y, x)
        rho = np.sqrt(x * x + y * y)
        wave = np.sin(a * folds + phase + 1.7 * np.sin(a * 2 + phase))
        # numpy's vectorised power flags a NaN that is not there; every part was checked.
        with np.errstate(invalid="ignore"):
            eased = t ** flare
        radius = r0 + (r1 - r0) * eased + amp * t * wave
        d = np.abs(rho - radius) / slope * 0.72 - thick * (0.75 + 0.5 * t)
        d = np.maximum(d, np.abs(P[:, 2] - (top + bottom) / 2 - 0.012 * t * wave) - span / 2)
        if opening:
            off = np.abs((np.degrees(a) - facing + 180) % 360 - 180)
            d = np.maximum(d, np.radians(opening / 2 - off) * np.maximum(rho, 0.03))
        return d
    return Shape(f, (cx - reach - abs(sway[0]), cy - reach - abs(sway[1]), bottom - 0.02), (cx + reach + abs(sway[0]), cy + reach + abs(sway[1]), top + 0.02))


def belt(sc, b, z, half=0.02, thick=0.022, mat="Leather", buckle="Brass", under=None, tilt=0.0):
    body = under or b.torso
    at = V(0, 0, z)
    sc.add(f"Belt{z:.2f}", mat, wrap(body, thick, slab(at, (tilt, 0, 1), half)), voxel=0.005)
    if buckle:
        # The buckle sits on the body's own surface, straight ahead.
        y = front_of(body, 0, z) - thick
        frame_ = box((0, y - 0.002, z), (0.03, 0.009, half + 0.009), 0.005)
        sc.add(f"Buckle{z:.2f}", buckle, carve(frame_, box((0, y - 0.01, z), (0.016, 0.012, half - 0.005), 0.003), k=0.004), voxel=0.0035, tris=220)


def front_of(body, x, z, back=False):
    """Where a ray from the front (or back) meets the body."""
    ys = np.linspace(-0.45, 0.45, 721, dtype=np.float32)
    if back:
        ys = ys[::-1]
    P = np.stack([np.full_like(ys, x), ys, np.full_like(ys, z)], axis=1)
    hit = np.nonzero(body(P) < 0)[0]
    return float(ys[hit[0]]) if len(hit) else 0.0


def sleeve(b, s, stop=0.78, thick=0.012, seed=0):
    """The arm in cloth, down to `stop` of the way from elbow to wrist."""
    a = b.of(s)
    end = a["elbow"] + (a["wrist"] - a["elbow"]) * stop
    return creased(keep(b.arm[s].grow(thick), side(end, a["wrist"] - a["elbow"])), 0.007, (16, 16, 22), seed)


def cuff(b, s, at=0.78, thick=0.02, half=0.018):
    a = b.of(s)
    return wrap(b.arm[s], thick, slab(a["elbow"] + (a["wrist"] - a["elbow"]) * at, a["wrist"] - a["elbow"], half),
                ball(a["wrist"], 0.15))


def trousers(sc, b, mat="Cloth", seed=3):
    hips = keep(b.torso.grow(0.006), side((0, 0, 0.88), (0, 0, 1)))
    sc.add("Trousers", mat, creased(blend(b.leg[L].grow(0.01), b.leg[R].grow(0.01), hips, k=0.03), 0.009, (10, 10, 20), seed), tris=1900)


def boots(sc, b, mat="Boot"):
    for s in (L, R):
        sc.add(f"Boot{s}", mat, b.boot[s], tris=800)
        sc.add(f"Sole{s}", "Sole", b.sole[s], tris=260)


def pouch(sc, b, x, z, size=(0.045, 0.028, 0.045), mat="Leather", back=False, name=None):
    """A satchel pouch buckled to the waist, flat against the body."""
    y = front_of(b.torso, x, z, back)
    out = 1 if back else -1
    at = V(x, y + out * (size[1] + 0.014), z)
    rot = turn(0, 0, math.degrees(math.atan2(x, 0.16)) * (0.8 if not back else -0.8))
    body = box((0, 0, 0), size, 0.014)
    flap = keep(box((0, 0, 0.004), (size[0] + 0.005, size[1] + 0.006, size[2] + 0.003), 0.014), side((0, 0, 0.0), (0, 0, -1)))
    tag = name or f"{x:.2f}{z:.2f}"
    sc.add(f"Pouch{tag}", mat, blend(body, flap, k=0.004).place(at, rot), voxel=0.005, tris=460)
    sc.add(f"Stud{tag}", "Brass", ball((0, out * (size[1] + 0.008), 0.004), 0.009).place(at, rot), voxel=0.003, tris=60)


def strap(sc, b, over=L, mat="Leather", width=0.022, thick=0.024, low=0.84, name="Strap", under=None, slope=1.0):
    """A strap across the chest, from the shoulder on side `over` to the other hip."""
    zone = slab((0, 0, 1.05), (over * slope, 0, -0.95), width)
    sc.add(name, mat, wrap(under or b.torso, thick, zone, side((0, 0, low), (0, 0, -1))), voxel=0.005)


# ── The cast ─────────────────────────────────────────────────────────────────

def archeologue():
    """Fedora, open field coat, round glasses; a glass raised to a stolen tablet."""
    sc = Sculpture("archeologue")
    b = Body(chest=(0, -0.01, 1.08), head=(0, -0.055, 1.44), look=(14, 0, 8),
             elbow={R: (-0.33, -0.06, 1.0), L: (0.31, -0.02, 0.96)}, wrist={R: (-0.25, -0.25, 1.1), L: (0.17, -0.22, 0.99)},
             ankle={L: (0.15, 0.05, 0.12), R: (-0.13, -0.05, 0.12)}, knee={L: (0.13, -0.02, 0.45), R: (-0.13, -0.08, 0.45)})
    put = head(sc, b, hair="Hair", nose=1.15, mouth="set", brow=0.25)
    sc.add("Hair", "Hair", put(cap_of_hair(back=-0.07)), voxel=0.005, tris=900)
    sc.add("Beard", "Hair", put(blend(moustache(0.05, 0.012, 0.013), rope([(0, -0.142, -0.1), (0, -0.142, -0.135), (0, -0.13, -0.165)], [0.02, 0.022, 0.008]), k=0.004)), voxel=0.0045, tris=420)
    sc.add("Glasses", "Brass", put(join(*[ring((0.053 * s, -0.152, 0.022), 0.04, 0.0055, axis=(0.12 * s, -1, 0)) for s in (L, R)],
                                        limb((-0.014, -0.158, 0.03), (0.014, -0.158, 0.03), 0.005),
                                        *[limb((0.092 * s, -0.146, 0.026), (0.138 * s, -0.01, 0.026), 0.0045) for s in (L, R)])), voxel=0.0032, tris=900)
    hat, ribbon = brimmed()
    sit = turn(-7, 4, 0)
    sc.add("Hat", "Felt", put(hat.place((0, 0.012, 0.09), sit)), tris=1700)
    sc.add("Ribbon", "LeatherDark", put(ribbon.place((0, 0.012, 0.09), sit)), voxel=0.005, tris=460)

    sc.add("Shirt", "Linen", creased(b.torso.grow(0.004), 0.004), tris=900)
    sc.add("Scarf", "Accent", blend(ring(b.neck + V(0, -0.012, 0.005), 0.07, 0.024, axis=(0, 0.25, 1), squash=1.1),
                                    rope([(0.02, -0.1, 1.23), (0.04, -0.125, 1.17), (0.05, -0.13, 1.1)], [0.022, 0.026, 0.012]), k=0.01), voxel=0.005, tris=600)
    trousers(sc, b, "Khaki")
    boots(sc, b)
    front = keep(box((0, -0.2, 1.05), (0.055, 0.2, 0.3)), box((0, -0.2, 1.05), (0.055, 0.2, 0.3)))
    coat = blend(carve(b.torso.grow(0.022), front, k=0.02), sleeve(b, L, seed=1), sleeve(b, R, seed=2), k=0.018)
    sc.add("Coat", "Coat", keep(coat, side((0, 0, 0.8), (0, 0, -1))), tris=3000)
    sc.add("Tails", "Coat", skirt((0, 0.005), 0.86, 0.4, 0.155, 0.245, folds=7, amp=0.022, opening=74, sway=(0.03, 0.04)), tris=1700)
    for s in (L, R):
        sc.add(f"Cuff{s}", "Coat", cuff(b, s, 0.72, 0.027, 0.024), tris=280)
        sc.add(f"Lapel{s}", "Coat", wrap(b.torso, 0.034, slab((0.085 * s, 0, 1.13), (1, 0, -0.28 * s), 0.024), slab((0, 0, 1.11), (0, 0, 1), 0.1), side((0, -0.02, 0), (0, 1, 0))), voxel=0.005, tris=360)
    belt(sc, b, 0.87)
    strap(sc, b, L, "LeatherDark", under=b.torso.grow(0.012))
    pouch(sc, b, 0.13, 0.83, (0.05, 0.03, 0.05))
    # The satchel at the hip, a rolled chart sticking out of it.
    sc.add("Satchel", "Leather", blend(box((-0.23, 0.08, 0.8), (0.045, 0.1, 0.085), 0.02, turn(0, -8, 12)),
                                       box((-0.243, 0.08, 0.835), (0.046, 0.107, 0.055), 0.02, turn(0, -8, 12)), k=0.004), voxel=0.005, tris=520)
    sc.add("Chart", "Paper", drum((-0.225, 0.09, 0.82), (-0.25, 0.15, 1.02), 0.024, 0.024, 0.004), voxel=0.004, tris=240)

    hand, at, axis = fist(b.R["wrist"], (0.35, -0.55, 0.75), (0.25, -0.2, 1))
    sc.add("HandR", "Skin", hand, voxel=0.005, tris=900)
    axis = unit(V(0.12, -0.2, 1))
    lens = at + axis * 0.15
    sc.add("Handle", "Wood", limb(at - axis * 0.06, at + axis * 0.07, 0.014), voxel=0.004, tris=200)
    sc.add("Rim", "Brass", ring(lens, 0.066, 0.011, axis=(0.45, -1, 0.1)), voxel=0.004, tris=560)
    sc.add("Lens", "Glass", ball(lens, (0.062, 0.062, 0.012), frame((0.45, -1, 0.1))), voxel=0.004, tris=260)
    hold, on = palm(b.L["wrist"], (-0.7, -0.6, 0.1), (0.1, -0.35, 1))
    sc.add("HandL", "Skin", hold, voxel=0.005, tris=900)
    tilt = turn(-34, 0, 10)
    slate = box((0, 0, 0), (0.09, 0.075, 0.017), 0.01)
    glyphs = join(*[box((x, y, 0.018), (w, 0.007, 0.007), 0.002) for x, y, w in ((-0.04, 0.042, 0.02), (0.025, 0.042, 0.03), (-0.01, 0.014, 0.055), (-0.035, -0.014, 0.025), (0.035, -0.014, 0.016), (0.0, -0.042, 0.045))])
    sc.add("Tablet", "Stone", carve(slate, glyphs, k=0.004).place(on + V(-0.03, -0.045, 0.03), tilt), voxel=0.004, tris=900)
    return sc


def guide():
    """Slouch hat, pack and bedroll; lantern held out ahead, staff planted."""
    sc = Sculpture("guide")
    b = Body(pelvis=(0, 0.01, 0.8), chest=(0.01, -0.02, 1.08), head=(0.01, -0.05, 1.45), look=(0, 0, 14), build=1.03,
             elbow={L: (0.36, -0.08, 1.06), R: (-0.32, 0.0, 0.98)}, wrist={L: (0.36, -0.3, 1.14), R: (-0.32, -0.19, 1.04)},
             knee={L: (0.13, -0.12, 0.47), R: (-0.12, 0.01, 0.45)}, ankle={L: (0.14, -0.13, 0.12), R: (-0.14, 0.1, 0.12)})
    put = head(sc, b, skin="SkinTan", hair="HairBlack", jaw=1.08, nose=1.1, mouth="smile", brow=0.1)
    sc.add("Hair", "HairBlack", put(blend(cap_of_hair(back=-0.12), *[rope([(0.13 * s, 0.03, 0.02), (0.137 * s, 0.03, -0.05), (0.125 * s, 0.02, -0.1)], [0.03, 0.026, 0.01]) for s in (L, R)], k=0.02)), voxel=0.005, tris=900)
    sc.add("Beard", "HairBlack", put(blend(beard(0.02, 0.09), moustache(0.055, 0.016, 0.014), k=0.004)), voxel=0.0045, tris=1300)
    hat, ribbon = brimmed(crown=0.12, brim=0.27, curl=0.45, dip=-0.5, r0=0.146, r1=0.125)
    sit = turn(-10, -5, 0)
    sc.add("Hat", "Leather", put(hat.place((0, 0.014, 0.088), sit)), tris=1700)
    sc.add("Ribbon", "Accent", put(ribbon.place((0, 0.014, 0.088), sit)), voxel=0.005, tris=420)
    sc.add("Feather", "Linen", put(blade([(0, 0), (0.022, 0.05), (0.02, 0.13), (0, 0.18), (-0.014, 0.12), (-0.014, 0.05)], 0.006, 0.4).place((0.135, 0.03, 0.12), turn(75, 0, 120) @ turn(0, 0, -20))), voxel=0.0035, tris=220)

    trousers(sc, b, "Cloth")
    boots(sc, b)
    sc.add("Coat", "Coat", keep(blend(creased(b.torso.grow(0.014), 0.006), sleeve(b, L, 0.7, seed=4), sleeve(b, R, 0.7, seed=5), k=0.02), side((0, 0, 0.76), (0, 0, -1))), tris=3000)
    sc.add("Hem", "Coat", skirt((0, 0.0), 0.84, 0.62, 0.15, 0.195, folds=9, amp=0.015, opening=24), tris=1200)
    # A shemagh, thrown round the neck in thick turns with a tail down the back.
    sc.add("Scarf", "Accent", blend(ring(b.neck + V(0, -0.02, 0.0), 0.09, 0.034, axis=(0, 0.3, 1), squash=0.9), ring(b.neck + V(0.0, -0.022, 0.036), 0.076, 0.026, axis=(0.2, 0.2, 1)),
                                    ball(b.neck + V(0, -0.1, -0.05), (0.07, 0.034, 0.075)), k=0.012).bump(lambda P: 0.004 * np.sin(P[:, 2] * 190 + P[:, 0] * 70), 0.005), voxel=0.005, tris=1100)
    belt(sc, b, 0.86, under=b.torso.grow(0.01))
    strap(sc, b, R, "LeatherDark", under=b.torso.grow(0.006))
    pouch(sc, b, -0.12, 0.83)
    pouch(sc, b, 0.13, 0.83, (0.036, 0.025, 0.04))
    # The pack: a canvas sack, flap and buckles, a bedroll strapped on top, a pan behind.
    sc.add("Pack", "Canvas", blend(box((0, 0.21, 1.02), (0.135, 0.085, 0.16), 0.05), box((0, 0.225, 1.12), (0.14, 0.09, 0.055), 0.04), k=0.008), tris=1200)
    sc.add("PackStraps", "Leather", join(*[box((0.065 * s, 0.212, 1.02), (0.014, 0.094, 0.168), 0.01) for s in (L, R)]), voxel=0.005, tris=500)
    roll = drum((-0.2, 0.2, 1.24), (0.2, 0.2, 1.24), 0.062, 0.062, 0.02)
    sc.add("Bedroll", "Olive", carve(roll, *[ring((0.2 * s, 0.2, 1.24), 0.032, 0.006, axis=(1, 0, 0)) for s in (L, R)], k=0.008), voxel=0.005, tris=800)
    sc.add("RollStraps", "Leather", join(*[ring((0.11 * s, 0.2, 1.24), 0.063, 0.01, axis=(1, 0, 0), squash=1.6) for s in (L, R)]), voxel=0.005, tris=420)

    hand, at, _ = fist(b.R["wrist"], (0, -0.8, 0.35), (0.05, 0.1, 1))
    sc.add("HandR", "SkinTan", hand, voxel=0.005, tris=900)
    staff = rope(curve([(at[0] + 0.03, at[1] + 0.02, 0.02), (at[0] - 0.012, at[1], 0.55), (at[0], at[1], 1.05), (at[0] - 0.012, at[1] + 0.0, 1.4), (at[0] + 0.03, at[1], 1.62)], 5), [0.017] * 15 + [0.02, 0.024, 0.026, 0.026, 0.024, 0.02], k=0.008)
    sc.add("Staff", "Wood", staff.bump(lambda P: 0.004 * noise(P * V(1, 1, 0.35), 55, 7), 0.004), voxel=0.005, tris=900)
    sc.add("Binding", "Rope", join(*[ring((at[0], at[1], z), 0.022, 0.0075, axis=(0.1, 0, 1)) for z in (1.15, 1.164, 1.178, 1.34, 1.354)]), voxel=0.004, tris=500)
    hand, at, _ = fist(b.L["wrist"], (0.05, -1, 0.1), (1, 0, 0))
    sc.add("HandL", "SkinTan", hand, voxel=0.005, tris=900)
    lantern(sc, at + V(0, 0, -0.045))
    return sc


def lantern(sc, top, s=1.0):
    """A miner's lantern hanging from `top`."""
    def at(x):
        return x.place(top, None, s)
    sc.add("LampBail", "Iron", at(join(ring((0, 0, -0.01), 0.046, 0.006, axis=(0, 1, 0)))), voxel=0.0035, tris=260)
    sc.add("LampTop", "Iron", at(join(lathe([(0, -0.05), (0.03, -0.055), (0.062, -0.085), (0.062, -0.095), (0, -0.095)], 0.004), lathe([(0, -0.235), (0.066, -0.235), (0.066, -0.215), (0.05, -0.2), (0, -0.2)], 0.004),
                                      *[limb((0.05 * math.cos(a), 0.05 * math.sin(a), -0.09), (0.05 * math.cos(a), 0.05 * math.sin(a), -0.21), 0.0055) for a in (0.78, 2.36, 3.93, 5.5)])), voxel=0.004, tris=900)
    sc.add("LampFlame", "Flame", at(lathe([(0, -0.2), (0.024, -0.185), (0.034, -0.16), (0.022, -0.125), (0, -0.095)], 0.004)), voxel=0.004, tris=260)


def gredin():
    """Hooded and masked, low on bent knees, a knife in each hand."""
    sc = Sculpture("gredin")
    b = Body(pelvis=(0, 0.06, 0.7), chest=(0.0, -0.05, 0.94), neck=(0, -0.085, 1.09), head=(0, -0.15, 1.25), look=(4, 0, -12), build=0.94,
             shoulder={L: (0.19, -0.05, 1.04), R: (-0.19, -0.05, 1.04)},
             elbow={L: (0.35, 0.06, 0.92), R: (-0.36, -0.08, 0.93)}, wrist={L: (0.33, -0.15, 0.82), R: (-0.27, -0.3, 1.02)},
             hip={L: (0.09, 0.05, 0.69), R: (-0.09, 0.05, 0.69)}, knee={L: (0.21, -0.15, 0.44), R: (-0.2, -0.06, 0.42)},
             ankle={L: (0.21, -0.04, 0.12), R: (-0.21, 0.17, 0.12)}, toe={L: 14, R: -42})
    put = head(sc, b, hair="HairRed", mouth="smirk", brow=0.9, nose=0.9)
    mask = wrap(blend(ball((0, -0.03, -0.065), (0.1, 0.1, 0.09)), ball((0, 0.015, 0.035), (0.132, 0.145, 0.142)), limb((0, -0.128, 0.032), (0, -0.168, -0.016), 0.015, 0.022), ball((0, -0.095, -0.118), 0.04), k=0.05), 0.014, side((0, 0, -0.012), (0, 0.12, 1)))
    sc.add("Mask", "Accent", put(creased(mask, 0.004, (12, 12, 30))), voxel=0.005, tris=900)
    # The hood: a shell drawn up to a point, open on the face, falling to a mantle.
    shell = blend(ball((0, 0.03, 0.045), (0.17, 0.175, 0.18)), ball((0, 0.13, 0.12), (0.07, 0.09, 0.08)), ball((0, 0.05, -0.12), (0.15, 0.14, 0.1)), k=0.08)
    hood = carve(shell, ball((0, 0.02, 0.02), (0.146, 0.155, 0.156)), ball((0, -0.16, 0.0), (0.112, 0.14, 0.14)), k=0.02)
    sc.add("Hood", "Coat", put(creased(hood, 0.005, (10, 10, 16), 3)), voxel=0.0055, tris=1800)
    sc.add("Fringe", "HairRed", put(locks([[(-0.05, -0.1, 0.15), (-0.01, -0.158, 0.115), (0.045, -0.155, 0.06)], [(0.0, -0.11, 0.155), (0.045, -0.15, 0.115), (0.085, -0.13, 0.055)], [(-0.05, -0.11, 0.15), (-0.06, -0.15, 0.11), (-0.04, -0.158, 0.075)]], [[0.02, 0.022, 0.005]] * 3)), voxel=0.0045, tris=500)
    mantle = blend(ball((0, -0.05, 1.05), (0.25, 0.17, 0.09)), ball((0, -0.06, 1.1), (0.15, 0.13, 0.08)), k=0.06)
    sc.add("Mantle", "Coat", carve(creased(mantle, 0.008, (12, 12, 8), 9), ball((0, -0.05, 0.93), (0.21, 0.13, 0.09)), k=0.02), tris=1300)
    sc.add("Cape", "Coat", skirt((0, -0.02), 1.02, 0.44, 0.19, 0.3, folds=8, amp=0.032, opening=190, sway=(0.03, 0.16), squash=0.75), tris=1900)

    sc.add("Tunic", "LeatherDark", creased(blend(b.torso.grow(0.008), sleeve(b, L, 0.35), sleeve(b, R, 0.35), k=0.02), 0.005), tris=1700)
    for s in (L, R):
        a = b.of(s)
        sc.add(f"Arm{s}", "Linen", creased(b.arm[s].grow(0.002), 0.004, (14, 14, 30)), tris=560)
        for i, t in enumerate((0.5, 0.63, 0.76, 0.89)):
            sc.add(f"Wrap{s}{i}", "Leather", cuff(b, s, t, 0.01, 0.0075), voxel=0.004, tris=140)
        sc.add(f"KneePad{s}", "Leather", wrap(b.leg[s], 0.022, ball(a["knee"] + V(0, -0.05, 0), 0.075)), voxel=0.005, tris=320)
    trousers_low = blend(b.leg[L].grow(0.006), b.leg[R].grow(0.006), keep(b.torso.grow(0.004), side((0, 0, 0.76), (0, 0, 1))), k=0.03)
    sc.add("Trousers", "Cloth", creased(trousers_low, 0.008, (10, 10, 20)), tris=1500)
    boots(sc, b, "LeatherDark")
    belt(sc, b, 0.77, under=b.torso.grow(0.006))
    strap(sc, b, L, "Leather", under=b.torso.grow(0.01), low=0.74)
    pouch(sc, b, -0.1, 0.735, (0.036, 0.026, 0.038))
    pouch(sc, b, 0.12, 0.735, (0.036, 0.026, 0.038))
    for s, along, grip in ((L, (0.0, -0.9, -0.2), (0.25, -0.75, 0.62)), (R, (0.45, -0.8, 0.3), (0.5, -0.25, 0.85))):
        hand, at, axis = fist(b.of(s)["wrist"], along, grip)
        sc.add(f"Hand{s}", "LeatherDark", hand, voxel=0.005, tris=850)
        knife(sc, at, axis, 0.24, f"Knife{s}")
    return sc


def knife(sc, at, axis, length, name):
    """A curved knife through the fist at `at`, its point along `axis`."""
    pose = frame(axis, (0.2, -1, 0.1))
    outline = [(-0.018, 0.0), (0.02, 0.0), (0.026, length * 0.4), (0.018, length * 0.75), (-0.012, length), (-0.012, length * 0.6), (-0.016, length * 0.3)]
    up = turn(90, 0, 0)   # outline's Y becomes the knife's length
    sc.add(name, "Steel", blade(outline, 0.007, 0.5).place((0, 0, 0.055), up).place(at, pose), voxel=0.0035, tris=340)
    sc.add(f"{name}Guard", "Brass", join(box((0, 0, 0.052), (0.036, 0.013, 0.008), 0.005), ball((0, 0, -0.062), 0.017)).place(at, pose), voxel=0.004, tris=260)
    sc.add(f"{name}Grip", "Wood", drum((0, 0, -0.055), (0, 0, 0.05), 0.014, 0.014, 0.004).place(at, pose), voxel=0.004, tris=140)


def aristocrate():
    """Top hat, monocle and waxed moustache; all belly, chin up, cane planted."""
    sc = Sculpture("aristocrate")
    b = Body(build=1.1, belly=0.75, chest=(0, 0.02, 1.08), head=(0, 0.0, 1.45), look=(-8, 0, -10),
             elbow={L: (0.4, 0.08, 1.0), R: (-0.36, -0.02, 0.97)}, wrist={L: (0.25, -0.1, 0.9), R: (-0.3, -0.24, 0.93)},
             ankle={L: (0.15, 0.03, 0.12), R: (-0.13, -0.04, 0.12)}, toe={L: 34, R: -20})
    put = head(sc, b, hair="HairGrey", jaw=1.12, nose=1.25, mouth="set", brow=-0.4)
    sc.add("Hair", "HairGrey", put(blend(cap_of_hair(back=-0.06), *[locks([[(0.13 * s, -0.01, 0.05), (0.15 * s, -0.04, -0.02), (0.145 * s, -0.07, -0.08)]], [[0.025, 0.036, 0.014]]) for s in (L, R)], k=0.02)), voxel=0.005, tris=1000)
    curl = [rope(curve([(0.005 * s, -0.17, -0.048), (0.045 * s, -0.165, -0.058), (0.1 * s, -0.13, -0.046), (0.132 * s, -0.125, -0.006), (0.115 * s, -0.135, 0.012)], 5), list(np.linspace(0.021, 0.005, 21)), k=0.01) for s in (L, R)]
    sc.add("Moustache", "HairGrey", put(blend(*curl, k=0.012)), voxel=0.004, tris=700)
    sc.add("Monocle", "Brass", put(ring((0.053, -0.152, 0.02), 0.043, 0.0065, axis=(0.12, -1, 0))), voxel=0.0035, tris=460)
    sc.add("Chain", "Brass", put(rope(curve([(0.09, -0.14, -0.005), (0.14, -0.13, -0.09), (0.12, -0.12, -0.2)], 6), 0.0045)), voxel=0.003, tris=300)
    top = blend(lathe([(0, 0), (0.137, 0), (0.128, 0.09), (0.142, 0.24), (0.138, 0.25), (0, 0.25)], 0.006),
                bend(lathe([(0, -0.004), (0.215, -0.004), (0.215, 0.004), (0, 0.004)], 0.008), lambda x, y: 0.95 * x * x, 0.06), k=0.02)
    tilt = turn(-6, 7, 0)
    sc.add("Hat", "Felt", put(top.place((0.0, 0.015, 0.1), tilt)), tris=1500)
    sc.add("Ribbon", "Accent", put(wrap(lathe([(0, 0), (0.137, 0), (0.128, 0.09), (0.142, 0.24), (0, 0.25)], 0.006), 0.006, slab((0, 0, 0.045), (0, 0, 1), 0.026)).place((0.0, 0.015, 0.1), tilt)), voxel=0.005, tris=420)

    sc.add("Vest", "Accent", b.torso.grow(0.006), tris=1100)
    ys = [(z, front_of(b.torso, 0, z)) for z in (1.08, 1.01, 0.94, 0.87)]
    sc.add("Buttons", "Brass", join(*[ball((0, y - 0.008, z), (0.014, 0.009, 0.014)) for z, y in ys]), voxel=0.0035, tris=260)
    sc.add("WatchChain", "Brass", rope(curve([(0, front_of(b.torso, 0, 0.94) - 0.01, 0.94), (0.05, front_of(b.torso, 0.05, 0.9) - 0.012, 0.9), (0.11, front_of(b.torso, 0.11, 0.94) - 0.012, 0.94)], 5), 0.006), voxel=0.0035, tris=240)
    sc.add("Cravat", "Linen", blend(ring(b.neck + V(0, -0.008, 0.01), 0.068, 0.024, axis=(0, 0.2, 1), squash=1.2), *[ball((0.035 * s, -0.115, 1.225), (0.036, 0.022, 0.024), turn(0, 14 * s, 0)) for s in (L, R)], ball((0, -0.11, 1.17), (0.036, 0.028, 0.055)), k=0.008), voxel=0.0045, tris=800)
    legs = blend(b.leg[L].grow(0.01), b.leg[R].grow(0.01), keep(b.torso.grow(0.008), side((0, 0, 0.82), (0, 0, 1))), k=0.03)
    sc.add("Trousers", "Khaki", legs, tris=1200)
    boots(sc, b, "LeatherDark")
    open_ = ball((0, -0.24, 1.0), (0.15, 0.2, 0.3))
    coat = blend(carve(b.torso.grow(0.024), open_, k=0.015), sleeve(b, L, seed=1), sleeve(b, R, seed=2), k=0.018)
    sc.add("Coat", "Coat", keep(coat, side((0, 0, 0.82), (0, 0, -1))), tris=2700)
    sc.add("Tails", "Coat", skirt((0, 0.03), 0.9, 0.34, 0.185, 0.22, folds=4, amp=0.02, opening=196, sway=(0, 0.1)), tris=1300)
    collar = wrap(b.torso, 0.04, side((0, 0, 1.13), (0, 0, -1)), slab((0, 0, 1.17), (0, 0.4, 1), 0.06))
    sc.add("Collar", "Fur", carve(collar, open_, k=0.01).bump(lambda P: 0.009 * noise(P, 42, 5), 0.009), voxel=0.005, tris=1500)
    for s in (L, R):
        sc.add(f"Cuff{s}", "Linen", cuff(b, s, 0.84, 0.016, 0.016), voxel=0.005, tris=240)
    hand, at, _ = fist(b.R["wrist"], (0, -0.8, -0.35), (0.02, -0.05, 1))
    sc.add("HandR", "Linen", hand, voxel=0.005, tris=850)
    sc.add("Cane", "LeatherDark", limb(V(at[0], at[1] - 0.02, 0.012), at + V(0, 0, 0.05), 0.014, 0.016), voxel=0.0045, tris=300)
    sc.add("Pommel", "Gold", join(ball(at + V(0, 0, 0.088), 0.034), ring(at + V(0, 0, 0.05), 0.017, 0.008), drum(V(at[0], at[1] - 0.02, 0.0), V(at[0], at[1] - 0.02, 0.05), 0.018, 0.018, 0.003)), voxel=0.004, tris=460)
    hand, _, _ = fist(b.L["wrist"], (-0.75, -0.6, 0), (0, -0.2, 1))
    sc.add("HandL", "Linen", hand, voxel=0.005, tris=850)
    return sc


def contremaitre():
    """Built like a door: rolled sleeves, braces, a miner's helmet; pick on the shoulder."""
    sc = Sculpture("contremaitre")
    b = Body(build=1.2, belly=0.35, chest=(0, 0.0, 1.07), neck=(0, 0.0, 1.24), head=(0, -0.045, 1.4), look=(2, 0, 10),
             shoulder={L: (0.225, 0.01, 1.17), R: (-0.225, 0.01, 1.17)},
             elbow={L: (0.42, 0.06, 0.98), R: (-0.38, -0.07, 1.0)}, wrist={L: (0.27, -0.08, 0.85), R: (-0.3, -0.2, 1.17)},
             ankle={L: (0.17, 0.02, 0.12), R: (-0.17, 0.0, 0.12)}, knee={L: (0.15, -0.03, 0.45), R: (-0.15, -0.04, 0.45)}, toe={L: 26, R: -26})
    put = head(sc, b, hair="HairRed", jaw=1.22, nose=1.3, mouth="set", brow=0.7)
    sc.add("Hair", "HairRed", put(cap_of_hair(back=-0.05)), voxel=0.005, tris=700)
    sc.add("Moustache", "HairRed", put(blend(*[rope(curve([(0.004 * s, -0.17, -0.045), (0.05 * s, -0.16, -0.062), (0.105 * s, -0.115, -0.1), (0.108 * s, -0.105, -0.15)], 6), list(np.interp(np.linspace(0, 1, 19), [0, 0.4, 1], [0.026, 0.032, 0.008])), k=0.01) for s in (L, R)], k=0.012)
                                               .bump(lambda P: 0.003 * np.sin((P[:, 0] + P[:, 2]) * 260), 0.003)), voxel=0.004, tris=900)
    dome = keep(ball((0, 0.015, 0.05), (0.168, 0.182, 0.17)), side((0, 0, 0.062), (0, 0, -1)))
    ridge = keep(ball((0, 0.015, 0.05), (0.022, 0.196, 0.184)), side((0, 0, 0.07), (0, 0, -1)))
    lip = lathe([(0, -0.005), (0.2, -0.005), (0.2, 0.005), (0, 0.005)], 0.007).place((0, 0.0, 0.066), None)
    helm = blend(dome, ridge, lip, k=0.012)
    sc.add("Helmet", "Brass", put(helm.place((0, 0, 0), turn(-5, 0, 0))), tris=1500)
    sc.add("LampRim", "Iron", put(join(drum((0, -0.16, 0.135), (0, -0.215, 0.145), 0.046, 0.05, 0.006), box((0, -0.155, 0.125), (0.03, 0.02, 0.03), 0.005))), voxel=0.004, tris=420)
    sc.add("LampGlow", "Flame", put(ball((0, -0.212, 0.1445), (0.04, 0.014, 0.04))), voxel=0.004, tris=200)

    sc.add("Coat", "Coat", creased(blend(b.torso.grow(0.01), sleeve(b, L, -0.12, 0.016), sleeve(b, R, -0.12, 0.016), k=0.02), 0.007), tris=2700)
    for s in (L, R):
        a = b.of(s)
        sc.add(f"Roll{s}", "Coat", wrap(b.arm[s], 0.026, slab(a["elbow"] + unit(a["shoulder"] - a["elbow"]) * 0.03, a["shoulder"] - a["elbow"], 0.022), ball(a["elbow"], 0.13)), voxel=0.005, tris=360)
        sc.add(f"Arm{s}", "Skin", b.arm[s].grow(0.006), tris=760)
        sc.add(f"Brace{s}", "Leather", wrap(b.torso, 0.026, slab((0.09 * s, 0, 1.0), (1, 0, -0.06 * s), 0.018), side((0, 0, 0.84), (0, 0, -1))), voxel=0.005, tris=560)
        sc.add(f"Wristband{s}", "LeatherDark", cuff(b, s, 0.8, 0.014, 0.024), voxel=0.005, tris=260)
    trousers(sc, b, "Cloth")
    boots(sc, b)
    belt(sc, b, 0.86, 0.026, 0.026, "LeatherDark")
    pouch(sc, b, 0.14, 0.82, (0.046, 0.03, 0.05))
    # A rolled plan and a hammer in the belt.
    sc.add("Plan", "Paper", carve(drum((-0.2, 0.0, 0.72), (-0.25, 0.06, 1.0), 0.026, 0.026, 0.004), drum((-0.248, 0.058, 0.985), (-0.252, 0.062, 1.01), 0.016), k=0.004), voxel=0.004, tris=300)
    hand, at, axis = fist(b.R["wrist"], (-0.05, -0.35, 1), (0.45, -0.9, -0.35), 1.12)
    sc.add("HandR", "Skin", hand, voxel=0.005, tris=950)
    lead = unit(V(0.18, -0.62, -0.42))
    haft = [at + lead * 0.2, at, at - lead * 0.66]
    sc.add("Haft", "Wood", rope(curve(haft, 5), 0.019, k=0.004), voxel=0.0045, tris=360)
    top = at - lead * 0.62
    across = unit(np.cross(lead, V(1, 0, 0.12)))
    head_ = blend(rope(curve([top + across * 0.27 + lead * 0.07, top + across * 0.12 + lead * 0.012, top, top - across * 0.12 + lead * 0.012, top - across * 0.24 + lead * 0.06], 5),
                       list(np.interp(np.linspace(0, 1, 21), [0, 0.3, 0.5, 0.7, 1], [0.005, 0.026, 0.034, 0.028, 0.02]))), box(top, (0.036, 0.04, 0.04), 0.01, frame(lead)), k=0.012)
    sc.add("Pick", "Steel", head_, voxel=0.0045, tris=800)
    hand, _, _ = fist(b.L["wrist"], (-0.8, -0.35, -0.25), (0, -0.3, 1), 1.12)
    sc.add("HandL", "Skin", hand, voxel=0.005, tris=950)
    return sc


def tireuse_():
    """Beret, long braid, patched eye; the long rifle ready across her."""
    sc = Sculpture("tireuse")
    b = Body(build=0.92, bust=0.85, chest=(0, 0.0, 1.08), head=(0.01, -0.04, 1.45), look=(4, 0, -22),
             shoulder={L: (0.185, 0.01, 1.17), R: (-0.185, 0.02, 1.17)},
             elbow={L: (0.33, -0.12, 1.02), R: (-0.34, 0.06, 0.98)}, wrist={L: (0.2, -0.3, 1.1), R: (-0.17, -0.15, 0.93)},
             hip={L: (0.1, 0, 0.78), R: (-0.1, 0, 0.78)}, ankle={L: (0.17, -0.06, 0.12), R: (-0.15, 0.09, 0.12)}, knee={L: (0.15, -0.09, 0.46), R: (-0.13, 0.0, 0.45)}, toe={L: 12, R: -34})
    put = head(sc, b, skin="SkinDark", hair="HairBlack", jaw=0.84, nose=0.62, soft=True, mouth="smirk", brow=0.5, patch=R)
    sc.add("Patch", "LeatherDark", put(blend(ball((-0.053, -0.128, 0.022), (0.042, 0.026, 0.038)), k=0)), voxel=0.004, tris=220)
    sc.add("PatchCord", "LeatherDark", put(wrap(ball((0, 0.015, 0.035), (0.134, 0.147, 0.144)), 0.007, slab((0, 0, 0.055), (0.32, 0, 1), 0.007))), voxel=0.0035, tris=460)
    sc.add("Hair", "HairBlack", put(cap_of_hair(back=-0.11, front=0.0, thick=0.017)), voxel=0.005, tris=1000)
    braid = [(-0.03, 0.15, 1.42), (-0.05, 0.2, 1.3), (-0.06, 0.17, 1.17), (-0.05, 0.175, 1.03), (-0.04, 0.2, 0.9)]
    pts = curve(braid, 4)
    sc.add("Braid", "HairBlack", blend(*[ball(p, (0.04 - 0.0012 * i, 0.034 - 0.001 * i, 0.03), turn(0, 26 * (1 if i % 2 else -1), 0)) for i, p in enumerate(pts)], k=0.008), voxel=0.005, tris=900)
    sc.add("BraidTie", "Brass", ring(pts[-1] + V(0, 0, 0.016), 0.022, 0.009), voxel=0.004, tris=120)
    beret = blend(ball((-0.045, 0.03, 0.165), (0.2, 0.19, 0.066), turn(0, -13, 0)), ball((0, 0.02, 0.115), (0.158, 0.17, 0.07)), ring((0, 0.012, 0.1), 0.15, 0.016, axis=(0.05, 0.2, 1)), k=0.03)
    sc.add("Beret", "Accent", put(creased(beret, 0.006, (10, 10, 10), 2)), tris=1100)
    sc.add("Badge", "Brass", put(ball((0.07, -0.142, 0.135), (0.024, 0.014, 0.028))), voxel=0.0035, tris=120)

    sc.add("Coat", "Coat", keep(creased(blend(b.torso.grow(0.012), sleeve(b, L, 0.75, seed=1), sleeve(b, R, 0.75, seed=2), k=0.018), 0.004), side((0, 0, 0.79), (0, 0, -1))), tris=2600)
    sc.add("Tails", "Coat", skirt((0, 0.0), 0.87, 0.5, 0.135, 0.23, folds=8, amp=0.02, opening=96, sway=(-0.02, 0.06)), tris=1500)
    collar = wrap(blend(b.torso, b.throat, k=0.05), 0.03, slab((0, 0.0, 1.265), (0, 0.35, 1), 0.026))
    sc.add("Collar", "Coat", carve(collar, box((0, -0.2, 1.27), (0.03, 0.2, 0.1)), k=0.01), voxel=0.005, tris=600)
    trousers(sc, b, "Khaki")
    boots(sc, b, "LeatherDark")
    for s in (L, R):
        sc.add(f"Glove{s}", "LeatherDark", cuff(b, s, 0.86, 0.02, 0.03), voxel=0.005, tris=260)
    belt(sc, b, 0.87, under=b.torso.grow(0.008))
    strap(sc, b, L, "Leather", 0.026, 0.026, under=b.torso.grow(0.004), low=0.88)
    zone = b.torso.grow(0.04)
    shots = []
    for i in range(7):
        t = i / 6
        x, z = 0.12 - 0.24 * t, 1.17 - 0.25 * t
        y = front_of(zone, x, z)
        shots.append(limb((x - 0.012, y, z - 0.02), (x + 0.012, y - 0.002, z + 0.022), 0.0095, 0.007))
    sc.add("Cartridges", "Brass", join(*shots), voxel=0.0035, tris=700)
    pouch(sc, b, 0.12, 0.835, (0.04, 0.026, 0.04))

    a, c = V(-0.24, -0.1, 0.86), V(0.3, -0.42, 1.36)
    d = unit(c - a)
    hand, at, _ = fist(b.R["wrist"], (0.3, -0.9, -0.1), d)
    sc.add("HandR", "LeatherDark", hand, voxel=0.005, tris=850)
    hand2, at2, _ = fist(b.L["wrist"], (-0.15, -0.8, 0.3), d)
    sc.add("HandL", "LeatherDark", hand2, voxel=0.005, tris=850)
    d = unit(at2 - at)
    rifle(sc, at, d)
    return sc


def rifle(sc, at, d):
    """A long scoped rifle, gripped at `at`, its muzzle along `d`."""
    pose = frame(d, (0, 0, 1))      # local Z along the barrel, local Y upwards
    def on(x):
        return x.place(at, pose)
    stock = blend(limb((0, -0.012, 0.02), (0, -0.05, -0.12), 0.018, 0.02), box((0, -0.068, -0.23), (0.018, 0.046, 0.1), 0.016, turn(12, 0, 0)), limb((0, 0.0, 0.02), (0, 0.004, 0.42), 0.02, 0.016), k=0.03)
    sc.add("Stock", "Wood", on(stock), voxel=0.0045, tris=900)
    sc.add("Barrel", "Steel", on(join(drum((0, 0.024, 0.0), (0, 0.024, 0.86), 0.0125, 0.0105, 0.002), drum((0, 0.024, 0.82), (0, 0.024, 0.88), 0.018, 0.018, 0.004), box((0, 0.02, 0.05), (0.019, 0.022, 0.075), 0.007), limb((0.02, 0.026, 0.02), (0.052, 0.012, 0.012), 0.007), ball((0.054, 0.01, 0.012), 0.012))), voxel=0.004, tris=900)
    sc.add("Scope", "Brass", on(join(drum((0, 0.07, -0.03), (0, 0.07, 0.17), 0.0145, 0.0145, 0.003), drum((0, 0.07, 0.15), (0, 0.07, 0.2), 0.016, 0.025, 0.004), drum((0, 0.07, -0.06), (0, 0.07, -0.02), 0.022, 0.016, 0.004), box((0, 0.045, 0.03), (0.007, 0.02, 0.01)), box((0, 0.045, 0.12), (0.007, 0.02, 0.01)))), voxel=0.004, tris=800)
    sc.add("Bands", "Brass", on(join(ring((0, 0.012, 0.3), 0.024, 0.006, squash=1.6), ring((0, 0.012, 0.42), 0.022, 0.006, squash=1.6))), voxel=0.004, tris=300)


def sapeur():
    """Steel helmet, goggles, a beard to burn; dynamite across the chest, one stick lit."""
    sc = Sculpture("sapeur")
    b = Body(build=1.12, belly=0.3, chest=(0, 0.0, 1.06), neck=(0, 0.0, 1.22), head=(0, -0.045, 1.39), look=(0, 0, -12),
             shoulder={L: (0.215, 0.01, 1.16), R: (-0.215, 0.01, 1.16)},
             elbow={L: (0.35, 0.05, 0.95), R: (-0.4, -0.02, 1.08)}, wrist={L: (0.3, -0.14, 0.86), R: (-0.38, -0.13, 1.3)},
             ankle={L: (0.17, -0.04, 0.12), R: (-0.16, 0.05, 0.12)}, knee={L: (0.15, -0.08, 0.45), R: (-0.14, -0.02, 0.45)}, toe={L: 20, R: -30})
    put = head(sc, b, hair="HairBlond", jaw=1.12, nose=1.2, mouth="smile", brow=0.45)
    sc.add("Hair", "HairBlond", put(cap_of_hair(back=-0.08)), voxel=0.005, tris=600)
    sc.add("Beard", "HairBlond", put(blend(beard(0.12, 0.115, 1), moustache(0.085, 0.03, 0.021), k=0.004)), voxel=0.005, tris=2000)
    bowl = keep(ball((0, 0.015, 0.06), (0.166, 0.18, 0.15)), side((0, 0, 0.075), (0, 0, -1)))
    lip = bend(lathe([(0, -0.004), (0.235, -0.004), (0.235, 0.004), (0, 0.004)], 0.007), lambda x, y: -1.1 * (x * x + y * y), 0.08).place((0, 0.01, 0.115))
    sc.add("Helmet", "Olive", put(blend(bowl, lip, k=0.02).place((0, 0, 0), turn(-6, 5, 0))), tris=1400)
    # Goggles pushed up on the helmet.
    sc.add("GoggleBand", "Leather", put(wrap(ball((0, 0.015, 0.06), (0.166, 0.18, 0.15)), 0.01, slab((0, 0, 0.135), (0, 0.16, 1), 0.016))), voxel=0.005, tris=500)
    sc.add("Goggles", "Brass", put(join(*[drum((0.048 * s, -0.15, 0.14), (0.05 * s, -0.205, 0.148), 0.044, 0.04, 0.006) for s in (L, R)], limb((-0.02, -0.18, 0.143), (0.02, -0.18, 0.143), 0.01))), voxel=0.0045, tris=700)
    sc.add("GoggleGlass", "Glass", put(join(*[ball((0.05 * s, -0.202, 0.1478), (0.032, 0.012, 0.032)) for s in (L, R)])), voxel=0.004, tris=260)

    sc.add("Coat", "Coat", keep(creased(blend(b.torso.grow(0.016), sleeve(b, L, 0.62, 0.018, 1), sleeve(b, R, 0.62, 0.018, 2), k=0.02), 0.008), side((0, 0, 0.77), (0, 0, -1))), tris=2800)
    sc.add("Hem", "Coat", skirt((0, -0.005), 0.85, 0.66, 0.165, 0.2, folds=9, amp=0.012, opening=20), tris=1000)
    sc.add("Scarf", "Linen", ring(b.neck + V(0, -0.015, 0.01), 0.082, 0.03, axis=(0, 0.25, 1)).bump(lambda P: 0.004 * np.sin(P[:, 0] * 120 + P[:, 2] * 80), 0.004), voxel=0.005, tris=600)
    trousers(sc, b, "Khaki")
    boots(sc, b)
    belt(sc, b, 0.86, 0.024, under=b.torso.grow(0.012), mat="LeatherDark")
    strap(sc, b, L, "LeatherDark", 0.028, 0.03, low=0.88)
    skin_ = b.torso.grow(0.044)
    sticks, caps = [], []
    for i in range(5):
        t = i / 4
        x, z = 0.115 - 0.23 * t, 1.155 - 0.24 * t
        y = front_of(skin_, x, z)
        lean = unit(V(0.62, -0.02, 0.68))
        c = V(x, y - 0.008, z)
        sticks.append(drum(c - lean * 0.052, c + lean * 0.052, 0.0195, 0.0195, 0.004))
        caps.append(rope(curve([c + lean * 0.052, c + lean * 0.08 + V(0.01, -0.01, 0), c + lean * 0.095 + V(0.026, -0.012, -0.012)], 4), 0.0042))
    sc.add("Dynamite", "Accent", join(*sticks), voxel=0.0042, tris=1100)
    sc.add("Fuses", "Rope", join(*caps), voxel=0.003, tris=400)
    pouch(sc, b, 0.14, 0.82, (0.046, 0.03, 0.045))
    for s in (L, R):
        sc.add(f"Gauntlet{s}", "Leather", cuff(b, s, 0.72, 0.028, 0.045), voxel=0.005, tris=360)
    hand, at, axis = fist(b.R["wrist"], (0, -0.35, 1), (0.95, -0.3, 0.25), 1.12)
    sc.add("HandR", "Leather", hand, voxel=0.005, tris=950)
    bundle = [drum(at - axis * 0.095 + o, at + axis * 0.095 + o, 0.0215, 0.0215, 0.004) for o in (V(0, -0.005, 0.02), V(0, 0.02, -0.018), V(0, -0.028, -0.016))]
    sc.add("Bundle", "Accent", join(*bundle), voxel=0.0042, tris=600)
    fuse = [at + axis * 0.095, at + axis * 0.13 + V(0, 0, 0.02), at + axis * 0.15 + V(0, -0.01, 0.07), at + axis * 0.135 + V(0, 0, 0.115)]
    sc.add("LitFuse", "Rope", rope(curve(fuse, 5), 0.006), voxel=0.0035, tris=240)
    sc.add("Spark", "Flame", blend(ball(fuse[-1] + V(0, 0, 0.01), 0.018), *[limb(fuse[-1] + V(0, 0, 0.01), fuse[-1] + V(0.05 * math.cos(a), 0.012 * math.sin(3 * a), 0.01 + 0.05 * math.sin(a)), 0.008, 0.002) for a in np.linspace(0, math.tau, 8)[:-1]], k=0.008), voxel=0.0035, tris=460)
    hand, at, axis = fist(b.L["wrist"], (0, -0.7, -0.6), (0.1, -0.5, 1), 1.12)
    sc.add("HandL", "Leather", hand, voxel=0.005, tris=950)
    # The plunger's little brother: a hammer hanging from the fist.
    sc.add("HammerHaft", "Wood", limb(at + axis * 0.07, at - axis * 0.25, 0.015), voxel=0.0045, tris=220)
    sc.add("Hammer", "Steel", blend(box(at - axis * 0.26, (0.034, 0.075, 0.034), 0.01, frame(axis, (1, 0, 0))), k=0), voxel=0.0045, tris=300)
    return sc


def combattante():
    """Shield up, blade back, mid-stride and shouting."""
    sc = Sculpture("combattante")
    b = Body(build=1.05, bust=0.9, pelvis=(0, 0.0, 0.76), chest=(0.0, -0.04, 1.04), neck=(0, -0.05, 1.2), head=(0.01, -0.11, 1.375), look=(2, 0, 12),
             shoulder={L: (0.195, -0.08, 1.13), R: (-0.195, 0.02, 1.14)},
             elbow={L: (0.32, -0.2, 0.98), R: (-0.4, 0.06, 1.22)}, wrist={L: (0.2, -0.34, 1.0), R: (-0.36, 0.0, 1.44)},
             hip={L: (0.1, 0, 0.74), R: (-0.1, 0, 0.74)}, knee={L: (0.19, -0.2, 0.46), R: (-0.17, 0.03, 0.42)}, ankle={L: (0.19, -0.19, 0.12), R: (-0.21, 0.22, 0.12)}, toe={L: 10, R: -40})
    put = head(sc, b, skin="SkinTan", hair="HairRed", jaw=0.9, nose=0.68, soft=True, mouth="shout", brow=1.0)
    sc.add("Scar", "Lips", put(limb((0.078, -0.118, 0.0), (0.092, -0.098, -0.06), 0.006, 0.004)), voxel=0.003, tris=80)
    crest = [(0, -0.09, 0.17), (0, -0.02, 0.21), (0, 0.08, 0.2), (0, 0.16, 0.12), (0, 0.19, 0.0), (0, 0.22, -0.13), (0.02, 0.26, -0.25)]
    pts = curve(crest, 4)
    mane = blend(cap_of_hair(back=-0.08, thick=0.012), rope(pts, list(np.interp(np.linspace(0, 1, len(pts)), [0, 0.25, 0.7, 1], [0.03, 0.055, 0.045, 0.008])), k=0.02), k=0.03)
    sc.add("Hair", "HairRed", put(mane.bump(lambda P: 0.005 * np.sin((P[:, 0] * 1.0 + 0.2 * P[:, 2]) * 260), 0.005)), voxel=0.005, tris=1700)
    sc.add("Headband", "Accent", put(wrap(ball((0, 0.015, 0.035), (0.136, 0.149, 0.146)), 0.012, slab((0, 0, 0.105), (0, 0.18, 1), 0.017))), voxel=0.005, tris=460)

    sc.add("Tunic", "Coat", creased(blend(b.torso.grow(0.008), sleeve(b, L, 0.1, seed=1), sleeve(b, R, 0.1, seed=2), k=0.018), 0.005), tris=2100)
    sc.add("Skirt", "Coat", skirt((0, 0.0), 0.8, 0.5, 0.145, 0.25, folds=10, amp=0.026, opening=30, facing=-60, sway=(-0.02, 0.05)), tris=1600)
    plateA = wrap(b.torso, 0.028, slab((0, 0, 1.05), (0, 0, 1), 0.125))
    lines = [ring((0, 0, z), 0.2, 0.004, squash=1) for z in ()]
    ribs = join(*[slab((0, 0, z), (0, 0, 1), 0.0035) for z in (0.965, 1.005)])
    sc.add("Cuirass", "Leather", carve(plateA, ribs, *lines, k=0.008), voxel=0.0055, tris=1500)
    sc.add("CuirassTrim", "Brass", join(wrap(b.torso, 0.034, slab((0, 0, 0.93), (0, 0, 1), 0.01)), wrap(b.torso, 0.034, slab((0, 0, 1.165), (0, 0, 1), 0.009), ball((0, -0.05, 1.16), 0.21))), voxel=0.005, tris=900)
    for s in (L, R):
        sc.add(f"Arm{s}", "SkinTan", b.arm[s], tris=650)
        sc.add(f"Bracer{s}", "Leather", cuff(b, s, 0.55, 0.018, 0.055), voxel=0.005, tris=400)
        sc.add(f"BracerTrim{s}", "Brass", join(cuff(b, s, 0.3, 0.024, 0.008), cuff(b, s, 0.8, 0.024, 0.008)), voxel=0.0045, tris=360)
    sh = b.R["shoulder"]
    tiers = [keep(ball(sh + V(-0.012 - 0.024 * i, 0.0, 0.012 - 0.042 * i), 0.108 - 0.004 * i), side(sh + V(0, 0, -0.012 - 0.05 * i), (0.35, 0, -1))) for i in range(3)]
    sc.add("Pauldron", "Steel", join(*tiers), voxel=0.005, tris=1100)
    sc.add("PauldronStud", "Brass", ball(sh + V(-0.06, -0.075, 0.055), 0.02), voxel=0.004, tris=100)
    legs = blend(b.leg[L].grow(0.006), b.leg[R].grow(0.006), keep(b.torso.grow(0.004), side((0, 0, 0.8), (0, 0, 1))), k=0.03)
    sc.add("Trousers", "Cloth", creased(legs, 0.007), tris=1400)
    boots(sc, b)
    for s in (L, R):
        a = b.of(s)
        sc.add(f"Greave{s}", "Steel", wrap(blend(b.leg[s], b.boot[s], k=0.02), 0.014, ball(a["knee"] + V(0, -0.045, -0.02), (0.075, 0.08, 0.1))), voxel=0.005, tris=460)
    belt(sc, b, 0.83, 0.026, 0.026, "LeatherDark", "Brass", under=b.torso.grow(0.008))

    hand, at, _ = fist(b.R["wrist"], (0.05, -0.1, 1), (0.35, -0.55, 0.35))
    sc.add("HandR", "SkinTan", hand, voxel=0.005, tris=850)
    d = unit(V(-0.05, 0.45, 0.85))
    sword(sc, at, d)
    # The round shield, boss and rim, a chevron painted on it: hers by name.
    face = unit(V(0.12, -1, 0.1))
    at = b.L["wrist"] + face * 0.05 + V(0.02, 0, 0.0)
    pose = frame(face)
    dish = keep(ball((0, 0, -0.34), 0.4), drum((0, 0, -0.05), (0, 0, 0.1), 0.235, 0.235, 0.004))
    dish = carve(dish, ball((0, 0, -0.368), 0.4), k=0.004)
    grain = join(*[box((x, 0, 0.055), (0.003, 0.3, 0.04)) for x in (-0.14, -0.07, 0.0, 0.07, 0.14)])
    sc.add("Shield", "Wood", carve(dish, grain, k=0.006).place(at, pose), voxel=0.005, tris=1100)
    sc.add("ShieldRim", "Steel", join(ring((0, 0, -0.013), 0.235, 0.0165), keep(ball((0, 0, 0.03), (0.07, 0.07, 0.055)), side((0, 0, 0.03), (0, 0, -1))), ring((0, 0, 0.055), 0.07, 0.009),
                                      *[ball((0.19 * math.cos(a), 0.19 * math.sin(a), 0.018), 0.012) for a in np.linspace(0, math.tau, 9)[:-1]]).place(at, pose), voxel=0.005, tris=1500)
    shell = keep(ball((0, 0, -0.34), 0.406), drum((0, 0, -0.05), (0, 0, 0.1), 0.215, 0.215, 0.0))
    for i, y in enumerate((-0.12, 0.03)):
        chev = plate([(-0.24, y - 0.06), (0, y + 0.08), (0.24, y - 0.06), (0.24, y - 0.01), (0, y + 0.13), (-0.24, y - 0.01)], 0.2)
        sc.add(f"Chevron{i}", "Coat", carve(keep(shell, chev, k=0.003), ball((0, 0, 0.03), 0.078), k=0.003).place(at, pose), voxel=0.0045, tris=400)
    return sc


def sword(sc, at, d):
    pose = frame(d, (1, 0, 0))
    up = turn(90, 0, 0)
    outline = [(-0.024, 0.0), (0.024, 0.0), (0.03, 0.2), (0.042, 0.38), (0.03, 0.47), (0.0, 0.55), (-0.016, 0.45), (-0.02, 0.2)]
    steel = blade(outline, 0.0095, 0.42)
    steel = carve(steel, *[limb((0.0, 0.03, 0.0125 * s), (0.008, 0.36, 0.0125 * s), 0.0065) for s in (L, R)], k=0.006)
    sc.add("Blade", "Steel", steel.place((0, 0, 0.062), up).place(at, pose), voxel=0.0038, tris=800)
    sc.add("Guard", "Brass", join(box((0, 0, 0.06), (0.075, 0.016, 0.011), 0.008), ball((0, 0, -0.075), 0.023)).place(at, pose), voxel=0.004, tris=400)
    sc.add("Grip", "LeatherDark", drum((0, 0, -0.065), (0, 0, 0.055), 0.0165, 0.0165, 0.004).place(at, pose), voxel=0.004, tris=160)


def guerisseuse():
    """Kerchief and apron over a long robe; a glowing phial held up, herbs at the belt."""
    sc = Sculpture("guerisseuse")
    b = Body(build=0.95, bust=0.9, chest=(0, 0.0, 1.06), neck=(0, 0.0, 1.22), head=(0, -0.045, 1.4), look=(6, 0, -14),
             shoulder={L: (0.18, 0.01, 1.15), R: (-0.18, 0.01, 1.15)},
             elbow={L: (0.32, 0.0, 0.95), R: (-0.33, -0.1, 1.0)}, wrist={L: (0.2, -0.19, 0.91), R: (-0.27, -0.24, 1.18)},
             ankle={L: (0.12, -0.06, 0.12), R: (-0.12, 0.02, 0.12)})
    put = head(sc, b, hair="HairBlond", jaw=0.88, nose=0.62, soft=True, mouth="smile", brow=-0.1)
    sc.add("Hair", "HairBlond", put(blend(cap_of_hair(back=-0.03, front=-0.012, thick=0.02),
                                         *[locks([[(0.1 * s, -0.09, 0.11), (0.142 * s, -0.06, 0.02), (0.14 * s, -0.05, -0.09)]], [[0.02, 0.026, 0.01]]) for s in (L, R)], k=0.015)), voxel=0.0045, tris=1100)
    veil = blend(ball((0, 0.03, 0.055), (0.165, 0.17, 0.162)), ball((0, 0.12, -0.09), (0.13, 0.08, 0.14)), k=0.07)
    veil = keep(carve(veil, ball((0, -0.2, 0.0), (0.2, 0.17, 0.16)), k=0.02), side((0, -0.07, 0.1), (0, -0.75, -0.65)), k=0.015)
    sc.add("Kerchief", "Linen", put(creased(veil, 0.006, (12, 12, 8), 4)), tris=1300)
    # A red cross is the one emblem a healer could wear; hers is a painted leaf instead.
    sc.add("Leaf", "Leaf", put(ball((0, -0.112, 0.162), (0.017, 0.012, 0.028))), voxel=0.0035, tris=100)

    robe = skirt((0, 0.0), 0.86, 0.045, 0.14, 0.31, folds=11, amp=0.034, sway=(0.0, 0.0), squash=0.97, flare=1.05)
    sc.add("Robe", "Coat", blend(robe, keep(b.torso.grow(0.013), side((0, 0, 0.8), (0, 0, -1))), k=0.03), tris=3400)
    for s in (L, R):
        a = b.of(s)
        end = a["wrist"] + (a["wrist"] - a["elbow"]) * -0.08
        bell = drum(a["elbow"] + (a["wrist"] - a["elbow"]) * 0.1, end, 0.058, 0.088, 0.008)
        bell = carve(bell, drum(a["elbow"] + (a["wrist"] - a["elbow"]) * 0.55, a["wrist"] + (a["wrist"] - a["elbow"]) * 0.1, 0.03, 0.08), k=0.01)
        sc.add(f"Sleeve{s}", "Coat", creased(blend(b.arm[s].grow(0.012) if s else None, bell, k=0.03) if False else blend(keep(b.arm[s].grow(0.012), side(a["elbow"] + (a["wrist"] - a["elbow"]) * 0.4, a["wrist"] - a["elbow"])), bell, k=0.03), 0.005), tris=900)
        sc.add(f"Arm{s}", "Linen", b.arm[s], tris=300)
        sc.add(f"SleeveHem{s}", "Linen", ring(end, 0.084, 0.0085, axis=a["wrist"] - a["elbow"]), voxel=0.0045, tris=260)
    sc.add("Hem", "Linen", keep(skirt((0, 0.0), 0.86, 0.04, 0.14, 0.316, folds=11, amp=0.034, sway=(0.0, 0.0), squash=0.97, flare=1.05, thick=0.015), side((0, 0, 0.085), (0, 0, 1))), voxel=0.0055, tris=1100)
    apron = keep(skirt((0, 0.0), 0.86, 0.2, 0.156, 0.305, folds=11, amp=0.03, sway=(0.0, 0.0), squash=0.97, flare=1.05), box((0, -0.3, 0.55), (0.135, 0.3, 0.4)))
    bib = wrap(b.torso, 0.024, box((0, -0.2, 0.98), (0.085, 0.2, 0.13)))
    sc.add("Apron", "Linen", blend(apron, bib, k=0.01), voxel=0.0055, tris=1700)
    sc.add("ApronLeaf", "Leaf", join(*[ball((0.03 * s, front_of(b.torso, 0, 1.03) - 0.034, 1.045 + 0.0 * s), (0.015, 0.009, 0.036), turn(0, 38 * s, 0)) for s in (L, R)], limb((0, front_of(b.torso, 0, 0.99) - 0.032, 0.975), (0, front_of(b.torso, 0, 1.07) - 0.032, 1.08), 0.006)), voxel=0.0035, tris=300)
    belt(sc, b, 0.86, 0.018, 0.034, "Leather")
    boots(sc, b)
    pouch(sc, b, -0.13, 0.81, (0.045, 0.03, 0.05))
    herbs = []
    for i in range(7):
        a = i / 6 - 0.5
        herbs.append(rope([(0.16, -0.12, 0.84), (0.16 + 0.05 * a, -0.15, 0.76), (0.16 + 0.12 * a, -0.16, 0.68 + 0.03 * abs(a))], [0.01, 0.016, 0.005]))
    sc.add("Herbs", "Leaf", blend(*herbs, k=0.004), voxel=0.0045, tris=700)
    sc.add("HerbTie", "Rope", ring((0.16, -0.132, 0.805), 0.018, 0.008), voxel=0.004, tris=120)

    hand, at, axis = fist(b.R["wrist"], (0.1, -0.55, 0.8), (0.1, -0.15, 1))
    sc.add("HandR", "Skin", hand, voxel=0.005, tris=900)
    base = at + V(0.0, 0, 0.0)
    sc.add("Phial", "Glass", lathe([(0, 0.05), (0.016, 0.05), (0.052, 0.088), (0.056, 0.118), (0.036, 0.152), (0.015, 0.166), (0.015, 0.2), (0.02, 0.206), (0, 0.206)], 0.003).place(base), voxel=0.004, tris=600)
    sc.add("Elixir", "Potion", lathe([(0, 0.055), (0.018, 0.058), (0.05, 0.09), (0.053, 0.118), (0.044, 0.136), (0, 0.136)], 0.0058).place(base), voxel=0.004, tris=400)
    sc.add("Cork", "Wood", drum((0, 0, 0.2), (0, 0, 0.226), 0.014, 0.016, 0.003).place(base), voxel=0.0035, tris=80)
    sc.add("PhialNeck", "Glass", drum((0, 0, -0.05), (0, 0, 0.05), 0.013, 0.013, 0.003).place(base), voxel=0.004, tris=80)
    hold, on = palm(b.L["wrist"], (-0.55, -0.75, 0.05), (0, -0.1, 1))
    sc.add("HandL", "Skin", hold, voxel=0.005, tris=900)
    bowl = lathe([(0, 0.0), (0.03, 0.0), (0.062, 0.03), (0.07, 0.066), (0.06, 0.066), (0.05, 0.034), (0, 0.02)], 0.004)
    sc.add("Mortar", "Stone", bowl.place(on + V(-0.01, -0.015, 0.0)), voxel=0.0045, tris=500)
    sc.add("Pestle", "Wood", limb(on + V(-0.02, -0.02, 0.035), on + V(0.05, 0.02, 0.13), 0.018, 0.011), voxel=0.0045, tris=160)
    sc.add("Paste", "Leaf", ball(on + V(-0.01, -0.015, 0.045), (0.05, 0.05, 0.014)), voxel=0.0045, tris=100)
    return sc


def pretre():
    """Broad flat hat, cassock and stole; a book open, a censer swinging its ember."""
    sc = Sculpture("pretre")
    b = Body(build=1.0, chest=(0, 0.01, 1.08), head=(0, -0.03, 1.45), look=(8, 0, 12),
             elbow={L: (0.33, -0.02, 0.98), R: (-0.36, -0.03, 1.0)}, wrist={L: (0.19, -0.22, 1.0), R: (-0.36, -0.25, 1.08)},
             ankle={L: (0.11, -0.03, 0.12), R: (-0.11, 0.0, 0.12)})
    put = head(sc, b, skin="SkinDark", hair="HairGrey", jaw=1.0, nose=1.15, mouth="set", brow=0.3)
    sc.add("Hair", "HairGrey", put(cap_of_hair(back=-0.06)), voxel=0.005, tris=600)
    sc.add("Beard", "HairGrey", put(blend(beard(0.16, 0.085, 2), moustache(0.06, 0.03, 0.016), k=0.004)), voxel=0.005, tris=1800)
    hat = blend(lathe([(0, 0), (0.142, 0), (0.138, 0.055), (0.11, 0.09), (0, 0.098)], 0.008), bend(lathe([(0, -0.004), (0.27, -0.004), (0.27, 0.004), (0, 0.004)], 0.0075), lambda x, y: 1.0 * x * x, 0.09), k=0.02)
    sc.add("Hat", "Felt", put(hat.place((0, 0.015, 0.1), turn(-5, 0, 0))), tris=1500)
    sc.add("Ribbon", "Accent", put(wrap(lathe([(0, 0), (0.142, 0), (0.138, 0.055), (0.11, 0.09), (0, 0.098)], 0.008), 0.006, slab((0, 0, 0.034), (0, 0, 1), 0.017)).place((0, 0.015, 0.1), turn(-5, 0, 0))), voxel=0.005, tris=420)

    robe = skirt((0, 0.0), 0.9, 0.04, 0.15, 0.295, folds=10, amp=0.032, sway=(0.0, 0.0), squash=0.97, flare=1.1)
    sc.add("Robe", "Coat", blend(robe, keep(b.torso.grow(0.014), side((0, 0, 0.84), (0, 0, -1))), k=0.03), tris=3200)
    for s in (L, R):
        a = b.of(s)
        along = a["wrist"] - a["elbow"]
        bell = carve(drum(a["elbow"] + along * 0.05, a["wrist"] - along * 0.06, 0.06, 0.095, 0.008), drum(a["elbow"] + along * 0.5, a["wrist"] + along * 0.1, 0.03, 0.088), k=0.01)
        sc.add(f"Sleeve{s}", "Coat", creased(blend(keep(b.arm[s].grow(0.013), side(a["elbow"] + along * 0.4, along)), bell, k=0.03), 0.006), tris=950)
        sc.add(f"SleeveHem{s}", "Gold", ring(a["wrist"] - along * 0.06, 0.091, 0.0085, axis=along), voxel=0.0045, tris=260)
        sc.add(f"Arm{s}", "Linen", b.arm[s], tris=300)
    # The stole: two bands down the front, gold-ended.
    under = join(b.torso.grow(0.004), Shape(lambda P: skirt((0, 0.0), 0.92, 0.3, 0.16, 0.268, folds=10, amp=0.02, sway=(0, 0.0), squash=0.97, flare=1.1, thick=0.016)(P), (-0.3, -0.3, 0.3), (0.3, 0.3, 0.92)))
    for s in (L, R):
        band = keep(under.grow(0.018), slab((0.085 * s, 0, 0.8), (1, 0, -0.05 * s), 0.036), side((0, -0.03, 0), (0, 1, 0)), slab((0, 0, 0.8), (0, 0, 1), 0.44))
        sc.add(f"Stole{s}", "Accent", keep(band, side((0, 0, 0.42), (0, 0, -1)), k=0.003), voxel=0.0055, tris=1000)
        sc.add(f"StoleEnd{s}", "Gold", keep(band.grow(0.003), side((0, 0, 0.42), (0, 0, 1)), k=0.003), voxel=0.0055, tris=360)
    yoke = wrap(blend(b.torso, b.throat, k=0.05), 0.026, slab((0, 0.02, 1.235), (0, 0.55, 1), 0.026))
    sc.add("StoleNeck", "Accent", yoke, voxel=0.0055, tris=600)
    sc.add("Collar", "Linen", ring(b.neck + V(0, -0.006, 0.03), 0.062, 0.015, axis=(0, 0.2, 1), squash=1.5), voxel=0.0045, tris=360)
    y = front_of(b.torso, 0, 1.03) - 0.03
    sc.add("Amulet", "Gold", join(ring((0, y, 1.0), 0.034, 0.0085, axis=(0, -1, 0.1)), ball((0, y, 1.0), (0.018, 0.012, 0.018)), *[limb((0.034 * math.cos(a), y, 1.0 + 0.034 * math.sin(a)), (0.052 * math.cos(a), y, 1.0 + 0.052 * math.sin(a)), 0.006, 0.003) for a in np.linspace(0, math.tau, 9)[:-1]]), voxel=0.0035, tris=600)
    belt(sc, b, 0.9, 0.014, 0.03, "Rope", None)
    boots(sc, b)

    hold, on = palm(b.L["wrist"], (-0.5, -0.8, 0.05), (0, -0.3, 1))
    sc.add("HandL", "SkinDark", hold, voxel=0.005, tris=900)
    open_ = turn(-32, 0, 14)
    here = on + V(-0.02, -0.03, 0.035)
    leaves = blend(*[ball((0.055 * s, 0, 0.0), (0.062, 0.078, 0.022)) for s in (L, R)], k=0.0)
    leaves = keep(leaves, box((0, 0, 0.01), (0.105, 0.072, 0.03), 0.003), k=0.004)
    rows = join(*[box((0.052 * s, y_, 0.024), (0.034, 0.0035, 0.008)) for s in (L, R) for y_ in (-0.042, -0.024, -0.006, 0.012, 0.03)])
    sc.add("Pages", "Paper", carve(leaves, rows, k=0.003).place(here, open_), voxel=0.0036, tris=900)
    sc.add("Cover", "Leather", box((0, 0, -0.018), (0.116, 0.084, 0.0075), 0.004).place(here, open_), voxel=0.0042, tris=220)

    hand, at, _ = fist(b.R["wrist"], (-0.05, -0.9, 0.2), (1, 0, 0))
    sc.add("HandR", "SkinDark", hand, voxel=0.005, tris=900)
    pot = at + V(0.02, -0.03, -0.4)
    sc.add("Chains", "Brass", join(*[limb(at, pot + V(0.045 * math.cos(a), 0.045 * math.sin(a), 0.06), 0.0055) for a in (0.5, 2.6, 4.7)], ring(at + V(0, 0, 0.0), 0.022, 0.006, axis=(1, 0, 0))), voxel=0.0036, tris=600)
    sc.add("Censer", "Gold", join(lathe([(0, -0.075), (0.03, -0.075), (0.022, -0.058), (0.056, -0.025), (0.062, 0.004), (0.054, 0.014), (0, 0.014)], 0.004), lathe([(0, 0.032), (0.052, 0.032), (0.036, 0.066), (0.012, 0.086), (0.012, 0.1), (0, 0.108)], 0.004),
                                  *[limb((0.05 * math.cos(a), 0.05 * math.sin(a), 0.0), (0.048 * math.cos(a), 0.048 * math.sin(a), 0.045), 0.006) for a in np.linspace(0, math.tau, 7)[:-1]]).place(pot), voxel=0.004, tris=1200)
    sc.add("Coal", "Ember", ball(pot + V(0, 0, 0.022), (0.042, 0.042, 0.016)), voxel=0.004, tris=160)
    return sc


def guardian():
    """The Guardian: an idol of black stone, split by the fire inside it."""
    sc = Sculpture("guardian", voxel=0.008)
    b = Body(build=1.0, pelvis=(0, 0.05, 0.92), chest=(0, -0.05, 1.4), neck=(0, -0.12, 1.62), head=(0, -0.28, 1.68), look=(6, 0, 8),
             shoulder={L: (0.38, -0.04, 1.55), R: (-0.38, -0.04, 1.55)}, elbow={L: (0.58, -0.06, 1.17), R: (-0.56, 0.02, 1.2)}, wrist={L: (0.5, -0.33, 0.93), R: (-0.47, -0.27, 1.12)},
             hip={L: (0.16, 0.04, 0.88), R: (-0.16, 0.04, 0.88)}, knee={L: (0.24, -0.12, 0.52), R: (-0.24, -0.02, 0.5)}, ankle={L: (0.25, -0.04, 0.12), R: (-0.25, 0.12, 0.12)})
    J = b.p

    def stone(shape, seed, plate_=6.5, crack=0.013, chip=0.014):
        """Rock: broken into plates, each a little proud or sunk, chipped along the joints."""
        def f(P):
            joint, who, tilt = cells(P + 0.03 * np.stack([noise(P, 5, seed + 9), noise(P, 5, seed + 10), noise(P, 5, seed + 11)], axis=1), plate_, seed, 0.9)
            heave = (who - 0.5) * chip
            split = np.clip(1 - joint / crack, 0, 1) * 0.022
            return shape(P) - heave + split - 0.003 * noise(P, 30, seed)
        return Shape(f, shape.lo - 0.02, shape.hi + 0.02)

    torso = blend(ball((0, -0.03, 1.43), (0.34, 0.24, 0.24)), box((0, -0.03, 1.48), (0.34, 0.17, 0.13), 0.08), ball((0, 0.03, 1.14), (0.19, 0.16, 0.18)), ball((0, 0.05, 0.93), (0.23, 0.17, 0.13)), ball((0, 0.13, 1.56), (0.24, 0.16, 0.15)), k=0.09)
    core = ball((0, -0.24, 1.36), (0.1, 0.09, 0.12))
    sc.add("Torso", "Obsidian", carve(stone(torso, 1), core, k=0.03), tris=5200)
    sc.add("Heart", "Ember", ball((0, -0.17, 1.36), (0.085, 0.075, 0.105)), tris=360)
    sc.add("Magma", "Ember", torso.grow(-0.016), voxel=0.012, tris=1300)
    # Gold plaques of the temple that made it: a breastplate round the heart, a girdle.
    sun = [(math.cos(i * math.tau / 32) * (0.165 if i % 4 else 0.215), math.sin(i * math.tau / 32) * (0.165 if i % 4 else 0.215)) for i in range(32)]
    disc = plate(sun, 0.2, 0.004)
    sc.add("Sun", "Gold", carve(keep(torso.grow(0.03), disc.place((0, -0.3, 1.36), frame((0, -1, 0.06)))), drum((0, -0.6, 1.36), (0, 0.1, 1.36), 0.115), side((0, 0.0, 0), (0, -1, 0)), k=0.008), voxel=0.007, tris=1100)
    sc.add("Girdle", "Gold", wrap(torso, 0.028, slab((0, 0, 0.97), (0, 0.06, 1), 0.035)), voxel=0.007, tris=900)
    loin = blend(box((0, -0.18, 0.74), (0.11, 0.02, 0.2), 0.015, turn(-6, 0, 0)), box((0, 0.24, 0.72), (0.13, 0.02, 0.21), 0.015, turn(7, 0, 0)), k=0)
    sc.add("Loincloth", "Wine", loin.bump(lambda P: 0.012 * np.sin(P[:, 0] * 48) * np.clip((0.95 - P[:, 2]) * 3, 0, 1), 0.013), voxel=0.007, tris=800)
    sc.add("LoinGlyph", "Gold", join(ring((0, -0.212, 0.72), 0.05, 0.01, axis=(0, -1, 0)), box((0, -0.2, 0.58), (0.1, 0.02, 0.014), 0.005, turn(-6, 0, 0))), voxel=0.006, tris=460)

    for s in (L, R):
        sh, el, wr = V(J["shoulder"][s]), V(J["elbow"][s]), V(J["wrist"][s])
        hip, kn, an = V(J["hip"][s]), V(J["knee"][s]), V(J["ankle"][s])
        arm = blend(ball(sh, 0.15), limb(sh, el, 0.115, 0.1), k=0.05)
        fore = blend(limb(el, wr, 0.105, 0.125), ball(el, 0.1), k=0.05)
        sc.add(f"UpperArm{s}", "Obsidian", stone(arm, 5 + s), tris=1700)
        sc.add(f"ForeArm{s}", "Obsidian", stone(fore, 9 + s), tris=1700)
        sc.add(f"ArmFire{s}", "Ember", join(arm.grow(-0.016), fore.grow(-0.016)), voxel=0.012, tris=600)
        sc.add(f"Bracelet{s}", "Gold", wrap(fore, 0.022, slab(el + (wr - el) * 0.72, wr - el, 0.032)), voxel=0.007, tris=500)
        # Shoulders: carved blocks with a spiral cut in them.
        cap = keep(ball(sh + V(0.03 * s, 0, 0.03), (0.2, 0.2, 0.18)), side(sh + V(0, 0, 0.0), (-0.45 * s, 0, -1)))
        coil = join(*[ring(sh + V(0.15 * s, -0.06, 0.12), r, 0.011, axis=(0.75 * s, -0.35, 0.65)) for r in (0.03, 0.065, 0.1)])
        sc.add(f"Pauldron{s}", "Armor", carve(stone(cap, 13 + s, 5, 0.008, 0.008), Shape(lambda P, c=coil: c(P) - 0.006, coil.lo - 0.01, coil.hi + 0.01), k=0.008), tris=1500)
        leg = blend(limb(hip, kn, 0.14, 0.105), limb(kn, an, 0.115, 0.14), k=0.05)
        foot = keep(blend(ball((an[0], an[1] - 0.02, 0.08), (0.13, 0.15, 0.1)), ball((an[0] + 0.02 * s, an[1] - 0.14, 0.055), (0.12, 0.11, 0.07)), k=0.05), side((0, 0, 0.004), (0, 0, -1)))
        toes = [slab((an[0] + 0.02 * s + x, 0, 0), (1, 0.1 * s, 0), 0.006) for x in (-0.04, 0.04)]
        foot = carve(foot, *[keep(t, side((0, an[1] - 0.15, 0), (0, 1, 0))) for t in toes], k=0.012)
        sc.add(f"Leg{s}", "Obsidian", stone(blend(leg, foot, k=0.04), 17 + s), tris=2300)
        sc.add(f"LegFire{s}", "Ember", leg.grow(-0.018), voxel=0.012, tris=400)
        sc.add(f"Anklet{s}", "Gold", wrap(leg, 0.022, slab(an + V(0, 0, 0.09), (0, 0, 1), 0.024)), voxel=0.007, tris=400)
        sc.add(f"Knee{s}", "Armor", stone(keep(ball(kn + V(0, -0.045, 0.01), (0.105, 0.09, 0.115)), side(kn + V(0, 0.0, 0), (0, 1, 0))), 21 + s, 5, 0.006, 0.006), tris=560)
        # Great blunt hands.
        grip = (0.1, -0.35, 1) if s == R else (-0.75, -0.35, -0.2)
        hand, at, axis = fist(wr, wr - el, grip, 2.1)
        sc.add(f"Hand{s}", "Obsidian", stone(hand, 25 + s, 8, 0.008, 0.008), voxel=0.007, tris=1900)
        if s == R:
            glaive(sc, at)

    # The mask: a jaguar god's face, brow and fangs, eyes burning, horns swept back.
    def put(x):
        return x.place(b.head_at, b.look, 1.32)
    skull = blend(ball((0, 0.03, 0.03), (0.15, 0.16, 0.15)), box((0, -0.06, -0.02), (0.115, 0.1, 0.12), 0.045), box((0, -0.15, -0.045), (0.075, 0.06, 0.05), 0.03), k=0.05)
    skull = carve(skull, *[ball((0.062 * s, -0.17, 0.035), (0.042, 0.05, 0.022), turn(0, -20 * s, 0)) for s in (L, R)], box((0, -0.19, -0.1), (0.075, 0.09, 0.02), 0.01), k=0.015)
    brow = blend(*[limb((0.012 * s, -0.165, 0.058), (0.125 * s, -0.105, 0.105), 0.027, 0.02) for s in (L, R)], k=0.02)
    jaw = box((0, -0.1, -0.135), (0.085, 0.09, 0.024), 0.02)
    sc.add("Skull", "Armor", put(stone(blend(skull, brow, jaw, k=0.02), 31, 7, 0.006, 0.006)), voxel=0.007, tris=3400)
    sc.add("Eyes", "Ember", put(join(*[ball((0.062 * s, -0.128, 0.035), (0.034, 0.02, 0.018)) for s in (L, R)])), voxel=0.005, tris=300)
    sc.add("Maw", "Ember", put(box((0, -0.12, -0.1), (0.06, 0.06, 0.016), 0.006)), voxel=0.006, tris=160)
    fangs = [limb((x, -0.195, -0.085), (x * 0.96, -0.205, -0.085 - h), 0.012, 0.002) for x, h in ((-0.055, 0.06), (0.055, 0.06), (-0.022, 0.026), (0.022, 0.026))]
    fangs += [limb((x, -0.185, -0.12), (x, -0.195, -0.12 + h), 0.01, 0.002) for x, h in ((-0.038, 0.034), (0.038, 0.034))]
    sc.add("Fangs", "Bone", put(join(*fangs)), voxel=0.0045, tris=460)
    horns = []
    for s in (L, R):
        path = curve([(0.1 * s, 0.0, 0.1), (0.2 * s, 0.02, 0.17), (0.28 * s, 0.03, 0.29), (0.25 * s, -0.02, 0.42)], 6)
        horns.append(rope(path, list(np.linspace(0.048, 0.006, len(path))), k=0.01))
    ridged = join(*horns).bump(lambda P: 0.005 * np.sin(norm(P - V(0, 0, 0)) * 120), 0.005)
    sc.add("Horns", "Bone", put(ridged), voxel=0.007, tris=1500)
    crown = [plate([(-0.022, 0), (0.022, 0), (0.017, h), (0, h + 0.025), (-0.017, h)], 0.009, 0.003).place((x, -0.115 + abs(x) * 0.55, 0.115), turn(76, 0, 0) @ turn(0, 0, -x * 170)) for x, h in ((0, 0.12), (0.055, 0.095), (-0.055, 0.095))]
    sc.add("Crest", "Gold", put(join(*crown)), voxel=0.005, tris=500)
    return sc


def glaive(sc, at):
    """Its weapon: a pole taller than a man under a blade of volcanic glass."""
    x, y = float(at[0]), float(at[1])
    sc.add("Pole", "Wood", rope([(x, y, 0.02), (x, y, 1.0), (x, y, 1.8)], 0.026).bump(lambda P: 0.004 * noise(P * V(1, 1, 0.3), 40, 3), 0.004), tris=460)
    sc.add("PoleBands", "Gold", join(*[ring((x, y, z), 0.028, 0.011, squash=1.5) for z in (0.06, 0.78, 1.42, 1.62, 1.7)]), voxel=0.006, tris=700)
    outline = [(-0.05, 0), (0.05, 0), (0.12, 0.08), (0.17, 0.26), (0.13, 0.46), (0.02, 0.6), (0.045, 0.42), (0.02, 0.26), (-0.06, 0.2), (-0.12, 0.24), (-0.08, 0.1)]
    edge = blade(outline, 0.024, 0.5).bump(lambda P: 0.004 * noise(P, 28, 8), 0.004)
    sc.add("GlaiveBlade", "Obsidian", edge.place((x, y, 1.74), turn(90, 0, 0) @ turn(0, 0, 0)).place((0, 0, 0)), voxel=0.006, tris=1300)
    vein = rope(curve([(0.0, 0.02, 0.0), (0.05, 0.18, 0.0), (0.075, 0.34, 0.0), (0.05, 0.48, 0.0)], 5), list(np.linspace(0.016, 0.004, 16)))
    sc.add("GlaiveVein", "Ember", vein.place((0, 0, 0), None).bump(lambda P: 0.012 * np.clip(1 - np.abs(P[:, 2]) * 30, 0, 1), 0.012).place((x, y, 1.74), turn(90, 0, 0)), voxel=0.005, tris=360)
    sc.add("Feathers", "Wine", join(*[blade([(0, 0), (0.02, 0.05), (0.018, 0.14), (0, 0.18), (-0.018, 0.14), (-0.02, 0.05)], 0.006, 0.4).place((x, y, 1.66), turn(180 + d, 0, r) @ turn(90, 0, 0)) for d, r in ((14, 0), (16, 70), (12, -70))]), voxel=0.005, tris=500)


CAST = {
    "archeologue": archeologue, "guide": guide, "gredin": gredin, "aristocrate": aristocrate, "contremaitre": contremaitre,
    "tireuse": tireuse_, "sapeur": sapeur, "combattante": combattante, "guerisseuse": guerisseuse, "pretre": pretre, "guardian": guardian,
}


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser(prog="figure.py")
    parser.add_argument("--out", default="resources/models/figures")
    parser.add_argument("--only", nargs="*", default=None)
    parser.add_argument("--list", action="store_true")
    args = parser.parse_args(argv)

    if args.list:
        print("\n".join(f"model {name}" for name in CAST))
        return

    for name, sculpt in CAST.items():
        if args.only and name not in args.only:
            continue
        budget = 42000 if name == "guardian" else 30000
        sculpt().build(tris=budget, ao=0.24 if name == "guardian" else 0.15).export(os.path.join(args.out, f"{name}.glb"))


if __name__ == "__main__":
    main()
