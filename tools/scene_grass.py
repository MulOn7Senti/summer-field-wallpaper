import json, sys, shutil, datetime, os

# usage: scene_grass.py scene.json backupdir strengthFactor zoom
# - background photo now padded like the grass (2912x1792), so it can share the grass's sway masks;
#   with the same size, masks and settings, both layers sway identically where they overlap
# - multiplies the strength of all grass sway effects on both layers by strengthFactor
path, bakdir = sys.argv[1], sys.argv[2]
k, z = float(sys.argv[3]), float(sys.argv[4])
ks = float(sys.argv[5]) if len(sys.argv) > 5 else 1.0     # optional speed factor
raw = open(path, "rb").read()
bom = raw.startswith(b"\xef\xbb\xbf")
scene = json.loads(raw.decode("utf-8-sig"))
shutil.copy(path, os.path.join(bakdir, "scene.json.bak-" + datetime.datetime.now().strftime("%H%M%S")))

for o in scene["objects"]:
    if o["id"] not in (16, 200):
        continue
    if o["id"] == 16:
        o["size"] = "%.5f %.5f" % (2912 * z, 1792 * z)
    for e in o.get("effects", []):
        if not e["file"].startswith("effects/foliagesway/"):
            continue
        p = e["passes"][0]
        t = p.get("textures")
        if t and len(t) > 1 and t[1]:
            t[1] = t[1].replace("masks/bg_pad_", "masks/fg_pad_")
        v = p["constantshadervalues"]
        v["strength"] = round(float(v["strength"]) * k, 4)
        v["speeduv"] = round(float(v["speeduv"]) * ks, 4)
        print(o["id"], e["id"], t[1], "strength", v["strength"], "speed", v["speeduv"])
    print(o["id"], o["name"], o["size"])

out = json.dumps(scene, indent="\t", ensure_ascii=False)
open(path, "wb").write((b"\xef\xbb\xbf" if bom else b"") + out.encode("utf-8"))
