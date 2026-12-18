import bpy

bpy.ops.wm.open_mainfile(filepath=r"c:\Users\przza\Desktop\MP External Files\blocks kit.blend")
names = ["Hexagon OUTWARD 02", "Hexagon OUTWARD 01", "Hexagon ZIG 01B", "Hexagon 01"]
out = r"c:\Users\przza\Desktop\MP External Files\blocks_kit_topview_diag.txt"
lines = []
for n in names:
    if n not in bpy.data.objects:
        lines.append(n + " MISSING")
        continue
    o = bpy.data.objects[n]
    mw = o.matrix_world
    xs, ys, zs = [], [], []
    for v in o.data.vertices:
        w = mw @ v.co
        xs.append(w.x)
        ys.append(w.y)
        zs.append(w.z)
    sx, sy = max(xs) - min(xs), max(ys) - min(ys)
    lines.append(f"{n} scale={tuple(o.scale)} rot={[round(r, 3) for r in o.rotation_euler]}")
    lines.append(f"  world X span={sx:.4f} Y span={sy:.4f} dims={tuple(round(d, 4) for d in o.dimensions)}")
    lines.append(f"  mesh users={o.data.users}")
    lines.append("")
with open(out, "w") as f:
    f.write("\n".join(lines))
print("done")