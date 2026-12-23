"""Sculpts everything that is not a figure: the pieces on the board and what dresses a tile.

    tools/blender/build.sh props              everything, side by side
    tools/blender/build.sh props bridge altar just these

Two kinds of output:

  * models (.glb), painted by the game from the names of their materials, exactly like
    the figures (scripts/Presentation/Miniature.cs);
  * loose meshes (.obj: rock chunks, a spike) for the tile scenes whose nodes the game
    animates by name (Debris_*, Spike_*). Their size is in the mesh, never in the node.

Axes and origin follow the tiles (tools/blender/cave.py): Blender Z-up, +Y is the tile's
North, the tile's centre at the origin, the floor at Z = 0. A gallery is 1.5 m wide.
Nothing drawn on a tile rises past CUT, where the view from above slices the vaults off.
"""

import argparse
import math
import os
import random
import sys

import bpy
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from sculpt import (Sculpture, Shape, V, ball, blade, blend, box, carve, cells, curve, drum, frame, join, keep,  # noqa: E402
                    lathe, limb, noise, norm, plate, ring, rope, side, slab, turn, unit, wrap)

CUT = 1.15
L, R = 1, -1


def hewn(shape, seed=0, plates=5.0, chip=0.012, crack=0.008, grain=0.003):
    """Dressed stone that has stood a thousand years: chipped, cracked, never quite flat."""
    def f(P):
        Q = P + 0.04 * np.stack([noise(P, 4, seed + 1), noise(P, 4, seed + 2), noise(P, 4, seed + 3)], axis=1)
        joint, who, _ = cells(Q, plates, seed, 0.9)
        return shape(P) - (who - 0.6) * chip + np.clip(1 - joint / max(crack, 1e-6), 0, 1) * crack * 1.2 - grain * noise(P, 26, seed)
    return Shape(f, shape.lo - chip, shape.hi + chip)


def planked(shape, axis=0, scale=30, amount=0.0035, seed=0):
    """Wood: grain running along `axis`."""
    k = V(1, 1, 1)
    k[axis] = 0.12
    return shape.bump(lambda P: amount * noise(P * k, scale, seed), amount)


# ── The figures' bases ───────────────────────────────────────────────────────

def base():
    """A round base one metre in radius (the game scales it), stone underfoot, a band in
    the player's colour."""
    sc = Sculpture("base", voxel=0.014)
    sc.add("Rim", "BaseRim", lathe([(0, 0), (1.06, 0), (1.06, 0.012), (0.985, 0.058), (0.955, 0.066), (0.9, 0.066), (0.9, 0.02), (0, 0.02)], 0.006), voxel=0.012, tris=900)
    sc.add("Seat", "Seat", lathe([(0.82, 0.03), (0.955, 0.03), (0.945, 0.082), (0.83, 0.082)], 0.006), voxel=0.011, tris=900)
    ground = lathe([(0, 0.02), (0.83, 0.02), (0.83, 0.066), (0, 0.066)], 0.006)

    def f(P):
        joint, who, _ = cells(P * V(1, 1, 0) + 0.06 * np.stack([noise(P, 3, 4), noise(P, 3, 5), 0 * P[:, 0]], axis=1), 2.4, 3, 0.9)
        return (ground(P) - (who - 0.7) * 0.018 + np.clip(1 - joint / 0.05, 0, 1) * 0.03) * 0.8
    sc.add("Ground", "Stone", Shape(f, ground.lo - 0.02, ground.hi + 0.02), tris=1400)
    return sc, 3200


# ── Pieces ───────────────────────────────────────────────────────────────────

def key():
    """A great old key standing on its bit: a sun for a bow, an ember at its heart."""
    sc = Sculpture("key", voxel=0.0035)
    c = V(0, 0, 0.42)
    rays = [limb(c + V(math.cos(a), 0, math.sin(a)) * 0.095, c + V(math.cos(a), 0, math.sin(a)) * (0.135 if i % 2 else 0.12), 0.011, 0.004) for i, a in enumerate(np.linspace(0, math.tau, 13)[:-1]) if i != 9]
    bow = join(ring(c, 0.088, 0.0165, axis=(0, 1, 0)), ring(c, 0.05, 0.009, axis=(0, 1, 0)), *rays,
               *[limb(c + V(math.cos(a), 0, math.sin(a)) * 0.05, c + V(math.cos(a), 0, math.sin(a)) * 0.085, 0.009) for a in (0.785, 2.356, 3.927, 5.498)])
    shank = rope([(0, 0, 0.335), (0, 0, 0.02)], 0.0165).bump(lambda P: 0.0035 * np.sin(np.arctan2(P[:, 1], P[:, 0]) * 3 + P[:, 2] * 75), 0.0036)
    bit = plate([(0, 0.03), (0.1, 0.03), (0.1, 0.075), (0.066, 0.075), (0.066, 0.098), (0.1, 0.098), (0.1, 0.165), (0.07, 0.165), (0.07, 0.142), (0.04, 0.142), (0.04, 0.165), (0, 0.165)], 0.012, 0.004).place((0, 0, 0), turn(90, 0, 0))
    sc.add("Bow", "Gold", bow)
    sc.add("Shank", "Gold", join(shank, bit, *[ring((0, 0, z), 0.018, 0.0085) for z in (0.31, 0.288, 0.19, 0.02)], ball((0, 0, 0.335), (0.03, 0.022, 0.02))))
    sc.add("Gem", "Ember", ball(c, (0.042, 0.02, 0.042)), tris=300)
    return sc, 5200


