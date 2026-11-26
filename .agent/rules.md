# V5 Art V2, Meridian City, HouseKit v2, NPC, Animation & Gameplay Constitution

> **Project**: Schedule I × Breaking Bad × Peaky Blinders — Low-Poly Stylized Single-PC Game (Unity URP + Blender + Python)  
> **Workspace Root**: `D:\3D\Vide_coding` (Unity Project Root; game assets live under `Assets/_Project/`)  
> **Source of Truth**: `.agent/Master Prompt Toàn Tập Single-PC (V5 - Full Story, Gameplay, Minigames, Art & Tech).md`  
> **Status**: **V5 Phase 1 Constitution** — Binding for ALL 3D, 2D, Audio, Data, Unity, Netcode, and Automation pipelines. Every agent MUST read and verify against this document before creating or modifying assets, scenes, or systems.

---

## 0. Supreme Content, Fictionality & V4/V4.1/V5 Rules

1. **100% Fictional Content & Zero Real-World Chemistry**:
   - All crops (*Verdis*, *Amberleaf*, *Gloomcap*, *Sunbloom*, *Frostmoss*), base powders, base solutions, formulas, mixes, effects, gangs, and characters MUST be **100% fictional game items** (e.g., *Synth-Powder*, *Vial-X*, *Aether-Crystal*, *Nebula-Gel*, *Void-Tea*, *Pulse-Caps*, *Holo-Tabs*).
   - **NEVER** describe, reference, or simulate real-world chemistry or real-world illicit manufacturing techniques.
   - **NO child NPCs** — all residents, students, and characters are strictly **adults**.
   - Factions carry distinct architectural, culinary, and stylistic cultural flavors, portrayed multi-dimensionally without equating any real-world community with crime.
2. **Highest-Precedence Gameplay Rules (V4 / V4.1 / V5)**:
   - **Hotbar strictly 8 slots** — NO grid inventory for the player. Physical pickup/drop/throw/co-op handoff with `ItemHoldProfile` + Two-Bone IK.
   - **Underground Night Market & Faction HQ Access (NO PASSWORDS)**: Entry strictly via **Referral** OR **`Trust >= 60` + `Fame >= 40`**. Blacklisted players (betrayal/snitching) are permanently barred. `usesPassword` MUST be `false`.
   - **V4.1 Vehicle Golden Speed Rule**:
     - Off-vehicle horizontal speed is hard-capped at **`<= 6.5 m/s`** (Walk `3.8 m/s`, Sprint `6.2 m/s`, Crouch `1.9 m/s`), even with consumables/effects active.
     - Vehicles grant speed **ONLY when mounted/seated** (`requiresMountForSpeed: true`). Holding a skateboard/scooter/car keys in hotbar stays in Walk/Sprint mode; dismounting immediately returns to Walk mode.
     - Passengers cannot steer; `PlayerController` disables when driving and `VehicleController` takes over (no additive speed stacking).
     - Every vehicle has its own **zoned container storage** (`trunk`, `glovebox`, `back_seat`, `truck_bed`, `cargo_bay`, `hidden_stash`) governed by `sizeClass` (`tiny`/`small`/`medium`/`large`/`bulky`) and `slotCost` (`1..4`), shared with `ContainerUI` and protected against co-op duplication.
   - **HouseKit v2 + Detached `DoorUnit`**: Doors are never baked into wall meshes; every interactive door has a `1.5m` dark `Foyer` box behind it.
   - **Art V2 ("Gọt Model" Anti-Boxy Standard)**: Plain untextured/unbeveled primitive boxes are strictly forbidden and automatically rejected by `art_gate_check.py`.

---

## 1. Visual Style & Art V2: "Gọt Model" (Schedule I Stylized — Anti-Boxy)

