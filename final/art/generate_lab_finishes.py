#!/usr/bin/env python3
"""Generate the Inkshift laboratory finish maps."""

import math
import os
import random
import struct
import sys
import zlib

N = 512

def smooth(t):
    t = max(0.0, min(1.0, t))
    return t * t * t * (t * (t * 6 - 15) + 10)

def noise(cx, cy, seed):
    """Periodic quintic value noise with independently scaled axes."""
    rng = random.Random(seed)
    grid = [[rng.random() for _ in range(cx)] for _ in range(cy)]
    out = []
    for y in range(N):
        fy = y * cy / N
        y0 = int(fy)
        y1 = (y0 + 1) % cy
        ty = smooth(fy - y0)
        row = []
        for x in range(N):
            fx = x * cx / N
            x0 = int(fx)
            x1 = (x0 + 1) % cx
            tx = smooth(fx - x0)
            a = grid[y0][x0] * (1 - tx) + grid[y0][x1] * tx
            b = grid[y1][x0] * (1 - tx) + grid[y1][x1] * tx
            row.append(a * (1 - ty) + b * ty)
        out.append(row)
    return out

def chunk(kind, data):
    return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data) & 0xffffffff)

def write_png(path, channels, rows):
    raw = b"".join(b"\0" + bytes(row) for row in rows)
    header = struct.pack(">IIBBBBB", N, N, 8, 2 if channels == 3 else 6, 0, 0, 0)
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header) + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))

def save_set(out, name, base, height, metallic, smoothness, strength):
    normal = [bytearray() for _ in range(N)]
    packed = [bytearray() for _ in range(N)]
    for y in range(N):
        up, down = height[(y - 1) % N], height[(y + 1) % N]
        for x in range(N):
            dx = (height[y][(x + 1) % N] - height[y][(x - 1) % N]) * strength
            dy = (down[x] - up[x]) * strength  # image Y is down; encoded green is OpenGL +Y
            inv = 1.0 / math.sqrt(dx * dx + dy * dy + 1.0)
            normal[y].extend((int(127.5 - 127.5 * dx * inv), int(127.5 + 127.5 * dy * inv), int(127.5 + 127.5 * inv)))
            packed[y].extend((int(255 * max(0, min(1, metallic[y][x]))), 0, 0, int(255 * max(0, min(1, smoothness[y][x])))))
    write_png(os.path.join(out, name + "_base.png"), 3, [bytearray(v for p in row for v in p) for row in base])
    write_png(os.path.join(out, name + "_normal.png"), 3, normal)
    write_png(os.path.join(out, name + "_metallic_smoothness.png"), 4, packed)

def make_plate(out):
    broad, grain, fine = noise(4, 4, 11), noise(3, 64, 12), noise(5, 32, 13)
    base, height, metal, smooth_map = [], [], [], []
    for y in range(N):
        rows = ([], [], [], [])
        for x in range(N):
            v = .55 * broad[y][x] + .30 * grain[y][x] + .15 * fine[y][x]
            t = .86 + .28 * v
            rows[0].append((min(255, int(176 * t)), min(255, int(183 * t)), min(255, int(190 * t))))
            rows[1].append(.50 * grain[y][x] + .18 * fine[y][x] + .35 * broad[y][x])
            rows[2].append(.90 + .05 * (grain[y][x] - .5))
            rows[3].append(.62 + .16 * (broad[y][x] - .5) + .08 * (grain[y][x] - .5))
        base.append(rows[0])
        height.append(rows[1])
        metal.append(rows[2])
        smooth_map.append(rows[3])
    save_set(out, "plate", base, height, metal, smooth_map, .8)

def make_shutter(out):
    broad, grain, fine = noise(3, 5, 21), noise(2, 80, 22), noise(4, 40, 23)
    base, height, metal, smooth_map = [], [], [], []
    for y in range(N):
        rows = ([], [], [], [])
        for x in range(N):
            v = .45 * broad[y][x] + .35 * grain[y][x] + .20 * fine[y][x]
            t = .82 + .36 * v
            rows[0].append((min(255, int(148 * t)), min(255, int(154 * t)), min(255, int(162 * t))))
            rows[1].append(.65 * grain[y][x] + .25 * fine[y][x] + .30 * broad[y][x])
            rows[2].append(max(.75, min(.95, .86 + .14 * (broad[y][x] - .5) + .05 * (grain[y][x] - .5))))
            rows[3].append(max(.50, min(.82, .68 + .14 * (grain[y][x] - .5) + .10 * (broad[y][x] - .5))))
        base.append(rows[0])
        height.append(rows[1])
        metal.append(rows[2])
        smooth_map.append(rows[3])
    save_set(out, "shutter", base, height, metal, smooth_map, 1.2)

def make_tile(out):
    cloud, broad = noise(5, 5, 31), noise(2, 2, 32)
    factors = ((1.00, .92), (1.07, .97))
    base, height, metal, smooth_map = [], [], [], []
    for y in range(N):
        rows = ([], [], [], [])
        for x in range(N):
            dx, dy = x % 256, y % 256
            edge = min(dx, 256 - dx, dy, 256 - dy)
            tile = smooth((edge - 4) / 12)
            grout = smooth((edge - 2) / 5)
            wet = cloud[y][x]
            tone = factors[y // 256][x // 256] * (.78 + .18 * wet)
            ceramic = (60 * tone, 70 * tone, 82 * tone)
            rows[0].append(tuple(int(32 + (c - 32) * grout) for c in ceramic))
            rows[1].append(tile + .10 * wet + .04 * broad[y][x])
            rows[2].append(0.0)
            rows[3].append(.12 + grout * (.52 + .16 * wet + .05 * (broad[y][x] - .5)))
        base.append(rows[0])
        height.append(rows[1])
        metal.append(rows[2])
        smooth_map.append(rows[3])
    save_set(out, "tile", base, height, metal, smooth_map, .8)

if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("usage: python3 generate_lab_finishes.py OUTPUT_DIR")
    output = sys.argv[1]
    os.makedirs(output, exist_ok=True)
    make_plate(output)
    make_shutter(output)
    make_tile(output)
