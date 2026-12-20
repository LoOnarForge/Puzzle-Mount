import bpy
import math
from mathutils import Vector

BLEND_PATH = r"c:\Users\przza\Desktop\MP External Files\blocks kit.blend"
OUT_PATH = r"c:\Users\przza\Desktop\MP External Files\arches_bridge_inspection_report.txt"

bpy.ops.wm.open_mainfile(filepath=BLEND_PATH)

lines = []

def world_verts(obj):
    m = obj.matrix_world
    return [m @ v.co for v in obj.data.vertices]

def local_verts(obj):
    return [Vector(v.co) for v in obj.data.vertices]

def bbox(pts):
    mn = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    mx = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    return mn, mx, mx - mn

# 1. Inspect CIRCLE BRIDGE FILLER 01 & 02
lines.append("=== CIRCLE BRIDGE FILLER 01 & 02 ===")
for name in ("CIRCLE BRIDGE FILLER 01", "CIRCLE BRIDGE FILLER 02"):
    obj = bpy.data.objects.get(name)
    if not obj:
        lines.append(f"{name}: NOT FOUND")
        continue
    lv = local_verts(obj)
    lmin, lmax, lsz = bbox(lv)
    lines.append(f"\n[{name}] verts={len(lv)} faces={len(obj.data.polygons)} scale={tuple(round(s,4) for s in obj.scale)} rot={tuple(round(math.degrees(a),2) for a in obj.rotation_euler)}")
    lines.append(f"  local bbox min=({lmin.x:.4f}, {lmin.y:.4f}, {lmin.z:.4f}) max=({lmax.x:.4f}, {lmax.y:.4f}, {lmax.z:.4f}) size=({lsz.x:.4f}, {lsz.y:.4f}, {lsz.z:.4f})")
    ys = sorted(set(round(v.y, 4) for v in lv))
    lines.append(f"  distinct Y planes ({len(ys)}): {ys}")
    # Inspect the front profile (min Y)
    front = [v for v in lv if abs(v.y - ys[0]) < 1e-3]
    lines.append(f"  front plane (Y={ys[0]}) verts: {len(front)}")
    # Sort front verts by angle around (0, 0) in XZ
    cx = (lmin.x + lmax.x) * 0.5
    # Check if the arch cutout is centered at (cx, lmin.z)
    arch_center = Vector((cx, 0.0, lmin.z))
    lines.append(f"  testing cutout center at X={cx:.4f}, Z={lmin.z:.4f}:")
    # Separate outer boundary corners vs inner arch vertices
    inner_pts = []
    outer_pts = []
    for v in front:
        on_top = abs(v.z - lmax.z) < 1e-3
        on_left = abs(v.x - lmin.x) < 1e-3
        on_right = abs(v.x - lmax.x) < 1e-3
        on_bot = abs(v.z - lmin.z) < 1e-3
        if on_top or on_left or on_right:
            outer_pts.append((v.x, v.z))
        else:
            inner_pts.append((v.x, v.z))
    lines.append(f"  outer boundary points (X, Z): {sorted(set((round(x,4), round(z,4)) for x, z in outer_pts))}")
    if inner_pts:
        radii = [math.hypot(x - cx, z - lmin.z) for x, z in inner_pts]
        lines.append(f"  inner cutout points count={len(inner_pts)}, radius from ({cx:.4f}, {lmin.z:.4f}): min={min(radii):.4f}, max={max(radii):.4f}")
        # Also test if center is at (cx, 0)
        radii0 = [math.hypot(x - cx, z) for x, z in inner_pts]
        lines.append(f"  inner cutout radius from ({cx:.4f}, 0.0000): min={min(radii0):.4f}, max={max(radii0):.4f}")
        # Sort inner points by angle from (cx, lmin.z)
        ang_pts = sorted(inner_pts, key=lambda p: math.atan2(p[1] - lmin.z, p[0] - cx))
        sample = [(round(x,4), round(z,4), round(math.hypot(x-cx, z-lmin.z),4), round(math.degrees(math.atan2(z-lmin.z, x-cx)),2)) for x, z in ang_pts]
        lines.append(f"  inner cutout profile (X, Z, R_from_botcenter, angle_deg):")
        for item in sample[:15]:
            lines.append(f"    {item}")
        if len(sample) > 15:
            lines.append(f"    ... ({len(sample) - 15} more) ... last 5:")
            for item in sample[-5:]:
                lines.append(f"    {item}")

