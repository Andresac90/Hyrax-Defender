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
HEAD_PIVOT = np.array([0.0, 0.36, 0.17])   # where the head meets the body, model space
HEAD_SCALE = 1.18
JAW_PIVOT = np.array([0.0, -0.045, 0.16])  # in (unscaled) head space
EYE_RADIUS = 0.04
EYES = [np.array([s * 0.1, 0.072, 0.17]) for s in (-1.0, 1.0)]   # (unscaled) head space
EARS = [np.array([s * 0.112, 0.135, -0.005]) for s in (-1.0, 1.0)]  # ear bases, (unscaled) head space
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
    # A low, heavy loaf, like a big guinea pig: the head runs straight into the body.
    d = ellipsoid(p, np.array([0.0, 0.24, -0.08]), np.array([0.27, 0.23, 0.36]))         # barrel
    d = smin(d, ellipsoid(p, np.array([0.0, 0.22, -0.28]), np.array([0.25, 0.21, 0.20])), 0.10)  # rump
    d = smin(d, ellipsoid(p, np.array([0.0, 0.25, 0.12]), np.array([0.21, 0.21, 0.18])), 0.10)   # chest
    d = smin(d, capsule(p, np.array([0.0, 0.30, 0.10]), HEAD_PIVOT + [0, 0.03, 0.04], 0.16, 0.14), 0.10)  # thick neck
    # Short legs, mostly hidden in the fur, with dark padded feet.
    d = smin(d, capsule(m, np.array([0.11, 0.15, 0.15]), np.array([0.115, 0.04, 0.2]), 0.055, 0.05), 0.05)
    d = smin(d, ellipsoid(m, np.array([0.115, 0.028, 0.225]), np.array([0.055, 0.03, 0.065])), 0.03)
    d = smin(d, ellipsoid(m, np.array([0.16, 0.18, -0.24]), np.array([0.11, 0.13, 0.16])), 0.07)
    d = smin(d, ellipsoid(m, np.array([0.155, 0.028, -0.1]), np.array([0.055, 0.03, 0.085])), 0.05)
    return np.maximum(d, -p[..., 1] + 0.0)  # flat soles


def head_sdf(q):
    """Head space: origin at the neck pivot."""
    m = mirror_x(q)
    d = ellipsoid(q, np.array([0.0, 0.07, 0.07]), np.array([0.15, 0.13, 0.16]))          # skull
    d = smin(d, ellipsoid(m, np.array([0.075, 0.0, 0.12]), np.array([0.095, 0.085, 0.1])), 0.06)  # jowls
    d = smin(d, ellipsoid(q, np.array([0.0, 0.0, 0.22]), np.array([0.085, 0.075, 0.1])), 0.06)     # blunt snout
    d = smin(d, ellipsoid(m, np.array([0.035, -0.02, 0.27]), np.array([0.05, 0.045, 0.05])), 0.035)  # whisker pads
    d = smin(d, ellipsoid(q, np.array([0.0, 0.025, 0.315]), np.array([0.05, 0.04, 0.03])), 0.02)    # big nose
    # Heavy brows over the eyes: the sleepy, unimpressed hyrax look.
    d = smin(d, ellipsoid(m, np.array([0.085, 0.112, 0.148]), np.array([0.06, 0.03, 0.055])), 0.03)
    for eye in EYES:
        d = smax(d, -(np.linalg.norm(q - eye, axis=-1) - EYE_RADIUS * 0.9), 0.012)
    # Split upper lip.
    d = smax(d, -capsule(q, np.array([0.0, -0.06, 0.33]), np.array([0.0, 0.0, 0.35]), 0.008), 0.008)
    return d


def ear_sdf(e):
    """Ear space: origin at the base; a small round furry ear, slightly cupped."""
    d = ellipsoid(e, np.array([0.0, 0.035, 0.0]), np.array([0.046, 0.042, 0.022]))
    d = smax(d, -ellipsoid(e, np.array([0.0, 0.04, 0.02]), np.array([0.03, 0.028, 0.016])), 0.01)
    return d


def tongue_sdf(t):
    """Tongue space: origin at the back of the tongue; it points out along +z."""
    d = ellipsoid(t, np.array([0.0, 0.0, 0.07]), np.array([0.034, 0.012, 0.075]))
    return smax(d, -capsule(t, np.array([0.0, 0.012, 0.03]), np.array([0.0, 0.012, 0.15]), 0.004), 0.006)


