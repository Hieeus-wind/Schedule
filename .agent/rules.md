# Art, Rig, Animation, Building, Special NPC & Export Constitution

> **Project**: Schedule I-Style Low-Poly Stylized Single-PC Game (Unity URP + Blender + Python)  
> **Workspace Root**: `D:\3D\Vide_coding` (Unity Project Root; game assets live under `Assets/_Project/`)  
> **Status**: Phase 1 Constitution — Binding for all 3D, 2D, Audio, Data, and Automation pipelines.

---

## 0. Critical Content & Fictionality Rule

All crops, base powders, base solutions, formulas, mixes, and processed products MUST be **100% fictional game items** (e.g., fictional plant *Verdis*, *Amberleaf*, *Gloomcap*, *Sunbloom*, *Frostmoss*, fictional *Synth-Powder*, *Vial-X*, *Aether-Crystal*, *Nebula-Gel*, *Void-Tea*, *Pulse-Caps*, *Holo-Tabs*). Never describe, reference, or simulate real-world chemistry or real-world illicit manufacturing techniques.

---

## 1. Visual Style & Modeling Standards

- **Aesthetic**: Low-poly Stylized (*Schedule I* visual direction) — chunky, readable, bold proportions with thick clean silhouettes that read clearly at 1m–30m distance.
- **Beveling**: All hard-surface edges MUST use **Bevel 1–2 segments (`0.005m` – `0.015m`)** to catch specular highlights under URP lighting.
- **Forbidden**:
  - Plain untextured primitive boxes/cylinders without silhouette detail or beveling.
  - High-poly sculpting, micro-noise normal maps, or photoreal PBR textures.
  - Overlapping coplanar faces (z-fighting) or non-manifold/inverted normals.
- **Shading**: Flat or weighted-normal low-poly shading; auto-smooth angle 35°–45° on cylindrical surfaces; clean quad/tri topology.

---

## 2. Shared Color Palette Atlas & URP Materials

### 2.1 Color Palette Atlas (`palette_main.png`)
- **Path**: `Assets/_Project/Art/Materials/palette_main.png`
- **Resolution**: `512 × 512` px, divided into a **16 × 16 grid** (256 color cells, each `32 × 32` px).
- **Unity Import Settings**:
  - `Filter Mode`: **Point (no filter)**
  - `Compression`: **None**
  - `Generate Mip Maps`: **Off** (prevents color bleeding across cell borders)
  - `sRGB (Color Texture)`: **On**
- **UV Block Mapping**:
  - Every face is UV-mapped to the center `50%` of its target color cell (at least `4px` inset from cell borders) so UV interpolation never bleeds into adjacent cells.
  - No unique texture maps per prop/machine/building except `MAT_Phone_Screen` and UI/Icons.

### 2.2 Standard URP Lit Materials (4 Core + 1 Screen)

| Material Name | Shader | Smoothness | Metallic | Notes |
|---|---|---|---|---|
| `MAT_Palette_Matte` | `Universal Render Pipeline/Lit` | `0.15` | `0.0` | Walls, wood, fabric, cardboard, skin, foliage, matte paint |
| `MAT_Palette_Plastic` | `Universal Render Pipeline/Lit` | `0.45` | `0.0` | Electronics casings, crates, containers, painted trims, vinyl |
| `MAT_Palette_Metal` | `Universal Render Pipeline/Lit` | `0.65` | `0.8` | Machine chassis, steel pipes, locks, vehicle rims, tools |
| `MAT_Emission_Glow` | `Universal Render Pipeline/Lit` | `0.30` | `0.0` | Dynamic Emission enabled (`_EmissionColor` HDR); neon signs, status LEDs, windows, grow lights |
| `MAT_Phone_Screen` | `Universal Render Pipeline/Unlit` (or Lit Emission) | `0.85` | `0.0` | Dedicated planar `0..1` UV (unflipped, upright) for RenderTexture / Canvas phone UI |

---

## 3. Blender → Unity Export Specification

