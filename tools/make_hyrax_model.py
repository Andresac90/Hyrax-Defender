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
        Tusks          the two upper incisors
        Whiskers
        Jaw            pivot at the jaw hinge; tilt to open the mouth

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
    os.path.join(ROOT, "unity", "Assets", "Models", "Animals", "hyrax.glb"),
]

HEAD_PIVOT = np.array([0.0, 0.43, 0.15])   # neck, in model space
HEAD_SCALE = 1.32                          # cute proportions: a big round head on a loaf body
JAW_PIVOT = np.array([0.0, -0.035, 0.17])  # in (unscaled) head space
EYE_RADIUS = 0.052
EYES = [np.array([s * 0.104, 0.082, 0.222]) for s in (-1.0, 1.0)]  # (unscaled) head space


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
    # A round, fluffy loaf.
    d = ellipsoid(p, np.array([0.0, 0.31, -0.04]), np.array([0.30, 0.27, 0.34]))       # barrel
    d = smin(d, ellipsoid(p, np.array([0.0, 0.30, -0.21]), np.array([0.30, 0.27, 0.24])), 0.10)  # round rump
    d = smin(d, ellipsoid(p, np.array([0.0, 0.33, 0.13]), np.array([0.25, 0.25, 0.21])), 0.10)   # chest
    d = smin(d, capsule(p, np.array([0.0, 0.37, 0.12]), HEAD_PIVOT + [0, 0.02, 0.05], 0.17, 0.15), 0.08)  # neck
    # Little stub legs with padded feet peeking out.
    d = smin(d, capsule(m, np.array([0.12, 0.20, 0.15]), np.array([0.13, 0.05, 0.19]), 0.07, 0.062), 0.06)
    d = smin(d, ellipsoid(m, np.array([0.13, 0.034, 0.235]), np.array([0.068, 0.036, 0.085])), 0.04)
    d = smin(d, ellipsoid(m, np.array([0.17, 0.23, -0.19]), np.array([0.12, 0.15, 0.17])), 0.07)
    d = smin(d, ellipsoid(m, np.array([0.17, 0.032, -0.08]), np.array([0.068, 0.034, 0.10])), 0.05)
    return np.maximum(d, -p[..., 1] + 0.0)  # flat soles


def head_sdf(q):
    """Head space: origin at the neck pivot."""
    m = mirror_x(q)
    d = ellipsoid(q, np.array([0.0, 0.07, 0.10]), np.array([0.18, 0.155, 0.185]))          # cranium
    d = smin(d, ellipsoid(m, np.array([0.075, 0.02, 0.15]), np.array([0.095, 0.095, 0.11])), 0.06)  # cheeks
    d = smin(d, ellipsoid(q, np.array([0.0, 0.03, 0.255]), np.array([0.105, 0.09, 0.105])), 0.06)  # round muzzle
    d = smin(d, ellipsoid(m, np.array([0.05, 0.0, 0.29]), np.array([0.06, 0.055, 0.06])), 0.04)    # puffy whisker pads
    d = smin(d, ellipsoid(q, np.array([0.0, 0.05, 0.33]), np.array([0.075, 0.062, 0.055])), 0.03)  # big nose
    # Brow ridge over the eyes.
    d = smin(d, ellipsoid(m, np.array([0.095, 0.125, 0.19]), np.array([0.06, 0.03, 0.06])), 0.03)
    # Eye sockets, so the eyes sit in the head.
    for eye in EYES:
        d = smax(d, -(np.linalg.norm(q - eye, axis=-1) - EYE_RADIUS * 0.92), 0.015)
    # Small round ears set far back, tilted outward.
    d = smin(d, rotated_ellipsoid(m, np.array([0.13, 0.16, 0.03]), np.array([0.058, 0.05, 0.022]),
                                  yaw=-0.5, roll=-0.6), 0.025)
    # Split upper lip.
    d = smax(d, -capsule(q, np.array([0.0, -0.06, 0.36]), np.array([0.0, 0.01, 0.39]), 0.009), 0.008)
    return d


def jaw_sdf(j):
    """Jaw space: origin at the hinge."""
    d = ellipsoid(j, np.array([0.0, -0.035, 0.09]), np.array([0.07, 0.035, 0.105]))
    return smin(d, ellipsoid(j, np.array([0.0, -0.02, 0.02]), np.array([0.09, 0.05, 0.07])), 0.03)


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


