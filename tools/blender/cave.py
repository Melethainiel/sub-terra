"""Sculpts the temple's rock: one gallery per tile shape, the floors, the cliff under them.

    tools/blender/build.sh cave                 everything, side by side
    tools/blender/build.sh cave junction flags  just these

A tile's rock is one solid block with its passages cut out, split at CUT into two
nodes: `Walls`, whose broken top is what the view from above looks down on, and
`Vault`, which the game lifts off for that view and puts back to walk inside.

Two things have to hold, or tiles stop sealing against each other on the table:

  * every passage is cut with the same arch, so any two openings that meet are the same
    hole, whatever the tiles are and however they were turned;
  * nothing moves at a mouth: the roughening dies away as it nears one.

Axes: Blender's, +Y is the tile's North; the glTF export turns that into Godot's -Z.
"""

import argparse
import math
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from sculpt import Sculpture, Shape, V, _polygon, ball, box, carve, cells, join, keep, limb, noise, slab  # noqa: E402

# From docs/tuiles.md: 3 m square, a 1.5 m corridor, 2.25 m under the vault.
HALF = 1.5
CORRIDOR = 0.75
SHOULDER = 0.99
SPRING = 0.825
APEX = 2.25
TOP = 2.7
CUT = 1.15

SIDES = {"North": (1, 1.0), "East": (0, 1.0), "South": (1, -1.0), "West": (0, -1.0)}

# Mirrors TileShape.OpenSides in the rules engine.
SHAPES = {
    "crossroads": ["North", "East", "South", "West"],
    "junction": ["North", "East", "South"],
    "corridor": ["North", "South"],
    "corner": ["North", "East"],
    "deadend": ["North"],
}


def arch():
    """The passage's cross-section, as (across, up)."""
    left = [(-CORRIDOR, -0.4)]
    left += [(-CORRIDOR - (SHOULDER - CORRIDOR) * math.sqrt(t), SPRING * t) for t in (0, 0.25, 0.5, 0.75, 1)]
    left += [(-SHOULDER * (1 - (i / 10) ** 2.3), SPRING + (APEX - SPRING) * i / 10) for i in range(1, 11)]
    return left + [(-x, z) for x, z in reversed(left[:-1])]


ARCH, _, _ = _polygon(arch())


def ramp(x, width):
    t = np.clip(x / width, 0, 1)
    return t * t * (3 - 2 * t)


def gallery(sides, seed):
    """The hollow: the passages, roughened everywhere but at their mouths."""
    def f(P):
        d = np.full(len(P), 9.0, dtype=np.float32)
        mouth = np.full(len(P), 9.0, dtype=np.float32)
        for name in sides:
            axis, sign = SIDES[name]
            along, across = P[:, axis] * sign, P[:, 1 - axis]
            arm = np.maximum(ARCH(across, P[:, 2]), -along - 0.86)
            h = np.maximum(0.22 - np.abs(d - arm), 0) / 0.22
            d = np.minimum(d, arm) - h * h * 0.055
            mouth = np.minimum(mouth, HALF - along)

        calm = ramp(mouth, 0.5)
        Q = P + V(seed * 7.3, 0, 0)
        bent = Q + 0.16 * np.stack([noise(Q, 1.7, 1), noise(Q, 1.7, 2), noise(Q, 1.7, 3)], axis=1)
        # Great plates of rock, longer than they are tall, each at its own depth.
        joint, who, _ = cells(bent * V(1, 1, 1.35), 1.9, seed, 0.95)
        small, tone, _ = cells(bent + 3.1, 4.6, seed + 40, 0.95)
        rough = (who - 0.42) * 0.2 + (tone - 0.5) * 0.05 + 0.09 * noise(Q, 0.9, 5)
        rough += np.clip(1 - joint / 0.05, 0, 1) * -0.05 + np.clip(1 - small / 0.022, 0, 1) * -0.014
        # Never into the walking width by more than a hand, nor through to the next tile.
        rough = np.clip(rough, -0.17, 0.17)
        return (d + rough * calm * ramp(P[:, 2] + 0.05, 0.18)) * 0.85
    return Shape(f, (-2, -2, -0.4), (2, 2, 2.4))