def artefact():
    """The Artefact: a golden god seated on its heels, holding the mountain's fire."""
    sc = Sculpture("artefact", voxel=0.004)
    body = blend(ball((0, 0.01, 0.1), (0.1, 0.085, 0.09)), ball((0, 0.01, 0.2), (0.08, 0.06, 0.08)), *[limb((0.09 * s, 0.03, 0.06), (0.075 * s, -0.095, 0.05), 0.045, 0.032) for s in (L, R)], k=0.03)
    arms = [rope(curve([(0.075 * s, 0.01, 0.24), (0.125 * s, -0.02, 0.18), (0.05 * s, -0.1, 0.155)], 5), list(np.linspace(0.03, 0.02, 11)), k=0.01) for s in (L, R)]
    sc.add("Body", "Gold", blend(body, *arms, k=0.012))
    sc.add("Fire", "Ember", ball((0, -0.105, 0.165), 0.036), tris=360)
    skull = blend(box((0, 0.0, 0.34), (0.082, 0.07, 0.072), 0.035), box((0, -0.045, 0.31), (0.05, 0.04, 0.03), 0.02), k=0.03)
    skull = carve(skull, *[ball((0.035 * s, -0.082, 0.352), (0.024, 0.03, 0.013), turn(0, -16 * s, 0)) for s in (L, R)], box((0, -0.095, 0.292), (0.04, 0.03, 0.007), 0.004), k=0.008)
    skull = blend(skull, *[limb((0.008 * s, -0.078, 0.37), (0.065 * s, -0.06, 0.392), 0.013, 0.01) for s in (L, R)], *[ring((0.092 * s, 0.0, 0.325), 0.023, 0.009, axis=(1, 0, 0)) for s in (L, R)], k=0.006)
    sc.add("Head", "Gold", skull)
    sc.add("Eyes", "Ember", join(*[ball((0.035 * s, -0.062, 0.352), (0.02, 0.012, 0.01)) for s in (L, R)]), voxel=0.003, tris=160)
    plumes = []
    for i in range(-3, 4):
        a = i * 0.36
        d = V(math.sin(a), 0.1, math.cos(a))
        plumes.append(rope([V(0, 0.02, 0.37) + d * 0.05, V(0, 0.02, 0.37) + d * 0.13, V(0, 0.03, 0.37) + d * (0.2 - 0.008 * abs(i))], [0.018, 0.026, 0.012], k=0.006))
    sc.add("Plumes", "Gold", join(*plumes, wrap(box((0, 0.0, 0.34), (0.082, 0.07, 0.072), 0.035), 0.01, slab((0, 0, 0.402), (0, 0, 1), 0.013))))
    sc.add("Plinth", "Obsidian", box((0, -0.01, 0.012), (0.125, 0.115, 0.018), 0.008), tris=300)
    return sc, 8200


def torch():
    """A torch in an iron bracket, its back to the wall behind it (+Y), flame at the origin."""
    sc = Sculpture("torch", voxel=0.0045)
    sc.add("Shaft", "Wood", planked(limb((0, 0.06, -0.36), (0, 0.0, -0.08), 0.02, 0.028), 2), tris=300)
    sc.add("Head", "Rope", blend(ball((0, -0.004, -0.045), (0.045, 0.045, 0.055)), k=0).bump(lambda P: 0.004 * np.sin(P[:, 2] * 210 + P[:, 0] * 60), 0.004), tris=460)
    sc.add("Iron", "Iron", join(box((0, 0.13, -0.24), (0.034, 0.012, 0.1), 0.006), ring((0, 0.035, -0.23), 0.032, 0.009, axis=(0, -0.2, 1)), limb((0, 0.13, -0.24), (0, 0.06, -0.235), 0.011), ring((0, 0.003, -0.095), 0.036, 0.009, axis=(0, -0.2, 1)),
                                *[ball((0, 0.115, z), 0.011) for z in (-0.17, -0.31)]), tris=700)
    return sc, 1500


# ── Tile dressing ────────────────────────────────────────────────────────────

def bridge():
    """The Bridge: old planks on rope over a drop to the fire. The chasm is the tile's
    own floor (tools/blender/cave.py, `bridge`)."""
    sc = Sculpture("bridge", voxel=0.009)
    rng = random.Random(7)
    def sag(y):
        return -0.075 * (1 - (y / 1.05) ** 2)
    planks = []
    for i in range(13):
        y = -1.02 + i * 0.17
        if i == 8:
            continue  # one has gone already
        width = rng.uniform(0.47, 0.54)
        planks.append(planked(box((rng.uniform(-0.02, 0.02), y, sag(y) + 0.005), (width, 0.069, 0.021), 0.009, turn(rng.uniform(-3, 3), rng.uniform(-2, 2), rng.uniform(-4, 4))), 0, 24, 0.005, i))
    broken = box((-0.36, -1.02 + 8 * 0.17, sag(0.34) - 0.01), (0.15, 0.066, 0.02), 0.008, turn(0, 9, 6))
    sc.add("Planks", "Wood", join(*planks, planked(broken, 0, 24, 0.006, 40)), tris=4200)
    posts, ropes, knots = [], [], []
    for s in (L, R):
        path = [(0.4 * s, y, sag(y) - 0.028) for y in np.linspace(-1.12, 1.12, 9)]
        ropes.append(rope(path, 0.018))
        for e in (L, R):
            posts.append(planked(limb((0.57 * s, 1.1 * e, -0.12), (0.6 * s, 1.12 * e, 0.84), 0.052, 0.042), 2, 22, 0.006, e + s))
            knots += [ring((0.594 * s, 1.117 * e, z), 0.049, 0.014) for z in (0.7, 0.726, 0.36)]
        for top, drop in ((0.71, 0.15), (0.36, 0.11)):
            line = [(0.59 * s, y, top - drop * (1 - (y / 1.1) ** 2)) for y in np.linspace(-1.1, 1.1, 11)]
            ropes.append(rope(line, 0.0175))
        for y in (-0.7, -0.35, 0.0, 0.35, 0.7):
            drop = 1 - (y / 1.1) ** 2
            ropes.append(limb((0.59 * s, y, 0.71 - 0.15 * drop), (0.46 * s, y, sag(y)), 0.0095))
    sc.add("Posts", "LeatherDark", join(*posts), tris=1300)
    sc.add("Ropes", "Rope", join(*ropes, *knots).bump(lambda P: 0.003 * np.sin((P[:, 1] + P[:, 2] + P[:, 0]) * 150), 0.003), voxel=0.0075, tris=5200)
    return sc, 11000