FUR = srgb(0.64, 0.50, 0.36)
FUR_DARK = srgb(0.47, 0.36, 0.26)
BELLY = srgb(0.90, 0.80, 0.64)
CHEEK = srgb(0.80, 0.69, 0.54)
GLAND = srgb(0.10, 0.08, 0.06)
GLAND_RIM = srgb(0.86, 0.70, 0.36)
NOSE = srgb(0.09, 0.07, 0.07)
PAD = srgb(0.16, 0.13, 0.12)
EAR_INNER = srgb(0.30, 0.22, 0.20)
LIP = srgb(0.22, 0.15, 0.14)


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
    """p, n in model space."""
    count = len(p)
    c = np.tile(FUR, (count, 1))
    # Grizzled agouti: fine speckle plus soft blotches.
    speckle = hash3(np.round(p * 160.0), 3.0)
    c *= (0.93 + 0.14 * speckle)[:, None]
    c *= (1.0 + 0.06 * smooth_noise(p, 9.0, 1.0))[:, None]
    # Darker along the back, pale underneath.
    up = n[:, 1]
    c = mix(c, FUR_DARK * (0.85 + 0.3 * speckle[:, None]), smoothstep(0.45, 0.95, up) * 0.55)
    belly = smoothstep(0.15, -0.45, up) * smoothstep(0.40, 0.22, p[:, 1])
    if not is_head:
        chest = smoothstep(0.05, 0.25, p[:, 2]) * smoothstep(0.0, 0.6, n[:, 2]) * smoothstep(0.45, 0.25, p[:, 1])
        belly = np.maximum(belly, chest * 0.8)
    c = mix(c, BELLY * (0.92 + 0.12 * speckle[:, None]), belly)
    if not is_head:
        # Dorsal gland: a dark patch ringed with pale yellow, mid-back.
        g = np.linalg.norm((p - np.array([0.0, 0.60, -0.13])) / np.array([1.0, 1.0, 1.6]), axis=-1)
        c = mix(c, GLAND_RIM, smoothstep(0.06, 0.045, g) * 0.6)
        c = mix(c, GLAND, smoothstep(0.042, 0.025, g) * 0.85)
        # Dark foot pads and toes.
        c = mix(c, PAD, smoothstep(0.045, 0.015, p[:, 1]))
    else:
        q = p - HEAD_PIVOT
        m = q.copy()
        m[:, 0] = np.abs(m[:, 0])
        # Paler cheeks and muzzle sides.
        c = mix(c, CHEEK, smoothstep(0.12, 0.02, np.linalg.norm((m - [0.08, 0.0, 0.2]) / [1.0, 0.8, 1.4], axis=-1)) * 0.7)
        # Cream brow spot over each eye, a hyrax signature.
        brow = np.linalg.norm((m - [0.10, 0.135, 0.20]) / [1.0, 0.7, 1.0], axis=-1)
        c = mix(c, BELLY * 1.05, smoothstep(0.05, 0.025, brow))
        # Dark ring round the eyes.
        eye = np.linalg.norm(m - [0.105, 0.085, 0.215], axis=-1)
        c = mix(c, FUR_DARK * 0.6, smoothstep(0.06, 0.04, eye) * 0.8)
        # Nose pad and lip line.
        nose = np.linalg.norm((q - [0.0, 0.055, 0.36]) / [1.0, 0.85, 0.6], axis=-1)
        c = mix(c, NOSE, smoothstep(0.072, 0.055, nose))
        c = mix(c, LIP, smoothstep(-0.015, -0.045, q[:, 1]) * smoothstep(0.24, 0.30, q[:, 2]))
        # Inner ears.
        ear = np.linalg.norm((m - [0.135, 0.17, 0.04]) / [1.0, 1.0, 0.6], axis=-1)
        c = mix(c, EAR_INNER, smoothstep(0.05, 0.03, ear) * smoothstep(0.0, 0.5, q[:, 2] * 0 + n[:, 2]))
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
    # Upper incisors: they leave the gum under the nose and curve down and slightly back,
    # the way a hyrax's tusk-like front teeth do.
    s = np.linspace(0.0, 1.0, 9)
    root = np.array([side * 0.024, -0.02, 0.335])
    path = [root + np.array([side * 0.004 * t, -0.105 * t, 0.012 * t - 0.03 * t * t]) for t in s]
    radii = [0.019 * (1.0 - t) ** 0.8 + 0.0012 for t in s]
    return tube_mesh(path, radii)


def whisker(side, lift, spread):
    s = np.linspace(0.0, 1.0, 5)
    root = np.array([side * 0.055, 0.025 + lift, 0.315])
    path = [root + np.array([side * 0.24 * t, (lift * 0.8 - 0.02) * t, (0.04 - spread) * t]) for t in s]
    return tube_mesh(path, [0.0028 * (1.0 - t) + 0.0006 for t in s], segments=5)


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

    def node(self, name, mesh=None, translation=None, children=None):
        n = {"name": name}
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


