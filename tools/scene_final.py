import json, sys, shutil, datetime, os

# usage: scene_final.py scene.json backupdir bg cup grassX grassY zoom
# zoom scales the whole composition about the screen centre so the mirrored padding of the
# photo and grass stays off-screen even at the largest parallax shift.
path, bakdir = sys.argv[1], sys.argv[2]
bg, cup, gx, gy, z = map(float, sys.argv[3:8])
raw = open(path, "rb").read()
bom = raw.startswith(b"\xef\xbb\xbf")
scene = json.loads(raw.decode("utf-8-sig"))
shutil.copy(path, os.path.join(bakdir, "scene.json.bak-" + datetime.datetime.now().strftime("%H%M%S")))

C = (1280.0, 720.0)
want = (1554.40161, 400.31796)                      # where the user put the cupcake (unzoomed)
wantz = tuple(C[i] + (want[i] - C[i]) * z for i in range(2))
# WE pushes a layer away from the centre by 0.5 * depth * (origin - centre): pre-compensate
origin = tuple((wantz[i] + 0.5 * cup * C[i]) / (1 + 0.5 * cup) for i in range(2))

for o in scene["objects"]:
    if o["id"] == 16:
        o["parallaxDepth"] = "%.5f %.5f" % (bg, bg)
        o["size"] = "%.5f %.5f" % (2912 * z, 1792 * z)
    elif o["id"] == 210:
        o["parallaxDepth"] = "%.5f %.5f" % (cup, cup)
        o["origin"] = "%.5f %.5f 0.00000" % origin
        o["size"] = "%.5f %.5f" % (488 * z, 407 * z)
    elif o["id"] == 200:
        o["parallaxDepth"] = "%.5f %.5f" % (gx, gy)
        o["size"] = "%.5f %.5f" % (2912 * z, 1792 * z)

out = json.dumps(scene, indent="\t", ensure_ascii=False)
open(path, "wb").write((b"\xef\xbb\xbf" if bom else b"") + out.encode("utf-8"))
for o in scene["objects"]:
    print(o["id"], o["name"], o["origin"], o["size"], o["parallaxDepth"])
