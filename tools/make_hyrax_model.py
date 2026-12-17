#!/usr/bin/env python3
"""
Builds the rock hyrax model (hyrax.glb) used by both engines.

The body and head are sculpted as smooth signed-distance shapes (ellipsoids and
capsules blended with a smooth minimum), meshed with marching cubes, and coloured
per vertex: grizzled brown-grey fur, a darker back, a cream belly, the dark dorsal
gland, pale brows, dark nose and feet, plus baked ambient occlusion. The two upper
tusks, eyes (with a catch-light), whiskers and lower jaw are separate meshes.

Node layout (glTF, +Y up, model faces +Z, ground at y = 0):

    Hyrax
      Torso            body, legs and feet
      Head             pivot at the neck; turns and tilts
        EyeL / EyeR    pivot at the eye centre; scale Y to blink
        EarL / EarR    pivot at the ear base; tilt to flick
        Tusks          two pointed fangs
        Whiskers
        Jaw            pivot at the jaw hinge; tilt to open the mouth
          Tongue       pivot at its root; scale Z to stick it out (a blep)
      Burrow           dirt ring and hole; views move it off the body to the ground

Run:  python3 tools/make_hyrax_model.py
Writes godot/assets/animal/hyrax.glb and unity/Assets/Resources/Models/hyrax.glb.
Needs numpy and scikit-image.
"""
import json
import os
import struct

import numpy as np
from skimage import measure

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUTPUTS = [
    os.path.join(ROOT, "godot", "assets", "animal", "hyrax.glb"),
    os.path.join(ROOT, "unity", "Assets", "Resources", "Models", "hyrax.glb"),
]

# Proportions from rock hyrax photos, pushed a little toward a cartoon: a chunky low loaf
# with no real neck, a blunt snout with a big black nose, small round ears, heavy brows
# over small dark eyes (that sleepy, grumpy look), and two pointed fangs.
HEAD_PIVOT = np.array([0.0, 0.4, 0.2])   # where the head meets the body, model space
HEAD_SCALE = 1.15
JAW_PIVOT = np.array([0.0, -0.045, 0.16])  # in (unscaled) head space
EYE_RADIUS = 0.05
EYES = [np.array([s * 0.108, 0.075, 0.18]) for s in (-1.0, 1.0)]   # (unscaled) head space
EARS = [np.array([s * 0.125, 0.165, 0.0]) for s in (-1.0, 1.0)]  # ear bases, (unscaled) head space
TONGUE_PIVOT = np.array([0.0, -0.03, 0.06])  # in jaw space; the tongue slides out from here


# ---------------------------------------------------------------- SDF primitives

def ellipsoid(p, c, r):
    q = (p - c) / r
    k0 = np.linalg.norm(q, axis=-1)
    k1 = np.linalg.norm(q / r, axis=-1)
    return k0 * (k0 - 1.0) / np.maximum(k1, 1e-6)


def rotated_ellipsoid(p, c, r, yaw=0.0, pitch=0.0, roll=0.0):
    local = (p - c) @ rotation(yaw, pitch, roll)  # row vectors: p @ R == R^T p
    return ellipsoid(local, np.zeros(3), r)


def capsule(p, a, b, ra, rb=None):
    rb = ra if rb is None else rb
    pa, ba = p - a, b - a
    h = np.clip((pa @ ba) / (ba @ ba), 0.0, 1.0)
    return np.linalg.norm(pa - h[..., None] * ba, axis=-1) - (ra + (rb - ra) * h)


def smin(a, b, k):
    h = np.clip(0.5 + 0.5 * (b - a) / k, 0.0, 1.0)
    return b + (a - b) * h - k * h * (1.0 - h)


def smax(a, b, k):
    return -smin(-a, -b, k)


def rotation(yaw, pitch, roll):
    cy, sy = np.cos(yaw), np.sin(yaw)
    cp, sp = np.cos(pitch), np.sin(pitch)
    cr, sr = np.cos(roll), np.sin(roll)
    ry = np.array([[cy, 0, sy], [0, 1, 0], [-sy, 0, cy]])
    rx = np.array([[1, 0, 0], [0, cp, -sp], [0, sp, cp]])
    rz = np.array([[cr, -sr, 0], [sr, cr, 0], [0, 0, 1]])
    return ry @ rx @ rz


def mirror_x(p):
    q = p.copy()
    q[..., 0] = np.abs(q[..., 0])
    return q


# ---------------------------------------------------------------- the hyrax