- **Units**: Metric `1.0` (`1 Blender unit = 1 meter`).
- **Orientation**:
  - Model facing **Blender Front `-Y`**, **Up `+Z`**.
  - FBX Export settings:
    - `Forward`: **`-Z Forward`**
    - `Up`: **`Y Up`**
    - `Apply Transform`: **`True`** (`use_space_transform=True`, `bake_space_transform=True`)
    - `Apply Scalings`: **`FBX All`**
  - Resulting Unity Transform on import: Facing **`+Z`**, Scale **`(1, 1, 1)`**, Rotation **`(0, 0, 0)`**.
- **Pivots**:
  - **Floor-standing objects** (machines, furniture, buildings, depots, NPCs): Pivot at **bottom-center `(0, 0, 0)`** on the ground plane.
  - **Handheld items / phone / tools**: Pivot at **palm grip origin** aligned to `Socket_Phone_L` / `Socket_Item_R`.
  - **Articulated sub-parts** (doors, lids, drawers, peepholes, trunks, wheels): Separate child sub-mesh with pivot placed precisely at the **hinge axis, slide rail, or wheel hub**.
- **Colliders**:
  - Custom convex hull sub-meshes named `UCX_<MeshName>` (exported in FBX or converted on import), OR clean Unity `BoxCollider` / `CapsuleCollider` primitives on the Prefab.

---

## 4. Modular 3D Asset Budgets & Sockets

### 4.1 Props & Phone
- **Triangle Budget**: `300 – 1,000` tris.
- Includes smartphone tiers (T1 Burner, T2 Standard, T3 Encrypted), packaging bags/jars/boxes, fictional crop pots, watering cans, tools, cash stacks, envelopes, loot props.
- Smartphone MUST have dedicated `MAT_Phone_Screen` quad with clean unflipped `0..1` planar UV.

### 4.2 Depots & Drop Boxes (8 Depot Types + Drop Box T1–T3)
- **Triangle Budget**: `800 – 3,500` tris.
- **8 Depot Types**:
  1. `station_locker` (Station Parcel Locker)
  2. `loose_brick` (Loose Brick Wall Stash)
  3. `park_bin` (Park Trash Bin Drop)
  4. `abandoned_trunk` (Abandoned Car Trunk)
  5. `front_counter` (Front-Shop Counter Drop)
  6. `sewer_manhole` (Sewer Manhole Drop)
  7. `custom_safe` (Custom Hidden Safe)
  8. `faction_crate` (Faction Supply Crate)
- **Drop Box Tiers**: `DropBox_T1` (Rusty Tin), `DropBox_T2` (Reinforced Steel), `DropBox_T3` (Biometric Vault).
- **Required Anchors / Sub-Meshes**:
  - `Loot_Anchor` (Empty transform where dropped packages/cash envelopes spawn)
  - Articulated `Lid_Pivot` or `Door_Pivot` (hinged/sliding open animation)

### 4.3 Production Machines (100+ Machines via 12 Chassis Templates, T1–T4)
- **Triangle Budget**: `500 – 3,000` tris per machine.
- **12 Modular Chassis Templates** (scaled & kitbashed across Tiers T1–T4 with add-on modules, gauges, pipes, hoppers, status LEDs):
  1. `chassis_grow_rack` (Hydroponic / Soil Grow Racks & Tents)
  2. `chassis_dry_cure` (Drying Racks, Dehumidifiers, Curing Cabinets)
  3. `chassis_trim_mill` (Trimmers, Grinders, Sifters, Pulverizers)
  4. `chassis_extractor` (Presses, Centrifuges, Cold-Infusion Extractors)
  5. `chassis_reactor` (Fictional Synthesis Vats, Distillers, Crystallizers)
  6. `chassis_mixer` (Mixing Stations, Blenders, Infusers, Coating Drums)
  7. `chassis_packager` (Baggers, Jar Sealers, Blister Presses, Boxers)
  8. `chassis_storage` (Silos, Hoppers, Cold Vaults, Smart Racks)
  9. `chassis_conveyor` (Belts, Sorters, Splitters, Automated Arms)
  10. `chassis_utility` (Generators, Solar Inverters, Water Pumps, Filters)
  11. `chassis_stealth` (Carbon Scrubbers, Sound Dampeners, Heat Sinks, Jammers)
  12. `chassis_lab_qc` (Quality Scanners, Purity Analyzers, Research Benches)
