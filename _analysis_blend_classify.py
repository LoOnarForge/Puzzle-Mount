import json

p = r"c:\Unity Projects\Puzzle Mount\_blend_local_report.json"
with open(p) as f:
    d = json.load(f)

for fam in ["hexagon", "pentagon", "octagon"]:
    print(f"=== {fam} ===")
    bad_angle = []
    bad_cen = []
    bad_scale = []
    ok = []
    for o in d["objects"]:
        if o["family"] != fam:
            continue
        br = o["base_ring"]
        if "error" in br:
            bad_angle.append((o["name"], -1))
            continue
        spread = br.get("angular_gap_spread_deg") or 0
        cen = br["centroid_offset_from_origin"][2]
        if spread > 1.0:
            bad_angle.append((o["name"], spread))
        elif cen > 0.02:
            bad_cen.append((o["name"], cen))
        else:
            ok.append(o["name"])
        if o["scale_non_uniform"]:
            bad_scale.append(o["name"])
    print("angular_gap_spread > 1deg:", len(bad_angle))
    for n, s in sorted(bad_angle, key=lambda x: x[0]):
        print(f"  {n}: {s:.3f}")
    print("centroid_offset > 0.02 (others):", len(bad_cen))
    for n, c in sorted(bad_cen, key=lambda x: -x[1]):
        print(f"  {n}: {c:.4f}")
    print("OK base:", len(ok))
    print("non_uniform_scale:", bad_scale)