def torso_sdf(p):
    m = mirror_x(p)
    # A fuzzy potato: one big round loaf, wider than it is tall, the head sunk into it.
    d = ellipsoid(p, np.array([0.0, 0.3, -0.06]), np.array([0.32, 0.3, 0.36]))         # potato
    # Pear-shaped from behind: a big, low, wide bottom under narrower shoulders.
    d = smin(d, ellipsoid(p, np.array([0.0, 0.27, -0.25]), np.array([0.37, 0.29, 0.27])), 0.14)  # round rump
    d = smin(d, ellipsoid(p, np.array([0.0, 0.19, -0.12]), np.array([0.39, 0.18, 0.32])), 0.12)  # saggy belly
    d = smin(d, ellipsoid(p, np.array([0.0, 0.27, 0.14]), np.array([0.25, 0.23, 0.2])), 0.12)    # chubby chest
    d = smin(d, ellipsoid(p, HEAD_PIVOT + [0, 0.0, 0.0], np.array([0.2, 0.17, 0.14])), 0.12)     # no neck at all
    # Stubby legs poking out under the loaf, with dark padded feet.
    d = smin(d, capsule(m, np.array([0.12, 0.12, 0.17]), np.array([0.125, 0.035, 0.22]), 0.05, 0.048), 0.05)
    d = smin(d, ellipsoid(m, np.array([0.125, 0.026, 0.245]), np.array([0.055, 0.028, 0.06])), 0.03)
    d = smin(d, ellipsoid(m, np.array([0.17, 0.026, -0.12]), np.array([0.06, 0.028, 0.08])), 0.06)
    return np.maximum(d, -p[..., 1] + 0.0)  # flat soles


def loaf_sdf(p):
    """The torso without its legs: what the low-poly shell is wrapped onto (feet are added as blocks)."""
    d = ellipsoid(p, np.array([0.0, 0.3, -0.06]), np.array([0.32, 0.3, 0.36]))
    d = smin(d, ellipsoid(p, np.array([0.0, 0.27, -0.25]), np.array([0.37, 0.29, 0.27])), 0.14)
    d = smin(d, ellipsoid(p, np.array([0.0, 0.19, -0.12]), np.array([0.39, 0.18, 0.32])), 0.12)
    d = smin(d, ellipsoid(p, np.array([0.0, 0.27, 0.14]), np.array([0.25, 0.23, 0.2])), 0.12)
    d = smin(d, ellipsoid(p, HEAD_PIVOT, np.array([0.2, 0.17, 0.14])), 0.12)
    return np.maximum(d, 0.06 - p[..., 1])


def head_sdf(q):
    """Head space: origin at the neck pivot. Only big forms: skull, cheeks, snout."""
    m = mirror_x(q)
    d = ellipsoid(q, np.array([0.0, 0.07, 0.07]), np.array([0.16, 0.135, 0.16]))         # round skull
    d = smin(d, ellipsoid(m, np.array([0.085, -0.005, 0.12]), np.array([0.11, 0.095, 0.11])), 0.07)  # chubby cheeks
    return smin(d, ellipsoid(q, np.array([0.0, 0.0, 0.22]), np.array([0.09, 0.078, 0.1])), 0.06)   # blunt snout


def ear_sdf(e):
    """Ear space: origin at the base; a small round furry ear, slightly cupped."""
    d = ellipsoid(e, np.array([0.0, 0.035, 0.0]), np.array([0.046, 0.042, 0.022]))
    d = smax(d, -ellipsoid(e, np.array([0.0, 0.04, 0.02]), np.array([0.03, 0.028, 0.016])), 0.01)
    return d


def tongue_sdf(t):
    """Tongue space: origin at the back of the tongue; it points out along +z."""
    d = ellipsoid(t, np.array([0.0, 0.0, 0.07]), np.array([0.034, 0.012, 0.075]))
    return smax(d, -capsule(t, np.array([0.0, 0.012, 0.03]), np.array([0.0, 0.012, 0.15]), 0.004), 0.006)


def jaw_sdf(j):
    """Jaw space: origin at the hinge."""
    # A small chin tucked under the snout; it shows when the mouth opens.
    d = ellipsoid(j, np.array([0.0, -0.022, 0.06]), np.array([0.06, 0.03, 0.085]))
    return smin(d, ellipsoid(j, np.array([0.0, -0.012, 0.0]), np.array([0.08, 0.045, 0.06])), 0.03)


def head_to_model(q):
    return q + HEAD_PIVOT


def whole_sdf(p):
    """Everything in model space (for baked occlusion)."""
    q = (p - HEAD_PIVOT) / HEAD_SCALE
    d = smin(torso_sdf(p), head_sdf(q) * HEAD_SCALE, 0.05)
    return np.minimum(d, jaw_sdf(q - JAW_PIVOT) * HEAD_SCALE)


# ---------------------------------------------------------------- colours

def srgb(r, g, b):
    return np.array([r, g, b])


FUR = srgb(0.56, 0.48, 0.39)        # grizzled grey-brown
FUR_DARK = srgb(0.36, 0.30, 0.24)   # darker along the back
FUR_TIP = srgb(0.74, 0.66, 0.54)    # pale hair tips (the grizzle)
CHEST = srgb(0.80, 0.64, 0.45)      # buff throat and chest
EYERING = srgb(0.76, 0.70, 0.60)    # pale ring and brow spot round each eye
SNOUT = srgb(0.42, 0.36, 0.30)
GLAND = srgb(0.26, 0.2, 0.15)
TUFT = srgb(0.62, 0.47, 0.28)       # the contrasting hair patch round the gland
NOSE = srgb(0.07, 0.06, 0.06)
PAD = srgb(0.24, 0.21, 0.25)        # rubbery purplish-grey paw pads
EAR_INNER = srgb(0.30, 0.25, 0.21)
EAR_RIM = srgb(0.80, 0.73, 0.62)
LIP = srgb(0.42, 0.24, 0.24)
TONGUE = srgb(0.86, 0.46, 0.48)
DIRT = srgb(0.62, 0.44, 0.30)
HOLE = srgb(0.16, 0.10, 0.08)