- **Required Machine Sockets (Empty Transforms)**:
  - `Input_Socket_01` (optional `Input_Socket_02` for multi-input mixers)
  - `Output_Socket_01`
  - `Worker_Stand_Anchor` (ground-level spot where assigned worker stands to operate)
  - `Power_Socket` (cable connection point)

### 4.4 Vehicles
- **Triangle Budget**: `1,000 – 4,500` tris.
- **Required Sub-Meshes / Pivots**:
  - 4 independent wheel meshes (`Wheel_FL`, `Wheel_FR`, `Wheel_RL`, `Wheel_RR`) pivoted at wheel centers.
  - `Trunk_Pivot` (rear hatch/trunk lid hinged for cargo loading) + `Cargo_Anchor`.

---

## 5. Buildings & Knocking System (`NPCHomeDoor`)

### 5.1 Building Categories
- **6 Residential Building Types**:
  1. `res_trailer` (Trailer Park Home)
  2. `res_motel` (Roadside Motel Unit)
  3. `res_bungalow` (Suburban Bungalow)
  4. `res_walkup` (Brick Walk-Up Apartment)
  5. `res_townhouse` (Mid-Town Row Townhouse)
  6. `res_penthouse` (Uptown Villa / Penthouse Entry)
- **17 Legal Shopfronts**: Distinct low-poly signage, awnings, display windows, and storefront entrances matching `shops_suppliers.json`.
- **5 Mobile Black Market Locations**: Van/Container/Alley-Gate/Pier-Shack/Underpass setups matching `blackmarket.json`.
- **7 Faction HQs**: Distinct architectural silhouettes, faction crests, guarded doors, and lighting matching `factions.json`.

### 5.2 Standard `NPCHomeDoor` Hierarchy
Every interactive NPC / Black Market / SafeHouse / Faction door prefab MUST contain:
- `Door_Frame` — Static frame geometry.
- `Door_Pivot` — Hinged door leaf rotating **`0° – 85°`** cleanly inward/outward without clipping.
- `Peephole_Slide` — Sliding metal viewport at **`1.55m`** height (mandatory on Black Market, SafeHouse, and Faction HQ doors).
- `Door_Number_Plate` — Readable apartment/house unit plate.
- `Window_Glow_Mesh` — Uses `MAT_Emission_Glow` to signal occupancy/time-of-day (lit when NPC is home, dark when away).
- `Doorstep_Anchor` — Ground transform where NPC stands when greeting or where deliveries sit.
- `Player_Knock_Anchor` — Ground transform positioning player FPS camera & `FPS_Interact_Knock` alignment.
- `DropBox_Mount` — Wall/porch mount point for optional Drop Box T1–T3 attachment.

### 5.3 Four Knock Scenarios
1. **Home & Ready**: Window lit, NPC walks to `Doorstep_Anchor`, opens `Door_Pivot` (0°→75°), plays `NPC_Door_Open_Greet`, opens dialogue/trade UI.
2. **Away**: Window dark, hollow knock SFX, no answer; optional fallback to leave package in `DropBox_Mount` if installed.
3. **Late Night / Low Trust / Spam Knock → Heat**: Knocking outside schedule, with low trust, or spamming (>3 knocks in 10s) triggers angry shout / `NPC_Door_Peek_Suspicious` and adds **Law Heat** or drops reputation.
4. **Peephole Password / Bribe**: Used by Black Market, SafeHouse, and Faction HQs; `Peephole_Slide` slides open at 1.55m, NPC checks password/rep/bribe before unlocking `Door_Pivot`.

---

## 6. Characters & Special NPC Groups

### 6.1 Base NPC Specifications
- **Height**: `1.78m` total; **Head Height**: `0.27m` (stylized slightly oversized proportions for expressiveness).
- **Triangle Budget**: `2,800 – 4,800` tris.
- **Deformation Topology**: Minimum **3 edge loops** at every major bending joint (shoulders, elbows, wrists, hips, knees, ankles, waist).
- **Hands**: Stylized mitts with **Thumb + Index + Fingers_Block** (clean silhouette, low bone overhead).