def tone(seed):
    """Blue channel of the rock: a value for each plate, so no two are the same stone."""
    def f(P):
        Q = P + V(seed * 7.3, 0, 0)
        bent = Q + 0.16 * np.stack([noise(Q, 1.7, 1), noise(Q, 1.7, 2), noise(Q, 1.7, 3)], axis=1)
        _, who, _ = cells(bent * V(1, 1, 1.35), 1.9, seed, 0.95)
        _, small, _ = cells(bent + 3.1, 4.6, seed + 40, 0.95)
        return 0.7 * who + 0.3 * small
    return f


def rock(shape):
    seed = sorted(SHAPES).index(shape) + 1
    sides = SHAPES[shape]
    hollow = gallery(sides, seed)

    def brink(P):
        """Where the block is broken through, between walls and vault: not quite level."""
        inside = ramp(HALF - np.maximum(np.abs(P[:, 0]), np.abs(P[:, 1])), 0.25)
        joint, who, _ = cells(P * V(1, 1, 0) + V(seed * 3.1, 0, 0.5), 2.3, seed + 80, 0.95)
        return CUT + inside * ((who - 0.55) * 0.1 - np.clip(1 - joint / 0.04, 0, 1) * 0.035)

    def block(P):
        """The tile's own outline: broken stone, but dead flat round a passage's mouth."""
        joint, who, _ = cells(P * V(1, 1, 1.2) + V(0, seed * 5.7, 0), 2.2, seed + 60, 0.95)
        broken = np.clip(0.015 + who * 0.075 + 0.02 * noise(P, 5, seed + 9) + np.clip(1 - joint / 0.04, 0, 1) * 0.03, 0, 0.11)
        d = np.full(len(P), -9.0, dtype=np.float32)
        for name, (axis, sign) in SIDES.items():
            loose = ramp(np.abs(P[:, 1 - axis]) - 1.08, 0.2) if name in sides else 1.0
            d = np.maximum(d, P[:, axis] * sign - HALF + broken * loose)
        return d

    def solid(P):
        return np.maximum(block(P), -hollow(P))

    walls = Shape(lambda P: np.maximum(solid(P), np.maximum(P[:, 2] - brink(P), -P[:, 2] - 0.02)), (-HALF, -HALF, -0.02), (HALF, HALF, CUT + 0.1))

    # The vault: the rest of the block, teeth of stone hanging from it.
    rng = np.random.default_rng(seed)
    teeth = []
    for _ in range(7):
        name = sides[rng.integers(len(sides))]
        axis, sign = SIDES[name]
        at = V(0, 0, 0)
        at[axis] = sign * rng.uniform(0.55, 1.15)
        at[1 - axis] = rng.uniform(-0.42, 0.42)
        root = APEX - 0.25 - abs(at[1 - axis]) * 0.9
        drop = rng.uniform(0.1, 0.3)
        teeth.append(limb(at + V(0, 0, root + 0.45), at + V(rng.uniform(-0.03, 0.03), 0, root + 0.12 - drop), 0.12, 0.012))
    hang = join(*teeth).bump(lambda P: 0.012 * noise(P, 14, 3), 0.012)
    vault = Shape(lambda P: np.maximum(np.minimum(solid(P), np.maximum(hang(P), block(P))), np.maximum(P[:, 2] - TOP, brink(P) - P[:, 2])), (-HALF, -HALF, CUT - 0.1), (HALF, HALF, TOP))

    sc = Sculpture(f"cave_{shape}", voxel=0.021)
    sc.add("Walls", "Rock", walls, tris=15000, shade=tone(seed), group="Walls")
    sc.add("Vault", "Rock", vault, tris=13000, shade=tone(seed), group="Vault")
    return sc


