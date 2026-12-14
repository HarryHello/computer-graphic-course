# B1 Soft Play Foam - surface sources

## Provenance
MiniMax M4 authored the six maps with [generate_b1_surfaces.py](../../../../../../art/generate_b1_surfaces.py)
(numpy + Pillow only, fixed seed `20261210`, no randomness outside the seeded generator).
No photographs, scans, downloads, AI image generators or third-party textures were used.
Third-party materials: none. From `final/`, regenerate with `python3 art/generate_b1_surfaces.py "Game/Assets/RollAndStain/Art/Soft Playroom/Surfaces"`.

## Scale
| Set | Tile size | Texel | Content |
|---|---|---|---|
| `foam_*` | 0.8 m x 0.8 m per 1024 px | 0.781 mm/px | cut EVA foam: dense irregular craters (~4-7 mm cells), torn cell-wall grain, slight broad variation |
| `floor_*` | 4.0 m x 4.0 m per 1024 px | 3.906 mm/px | matte service mat: fine grain, sparse pore clusters, soft satin damp patches |

Both sets tile in X and Y. Notches, seams and the deck two-layer thickness are geometry and
appear in no map.

## Packing
- `*_base.png` - RGB, sRGB, neutral grey-white (8-bit values 221-248). Unity tints supply all hue.
- `*_normal.png` - RGB, linear, tangent space, OpenGL Y+ (green up). Built from the height field
  with wrapped central differences; relief is scaled so the 99th-percentile tilt is 12 degrees.
- `*_surface.png` - RGBA, linear: R = metallic (0), G = ambient occlusion, B = 0, A = 1 - roughness.
  G holds micro-occlusion in the pores only; joint AO is meant to come from geometry in Unity.

## Measured on the delivered files (script output)
```
[foam] tile 0.8 m, 0.7812 mm/px, relief rms 0.516 mm, p2p 3.726 mm
  base  min 222 max 246 mean 235.38 std 2.69
  normal mean x -0.0000 y -0.0000 | tilt p50 4.10 p99 12.00 max 24.36 deg
  rough p1 0.742 p50 0.786 p99 0.827 | frac<0.60 0.0000 | ao min 0.804 mean 0.964
[floor] tile 4.0 m, 3.9062 mm/px, relief rms 1.323 mm, p2p 10.961 mm
  base  min 221 max 248 mean 235.75 std 3.41
  normal mean x 0.0000 y 0.0000 | tilt p50 4.63 p99 12.00 max 19.47 deg
  rough p1 0.486 p50 0.746 p99 0.816 | frac<0.60 0.0486 | ao min 0.784 mean 0.997
```
