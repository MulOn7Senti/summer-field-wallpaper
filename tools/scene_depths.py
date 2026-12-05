import json, sys, shutil, datetime, os

# usage: scene_depths.py scene.json backupdir bg cupcake grassX grassY
path, bakdir = sys.argv[1], sys.argv[2]
bg, cup, gx, gy = map(float, sys.argv[3:7])
raw = open(path, "rb").read()
bom = raw.startswith(b"\xef\xbb\xbf")
scene = json.loads(raw.decode("utf-8-sig"))
shutil.copy(path, os.path.join(bakdir, "scene.json.bak-" + datetime.datetime.now().strftime("%H%M%S")))

# WE pushes a layer away from the screen centre by 0.5 * depth * (origin - centre);
# place the cupcake so that push lands it on the user's spot (1554.40, 400.32)
want, C = (1554.40161, 400.31796), (1280.0, 720.0)
origin = tuple((want[i] + 0.5 * cup * C[i]) / (1 + 0.5 * cup) for i in range(2))

for o in scene["objects"]:
    if o["id"] == 16:
        o["parallaxDepth"] = "%.5f %.5f" % (bg, bg)
    elif o["id"] == 210:
        o["parallaxDepth"] = "%.5f %.5f" % (cup, cup)
        o["origin"] = "%.5f %.5f 0.00000" % origin
    elif o["id"] == 200:
        o["parallaxDepth"] = "%.5f %.5f" % (gx, gy)

out = json.dumps(scene, indent="\t", ensure_ascii=False)
open(path, "wb").write((b"\xef\xbb\xbf" if bom else b"") + out.encode("utf-8"))
for o in scene["objects"]:
    print(o["id"], o["name"], o["origin"], o["parallaxDepth"])
