import json, sys, shutil, datetime

path = sys.argv[1]
raw = open(path, "rb").read()
bom = raw.startswith(b"\xef\xbb\xbf")
scene = json.loads(raw.decode("utf-8-sig"))
shutil.copy(path, path + ".bak-" + datetime.datetime.now().strftime("%H%M%S"))

DEPTH = {"bg": 0.10, "cupcake": 0.25, "grass": 0.45}

def depth(v):
    return "%.5f %.5f" % (v, v)

def sway(eid, name, speed, mask):
    return {
        "file": "effects/foliagesway/effect.json",
        "id": eid,
        "name": name,
        "passes": [{
            "constantshadervalues": {
                "phase": 0.0, "power": 1.0, "ratio": 5.1, "scale": 0.05,
                "scrolldirection": 0.0, "speeduv": speed, "strength": 0.7,
            },
            "id": eid + 1,
            "textures": [None, mask, None],
        }],
        "visible": True,
    }

objs = []
for o in scene["objects"]:
    if o["id"] in (230, 233):            # separate pigtail layers: now part of the cupcake again
        continue
    if o["id"] == 16:                     # background photo
        o["image"] = "models/IMG_2104_bgpad.json"
        o["size"] = "2752.00000 1632.00000"
        o["parallaxDepth"] = depth(DEPTH["bg"])
        for e in o["effects"]:
            for p in e["passes"]:
                t = p.get("textures")
                if t and len(t) > 1 and t[1] and t[1].startswith("masks/foliagesway_mask_"):
                    t[1] = t[1].replace("masks/foliagesway_mask_", "masks/bg_pad_")
    elif o["id"] == 210:                  # cupcake
        o["parallaxDepth"] = depth(DEPTH["cupcake"])
        o["effects"] = [
            sway(240, "pigtail left swing", 2.4, "masks/cupcake_pigtail_l"),
            sway(242, "pigtail right swing", 2.0, "masks/cupcake_pigtail_r"),
        ]
    elif o["id"] == 200:                  # near grass
        o["parallaxDepth"] = depth(DEPTH["grass"])
    objs.append(o)
scene["objects"] = objs

out = json.dumps(scene, indent="\t", ensure_ascii=False).replace("\r\n", "\n")
open(path, "wb").write((b"\xef\xbb\xbf" if bom else b"") + out.encode("utf-8"))
for o in scene["objects"]:
    print(o["id"], o["name"], o["image"], o["size"], o["parallaxDepth"], [e.get("name") or e["file"].split("/")[1] for e in o.get("effects", [])])
print("bom", bom)