def dart_heads():
    """The Dart Trap: two idols let into the walls of the bend, darts behind their teeth."""
    sc = Sculpture("dart_heads", voxel=0.009)
    for name, at, facing in (("West", (-0.8, 0.45, 0.74), 90), ("South", (0.45, -0.8, 0.74), 180)):
        def on(x, at=at, facing=facing):   # sculpted facing -Y, then turned to the passage
            return x.place(at, turn(0, 0, facing), 1.05)
        face = blend(box((0, 0, 0), (0.25, 0.13, 0.33), 0.06), box((0, -0.1, -0.02), (0.17, 0.06, 0.24), 0.05), k=0.06)
        face = blend(face, *[limb((0.03 * s, -0.17, 0.115), (0.19 * s, -0.12, 0.155), 0.042, 0.032) for s in (L, R)], limb((0, -0.17, 0.09), (0, -0.215, -0.02), 0.03, 0.05), k=0.03)
        face = carve(face, *[ball((0.1 * s, -0.17, 0.065), (0.055, 0.05, 0.033)) for s in (L, R)], box((0, -0.19, -0.155), (0.13, 0.13, 0.062), 0.03), k=0.018)
        ears = [carve(box((0.27 * s, -0.02, 0.02), (0.045, 0.05, 0.14), 0.02), drum((0.33 * s, -0.09, -0.04), (0.2 * s, -0.09, -0.04), 0.03), k=0.01) for s in (L, R)]
        sc.add(f"Face{name}", "Stone", on(hewn(blend(face, *ears, k=0.012), 3, 5, 0.012, 0.007)), tris=2600)
        crown = [box((x, -0.05, 0.36 + 0.012 * (2 - abs(i - 2))), (0.036, 0.075, 0.045), 0.012) for i, x in enumerate((-0.17, -0.085, 0, 0.085, 0.17))]
        sc.add(f"Crown{name}", "Gold", on(join(box((0, -0.03, 0.31), (0.235, 0.1, 0.022), 0.01), *crown)), tris=700)
        sc.add(f"Eyes{name}", "Ember", on(join(*[ball((0.1 * s, -0.142, 0.065), (0.036, 0.022, 0.022)) for s in (L, R)])), tris=260)
        sc.add(f"Maw{name}", "Ash", on(box((0, -0.07, -0.155), (0.12, 0.04, 0.055), 0.01)), tris=80)
        teeth = [limb((x, -0.168, -0.105 if up else -0.205), (x, -0.176, -0.138 if up else -0.172), 0.016, 0.005) for x in (-0.09, -0.03, 0.03, 0.09) for up in (1, 0)]
        sc.add(f"Teeth{name}", "Bone", on(join(*teeth)), voxel=0.006, tris=420)
        darts = [limb((x, -0.1, -0.155), (x, -0.255, -0.157), 0.009, 0.003) for x in (-0.06, 0, 0.06)]
        sc.add(f"Darts{name}", "Steel", on(join(*darts)), voxel=0.005, tris=260)
    return sc, 9000


def pressure_plate():
    """The slab that sets the darts off: a sun-stone, sitting a finger too high."""
    sc = Sculpture("pressure_plate", voxel=0.007)
    slab_ = box((0, 0, 0.012), (0.31, 0.31, 0.03), 0.014)
    grooves = join(ring((0, 0, 0.043), 0.2, 0.011), ring((0, 0, 0.043), 0.1, 0.011), *[limb((0.11 * math.cos(a), 0.11 * math.sin(a), 0.043), (0.19 * math.cos(a), 0.19 * math.sin(a), 0.043), 0.009) for a in np.linspace(0, math.tau, 9)[:-1]])
    sc.add("Plate", "Stone", carve(hewn(slab_, 5, 4, 0.006, 0.004), grooves, k=0.01), tris=2200)
    sc.add("Frame", "Ash", box((0, 0, -0.008), (0.355, 0.355, 0.016), 0.004), tris=80)
    sc.add("Studs", "Brass", join(*[ball((0.245 * x, 0.245 * y, 0.04), (0.028, 0.028, 0.014)) for x in (L, R) for y in (L, R)]), tris=300)
    return sc, 2700


def spike_grate():
    """The iron frame the spikes come up through, a square hole for each, rust and blood."""
    sc = Sculpture("spike_grate", voxel=0.008)
    frame_ = box((0, 0, 0.004), (0.72, 0.72, 0.022), 0.008)
    holes = [box((x, y, 0), (0.085, 0.085, 0.1), 0.012) for x in (-0.45, 0, 0.45) for y in (-0.45, 0, 0.45)]
    seams = join(*[slab((x, 0, 0), (1, 0, 0), 0.005) for x in (-0.225, 0.225)], *[slab((0, y, 0), (0, 1, 0), 0.005) for y in (-0.225, 0.225)])
    top = side((0, 0, 0.018), (0, 0, -1))
    sc.add("Grate", "Iron", carve(frame_, *holes, keep(seams, top), k=0.006), tris=2600)
    sc.add("Collars", "Brass", join(*[carve(box((x, y, 0.022), (0.106, 0.106, 0.01), 0.005), box((x, y, 0.02), (0.084, 0.084, 0.03), 0.01)) for x in (-0.45, 0, 0.45) for y in (-0.45, 0, 0.45)]), tris=1700)
    sc.add("Rivets", "Steel", join(*[ball((x, y, 0.026), (0.022, 0.022, 0.012)) for x in (-0.66, -0.225, 0.225, 0.66) for y in (-0.66, -0.225, 0.225, 0.66)]), tris=700)
    sc.add("Pit", "Ash", box((0, 0, -0.02), (0.7, 0.7, 0.008)), tris=40)
    return sc, 5200