def burrow_sdf(p):
    """A ring of dug-up earth around the hole, with a few clods."""
    r = np.sqrt(p[..., 0] ** 2 + p[..., 2] ** 2)
    q = np.stack([(r - 0.43) / 1.0, p[..., 1] / 0.6], axis=-1)
    d = np.linalg.norm(q, axis=-1) * 0.6 - 0.065
    for a, rad, size in ((0.4, 0.62, 0.05), (2.1, 0.58, 0.04), (3.6, 0.64, 0.045), (5.0, 0.6, 0.035)):
        c = np.array([np.cos(a) * rad, 0.0, np.sin(a) * rad])
        d = smin(d, ellipsoid(p, c, np.array([size, size * 0.8, size])), 0.03)
    return np.maximum(d, -p[..., 1])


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
EYERING = srgb(0.86, 0.80, 0.68)    # pale ring and brow spot round each eye
SNOUT = srgb(0.42, 0.36, 0.30)
GLAND = srgb(0.16, 0.12, 0.09)
NOSE = srgb(0.07, 0.06, 0.06)
PAD = srgb(0.14, 0.12, 0.11)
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
    """p, n in model space (head: unscaled head space + pivot)."""
    count = len(p)
    # Agouti grizzle: every hair dark at the base with a pale tip, so fine light/dark speckle.
    speckle = hash3(np.round(p * 150.0), 3.0)
    c = mix(np.tile(FUR, (count, 1)), FUR_TIP, np.clip(speckle - 0.55, 0.0, 1.0) * 1.6)
    c = mix(c, FUR_DARK, np.clip(0.3 - speckle, 0.0, 1.0) * 1.4)
    c *= (1.0 + 0.08 * smooth_noise(p, 8.0, 1.0))[:, None]
    up = n[:, 1]
    c = mix(c, FUR_DARK * (0.9 + 0.2 * speckle[:, None]), smoothstep(0.5, 0.95, up) * 0.5)
    under = smoothstep(0.05, -0.5, up) * smoothstep(0.34, 0.18, p[:, 1])
    if not is_head:
        throat = smoothstep(0.02, 0.22, p[:, 2]) * smoothstep(0.05, 0.6, n[:, 2]) * smoothstep(0.46, 0.25, p[:, 1])
        under = np.maximum(under, throat * 0.9)
    c = mix(c, CHEST * (0.92 + 0.12 * speckle[:, None]), under)
    if not is_head:
        g = np.linalg.norm((p - np.array([0.0, 0.47, -0.14])) / np.array([1.0, 1.0, 1.5]), axis=-1)
        c = mix(c, GLAND, smoothstep(0.04, 0.022, g) * 0.8)   # dark dorsal gland
        c = mix(c, PAD, smoothstep(0.035, 0.01, p[:, 1]))     # dark rubbery feet
    else:
        q = p - HEAD_PIVOT
        m = q.copy()
        m[:, 0] = np.abs(m[:, 0])
        # Buff chin and throat.
        c = mix(c, CHEST, smoothstep(-0.02, -0.07, q[:, 1]) * smoothstep(0.1, 0.2, q[:, 2]) * 0.8)
        # Darker bridge of the snout.
        c = mix(c, SNOUT, smoothstep(0.2, 0.28, q[:, 2]) * smoothstep(0.0, 0.5, up) * 0.7)
        # Pale ring round each eye, strongest as a spot above it.
        eye = np.linalg.norm(m - [0.1, 0.072, 0.17], axis=-1)
        c = mix(c, EYERING, smoothstep(0.062, 0.046, eye) * 0.75)
        brow = np.linalg.norm((m - [0.09, 0.118, 0.158]) / [1.0, 0.7, 1.0], axis=-1)
        c = mix(c, EYERING, smoothstep(0.035, 0.018, brow))
        # Big black nose with nostrils.
        nose = np.linalg.norm((q - [0.0, 0.025, 0.322]) / [1.0, 0.8, 0.6], axis=-1)
        c = mix(c, NOSE, smoothstep(0.055, 0.042, nose))
        c = mix(c, LIP, smoothstep(-0.03, -0.055, q[:, 1]) * smoothstep(0.27, 0.32, q[:, 2]) * 0.6)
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


def tube_mesh(path, radii, segments=12):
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
    root = np.array([side * 0.03, -0.035, 0.29])
    path = [root + np.array([-side * 0.006 * t, -0.072 * t, 0.01 * t - 0.014 * t * t]) for t in s]
    radii = [0.016 * (1.0 - t) ** 0.9 + 0.0012 for t in s]
    return tube_mesh(path, radii)


def whisker(side, lift, spread):
    s = np.linspace(0.0, 1.0, 5)
    root = np.array([side * 0.06, -0.015 + lift, 0.29])
    path = [root + np.array([side * 0.2 * t, (lift * 1.2 - 0.03) * t, (0.02 - spread) * t]) for t in s]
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
    """One ear in its own space (origin at the base), tilted out and back; furry with a pale rim."""
    v, n, f = mesh_sdf(ear_sdf, [-0.06, -0.015, -0.035], [0.06, 0.09, 0.035], 0.004)
    inner = smoothstep(0.0, 0.5, n[:, 2]) * smoothstep(0.004, 0.012, v[:, 2]) * smoothstep(0.012, 0.025, v[:, 1])
    rim = smoothstep(0.035, 0.044, np.linalg.norm((v - [0.0, 0.035, 0.0]) / [1.0, 0.9, 1.0], axis=-1))
    col = mix(np.tile(FUR, (len(v), 1)), EAR_INNER, inner)
    col = mix(col, EAR_RIM, rim * 0.8)
    tilt = rotation(side * 0.45, -0.25, side * 0.55)
    return v @ tilt.T, n @ tilt.T, f, col