def hash3(p, seed):
    v = np.sin(p @ np.array([127.1, 311.7, 74.7]) * 7.31 + seed) * 43758.5453
    return v - np.floor(v)


def smooth_noise(p, scale, seed):
    s = p * scale
    return (np.sin(s[:, 0] * 1.7 + seed) * np.sin(s[:, 1] * 2.3 + seed * 1.3) * np.sin(s[:, 2] * 1.9 + seed * 0.7)
            + 0.5 * np.sin(s[:, 0] * 4.1 + s[:, 2] * 3.3 + seed * 2.1)) / 1.5


def mix(a, b, t):
    t = np.clip(t, 0.0, 1.0)[:, None]
    return a * (1.0 - t) + b * t


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def fur_colour(p, n, is_head):
    """Flat colour blocks per facet (p, n are face centroids and normals, model space)."""
    count = len(p)
    up = n[:, 1]
    c = np.tile(FUR, (count, 1))
    if not is_head:
        c = np.where((up > 0.6)[:, None], FUR_DARK, c)                # darker saddle along the back
    under = (up < -0.2) | ((p[:, 1] < 0.24) & (up < 0.25))
    if not is_head:
        under |= (p[:, 2] > 0.12) & (n[:, 2] > 0.35) & (p[:, 1] < 0.4)  # buff chest
    c = np.where(under[:, None], CHEST, c)
    if is_head:
        q = p - HEAD_PIVOT
        m = q.copy()
        m[:, 0] = np.abs(m[:, 0])
        c = np.where(((q[:, 1] < -0.04) & (q[:, 2] > 0.08))[:, None], CHEST, c)        # buff chin
        c = np.where(((q[:, 2] > 0.22) & (up > 0.2))[:, None], SNOUT, c)                # darker snout bridge
    # A little per-facet variation, like the rocks.
    c = c * (0.98 + 0.04 * hash3(np.round(p * 400.0), 9.0))[:, None]
    return c


def baked_occlusion(p, n):
    """Classic SDF ambient occlusion: how much the surroundings hug each point."""
    occ = np.zeros(len(p))
    weight = 1.0
    for i in range(1, 6):
        h = 0.015 * i * i
        occ += weight * (h - whole_sdf(p + n * h))
        weight *= 0.6
    return np.clip(1.0 - 3.2 * occ, 0.35, 1.0)


# ---------------------------------------------------------------- meshing

def icosphere(subdivisions):
    t = (1.0 + 5.0 ** 0.5) / 2.0
    verts = [np.array(v, float) for v in ((-1, t, 0), (1, t, 0), (-1, -t, 0), (1, -t, 0), (0, -1, t), (0, 1, t),
                                          (0, -1, -t), (0, 1, -t), (t, 0, -1), (t, 0, 1), (-t, 0, -1), (-t, 0, 1))]
    faces = [(0, 11, 5), (0, 5, 1), (0, 1, 7), (0, 7, 10), (0, 10, 11), (1, 5, 9), (5, 11, 4), (11, 10, 2),
             (10, 7, 6), (7, 1, 8), (3, 9, 4), (3, 4, 2), (3, 2, 6), (3, 6, 8), (3, 8, 9), (4, 9, 5),
             (2, 4, 11), (6, 2, 10), (8, 6, 7), (9, 8, 1)]
    verts = [v / np.linalg.norm(v) for v in verts]
    for _ in range(subdivisions):
        cache, out = {}, []

        def mid(a, b):
            key = (min(a, b), max(a, b))
            if key not in cache:
                v = verts[a] + verts[b]
                verts.append(v / np.linalg.norm(v))
                cache[key] = len(verts) - 1
            return cache[key]
        for a, b, c in faces:
            ab, bc, ca = mid(a, b), mid(b, c), mid(c, a)
            out += [(a, ab, ca), (b, bc, ab), (c, ca, bc), (ab, bc, ca)]
        faces = out
    return np.array(verts), np.array(faces, dtype=np.int64)


def wrap(sdf, center, subdivisions, reach=1.0):
    """Shrink-wrap an icosphere onto an SDF from a point inside it: even, chunky low-poly facets."""
    dirs, faces = icosphere(subdivisions)
    center = np.asarray(center, float)
    lo, hi = np.zeros(len(dirs)), np.full(len(dirs), reach)
    for _ in range(40):
        t = (lo + hi) * 0.5
        inside = sdf(center + dirs * t[:, None]) < 0.0
        lo, hi = np.where(inside, t, lo), np.where(inside, hi, t)
    return center + dirs * lo[:, None], faces


