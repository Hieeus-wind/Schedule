# Meridian V5 Performance Budget & 8-Hour Soak Audit Report

- **Result**: PASS
- **Reference Hardware**: NVIDIA GeForce GTX 1060 6GB (1920x1080, Medium preset)
- **Simulation Scope**: 16 districts, 8 co-op clients, 60 Tier-A NPCs, 8h soak
- **Active Graphics Preset**: Medium (ShadowDistance=60m, LODBias=1.00, RenderScale=1.00)
- **Registered Object Pools**: 4
- **IK Distance Cutoff (>20m disabled)**: PASS

## Budget Verification Summary

| Metric | Measured | Budget | Status |
|---|---:|---:|---|
| Avg Frame Time | 13.06 ms (76.6 FPS) | < 16.6 ms (60 FPS) | PASS |
| Worst Frame Time | 19.18 ms | < 22.2 ms (45 FPS) | PASS |
| Peak Outdoor Draw Calls | 1334 | < 1500 | PASS |
| Peak Indoor Draw Calls | 584 | < 700 | PASS |
| Peak Triangles On Screen | 2,111,935 | < 2,500,000 | PASS |
| Peak VRAM | 1.76 GB | <= 2.0 GB | PASS |
| Client RAM (8h Final) | 3.50 GB | <= 6.0 GB | PASS |
| 8h RAM Growth | 2.32% | < 5.0% | PASS |
| Server RAM Peak | 4.29 GB | <= 8.0 GB | PASS |
| Avg Bandwidth / Client | 32.64 KB/s | < 50.0 KB/s | PASS |

## Hourly Soak Telemetry

| Hour | Avg ms | Worst ms | Outdoor DC | Indoor DC | Tris | Client RAM (GB) | Server RAM (GB) | BW (KB/s) |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 1 | 13.93 | 19.18 | 1302 | 568 | 2,063,705 | 3.43 | 4.17 | 34.57 |
| 2 | 13.87 | 19.02 | 1294 | 564 | 2,047,330 | 3.44 | 4.19 | 34.02 |
| 3 | 13.14 | 17.55 | 1189 | 510 | 1,860,722 | 3.45 | 4.20 | 29.72 |
| 4 | 12.26 | 17.13 | 1264 | 549 | 1,991,438 | 3.46 | 4.22 | 32.42 |
| 5 | 11.85 | 17.15 | 1334 | 584 | 2,111,935 | 3.47 | 4.24 | 34.89 |
| 6 | 12.23 | 17.20 | 1292 | 562 | 2,035,606 | 3.48 | 4.26 | 33.02 |
| 7 | 13.16 | 17.43 | 1193 | 511 | 1,858,861 | 3.49 | 4.28 | 28.93 |
| 8 | 14.03 | 19.11 | 1318 | 576 | 2,078,163 | 3.50 | 4.29 | 33.58 |