def build():
    # Body.
    tv, tn, tf = mesh_sdf(torso_sdf, [-0.36, -0.01, -0.62], [0.36, 0.70, 0.50], 0.014)
    # Remove the part of the neck the head covers, by colour only (the head overlaps it).
    t_col = fur_colour(tv, tn, False) * baked_occlusion(tv, tn)[:, None]

    # Head, in head space.
    hv, hn, hf = mesh_sdf(head_sdf, [-0.22, -0.13, -0.10], [0.22, 0.25, 0.42], 0.009)
    h_col = fur_colour(hv + HEAD_PIVOT, hn, True) * baked_occlusion(hv * HEAD_SCALE + HEAD_PIVOT, hn)[:, None]

    # Jaw, in jaw space.
    jv, jn, jf = mesh_sdf(jaw_sdf, [-0.12, -0.09, -0.06], [0.12, 0.04, 0.22], 0.0075)
    j_model = jv + HEAD_PIVOT + JAW_PIVOT
    j_col = fur_colour(j_model, jn, True)
    j_col = mix(j_col, BELLY, smoothstep(0.0, -0.8, jn[:, 1]) * 0.8)
    j_col = mix(j_col, LIP, smoothstep(0.3, 0.9, jn[:, 1]))  # inside of the mouth
    j_col *= baked_occlusion((jv + JAW_PIVOT) * HEAD_SCALE + HEAD_PIVOT, jn)[:, None]

    eye = sphere_mesh(EYE_RADIUS)
    big = sphere_mesh(0.01, 6, 8)
    small = sphere_mesh(0.005, 6, 8)
    glint = merge((big[0] + np.array([0.012, 0.02, 0.035]), big[1], big[2]),
                  (small[0] + np.array([-0.012, -0.012, 0.04]), small[1], small[2]))
    tusks = merge(tusk(-1.0), tusk(1.0))
    whiskers = merge(*[whisker(side, lift, spread) for side in (-1.0, 1.0)
                       for lift, spread in ((0.02, 0.0), (0.0, 0.03), (-0.02, 0.07))])

    # Cute proportions: scale everything on the head up about the neck.
    k = HEAD_SCALE
    hv, jv = hv * k, jv * k
    eye = (eye[0] * k, eye[1], eye[2])
    glint = (glint[0] * k, glint[1], glint[2])
    tusks = (tusks[0] * k, tusks[1], tusks[2])
    whiskers = (whiskers[0] * k, whiskers[1], whiskers[2])
    eye_positions = [e * k for e in EYES]
    jaw_pivot = JAW_PIVOT * k

    g = Gltf()
    fur = g.material("HyraxFur", (1.0, 1.0, 1.0), 0.92)
    eye_mat = g.material("HyraxEye", (0.012, 0.008, 0.006), 0.08)
    glint_mat = g.material("HyraxEyeGlint", (1.0, 1.0, 1.0), 0.3, emissive=(1.0, 1.0, 1.0))
    ivory = g.material("HyraxTusk", (0.93, 0.88, 0.74), 0.35)
    whisker_mat = g.material("HyraxWhisker", (0.05, 0.04, 0.03), 0.6)

    torso = g.node("Torso", g.mesh("Torso", tv, tn, tf, fur, to_linear(t_col)))
    eye_mesh = g.mesh("Eye", *eye, eye_mat)
    glint_mesh = g.mesh("EyeGlint", *glint, glint_mat)
    eyes = []
    for name, pos in zip(("EyeR", "EyeL"), eye_positions):
        gl = g.node(name + "Glint", glint_mesh)
        eyes.append(g.node(name, eye_mesh, pos, [gl]))
    tusk_node = g.node("Tusks", g.mesh("Tusks", *tusks, ivory))
    whisker_node = g.node("Whiskers", g.mesh("Whiskers", *whiskers, whisker_mat))
    jaw = g.node("Jaw", g.mesh("Jaw", jv, jn, jf, fur, to_linear(j_col)), jaw_pivot)
    head = g.node("Head", g.mesh("Head", hv, hn, hf, fur, to_linear(h_col)), HEAD_PIVOT,
                  eyes + [tusk_node, whisker_node, jaw])
    root = g.node("Hyrax", children=[torso, head])
    g.doc["scenes"][0]["nodes"] = [root]

    for path in OUTPUTS:
        g.save(path)
        print(f"wrote {os.path.relpath(path, ROOT)}  ({os.path.getsize(path) // 1024} KB)")
    print(f"triangles: torso {len(tf)}, head {len(hf)}, jaw {len(jf)}")


if __name__ == "__main__":
    build()