def cliff():
    """What a tile stands on: the mountain, broken off under it."""
    def f(P):
        depth = np.clip(-0.16 - P[:, 2], 0, None)
        Q = P * V(1, 1, 0.6)
        joint, who, _ = cells(Q + 0.15 * np.stack([noise(P, 1.5, 1), noise(P, 1.5, 2), noise(P, 1.5, 3)], axis=1), 1.7, 5, 0.95)
        half = HALF - 0.02 - 0.12 * ramp(depth, 0.5) - 0.34 * depth * np.sqrt(np.sqrt(depth)) - (who * 0.3 - 0.06) * ramp(depth, 0.35) - np.clip(1 - joint / 0.05, 0, 1) * 0.05
        reach = np.maximum(np.maximum(np.abs(P[:, 0]), np.abs(P[:, 1])), (np.abs(P[:, 0]) + np.abs(P[:, 1])) * 0.62)
        return np.maximum((reach - half) * 0.6, np.maximum(P[:, 2] + 0.15, -P[:, 2] - 2.6))
    sc = Sculpture("cliff", voxel=0.04)
    sc.add("Cliff", "Rock", Shape(f, (-HALF, -HALF, -2.6), (HALF, HALF, -0.15)), tris=3600, shade=tone(3))
    return sc


# ── Floors ───────────────────────────────────────────────────────────────────

def flagstones(P, scale, seed, joint, sink, heave, warp=0.09, chip=0.008):
    """Height of a paved floor: slabs of odd shapes, sunk joints, every slab its own level.
    The tile's own outline is a joint too, so two floors meet on one."""
    Q = P * V(1, 1, 0)
    Q = Q + warp * np.stack([noise(Q, 2.1, seed), noise(Q, 2.1, seed + 1), 0 * Q[:, 0]], axis=1)
    gap, who, _ = cells(Q + V(0, 0, 0.5 / scale), scale, seed, 0.75)
    gap = np.minimum(gap, (HALF - np.maximum(np.abs(P[:, 0]), np.abs(P[:, 1]))) * 2)
    edge = ramp(gap - joint * 0.4, joint)
    worn = noise(P * V(1, 1, 0), 7, seed + 5) * chip + noise(P * V(1, 1, 0), 22, seed + 6) * chip * 0.4
    return (who - 0.8) * heave + worn * edge - sink * (1 - edge), who


def paving(name, scale=1.35, seed=2, joint=0.05, sink=0.035, heave=0.022, tris=6500, voxel=0.018):
    def f(P):
        height, _ = flagstones(P, scale, seed, joint, sink, heave)
        return np.maximum(np.maximum((P[:, 2] - height) * 0.7, np.maximum(np.abs(P[:, 0]), np.abs(P[:, 1])) - HALF), -P[:, 2] - 0.18)
    sc = Sculpture(name, voxel=voxel)
    sc.add("Floor", "Flag", Shape(f, (-HALF, -HALF, -0.18), (HALF, HALF, 0.03)), tris=tris, shade=lambda P: flagstones(P, scale, seed, joint, sink, heave)[1])
    return sc


def flags():
    return paving("floor_flags")


def molten():
    """A Lava tile: the paving broken into rafts, the fire up between them."""
    sc = paving("floor_molten", scale=1.75, seed=6, joint=0.1, sink=0.17, heave=0.035, tris=7000)
    sc.add("Molten", "Molten", box((0, 0, -0.125), (HALF - 0.01, HALF - 0.01, 0.045)), voxel=0.03, tris=200)
    return sc