def glyphs(count, radius, z, r=0.012):
    """A ring of the temple's writing: strokes, dots, hooks."""
    rng = random.Random(count)
    out = []
    for i in range(count):
        a = math.tau * i / count
        u, v = V(math.cos(a), math.sin(a), 0), V(-math.sin(a), math.cos(a), 0)
        c = u * radius + V(0, 0, z)
        for _ in range(3):
            p = c + u * rng.choice((-0.045, 0, 0.045)) + v * rng.choice((-0.045, 0, 0.045))
            q = c + u * rng.choice((-0.045, 0, 0.045)) + v * rng.choice((-0.045, 0, 0.045))
            out.append(limb(p, q, r))
    return out


def rune_circle():
    """A Guardian's pocket: the slab it sleeps under, its writing burning violet."""
    sc = Sculpture("rune_circle", voxel=0.0085)
    disc = lathe([(0, -0.03), (0.68, -0.03), (0.68, 0.022), (0.655, 0.036), (0, 0.036)], 0.006)
    face = [ring((0, 0, 0.036), 0.6, 0.016), ring((0, 0, 0.036), 0.38, 0.016), *glyphs(12, 0.49, 0.036, 0.013)]
    # In the middle, the thing itself: horns, eyes, fangs.
    for s in (L, R):
        face += [rope(curve([(0.06 * s, 0.09, 0.036), (0.2 * s, 0.13, 0.036), (0.23 * s, 0.27, 0.036)], 5), 0.018), limb((0.05 * s, 0.03, 0.036), (0.14 * s, 0.07, 0.036), 0.024, 0.014),
                 limb((0.06 * s, -0.1, 0.036), (0.065 * s, -0.2, 0.036), 0.018, 0.006), limb((0.17 * s, 0.05, 0.036), (0.1 * s, -0.12, 0.036), 0.013)]
    face += [limb((-0.1, -0.1, 0.036), (0.1, -0.1, 0.036), 0.013), limb((0, 0.03, 0.036), (0, -0.04, 0.036), 0.016)]
    lines = join(*face)
    sc.add("Slab", "Obsidian", carve(hewn(disc, 8, 3, 0.006, 0.005, 0.002), lines, k=0.008), tris=7000)
    sc.add("Runes", "Rune", keep(lines.grow(0.004), side((0, 0, 0.03), (0, 0, 1)), k=0.002), tris=4200)
    return sc, 11200


def keyhole(z=0.0, s=1.0):
    return join(drum((0, 0.09 * s, z - 0.05), (0, 0.09 * s, z + 0.05), 0.075 * s, 0.075 * s, 0.004), plate([(-0.035 * s, 0.07 * s), (0.035 * s, 0.07 * s), (0.075 * s, -0.15 * s), (-0.075 * s, -0.15 * s)], 0.05, 0.004).place((0, 0, z)))


def key_niche():
    """The Key tile: a stepped shrine in the back wall, its keyhole pouring gold light, and
    the same sign let into the floor for whoever looks from above."""
    sc = Sculpture("key_niche", voxel=0.009)
    y = -0.86
    steps = join(*[box((0, y, h), (w, 0.2 + 0.0 * i, 0.075), 0.016) for i, (w, h) in enumerate(((0.44, 0.075), (0.38, 0.225)))])
    body = blend(steps, box((0, y - 0.02, 0.66), (0.31, 0.17, 0.4), 0.02), k=0.008)
    lintel = join(box((0, y, 1.0), (0.4, 0.21, 0.055), 0.016), box((0, y, 1.1), (0.31, 0.19, 0.045), 0.014))
    jambs = join(*[box((0.26 * s, y + 0.05, 0.62), (0.055, 0.16, 0.33), 0.016) for s in (L, R)])
    hole = keyhole(0, 1.35).place((0, -0.68, 0.66), turn(90, 0, 0))
    sc.add("Shrine", "Stone", carve(hewn(join(body, lintel, jambs), 2, 4, 0.01, 0.007), hole, k=0.006), tris=4200)
    sc.add("Light", "GoldGlow", keep(hole.grow(0.004), side((0, -0.715, 0), (0, 1, 0))), tris=500)
    sc.add("Trim", "Gold", keep(carve(hole.grow(0.024), hole), slab((0, -0.69, 0), (0, 1, 0), 0.02)), voxel=0.007, tris=700)
    sc.add("Bosses", "Gold", join(*[ball((x, y + 0.205, 1.0), (0.028, 0.016, 0.028)) for x in (-0.3, -0.15, 0, 0.15, 0.3)]), voxel=0.007, tris=360)
    seal = lathe([(0, -0.02), (0.36, -0.02), (0.36, 0.012), (0.345, 0.022), (0, 0.022)], 0.005).place((0, 0.12, 0))
    sign = keyhole(0.02, 1.15).place((0, 0.12, 0))
    sc.add("Seal", "Stone", carve(hewn(seal, 6, 4, 0.005, 0.004, 0.002), sign, ring((0, 0.12, 0.022), 0.29, 0.011), k=0.006), tris=1900)
    sc.add("SealGold", "Gold", keep(ring((0, 0.12, 0.018), 0.29, 0.011), side((0, 0, 0.012), (0, 0, -1))), voxel=0.007, tris=700)
    sc.add("SealLight", "GoldGlow", keep(sign.grow(-0.002), side((0, 0, 0.012), (0, 0, 1))), voxel=0.007, tris=360)
    return sc, 9000


