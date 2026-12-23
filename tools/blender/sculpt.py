"""The workshop: sculpting with distance fields, for every model of the game.

A shape here is a function that says how far any point is from a surface. That makes
the things a sculptor does with putty one-liners: two forms melt into each other
(`blend`), a groove is pressed in (`carve`), a belt is *the torso itself, a little
thicker, kept between two planes* (`wrap`) — so it follows the body exactly, whatever
the pose. OpenVDB, which ships with Blender, turns the field into a mesh.

The field also knows what a miniature painter looks for, and it is baked into the
vertex colours for the game's shaders (resources/shaders/styles/painted_mini.gdshader,
resources/shaders/rock.gdshader):

    R   openness: 0 deep in a recess, where the wash pools; 1 out in the open
    G   edge: 0.5 on a flat, towards 1 on a ridge that takes a highlight, 0 in a crease
    B   free for the model: 1 by default

Axes: Blender's, Z up. A figure faces -Y; the glTF export turns that into Godot's +Z.
"""

import math
import multiprocessing
import os

import bpy
import numpy as np
import openvdb

FAR = 1e3


def V(*p):
    return np.array(p[0] if len(p) == 1 else p, dtype=np.float32)


def unit(v):
    v = V(v)
    return v / max(float(np.linalg.norm(v)), 1e-9)


def dot(P, v):
    return P[:, 0] * v[0] + P[:, 1] * v[1] + P[:, 2] * v[2]


def norm(Q):
    return np.sqrt((Q * Q).sum(axis=1))


def turn(rx=0.0, ry=0.0, rz=0.0):
    """Rotation matrix from degrees about X, then Y, then Z."""
    a, b, c = (math.radians(x) for x in (rx, ry, rz))
    X = np.array([[1, 0, 0], [0, math.cos(a), -math.sin(a)], [0, math.sin(a), math.cos(a)]])
    Y = np.array([[math.cos(b), 0, math.sin(b)], [0, 1, 0], [-math.sin(b), 0, math.cos(b)]])
    Z = np.array([[math.cos(c), -math.sin(c), 0], [math.sin(c), math.cos(c), 0], [0, 0, 1]])
    return (Z @ Y @ X).astype(np.float32)


def frame(z, hint=(0, 0, 1)):
    """A rotation whose local Z runs along `z`, its local Y as near `hint` as it can."""
    z = unit(z)
    hint = V(hint)
    if abs(float(np.dot(z, unit(hint)))) > 0.97:
        hint = V(0, 1, 0) if abs(z[1]) < 0.9 else V(1, 0, 0)
    x = unit(np.cross(hint, z))
    return np.stack([x, np.cross(z, x), z], axis=1).astype(np.float32)


class Shape:
    """A distance field and the box it is known to live in."""

    def __init__(self, f, lo, hi):
        self.f, self.lo, self.hi = f, V(lo), V(hi)

    def __call__(self, P):
        return self.f(P)

    def corners(self):
        lo, hi = self.lo, self.hi
        return np.array([[(lo, hi)[i][0], (lo, hi)[j][1], (lo, hi)[k][2]] for i in (0, 1) for j in (0, 1) for k in (0, 1)])

    def place(self, at=(0, 0, 0), rot=None, scale=1.0):
        """The shape turned, scaled, then set down at `at`."""
        R = np.eye(3, dtype=np.float32) if rot is None else rot
        at = V(at)
        box = self.corners() * scale @ R.T + at
        return Shape(lambda P: self.f((P - at) @ R / scale) * scale, box.min(0), box.max(0))

    def grow(self, by):
        return Shape(lambda P: self.f(P) - by, self.lo - by, self.hi + by)

    def mirror(self):
        """This shape and its reflection across X = 0."""
        def f(P):
            Q = P.copy()
            Q[:, 0] = -Q[:, 0]
            return np.minimum(self.f(P), self.f(Q))
        reach = max(abs(self.lo[0]), abs(self.hi[0]))
        return Shape(f, (-reach, self.lo[1], self.lo[2]), (reach, self.hi[1], self.hi[2]))

    def bump(self, g, by):
        """Pushes the surface out by `g(P)`, which must stay within ±`by`."""
        return Shape(lambda P: self.f(P) - g(P), self.lo - by, self.hi + by)