def wrap_uv(sdf, center, segments, rings, reach=1.0):
    """Shrink-wrap a lat-long sphere whose poles point nose and tail (+z / -z), like a 3D artist's
    starting cylinder: edge loops ring the body, and one meridian runs along the spine, so colour
    borders (dark back, pale belly) follow clean edge lines instead of zig-zagging."""
    dirs = [[0.0, 0.0, 1.0]]
    for i in range(1, rings):
        th = np.pi * i / rings
        for j in range(segments):
            ph = np.pi / 2 + 2 * np.pi * j / segments
            dirs.append([np.sin(th) * np.cos(ph), np.sin(th) * np.sin(ph), np.cos(th)])
    dirs.append([0.0, 0.0, -1.0])
    dirs = np.array(dirs)
    last = len(dirs) - 1
    faces = []
    for j in range(segments):
        faces.append((0, 1 + j, 1 + (j + 1) % segments))
    for i in range(rings - 2):
        for j in range(segments):
            a, b = 1 + i * segments + j, 1 + i * segments + (j + 1) % segments
            faces += [(a, a + segments, b), (b, a + segments, b + segments)]
    base = 1 + (rings - 2) * segments
    for j in range(segments):
        faces.append((last, base + (j + 1) % segments, base + j))
    center = np.asarray(center, float)
    lo, hi = np.zeros(len(dirs)), np.full(len(dirs), reach)
    for _ in range(40):
        t = (lo + hi) * 0.5
        inside = sdf(center + dirs * t[:, None]) < 0.0
        lo, hi = np.where(inside, t, lo), np.where(inside, hi, t)
    return center + dirs * lo[:, None], np.array(faces)


def surface_frame(sdf, point):
    """Snap a point onto an SDF surface; return it with a frame (side, up, normal)."""
    p = np.asarray(point, float)[None]
    for _ in range(4):
        n = sdf_normals(sdf, p)
        p = p - sdf(p)[:, None] * n
    n = sdf_normals(sdf, p)[0]
    side = np.cross([0.0, 1.0, 0.0], n)
    side /= np.linalg.norm(side)
    up = np.cross(n, side)
    return p[0], side, up, n


def oriented_blob(center, frame, radii, subdivisions=1):
    """A faceted ellipsoid lying on a surface: radii along (side, up, normal)."""
    d, f = icosphere(subdivisions)
    side, up, normal = frame
    v = center + (d[:, :1] * radii[0]) * side + (d[:, 1:2] * radii[1]) * up + (d[:, 2:] * radii[2]) * normal
    return v, f


def flat(verts, faces, inside=None):
    """Unshare vertices so every facet shades flat; returns verts, normals, faces, centroids, face normals.
    inside(centroids) gives a point inside the shape behind each facet (default: the mesh centre)."""
    a, b, c = verts[faces[:, 0]], verts[faces[:, 1]], verts[faces[:, 2]]
    fn = np.cross(b - a, c - a)
    centroid = (a + b + c) / 3.0
    ref = inside(centroid) if inside else verts.mean(axis=0)
    flip = np.sum(fn * (centroid - ref), axis=1) < 0   # wind outward
    fn[flip] *= -1.0
    fn /= np.maximum(np.linalg.norm(fn, axis=1, keepdims=True), 1e-12)
    tri = np.where(flip[:, None], faces[:, ::-1], faces)
    v = verts[tri.reshape(-1)]
    n = np.repeat(fn, 3, axis=0)
    f = np.arange(len(v), dtype=np.uint32).reshape(-1, 3)
    return v, n, f, centroid, fn


def flat_colours(face_colours):
    return np.repeat(face_colours, 3, axis=0)


def blob(center, radii, subdivisions=1):
    """A small faceted ellipsoid (feet, nose, clods)."""
    d, f = icosphere(subdivisions)
    return d * np.asarray(radii) + np.asarray(center), f


def merge_raw(*parts):
    verts, faces, offset = [], [], 0
    for v, f in parts:
        verts.append(v)
        faces.append(f + offset)
        offset += len(v)
    return np.vstack(verts), np.vstack(faces)


def lowpoly_part(parts, colour_fn):
    """Flat-shade each raw (verts, faces) part separately, colour each facet, and merge."""
    vs, ns, fs, cs, offset = [], [], [], [], 0
    for part in parts:
        fv, fn_, ff, cen, nrm = flat(*part)
        vs.append(fv); ns.append(fn_); fs.append(ff + offset); cs.append(flat_colours(colour_fn(cen, nrm)))
        offset += len(fv)
    return np.vstack(vs), np.vstack(ns), np.vstack(fs).astype(np.uint32), np.vstack(cs)


def mesh_sdf(sdf, lo, hi, step):
    lo, hi = np.asarray(lo, float), np.asarray(hi, float)
    axes = [np.arange(lo[i], hi[i] + step, step) for i in range(3)]
    grid = np.stack(np.meshgrid(*axes, indexing="ij"), axis=-1)
    values = sdf(grid.reshape(-1, 3)).reshape(grid.shape[:3])
    verts, faces, _, _ = measure.marching_cubes(values, 0.0, spacing=(step, step, step))
    verts += lo
    normals = sdf_normals(sdf, verts)
    # Make the winding counter-clockwise seen from outside (glTF front faces).
    a, b, c = verts[faces[:, 0]], verts[faces[:, 1]], verts[faces[:, 2]]
    face_n = np.cross(b - a, c - a)
    if np.mean(np.sum(face_n * normals[faces[:, 0]], axis=1)) < 0:
        faces = faces[:, ::-1]
    return verts.astype(np.float64), normals, faces.astype(np.uint32)


