import bpy
import math
import json
import re
import sys
from mathutils import Vector, Matrix

BLEND_PATH = r"c:\Users\przza\Desktop\MP External Files\blocks kit.blend"

N_SIDES = {
    "hexagon": (6, 60.0),
    "pentagon": (5, 72.0),
    "octagon": (8, 45.0),
}

# Ignore vertices within this XY distance of origin when fitting radial symmetry (chips/dents).
DETAIL_RADIUS_FRAC = 0.92  # keep outer 92% of radial extent by default; tune per-object


def name_matches_family(obj_name: str, family: str) -> bool:
    n = obj_name.lower()
    if family == "hexagon":
        return "hexagon" in n
    if family == "pentagon":
        return "pentagon" in n
    if family == "octagon":
        return "octagon" in n
    return False


def eval_mesh_world_verts(obj):
    depsgraph = bpy.context.evaluated_depsgraph_get()
    eval_obj = obj.evaluated_get(depsgraph)
    mesh = eval_obj.to_mesh()
    try:
        mw = eval_obj.matrix_world
        verts = [(mw @ v.co) for v in mesh.vertices]
        return verts, mesh
    finally:
        eval_obj.to_mesh_clear()


def origin_world(obj):
    return obj.matrix_world.translation.copy()


def transform_issues(obj):
    issues = []
    loc, rot, scale = obj.matrix_world.decompose()
    for i, s in enumerate(scale):
        if abs(s - 1.0) > 1e-4:
            issues.append(f"non-uniform or non-1 scale axis {i}: {s:.6f}")
    if abs(scale.x - scale.y) > 1e-4 or abs(scale.x - scale.z) > 1e-4:
        issues.append(f"non-uniform scale: ({scale.x:.6f}, {scale.y:.6f}, {scale.z:.6f})")
    # object rotation (excluding identity)
    eul = obj.rotation_euler
    if any(abs(a) > 1e-5 for a in (eul.x, eul.y, eul.z)):
        issues.append(
            f"object rotation_euler deg: ({math.degrees(eul.x):.4f}, {math.degrees(eul.y):.4f}, {math.degrees(eul.z):.4f})"
        )
    if obj.rotation_mode != "XYZ":
        issues.append(f"rotation_mode={obj.rotation_mode}")
    return issues, loc, scale


def z_slice_stats(verts, z_center, z_half_thickness):
    ring = []
    for v in verts:
        if abs(v.z - z_center) <= z_half_thickness:
            ring.append(Vector((v.x, v.y)))
    return ring


def radial_extent(xy_pts):
    if not xy_pts:
        return 0.0, 0.0
    radii = [p.length for p in xy_pts]
    return min(radii), max(radii)


def filter_core_ring(xy_pts, r_min, r_max):
    if not xy_pts or r_max <= 1e-9:
        return xy_pts
    threshold = r_min + (r_max - r_min) * DETAIL_RADIUS_FRAC
    return [p for p in xy_pts if p.length >= threshold]


def best_rotation_offset(xy_pts, n_sides, step_deg):
    """Find phi (deg) minimizing RMS error to n-fold symmetry on XY points."""
    if len(xy_pts) < n_sides:
        return None, None
    angles = [math.atan2(p.y, p.x) for p in xy_pts]
    radii = [p.length for p in xy_pts]
    step = math.radians(step_deg)

    def rms_for_phi(phi):
        err2 = 0.0
        for th, r in zip(angles, radii):
            k = round((th - phi) / step)
            target = phi + k * step
            d = th - target
            # wrap to pi
            while d > math.pi:
                d -= 2 * math.pi
            while d < -math.pi:
                d += 2 * math.pi
            err2 += (r * d) ** 2  # arc-length-ish error
        return math.sqrt(err2 / len(angles))

    best_phi = 0.0
    best_rms = 1e9
    # coarse search
    for i in range(360):
        phi = math.radians(i * step_deg / max(n_sides, 1))
        rms = rms_for_phi(phi)
        if rms < best_rms:
            best_rms = rms
            best_phi = phi
    # refine
    for i in range(-50, 51):
        phi = best_phi + math.radians(i * 0.05)
        rms = rms_for_phi(phi)
        if rms < best_rms:
            best_rms = rms
            best_phi = phi
    return math.degrees(best_phi), best_rms


def centroid_xy(xy_pts):
    if not xy_pts:
        return Vector((0, 0))
    c = Vector((0.0, 0.0))
    for p in xy_pts:
        c += p
    return c / len(xy_pts)


def bounding_xy(xy_pts):
    xs = [p.x for p in xy_pts]
    ys = [p.y for p in xy_pts]
    return (min(xs), max(xs), min(ys), max(ys))