# ── Forms ────────────────────────────────────────────────────────────────────

def ball(c, r, rot=None):
    """A sphere, or an ellipsoid when `r` has three radii."""
    c = V(c)
    if np.isscalar(r):
        return Shape(lambda P: norm(P - c) - r, c - r, c + r)
    r = V(r)

    def f(P):
        k0 = norm(P / r)
        return k0 * (k0 - 1.0) / np.maximum(norm(P / (r * r)), 1e-6)
    return Shape(f, -r, r).place(c, rot)


def limb(a, b, ra, rb=None):
    """A round cone: a capsule whose two ends differ."""
    a, b = V(a), V(b)
    rb = ra if rb is None else rb
    ba = b - a
    l2 = max(float(ba @ ba), 1e-9)

    def f(P):
        pa = P - a
        h = np.clip(dot(pa, ba) / l2, 0.0, 1.0)
        return norm(pa - h[:, None] * ba) - (ra + (rb - ra) * h)
    return Shape(f, np.minimum(a - ra, b - rb), np.maximum(a + ra, b + rb))


def rope(points, radii, k=0.0):
    """A limb through several points."""
    if np.isscalar(radii):
        radii = [radii] * len(points)
    return blend(*[limb(points[i], points[i + 1], radii[i], radii[i + 1]) for i in range(len(points) - 1)], k=k)


def curve(points, count=8):
    """Points along a Catmull-Rom curve, for `rope`."""
    p = [V(q) for q in points]
    p = [2 * p[0] - p[1]] + p + [2 * p[-1] - p[-2]]
    out = []
    for i in range(1, len(p) - 2):
        for j in range(count):
            t = j / count
            out.append(0.5 * (2 * p[i] + (p[i + 1] - p[i - 1]) * t + (2 * p[i - 1] - 5 * p[i] + 4 * p[i + 1] - p[i + 2]) * t * t
                              + (3 * p[i] - p[i - 1] - 3 * p[i + 1] + p[i + 2]) * t ** 3))
    return out + [p[-2]]


def box(c, half, r=0.0, rot=None):
    """A block, its edges rounded by `r`."""
    half = V(half)

    def f(P):
        q = np.abs(P) - (half - r)
        return norm(np.maximum(q, 0.0)) + np.minimum(q.max(axis=1), 0.0) - r
    return Shape(f, -half, half).place(c, rot)


def drum(a, b, ra, rb=None, r=0.0):
    """A cylinder or truncated cone between two points, its rims rounded by `r`."""
    a, b = V(a), V(b)
    rb = ra if rb is None else rb
    h = float(np.linalg.norm(b - a))
    slope = (rb - ra) / max(h, 1e-6)
    lean = 1.0 / math.sqrt(1.0 + slope * slope)
    m = max(ra, rb)

    def f(P):
        rho = np.sqrt(P[:, 0] ** 2 + P[:, 1] ** 2)
        side = (rho - (ra + (rb - ra) * np.clip(P[:, 2] / h, 0, 1))) * lean + r
        cap = np.abs(P[:, 2] - h / 2) - h / 2 + r
        return np.minimum(np.maximum(side, cap), 0) + np.sqrt(np.maximum(side, 0) ** 2 + np.maximum(cap, 0) ** 2) - r
    return Shape(f, (-m, -m, 0), (m, m, h)).place(a, frame(b - a))


def ring(c, R, r, axis=(0, 0, 1), squash=1.0):
    """A torus round `axis`; `squash` flattens its section along it."""
    def f(P):
        rho = np.sqrt(P[:, 0] ** 2 + P[:, 1] ** 2) - R
        return (np.sqrt(rho ** 2 + (P[:, 2] / squash) ** 2) - r) * min(squash, 1.0)
    return Shape(f, (-R - r, -R - r, -r * squash), (R + r, R + r, r * squash)).place(c, frame(axis))


