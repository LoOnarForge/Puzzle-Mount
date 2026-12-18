"""
Run inside blocks kit.blend (Scripting tab) or:
  blender --background "PATH\\blocks kit.blend" --python blender_audit_polygon_blocks.py

Prints objects with bad scale and bad base rotation symmetry. Does not modify the file.
"""
import bpy
import math
import sys
from mathutils import Vector

FAMILIES = {
    "Hexagon": (6, 60.0),
    "Pentagon": (5, 72.0),
    "Octagon": (8, 45.0),
}

SCALE_EPS = 1e-4
SYMMETRY_GAP_DEG = 1.0  # base corner spacing worse than this vs ideal => flagged


def family_of(name):
    low = name.lower()
    for key in FAMILIES:
        if key.lower() in low:
            return key
    return None


def scale_report(obj):
    sx, sy, sz = obj.scale
    bad = []
    if abs(sx - 1) > SCALE_EPS or abs(sy - 1) > SCALE_EPS or abs(sz - 1) > SCALE_EPS:
        bad.append(f"scale=({sx:.6f}, {sy:.6f}, {sz:.6f})")
    if max(sx, sy, sz) - min(sx, sy, sz) > SCALE_EPS:
        bad.append("non-uniform scale")
    return bad


def bottom_ring_local(obj, slab=0.05):
    verts = [Vector(v.co) for v in obj.data.vertices]
    best = None
    for axis in (0, 1, 2):
        vals = [v[axis] for v in verts]
        vmin = min(vals)
        ring = [v for v in verts if v[axis] - vmin <= slab]
        if best is None or len(ring) > best[0]:
            best = (len(ring), axis, ring)
    axis, ring = best[1], best[2]
    if axis == 2:
        xy = [Vector((v.x, v.y)) for v in ring]
    elif axis == 1:
        xy = [Vector((v.x, v.z)) for v in ring]
    else:
        xy = [Vector((v.y, v.z)) for v in ring]
    return xy


def angular_gap_spread_deg(xy):
    if len(xy) < 3:
        return None
    c = Vector((0.0, 0.0))
    for p in xy:
        c += p
    c /= len(xy)
    rel = [p - c for p in xy]
    angles = sorted(math.atan2(p.y, p.x) for p in rel)
    gaps = []
    for i in range(len(angles)):
        a0 = angles[i]
        a1 = angles[(i + 1) % len(angles)]
        if i == len(angles) - 1:
            gap = (a1 + 2 * math.pi) - a0
        else:
            gap = a1 - a0
        gaps.append(math.degrees(gap))
    return max(gaps) - min(gaps)


def symmetry_report(obj, fam_key):
    n, ideal_step = FAMILIES[fam_key]
    xy = bottom_ring_local(obj)
    if len(xy) < n:
        return [f"base ring has {len(xy)} verts, expected at least {n}"]
    spread = angular_gap_spread_deg(xy)
    if spread is None:
        return ["could not measure base angles"]
    issues = []
    if spread > SYMMETRY_GAP_DEG:
        issues.append(f"base angles uneven (spread {spread:.2f}°, want ~{ideal_step}° steps)")
    return issues


def main():
    bad_scale = []
    bad_symmetry = []
    bad_rotation = []

    for obj in bpy.data.objects:
        if obj.type != "MESH":
            continue
        fam = family_of(obj.name)
        if fam is None:
            continue

        s = scale_report(obj)
        if s:
            bad_scale.append((obj.name, fam, s))

        if any(abs(math.degrees(a)) > 0.01 for a in obj.rotation_euler):
            bad_rotation.append((obj.name, fam, tuple(round(math.degrees(a), 2) for a in obj.rotation_euler)))

        sym = symmetry_report(obj, fam)
        if sym:
            bad_symmetry.append((obj.name, fam, sym))

    print("\n=== BAD SCALE (not 1,1,1 or stretched) ===")
    if not bad_scale:
        print("None")
    else:
        for name, fam, issues in sorted(bad_scale):
            print(f"  {name} [{fam}]: {', '.join(issues)}")

    print("\n=== BAD BASE SYMMETRY (for rotate-stack) ===")
    if not bad_symmetry:
        print("None")
    else:
        for name, fam, issues in sorted(bad_symmetry):
            print(f"  {name} [{fam}]: {', '.join(issues)}")

    print("\n=== OBJECT ROTATION (not 0,0,0) — fix or apply before export ===")
    if not bad_rotation:
        print("None")
    else:
        for name, fam, rot in sorted(bad_rotation):
            print(f"  {name} [{fam}]: euler deg {rot}")

    print("\nDone. File was not modified.\n")


if __name__ == "__main__":
    main()