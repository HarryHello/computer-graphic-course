#!/usr/bin/env python3
"""
B1 Soft Play Foam - tiling PBR surface generator for Roll & Stain.

Deterministic, procedural, numpy + Pillow only. No external assets.
Writes six 1024x1024 tiles into the directory given as argv[1] (default: cwd):
  foam_base.png    RGB  sRGB albedo, near-white (tinted in Unity)
  foam_normal.png  RGB  linear tangent normal, OpenGL Y+
  foam_surface.png RGBA linear  R=metallic(0) G=AO B=0 A=1-roughness
  floor_base.png / floor_normal.png / floor_surface.png  (same packing)

Foam tile = 0.8 m (0.781 mm/px). Floor tile = 4.0 m (3.906 mm/px).
All fields are periodic by construction (FFT noise, wrapped Worley lattice,
wrapped central differences), so every map tiles in X and Y.
"""
import os
import sys
import numpy as np
from PIL import Image

N = 1024
SEED = 20261210
FOAM_TILE_M = 0.8
FLOOR_TILE_M = 4.0


def unit(x):
    x = x - x.mean()
    return x / x.std()


def fbm(rng, lo, hi, beta=2.0):
    """Periodic band-limited noise (cycles per tile lo..hi), unit std."""
    f = np.fft.fftfreq(N) * N
    k = np.hypot(f[None, :], f[:, None])
    amp = np.where(k >= lo, np.maximum(k, 1.0) ** (-beta / 2.0), 0.0)
    amp = amp * np.exp(-(k / hi) ** 4)
    spec = amp * np.exp(2j * np.pi * rng.random((N, N)))
    return unit(np.fft.ifft2(spec).real)


def band(rng, lam, bw=0.4):
    """Periodic band-pass noise centred on wavelength lam (px), unit std."""
    f = np.fft.fftfreq(N) * N
    k = np.hypot(f[None, :], f[:, None])
    k0 = N / lam
    amp = np.exp(-((k - k0) / (bw * k0)) ** 2)
    spec = amp * np.exp(2j * np.pi * rng.random((N, N)))
    return unit(np.fft.ifft2(spec).real)


def smoothstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def worley(rng, cells, jitter=0.8, warp=None):
    """Periodic Worley lattice. Returns F1, F2 (px) and a per-point random."""
    c = N / float(cells)
    gx, gy = np.meshgrid(np.arange(cells), np.arange(cells))
    px = (gx + 0.5 + 0.5 * (gy % 2) + (rng.random((cells, cells)) - 0.5) * jitter) * c
    py = (gy + 0.5 + (rng.random((cells, cells)) - 0.5) * jitter) * c
    rnd = rng.random((cells, cells))
    yy, xx = np.mgrid[0:N, 0:N].astype(np.float64)
    if warp is not None:
        xx = xx + warp[0]
        yy = yy + warp[1]
    cx = np.floor(xx / c).astype(np.int64)
    cy = np.floor(yy / c).astype(np.int64)
    f1 = np.full((N, N), 1e9)
    f2 = np.full((N, N), 1e9)
    idv = np.zeros((N, N))
    for dy in (-1, 0, 1):
        for dx in (-1, 0, 1):
            ux = cx + dx
            uy = cy + dy
            ix = ux % cells
            iy = uy % cells
            ddx = px[iy, ix] + (ux - ix) * c - xx
            ddy = py[iy, ix] + (uy - iy) * c - yy
            d = np.sqrt(ddx * ddx + ddy * ddy)
            closer = d < f1
            f2 = np.where(closer, f1, np.minimum(f2, d))
            idv = np.where(closer, rnd[iy, ix], idv)
            f1 = np.where(closer, d, f1)
    return f1, f2, idv


def normal_from_height(h, p99_tilt_deg):
    """Wrapped central differences; rescale relief so p99 tilt hits target."""
    gx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 0.5
    gy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * 0.5
    g = np.hypot(gx, gy)
    s = np.tan(np.radians(p99_tilt_deg)) / np.percentile(g, 99.0)
    h = h * s
    nx = -gx * s
    ny = gy * s          # image rows run down, OpenGL green is +Y up
    l = np.sqrt(nx * nx + ny * ny + 1.0)
    return h, nx / l, ny / l, 1.0 / l