### 6.2 Modular Workers (`NPC_Worker_01` .. `NPC_Worker_20`)
- 20 distinct visual variants combining shared base body with modular hair/hats, jackets/aprons/vests, pants, and color palette swaps mapped to the 14 worker roles.

### 6.3 First-Person Arms (`FPS_Arms.fbx`)
- **Triangle Budget**: `~1,500` tris.
- **Sockets**:
  - `Socket_Phone_L` (Left palm grip for smartphone)
  - `Socket_Item_R` (Right palm grip for tools, bags, boxes, cash, watering can)

### 6.4 8 Special NPC Groups & Unique UI Themes
- **Triangle Budget**: `3,800 – 5,800` tris (higher detail budget for unique coats, hats, jewelry, handheld props, custom idle animations).
- Each Special NPC Group binds a **unique 3D visual preset + custom Idle animation + unique UI Theme**:

| # | Special NPC Group | `uiThemeId` | UI Theme Name | Visual & Theme Signature |
|---|---|---|---|---|
| 1 | Black Market Brokers | `dark_underground_terminal` | **Dark Underground Terminal** | Monospace CRT green/amber scanlines, hooded trenchcoat, encrypted tablet prop |
| 2 | High-Society / VIP Buyers | `velvet_gold_ledger` | **Velvet & Gold Ledger** | Burgundy velvet & gold serif ledger, fur-trim blazer, monocle/cigar-holder prop |
| 3 | Freight & Desert Smugglers | `desert_stencil_freight` | **Desert Stencil & Freight** | Military stencil crate UI, dust-goggles poncho/vest, clipboard manifest |
| 4 | Street Gang Bosses | `graffiti_grunge` | **Graffiti Grunge** | Spray-paint tags, distressed paper, bomber jacket, gold chain & bat/baton prop |
| 5 | Corporate / Corrupt Auditors | `clean_corporate_audit` | **Clean Corporate Audit** | Crisp white/slate spreadsheet UI, tailored suit, briefcase & fountain pen |
| 6 | Dock & Maritime Captains | `maritime_manifest` | **Maritime Manifest** | Blueprint navy & brass compass UI, rain slicker/peacoat, radio & manifest |
| 7 | Police / Dirty Detectives | `confidential_police_dossier` | **Confidential Police Dossier** | Manila folder, red "CONFIDENTIAL" stamp, badge/trenchcoat, coffee cup |
| 8 | Main Story Contacts / Mentors | `cinematic_story_dialogue` | **Cinematic Story Dialogue** | Letterboxed portrait dialogue frame, signature outfit & heirloom prop |

---

## 7. Rigging Specification (Shared Unity Humanoid)

- **Bind Pose**: **A-Pose** with arms angled downward at **`~35°`** from horizontal.
- **Bone Hierarchy**:
  - `Hips` → `Spine` → `Chest` → `UpperChest` → `Neck` → `Head`
  - Left & Right Arms: `Shoulder` → `UpperArm` → `LowerArm` → `Hand` →
    - `Thumb1` → `Thumb2`
    - `Index1` → `Index2`
    - `Fingers1` → `Fingers2` (merged middle/ring/pinky block)
  - Left & Right Legs: `UpperLeg` → `LowerLeg` → `Foot` → `Toes`
- **Weight Painting Rules**:
  - Run **Normalize All** on vertex groups before export.
  - Enforce **Limit Total = 4 bones per vertex** (Unity GPU skinning compatibility).
  - Zero unweighted vertices; clean symmetry across `.L` / `.R` bone pairs.

---

## 8. Animation Specification

- **Frame Rate**: **30 FPS**.
- **Root Motion**: **In-Place** (no world translation drift on locomotion loops; Unity CharacterController / NavMeshAgent drives displacement).
- **Export**: Baked NLA strips / individual FBX clips with constant-rate keyframe baking and zero unbaked constraints.