def _polygon(pts):
    """Signed distance to a closed polygon in the plane."""
    pts = np.array(pts, dtype=np.float32)

    def f(x, y):
        d = np.full(x.shape, FAR, dtype=np.float32)
        inside = np.zeros(x.shape, dtype=bool)
        for i in range(len(pts)):
            a, b = pts[i], pts[i - 1]
            ex, ey = b - a
            wx, wy = x - a[0], y - a[1]
            t = np.clip((wx * ex + wy * ey) / max(ex * ex + ey * ey, 1e-12), 0, 1)
            d = np.minimum(d, (wx - ex * t) ** 2 + (wy - ey * t) ** 2)
            if a[1] != b[1]:
                inside ^= ((a[1] > y) != (b[1] > y)) & (x < (b[0] - a[0]) * (y - a[1]) / (b[1] - a[1]) + a[0])
        d = np.sqrt(d)
        return np.where(inside, -d, d)
    return f, pts.min(0), pts.max(0)


def lathe(profile, r=0.0):
    """A profile of (radius, height) points turned round Z. Radii from 0 out."""
    g, lo, hi = _polygon([(max(x, -0.0), z) for x, z in profile])
    m = hi[0] + r
    # A profile that touches the axis is solid through it: reflect so no seam forms there.
    pts = [(x, z) for x, z in profile]
    if min(x for x, _ in pts) <= 1e-6:
        g, _, _ = _polygon(pts + [(-x, z) for x, z in reversed(pts)])
    return Shape(lambda P: g(np.sqrt(P[:, 0] ** 2 + P[:, 1] ** 2), P[:, 2]) - r, (-m, -m, lo[1] - r), (m, m, hi[1] + r))


def plate(outline, half, r=0.0):
    """An outline in local XY given a thickness along Z: blades, badges, key bits."""
    g, lo, hi = _polygon(outline)

    def f(P):
        a = g(P[:, 0], P[:, 1]) + r
        b = np.abs(P[:, 2]) - half + r
        return np.minimum(np.maximum(a, b), 0) + np.sqrt(np.maximum(a, 0) ** 2 + np.maximum(b, 0) ** 2) - r
    return Shape(f, (lo[0], lo[1], -half), (hi[0], hi[1], half))


def blade(outline, half, bevel=1.0):
    """A plate ground to an edge: thickness runs out towards the outline."""
    g, lo, hi = _polygon(outline)
    lean = 1.0 / math.sqrt(1 + bevel * bevel)

    def f(P):
        a = g(P[:, 0], P[:, 1])
        return np.maximum(a, np.maximum(np.abs(P[:, 2]) - half, (np.abs(P[:, 2]) + a * bevel) * lean))
    return Shape(f, (lo[0], lo[1], -half), (hi[0], hi[1], half))


def slab(at, normal, half):
    """Everything between two planes: what `wrap` keeps."""
    at, n = V(at), unit(normal)
    return Shape(lambda P: np.abs(dot(P - at, n)) - half, (-FAR,) * 3, (FAR,) * 3)


def side(at, normal):
    """The half of space behind a plane: `normal` points out of it."""
    at, n = V(at), unit(normal)
    return Shape(lambda P: dot(P - at, n), (-FAR,) * 3, (FAR,) * 3)


# ── Putty ────────────────────────────────────────────────────────────────────

def blend(*shapes, k=0.03):
    """One form out of several, melting into each other over `k`."""
    shapes = [s for s in shapes if s is not None]
    lo = np.min([s.lo for s in shapes], axis=0) - k * 0.25
    hi = np.max([s.hi for s in shapes], axis=0) + k * 0.25

    def f(P):
        d = shapes[0](P)
        for s in shapes[1:]:
            e = s(P)
            if k <= 0:
                d = np.minimum(d, e)
            else:
                h = np.maximum(k - np.abs(d - e), 0.0) / k
                d = np.minimum(d, e) - h * h * k * 0.25
        return d
    return Shape(f, lo, hi)


def join(*shapes):
    return blend(*shapes, k=0)


