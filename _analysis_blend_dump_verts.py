import bpy
import math

BLEND_PATH = r"c:\Users\przza\Desktop\MP External Files\blocks kit.blend"

def dump(name):
    obj = bpy.data.objects[name]
    print(f"\n=== {name} scale={tuple(obj.scale)} rot={[math.degrees(a) for a in obj.rotation_euler]} ===")
    for i, v in enumerate(obj.data.vertices):
        print(f"  v{i}: ({v.co.x:.6f}, {v.co.y:.6f}, {v.co.z:.6f})")

bpy.ops.wm.open_mainfile(filepath=BLEND_PATH)
for n in ["Hexagon 01", "Hexagon 01B", "Pentagon 01", "Octagon 01"]:
    dump(n)