def burrow_mesh():
    v, n, f = mesh_sdf(burrow_sdf, [-0.75, -0.01, -0.75], [0.75, 0.16, 0.75], 0.016)
    col = DIRT * (0.9 + 0.1 * hash3(np.round(v * 60.0), 5.0))[:, None]
    col = mix(col, DIRT * 0.7, smoothstep(0.45, 0.3, np.sqrt(v[:, 0] ** 2 + v[:, 2] ** 2)))
    hv, hn, hf = sphere_mesh(1.0, 4, 20, scale=(0.4, 0.004, 0.4))
    hv = hv + np.array([0.0, 0.008, 0.0])
    hc = mix(np.tile(HOLE, (len(hv), 1)), DIRT * 0.5, smoothstep(0.28, 0.4, np.sqrt(hv[:, 0] ** 2 + hv[:, 2] ** 2)))
    verts, normals, faces = merge((v, n, f), (hv, hn, hf))
    return verts, normals, faces, np.vstack([col, hc])


def build():
    k = HEAD_SCALE
    # Body.
    tv, tn, tf = mesh_sdf(torso_sdf, [-0.34, -0.01, -0.54], [0.34, 0.56, 0.42], 0.012)
    t_col = fur_colour(tv, tn, False) * baked_occlusion(tv, tn)[:, None]

    # Head, in head space (fine grid so the little face markings stay crisp).
    hv, hn, hf = mesh_sdf(head_sdf, [-0.2, -0.12, -0.12], [0.2, 0.24, 0.37], 0.0065)
    h_col = fur_colour(hv + HEAD_PIVOT, hn, True) * baked_occlusion(hv * k + HEAD_PIVOT, hn)[:, None]

    # Jaw, in jaw space.
    jv, jn, jf = mesh_sdf(jaw_sdf, [-0.12, -0.09, -0.06], [0.12, 0.04, 0.22], 0.0065)
    j_model = jv + HEAD_PIVOT + JAW_PIVOT
    j_col = fur_colour(j_model, jn, True)
    j_col = mix(j_col, CHEST, smoothstep(0.0, -0.8, jn[:, 1]) * 0.8)
    j_col = mix(j_col, LIP, smoothstep(0.3, 0.9, jn[:, 1]))  # inside of the mouth
    j_col *= baked_occlusion((jv + JAW_PIVOT) * k + HEAD_PIVOT, jn)[:, None]

    # Dark, glossy eyes with one catch-light each.
    eye = sphere_mesh(EYE_RADIUS, 14, 20)
    gl = sphere_mesh(0.009, 6, 8)
    up = np.array([0.4, 0.45, 0.8]); up /= np.linalg.norm(up)
    glint = (gl[0] + up * EYE_RADIUS * 0.9, gl[1], gl[2])
    tusks = merge(tusk(-1.0), tusk(1.0))
    whiskers = merge(*[whisker(side, lift, spread) for side in (-1.0, 1.0)
                       for lift, spread in ((0.018, 0.0), (0.0, 0.03), (-0.018, 0.06), (0.03, -0.02))])
    tv2, tn2, tf2 = mesh_sdf(tongue_sdf, [-0.045, -0.02, -0.01], [0.045, 0.02, 0.16], 0.004)
    t2_col = mix(np.tile(TONGUE, (len(tv2), 1)), TONGUE * 0.75, smoothstep(0.03, -0.01, tv2[:, 2]))

    # Scale everything on the head up about the neck.
    hv, jv = hv * k, jv * k
    eye = (eye[0] * k, eye[1], eye[2])
    glint = (glint[0] * k, glint[1], glint[2])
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
    eye_mesh = g.mesh("Eye", *eye, eye_mat)
    glint_mesh = g.mesh("EyeGlint", *glint, glint_mat)
    eyes = []
    for name, pos in zip(("EyeR", "EyeL"), EYES):
        gl = g.node(name + "Glint", glint_mesh)
        eyes.append(g.node(name, eye_mesh, pos * k, [gl]))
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
    bv, bn, bf, bc = burrow_mesh()
    burrow = g.node("Burrow", g.mesh("Burrow", bv, bn, bf, g.material("HyraxBurrow", (1.0, 1.0, 1.0), 1.0), to_linear(bc)))
    root = g.node("Hyrax", children=[torso, head, burrow])
    g.doc["scenes"][0]["nodes"] = [root]

    for path in OUTPUTS:
        g.save(path)
        print(f"wrote {os.path.relpath(path, ROOT)}  ({os.path.getsize(path) // 1024} KB)")
    print(f"triangles: torso {len(tf)}, head {len(hf)}, jaw {len(jf)}, burrow {len(bf)}")


if __name__ == "__main__":
    build()