def carve(a, *tools, k=0.01):
    """`a` with the tools pressed into it."""
    def f(P):
        d = a(P)
        for t in tools:
            e = -t(P)
            h = np.maximum(k - np.abs(d - e), 0.0) / max(k, 1e-9)
            d = np.maximum(d, e) + h * h * k * 0.25
        return d
    return Shape(f, a.lo, a.hi)


def keep(a, *zones, k=0.008):
    """What of `a` lies inside every zone."""
    def f(P):
        d = a(P)
        for z in zones:
            e = z(P)
            h = np.maximum(k - np.abs(d - e), 0.0) / max(k, 1e-9)
            d = np.maximum(d, e) + h * h * k * 0.25
        return d
    lo = np.max([a.lo] + [z.lo for z in zones], axis=0)
    hi = np.min([a.hi] + [z.hi for z in zones], axis=0)
    return Shape(f, lo, hi)


def wrap(body, thick, *zones, k=0.008):
    """A strap, cuff or hem: the body itself, thicker, kept inside the zones."""
    return keep(body.grow(thick), *zones, k=k)


# ── Noise ────────────────────────────────────────────────────────────────────

def _hash(i, j, k, seed):
    n = (i.astype(np.int64) * 374761393 + j.astype(np.int64) * 668265263 + k.astype(np.int64) * 2147483647 + seed * 1274126177) & 0xFFFFFFFF
    n = ((n ^ (n >> 13)) * 1274126177) & 0xFFFFFFFF
    return ((n ^ (n >> 16)) & 0xFFFF).astype(np.float32) / 65535.0


def noise(P, scale, seed=0):
    """Smooth value noise in [-1, 1]."""
    Q = P * scale
    i = np.floor(Q)
    f = Q - i
    f = f * f * (3 - 2 * f)
    i = i.astype(np.int64)
    out = np.zeros(len(P), dtype=np.float32)
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                w = (f[:, 0] if dx else 1 - f[:, 0]) * (f[:, 1] if dy else 1 - f[:, 1]) * (f[:, 2] if dz else 1 - f[:, 2])
                out += w * _hash(i[:, 0] + dx, i[:, 1] + dy, i[:, 2] + dz, seed)
    return out * 2 - 1


def cells(P, scale, seed=0, jitter=0.8):
    """Broken plates: (distance to the joint, a number per plate, its random tilt)."""
    Q = P * scale
    i = np.floor(Q)
    f = Q - i
    i = i.astype(np.int64)
    d1 = np.full(len(P), 9.0, dtype=np.float32)
    d2 = d1.copy()
    who = np.zeros(len(P), dtype=np.float32)
    rel = np.zeros_like(P)
    for dx in (-1, 0, 1):
        for dy in (-1, 0, 1):
            for dz in (-1, 0, 1):
                a, b, c = i[:, 0] + dx, i[:, 1] + dy, i[:, 2] + dz
                o = np.stack([dx + 0.5 + jitter * (_hash(a, b, c, seed) - 0.5),
                              dy + 0.5 + jitter * (_hash(a, b, c, seed + 1) - 0.5),
                              dz + 0.5 + jitter * (_hash(a, b, c, seed + 2) - 0.5)], axis=1) - f
                d = norm(o)
                near = d < d1
                d2 = np.where(near, d1, np.minimum(d2, d))
                who = np.where(near, _hash(a, b, c, seed + 3), who)
                rel = np.where(near[:, None], -o, rel)
                d1 = np.where(near, d, d1)
    return (d2 - d1) / scale, who, rel / scale


# ── From field to mesh ───────────────────────────────────────────────────────

BLOCK = 8