### 1.1 Three-Tier Silhouette & Detail Language
1. **Tier 1 (Primary Silhouette)**: Must feature rhythmic convex/concave contours, taper, or subtle bulge — instantly recognizable from afar as a pure black-and-white silhouette.
2. **Tier 2 (Secondary Forms)**: Moldings, steps, door frames, handles, hinged lids, collars, cuffs, shoe soles, trim bands.
3. **Tier 3 (Micro Details)**: Bolts, buttons, pressure gauges, pipes, labels, keyholes, cooling vents.

### 1.2 Mandatory "Soft Box" Shading & Geometry
- All hard-surface edges MUST use **Bevel 2–3 segments** (`0.005m – 0.015m`) + **Weighted Normals** + **Auto Smooth ~30°** for crisp specular highlights under Unity URP lighting.
- **Forbidden**: Plain primitive cubes/cylinders, high-poly sculpting, micro-noise photoreal PBR maps, z-fighting coplanar faces, non-manifold geometry, or inverted normals.

### 1.3 Palette Atlas, Trim Sheet & Vertex Color AO
- **Shared Color Palette Atlas (`palette_main.png`)**:
  - Path: `Assets/_Project/Art/Materials/palette_main.png` (`512 × 512` px, 16 × 16 grid = 256 cells of 32 × 32 px).
  - Unity Import: `Filter Mode = Point`, `Compression = None`, `Generate Mip Maps = Off`, `sRGB = On`.
  - Face UVs map to the inner 50% of target color cell (`>= 4px` inset) to prevent bleeding.
- **Shared Urban Trim Sheet (`trim_urban_v2.png`)**:
  - Path: `Assets/_Project/Art/Materials/trim_urban_v2.png` (`1024 × 1024` px: brick courses, wood planks, brushed/scratched metal, door trims, signage borders) to maximize surface richness at minimal draw calls.
- **Mandatory Vertex Color Gradient + Vertex Color AO**:
  - Every Blender export script MUST bake a subtle top-bright / bottom-dark **Vertex Color Gradient** + **Vertex Color Ambient Occlusion (AO)** onto every mesh prior to FBX export.
- **6 Standard URP Materials**:

| Material Name | Shader | Smoothness | Metallic | Usage |
|---|---|---|---|---|
| `MAT_Palette_Matte` | `Universal Render Pipeline/Lit` (Vertex Color AO) | `0.15` | `0.0` | Walls, wood, fabric, cardboard, skin, foliage, matte paint |
| `MAT_Palette_Plastic` | `Universal Render Pipeline/Lit` (Vertex Color AO) | `0.45` | `0.0` | Electronics casings, crates, containers, painted trims, vinyl |
| `MAT_Palette_Metal` | `Universal Render Pipeline/Lit` (Vertex Color AO) | `0.65` | `0.8` | Machine chassis, steel pipes, locks, vehicle rims, tools |
| `MAT_Trim_Urban` | `Universal Render Pipeline/Lit` (Trim + Vertex Color AO) | `0.30` | `0.0` | HouseKit v2 masonry, siding, shutters, signage, urban trim |
| `MAT_Emission_Glow` | `Universal Render Pipeline/Lit` | `0.30` | `0.0` | Dynamic HDR Emission: `Window_Glow_Mesh`, grow lights, neon signs, LEDs |
| `MAT_Phone_Screen` | `Universal Render Pipeline/Unlit` / Lit Emission | `0.85` | `0.0` | Dedicated upright `0..1` planar UV for 3D smartphone RenderTexture/Canvas |

### 1.4 V2 Polycount Budgets & Structural Requirements