def sdf_normals(sdf, p, e=1e-3):
    g = np.zeros_like(p)
    for i in range(3):
        d = np.zeros(3)
        d[i] = e
        g[:, i] = sdf(p + d) - sdf(p - d)
    return g / np.maximum(np.linalg.norm(g, axis=1, keepdims=True), 1e-9)


def sphere_mesh(radius, rings=14, segments=20, scale=(1, 1, 1)):
    verts, normals, faces = [], [], []
    for i in range(rings + 1):
        v = np.pi * i / rings
        for j in range(segments + 1):
            u = 2 * np.pi * j / segments
            n = np.array([np.sin(v) * np.cos(u), np.cos(v), np.sin(v) * np.sin(u)])
            verts.append(n * radius * np.array(scale))
            nn = n / np.array(scale)
            normals.append(nn / np.linalg.norm(nn))
    row = segments + 1
    for i in range(rings):
        for j in range(segments):
            a, b = i * row + j, (i + 1) * row + j
            faces += [[a, a + 1, b], [b, a + 1, b + 1]]
    return np.array(verts), np.array(normals), np.array(faces, dtype=np.uint32)


def tube_mesh(path, radii, segments=5):
    """A tapered tube along a polyline, capped at the base, pointed at the end."""
    path = np.asarray(path, float)
    verts, normals, faces = [], [], []
    up = np.array([1.0, 0.0, 0.0])
    for i, (point, radius) in enumerate(zip(path, radii)):
        t = path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]
        t /= np.linalg.norm(t)
        side = np.cross(t, up)
        side /= np.linalg.norm(side)
        other = np.cross(side, t)
        for j in range(segments + 1):
            a = 2 * np.pi * j / segments
            n = side * np.cos(a) + other * np.sin(a)
            verts.append(point + n * radius)
            normals.append(n)
    row = segments + 1
    for i in range(len(path) - 1):
        for j in range(segments):
            a, b = i * row + j, (i + 1) * row + j
            faces += [[a, b, a + 1], [a + 1, b, b + 1]]
    verts, normals, faces = np.array(verts), np.array(normals), np.array(faces, dtype=np.uint32)
    # Orient outward.
    a, b, c = verts[faces[:, 0]], verts[faces[:, 1]], verts[faces[:, 2]]
    if np.mean(np.sum(np.cross(b - a, c - a) * normals[faces[:, 0]], axis=1)) < 0:
        faces = faces[:, ::-1]
    return verts, normals, faces


def merge(*meshes):
    verts, normals, faces, offset = [], [], [], 0
    for v, n, f in meshes:
        verts.append(v)
        normals.append(n)
        faces.append(f + offset)
        offset += len(v)
    return np.vstack(verts), np.vstack(normals), np.vstack(faces).astype(np.uint32)


def tusk(side):
    # Upper incisors: two pointed fangs set apart, hanging below the lip.
    s = np.linspace(0.0, 1.0, 9)
    root = np.array([side * 0.03, -0.03, 0.283])
    path = [root + np.array([-side * 0.004 * t, -0.05 * t, 0.012 * t - 0.012 * t * t]) for t in s]
    radii = [0.016 * (1.0 - t) ** 0.9 + 0.0012 for t in s]
    return tube_mesh(path, radii)


def whisker(side, lift, spread):
    s = np.linspace(0.0, 1.0, 5)
    # Whiskers grow from the sides of the muzzle, behind the nose, and sweep out and back.
    root = np.array([side * 0.075, -0.01 + lift, 0.245])
    path = [root + np.array([side * 0.22 * t, (lift * 1.6 - 0.035) * t + 0.03 * t * t, (-0.08 - spread) * t]) for t in s]
    return tube_mesh(path, [0.0024 * (1.0 - t) + 0.0006 for t in s], segments=5)


# ---------------------------------------------------------------- glTF writer