def dais():
    """The Sanctuary's floor: square slabs truly laid, a line of gold let in between them."""
    def gap(P):
        a = np.min([np.abs(P[:, 0] - x) for x in (-0.75, 0.75, -1.5, 1.5)], axis=0)
        b = np.min([np.abs(P[:, 1] - y) for y in (-1.5, -0.75, 0, 0.75, 1.5)], axis=0)
        ring_ = np.abs(np.abs(P[:, 0]) + np.abs(P[:, 1]) - 0.5)
        return np.minimum(np.minimum(a, b), ring_ * 0.7)

    def f(P):
        edge = ramp(gap(P) - 0.012, 0.022)
        height = noise(P * V(1, 1, 0), 6, 4) * 0.005 - 0.022 * (1 - edge) - 0.004
        return np.maximum(np.maximum((P[:, 2] - height) * 0.7, np.maximum(np.abs(P[:, 0]), np.abs(P[:, 1])) - HALF), -P[:, 2] - 0.18)
    sc = Sculpture("floor_dais", voxel=0.014)
    sc.add("Floor", "Flag", Shape(f, (-HALF, -HALF, -0.18), (HALF, HALF, 0.02)), tris=7000,
           shade=lambda P: 0.5 + 0.5 * noise(np.floor(P * V(1.34, 1.34, 0) + 0.5) + 0.5, 1.7, 3))
    sc.add("Inlay", "GoldGlow", box((0, 0, -0.0915), (HALF - 0.01, HALF - 0.01, 0.075)), voxel=0.03, tris=200)
    return sc


def chasm():
    """The Bridge's tile: a ledge at each end, and between them nothing but the fire far down."""
    def f(P):
        depth = np.clip(-P[:, 2], 0, None)
        Q = P + 0.12 * np.stack([noise(P, 1.6, 1), noise(P, 1.6, 2), noise(P, 1.6, 3)], axis=1)
        joint, who, _ = cells(Q * V(1, 1, 0.8), 2.1, 8, 0.95)
        heave = (who - 0.5) * 0.16 * ramp(depth, 0.2) - np.clip(1 - joint / 0.05, 0, 1) * 0.04
        half = HALF - 0.02 - 0.16 * depth * ramp(depth, 0.5)
        outside = np.maximum(np.abs(P[:, 0]), np.abs(P[:, 1])) - half
        pit = np.maximum(np.abs(P[:, 0]) - 0.92 - heave, np.abs(P[:, 1]) - 0.98 - heave - 0.05 * noise(P, 3, 7))
        pit = np.maximum(pit, -P[:, 2] - 2.05)
        height, _ = flagstones(P, 1.5, 9, 0.05, 0.03, 0.02)
        return np.maximum(np.maximum(outside, -pit), np.maximum((P[:, 2] - height) * 0.7, -P[:, 2] - 2.4)) * 0.9
    sc = Sculpture("floor_chasm", voxel=0.03)
    sc.add("Chasm", "Rock", Shape(f, (-HALF, -HALF, -2.4), (HALF, HALF, 0.03)), tris=9000, shade=tone(6))
    sc.add("Molten", "Molten", box((0, 0, -2.0), (1.1, 1.15, 0.03)), voxel=0.06, tris=200)
    return sc


FLOORS = {"flags": flags, "molten": molten, "dais": dais, "chasm": chasm, "cliff": cliff}


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser(prog="cave.py")
    parser.add_argument("--out", default="resources/models/temple")
    parser.add_argument("--only", nargs="*", default=None)
    parser.add_argument("--list", action="store_true")
    args = parser.parse_args(argv)
    names = args.only or [*SHAPES, *FLOORS]

    if args.list:
        print("\n".join(f"model {name}" for name in names))
        return

    for name in names:
        sc = rock(name) if name in SHAPES else FLOORS[name]()
        sc.build(ao=0.34 if name in SHAPES or name in ("cliff", "chasm") else 0.12, edge=0.035 if name in SHAPES or name in ("cliff", "chasm") else 0.02)
        sc.export(os.path.join(args.out, f"{sc.name}.glb"))


if __name__ == "__main__":
    main()