| Asset Group | Triangle Budget | Mandatory Requirements |
|---|---|---|
| Small Props (bottles, boxes, tools, phones, envelopes, watering cans) | `300 – 900` | Crisp bevels, buttons/labels; watering cans include separate interior water-level mesh |
| Interior Furniture (beds, shelves, tables, chairs, counters) | `600 – 2,000` | Curved cushions, detached handles |
| Pots & Fictional *Verdis* Crops (per growth stage) | `400 – 1,800` | Thick pot rim, moisture-reactive soil mesh, **3D curved low-poly leaves** (NO alpha cards) with wind-sway vertex mask |
| 8 Depot Types & Drop Boxes T1–T3 | `1,000 – 3,500` | Articulated lid/door (`Door_Pivot`, `Lid_Pivot`, `Brick_Cover_Pivot`) + `Loot_Anchor` |
| Production Machines (100+ via 12 Modular Chassis, T1–T4) | `2,000 – 6,000` | 12 chassis upgraded across T1–T4; moving sub-meshes (`Mixer_Blade_Pivot`, `Press_Piston_Pivot`, `Cam_Head_Pivot`) + `Input_Socket_01`, `Output_Socket_01`, `Worker_Stand_Anchor`, `Power_Socket` |
| HouseKit v2 Facade Modules | `3,000 – 12,000` | Pre-cut doorway opening for detached `DoorUnit`; GPU Instancing + LOD0/1/2 |
| Vehicles (20+ Land/Sea/Air) | `3,000 – 9,000` | Detached wheels (`Wheel_FL/FR/RL/RR`), steering wheel, doors (`Door_Driver_Pivot`, `Trunk_Pivot`), `Socket_Seat_Driver` + passenger sockets, `Cargo_Anchor` |
| Citizen NPCs & Player Body | `5,000 – 7,500` | Sculpted jaw/cheekbones/nose bridge, 3D sculpted hair blocks, thick modular clothing pieces sharing one Humanoid skeleton, 6 facial expression Blend Shapes |
| Special Hero NPCs (22 Hero NPCs / Bosses / Story) | `6,000 – 9,000` | Bespoke face, scars, beard, signature outfit, and bone-attached handheld props |
| First-Person Arms (`FPS_Arms.fbx`) | `~1,500` | Articulated finger bones + `Socket_Phone_L` and `Socket_Item_R` |

### 1.5 Automated Art Gate (`Pipeline/blender/art_gate_check.py`)
Any asset that fails the gate MUST be reworked automatically; marking it `ready` is **forbidden**:
- **Anti-Boxy Ratio (`Volume(Mesh) / Volume(BoundingBox)`)**:
  - Props (excluding intentionally flat wall/shelf/crate panels): **`< 0.82`**
  - Characters, plants/crops, animals, fish: **`< 0.60`**
- **Mandatory Technical Checks**:
  - Bevel present (2–3 segments), Vertex Color AO layer present.
  - Facing **`-Y` Forward, `+Z` Up** in Blender; FBX Export: `Forward = -Z`, `Up = Y`, `Apply Transform = True`, `Apply Scalings = FBX All` → Unity `(1,1,1)` scale, `(0,0,0)` rotation, facing `+Z`.
  - Pivot at bottom-center `(0,0,0)` for floor objects, palm grip for handhelds, exact hinge/axle for articulated parts.
  - Required sockets/anchors present per asset class.
- **Preview Verification**: Render 4-angle beauty shots + **4-angle black-and-white silhouettes** + **in-engine URP lighting preview** to `Pipeline/previews/`.

---

## 2. Port City of Meridian: 16 Districts, HouseKit v2, Street Furniture & 12 Interiors

### 2.1 Scale, Terrain & Streaming
- **City**: **Cảng Meridian** (`~1.8 km × 1.8 km` walkable land + ocean), bisected by **Sông Lam** with **3 bridges** (stone arch, steel truss, pedestrian footbridge) and **2 islands** (**Đảo Hải Đăng** & **Bãi Đá Muối**).
- **Chunk Streaming**: `96 m × 96 m` chunks loaded within ~3-chunk radius; distant skyline uses **Silhouette LOD**.
- **Terrain & Water**: Unity Terrain (4 splat layers: grass, dirt, sand, rock) for suburbs/farms/forest/hills; flat urban meshes for streets/blocks/sidewalks/alleys; stylized depth-gradient vertex-color water with scrolling foam (no heavy planar reflections); 20+ low-poly tree types + GPU-instanced wind-sway grass; rain puddles & morning fog.