### 8.1 Group 1 — First-Person (`FPS_Arms`) Animations (16+ Clips)
| Clip ID | Frames (30fps) | Loop | Description |
|---|---|---|---|
| `FPS_Idle` | 60f | Yes | Subtle breathing idle |
| `FPS_Interact_Knock` | 24f | No | **3 distinct knock beats** (frames 6, 12, 18) with audio sync events |
| `FPS_Phone_Raise` | 12f | No | Raise left hand phone into view |
| `FPS_Phone_Idle` | 60f | Yes | Steady phone hold in left hand |
| `FPS_Phone_Tap` | 10f | No | Right index finger tap on screen |
| `FPS_Phone_Swipe` | 12f | No | Right hand swipe gesture across screen |
| `FPS_Phone_Lower` | 12f | No | Lower phone out of view |
| `FPS_Phone_TossBurner` | 22f | No | Snap and toss burner phone away |
| `FPS_Interact_Use` | 18f | No | Press button / flip switch / turn valve |
| `FPS_Interact_Deposit` | 20f | No | Place package/envelope into depot or drop box |
| `FPS_HoldBox_Idle` | 60f | Yes | Two-handed crate/box carry idle |
| `FPS_HoldBox_Walk` | 30f | Yes | Two-handed crate/box carry walk bob |
| `FPS_Tool_Watering` | 36f | Yes | Tilt watering can pouring arc |
| `FPS_Tool_Harvest` | 24f | No | Snip/clip fictional plant with shears |
| `FPS_Mix_Pour` | 30f | No | Pour fictional ingredient container into mixer |
| `FPS_Pack_Bag` | 28f | No | Scoop & seal product into bag/jar |

### 8.2 Group 2 — Humanoid NPC Animations (20+ Clips)
- **Locomotion & Carry**:
  - `NPC_Idle` (60f, Loop)
  - `NPC_Walk` (30f, Loop)
  - `NPC_Run` (20f, Loop)
  - `NPC_Phone_Hold_UpperBody` (60f, Loop — Avatar Mask upper body)
  - `NPC_Carry_Idle` (60f, Loop)
  - `NPC_Carry_Walk` (30f, Loop)
- **Door & Interaction**:
  - `NPC_Door_Open_Greet` (36f, No — reach knob, open, welcoming nod)
  - `NPC_Door_Peek_Suspicious` (36f, No — lean to peephole / cracked door, suspicious glare)
  - `NPC_Interact_Depot` (30f, No — open depot & retrieve/deposit item)
- **Work & Status**:
  - `NPC_Operate_Machine` (48f, Loop — dials, levers, hopper check)
  - `NPC_Pack_Table` (40f, Loop — weigh, bag, seal at packing bench)
  - `NPC_Water_Plant` (45f, Loop — water grow rack pots)
  - `NPC_Tired_Slouch` (60f, Loop — fatigued worker posture)
  - `NPC_Surrender_Arrested` (36f, No — hands raised, kneel/cuff pose)
- **8 Special NPC Signature Idles** (60f–90f, Loop):
  - `NPC_Idle_Broker_Terminal` (checks encrypted tablet)
  - `NPC_Idle_VIP_Ledger` (inspects gold pocket-watch / ledger)
  - `NPC_Idle_Smuggler_Manifest` (leans on crate, checks clipboard)
  - `NPC_Idle_Gang_Boss` (rests bat/cane on shoulder, confident sway)
  - `NPC_Idle_Corporate_Audit` (adjusts glasses, taps pen on briefcase)
  - `NPC_Idle_Captain_Radio` (checks maritime radio & horizon)
  - `NPC_Idle_Detective_Dossier` (sips coffee, flips case folder)
  - `NPC_Idle_Story_Mentor` (thoughtful arms-crossed mentor stance)

---

## 9. Data Contract & Validation Gate

- Every JSON file under `Assets/_Project/Data/` must pass `python Pipeline/tools/validate_all.py` with **0 errors, 0 warnings**.
- Every `*Key` localization string referenced in any JSON file must exist in both `localization_vi.json` and `localization_en.json`.
- Every `modelId`, `iconId`, `portraitIconId`, `crestIconId`, and `animId` referenced in any JSON file must have a matching row in `Contract/AssetRequests.csv`.