def key_pillar():
    """One of the Sanctuary's three locks: a carved pillar, its gold lock facing the hall."""
    sc = Sculpture("key_pillar", voxel=0.008)
    shaft = lathe([(0, 0.1), (0.135, 0.1), (0.115, 0.45), (0.13, 0.8), (0, 0.8)], 0.008)
    flutes = [limb((0.142 * math.cos(a), 0.142 * math.sin(a), 0.18), (0.138 * math.cos(a), 0.138 * math.sin(a), 0.74), 0.018) for a in np.linspace(0, math.tau, 11)[:-1] + 0.31]
    foot = join(box((0, 0, 0.045), (0.2, 0.2, 0.055), 0.014), box((0, 0, 0.12), (0.165, 0.165, 0.03), 0.012))
    head = join(box((0, 0, 0.82), (0.16, 0.16, 0.03), 0.01), box((0, 0, 0.9), (0.2, 0.2, 0.055), 0.016))
    sc.add("Pillar", "Stone", hewn(join(carve(shaft, *flutes, k=0.012), foot, head), 4, 5, 0.008, 0.006), tris=3400)
    lock = join(box((0, -0.125, 0.56), (0.062, 0.022, 0.085), 0.012), *[ball((0.045 * a, -0.15, 0.56 + 0.066 * b), 0.009) for a in (L, R) for b in (L, R)])
    hole = keyhole(0, 0.32).place((0, -0.15, 0.56), turn(90, 0, 0))
    sc.add("Lock", "Gold", carve(lock, hole, k=0.003), voxel=0.005, tris=900)
    sc.add("Hole", "GoldGlow", box((0, -0.122, 0.56), (0.03, 0.012, 0.05)), voxel=0.006, tris=60)
    sc.add("Band", "Gold", join(ring((0, 0, 0.785), 0.132, 0.013), carve(drum((0, 0, 0.945), (0, 0, 0.965), 0.13, 0.12, 0.004), drum((0, 0, 0.93), (0, 0, 0.99), 0.085))), voxel=0.006, tris=900)
    return sc, 5600


def altar():
    """The Sanctuary's vault: a stepped altar cut with the sun, gold in every groove."""
    sc = Sculpture("altar", voxel=0.0095)
    tiers = join(box((0, 0, 0.05), (0.62, 0.54, 0.075), 0.018), box((0, 0, 0.17), (0.5, 0.42, 0.06), 0.016))
    block = join(box((0, 0, 0.4), (0.35, 0.28, 0.2), 0.016), box((0, 0, 0.62), (0.43, 0.35, 0.04), 0.014))
    sun = join(ring((0, -0.283, 0.41), 0.1, 0.012, axis=(0, 1, 0)), *[limb((0.13 * math.cos(a), -0.283, 0.41 + 0.13 * math.sin(a)), (0.165 * math.cos(a), -0.283, 0.41 + 0.165 * math.sin(a)), 0.011) for a in np.linspace(0, math.tau, 13)[:-1]],
               *[limb((x, -0.283, 0.27), (x, -0.283, 0.55), 0.01) for x in (-0.28, 0.28)])
    sides = [join(*[limb((0.353 * s, y, 0.28), (0.353 * s, y, 0.53), 0.012) for y in (-0.16, 0, 0.16)]) for s in (L, R)]
    top = join(ring((0, 0, 0.66), 0.24, 0.012), ring((0, 0, 0.66), 0.19, 0.008))
    lines = join(sun, *sides, top)
    sc.add("Altar", "Stone", carve(hewn(join(tiers, block), 9, 4, 0.01, 0.008), lines, k=0.006), tris=6000)
    sc.add("Inlay", "GoldGlow", lines.grow(0.001), voxel=0.007, tris=3600)
    sc.add("SunFace", "Gold", ball((0, -0.275, 0.41), (0.06, 0.028, 0.06)), voxel=0.007, tris=260)
    bowls = [lathe([(0, 0), (0.05, 0), (0.085, 0.06), (0.07, 0.06), (0.04, 0.02), (0, 0.02)], 0.004).place((0.5 * s, -0.41, 0.125)) for s in (L, R)]
    sc.add("Bowls", "Gold", join(*bowls), voxel=0.007, tris=800)
    sc.add("Coals", "Ember", join(*[ball((0.5 * s, -0.41, 0.17), (0.06, 0.06, 0.02)) for s in (L, R)]), voxel=0.008, tris=200)
    return sc, 11500


def entrance_stairs():
    """The way out: worn steps climbing to the daylight, stone beasts at their foot."""
    sc = Sculpture("entrance_stairs", voxel=0.012)
    steps = []
    for i in range(8):
        h = 0.14 * (i + 1)
        tread = box((0, 1.2 - i * 0.24 - 0.02, h / 2 - 0.02), (0.7, 0.145, h / 2 + 0.02), 0.022)
        # Worn hollow in the middle by everyone who ever ran down them.
        steps.append(carve(tread, ball((0.03, 1.2 - i * 0.24 + 0.06, h + 0.115), (0.42, 0.2, 0.14)), k=0.03))
    sc.add("Steps", "Stone", hewn(join(*steps), 11, 3.2, 0.014, 0.009), tris=6500)
    posts = []
    for s in (L, R):
        posts += [box((0.62 * s, 1.27, 0.2), (0.1, 0.1, 0.22), 0.02), ball((0.62 * s, 1.27, 0.5), (0.1, 0.11, 0.1))]
    beast = [carve(ball((0.62 * s, 1.35, 0.52), (0.07, 0.07, 0.05)), k=0) for s in (L, R)]
    sc.add("Posts", "Armor", hewn(blend(*posts, *beast, k=0.02), 12, 5, 0.008, 0.006), tris=1800)
    sc.add("Rings", "Gold", join(*[ring((0.62 * s, 1.27, 0.41), 0.095, 0.016) for s in (L, R)]), voxel=0.009, tris=500)
    return sc, 8800


