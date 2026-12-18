import bpy
bpy.ops.wm.open_mainfile(filepath=r"c:\Users\przza\Desktop\MP External Files\blocks kit.blend")
lines = []
for o in sorted(bpy.data.objects, key=lambda x: x.name):
    if o.type != "MESH":
        continue
    if "hexagon" not in o.name.lower():
        continue
    s = tuple(round(x, 3) for x in o.scale)
    if s != (1.0, 1.0, 1.0):
        lines.append(f"{o.name} scale={s}")
out = r"c:\Users\przza\Desktop\MP External Files\blocks_kit_bad_scales.txt"
open(out, "w").write("\n".join(lines) or "all hex scale 1")