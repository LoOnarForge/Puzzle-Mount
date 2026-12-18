import bpy
import math
from mathutils import Vector

OUT = r"c:\Users\przza\Desktop\MP External Files\blocks_kit_decor_metrics.txt"
TAGS = ("outward", "inward", "disc", "zig", "peace")


def tag(name):
    low = name.lower()
    for t in TAGS:
        if t in low:
            return t
    return None


def footprint(obj):
    if abs(math.degrees(obj.rotation_euler.x) - 90.0) < 1.0:
        return 1, 0, 2
    return 2, 0, 1


def g(co, a):
    return (co.x, co.y, co.z)[a]


bpy.ops.wm.open_mainfile(filepath=r"c:\Users\przza\Desktop\MP External Files\blocks kit.blend")
lines = ["Decor / special blocks — scale and footprint (saved blend)", ""]
for obj in sorted(bpy.data.objects, key=lambda o: o.name):
    if obj.type != "MESH":
        continue
    t = tag(obj.name)
    if not t:
        continue
    h_ax, u_ax, v_ax = footprint(obj)
    us, vs, hs = [], [], []
    for v in obj.data.vertices:
        us.append(g(v.co, u_ax))
        vs.append(g(v.co, v_ax))
        hs.append(g(v.co, h_ax))
    span = max(max(us) - min(us), max(vs) - min(vs))
    height = max(hs) - min(hs)
    lines.append(f"{obj.name} [{t}]")
    lines.append(f"  object scale: {tuple(round(s, 4) for s in obj.scale)}")
    lines.append(f"  object rot deg: {tuple(round(math.degrees(a), 1) for a in obj.rotation_euler)}")
    lines.append(f"  mesh footprint span: {span:.4f}")
    lines.append(f"  mesh height: {height:.4f}")
    lines.append(f"  bbox footprint: {(max(us)-min(us)):.4f} x {(max(vs)-min(vs)):.4f}")
    lines.append("")
with open(OUT, "w", encoding="utf-8") as f:
    f.write("\n".join(lines))
print("WROTE", OUT)