class Gltf:
    def __init__(self):
        self.bin = bytearray()
        self.doc = {"asset": {"version": "2.0", "generator": "Hyrax Defender make_hyrax_model.py"},
                    "scene": 0, "scenes": [{"name": "Hyrax", "nodes": []}], "nodes": [], "meshes": [],
                    "materials": [], "accessors": [], "bufferViews": [], "buffers": []}

    def _view(self, data, target):
        while len(self.bin) % 4:
            self.bin.append(0)
        offset = len(self.bin)
        self.bin += data
        self.doc["bufferViews"].append({"buffer": 0, "byteOffset": offset, "byteLength": len(data), "target": target})
        return len(self.doc["bufferViews"]) - 1

    def _accessor(self, array, kind, target, minmax=False):
        array = np.ascontiguousarray(array)
        component = 5125 if array.dtype == np.uint32 else 5126
        view = self._view(array.tobytes(), target)
        acc = {"bufferView": view, "componentType": component, "count": int(array.shape[0]) if kind != "SCALAR" else int(array.size), "type": kind}
        if minmax:
            acc["min"] = array.min(axis=0).tolist()
            acc["max"] = array.max(axis=0).tolist()
        self.doc["accessors"].append(acc)
        return len(self.doc["accessors"]) - 1

    def material(self, name, color, roughness, metallic=0.0, emissive=None):
        m = {"name": name, "pbrMetallicRoughness": {"baseColorFactor": list(color) + [1.0],
                                                    "metallicFactor": metallic, "roughnessFactor": roughness}}
        if emissive is not None:
            m["emissiveFactor"] = list(emissive)
        self.doc["materials"].append(m)
        return len(self.doc["materials"]) - 1

    def mesh(self, name, verts, normals, faces, material, colors=None):
        attrs = {"POSITION": self._accessor(verts.astype(np.float32), "VEC3", 34962, True),
                 "NORMAL": self._accessor(normals.astype(np.float32), "VEC3", 34962)}
        if colors is not None:
            attrs["COLOR_0"] = self._accessor(colors.astype(np.float32), "VEC3", 34962)
        indices = self._accessor(faces.reshape(-1).astype(np.uint32), "SCALAR", 34963)
        self.doc["meshes"].append({"name": name, "primitives": [{"attributes": attrs, "indices": indices, "material": material}]})
        return len(self.doc["meshes"]) - 1

    def node(self, name, mesh=None, translation=None, children=None, scale=None):
        n = {"name": name}
        if scale is not None:
            n["scale"] = [float(x) for x in scale]
        if mesh is not None:
            n["mesh"] = mesh
        if translation is not None and np.any(translation):
            n["translation"] = [float(x) for x in translation]
        if children:
            n["children"] = children
        self.doc["nodes"].append(n)
        return len(self.doc["nodes"]) - 1

    def save(self, path):
        while len(self.bin) % 4:
            self.bin.append(0)
        self.doc["buffers"] = [{"byteLength": len(self.bin)}]
        js = json.dumps(self.doc, separators=(",", ":")).encode()
        while len(js) % 4:
            js += b" "
        total = 12 + 8 + len(js) + 8 + len(self.bin)
        with open(path, "wb") as f:
            f.write(struct.pack("<III", 0x46546C67, 2, total))
            f.write(struct.pack("<II", len(js), 0x4E4F534A) + js)
            f.write(struct.pack("<II", len(self.bin), 0x004E4942) + bytes(self.bin))


def to_linear(c):
    c = np.clip(c, 0.0, 1.0)
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def ear_mesh(side):
    """One ear in its own space (origin at the base): a small rounded faceted disc, darker inside."""
    d, f = icosphere(1)
    v = d * [0.055, 0.05, 0.022] + [0.0, 0.035, 0.0]

    def colour(cen, nrm):
        inner = (nrm[:, 2] > 0.4) & (cen[:, 1] > 0.015)
        rim = np.linalg.norm((cen[:, :2] - [0.0, 0.035]) / [0.055, 0.05], axis=1) > 0.78
        c = np.where(inner[:, None], EAR_INNER, FUR)
        return np.where((rim & (cen[:, 2] > -0.005))[:, None], EAR_RIM, c)              # pale rim
    v, n, f, col = lowpoly_part([(v, f)], colour)
    tilt = rotation(side * 0.35, -0.2, side * 0.45)
    return v @ tilt.T, n @ tilt.T, f, col


ROCK = srgb(0.66, 0.6, 0.52)   # sun-baked granite


def burrow_mesh():
    """The refuge: a pile of low-poly boulders with a dark crevice opening toward the front.
    Rock hyraxes don't dig; they live in cracks between rocks and scurry back in when danger
    comes, so the hyrax backs into this crack (the views slide it back, never down)."""
    rng = np.random.default_rng(394)
    rocks = []
    for center, radii in (([-0.62, 0.0, -1.05], [0.46, 0.72, 0.68]), ([0.62, 0.0, -1.0], [0.44, 0.62, 0.66]),
                          ([0.0, 0.66, -1.1], [0.78, 0.24, 0.7]), ([0.0, 0.0, -1.75], [0.7, 0.55, 0.3]),
                          ([0.78, 0.0, -0.35], [0.16, 0.12, 0.15]), ([-0.86, 0.0, -0.3], [0.12, 0.09, 0.12])):
        d, f = icosphere(1)
        d = d * (1.0 + rng.uniform(-0.1, 0.1, (len(d), 1)))           # lumpy, like the stage rocks
        v = d * radii + center
        v[:, 1] = np.maximum(v[:, 1], -0.02)
        rocks.append((v, f, lambda c, cc=np.array(center): np.tile(cc + [0.0, 0.05, 0.0], (len(c), 1))))

    def rock(cen, nrm):
        c = np.where((nrm[:, 1] > 0.5)[:, None], ROCK, ROCK * 0.82)
        return c * (0.94 + 0.12 * hash3(np.round(cen * 300.0), 5.0))[:, None]
    v, n, f, col = lowpoly_part(rocks, rock)
    # The dark inside of the crack, seen through the gap between the boulders.
    shadow = blob([0.0, 0.34, -1.2], [0.4, 0.42, 0.5], 1)
    sv, sn, sf, sc = lowpoly_part([shadow], lambda c, nn: np.tile(HOLE, (len(c), 1)))
    # Rocks and the dark crack are separate meshes: the games give the rocks the stage's own rock material.
    return (v, n, f, col), (sv, sn, sf, sc)


