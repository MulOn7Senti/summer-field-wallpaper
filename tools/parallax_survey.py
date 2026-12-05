import json, os, struct, sys

sys.stdout.reconfigure(encoding="utf-8", errors="replace")
ROOT = r"C:\Program Files (x86)\Steam\steamapps\workshop\content\431960"


def read_scene_from_pkg(path):
    with open(path, "rb") as f:
        data = f.read()
    pos = 0

    def rstr():
        nonlocal pos
        n = struct.unpack_from("<i", data, pos)[0]; pos += 4
        s = data[pos:pos + n].decode("utf-8", "replace"); pos += n
        return s

    rstr()
    count = struct.unpack_from("<i", data, pos)[0]; pos += 4
    entries = []
    for _ in range(count):
        name = rstr()
        off, size = struct.unpack_from("<ii", data, pos); pos += 8
        entries.append((name, off, size))
    base = pos
    for name, off, size in entries:
        if name == "scene.json":
            return json.loads(data[base + off: base + off + size].decode("utf-8", "replace"))
    return None


def main():
    found = 0
    for d in sorted(os.listdir(ROOT)):
        folder = os.path.join(ROOT, d)
        scene = None
        try:
            if os.path.isfile(os.path.join(folder, "scene.pkg")):
                scene = read_scene_from_pkg(os.path.join(folder, "scene.pkg"))
            elif os.path.isfile(os.path.join(folder, "scene.json")):
                with open(os.path.join(folder, "scene.json"), encoding="utf-8") as f:
                    scene = json.load(f)
        except Exception as e:
            print(d, "error", e)
            continue
        if not scene:
            continue
        g = scene.get("general", {})
        if not g.get("cameraparallax"):
            continue
        found += 1
        proj = g.get("orthogonalprojection") or {}
        print(f"== {d}  canvas {proj.get('width')}x{proj.get('height')}  amount {g.get('cameraparallaxamount')}  delay {g.get('cameraparallaxdelay')}  mouse {g.get('cameraparallaxmouseinfluence')}")
        for o in scene.get("objects", []):
            if "image" not in o:
                continue
            def val(k):
                v = o.get(k)
                if isinstance(v, dict):
                    v = v.get("value")
                return v
            print(f"   {str(o.get('name'))[:28]:28}  depth {val('parallaxDepth')!s:22} size {val('size')!s:22} scale {val('scale')!s:20} origin {val('origin')}")
    print("scenes with parallax:", found)


main()
