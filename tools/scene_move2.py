import json, sys, shutil, datetime, os

path, bakdir = sys.argv[1], sys.argv[2]
raw = open(path, "rb").read()
bom = raw.startswith(b"\xef\xbb\xbf")
scene = json.loads(raw.decode("utf-8-sig"))
shutil.copy(path, os.path.join(bakdir, "scene.json.bak-" + datetime.datetime.now().strftime("%H%M%S")))

# WE pushes a layer away from the screen centre by about 0.5 * depth * (origin - centre),
# so place the cupcake where that push lands it on the spot the user chose (1554.40, 400.32).
want = (1554.40161, 400.31796)
C = (1280.0, 720.0)
dc = (0.25, 0.25)
origin = tuple((want[i] + 0.5 * dc[i] * C[i]) / (1 + 0.5 * dc[i]) for i in range(2))

for o in scene["objects"]:
    if o["id"] == 210:
        o["parallaxDepth"] = "%.5f %.5f" % dc
        o["origin"] = "%.5f %.5f 0.00000" % origin
    elif o["id"] == 200:
        o["parallaxDepth"] = "0.45000 0.35000"
        o["size"] = "2912.00000 1792.00000"
    elif o["id"] == 16:
        o["parallaxDepth"] = "0.10000 0.10000"

out = json.dumps(scene, indent="\t", ensure_ascii=False)
open(path, "wb").write((b"\xef\xbb\xbf" if bom else b"") + out.encode("utf-8"))
for o in scene["objects"]:
    print(o["id"], o["name"], o["origin"], o["size"], o["parallaxDepth"])