def crate(sc, name, at, half, yaw, tris=900):
    h = V(half)
    rot = turn(0, 0, yaw)
    boards = join(*[slab((0, 0, z), (0, 0, 1), 0.004) for z in (-h[2] / 3, h[2] / 3)])
    core = carve(box((0, 0, 0), h * 0.94, 0.006), boards, k=0.004)
    edges = []
    for a, b in ((0, 1), (0, 2), (1, 2)):
        c = 3 - a - b
        for i in (L, R):
            for j in (L, R):
                centre, size = [0, 0, 0], [0.024] * 3
                centre[a], centre[b] = i * (h[a] - 0.012), j * (h[b] - 0.012)
                size[c] = h[c] + 0.006
                edges.append(box(centre, size, 0.006))
    sc.add(f"{name}Core", "Wood", core.place(at, rot), voxel=0.007, tris=tris // 2)
    sc.add(f"{name}Edges", "LeatherDark", join(*edges).place(at, rot), voxel=0.007, tris=tris)


def camp():
    """Where the expedition starts: a fire, crates and a barrel, a bedroll, rope and a pick —
    the last of the outside."""
    sc = Sculpture("camp", voxel=0.008)
    crate(sc, "Big", (0.56, 0.55, 0.17), (0.17, 0.15, 0.17), 12)
    crate(sc, "Small", (0.55, 0.56, 0.44), (0.11, 0.1, 0.09), -20, 700)
    stave = lathe([(0, 0), (0.105, 0), (0.135, 0.15), (0.105, 0.3), (0, 0.3)], 0.006)
    grooves = join(*[limb((0.139 * math.cos(a), 0.139 * math.sin(a), 0), (0.139 * math.cos(a), 0.139 * math.sin(a), 0.32), 0.008) for a in np.linspace(0, math.tau, 13)[:-1]])
    sc.add("Barrel", "Wood", carve(stave, grooves, k=0.006).place((0.6, -0.58, 0)), voxel=0.007, tris=1100)
    sc.add("Hoops", "Iron", join(*[ring((0.6, -0.58, z), r, 0.009, squash=1.8) for z, r in ((0.05, 0.116), (0.15, 0.137), (0.25, 0.116))]), voxel=0.006, tris=800)
    sc.add("Bedroll", "Olive", blend(drum((-0.78, 0.44, 0.09), (-0.4, 0.66, 0.09), 0.09, 0.09, 0.025), k=0), tris=460)
    sc.add("RollStraps", "Leather", join(*[ring(V(-0.78, 0.44, 0.09) + V(0.38, 0.22, 0) * t, 0.092, 0.011, axis=(0.38, 0.22, 0), squash=1.8) for t in (0.25, 0.75)]), voxel=0.007, tris=400)
    coil = join(*[ring((0.6, -0.58, 0.32 + 0.03 * i), 0.1 - 0.004 * i, 0.019, axis=(0.05 * (i - 1), 0.04, 1)) for i in range(3)])
    sc.add("Coil", "Rope", coil.bump(lambda P: 0.003 * np.sin((P[:, 0] + P[:, 1] + P[:, 2]) * 160), 0.003), voxel=0.007, tris=1300)
    # The pick leans on the crates.
    lo, hi = V(0.36, 0.38, 0.02), V(0.42, 0.62, 0.72)
    d = unit(hi - lo)
    x = unit(np.cross(d, V(0, 0, 1)))
    sc.add("PickHaft", "Wood", limb(lo, hi, 0.017), voxel=0.006, tris=200)
    sc.add("PickHead", "Steel", rope(curve([hi + x * 0.2 - d * 0.05, hi, hi - x * 0.2 - d * 0.05], 6), list(np.interp(np.linspace(0, 1, 13), [0, 0.5, 1], [0.005, 0.03, 0.007]))), voxel=0.006, tris=300)
    return sc, 9000


def campfire():
    """A ring of stones, crossed logs, the coals under them. The flame is the game's."""
    sc = Sculpture("campfire", voxel=0.008)
    rng = random.Random(3)
    stones = [ball((0.19 * math.cos(a), 0.19 * math.sin(a), 0.03), (rng.uniform(0.045, 0.06), rng.uniform(0.04, 0.05), 0.045), turn(0, 0, math.degrees(a))) for a in np.linspace(0, math.tau, 10)[:-1]]
    sc.add("Stones", "Stone", hewn(join(*stones), 2, 9, 0.008, 0.004), tris=1500)
    logs = [planked(limb((0.15 * math.cos(a), 0.15 * math.sin(a), 0.03), (-0.03 * math.cos(a), -0.03 * math.sin(a), 0.12), 0.026, 0.022), 2, 30, 0.004, i) for i, a in enumerate((0.3, 2.4, 4.4))]
    sc.add("Logs", "LeatherDark", join(*logs), tris=700)
    sc.add("Coals", "Ember", ball((0, 0, 0.012), (0.13, 0.13, 0.03)).bump(lambda P: 0.012 * noise(P, 32, 1), 0.012), tris=460)
    return sc, 2700


def journal():
    """An earlier expedition's journal, left open on a stone, its lamp gone out."""
    sc = Sculpture("journal", voxel=0.0055)
    rot = turn(8, 0, 22)
    at = V(0, 0, 0.13)
    sc.add("Slab", "Stone", hewn(box((0, 0, 0.04), (0.3, 0.23, 0.06), 0.02, turn(0, 0, 14)), 3, 4, 0.012, 0.006), voxel=0.008, tris=900)
    leaves = keep(join(*[ball((0.1 * s, 0, 0), (0.115, 0.15, 0.036)) for s in (L, R)]), box((0, 0, 0.02), (0.195, 0.13, 0.05), 0.004), k=0.005)
    lines = join(*[box((0.1 * s, y, 0.04), (0.066, 0.004, 0.014)) for s in (L, R) for y in np.linspace(-0.085, 0.085, 7) if not (s == L and y > -0.03)])
    sketch = join(ring((0.1, 0.04, 0.036), 0.036, 0.004), limb((0.075, 0.015, 0.034), (0.125, 0.065, 0.034), 0.004))
    sc.add("Pages", "Paper", carve(leaves, lines, sketch, k=0.003).place(at, rot), voxel=0.0045, tris=2300)
    sc.add("Cover", "Leather", box((0, 0, -0.008), (0.215, 0.148, 0.011), 0.006).place(at, rot), tris=260)
    sc.add("Corners", "Brass", join(*[box((0.2 * a, 0.133 * b, -0.008), (0.022, 0.022, 0.014), 0.005) for a in (L, R) for b in (L, R)]).place(at, rot), tris=300)
    sc.add("Ribbon", "Accent", rope(curve([at + V(0.0, -0.1, 0.02), at + V(0.05, -0.19, 0.0), at + V(0.03, -0.26, -0.08)], 5), 0.01), tris=200)
    return sc, 4200


# ── Dice ─────────────────────────────────────────────────────────────────────
#
# One metre across, scaled down by the game. Which face is which is the game's contract
# (scripts/Presentation/Dice.cs): in Blender terms,
#   d6:    1 +Z, 6 -Z, 2 +X, 5 -X, 3 -Y, 4 +Y  (opposite faces add up to seven)
#   Peril: Trébucher +Z, Lave -Z, Effondrement +X, Piège -X,
#          Réveiller un Gardien -Y, Activer les Gardiens +Y

FACES = {"+Z": turn(0, 0, 0), "-Z": turn(180, 0, 0), "+X": turn(0, 90, 0), "-X": turn(0, -90, 0), "+Y": turn(-90, 0, 0), "-Y": turn(90, 0, 0)}


def on_face(shape, face, lift=0.5):
    """Sets a shape drawn in the XY plane, Z outwards, on a face of the die."""
    rot = FACES[face]
    return shape.place(rot @ V(0, 0, lift), rot)


def die_body():
    return keep(box((0, 0, 0), (0.5, 0.5, 0.5), 0.07), ball((0, 0, 0), 0.745), k=0.05)


PIPS = {
    1: [(0, 0)], 2: [(-1, -1), (1, 1)], 3: [(-1, -1), (0, 0), (1, 1)], 4: [(-1, -1), (1, -1), (-1, 1), (1, 1)],
    5: [(-1, -1), (1, -1), (0, 0), (-1, 1), (1, 1)], 6: [(-1, -1), (-1, 0), (-1, 1), (1, -1), (1, 0), (1, 1)],
}


def die_d6():
    """The ordinary die: old bone, its pips drilled and inked."""
    sc = Sculpture("die_d6", voxel=0.012)
    pits, ink = [], []
    for value, face in ((1, "+Z"), (6, "-Z"), (2, "+X"), (5, "-X"), (3, "-Y"), (4, "+Y")):
        for u, v in PIPS[value]:
            r = 0.13 if value == 1 else 0.088
            pits.append(on_face(ball((u * 0.24, v * 0.24, 0.02), (r, r, 0.075)), face))
            ink.append(on_face(ball((u * 0.24, v * 0.24, -0.045), (r * 0.86, r * 0.86, 0.03)), face))
    sc.add("Body", "Bone", carve(die_body(), *pits, k=0.02), tris=5200)
    sc.add("Pips", "Accent", join(*ink), tris=1900)
    return sc, 7100


def horned(x, y, s):
    head = blend(ball((x, y, 0), (0.12 * s, 0.13 * s, 0.05)), ball((x, y - 0.11 * s, 0), (0.075 * s, 0.07 * s, 0.05)), k=0.03)
    head = carve(head, *[limb((x + 0.03 * s * t, y - 0.005, 0.04), (x + 0.08 * s * t, y + 0.03 * s, 0.04), 0.022 * s) for t in (L, R)], k=0.004)
    return [head, *[rope(curve([(x + 0.08 * s * t, y + 0.08 * s, 0), (x + 0.2 * s * t, y + 0.13 * s, 0), (x + 0.2 * s * t, y + 0.28 * s, 0)], 5), list(np.linspace(0.042 * s, 0.01, 11))) for t in (L, R)]]


def die_peril():
    """The Peril die: black glass out of the mountain, its six fates burning in the faces."""
    sc = Sculpture("die_peril", voxel=0.011)
    flat = 0.03
    bolt = plate([(0.02, 0.34), (0.16, 0.34), (0.06, 0.08), (0.18, 0.08), (-0.1, -0.34), (-0.02, -0.04), (-0.15, -0.04)], flat, 0.008)
    flame = carve(blend(*[rope(curve(p, 5), list(np.interp(np.linspace(0, 1, 11), [0, 0.4, 1], [0.09, 0.1, 0.006])), k=0.02) for p in ([(0, -0.2, 0), (0.05, 0.02, 0), (-0.03, 0.34, 0)], [(-0.12, -0.2, 0), (-0.19, -0.02, 0), (-0.14, 0.18, 0)], [(0.12, -0.2, 0), (0.2, -0.02, 0), (0.18, 0.2, 0)])], k=0.05),
                  ball((0, -0.17, 0.05), (0.075, 0.1, 0.08)), k=0.01)
    fall = join(*[plate([(-w, -h), (w * 0.8, -h * 1.1), (w, h * 0.7), (w * 0.1, h), (-w * 0.9, h * 0.6)], flat, 0.01).place((x, y, 0), turn(0, 0, a)) for x, y, w, h, a in ((-0.17, -0.22, 0.13, 0.09, 4), (0.15, -0.23, 0.12, 0.08, -8), (0.01, -0.04, 0.12, 0.085, 14), (-0.14, 0.16, 0.08, 0.07, 30), (0.15, 0.2, 0.095, 0.08, -24))])
    trap = join(*[plate([(x - 0.075, -0.17), (x + 0.075, -0.17), (x, h)], flat, 0.008) for x, h in ((-0.2, 0.17), (0, 0.33), (0.2, 0.17))], box((0, -0.24, 0), (0.31, 0.035, flat), 0.01))
    signs = {"+Z": bolt, "-Z": flame, "+X": fall, "-X": trap, "-Y": join(*horned(0, -0.05, 1.35)), "+Y": join(*horned(-0.18, -0.04, 0.85), *horned(0.18, -0.04, 0.85))}
    placed = [on_face(s, face, 0.485) for face, s in signs.items()]
    corners = [ball((0.36 * a, 0.36 * b, 0.36 * c), 0.115) for a in (L, R) for b in (L, R) for c in (L, R)]
    body = carve(die_body(), *[p.grow(0.012) for p in placed], k=0.012)
    sc.add("Body", "Obsidian", body, tris=7000)
    sc.add("Corners", "Gold", carve(keep(die_body().grow(0.012), Shape(lambda P: 0.93 - np.abs(P).sum(axis=1) * 0.78, V(-0.6, -0.6, -0.6), V(0.6, 0.6, 0.6))), k=0), tris=1500)
    del corners
    sc.add("Signs", "Glyph", join(*placed), tris=5200)
    return sc, 13700


# ── Markers ──────────────────────────────────────────────────────────────────
#
# The rulebook's markers — Consolidation, Démolition, Bouclier — as the thick round
# counters of a board game. Half a metre across before the game scales them.

def counter(name, mat, icon, field="Wood"):
    sc = Sculpture(name, voxel=0.0055)
    sc.add("Disc", field, planked(lathe([(0, 0), (0.24, 0), (0.24, 0.06), (0, 0.06)], 0.006), 0, 22, 0.003), tris=900)
    sc.add("Rim", "Brass", join(lathe([(0.212, 0.0), (0.25, 0.0), (0.25, 0.078), (0.212, 0.078)], 0.006), *[ball((0.231 * math.cos(a), 0.231 * math.sin(a), 0.08), 0.013) for a in np.linspace(0, math.tau, 13)[:-1]]), tris=2200)
    sc.add("Icon", mat, icon, tris=2000)
    return sc, 5100


def marker_consolidation():
    bricks = [box(((c - (1 if r % 2 else 1.5)) * 0.1, (r - 1) * 0.075, 0.07), (0.045, 0.0325, 0.026), 0.009) for r in range(3) for c in range(3 if r % 2 else 4)]
    wall = keep(join(*bricks), box((0, 0, 0.07), (0.16, 0.13, 0.05), 0.0))
    return counter("marker_consolidation", "Stone", wall, "Cloth")


def marker_demolition():
    star = plate([((0.18 if i % 2 == 0 else 0.095) * math.cos(a) * (1 if i % 4 else 1.06), (0.18 if i % 2 == 0 else 0.095) * math.sin(a)) for i, a in enumerate(np.linspace(0, math.tau, 17)[:-1])], 0.026, 0.008).place((0, 0, 0.07))
    return counter("marker_demolition", "Flame", carve(star, ball((0, 0, 0.1), (0.05, 0.05, 0.03)), k=0.01), "Wine")


def marker_shield():
    outline = [(-0.125, 0.13), (0, 0.155), (0.125, 0.13), (0.125, 0.0), (0.085, -0.1), (0, -0.17), (-0.085, -0.1), (-0.125, 0.0)]
    s = plate(outline, 0.028, 0.012).place((0, 0, 0.072))
    s = carve(s, carve(plate(outline, 0.05).place((0, 0, 0.11)).grow(-0.02), plate(outline, 0.08).place((0, 0, 0.11)).grow(-0.032)), k=0.005)
    boss = join(ball((0, 0.0, 0.1), (0.038, 0.038, 0.022)), limb((0, 0.1, 0.098), (0, -0.11, 0.098), 0.012))
    return counter("marker_shield", "Steel", blend(s, boss, k=0.01), "Accent")


# ── Loose meshes ─────────────────────────────────────────────────────────────

def chunk(size, seed):
    """A block come off the ceiling: broken flat along a few planes, resting on one."""
    rng = random.Random(seed)
    planes = []
    for _ in range(9):
        n = unit(V(rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-0.4, 1)))
        planes.append(side(n * size * rng.uniform(0.62, 0.95), n))
    rock = keep(ball((0, 0, 0), size), *planes, side((0, 0, -0.4 * size), (0, 0, -1)), k=0.02).place((0, 0, 0.4 * size))
    return hewn(rock, seed, 3.5, 0.016, 0.009, 0.004)