def enc8(x, rng=None, lo=0, hi=255):
    if rng is not None:
        x = x + (rng.random(x.shape) - 0.5)
    return np.clip(np.rint(x), lo, hi).astype(np.uint8)


def make_foam(rng):
    broad = fbm(rng, 1, 7, 2.4)
    med = fbm(rng, 10, 60, 1.6)
    warp = (band(rng, 16, 0.5) * 1.6, band(rng, 16, 0.5) * 1.6)
    f1L, _, rL = worley(rng, 113, 0.85, warp)      # ~7.1 mm cells
    f1S, f2S, rS = worley(rng, 205, 0.85, warp)    # ~3.9 mm cells
    cL = N / 113.0
    cS = N / 205.0
    pitL = np.clip(1.0 - f1L / (0.60 * cL), 0, 1) ** 2 * (0.25 + 0.75 * rL ** 1.6)
    pitS = np.clip(1.0 - f1S / (0.62 * cS), 0, 1) ** 2 * (0.20 + 0.80 * rS ** 2.0)
    pits = np.clip(0.9 * pitL + 0.7 * pitS, 0, 1)
    wall = np.clip(1.0 - (f2S - f1S) / 1.6, 0, 1)   # torn cell-wall ridges
    torn = unit(1.0 - 2.0 * np.abs(band(rng, 5.0, 0.45)))
    micro = band(rng, 2.8, 0.4)
    h = (-1.25 * pits - 0.18 * wall + 0.10 * torn + 0.05 * micro
         + 0.45 * med + 1.3 * broad)
    h, nx, ny, nz = normal_from_height(h, 12.0)
    tone = (2.0 * broad + 1.0 * med + 0.7 * torn + 0.5 * micro
            - 7.0 * pits + 1.2 * wall)
    base = enc8(236.0 + tone, rng, 221, 248)
    rough = (0.80 + 0.050 * (pits - 0.2) - 0.035 * wall
             + 0.008 * torn + 0.008 * broad)
    rough = np.clip(rough, 0.73, 0.86)
    ao = 1.0 - 0.16 * pits - 0.04 * wall
    return base, (nx, ny, nz), rough, ao, h


def make_floor(rng):
    broad = fbm(rng, 1, 6, 2.6)
    med = fbm(rng, 8, 48, 1.8)
    fine = band(rng, 5.5, 0.5)
    micro = band(rng, 3.0, 0.4)
    cm = smoothstep(0.75, 1.45, fbm(rng, 3, 16, 2.0))        # pore clusters
    damp = fbm(rng, 2, 9, 2.4) + 0.16 * fbm(rng, 10, 36, 1.8)
    dm = smoothstep(0.95, 2.35, damp)                         # satin dampness
    warp = (band(rng, 22, 0.5) * 2.0, band(rng, 22, 0.5) * 2.0)
    f1, _, r = worley(rng, 88, 0.9, warp)
    pore = np.clip(1.0 - f1 / 3.8, 0, 1) ** 2
    active = (r > 0.80) | ((r > 0.52) & (cm > 0.35))
    pore = pore * active * (0.45 + 0.55 * r)
    h = (0.9 * med + 1.4 * broad + 0.42 * fine + 0.22 * micro - 1.0 * pore)
    h = h * (1.0 - 0.35 * dm)
    h, nx, ny, nz = normal_from_height(h, 12.0)
    tone = (2.8 * broad + 1.3 * med + 1.0 * fine + 0.6 * micro
            - 10.0 * pore - 2.0 * dm)
    base = enc8(236.0 + tone, rng, 221, 248)
    rough = 0.750 + 0.024 * broad + 0.016 * fine + 0.05 * pore
    rough = rough * (1.0 - dm) + (0.505 + 0.035 * med + 0.02 * fine) * dm
    rough = np.clip(rough, 0.45, 0.83)
    ao = 1.0 - 0.22 * pore
    return base, (nx, ny, nz), rough, ao, h