def _polygonise(shape, h, pad=3):
    """Samples the field, finely only where the surface is, and meshes it."""
    lo = shape.lo - pad * h
    dims = np.ceil((shape.hi + pad * h - lo) / h / BLOCK).astype(int)
    grid = np.full(tuple(dims * BLOCK), h * 4, dtype=np.float32)

    idx = np.stack(np.meshgrid(*[np.arange(n) for n in dims], indexing="ij"), axis=-1).reshape(-1, 3)
    centre = (idx * BLOCK + (BLOCK - 1) / 2) * h + lo
    d = np.concatenate([shape(c.astype(np.float32)) for c in np.array_split(centre, max(1, len(centre) // 200000))])
    reach = BLOCK * h * 0.87 * 1.6 + 3 * h

    for i, j, k in idx[d < -reach]:
        grid[i * BLOCK:(i + 1) * BLOCK, j * BLOCK:(j + 1) * BLOCK, k * BLOCK:(k + 1) * BLOCK] = -h * 4

    near = idx[np.abs(d) <= reach]
    local = np.stack(np.meshgrid(*[np.arange(BLOCK)] * 3, indexing="ij"), axis=-1).reshape(-1, 3)
    for chunk in np.array_split(near, max(1, len(near) // 400)):
        P = ((chunk[:, None, :] * BLOCK + local[None]) * h + lo).reshape(-1, 3).astype(np.float32)
        values = shape(P).reshape(len(chunk), BLOCK, BLOCK, BLOCK)
        for (i, j, k), v in zip(chunk, values):
            grid[i * BLOCK:(i + 1) * BLOCK, j * BLOCK:(j + 1) * BLOCK, k * BLOCK:(k + 1) * BLOCK] = v

    vdb = openvdb.FloatGrid(h * 4)
    vdb.copyFromArray(np.clip(grid, -h * 4, h * 4))
    points, quads = vdb.convertToQuads(isovalue=0.0)
    return (points * h + lo).astype(np.float32), quads


def gradient(shape, P, e):
    out = np.empty_like(P)
    for axis in range(3):
        step = np.zeros(3, dtype=np.float32)
        step[axis] = e
        out[:, axis] = shape(P + step) - shape(P - step)
    return out / np.maximum(norm(out), 1e-9)[:, None]


def _bake(shape, whole, P, fine, reach):
    """What the painter sees at each vertex: how open it is, and whether it is an edge."""
    N = gradient(shape, P, fine * 0.5)
    T = np.cross(N, np.where(np.abs(N[:, 2:3]) < 0.9, V(0, 0, 1), V(1, 0, 0)))
    T /= np.maximum(norm(T), 1e-9)[:, None]
    B = np.cross(N, T)

    bend = np.zeros(len(P), dtype=np.float32)
    for a in range(6):
        t = math.tau * a / 6
        bend += shape(P + (T * math.cos(t) + B * math.sin(t)) * fine)
    edge = np.clip(0.5 + (bend / 6 - shape(P)) / fine * 0.9, 0, 1)

    shut = np.zeros(len(P), dtype=np.float32)
    total = 0.0
    for step, weight in ((0.12, 1.0), (0.3, 0.9), (0.6, 0.7), (1.0, 0.5)):
        d = reach * step
        seen = sum(whole(P + unit_rows(N + lean) * d) for lean in (0 * T, 0.8 * T, -0.8 * T, 0.8 * B, -0.8 * B)) / 5
        shut += weight * np.clip(1 - seen / (d * 0.8), 0, 1)
        total += weight
    return np.clip(1 - shut / total, 0, 1), edge


def _sculpt(part, whole, edge, ao):
    """One part's mesh and paint, or None if there is nothing of it."""
    _, _, shape, voxel, _, shade, _ = part
    points, quads = _polygonise(shape, voxel)
    if len(points) == 0:
        return None
    open_, edges = _bake(shape, whole, points, max(edge, voxel * 1.6), ao)
    blue = np.ones(len(points), dtype=np.float32) if shade is None else np.clip(shade(points), 0, 1).astype(np.float32)
    return points, quads, open_, edges, blue


_task = None


def _each(work, items):
    """`work` over every item, on forked workers: the parts of a model don't depend on
    each other, and forking spares having to pickle their closures."""
    global _task
    _task = lambda i: work(items[i])
    workers = min(len(items), int(os.environ.get("SCULPT_WORKERS", "4")))
    with multiprocessing.get_context("fork").Pool(workers) as pool:
        return pool.map(_run_task, range(len(items)), chunksize=1)


def _run_task(i):
    return _task(i)


def unit_rows(Q):
    return Q / np.maximum(norm(Q), 1e-9)[:, None]


def material(name):
    found = bpy.data.materials.get(name)
    if found:
        return found
    made = bpy.data.materials.new(name)
    made.use_nodes = True
    return made


class Sculpture:
    """A model being built: named parts, each in the material it is made of."""

    def __init__(self, name, voxel=0.006):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        self.name, self.voxel, self.parts = name, voxel, []

    def add(self, name, mat, shape, voxel=None, tris=None, shade=None, group=None):
        """`shade(P)` fills the vertices' blue channel; `group` splits the export into nodes."""
        self.parts.append((name, mat, shape, voxel or self.voxel, tris, shade, group or self.name))
        return shape

    def build(self, tris=26000, ao=0.16, edge=0.012, flat=False):
        shapes = [p[2] for p in self.parts]

        def whole(P):
            d = np.full(len(P), FAR, dtype=np.float32)
            for s in shapes:
                near = np.all((P > s.lo - ao) & (P < s.hi + ao), axis=1)
                if near.any():
                    d[near] = np.minimum(d[near], s(P[near]))
            return d

        meshed = []
        for (name, mat, shape, voxel, budget, shade, group), found in zip(self.parts, _each(
                lambda part: _sculpt(part, whole, edge, ao), self.parts)):
            if found is None:
                print(f"  ! {self.name}/{name}: empty")
                continue
            meshed.append((name, mat, *found, budget, group))

        # Parts share the budget by the room they take, but a small part keeps enough to
        # stay round: a face matters more than a coat tail.
        share = {i: len(m[3]) ** 0.75 for i, m in enumerate(meshed) if m[7] is None}
        spent = sum(m[7] or 0 for m in meshed)
        scale = max(tris - spent, 0) / max(sum(share.values()), 1)

        for i, (name, mat, points, quads, open_, edges, blue, budget, group) in enumerate(meshed):
            mesh = bpy.data.meshes.new(name)
            mesh.from_pydata(points.tolist(), [], quads.tolist())
            mesh.validate()
            colour = mesh.color_attributes.new("Paint", "FLOAT_COLOR", "POINT")
            assert len(mesh.vertices) == len(points), name
            colour.data.foreach_set("color", np.stack([open_, edges, blue, np.ones_like(blue)], axis=1).ravel())
            mesh.materials.append(material(mat))
            obj = bpy.data.objects.new(name, mesh)
            bpy.context.collection.objects.link(obj)
            obj["group"] = group
            bpy.context.view_layer.objects.active = obj
            obj.select_set(True)

            target = budget or max(120, share[i] * scale)
            now = 2 * len(quads)
            if target < now:
                mod = obj.modifiers.new("Decimate", "DECIMATE")
                mod.ratio = target / now
                bpy.ops.object.modifier_apply(modifier=mod.name)
            for poly in obj.data.polygons:
                poly.use_smooth = not flat
            obj.select_set(False)
        return self

    def export(self, path, merge=True):
        """Writes the .glb, one node per group; returns how many triangles went in."""
        groups = {}
        for obj in list(bpy.context.scene.objects):
            groups.setdefault(obj["group"], []).append(obj)

        for name, objs in groups.items():
            bpy.ops.object.select_all(action="DESELECT")
            for obj in objs:
                obj.select_set(True)
            bpy.context.view_layer.objects.active = objs[0]
            if merge and len(objs) > 1:
                bpy.ops.object.join()
            objs[0].name = name
            objs[0].data.name = name

        count = 0
        for obj in bpy.context.scene.objects:
            obj.data.calc_loop_triangles()
            count += len(obj.data.loop_triangles)

        os.makedirs(os.path.dirname(os.path.abspath(path)), exist_ok=True)
        bpy.ops.export_scene.gltf(
            filepath=os.path.abspath(path), export_format="GLB", use_selection=False, export_yup=True,
            export_apply=True, export_vertex_color="ACTIVE", export_all_vertex_colors=False,
            export_active_vertex_color_when_no_material=True, export_animations=False, export_texcoords=False)
        print(f"wrote {os.path.basename(path)} — {count} triangles")
        return count
