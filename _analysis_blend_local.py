import bpy
import math
import json
from mathutils import Vector

BLEND_PATH = r"c:\Users\przza\Desktop\MP External Files\blocks kit.blend"
FAMILIES = {
    "hexagon": (6, 60.0),
    "pentagon": (5, 72.0),
    "octagon": (8, 45.0),
}


def matches(name, fam):
    n = name.lower()
    return fam in n


def local_verts(obj):
    mesh = obj.data
    return [Vector(v.co) for v in mesh.vertices]


def object_transform_report(obj):
    return {
        "location": tuple(obj.location),
        "rotation_euler_deg": tuple(math.degrees(a) for a in obj.rotation_euler),
        "scale": tuple(obj.scale),
        "dimensions": tuple(obj.dimensions),
        "matrix_world_scale": tuple(obj.matrix_world.to_scale()),
    }


def bottom_face_ring_local(verts, axis=2, slab=0.02):
    """Vertices near minimum along axis (local Z default)."""
    vals = [v[axis] for v in verts]
    zmin = min(vals)
    ring = [v for v in verts if v[axis] - zmin <= slab]
    return ring, zmin


def ring_xy(ring, axis=2):
    out = []
    for v in ring:
        if axis == 2:
            out.append(Vector((v.x, v.y)))
        elif axis == 1:
            out.append(Vector((v.x, v.z)))
        else:
            out.append(Vector((v.y, v.z)))
    return out


def centroid2d(pts):
    c = Vector((0.0, 0.0))
    for p in pts:
        c += p
    return c / len(pts) if pts else c


def analyze_local_symmetry(xy, n, step_deg):
    if len(xy) < n:
        return {"error": f"only {len(xy)} ring verts"}
    c = centroid2d(xy)
    rel = [p - c for p in xy]
    angles = sorted(math.atan2(p.y, p.x) for p in rel)
    step = math.radians(step_deg)
    # angular gaps
    gaps = []
    for i in range(len(angles)):
        a0 = angles[i]
        a1 = angles[(i + 1) % len(angles)]
        if i == len(angles) - 1:
            gap = (a1 + 2 * math.pi) - a0
        else:
            gap = a1 - a0
        gaps.append(math.degrees(gap))
    radii = [p.length for p in rel]
    r_mean = sum(radii) / len(radii)
    r_spread = max(radii) - min(radii)
    # fold symmetry: rotate copy and measure min RMS
    best_rms = 1e9
    best_phi = 0.0
    for i in range(n):
        phi = i * step
        err = 0.0
        for p in rel:
            th = math.atan2(p.y, p.x)
            r = p.length
            k = round((th - phi) / step)
            tth = phi + k * step
            d = th - tth
            while d > math.pi:
                d -= 2 * math.pi
            while d < -math.pi:
                d += 2 * math.pi
            err += (r * d) ** 2
        rms = math.sqrt(err / len(rel))
        if rms < best_rms:
            best_rms = rms
            best_phi = phi
    return {
        "ring_count": len(xy),
        "centroid_offset_from_origin": (c.x, c.y, c.length),
        "radii_min_max_spread": (min(radii), max(radii), r_spread),
        "angular_gaps_deg": gaps,
        "angular_gap_spread_deg": max(gaps) - min(gaps) if gaps else None,
        "symmetry_rms": best_rms,
        "symmetry_rms_normalized": best_rms / r_mean if r_mean > 1e-9 else None,
        "best_phase_deg": math.degrees(best_phi),
    }


def pick_axis(obj):
    """After 90° X rot, local Z may be world height; still analyze all axes for min slab ring."""
    verts = local_verts(obj)
    best = None
    for axis in (0, 1, 2):
        ring, zmin = bottom_face_ring_local(verts, axis=axis, slab=0.05)
        if best is None or len(ring) > best[0]:
            best = (len(ring), axis, ring, zmin)
    return best[1], best[2], best[3]


def analyze_obj(obj, fam, n, step):
    verts = local_verts(obj)
    axis, ring, base_val = pick_axis(obj)
    xy = ring_xy(ring, axis)
    sym = analyze_local_symmetry(xy, n, step)
    bb_min = Vector((min(v.x for v in verts), min(v.y for v in verts), min(v.z for v in verts)))
    bb_max = Vector((max(v.x for v in verts), max(v.y for v in verts), max(v.z for v in verts)))
    bb_center = (bb_min + bb_max) / 2
    origin_to_bb = Vector((bb_center.x, bb_center.y, bb_center.z))
    return {
        "name": obj.name,
        "family": fam,
        "transform": object_transform_report(obj),
        "vertex_count": len(verts),
        "bbox_local_min": tuple(bb_min),
        "bbox_local_max": tuple(bb_max),
        "bbox_center_local": tuple(bb_center),
        "origin_to_bbox_center": origin_to_bb.length,
        "origin_to_bbox_center_vec": tuple(origin_to_bb),
        "base_axis_index": axis,
        "base_axis_value": base_val,
        "base_ring": sym,
        "scale_non_uniform": max(obj.scale) - min(obj.scale) > 1e-4,
        "any_rotation": any(abs(a) > 1e-5 for a in obj.rotation_euler),
    }


def main():
    bpy.ops.wm.open_mainfile(filepath=BLEND_PATH)
    out = []
    for fam, (n, step) in FAMILIES.items():
        for obj in sorted(bpy.data.objects, key=lambda o: o.name.lower()):
            if obj.type != "MESH" or not matches(obj.name, fam):
                continue
            out.append(analyze_obj(obj, fam, n, step))

    # aggregates
    summary = {}
    for fam in FAMILIES:
        rows = [r for r in out if r["family"] == fam]
        scales_x = [r["transform"]["scale"][0] for r in rows]
        scales_y = [r["transform"]["scale"][1] for r in rows]
        scales_z = [r["transform"]["scale"][2] for r in rows]
        non_uni = [r["name"] for r in rows if r["scale_non_uniform"]]
        rotated = [r["name"] for r in rows if r["any_rotation"]]
        cen_off = [r["base_ring"].get("centroid_offset_from_origin", (0, 0, 0))[2] for r in rows if "error" not in r["base_ring"]]
        sym_norm = [r["base_ring"]["symmetry_rms_normalized"] for r in rows if r["base_ring"].get("symmetry_rms_normalized") is not None]
        summary[fam] = {
            "count": len(rows),
            "scale_x_unique": sorted(set(round(s, 6) for s in scales_x)),
            "scale_y_unique": sorted(set(round(s, 6) for s in scales_y)),
            "scale_z_unique": sorted(set(round(s, 6) for s in scales_z)),
            "non_uniform_scale_objects": non_uni,
            "rotated_objects": rotated,
            "centroid_offset_min_max": (min(cen_off), max(cen_off)) if cen_off else None,
            "symmetry_rms_norm_max": max(sym_norm) if sym_norm else None,
            "symmetry_rms_norm_mean": sum(sym_norm) / len(sym_norm) if sym_norm else None,
        }

    report = {"objects": out, "summary": summary}
    path = r"c:\Unity Projects\Puzzle Mount\_blend_local_report.json"
    with open(path, "w") as f:
        json.dump(report, f, indent=2)
    print("WROTE", path)
    print(json.dumps(summary, indent=2))


if __name__ == "__main__":
    main()