def save_set(out, name, base, nrm, rough, ao, rng):
    b = np.stack([base, base, base], -1)
    Image.fromarray(b, "RGB").save(os.path.join(out, name + "_base.png"))
    nx, ny, nz = nrm
    n8 = np.stack([enc8((nx * 0.5 + 0.5) * 255.0),
                   enc8((ny * 0.5 + 0.5) * 255.0),
                   enc8((nz * 0.5 + 0.5) * 255.0)], -1)
    Image.fromarray(n8, "RGB").save(os.path.join(out, name + "_normal.png"))
    r8 = enc8(np.clip(rough, 0.45, 0.83) * 0.0)          # metallic channel = 0
    g8 = enc8(ao * 255.0, rng, 0, 255)
    b8 = enc8(np.clip(rough, 0.45, 0.83) * 0.0)          # B = 0
    a8 = enc8((1.0 - np.clip(rough, 0.45, 0.83)) * 255.0, rng, 0, 255)
    s = np.stack([r8, g8, b8, a8], -1)
    Image.fromarray(s, "RGBA").save(os.path.join(out, name + "_surface.png"))


def seam(a):
    a = a.astype(np.float64)
    if a.ndim == 2:
        a = a[..., None]
    wx = np.abs(a[:, 0] - a[:, -1]).mean()
    ix = np.abs(a[:, 1:] - a[:, :-1]).mean()
    wy = np.abs(a[0] - a[-1]).mean()
    iy = np.abs(a[1:] - a[:-1]).mean()
    return wx / ix, wy / iy


def main():
    out = sys.argv[1] if len(sys.argv) > 1 else "."
    os.makedirs(out, exist_ok=True)
    rng = np.random.default_rng(SEED)
    foam = make_foam(rng)
    floor = make_floor(rng)
    save_set(out, "foam", foam[0], foam[1], foam[2], foam[3], rng)
    save_set(out, "floor", floor[0], floor[1], floor[2], floor[3], rng)

    for name, data, tile in (("foam", foam, FOAM_TILE_M), ("floor", floor, FLOOR_TILE_M)):
        base, (nx, ny, nz), rough, ao, h = data
        tilt = np.degrees(np.arccos(np.clip(nz, -1, 1)))
        px_mm = tile * 1000.0 / N
        print("[%s] tile %.1f m, %.4f mm/px, relief rms %.3f mm, p2p %.3f mm" % (
            name, tile, px_mm, h.std() * px_mm, np.ptp(h) * px_mm))
        print("  base  min %d max %d mean %.2f std %.2f" % (
            base.min(), base.max(), base.mean(), base.std()))
        print("  normal mean x %.4f y %.4f | tilt p50 %.2f p99 %.2f max %.2f deg" % (
            nx.mean(), ny.mean(), np.percentile(tilt, 50),
            np.percentile(tilt, 99), tilt.max()))
        print("  rough p1 %.3f p50 %.3f p99 %.3f | frac<0.60 %.4f | ao min %.3f mean %.3f" % (
            np.percentile(rough, 1), np.percentile(rough, 50), np.percentile(rough, 99),
            (rough < 0.60).mean(), ao.min(), ao.mean()))
    for fn in ("foam_base", "foam_normal", "foam_surface",
               "floor_base", "floor_normal", "floor_surface"):
        im = Image.open(os.path.join(out, fn + ".png"))
        a = np.asarray(im)
        sx, sy = seam(a)
        print("%-13s %s %s  seam/interior x %.3f y %.3f" % (
            fn, im.size, im.mode, sx, sy))
        if im.mode == "RGBA":
            print("   R max %d  B max %d  A min %d max %d" % (
                a[..., 0].max(), a[..., 2].max(), a[..., 3].min(), a[..., 3].max()))
        if fn.endswith("_normal"):
            v = a.astype(np.float64) / 255.0 * 2.0 - 1.0
            print("   decoded mean x %.4f y %.4f z %.4f  len err max %.4f" % (
                v[..., 0].mean(), v[..., 1].mean(), v[..., 2].mean(),
                np.abs(np.sqrt((v ** 2).sum(-1)) - 1.0).max()))


if __name__ == "__main__":
    main()