def spike():
    """A spike: a leaf-shaped iron head on a square shank, its origin at the floor."""
    head = blade([(-0.026, 0.0), (0.026, 0.0), (0.03, 0.1), (0.058, 0.17), (0.0, 0.42), (-0.058, 0.17), (-0.03, 0.1)], 0.03, 0.55).place((0, 0, 0), turn(90, 0, 0))
    return join(head, box((0, 0, 0.02), (0.034, 0.026, 0.06), 0.006))


LOOSE = {
    "rock_chunk_0": (lambda: chunk(0.3, 11), 700), "rock_chunk_1": (lambda: chunk(0.27, 12), 700), "rock_chunk_2": (lambda: chunk(0.24, 13), 700),
    "spike": (spike, 420),
}


def loose(name, out):
    shape, tris = LOOSE[name]
    sc = Sculpture(name, voxel=0.008 if name.startswith("rock") else 0.0055)
    sc.add(name, "Stone", shape())
    sc.build(tris=tris, ao=0.12)
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.wm.obj_export(filepath=os.path.abspath(os.path.join(out, f"{name}.obj")), export_selected_objects=True, forward_axis="NEGATIVE_Z", up_axis="Y",
                          export_normals=True, export_uv=False, export_colors=True, export_materials=False, export_triangulated_mesh=True)
    print(f"wrote {name}.obj")


MODELS = {f.__name__: f for f in (
    base, key, artefact, torch, bridge, dart_heads, pressure_plate, spike_grate, rune_circle, key_niche, key_pillar, altar,
    entrance_stairs, camp, campfire, journal, die_d6, die_peril, marker_consolidation, marker_demolition, marker_shield)}


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser(prog="props.py")
    parser.add_argument("--out", default="resources/models/props")
    parser.add_argument("--only", nargs="*", default=None)
    parser.add_argument("--list", action="store_true")
    args = parser.parse_args(argv)
    names = args.only or [*MODELS, *LOOSE]

    if args.list:
        print("\n".join(f"model {name}" for name in names))
        return

    os.makedirs(args.out, exist_ok=True)
    for name in names:
        if name in LOOSE:
            loose(name, args.out)
        else:
            sculpture, tris = MODELS[name]()
            sculpture.build(tris=tris, ao=0.2 if name.startswith("die") else 0.14).export(os.path.join(args.out, f"{name}.glb"))


if __name__ == "__main__":
    main()
