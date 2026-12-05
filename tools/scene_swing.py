import json, sys, shutil, datetime, os

# usage: scene_swing.py scene.json backupdir strength ratio speedLeft speedRight
path, bakdir = sys.argv[1], sys.argv[2]
strength, ratio, sl, sr = map(float, sys.argv[3:7])
raw = open(path, "rb").read()
bom = raw.startswith(b"\xef\xbb\xbf")
scene = json.loads(raw.decode("utf-8-sig"))
shutil.copy(path, os.path.join(bakdir, "scene.json.bak-" + datetime.datetime.now().strftime("%H%M%S")))
for o in scene["objects"]:
    if o["id"] != 210:
        continue
    for e in o["effects"]:
        v = e["passes"][0]["constantshadervalues"]
        v["strength"], v["ratio"] = strength, ratio
        v["speeduv"] = sl if e["id"] == 240 else sr
        print(e["id"], e["name"], v)
out = json.dumps(scene, indent="\t", ensure_ascii=False)
open(path, "wb").write((b"\xef\xbb\xbf" if bom else b"") + out.encode("utf-8"))
