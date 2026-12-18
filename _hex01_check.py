import bpy
import math

NAME = "Hexagon 01"
OUT = r"c:\Users\przza\Desktop\MP External Files\blocks_kit_hexagon01_inspect.txt"

obj = bpy.data.objects.get(NAME)
lines = []
if not obj or obj.type != "MESH":
    lines.append("MISSING")
else:
    verts = obj.data.vertices
    xs, ys, zs = [v.co.x for v in verts], [v.co.y for v in verts], [v.co.z for v in verts]
    lines.append("dimensions: %.6f %.6f %.6f" % tuple(obj.dimensions))
    lines.append("LOCAL spans X Y Z: %.6f %.6f %.6f" % (max(xs)-min(xs), max(ys)-min(ys), max(zs)-min(zs)))
    y0 = min(ys)
    slab = max((max(ys)-min(ys))*0.05, 0.01)
    ring = [v.co for v in verts if v.co.y - y0 <= slab]
    cx = sum(p.x for p in ring)/len(ring)
    cz = sum(p.z for p in ring)/len(ring)
    alist, rlist = [], []
    for p in ring:
        alist.append(math.degrees(math.atan2(p.z-cz, p.x-cx)))
        rlist.append(math.hypot(p.x-cx, p.z-cz))
    alist.sort()
    gaps = []
    for i in range(len(alist)):
        a0, a1 = alist[i], alist[(i+1)%len(alist)]
        gaps.append((a1-a0) if i < len(alist)-1 else (a1+360)-a0)
    lines.append("BOTTOM ring verts: %d" % len(ring))
    lines.append("gap spread: %.4f (0 = good for 60 deg)" % (max(gaps)-min(gaps)))
    lines.append("gaps: " + ", ".join("%.2f" % g for g in gaps))
    lines.append("radius spread: %.6f" % (max(rlist)-min(rlist)))
    lines.append("ring radii: " + ", ".join("%.4f" % r for r in sorted(rlist)))
    for i, v in enumerate(verts):
        if v.co.y - y0 <= slab:
            lines.append("  bottom %d: %.6f %.6f" % (i, v.co.x, v.co.z))
open(OUT,"w").write("\n".join(lines))
print("ok")