def build():
    k = HEAD_SCALE
    # Body: a chunky faceted loaf, stubby block feet.
    # Short furry legs ending in chubby rubbery paws: four sausage toes in front, three behind.
    feet = []
    for sx in (-1.0, 1.0):
        feet.append(blob([sx * 0.14, 0.1, 0.19], [0.055, 0.085, 0.055]))                 # front leg
        feet.append(blob([sx * 0.14, 0.022, 0.215], [0.052, 0.022, 0.05]))               # front paw
        for t in range(4):
            a = (t - 1.5) * 0.42
            feet.append(blob([sx * 0.14 + np.sin(a) * 0.045, 0.02, 0.215 + np.cos(a) * 0.045], [0.019, 0.019, 0.022], 0))
        feet.append(blob([sx * 0.18, 0.09, -0.17], [0.07, 0.09, 0.09]))                  # haunch
        feet.append(blob([sx * 0.18, 0.022, -0.1], [0.055, 0.022, 0.085]))               # long hind foot
        for t in range(3):
            a = (t - 1.0) * 0.45
            feet.append(blob([sx * 0.18 + np.sin(a) * 0.05, 0.02, -0.1 + 0.075 + np.cos(a) * 0.012], [0.02, 0.019, 0.024], 0))
    shell = wrap_uv(loaf_sdf, [0.0, 0.3, -0.06], 14, 10)
    # The dorsal gland: a dark spot inside a raised tuft of longer tawny hair on the back.
    back = surface_frame(loaf_sdf, [0.0, 0.6, -0.12])
    tuft = oriented_blob(back[0], ([1.0, 0, 0], [0, 0, -1.0], back[3]), [0.045, 0.085, 0.02])
    gland = oriented_blob(back[0] + back[3] * 0.008, ([1.0, 0, 0], [0, 0, -1.0], back[3]), [0.02, 0.04, 0.016], 0)

    def body_colour(cen, nrm):
        c = fur_colour(cen, nrm, False)
        c = np.where((cen[:, 1] < 0.045)[:, None], PAD, c)
        return c * baked_occlusion(cen, nrm)[:, None] ** 0.3
    tv, tn, tf, t_col = lowpoly_part([shell] + feet, body_colour)
    for part, colour in ((tuft, TUFT), (gland, GLAND)):
        pv, pn, pf, pc = lowpoly_part([part], lambda c, n, col=colour: np.tile(col, (len(c), 1)))
        tv, tn, tf = merge((tv, tn, tf), (pv, pn, pf))
        t_col = np.vstack([t_col, pc])

    # Head, in head space, with a chunky black nose block.
    skull = wrap_uv(head_sdf, [0.0, 0.05, 0.08], 12, 8)
    # A modest dark, moist nose pad on the end of the snout, split down the middle.
    # Like the real thing: a wide black pad (wider than tall) and a dark split (philtrum)
    # running from it straight down to the lip, where the two fangs peek out.
    nose = blob([0.0, 0.035, 0.302], [0.05, 0.03, 0.022])
    philtrum = blob([0.0, -0.005, 0.292], [0.011, 0.034, 0.012])

    def head_colour(cen, nrm):
        c = fur_colour(cen + HEAD_PIVOT, nrm, True)
        return c * baked_occlusion(cen * k + HEAD_PIVOT, nrm)[:, None] ** 0.3
    hv, hn, hf, h_col = lowpoly_part([skull], head_colour)
    nv, nn, nf, n_col = lowpoly_part([nose, philtrum], lambda c, n: np.tile(NOSE, (len(c), 1)))
    hv, hn, hf = merge((hv, hn, hf), (nv, nn, nf))
    h_col = np.vstack([h_col, n_col])
    # Eyes sit on the surface like lenses, each with a pale crescent above it.
    eye_frames = [surface_frame(head_sdf, e) for e in EYES]
    for p0, side, up, n in eye_frames:
        brow = oriented_blob(p0 + up * EYE_RADIUS * 1.05 - n * 0.006, (side, up, n),
                             [EYE_RADIUS * 0.85, EYE_RADIUS * 0.28, EYE_RADIUS * 0.3])
        bv, bn, bf, bc = lowpoly_part([brow], lambda c, nn_: np.tile(EYERING, (len(c), 1)))
        hv, hn, hf = merge((hv, hn, hf), (bv, bn, bf))
        h_col = np.vstack([h_col, bc])

    # Jaw, in jaw space; its top facets are the inside of the mouth.
    jaw_raw = wrap(jaw_sdf, [0.0, -0.02, 0.05], 1, 0.3)

    def jaw_colour(cen, nrm):
        c = np.where((nrm[:, 1] > 0.3)[:, None], LIP, CHEST)
        return np.where((nrm[:, 1] > -0.3)[:, None] & (nrm[:, 1] <= 0.3)[:, None], FUR, c)
    jv, jn, jf, j_col = lowpoly_part([jaw_raw], jaw_colour)

    # Dark glossy lens eyes with one catch-light each (each eye in its own space, origin on the surface).
    eye_parts = []
    for p0, side, up, n in eye_frames:
        lens = oriented_blob(np.zeros(3), (side, up, n), [EYE_RADIUS, EYE_RADIUS, EYE_RADIUS * 0.55])
        ev_, en_, ef_ = lowpoly_part([lens], lambda c, nn_: np.zeros((len(c), 3)))[:3]
        spark = oriented_blob(n * EYE_RADIUS * 0.45 + up * EYE_RADIUS * 0.4 + side * EYE_RADIUS * 0.15 * np.sign(p0[0]),
                              (side, up, n), [EYE_RADIUS * 0.28] * 3, 0)
        gv_, gn_, gf_ = lowpoly_part([spark], lambda c, nn_: np.ones((len(c), 3)))[:3]
        eye_parts.append((p0, (ev_ * k, en_, ef_), (gv_ * k, gn_, gf_)))
    tusks = merge(tusk(-1.0), tusk(1.0))
    whiskers = merge(*[whisker(side, lift, spread) for side in (-1.0, 1.0)
                       for lift, spread in ((0.012, 0.0), (0.04, -0.03))])
    tongue_raw = wrap(tongue_sdf, [0.0, 0.0, 0.07], 1, 0.2)
    tv2, tn2, tf2, t2_col = lowpoly_part([tongue_raw], lambda c, n: np.tile(TONGUE, (len(c), 1)))

    # Scale everything on the head up about the neck.
    hv, jv = hv * k, jv * k
    tusks = (tusks[0] * k, tusks[1], tusks[2])
    whiskers = (whiskers[0] * k, whiskers[1], whiskers[2])
    tv2 = tv2 * k

    g = Gltf()
    fur = g.material("HyraxFur", (1.0, 1.0, 1.0), 0.92)
    eye_mat = g.material("HyraxEye", (0.015, 0.01, 0.008), 0.05)
    glint_mat = g.material("HyraxEyeGlint", (1.0, 1.0, 1.0), 0.3, emissive=(1.0, 1.0, 1.0))
    ivory = g.material("HyraxTusk", (0.9, 0.82, 0.64), 0.35)
    whisker_mat = g.material("HyraxWhisker", (0.05, 0.04, 0.035), 0.6)

    torso = g.node("Torso", g.mesh("Torso", tv, tn, tf, fur, to_linear(t_col)))
    eyes = []
    for name, (p0, eye, glint) in zip(("EyeR", "EyeL"), eye_parts):
        gl = g.node(name + "Glint", g.mesh(name + "Glint", *glint, glint_mat))
        eyes.append(g.node(name, g.mesh(name, *eye, eye_mat), p0 * k, [gl]))
    ears = []
    for name, pos, side in zip(("EarR", "EarL"), EARS, (-1.0, 1.0)):
        ev, en, ef, ec = ear_mesh(side)
        ears.append(g.node(name, g.mesh(name, ev * k, en, ef, fur, to_linear(ec)), pos * k))
    tusk_node = g.node("Tusks", g.mesh("Tusks", *tusks, ivory))
    whisker_node = g.node("Whiskers", g.mesh("Whiskers", *whiskers, whisker_mat))
    tongue = g.node("Tongue", g.mesh("Tongue", tv2, tn2, tf2, fur, to_linear(t2_col)), TONGUE_PIVOT * k,
                    scale=(1.0, 1.0, 0.05))  # tucked in until a view sticks it out
    jaw = g.node("Jaw", g.mesh("Jaw", jv, jn, jf, fur, to_linear(j_col)), JAW_PIVOT * k, [tongue])
    head = g.node("Head", g.mesh("Head", hv, hn, hf, fur, to_linear(h_col)), HEAD_PIVOT,
                  eyes + ears + [tusk_node, whisker_node, jaw])
    (rv, rn, rf, rc), (bv, bn, bf, bc) = burrow_mesh()
    refuge = g.node("Refuge", g.mesh("Refuge", rv, rn, rf, g.material("HyraxRefuge", (1.0, 1.0, 1.0), 1.0), to_linear(rc)))
    burrow = g.node("Burrow", g.mesh("Burrow", bv, bn, bf, g.material("HyraxBurrow", (1.0, 1.0, 1.0), 1.0), to_linear(bc)),
                    children=[refuge])
    root = g.node("Hyrax", children=[torso, head, burrow])
    g.doc["scenes"][0]["nodes"] = [root]

    for path in OUTPUTS:
        g.save(path)
        print(f"wrote {os.path.relpath(path, ROOT)}  ({os.path.getsize(path) // 1024} KB)")
    print(f"triangles: torso {len(tf)}, head {len(hf)}, jaw {len(jf)}, refuge {len(rf) + len(bf)}")


if __name__ == "__main__":
    build()
