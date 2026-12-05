"""Unpack a Wallpaper Engine .pkg file (PKGVxxxx format).

Layout: [i32 len][magic str] [i32 count] count * ([i32 len][path str][i32 offset][i32 size]) [data...]
Offsets are relative to the end of the header.
"""
import os
import struct
import sys


def read_i32(f):
    return struct.unpack("<i", f.read(4))[0]


def read_str(f):
    n = read_i32(f)
    if n < 0 or n > 1024:
        raise ValueError(f"bad string length {n}")
    return f.read(n).decode("utf-8")


def main(pkg, out):
    with open(pkg, "rb") as f:
        magic = read_str(f)
        count = read_i32(f)
        entries = [(read_str(f), read_i32(f), read_i32(f)) for _ in range(count)]
        header = f.tell()
        print(f"{magic}: {count} entries")
        out_abs = os.path.abspath(out)
        for path, off, size in entries:
            dest = os.path.abspath(os.path.join(out, path))
            if not dest.startswith(out_abs + os.sep):
                raise ValueError(f"unsafe path in pkg: {path}")
            os.makedirs(os.path.dirname(dest), exist_ok=True)
            f.seek(header + off)
            with open(dest, "wb") as o:
                o.write(f.read(size))
            print(f"  {path} ({size} bytes)")


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