def analyze_object(obj, family, n_sides, step_deg):
    verts, _mesh = eval_mesh_world_verts(obj)
    if not verts:
        return {"name": obj.name, "error": "no vertices"}

    ow = origin_world(obj)
    z_vals = [v.z for v in verts]
    z_min, z_max = min(z_vals), max(z_vals)
  # Use bottom 15% slab for "base" alignment check
    z_base = z_min + (z_max - z_min) * 0.075
    z_thick = max((z_max - z_min) * 0.15, 0.001)

    ring_all = z_slice_stats(verts, z_base, z_thick)
    r_min, r_max = radial_extent(ring_all)
    ring = filter_core_ring(ring_all, r_min, r_max)

    t_issues, loc, scale = transform_issues(obj)
    cen = centroid_xy(ring_all)
    cen_core = centroid_xy(ring)
    bb = bounding_xy(ring_all)

    phi_deg, sym_rms = best_rotation_offset(ring, n_sides, step_deg)
    phi_all_deg, sym_rms_all = best_rotation_offset(ring_all, n_sides, step_deg)

    origin_offset_from_centroid = Vector((ow.x - cen_core.x, ow.y - cen_core.y))
    origin_offset_len = origin_offset_from_centroid.length

    # Compare opposite facet directions (even n) or paired directions
    facet_errors = []
    if len(ring) >= n_sides * 3:
        angles = [math.atan2(p.y, p.x) for p in ring]
        radii = [p.length for p in ring]
        phi = math.radians(phi_deg or 0)
        step = math.radians(step_deg)
        bucket = [[] for _ in range(n_sides)]
        for th, r in zip(angles, radii):
            k = int(round((th - phi) / step)) % n_sides
            bucket[k].append(r)
        bucket_mean = []
        for b in bucket:
            if b:
                bucket_mean.append(sum(b) / len(b))
            else:
                bucket_mean.append(float("nan"))
        for i in range(n_sides):
            j = (i + n_sides // 2) % n_sides if n_sides % 2 == 0 else (i + n_sides // 2) % n_sides
            if not math.isnan(bucket_mean[i]) and not math.isnan(bucket_mean[j]):
                facet_errors.append(abs(bucket_mean[i] - bucket_mean[j]))
        max_facet_delta = max(facet_errors) if facet_errors else None
        mean_facet_delta = sum(facet_errors) / len(facet_errors) if facet_errors else None
    else:
        max_facet_delta = None
        mean_facet_delta = None

    dims = obj.dimensions
    return {
        "name": obj.name,
        "family": family,
        "vertex_count": len(verts),
        "dimensions_blender": (dims.x, dims.y, dims.z),
        "world_origin": (ow.x, ow.y, ow.z),
        "world_location": (loc.x, loc.y, loc.z),
        "world_scale": (scale.x, scale.y, scale.z),
        "transform_issues": t_issues,
        "z_range": (z_min, z_max),
        "base_slice_z": z_base,
        "ring_vertices_all": len(ring_all),
        "ring_vertices_core": len(ring),
        "radial_extent_all": (r_min, r_max),
        "centroid_xy_all": (cen.x, cen.y),
        "centroid_xy_core": (cen_core.x, cen_core.y),
        "origin_xy_offset_from_core_centroid": origin_offset_len,
        "origin_xy_offset_vec": (origin_offset_from_centroid.x, origin_offset_from_centroid.y),
        "bbox_xy_core": bb,
        "symmetry_step_deg": step_deg,
        "best_phase_offset_deg": phi_deg,
        "symmetry_rms_core": sym_rms,
        "symmetry_rms_all_vertices": sym_rms_all,
        "facet_radius_max_pair_delta": max_facet_delta,
        "facet_radius_mean_pair_delta": mean_facet_delta,
        "parent": obj.parent.name if obj.parent else None,
    }


def main():
    bpy.ops.wm.open_mainfile(filepath=BLEND_PATH)
    results = {
        "blend_path": BLEND_PATH,
        "objects_analyzed": [],
        "summary": {},
    }

    meshes = [o for o in bpy.data.objects if o.type == "MESH" and o.name not in {"Camera", "Light"}]

    by_family = {k: [] for k in N_SIDES}
    for obj in meshes:
        for fam in N_SIDES:
            if name_matches_family(obj.name, fam):
                by_family[fam].append(obj)
                break

    for fam, (n, step) in N_SIDES.items():
        objs = sorted(by_family[fam], key=lambda o: o.name.lower())
        fam_results = []
        for obj in objs:
            fam_results.append(analyze_object(obj, fam, n, step))
        results["objects_analyzed"].extend(fam_results)

    # Cross-object consistency within family (base hex/pent/oct "01" variants)
    for fam in N_SIDES:
        fam_rows = [r for r in results["objects_analyzed"] if r.get("family") == fam and "error" not in r]
        if not fam_rows:
            continue
        origins_off = [r["origin_xy_offset_from_core_centroid"] for r in fam_rows]
        phases = [r["best_phase_offset_deg"] for r in fam_rows if r["best_phase_offset_deg"] is not None]
        rms = [r["symmetry_rms_core"] for r in fam_rows if r["symmetry_rms_core"] is not None]
        results["summary"][fam] = {
            "count": len(fam_rows),
            "origin_offset_min": min(origins_off) if origins_off else None,
            "origin_offset_max": max(origins_off) if origins_off else None,
            "origin_offset_mean": sum(origins_off) / len(origins_off) if origins_off else None,
            "phase_offset_spread_deg": (max(phases) - min(phases)) if len(phases) > 1 else 0,
            "symmetry_rms_max": max(rms) if rms else None,
            "symmetry_rms_mean": sum(rms) / len(rms) if rms else None,
            "objects_with_transform_issues": [r["name"] for r in fam_rows if r["transform_issues"]],
            "objects_high_origin_offset_0p01": [
                r["name"] for r in fam_rows if r["origin_xy_offset_from_core_centroid"] > 0.01
            ],
            "objects_high_symmetry_rms_0p02": [
                r["name"] for r in fam_rows if r["symmetry_rms_core"] and r["symmetry_rms_core"] > 0.02
            ],
        }

    out_path = r"c:\Unity Projects\Puzzle Mount\_blend_symmetry_report.json"
    with open(out_path, "w", encoding="utf-8") as f:
        json.dump(results, f, indent=2)
    print("WROTE", out_path)
    print(json.dumps(results["summary"], indent=2))


if __name__ == "__main__":
    main()