# 2. Inspect each Wheel collection (assembled circles)
lines.append("\n\n=== ASSEMBLED WHEELS (5 CIRCLE TYPES) ===")
WHEELS = [
    ("Pentagon Wheel", 5, "CIRCLE-05"),
    ("Hexagon Wheel", 6, "CIRCLE-06"),
    ("Octagon Wheel", 8, "CIRCLE-08"),
    ("Dodecagon Wheel", 12, "CIRCLE-12"),
    ("22 Piece Wheel", 22, "CIRCLE-22"),
]

for col_name, expected_n, prefix in WHEELS:
    col = bpy.data.collections.get(col_name)
    lines.append(f"\n--- {col_name} (expected {expected_n} pieces, prefix {prefix}) ---")
    if not col:
        lines.append("  Collection NOT FOUND")
        continue
    objs = sorted([o for o in col.objects if o.type == "MESH"], key=lambda o: o.name)
    lines.append(f"  Piece count in collection: {len(objs)}")
    all_wverts = []
    locs = set()
    for o in objs:
        all_wverts.extend(world_verts(o))
        locs.add(tuple(round(c, 4) for c in o.location))
    wmin, wmax, wsz = bbox(all_wverts)
    wcenter = (wmin + wmax) * 0.5
    lines.append(f"  Object origin locations (unique): {sorted(locs)}")
    lines.append(f"  Wheel world bbox min=({wmin.x:.4f}, {wmin.y:.4f}, {wmin.z:.4f}) max=({wmax.x:.4f}, {wmax.y:.4f}, {wmax.z:.4f})")
    lines.append(f"  Wheel world size (X, Y, Z): ({wsz.x:.4f}, {wsz.y:.4f}, {wsz.z:.4f})")
    lines.append(f"  Wheel bbox center: ({wcenter.x:.4f}, {wcenter.y:.4f}, {wcenter.z:.4f})")

    # Check radii from object origin (assuming all share wheel center)
    origin = Vector(objs[0].location)
    radii_origin = sorted(set(round(math.hypot(v.x - origin.x, v.z - origin.z), 4) for v in all_wverts))
    lines.append(f"  Distinct XZ radii from object origin ({origin.x:.4f}, {origin.z:.4f}): {radii_origin}")

    # Check apothem (flat face distance from origin) on front plane
    front_y = round(wmin.y, 4)
    # Inspect piece 01 in the wheel in detail (local coords relative to origin)
    p0 = objs[0]
    p0_lv = local_verts(p0)
    p0_front = [v for v in p0_lv if abs(v.y - min(v.y for v in p0_lv)) < 1e-3]
    lines.append(f"  Sample wheel piece '{p0.name}' local front-plane verts (X, Z, R, angle_deg):")
    for v in sorted(p0_front, key=lambda p: (round(math.hypot(p.x, p.z), 3), math.atan2(p.z, p.x))):
        r = math.hypot(v.x, v.z)
        ang = math.degrees(math.atan2(v.z, v.x))
        lines.append(f"    ({v.x:.4f}, {v.z:.4f})  R={r:.4f}  ang={ang:.2f} deg")

    # Compute exact inner & outer flat-edge apothem from p0_front (pair outer verts, pair inner verts)
    r_vals = sorted(set(round(math.hypot(v.x, v.z), 3) for v in p0_front))
    if len(r_vals) == 2:
        r_in_v, r_out_v = r_vals[0], r_vals[1]
        in_pts = [v for v in p0_front if abs(math.hypot(v.x, v.z) - r_in_v) < 0.01]
        out_pts = [v for v in p0_front if abs(math.hypot(v.x, v.z) - r_out_v) < 0.01]
        if len(in_pts) == 2 and len(out_pts) == 2:
            in_mid = (in_pts[0] + in_pts[1]) * 0.5
            out_mid = (out_pts[0] + out_pts[1]) * 0.5
            in_len = (Vector((in_pts[0].x, in_pts[0].z)) - Vector((in_pts[1].x, in_pts[1].z))).length
            out_len = (Vector((out_pts[0].x, out_pts[0].z)) - Vector((out_pts[1].x, out_pts[1].z))).length
            in_apo = math.hypot(in_mid.x, in_mid.z)
            out_apo = math.hypot(out_mid.x, out_mid.z)
            lines.append(f"  Piece 01 geometry:")
            lines.append(f"    Outer vertex R = {r_out_v:.4f}, Outer flat apothem = {out_apo:.4f}, Outer chord len = {out_len:.4f}")
            lines.append(f"    Inner vertex R = {r_in_v:.4f}, Inner flat apothem = {in_apo:.4f}, Inner chord len = {in_len:.4f}")
            lines.append(f"    Radial wall thickness (apothem diff) = {out_apo - in_apo:.4f}, (vertex R diff) = {r_out_v - r_in_v:.4f}")

    # Check top/bottom orientation of the wheel: is top at max Z a flat horizontal edge or a vertex point?
    top_pts = [v for v in all_wverts if abs(v.y - wmin.y) < 1e-3 and abs(v.z - wmax.z) < 1e-3]
    top_xs = sorted(set(round(v.x - origin.x, 4) for v in top_pts))
    bot_pts = [v for v in all_wverts if abs(v.y - wmin.y) < 1e-3 and abs(v.z - wmin.z) < 1e-3]
    bot_xs = sorted(set(round(v.x - origin.x, 4) for v in bot_pts))
    right_pts = [v for v in all_wverts if abs(v.y - wmin.y) < 1e-3 and abs(v.x - wmax.x) < 1e-3]
    right_zs = sorted(set(round(v.z - origin.z, 4) for v in right_pts))
    lines.append(f"  Orientation on front plane (relative to origin):")
    lines.append(f"    Top Z={wmax.z - origin.z:.4f} has X={top_xs} ({'FLAT edge' if len(top_xs) >= 2 else 'POINT'})")
    lines.append(f"    Bot Z={wmin.z - origin.z:.4f} has X={bot_xs} ({'FLAT edge' if len(bot_xs) >= 2 else 'POINT'})")
    lines.append(f"    Right X={wmax.x - origin.x:.4f} has Z={right_zs} ({'FLAT edge' if len(right_zs) >= 2 else 'POINT'})")

# 3. Inspect individual CIRCLE-XX pieces in [01 - Individual Pieces]
lines.append("\n\n=== INDIVIDUAL CIRCLE-XX PIECES (01, 01B, Wedge) ===")
for prefix in ("CIRCLE-05", "CIRCLE-06", "CIRCLE-08", "CIRCLE-12", "CIRCLE-22"):
    matches = sorted([o for o in bpy.data.objects if o.type == "MESH" and o.name.startswith(prefix)], key=lambda o: o.name)
    lines.append(f"\n--- {prefix} ({len(matches)} objects) ---")
    for o in matches:
        lv = local_verts(o)
        lmin, lmax, lsz = bbox(lv)
        lines.append(f"  {o.name}: verts={len(lv)} faces={len(o.data.polygons)} local_min=({lmin.x:.4f},{lmin.y:.4f},{lmin.z:.4f}) local_max=({lmax.x:.4f},{lmax.y:.4f},{lmax.z:.4f}) size=({lsz.x:.4f},{lsz.y:.4f},{lsz.z:.4f})")

with open(OUT_PATH, "w", encoding="utf-8") as f:
    f.write("\n".join(lines))

print("WROTE:", OUT_PATH)
