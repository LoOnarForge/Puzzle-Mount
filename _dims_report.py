import bpy
import math

path = r"c:\Users\przza\Desktop\MP External Files\blocks kit.blend"
out = r"c:\Users\przza\Desktop\MP External Files\blocks_kit_rescale_instructions.txt"
bpy.ops.wm.open_mainfile(filepath=path)
lines = ["Rescale in EDIT mode: S then axis, then the factor. Shrink the LARGER of X/Z only.", ""]

def report(obj):
    dx, dy, dz = obj.dimensions
    if abs(math.degrees(obj.rotation_euler.x) - 90) < 1:
        a, b, an, bn = dx, dz, "X", "Z"
    else:
        a, b, an, bn = dx, dy, "X", "Y"
    if a < 1e-6 or b < 1e-6:
        return
    if a > b + 1e-4:
        lines.append(f"{obj.name}: shrink {an} — S {an} {b/a:.4f}  (dims {a:.4f} x {b:.4f})")
    elif b > a + 1e-4:
        lines.append(f"{obj.name}: shrink {bn} — S {bn} {a/b:.4f}  (dims {a:.4f} x {b:.4f})")
    else:
        lines.append(f"{obj.name}: X/Y floor already even ({a:.4f} x {b:.4f}) — axis rescale won't fix rotation")

for o in sorted(bpy.data.objects, key=lambda x: x.name):
    if o.type != "MESH":
        continue
    low = o.name.lower()
    if not any(k in low for k in ("hexagon", "pentagon", "octagon")):
        continue
    report(o)

with open(out, "w", encoding="utf-8") as f:
    f.write("\n".join(lines))
print("ok")