### 2.2 The 16 Districts of Cảng Meridian (`districts.json`)
1. **Phố Cổ** (`dist_old_town`) — Red brick 2–3F townhouses, wrought-iron balconies, Valdoro Family turf, 40 knockable NPC homes.
2. **Trung Tâm Thương Mại** (`dist_downtown`) — 6–15F glass towers, neon avenues, Helix Corp turf, Supermarket, Bank, Electronics, Apparel.
3. **Chung cư Sông Xanh** (`dist_green_river_apts`) — 6 blocks (5–8F), exterior walkways, **100+ knockable NPC apartments** (doors 101–806), laundromat front.
4. **Ngoại ô Cây Phong** (`dist_maple_suburbs`) — 1–2F garden homes, starter garage, garden shop, family diner.
5. **Khu Xóm Tôn** (`dist_tin_alley`) — Corrugated iron & raw brick, neon purple graffiti, Neon Rats turf, Hùng Máy's garage, flea market.
6. **Khu Công Nghiệp Lò Rèn** (`dist_forge_industrial`) — Steel mills, smokestacks, warehouses, hardware/industrial suppliers, Dr. Priya's clinic.
7. **Cảng Biển Meridian** (`dist_meridian_port`) — Gantry cranes, container stacks, Dockers Guild turf, fish market, container auctions.
8. **Làng Chài Đá Muối** (`dist_saltrock_village`) — Wooden stilt houses over water, fishing boats, Ông Bảo's tackle shop, top fishing spot.
9. **Nông Trại Đồng Xanh** (`dist_greenfield_farms`) — Fields, red barns, silos, Sierra Roja wholesale agri-logistics.
10. **Đồi Vàng** (`dist_golden_hills`) — Glass villas, pools, gated security, endgame mansions, private club, luxury boutiques.
11. **Đại Học & Bệnh Viện** (`dist_university_hospital`) — Brick campus, adult dorms, hospital (overdose/trauma ER), canteen.
12. **Phố Neon** (`dist_neon_strip`) — Casino, bars, karaoke, Crossroads Syndicate turf, **Chợ Đêm Cầu Vòm** (public 18:00–04:00).
13. **Đảo Hải Đăng** (`dist_lighthouse_island`) — Boat-access island, old lighthouse (Chú Tám's hideout), sea caves, legendary fish.
14. **Rừng Thông & Mỏ Cũ** (`dist_pinewood_mines`) — Dense forest, cabins, abandoned mines, weak cell signal, wild herbs & secret meets.
15. **Mạng Ngầm** (`dist_underbelly`) — Sewers, abandoned metro tunnels, **Chợ Đêm Ngầm** (Underground Black Market), secret ending 2.
16. **Sân Bay Cánh Đồng** (`dist_meadow_airfield`) — Small runway, hangars, ATC tower; unlocks in Act 4 (helicopter & international freight).

### 2.3 Street Furniture (150+ Types) & 12 Interior Pockets
- **Street Furniture (`prop_rules.json`)**: District-aware placement including **4 interactive lootable trash bin types** (wheeled plastic bin, public steel bin, large dumpster, recycling cluster with `loot_tables.json` cooldowns), benches, bus/ferry fast-travel stops, 4 streetlight styles, hydrants, mailboxes, ATMs, vending machines, signage, AC units, cables, night-market lanterns, harbor bollards.
- **12 Interior Pockets (`interiors.json` & `shops_interiors.json`)**: Additive pockets at `y = -500` on a `200 m` grid with Baked Lighting, exterior rendering culled, and co-op room sync:
  1. Small Shop (Hardware, Pawn, Fish, Fabric)
  2. Medium Shop (Garden, Electronics, Liquor, Auto Parts)
  3. Large Supermarket (pick items off shelves + two-hand basket to checkout, cameras/security)
  4. Restaurant (sit-down ordering across 36 dishes / 8 cuisines)
  5. Cafe
  6. Bar / Club / Peaky Pub
  7. Clothing Store (4 shops, mirror try-on & recolor)
  8. Barbershop (2 shops, 24 hairstyles + 10 beards + gossip)
  9. Bank
  10. Player Apartment / Workshop (customizable furniture, sleep-summary bed, outfit mirror, Drop Box)
  11. **Chợ Đêm Cầu Vòm** (public night market, 18:00–04:00, 40 stalls)
  12. **Chợ Đêm Ngầm** (underground black market, auctions, Fixer, serial scrubbing)

### 2.4 HouseKit v2 & Detached `DoorUnit` Knocking System
- **HouseKit v2 (`buildings.json`)**: Procedural seed assembly from **12 building bodies/district × 6 roofs × 8 wall colors × 6 trim colors × 10 `DoorUnit` prefabs × 8 windows × 6 porches/balconies × 20+ props × 6 wear/grime levels** → **1,000+ combinations**.
- **Anti-Adjacent-Duplicate Rule**: No two adjacent buildings may share `(body + wallColor + roof)`; every street block must exhibit at least 3 distinct visual variations.
- **Detached `DoorUnit` Prefab Hierarchy**:
  - `Door_Frame`, `Door_Pivot` (`0° → 85°` clean swing), `Peephole_Slide` (`1.55m` height for Underground Night Market / Faction HQ), `Door_Number_Plate`, doorbell, doormat, porch light, `Window_Glow_Mesh` (`MAT_Emission_Glow` lit when NPC is home at night), `Doorstep_Anchor`, `Player_Knock_Anchor`, `DropBox_Mount`, and a mandatory **`1.5 m` deep dark `Foyer` box** behind the door so NPCs step out naturally without wall clipping.
- **4 Knock Scenarios (`KnockDoorInteractable`)**:
  1. *Home & Ready*: `FPS_Interact_Knock` (3 beats) → latch SFX → door opens → NPC steps to `Doorstep_Anchor` (`NPC_Door_Open_Greet`) → Schedule I subtle camera zoom → menu `[Chào hàng / Đưa mẫu thử / Giao đơn / Nhận việc / Rời đi]`.
  2. *Away (per 24h schedule)*: Hollow knock, subtitle *"Không có ai ở nhà..."* (shows return window if known in Contacts); optional Drop Box drop-off.
  3. *Late Night / Low Trust / Spam (>3 knocks)*: Angry voice inside + Trust penalty; 3x spam can trigger police call and district Heat.
  4. *Underground Night Market / Faction HQ*: Guard opens `Peephole_Slide` (`NPC_Door_Peek_Suspicious`) and verifies **Referral** OR **`Trust >= 60` + `Fame >= 40`** (**NEVER a password**). Blacklisted players are permanently rejected.

---

## 3. Citizens (420+ NPCs), 22 Hero NPCs, 8 Distinct UI Themes & Character Creation

### 3.1 420+ Diverse Citizens (`NPCAppearanceGenerator`) & 3-Tier Crowd LOD
- **Compact Network Seed (`~16 bytes`)**: 5 body builds (`1.58m – 1.92m`) × 12 skin tones × facial variations (6 heads, 8 eyes, 8 brows, 6 noses, 6 mouths, 3 adult age brackets) × 24 hairstyles / 16 colors / 10 beards × modular clothing (30 tops, 20 bottoms, 10 shoes, 12 hats, 8 glasses, 8 bags, 10 accessories).
- **Anti-Clone Rule**: Within a **`30 m` radius**, no two NPCs may share more than **`2/6` primary appearance traits**. Outfits adapt to 30 job archetypes, district, and weather (raincoats in rain).
- **24h Schedule (`NPCScheduleSystem v2`)**: `06:00` wake (lights on) → `07:00–08:30` commute to `WorkAnchor` → `12:00` lunch → `17:00` errands/market → `19:00–23:00` leisure or return home → `23:00+` lights off / sleep.
- **3-Tier Crowd LOD**: Tier A (`<35 m`, max 60 server-wide): NavMesh + Full Anim + IK; Tier B (`35–120 m`): 15 Hz Animator, no IK, LOD1 mesh; Tier C (`>120 m`): spline/schedule coordinates only.
- **20 Worker Variants (`NPC_Worker_01`..`20`)**: Uniform overlays for all 14 worker roles applied to the modular base generator.

### 3.2 8 Special NPC Groups & Dedicated UI Themes (`NPCUIThemeRegistry`)
All **22 Hero NPCs** use unique Hero Models (`6,000–9,000 tris`), bone-attached props, signature Idle animations, and activate one of the **8 V5 UI Themes**:

| # | Special NPC Group | Key V5 Hero NPCs | Signature Idle | `uiThemeId` |
|---|---|---|---|---|
| 1 | Fixer / Broker / Fence | Hùng Máy, Selene Ardent | `NPC_Broker_Idle_Paranoid` | `theme_dark_terminal` |
| 2 | Mafia Family (Valdoro) | Don Aurelio Valdoro, Lucia Valdoro | `NPC_Boss_Idle_Aristocrat` | `theme_velvet_gold` |
| 3 | Cartel Logistics (Sierra Roja) | Ramiro Sierra | `NPC_Boss_Idle_Enforcer` | `theme_desert_freight` |
| 4 | Street Gang (Chuột Neon / Grey Bears) | Kiko "Neon" Tanaka, Grey Bears Leader | `NPC_Boss_Idle_Street` | `theme_graffiti_grunge` |
| 5 | Corporate Syndicate (Helix) | Tiến sĩ Elena Voss, Thị trưởng Calloway | `NPC_Boss_Idle_Corporate` | `theme_corporate_audit` |
| 6 | Dockers Guild (Hội Bến Cảng) | Thuyền trưởng Halvorsen | `NPC_Boss_Idle_Dock` | `theme_maritime_manifest` |
| 7 | Corrupt Police (Blue Line) | Trung uý Dale Kruger | `NPC_CorruptCop_Idle` | `theme_police_dossier` |
| 8 | Main Story & Community Pillars | Chú Tám, Luật sư Mira Okonkwo, Thám tử Raymond Vance, Jade Whitfield, Marcus "Fade", Bếp trưởng Linh, Ông Bảo "Muối", Bác sĩ Priya, Danny, Fiona, Gus | `NPC_Story_Explain` / `NPC_Story_Warn` | `theme_cinematic_story` |

### 3.3 Player Character Creator & Disguise Slots
- **Full Body + `FPS_Arms`**: Full Humanoid body visible in co-op & mirrors; `FPS_Arms` with articulated fingers in first-person.
- **Customization**: 12 skin tones, 3 builds + height, face morphs, 24 hair + 10 beards + 16 colors, outfits + recolor, 4 emote voice sets, display name, and **3 quick-swap saved outfit slots** (radial menu disguise to reduce police recognition).
- **Optimization**: Merge modular clothing meshes at spawn via **Skinned Mesh Combine**.

---

## 4. Rigging, IK & 120+ Animations Specification

- **Standard Humanoid Rig (A-Pose, arms angled ~35° down)**:
  - `Hips → Spine → Chest → UpperChest → Neck → Head`
  - Arms (`.L` / `.R`): `Shoulder → UpperArm → LowerArm → Hand` → `Thumb1..2`, `Index1..2`, `Fingers1..2`
  - Legs (`.L` / `.R`): `UpperLeg → LowerLeg → Foot → Toes`
  - Weight Painting: **Normalize All**, **Limit Total = 4 bones/vertex**, zero unweighted vertices, clean L/R symmetry.
- **Motion Quality & Networking**:
  - **30 FPS**, in-place root motion, blend `0.10–0.25s`, 8-directional locomotion Blend Tree, **Animation Rigging** (Two-Bone Hand IK, Foot IK on stairs/slopes, Head Look-At IK), **Animation Events** synchronized with footsteps/knocks/pouring/trimming.
  - Network sync transmits Animator parameters only + client interpolation.
- **120+ Mandatory Animation Clips** (Layer 0 Full Body + Layer 1 `Mask_UpperBody`):
  1. *Locomotion (14)*: Idle, Walk/Run/Sprint 8-way, Strafe, Turn-in-place, Crouch Idle/Walk, Jump/Fall/Land light-heavy, Stair climb.
  2. *Phone & Interaction (12)*: `FPS_Phone_Raise/Idle/Tap/Swipe/Lower/TossBurner`, `NPC_Phone_Hold_UpperBody`, `FPS_Interact_Knock` (3 beats), `FPS_Interact_Use`, `FPS_Interact_Deposit`, `NPC_Door_Open_Greet`, `NPC_Door_Peek_Suspicious`.
  3. *Vehicles (16)*: Skate push/ride/brake/ollie/bail, Scooter push/ride/brake/bail, Bike ride, Open door / Enter / Ignition / Drive / Exit, Boat steer, Helicopter pilot.
  4. *Hold Profiles (`ItemHoldProfile` — 14)*: `OneHandSmall`, `OneHandTool`, `TwoHandBox`, `Bag`, `Drink`, `Phone`, `Rod` (Idle + Walk each), pickup low/mid/high, drop, throw, co-op handoff.
  5. *Production & Agriculture (14)*: Pour soil, plant seed, refill watering can, tilt pour, harvest snip, hang dry, burp cure jar, pour mix, stir mix, press lever, adjust distiller valve, scoop pack, heat seal, label.
  6. *Fishing & Self-Use (10)*: Cast rod, wait, hook yank, reel tug, trophy hold, miss; discreet fictional product use + head-shake/blink/stagger reactions.
  7. *City Life, Shopping, Law & Emotes (22+)*: Carry basket, pay wallet, try clothes, barber chair sit, eat/drink, cook, Sit, Sleep, Talk (2), Call, Wave, Laugh, Argue, Sweep, Cashier, Serve, Hawk, Startle, Dodge, Surrender, Handcuffed, 5 co-op Emotes.
  8. *Boss & Story Special Idles (10+)*: All 8 signature group Idles + `NPC_Story_Explain`, `NPC_Story_Warn`, `NPC_Door_Slam_Angry`.

---

## 5. Performance Budgets & Data Validation Gate

- **Target Hardware**: GTX 1060 6GB @ 1080p Medium → **60 FPS target (`<16.6 ms`)**, **min 45 FPS**, `<1,500` outdoor / `<700` indoor draw calls, `<2.5M` visible tris, `<2 GB` VRAM, `<6 GB` Client / `<8 GB` Server RAM, `<20 s` city load, `<2 s` interior load, `<50 KB/s` per-client bandwidth, max 60 Tier-A NPCs server-wide.
- **Validation Gate (`Pipeline/tools/validate_all.py`)**:
  - Must pass with **0 errors, 0 warnings** across all `Assets/_Project/Data/**/*.json`, `Contract/AssetRequests.csv`, and VI/EN localization parity.
  - Zero orphan/sourceless items in Supply Graph; zero dead-ends in Story DAG; all 8 endings reachable; `usesPassword == false` in `access_rules.json`; `offVehicleMaxSpeedMs <= 6.5` in `vehicles.json`; 100% `*Key` localization coverage in both `localization_vi.json` and `localization_en.json`; 100% asset reference coverage in `Contract/AssetRequests.csv`.
