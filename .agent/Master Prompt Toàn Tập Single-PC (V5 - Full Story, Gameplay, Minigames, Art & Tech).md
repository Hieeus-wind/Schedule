# ANTIGRAVITY MASTER PROMPT V5 — BẢN TOÀN TẬP HOÀN CHỈNH (SINGLE-PC: UNITY + BLENDER + AUDIO)

> **Tài liệu hợp nhất (Single Source of Truth):** Hợp nhất trọn vẹn và đã giải quyết mọi xung đột từ `PHONE_DEPOT_LABOR_V3.md`, `GAME_CATALOG_V3.md`, `MASTER_PROMPT_ADDENDUM_V4.md`, `VEHICLE_PATCH_V4_1.md` và **Story & Minigame Expansion V5**.
> **Nguyên tắc tối thượng:**
> 1. Toàn bộ quá trình sản xuất (Code, UI, Netcode, Blender 3D, Animation, Icon 2D, Audio SFX, QA, Build) chạy trên **1 máy duy nhất (Single PC)** qua **MCP + Headless CLI**.
> 2. **Các quy tắc V4/V4.1/V5 có hiệu lực cao nhất:** Hotbar đúng **8 ô** (không dùng kho đồ lưới cho người chơi); vào Chợ Đêm Ngầm bằng **Giới thiệu hoặc Trust + Tiếng tăm** (không mật khẩu); **phương tiện chỉ cho tốc độ khi đã lên/ngồi xe** + kho đồ riêng từng xe theo vùng & kích cỡ; nhà dùng **HouseKit v2 + DoorUnit rời**; đồ họa chuẩn **Tạo hình V2 ("Gọt Model" chống khối hộp)**.
> 3. **Quy chuẩn nội dung:** Mọi cây trồng (*Verdis*...), chất chế biến, công thức, hiệu ứng, băng đảng, nhân vật đều **100% hư cấu game**, tuyệt đối không mô tả hoá học/kỹ thuật thật; **không có NPC trẻ em** (chỉ người lớn); các phe mang hương vị văn hoá (kiến trúc, ẩm thực, phong cách) nhưng đa chiều, không đồng nhất một cộng đồng với tội phạm.
> 4. **Quy mô thời lượng bắt buộc:**
>    - **Cốt truyện chính:** Nhịp kịch bản dày, có cao trào và bước ngoặt mỗi chặng, thiết kế chuẩn **ít nhất 1 tuần chơi thực tế (40–55+ giờ; ~6–8 giờ/ngày × 7 ngày)**.
>    - **Cốt truyện phụ & Chơi dài hạn (Endgame):** Hệ thống tuyến phụ, đế chế địa bàn, kinh doanh vỏ bọc, hợp đồng tuần và sưu tầm đủ chiều sâu để chơi liên tục **ít nhất 1 tháng thực tế (120–200+ giờ)**.

---

# PHẦN 0. KIẾN TRÚC WORKSPACE THỐNG NHẤT TRÊN 1 MÁY

Antigravity vận hành trong một thư mục gốc duy nhất; mọi file xuất từ Blender/Icon/Audio đổ thẳng vào `UnityProject/Assets/_Project/` và được `AssetPostprocessor` tự động nhận diện, gắn Material/Rig/Prefab.

```text
ProjectRoot/
├── .agent/
│   └── rules.md                        # Hiến pháp V2 (Gọt model, chống khối hộp, Rig, IK, Netcode, Tốc độ xe)
├── Docs/
│   ├── ANTIGRAVITY_MASTER_PROMPT_SINGLE_PC.md  # File toàn tập V5 này (Nguồn sự thật cao nhất)
│   ├── PHONE_DEPOT_LABOR_V3.md
│   ├── GAME_CATALOG_V3.md
│   ├── ADDENDUM_V4.md
│   └── VEHICLE_PATCH_V4_1.md
├── Contract/
│   └── AssetRequests.csv               # Sổ cái kiểm soát 100% 3D, HouseKit v2, 120+ Anim, Icon, Portrait, SFX
├── Pipeline/
│   ├── blender/
│   │   ├── palette_trim_gen.py         # Sinh palette_main.png (512x512) + trim_urban_v2.png (1024x1024)
│   │   ├── art_gate_check.py           # Cổng duyệt tự động: tỷ lệ mesh/bbox (<0.82 prop, <0.60 NPC/cây), AO, bevel
│   │   ├── build_props_items.py        # Điện thoại 3 cấp, Burner, Trạm sạc, Phong bì, Bình tưới có mực nước, 50+ đồ nghề
│   │   ├── build_depots_dropbox.py     # 8 loại Depo + Drop Box T1-T3 + Thùng rác 4 kiểu (tách nắp/bản lề)
│   │   ├── build_machines_plants.py    # 12 Chassis modular cho 100+ máy T1-T4 + Chậu/Đất/Cây 4 giai đoạn + Héo
│   │   ├── build_housekit_city.py      # HouseKit v2 (16 khu x 12 thân, 6 mái, 10 DoorUnit rời, Foyer, 150+ street props)
│   │   ├── build_interiors.py          # 12 mẫu Interior Pocket (Siêu thị, Tiệm đồ, Tiệm tóc, Quán ăn, 2 Chợ Đêm...)
│   │   ├── build_vehicles.py           # 20+ Phương tiện (Ván, Scooter, Xe máy, Ô tô, Tải, Thuyền, Trực thăng) + Sockets
│   │   ├── build_characters.py         # Base Humanoid V2 (khối mặt/tóc điêu khắc), Quần áo rời, 20 Nhân công, 22 Hero NPCs, FPS Arms
│   │   ├── build_animations.py         # Bake & export 120+ clip FBX 30 FPS (BlendTree, Hold, Minigames, Boss Idles, Vehicles)
│   │   └── render_preview.py           # Xuất ảnh 4 góc + Silhouette đen trắng + In-engine lighting preview
│   ├── icons/generate_icons.py         # 256x256 PNG (25 App, 12 Thông báo, Item, Máy, 7 Gia huy, 40 Cá, 36 Món, Portraits)
│   ├── audio/generate_audio.py         # 80+ SFX & Ambient vùng (-14 LUFS; .wav < 2s, .ogg >= 2s)
│   └── tools/
│       ├── validate_all.py             # Validator tổng hợp (Data, Nguồn cung, Cốt truyện, Asset, VI/EN)
│       └── build_game.py               # Build Unity Client (Windows) + Dedicated Server (Win/Linux) + Smoke Test
└── UnityProject/
    └── Assets/_Project/
        ├── Data/                       # Toàn bộ JSON Schema + story/{acts,quests,dialogues,endings,factions,districts,origins}/*.json
        ├── Art/                        # Materials, Models, Animations, Icons, VolumeProfiles
        ├── Audio/                      # SFX, Ambient, Radio, Special NPC Themes
        ├── Prefabs/                    # DoorUnit, HouseKit, Depots, Machines, Vehicles, NPCs, Interiors
        ├── Scenes/                     # Splash, MainMenu, Dev_VerticalSlice, MainCity, InteriorPockets
        ├── Scripts/                    # Core, Movement/Vehicles, Hotbar/Containers, Phone, Depots, Minigames, Story, Factions, AI/LOD, Online
        └── Tests/                      # 32 Ca Automated Test (EditMode & PlayMode)
```

---

# PHẦN 1. HIẾN PHÁP ĐỒ HỌA V2, THÀNH PHỐ CẢNG MERIDIAN, NHÀ CỬA, NPC ĐA DẠNG & ANIMATION

> Lưu trọn bộ Phần 1 này vào `.agent/rules.md`. Antigravity bắt buộc đọc và kiểm tra trước mọi thao tác nghệ thuật hoặc tạo cảnh.

## 1.1 Tạo hình V2: "Gọt Model" Ra Chất Schedule I (Cấm Khối Hộp Trơn)

1. **Ngôn ngữ hình khối 3 tầng chi tiết:**
   - **Tầng 1 (Silhouette chính):** Phải có nhịp lồi/lõm, độ thuôn (taper) hoặc phình nhẹ, nhận diện ngay từ xa dưới dạng bóng đen trắng.
   - **Tầng 2 (Hình phụ):** Gờ viền, bậc thang, khung cửa, tay cầm, nắp bật, cổ áo, cổ tay, đế giày.
   - **Tầng 3 (Chi tiết nhỏ):** Ốc vít, nút bấm, đồng hồ áp suất, ống dẫn, nhãn mác, ổ khóa, khe tản nhiệt.
2. **Kỹ thuật "Soft Box" bắt buộc:** Mọi khối cứng dùng **Bevel 2–3 segments** + Weighted Normals + Auto Smooth `~30°` để bắt sáng sạch dưới ánh sáng Unity URP.
3. **Màu sắc, Trim Sheet & Vertex Color AO:**
   - Dùng chung `palette_main.png` (`512x512`, Filter = `Point`, Compression = `None`) + `trim_urban_v2.png` (`1024x1024`, gạch, ván gỗ, kim loại xước, viền cửa, biển báo) để giàu chi tiết nhưng cực ít draw call.
   - **Bắt buộc bake Vertex Color Gradient (trên sáng – dưới tối) + Vertex Color Ambient Occlusion (AO)** bằng script Blender lên mọi mesh trước khi export.
   - 5 Material URP chuẩn: `MAT_Palette_Matte` (`Smoothness 0.15`), `MAT_Palette_Plastic` (`Smoothness 0.45`), `MAT_Palette_Metal` (`Metallic 0.8, Smoothness 0.65`), `MAT_Trim_Urban`, `MAT_Emission_Glow` (đèn cửa sổ, đèn trồng, biển neon), cộng `MAT_Phone_Screen` (UV phẳng 0–1 cho màn hình điện thoại 3D).
4. **Ngân sách Polycount V2 (Chi tiết sắc nét nhưng nhẹ GPU):**

| Nhóm Asset | Ngân sách (Triangles) | Yêu cầu Đặc biệt |
|---|---|---|
| Vật nhỏ (chai, hộp, dụng cụ, điện thoại, phong bì) | 300 – 900 | Bevel rõ, có nhãn/nút; bình tưới có mesh mực nước riêng |
| Nội thất (giường, tủ, bàn, ghế, quầy) | 600 – 2,000 | Đệm bo cong, tay nắm rời |
| Chậu & Cây hư cấu *Verdis* (mỗi giai đoạn) | 400 – 1,800 | Chậu miệng dày, lớp đất đổi màu theo ẩm, **lá cong 3D low-poly** (không dùng thẻ alpha) có vertex mask rung gió |
| 8 Loại Depo & Drop Box T1–T3 | 1,000 – 3,500 | Tách cánh/nắp (`Door_Pivot`/`Lid_Pivot`/`Brick_Cover_Pivot`) + `Loot_Anchor` |
| Máy móc & Dây chuyền (100+ máy) | 2,000 – 6,000 | 12 bộ Chassis modular nâng cấp theo T1–T4, tách bộ phận chuyển động (`Mixer_Blade_Pivot`, `Press_Piston_Pivot`, `Cam_Head_Pivot`) + `Input/Output/Worker_Stand` sockets |
| Mặt nhà HouseKit v2 (module) | 3,000 – 12,000 | Lỗ cửa khoét sẵn cho `DoorUnit` rời; hỗ trợ Instancing & LOD0/1/2 |
| Phương tiện (20+ loại xe/thuyền/trực thăng) | 3,000 – 9,000 | Tách bánh, vô lăng, cửa (`Door_Driver_Pivot`, `Trunk_Pivot`), gắn đủ `Socket_Seat_*` |
| NPC đại trà & Người chơi | 5,000 – 7,500 | Đầu điêu khắc rõ hàm/gò má/sống mũi, tóc khối 3D, quần áo dày dạng mảnh rời chung skeleton, 6 Blend Shapes biểu cảm |
| Nhân vật Đặc biệt (22 Hero NPCs / Bosses / Story) | 6,000 – 9,000 | Khuôn mặt, sẹo, râu, trang phục và đạo cụ cầm tay độc bản |

5. **Cổng duyệt Tự động (`art_gate_check.py`) — Fail thì tự làm lại, cấm báo `ready`:**
   - **Kiểm tra "độ khối hộp":** Tính tỷ lệ `Volume(Mesh) / Volume(BoundingBox)`. Prop không phải tường/kệ/thùng phẳng phải **`< 0.82`**; nhân vật, cây trồng, thú, cá phải **`< 0.60`**.
   - Kiểm tra bắt buộc: có Bevel, có Vertex Color AO, hướng mặt trước `-Y` trong Blender (Export FBX: `Forward -Z, Up Y, Apply Transform = True`), Pivot ở đáy giữa `(0,0,0)` hoặc tâm bản lề/tay cầm, đủ Socket theo loại asset.
   - Xuất ảnh duyệt 4 góc + **Silhouette đen trắng 4 góc** + ảnh **render dưới ánh sáng URP thật** vào `Pipeline/previews/`.

---

## 1.2 Thành phố Cảng Meridian: Bản đồ 16 Khu, Địa hình, Nội thất & HouseKit v2

### A. Quy mô & Môi trường
- **Tên thành phố:** **Cảng Meridian** — diện tích đất đi bộ `~1.8 km × 1.8 km` + biển, **Sông Lam** cắt ngang từ đồi xuống biển với **3 cây cầu** (cầu vòm đá, cầu thép, cầu đi bộ) + **2 đảo nhỏ** (Đảo Hải Đăng & Bãi Đá Muối).
- **Stream Chunk `96 m`:** Tải mượt trong bán kính ~3 chunk, ngoài tầm dùng **Silhouette LOD** (đường chân trời đơn giản).
- **Địa hình & Nước:** Unity Terrain cho ngoại ô/nông trại/rừng/đồi (4 lớp splat: cỏ, đất, cát, đá); Mesh đô thị phẳng cho phố/lô đất/vỉa hè/đường 4 làn & hẻm; mặt biển/sông Stylized (gradient độ sâu vertex color + texture bọt sóng cuộn, không dùng reflection nặng); 20+ kiểu cây low-poly + cụm cỏ GPU Instancing rung gió nhẹ; vũng nước khi mưa, sương mù sáng sớm.

### B. 16 Khu vực Đặc trưng (Mỗi khu một kiến trúc, bảng màu và chức năng)

| # | Khu vực | Kiến trúc & Dấu hiệu nhận diện | Bảng màu | Công trình vào được | Phe / Vai trò chính |
|---|---|---|---|---|---|
| 1 | **Phố Cổ** | Nhà phố 2–3 tầng, gạch đỏ, ban công sắt uốn, mái ngói, dây cờ, quảng trường | Đỏ gạch, kem, xanh rêu | Quán cà phê, cầm đồ, cắt tóc, tiệm bánh, nhà hàng Ý | **Gia tộc Valdoro**; 40 nhà NPC gõ cửa |
| 2 | **Trung Tâm Thương Mại** | Cao ốc kính 6–15 tầng, biển neon, hầm đỗ xe, đại lộ rộng | Xanh thép, trắng, neon | **Siêu thị lớn**, điện tử, tiệm quần áo, ngân hàng | **Tập đoàn Helix**; kiểm toán/tài chính |
| 3 | **Chung cư Sông Xanh** | 6 block 5–8 tầng, hành lang ngoài trời, ban công phơi đồ, ăng-ten | Be, xanh nhạt, vệt ẩm | Tiện lợi tầng trệt, tiệm giặt vỏ bọc | **100+ căn hộ NPC** (cửa 101–806 gõ cửa) |
| 4 | **Ngoại ô Cây Phong** | Nhà vườn 1–2 tầng, gara, hàng rào trắng, sân cỏ, hộp thư | Pastel, xanh lá | Cửa hàng làm vườn, quán ăn gia đình | Khách hàng gia đình, gara khởi đầu & nhà thuê |
| 5 | **Khu Xóm Tôn** | Nhà tôn/gạch trần, dây điện chằng chịt, bể nước mái, graffiti | Gỉ sét, xám, neon tím | Sửa xe (Hùng Máy), quán nhậu, chợ trời | **Băng Chuột Neon**; sửa xe/rửa số seri |
| 6 | **Khu Công Nghiệp Lò Rèn** | Xưởng thép, ống khói, bồn chứa, kho gạch, container | Xám, cam cảnh báo | Ngũ kim/công nghiệp, trạm xăng, phòng khám Bác sĩ Priya | Nhà cung cấp công nghiệp, thuê xưởng tự động |
| 7 | **Cảng Biển Meridian** | Cần cẩu giàn, chồng container màu, tàu hàng, bến phà, hải quan | Xanh hải quân, đỏ phao, vàng | Chợ cá, văn phòng cảng, quán thủy thủ | **Hội Bến Cảng**; đấu thầu container/nhập khẩu |
| 8 | **Làng Chài Đá Muối** | Nhà sàn gỗ nhô mặt nước, lưới phơi, thuyền neo, hải đăng nhỏ | Gỗ bạc, xanh ngọc | Quán hải sản, tiệm đồ câu Ông Bảo | Điểm câu cá hàng đầu, tuyến kết Bình yên |
| 9 | **Nông Trại Đồng Xanh** | Ruộng, kho gỗ đỏ, silo, cối xay gió, máy kéo, ao | Vàng lúa, đỏ kho | Chợ nông sản, tạp hóa nông nghiệp | **Tổ chức Sierra Roja** (sỉ nông sản) |
| 10 | **Đồi Vàng** | Biệt thự kính hiện đại, hồ bơi, cổng bảo vệ, sân golf | Trắng, vàng, xanh cỏ | Câu lạc bộ tư nhân, tiệm đồ hiệu | Khách siêu giàu, biệt thự endgame, bảo vệ tuần tra |
| 11 | **Đại Học & Bệnh Viện** | Tòa gạch nâu + bãi cỏ, ký túc xá người lớn, bệnh viện, sân thể thao | Gạch nâu, xanh lá, trắng | Căng tin, bệnh viện (cấp cứu quá liều/chấn thương) | Khách sinh viên (người lớn), tuyến Danny/Vance |
| 12 | **Phố Neon (Giải trí)** | Casino, nhà hát, bar, karaoke, đèn lồng, bãi xe sang | Đen, hồng, xanh neon | Casino, bar, **Chợ Đêm Cầu Vòm (công khai)** | **Hội Ngã Tư**; giao dịch ngầm & mini-game giải trí |
| 13 | **Đảo Hải Đăng** | Hải đăng cổ, nhà nghỉ bỏ hoang, bãi đá, hang ngầm | Xám, rêu, đỏ trắng | Hải đăng (nơi ẩn náu Chú Tám), hang bí mật | Đi bằng thuyền; cá huyền thoại, kho giấu, Act 3–4 |
| 14 | **Rừng Thông & Mỏ Cũ** | Rừng dày, cabin gỗ, hầm mỏ bỏ hoang, hồ rừng, sóng điện thoại yếu | Xanh thông, nâu đất | Cabin, cửa mỏ | Thảo mộc hoang, hạt hiếm, điểm gặp bí mật |
| 15 | **Mạng Ngầm** | Hệ thống cống, ga tàu điện cổ bỏ hoang, kênh nước tối | Xanh rêu, tối, đèn cam | **Chợ Đêm Ngầm (Chợ đen)**, tàu cổ | Chợ đen cố định + di động, cá cống lạ, kết ẩn 2 |
| 16 | **Sân Bay Cánh Đồng** | Đường băng nhỏ, nhà chứa máy bay, tháp không lưu | Xám, trắng, cam | Nhà chứa, tháp | Mở ở Act 4 (trực thăng, vận tải quốc tế) |

### C. Street Furniture (150+ loại) & Hệ thống Nội thất (12 Interior Pockets)
- **Street Furniture (`prop_rules.json`):** Đặt tự động theo khu — **4 kiểu thùng rác tương tác lục đồ được** (thùng nhựa bánh xe, thùng thép công cộng, dumpster lớn, cụm tái chế có cooldown hồi loot theo `loot_tables.json`), băng ghế, trạm bus/tàu (điểm fast travel), 4 kiểu cột đèn, vòi cứu hỏa, hộp thư, ATM rút/gửi tiền, máy bán nước, biển báo, vạch qua đường, điều hòa ngoài trời, dây điện, đèn lồng chợ đêm, cọc neo cảng.
- **Interior Pocket (`interiors.json`):** Khi mở cửa vào công trình, fade nhanh chuyển sang ô nội thất tải additive tại tọa độ xa (`y = -500`, lưới `200m`), đồng bộ mạng cho mọi người chơi cùng phòng, tắt render bên ngoài và dùng Baked Lighting để giữ 60 FPS.
- **12 Mẫu Nội thất (tái dùng biến thể):** Tiệm nhỏ (Ngũ kim, cầm đồ, cá, vải), Tiệm vừa (Làm vườn, điện tử, rượu, phụ tùng), **Siêu thị lớn** (tự cầm hàng trên kệ/giỏ hàng hai tay ra quầy tính tiền, có camera/bảo vệ chống trộm), **Nhà hàng** (ngồi bàn gọi 36 món từ 8 nền ẩm thực), Quán cà phê, Bar/Club/Pub Peaky, **Tiệm quần áo** (4 tiệm, soi gương đổi màu/mặc ngay), **Tiệm cắt tóc** (2 tiệm, 24 tóc + 10 râu, ngồi ghế nghe tin đồn), Ngân hàng, Căn hộ/Xưởng người chơi (tùy biến nội thất + giường ngủ tổng kết ngày + gương đổi trang phục + Drop Box), **Chợ Đêm Cầu Vòm** (18:00–04:00, 40 quầy công khai), **Chợ Đêm Ngầm** (hầm chợ đen, đấu giá, Fixer, rửa seri).

### D. HouseKit v2 & Hệ thống Cửa Nhà Rời (`DoorUnit`) — Cơ chế Gõ cửa Schedule I
- **HouseKit v2 (`buildings.json`):** Ghép tự động theo seed từ **12 thân nhà/khu × 6 kiểu mái × 8 màu tường × 6 màu viền × 10 kiểu `DoorUnit` × 8 kiểu cửa sổ × 6 hiên/ban công × 20+ phụ kiện × 6 mức cũ/bẩn** → **1,000+ tổ hợp**. Luật cứng: 2 nhà liền kề không trùng `(thân + màu + mái)`, cả dãy phố có tối thiểu 3 điểm khác biệt.
- **Cửa tách rời tuyệt đối khỏi tường:** Thân nhà khoét lỗ sẵn; **`DoorUnit` Prefab** lắp vào `DoorSocket` gồm: `Door_Frame`, `Door_Pivot` (xoay 0°→85°), `Peephole_Slide` (ô mắt thần cho cửa Chợ Đêm Ngầm/Trụ sở phe), `Door_Number_Plate`, chuông cửa, thảm chân, đèn hiên, `Window_Glow_Mesh` (sáng đèn vàng khi NPC ở nhà buổi tối), `Doorstep_Anchor`, và **hộp sảnh tối `Foyer` sâu `1.5m`** sau cánh cửa để NPC bước ra không bao giờ xuyên tường.
- **4 Kịch bản Gõ cửa (`KnockDoorInteractable`):**
  1. *NPC ở nhà & sẵn sàng tiếp:* Chạy `FPS_Interact_Knock` + 3 tiếng gõ rõ nhịp → tiếng mở chốt → cửa mở → NPC bước ra `Doorstep_Anchor` chạy `NPC_Door_Open_Greet`, camera zoom nhẹ kiểu *Schedule I*, mở menu: **\[Chào hàng / Mặc cả\]**, **\[Đưa mẫu thử\]**, **\[Giao đơn đã hẹn\]**, **\[Nhận việc / Hỏi tin\]**, **\[Rời đi\]**.
  2. *NPC đang đi làm / ra ngoài (theo lịch 24h):* Không tiếng bước chân, hiện phụ đề *"Không có ai ở nhà..."* (nếu đã biết lịch trong Danh bạ sẽ nhắc khung giờ về).
  3. *Đêm khuya / Trust thấp / Gõ spam:* Giọng gắt từ bên trong + trừ Trust; spam 3 lần có thể khiến NPC báo cảnh sát tăng Heat khu vực.
  4. *Cửa Chợ Đêm Ngầm / Trụ sở Phe:* Gác cửa mở khe mắt thần `Peephole_Slide` (`NPC_Door_Peek_Suspicious`) kiểm tra **Người giới thiệu (Referral)** hoặc **Trust >= 60 + Tiếng tăm >= 40** (tuyệt đối KHÔNG dùng mật khẩu). Nếu đạt → chào bằng tên/biệt danh và mở chốt; nếu chỉ có giới thiệu → có người đi kèm, giá lần đầu cao hơn; nếu không đạt → *"Chưa ai nói tốt cho cậu"*; nếu nằm trong sổ đen (phản bội/chỉ điểm) → vĩnh viễn đóng.

---

## 1.3 NPC Đa dạng (420+ Cư dân), 8 Bộ UI Đặc trưng cho Hero NPCs & Tạo nhân vật

### A. Bộ sinh 420+ Cư dân Thành phố (`NPCAppearanceGenerator`)
- Đồng bộ mạng nhẹ (`~16 byte` seed): 5 dáng thân (`1.58m–1.92m`) × 12 màu da × khuôn mặt (6 đầu, 8 mắt, 8 lông mày, 6 mũi, 6 miệng, 3 độ tuổi người lớn) × 24 tóc/16 màu/10 râu × quần áo (30 áo, 20 quần/váy, 10 giày, 12 mũ, 8 kính, 8 túi, 10 phụ kiện).
- **Luật chống trùng:** Trong bán kính `30 m`, không có 2 NPC trùng quá `2/6` đặc điểm chính. Trang phục tự thay theo nghề (30 archetype), khu vực và thời tiết (mặc áo mưa khi trời mưa).
- **Lịch sinh hoạt 24h (`NPCScheduleSystem v2`):** `06:00` bật đèn thức dậy → `07:00–08:30` mở cửa ra ngoài đi bộ/bus/xe tới `WorkAnchor` → `12:00` ăn trưa → `17:00` tan làm ghé siêu thị/chợ → `19:00–23:00` giải trí (bar/chợ đêm/phố) hoặc về nhà → `23:00+` tắt đèn đi ngủ.
- **3 Tầng LOD Đám đông:** Tầng A (`<35m`, tối đa 60 NPC toàn server): NavMesh + Full Anim + IK; Tầng B (`35–120m`): Animator 15 Hz, bỏ IK, mesh LOD1; Tầng C (`>120m`): chỉ tính tọa độ dọc spline/lịch trình.
- **20 Biến thể Nhân công (`NPC_Worker_01`..`20`):** Hệ thống đồng phục theo 14 vai trò (tạp dề đóng gói, jumpsuit kỹ thuật, ba lô courier, vest kế toán/quản lý ca, hoodie trinh sát, đồng phục bảo vệ, tai nghe hacker) áp lên bộ sinh ngoại hình.

### B. 8 Nhóm Nhân vật Đặc biệt: Tạo hình 3D Độc bản + Bộ Giao diện UI Đặc trưng Riêng
Mỗi nhóm nhân vật đặc biệt dùng Hero Model (`6,000–9,000 tris`), đạo cụ gắn xương, animation Idle riêng và khi trò chuyện sẽ bật **UI Theme riêng trong `NPCUIThemeRegistry`** (khác màu sắc, font, khung, SFX nền, góc camera chân dung):

| Nhóm NPC Đặc biệt | Tạo hình 3D & Đạo cụ Độc bản | Idle Riêng | Bộ Giao diện UI Đặc trưng (`uiThemeId`) |
|---|---|---|---|
| **1. Fixer / Broker / Fence Chợ đen** *(Hùng Máy, Selene Ardent, Tay tiêu thụ)* | Áo trench-coat/da cổ dựng tối màu, mũ beanie/phớt kéo sụp, kính tròn, găng hở ngón, sẹo nhẹ, cầm điện thoại Burner/điếu thuốc. | `NPC_Broker_Idle_Paranoid` | **`theme_dark_terminal`:** Nền đen nhám `#0D1117`, viền cam/lục phosphor (`#F59E0B`/`#22C55E`), font monospace, hiệu ứng nhiễu sóng nhẹ, thanh **Trust + Tiếng tăm + Rủi ro (Scam/Sting)**, đếm ngược hàng xoay vòng, nút Rửa seri & Mua tin. |
| **2. Gia tộc Mafia kiểu Ý (Valdoro)** *(Don Aurelio, Lucia Valdoro)* | Vest 3 mảnh sọc chìm pinstripe, khăn túi đỏ rượu, tóc chải ngược sợi bạc, nhẫn vàng bản to, xì gà / ly vang. | `NPC_Boss_Idle_Aristocrat` | **`theme_velvet_gold`:** Nền đỏ rượu sẫm `#2B1216`, viền vàng kim `#D4AF37`, font serif, dấu sáp gia huy Valdoro, thanh **Danh dự / Reputation**, điều khoản hợp đồng lâu dài & đọc sắc thái kiêu hãnh. |
| **3. Tổ chức Cartel kiểu Mexico (Sierra Roja)** *(Ramiro Sierra)* | Áo sơ mi họa tiết cổ mở, ghi-lê da bụi, mũ cao bồi / kính phi công, râu quai nón đậm, thắt lưng khóa lớn, bộ đàm. | `NPC_Boss_Idle_Enforcer` | **`theme_desert_freight`:** Nền nâu đất `#261C15`, viền cam đất `#D97706`, phong cách phiếu vận đơn đóng dấu mực đậm, bản đồ tuyến xe tải nông sản & chia ranh giới. |
| **4. Băng Đường phố (Chuột Neon)** *(Kiko "Neon" Tanaka)* | Áo bomber/hoodie rộng in graffiti, mũ lưỡi trai đội ngược, bandana, sneaker hầm hố, xoay chùm chìa khóa. | `NPC_Boss_Idle_Street` | **`theme_graffiti_grunge`:** Nền bê tông tối `#1C1C22`, sơn xịt neon tím/chanh (`#A855F7`/`#84CC16`), khung nghiêng phá cách, bảng đổi đồ Barter & mua tin đường phố. |
| **5. Tập đoàn Doanh nghiệp (Helix)** *(Tiến sĩ Elena Voss)* | Suit cắt may sắc nét xanh navy, cà vạt/khăn lụa, kính gọng mảnh, đồng hồ thông minh, cầm tablet. | `NPC_Boss_Idle_Corporate` | **`theme_corporate_audit`:** Nền trắng xám `#F8FAFC`, chữ xanh đen `#0F172A`, lưới bảng tính tài chính, hiện **Biểu phí pháp lý / Dấu vết kiểm toán**, hợp đồng ký điện tử & rửa tiền doanh nghiệp. |
| **6. Hội Bến Cảng** *(Thuyền trưởng Halvorsen)* | Áo len cổ lọ dày / áo khoác biển chống nước vàng-xanh, mũ len thủy thủ, râu rậm, cầm kẹp vận đơn cảng. | `NPC_Boss_Idle_Dock` | **`theme_maritime_manifest`:** Nền xanh hải quân `#0C1F2C`, viền xanh băng `#38BDF8`, bảng lịch tàu cập bến & khung **Đấu thầu Container** đếm ngược. |
| **7. Cảnh sát Tham nhũng (Đội Blue Line)** *(Trung uý Dale Kruger)* | Sơ mi cảnh sát cởi khuy trên / áo khoác thường phục đè phù hiệu thắt lưng, kính phi công, râu mép dày, ngậm tăm. | `NPC_CorruptCop_Idle` | **`theme_police_dossier`:** Bìa hồ sơ mật màu kem cũ `#E5DCC5` đóng dấu đỏ `CONFIDENTIAL / REDACTED`, hiện trực tiếp **Hồ sơ điều tra của bạn**, mua xóa bằng chứng & thanh lý hàng tịch thu. |
| **8. Nhân vật Cốt truyện Chính** *(Chú Tám, Luật sư Mira, Thám tử Vance, Nhà báo Jade, Bếp trưởng Linh, Ông Bảo, Bác sĩ Priya...)* | Thiết kế độc bản theo phong cách *Peaky Blinders / Breaking Bad* (áo măng-tô dạ cổ điển của Chú Tám, vest luật sư sắc sảo của Mira, áo khoác thám tử nhàu nát của Vance). | `NPC_Story_Explain` / `NPC_Story_Warn` | **`theme_cinematic_story`:** Camera cận cảnh tỷ lệ 1/3 + DoF làm mờ hậu cảnh nhẹ, hộp thoại điện ảnh kèm **Portrait đổi biểu cảm theo từng câu**, tag `[Cốt truyện / Manh mối / Lựa chọn có hậu quả]` và 2–4 nhánh trả lời. |

### C. Tạo & Tùy chỉnh Nhân vật Người chơi (Chuẩn Schedule I)
- **Full Body + FPS Arms:** Người chơi có Full Body cùng rig Humanoid để bạn bè co-op nhìn thấy & soi gương; ở góc nhìn thứ nhất hiển thị `FPS_Arms` có khớp ngón tay.
- **Màn hình tạo nhân vật (Menu chính & Gương tại nhà):** 12 tông da, 3 dáng người + chiều cao, tùy chỉnh khuôn mặt, 24 tóc + 10 râu + 16 màu, trang phục + màu, 4 bộ giọng emote, tên hiển thị, **3 slot trang phục lưu sẵn** (đổi nhanh trên radial menu để ngụy trang giảm nhận diện cảnh sát).
- **Tối ưu:** Gộp các mảnh quần áo rời cùng skeleton bằng **Skinned Mesh Combine** khi spawn.

---

## 1.4 Hệ thống Rigging, IK & 120+ Animation Mượt

- **Rig Humanoid chuẩn (A-Pose, cánh tay hạ chéo ~35°):** `Hips -> Spine -> Chest -> UpperChest -> Neck -> Head`, vai/tay 2 bên có đủ `Thumb1..2`, `Index1..2`, `Fingers1..2`, chân 2 bên có `Toes`. `Normalize All` + tối đa 4 bones/vertex.
- **Chất lượng chuyển động:** 30 FPS, blend `0.10–0.25s`, Blend Tree 8 hướng di chuyển, **Animation Rigging (Two-Bone IK tay, Foot IK trên bậc thang/dốc, Look-At IK đầu)**, 12 nguyên tắc hoạt hình (anticipation, overshoot, follow-through, thở additive), **Animation Events** gắn chuẩn khoảnh khắc âm thanh/gameplay (tiếng bước chân theo bề mặt, tiếng gõ cửa, khoảnh khắc đổ nước/cắt lá). Đồng bộ mạng chỉ gửi tham số Animator + nội suy client.
- **120+ Clip bắt buộc (tách Layer 0 toàn thân + Layer 1 `Mask_UpperBody`):**
  1. *Di chuyển (14 clip):* Idle, Walk/Run/Sprint 8 chiều, Strafe, Turn-in-place, Crouch Idle/Walk, Jump/Fall/Land nhẹ-nặng, Leo bậc.
  2. *Điện thoại & Giao dịch (12 clip):* `FPS_Phone_Raise/Idle/Tap/Swipe/Lower/TossBurner`, `NPC_Phone_Hold_UpperBody`, `FPS_Interact_Knock` (3 nhịp chuẩn SFX), `FPS_Interact_Use`, `FPS_Interact_Deposit`, `NPC_Door_Open_Greet`, `NPC_Door_Peek_Suspicious`.
  3. *Phương tiện (16 clip):* Skate push/ride/brake/ollie/bail, Scooter push/ride/brake/bail, Bike ride, Mở cửa/Ngồi vào/Khởi động/Lái xe/Xuống xe (theo loại), Lái thuyền, Lái trực thăng.
  4. *Cầm nắm (`ItemHoldProfile` — 14 clip):* `OneHandSmall`, `OneHandTool`, `TwoHandBox`, `Bag`, `Drink`, `Phone`, `Rod` (mỗi loại Idle + Walk), nhặt thấp/vừa/cao, thả, ném, trao tay co-op.
  5. *Sản xuất & Nông nghiệp (14 clip):* Đổ đất, gieo hạt, nạp nước bình tưới, nghiêng bình tưới, cắt kéo thu hoạch, treo sấy, mở hũ xả khí, đổ nguyên liệu Mixing, khuấy trộn, gạt cần ép viên, chỉnh van chưng cất, đóng gói, vuốt hàn, dán nhãn.
  6. *Câu cá & Dùng sản phẩm (10 clip):* Quăng cần, chờ, giật cá, kéo cần, giơ cá chiến lợi phẩm, trượt; dùng sản phẩm hư cấu (che khéo góc tay) + phản ứng lắc đầu/chớp mắt/loạng choạng.
  7. *Đời sống, Mua sắm, Pháp luật & Emote (22+ clip):* Cầm giỏ siêu thị, rút ví trả tiền, thử đồ, ngồi ghế cắt tóc, ngồi ăn/uống, nấu ăn, Sit, Sleep, Talk (2), Call, Wave, Laugh, Argue, Sweep, Cashier, Serve, Hawk, Giật mình, Né, Giơ tay đầu hàng, Bị còng tay, 5 Emote co-op.
  8. *Boss & Story Special Idles (10+ clip):* Đủ 8 Idle đặc trưng bảng 1.3B + `NPC_Story_Explain`, `NPC_Story_Warn`, `NPC_Door_Slam_Angry`.

---

# PHẦN 2. CỐT TRUYỆN CHÍNH CHUẨN NHỊP 1 TUẦN CHƠI (40–55 GIỜ)

> **Công thức DNA Kịch bản:**
> - **Schedule I (35%):** Khởi đầu tay trắng từ gara dột nát, tự tay gieo hạt/trộn mẻ/gõ cửa từng căn hộ bán hàng, những vị khách hàng quen vừa kỳ quặc vừa đời thường, sự hỗn loạn hài hước khi cả nhóm co-op cùng chạy hàng tránh cảnh sát.
> - **Breaking Bad (35%):** Bi kịch từ "chỉ làm đủ tiền trả nợ rồi nghỉ" biến thành nỗi ám ảnh về **chất lượng thương hiệu độc quyền**, cái tôi phình to, nỗi nghẹt thở của cuộc sống hai mặt khi **Thám tử Raymond Vance** ngày càng tiến sát sự thật, và cái giá phải trả lên những người vô tội.
> - **Peaky Blinders (30%):** Khí chất gia đình/băng đảng sắt đá trong sương mù cảng biển, những bộ vest đặt may đối đầu trên bàn đàm phán lạnh lẽo, thâu tóm báo chí – công đoàn cảng – bầu cử thị trưởng, mưu kế lật cờ nhiều lớp và những màn phản bội đau thấu xương.

## 2.1 Tiền đề & Dàn Nhân vật Cốt truyện (22 Nhân vật Đầy chiều sâu)

**Bối cảnh:** Nhóm người chơi (1–8 người, đóng vai những người cháu/anh em cùng chung mái nhà) bất ngờ được thừa hưởng một **gara sửa xe ngập nợ tại Ngoại ô Cây Phong, Cảng Meridian** sau khi **Chú Tám (Tám Hoàng)** — người từng nuôi nấng cả nhóm — biến mất không dấu vết trong một đêm mưa bão. Dưới tấm sàn gỗ mục của gara giấu một thứ nguy hiểm hơn cả tiền: **Sổ Cái Meridian (The Meridian Ledger)** — cuốn sổ viết tay liệt kê đường dây hối lộ nối liền **Thị trưởng Calloway, Tập đoàn Helix, Cảnh sát tham nhũng và 6 băng đảng lớn** — nhưng **12 trang quan trọng nhất đã bị xé rời và giấu khắp thành phố**. Ai cũng nghĩ nhóm bạn đang giữ trọn bộ Sổ Cái. Để không bị xóa sổ, các bạn buộc phải xây dựng đế chế riêng từ con số 0.

| Nhân vật | Vai trò | Chất liệu Kịch bản & Cung bậc Phát triển |
|---|---|---|
| **Chú Tám (Tám Hoàng)** | Người dẫn dắt mất tích | Khí chất già dặn kiểu *Peaky Blinders*; cố tình biến mất và xé sổ để buộc kẻ thù lộ mặt; đang ẩn náu ở **Đảo Hải Đăng**, giữ sự thật gây sốc về cái chết của bố mẹ nhân vật chính. |
| **Hùng Máy** | Thợ máy chui, Fixer đầu tiên | Chất hài duyên kiểu *Schedule I* + trung thành kiểu thợ ruột; từng làm kỹ thuật cho Helix, giữ trang sổ đầu tiên và mở đường vào chợ đen. |
| **Thám tử Raymond Vance** | Đối trọng pháp luật | Chất *Hank Schrader (Breaking Bad)*: quyết liệt, sắc sảo, gần gũi ban đầu như người hàng xóm/khách sửa xe nhưng dần ghép từng mảnh bằng chứng; mất em trai vì hàng dỏm nên căm ghét kẻ bán đồ bẩn — có thể thành kẻ thù sống chết hoặc đồng minh bất đắc dĩ. |
| **Mira Okonkwo** | Luật sư bào chữa | Sắc bén kiểu *Saul Goodman pha công tố ngầm*: cứu nhóm ở phiên tòa Act 2, bày cách rửa tiền/lập vỏ bọc, nhưng **bí mật là điệp viên của Văn phòng Công tố Tiểu bang**. |
| **Don Aurelio Valdoro** | Trùm Gia tộc Valdoro (Phố Cổ) | Lịch lãm, trọng danh dự kiểu ông trùm cổ điển; thực lòng muốn rút gia tộc khỏi giới ngầm để sống yên ổn. |
| **Lucia Valdoro** | Em gái & Cố vấn Don Aurelio | Lạnh lùng kiểu *Polly Gray phiên bản tàn nhẫn*: không tin vào giải nghệ, âm thầm giật dây đòi Sổ Cái để thâu tóm cả Phố Cổ. |
| **Ramiro Sierra** | Trùm Tổ chức Sierra Roja | Kiểu *Gus Fring (Breaking Bad)*: cực kỳ điềm tĩnh, sạch sẽ, điều hành chuỗi cung ứng nông sản khổng lồ như một công ty logistics, khinh ghét bạo lực ngu xuẩn nhưng ra tay là diệt tận gốc. |
| **Kiko "Neon" Tanaka** | Thủ lĩnh Băng Chuột Neon | Bốc đồng, tham vọng kiểu *Jesse Pinkman thời nổi loạn pha băng phố*; kẻ gây hấn Act 1 nhưng có thể được cảm hóa thành tay sai đắc lực hoặc bị Helix mua chuộc phản bội ở Act 3. |
| **Tiến sĩ Elena Voss** | Giám đốc Tập đoàn Helix | Phản diện thượng lưu kiểu *Peaky Blinders (Mosley/tài phiệt)*: không bao giờ bẩn tay, dùng luật pháp, kiểm toán, hợp đồng độc quyền và truyền thông để bóp nghẹt đối thủ. |
| **Thuyền trưởng Halvorsen** | Trùm Hội Bến Cảng | Giữ luật bến tàu bằng nắm đấm thép nhưng bảo vệ công nhân cảng; chìa khóa mở thương mại quốc tế ở Act 2–4. |
| **Trung uý Dale Kruger** | Cảnh sát tham nhũng (Blue Line) | Chuyên bán hàng tịch thu và xóa hồ sơ lấy tiền bẩn; con dao hai lưỡi đang bị Vance âm thầm theo dõi. |
| **Selene Ardent** | Thủ lĩnh Hội Ngã Tư | Cựu Fixer điều hành **Chợ Đêm Ngầm**; chỉ tin vào cân bằng quyền lực và quy tắc giới thiệu. |
| **Thị trưởng Calloway** | Chính trị gia đắc cử | Nụ cười truyền hình, con rối của Helix có tên ngay trang đầu Sổ Cái. |
| **Nhóm Gấu Xám (Grey Bears)** | Băng trẻ đối thủ | Tấm gương phản chiếu chính nhóm người chơi ở phiên bản tàn nhẫn hơn; kết quả đối xử với họ quyết định trận chiến Act 4–5. |
| **Jade Whitfield** | Nhà báo điều tra | Theo đuổi sự thật về Sổ Cái; đại diện cho lựa chọn "Công lý" ở Act 5. |
| **Marcus "Fade" Dubois** | Thợ cắt tóc Phố Cổ | Đài phát thanh sống của thành phố, cung cấp tin đồn, manh mối lịch NPC và cảnh báo đột kích. |
| **Bếp trưởng Linh / Ông Bảo "Muối" / Bác sĩ Priya** | Ba trụ cột cộng đồng | Đại diện cho thế giới lương thiện (Ẩm thực, Làng chài, Y tế ngầm), kéo nhân vật chính không hoàn toàn mất nhân tính. |
| **Danny, Fiona, Gus** | Bộ ba Khách quen Đời thường | Chất *Schedule I × Breaking Bad*: ban đầu vui nhộn kỳ quặc khi mua hàng trước cửa, nhưng dần hé lộ tác động thật sự của sản phẩm lên cuộc sống họ, tạo những lựa chọn lương tâm đắt giá. |

---

## 2.2 Lộ trình Nhịp Cốt truyện Chính — Thiết kế chuẩn 7 Ngày Chơi Thực Tế (48 Nhiệm vụ Chính)

> **Quy tắc nhịp độ (Pacing Lock):** Mỗi "Ngày chơi thực tế" (~6–8 giờ chơi) gồm **6–8 nhiệm vụ chính** đan xen mượt mà với khoảng thở gameplay tự do (trồng/chế biến, gõ cửa mở khách, nâng cấp xe/nhà, làm nhiệm vụ phụ), luôn kết thúc bằng **1 Set-piece hành động/đàm phán lớn** và **1 Cú twist (Cliffhanger)**.

### NGÀY 1 (5–7 giờ) — PROLOGUE & MỞ ĐẦU ACT 1: "GARA TRỐNG & CHỮ KÝ XANH"
*Không khí chủ đạo: **Schedule I** (hào hứng lập nghiệp, gõ cửa) + **Breaking Bad** (áp lực món nợ sinh tử & mẻ hàng đầu tiên cực phẩm).*
- **M01 — Thừa kế Đống nợ (Prologue):** Nhóm nhận chìa khóa gara Ngoại ô Cây Phong trong đêm mưa; học di chuyển, hotbar 8 ô, điện thoại 3D, lục tìm hộp đồ của Chú Tám thấy **Bìa Sổ Cái Meridian** và tờ giấy vay nóng `$15,000` của gia tộc Valdoro (hạn chót 7 ngày game).
- **M02 — Tay trắng làm nên:** Ghé Cửa hàng làm vườn mua hạt giống *Verdis*, đất, chậu, bình tưới; thực hành đầy đủ mini-game đổ đất → gieo hạt → nạp nước bình tưới → lắp đèn → thu hoạch → đóng gói.
- **M03 — Gõ cửa Phố Ngoại ô:** Học lịch sinh hoạt NPC, đi bộ gõ cửa 4 căn hộ đầu tiên (gặp **Danny, Fiona, Gus**), chơi mini-game **Chào hàng & Đưa mẫu thử** để có những đồng tiền mặt đầu tiên.
- **M04 — Gã Thợ máy trong Hẻm:** Gặp **Hùng Máy** tại Xóm Tôn; sửa chiếc scooter cũ (học quy tắc lên xe mới có tốc độ + kho giỏ xe) và học luồng đặt hàng **SMS → Depo Trả (Hốc tường) → Depo Giao (Tủ ga)**.
- **M05 — Công thức "Sương Lam":** Mua **Bàn pha công thức (`Mixing Station`)**, tự tay pha trộn mẻ sản phẩm thương hiệu đầu tiên đạt chất lượng >85% (khoảnh khắc *Breaking Bad* — khách hàng phát cuồng vì độ tinh khiết/hương vị đặc trưng).
- **M06 — Tiếng gõ lúc Nửa đêm (Set-piece Ngày 1):** Đàn em của **Lucia Valdoro** tới tận gara đập cửa đòi tiền trả góp đợt 1; ngay sau đó nhóm tìm thấy **Trang Sổ Cái #01** giấu trong lốp xe dự phòng ghi tên **Trung uý Dale Kruger** và chữ ký Chú Tám: *"Đừng tin bất kỳ ai đeo phù hiệu vàng."* (Cliffhanger!).

### NGÀY 2 (6–7 giờ) — HỒI KẾT ACT 1: "LƯỠI DAO SAU NỤ CƯỜI"
*Không khí chủ đạo: **Schedule I** (mở rộng mạng lưới) + **Peaky Blinders** (đối đầu băng phố & bàn tiệc mafia).*
- **M07 — Chung cư Sông Xanh:** Mở rộng địa bàn bán hàng sang 6 block chung cư 100+ căn hộ; học dùng ứng dụng Danh bạ ghi nhớ lịch đi làm/về nhà của khách và thuê căn hộ/xưởng đầu tiên có Drop Box.
- **M08 — Lãnh địa Chuột Neon:** Đàn em **Kiko "Neon" Tanaka** chặn đường trộm hàng trong một điểm Depo của bạn; lần theo dấu vết qua tin đồn của thợ cắt tóc **Marcus "Fade"** tới Xóm Tôn.
- **M09 — Đụng độ Nhà kho Tôn (Lựa chọn Lớn #1):** Bắt sống Kiko khi hắn đang giao dịch hàng giả. **Quyết định:** *Tha cho Kiko và chia phần trăm phân phối* (mở nhánh đồng minh Act 3) hay *Trả đũa dằn mặt và cướp toàn bộ kho hàng* (Kiko nuôi thù, bán đứng bạn cho Helix ở Act 3).
- **M10 — Sấy, Ủ & Dây chuyền Bột:** Mở khóa dây chuyền thứ 2 (Bột/Nước tăng lực vỏ bọc), mua xe ô tô đầu tiên (Hatchback/Sedan — dùng cốp 14–16 ô vận chuyển lô hàng lớn).
- **M11 — Bữa tối tại Nhà hàng Valdoro (Set-piece Đàm phán Peaky Blinders):** Mang đủ tiền trả nợ tới Phố Cổ gặp **Don Aurelio Valdoro** và **Lucia** trong giao diện *Velvet & Gold*. Chơi mini-game **Đàm phán Phòng kín** để từ con nợ trở thành đối tác cung ứng.
- **M12 — Cái bóng ở Ngã tư (Cliffhanger Ngày 2):** Don Aurelio đồng ý hợp tác, nhưng khi bạn rời nhà hàng, **Lucia** chặn lại ở hành lang tối thì thầm: *"Món nợ đã xong, giờ trả lại cuốn sổ của chú mày đi"*. Cùng lúc đó, một vị khách mới thân thiện tên **Raymond Vance** ghé gara sửa xe... và tình cờ nhìn thấy vết đất *Verdis* dưới gầm bàn!

### NGÀY 3 (6–8 giờ) — ACT 2 PHẦN 1: "MỞ CẢNG & VỎ BỌC SẠCH"
*Không khí chủ đạo: **Peaky Blinders** (lên đời doanh nhân, thuê quân, tòa án) + **Breaking Bad** (rửa tiền & vỏ bọc).*
- **M13 — Gia đình Cần Quân:** Mở khóa hệ thống **Thuê Nhân công NPC** (kiểm tra lý lịch để lọc kẻ chỉ điểm), thuê thợ trồng/đóng gói/tài xế đầu tiên, trả lương bằng phong bì tiền mặt qua Depo.
- **M14 — Đồng tiền Sạch:** Mua doanh nghiệp vỏ bọc đầu tiên (Tiệm giặt / Quán ăn nhỏ), học mini-game **Rửa tiền & Cân bằng Sổ sách (`Ledger Audit`)** để chuyển tiền bẩn thành tiền sạch ngân hàng mà không kích hoạt báo động kiểm toán.
- **M15 — Luật của Bến Cảng:** Tới Cảng Meridian gặp **Thuyền trưởng Halvorsen** (giao diện *Maritime Manifest*), thực hiện thử thách dọn lô hàng kẹt hải quan để mở khóa nhập khẩu & đấu thầu Container.
- **M16 — Lô máy "Nóng":** Mua dây chuyền ép viên / máy chưng cất T2 giá hời từ thợ chui — phát hiện máy bị gắn cờ **`hot = true`**, chạy mini-game **Rửa số seri** tại xưởng Hùng Máy trước khi cảnh sát tuần tra quét qua.
- **M17 — Bẫy Chốt Chặn (Set-piece Hành động):** Trên đường lái xe tải/van chở hàng sỉ từ Cảng, chốt cảnh sát đột xuất kiểm tra khoang xe (hàng giấu trong ngăn bí mật giúp giảm bằng chứng). Kịch bản dẫn tới **lần bị bắt đầu tiên** và một đêm trong phòng giam.
- **M18 — Phiên tòa Đầu tiên & Nữ Luật sư (Set-piece Tòa án + Cliffhanger Ngày 3):** Gặp **Mira Okonkwo**; chơi mini-game **Biện hộ Tòa án** để thoát án tù nặng, giữ tài sản. Ra khỏi tòa, Hùng Máy nhắn tin khẩn: *"Tao vừa bảo lãnh cho tụi mày xong. Đêm nay ra Chợ Đêm Cầu Vòm, đi xuống cánh cửa hầm sau quầy mì — tao sẽ giới thiệu tụi mày với người giữ chìa khóa thành phố."*

### NGÀY 4 (6–8 giờ) — ACT 2 PHẦN 2: "ÁNH ĐÈN DƯỚI CỐNG"
*Không khí chủ đạo: **Breaking Bad** (phản gián, bọ nghe lén, đấu trí với thám tử) + **Peaky Blinders** (chợ đêm ngầm & cảnh sát bẩn).*
- **M19 — Cánh cửa Chợ Đêm Ngầm:** Gõ cửa mắt thần tại hầm Phố Neon; nhờ **Giấy giới thiệu của Hùng Máy** được gác cửa cho vào gặp **Selene Ardent** (Hội Ngã Tư). Mở khóa toàn bộ dịch vụ Chợ Đêm Ngầm & App Mạng Ngầm.
- **M20 — Đường dây Xanh (Blue Line):** Gặp **Trung uý Dale Kruger** (giao diện *Police Dossier*) trong con hẻm tối; mua lại một lô hàng bị tịch thu và phát hiện **Trang Sổ Cái #04** có tên của chính **Thị trưởng Calloway**.
- **M21 — Đối thủ Mới nổi (Gấu Xám):** Băng **Gấu Xám (Grey Bears)** bắt đầu giành khách tại Chung cư Sông Xanh bằng sản phẩm nhái nhãn hiệu của bạn nhưng pha tạp gây hại — gặp hậu quả trực tiếp trên khách quen **Danny** (Lựa chọn đạo đức: *Tự bỏ tiền đưa Danny tới phòng khám Bác sĩ Priya và truy lùng hàng giả*, hay *Mặc kệ để tập trung lợi nhuận*).
- **M22 — Bọ Nghe Lén (Set-piece Breaking Bad):** Heat tăng cao, tin nhắn đặt hàng bị rò rỉ làm **Convoy giao hàng bị phục kích**. Nhóm dùng máy dò chơi mini-game **Dò bọ nghe lén (`Bug Sweep`)** lục tung gara và xe tải, tìm ra thiết bị theo dõi gắn dưới gầm xe mang mã số của Đội Điều tra Đặc biệt!
- **M23 — Lời bảo lãnh Đắt giá (Lựa chọn Lớn #2):** Cảnh sát bắt **Hùng Máy** ngay trước cổng xưởng. **Quyết định:** *Bỏ khoản tiền lớn + dùng quan hệ Mira/Kruger cứu Hùng ngay trong đêm* (giữ toàn bộ ưu đãi Chợ đen & trung thành tuyệt đối) hay *Cắt liên lạc để tự bảo vệ* (Hùng vào tù, Chợ đen tăng giá +50% và đóng dịch vụ rửa seri).
- **M24 — Cuộc viếng thăm của Thám tử Vance (Cliffhanger Ngày 4):** **Thám tử Raymond Vance** đứng đợi sẵn trước cửa gara vào sáng sớm — không còng tay, chỉ đặt lên bàn một túi sản phẩm *Verdis* mang tên thương hiệu bạn tự đặt và nói lạnh băng: *"Cậu tưởng tôi chỉ đi sửa cái bộ chế hòa khí sao? Gia tộc Valdoro không cần tiền của cậu. Họ — và tôi — đang tìm cùng một cuốn sổ."*

### NGÀY 5 (7–8 giờ) — ACT 3: "THÀNH PHỐ CỦA AI?"
*Không khí chủ đạo: **Peaky Blinders** (bàn cờ 4 phe, phản bội, đột kích) + **Breaking Bad** (đế chế công nghiệp quy mô lớn).*
- **M25 — Đế chế Tự động hóa:** Thuê xưởng lớn tại Khu Công Nghiệp Lò Rèn, lắp dây chuyền tự động (băng chuyền, máy phân loại, bảng PLC, lọc mùi giảm lộ) để đáp ứng sản lượng hợp đồng sỉ cấp phe.
- **M26 — Bàn cờ Hai Ông Trùm (Lựa chọn Lớn #3):** Xung đột bùng phát giữa **Gia tộc Valdoro** (Phố Cổ) và **Tổ chức Sierra Roja** (Nông trại) sau vụ cháy kho nông sản. **Ramiro Sierra** mời bạn tới trang trại đàm phán (giao diện *Desert Freight*). **Quyết định:** *Đứng về phía Valdoro*, *Bắt tay Sierra Roja*, hay *Đi đường thứ ba độc lập* (bị cả hai chèn ép nhưng làm chủ toàn bộ giá thị trường).
- **M27 — Lời mời từ Tháp Kính (Tập đoàn Helix):** **Tiến sĩ Elena Voss** mời nhóm lên tầng thượng Trung tâm Thương mại (giao diện *Corporate Audit*) đề nghị mua lại toàn bộ mạng lưới phân phối và biến nhóm thành "nhà thầu hợp pháp" — đổi lại phải giao Sổ Cái và loại bỏ đối thủ (Lựa chọn Lớn #4).
- **M28 — Kẻ Nội gián trong Văn phòng:** Qua thông tin từ **Jade Whitfield** (nhà báo) hoặc **Kruger**, bạn đột nhập kho lưu trữ (mini-game **Phá khóa & Mở két sắt**) và phát hiện cú twist chấn động: **Luật sư Mira Okonkwo là điệp viên của Công tố Tiểu bang**, và chính cô đã chuyển một phần bằng chứng cho Vance! (Lựa chọn Lớn #5: *Đối chất thẳng mặt và công bố/giữ bí mật hồ sơ của Mira*).
- **M29 — Cuộc Đột Kích Lớn (Set-piece Hành động Ngày 5):** Do Kiko/Helix hoặc phe thù chỉ điểm, liên quân Cảnh sát + tay súng đối thủ đột kích xưởng công nghiệp lúc nửa đêm! Nhóm phải sử dụng **Máy hủy giấy**, phòng an toàn / đường thoát cống ngầm, lái xe tẩu tán lô hàng cốt lõi qua chốt chặn.
- **M30 — Ra khơi trong Đêm (Cliffhanger Ngày 5):** Sau khi thoát vây, giải mã mật thư trên các trang sổ đã thu thập dẫn tới tọa độ ngoài biển. Nhóm mua/lái **thuyền máy** vượt sóng đêm tới **Đảo Hải Đăng** — nơi ngọn đèn hải đăng bị bỏ hoang bỗng bật sáng 3 nhịp đúng tín hiệu thời thơ ấu của **Chú Tám**!

### NGÀY 6 (7–8 giờ) — ACT 4: "CƠN BÃO MERIDIAN"
*Không khí chủ đạo: **Breaking Bad** (sự thật quá khứ & đối đầu người thân) + **Peaky Blinders** (bầu cử, mất điện toàn thành phố, thanh trừng).*
- **M31 — Người đàn ông trên Ngọn Hải Đăng:** Gặp lại **Chú Tám còn sống** tại Đảo Hải Đăng. Chú tiết lộ sự thật đầy bi kịch: *Sổ Cái Meridian* không chỉ ghi tên kẻ tham nhũng — trang cuối cùng ghi chính **Tập đoàn Helix và Lucia Valdoro** đã dàn dựng vụ tai nạn cảng năm xưa hại chết cha mẹ nhóm bạn để cướp đất bến tàu.
- **M32 — Đêm bầu cử & Bàn cờ Chính trị:** **Sân Bay Cánh Đồng** mở cửa (mở trực thăng & đường vận tải quốc tế). Nhóm có thể thao túng cuộc bầu cử Thị trưởng bằng tiền tài trợ, báo chí của **Jade Whitfield**, hoặc tung tin chấn động đánh sập **Thị trưởng Calloway**.
- **M33 — Cơn Bão Cấp 12 (Sự kiện 4 Pha quy mô Thành phố):** Siêu bão đổ bộ Cảng Meridian (`Warning 6h → Start → Mất điện toàn khu Công nghiệp & Cảng → Đỉnh bão`). **Lựa chọn Lớn #6:** *Dùng thuyền/xe tải và nguồn máy phát của băng để sơ tán & cứu Làng Chài Đá Muối của Ông Bảo* (mở khóa cá huyền thoại & đường kết Bình yên) hay *Lợi dụng mất điện camera để cướp kho tiền & hàng nóng của Helix tại Cảng* (siêu giàu nhưng đánh mất hoàn toàn cảm tình cộng đồng).
- **M34 — Lời thú nhận với Vance (Lựa chọn Lớn #7):** Trong cơn bão, **Thám tử Vance** bị tay sai của **Trung uý Kruger** phục kích để bịt đầu mối vì phát hiện Kruger bán tin cho băng đảng. Nhóm có cơ hội cứu Vance và chọn **nói thật về đường dây hàng giả của Helix/Gấu Xám** — biến kẻ thù truyền kiếp thành đồng minh pháp lý duy nhất có thể lật đổ Helix.
- **M35 — Đối đầu Gấu Xám & Phép thử Nội bộ (Lựa chọn Lớn #8):** **Gấu Xám** tấn công một doanh nghiệp vỏ bọc trọng yếu của bạn (hoặc đề nghị hợp nhất nếu bạn từng nương tay ở Act 2–3). Trong Co-op, xuất hiện quyết định chia quyền kiểm soát quỹ chung & địa bàn (ảnh hưởng kết thúc *Chia rẽ*).
- **M36 — Hội nghị Thượng đỉnh Dưới lòng đất (Cliffhanger Ngày 6):** Trước đêm giao thừa/tổng kết bầu cử, mọi thế lực — Valdoro, Sierra Roja, Helix, Hội Bến Cảng, Cảnh sát & Vance — đều biết Chú Tám đã trở lại và ấn định **Đêm Phán Quyết tại Cảng Meridian**.

### NGÀY 7 (6–8 giờ) — ACT 5: "ĐÊM SỔ CÁI & 8 KẾT THÚC"
*Không khí chủ đạo: **Peaky Blinders Season Finale** (kế hoạch tổng lực hoàn hảo) × **Breaking Bad Felina** (giải quyết mọi ân oán không hối tiếc).*
- **M37 — Chuẩn bị Đòn Quyết định:** Huy động toàn bộ đồng minh bạn đã gây dựng suốt 6 ngày (nhân công, xe tải, trực thăng, đồng minh phe, thông tin báo chí/luật sư) — mỗi quyết định ở Ngày 1–6 đều xuất hiện trực tiếp thành quân bài hỗ trợ hoặc mối đe dọa thực tế trong đêm cuối.
- **M38 — Chiến dịch "Phá khóa Thành phố":** Chuỗi nhiệm vụ đa điểm trên khắp Cảng Meridian: vô hiệu hóa máy gây nhiễu của Helix tại Trung tâm Thương mại, chặn đoàn xe của Lucia Valdoro hoặc Trung uý Kruger, bảo vệ Chú Tám tại Cầu Thép Sông Lam.
- **M39 — Phòng Hội đồng Tháp Helix / Kho Cảng Trung tâm (Cao trào cuối):** Đối mặt trực tiếp **Tiến sĩ Elena Voss**, **Lucia Valdoro** và **Thị trưởng Calloway** với toàn bộ **Sổ Cái Meridian** trên tay.
- **M40 — Phán quyết của Gia đình (Chọn định mệnh — 6 Kết thúc Chính + 2 Kết thúc Ẩn):**
  1. **Kết thúc 1 — Công lý (The Clean Ledger):** Giao trọn Sổ Cái cho **Jade Whitfield & Mira**, lên sóng trực tiếp lật đổ Helix, Calloway và đường dây cảnh sát bẩn. Thành phố hồi sinh sạch sẽ; nhóm chấp nhận án nhẹ/tịch thu tiền bẩn nhưng được tự do và kính trọng.
  2. **Kết thúc 2 — Trùm Thành phố (The Kingpin — Peaky Blinders Finale):** Đốt Sổ Cái ngay trước mặt các ông trùm sau khi đã giữ bản sao khống chế, thanh trừng kẻ phản bội, chính thức ngồi lên chiếc ghế quyền lực cao nhất của toàn bộ Cảng Meridian (tiền vô hạn, mở khóa Biệt thự Đồi Vàng, kẻ thù vẫn rình rập).
  3. **Kết thúc 3 — Doanh nhân (The Tycoon — Breaking Bad Empire):** Bán Sổ Cái cho **Helix / Elena Voss**, hợp pháp hóa 100% chuỗi công nghiệp và bất động sản thành tập đoàn tỷ đô, giàu sang tột đỉnh nhưng mất hết bạn bè cũ (Chú Tám, Ông Bảo, Linh quay lưng).
  4. **Kết thúc 4 — Cộng sự (The Turncoat):** Ký thỏa thuận nhân chứng với **Thám tử Vance**, đánh sập mọi băng đảng đối địch, giữ lại tài sản sạch hợp pháp dưới thân phận mới an toàn.
  5. **Kết thúc 5 — Bình yên (The Quiet Life):** Từ bỏ giới ngầm, trả lại thành phố cho người dân, dùng tiền sạch mở quán hải sản & du thuyền câu cá cùng **Ông Bảo & Bếp trưởng Linh** tại Làng Chài Đá Muối (yêu cầu đã cứu Làng Chài ở Ngày 6).
  6. **Kết thúc 6 — Chia rẽ (Fractured Blood — Co-op Exclusive / Moral Split):** Khi các thành viên trong nhóm co-op bỏ phiếu trái ngược nhau ở khoảnh khắc quyết định hoặc tranh chấp quỹ chung -> nhóm tách làm hai phe, mở chế độ đối đầu nhẹ / hậu truyện riêng từng người.
  7. **Kết thúc Ẩn 1 — "Chú Tám Trở Về" (True Golden Ending):** Điều kiện cực khó: tìm đủ **12/12 trang Sổ Cái** + giữ **Trust >= 80** với 4 đồng minh cốt lõi (Chú Tám, Hùng Máy, Vance/Mira, Halvorsen/Ông Bảo) → lật đổ Helix mà không ai phải hy sinh, cùng Chú Tám xây lại Cảng Meridian tự chủ hoàn toàn.
  8. **Kết thúc Ẩn 2 — "Vua Cống Ngầm" (Comedy Secret Ending):** Hoàn thành chuỗi Easter Egg tại Khu 15 Mạng Ngầm + bắt đủ 5 Cá huyền thoại cống/đảo → kết thúc hài hước kiểu *Schedule I* khi nhóm xây hẳn một thành phố tiệc tùng bí mật dưới ga tàu điện cổ!

> **Sau khi xem Credits:** Game mở thẳng chế độ **Post-Game Freeplay** giữ nguyên toàn bộ tài sản, xưởng, nhân công, xe cộ và mở khóa toàn bộ nội dung dài hạn 1 tháng ở Phần 3!

---

# PHẦN 3. CỐT TRUYỆN PHỤ, MỞ RỘNG & VÒNG LẶP CHƠI DÀI HẠN (1 THÁNG+: 120–200 GIỜ)

Để game không bao giờ bị "hết việc" sau khi phá đảo cốt truyện chính 1 tuần, Antigravity phải xây dựng **6 trụ cột nội dung dài hạn** được quản lý bằng JSON data:

## 3.1 8 Tuyến Nền tảng Cá nhân (Origin Arcs — 32 Nhiệm vụ)
Khi tạo nhân vật, mỗi người chơi chọn 1 nền tảng, nhận 1 Perk khởi đầu và **1 chuỗi 4 nhiệm vụ cá nhân** đan xen vào Act 1–5 (trong co-op 8 người, mỗi người có cốt truyện riêng để kéo đồng đội đi giúp!):
1. **Đầu bếp cũ:** `+15%` buff thức ăn & tốc độ Mixing → Chuỗi quest đối đầu nhà phê bình ẩm thực & mở nhà hàng vỏ bọc 5 sao cùng Bếp trưởng Linh.
2. **Thợ máy:** Giảm 25% phí sửa xe/máy & dễ hơn ở mini-game Rửa seri → Chuỗi quest tìm chiếc siêu xe huyền thoại mất tích của Cảng Meridian.
3. **Y tá bỏ nghề:** Giảm tác dụng phụ khi tự dùng sản phẩm & hồi phục nhanh → Chuỗi quest giúp Bác sĩ Priya phá đường dây thuốc giả của Helix.
4. **Công nhân cảng:** `+2` ô sức chứa xe tải/thuyền & chiết khấu bến cảng → Chuỗi quest điều tra container ma chứa cổ vật vô giá.
5. **Sinh viên (người lớn):** `+20%` tốc độ mở khóa công thức & giảm độ khó mini-game cân bằng nhiệt → Chuỗi quest giải mã sổ tay thí nghiệm cũ trong thư viện Đại học.
6. **Shipper:** `+15%` thời gian lưu Depo & biết trước đường tắt GPS → Chuỗi quest giải cứu đường dây giao hàng khỏi băng cướp Convoy.
7. **Kế toán:** Giảm 25% rủi ro kiểm toán khi Rửa tiền → Chuỗi quest lần theo dòng tiền quỹ đen xuyên ngân hàng Trung tâm.
8. **Dân cờ bạc:** Ưu thế lớn trong Đàm phán & Xì tố Ngầm → Chuỗi quest thắng giải Poker bí mật tại Casino Phố Neon để lấy giấy chủ quyền một quán bar.

## 3.2 7 Tuyến Cốt truyện Phe phái Sâu (42 Nhiệm vụ)
Mỗi phe (Valdoro, Sierra Roja, Chuột Neon, Helix, Hội Bến Cảng, Đội Blue Line, Hội Ngã Tư) có **6 nhiệm vụ riêng biệt** mở theo mốc Reputation (`+10, +25, +40, +55, +75, +90`):
*Bước 1: Thử thách làm quen → Bước 2: Giải quyết sự cố nội bộ → Bước 3: Hợp đồng sỉ đặc biệt → Bước 4: Vạch mặt kẻ phản bội phe → Bước 5: Chiến tranh hoặc Hòa ước liên phe → Bước 6: Mở khóa Công thức Độc quyền / Máy T4 đặc biệt / Xe độ riêng của phe.*

## 3.3 16 Tuyến Địa phương (48 Nhiệm vụ) & 12 Tuyến Khách quen Kỳ quặc (Schedule I Style)
- **48 Nhiệm vụ Địa phương (16 khu × 3):** Phản ánh đời sống từng khu (tin đồn tiệm cắt tóc Phố Cổ, giải cứu mèo hoang/mất điện Xóm Tôn, bữa tiệc bí mật Đồi Vàng, truyền thuyết cá ma Làng Chài, kho báu mỏ bỏ hoang Rừng Thông, hội chợ đồ cổ Nông Trại...).
- **12 Khách quen Kỳ quặc (Danny, Fiona, Gus + 9 cư dân độc lạ):** Mỗi người có chuỗi 3–4 sự kiện khi bạn bán hàng trước cửa (đòi công thức trộn dị biệt như *"Vừa sáng rực vừa nhẹ tênh"*, nhờ tìm đồ thất lạc, mời dự tiệc, hoặc cảnh tỉnh bạn khi họ lạm dụng quá mức).

## 3.4 Cuộc săn 12 Trang Sổ Cái & 16 Bộ sưu tập Bí ẩn
- **12 Trang Sổ Cái Meridian** giấu rải rác qua 12 câu đố thực địa (đằng sau két sắt nhà bỏ hoang, trong container đấu thầu, trong bụng cá huyền thoại, thưởng phe, hầm cống ngầm) — đọc được từng trang trong app Nhật ký để ghép bức tranh bí mật hoàn chỉnh của thành phố.
- **16 Bộ sưu tập theo khu** + **5 Cá huyền thoại** + **20 Cổ vật Hiếm** trưng bày trực tiếp trên tủ kính tại căn hộ/biệt thự của bạn.

## 3.5 Hệ thống Endgame Vòng lặp 4 Tuần (Chơi dài hạn 1 Tháng+)
1. **Chiến tranh Địa bàn Động (Dynamic Turf Control — Peaky Blinders Endgame):** Bản đồ 16 khu chia thành các ô ảnh hưởng. Hằng tuần các phe đối thủ và Gấu Xám sẽ tìm cách lấn sân, cắt nguồn cung hoặc hối lộ cảnh sát ở khu của bạn. Người chơi phải điều phối **Quản lý ca NPC**, đội bảo vệ, hợp đồng độc quyền và đích thân ra mặt đàm phán/chặn convoy để giữ tỷ lệ kiểm soát thành phố từ `0% → 100%`.
2. **Đế chế Công nghiệp 11 Chuỗi & Đế chế Vỏ bọc:** Chinh phục toàn bộ 11 chuỗi sản xuất (từ *Verdis*, Bột, Tinh thể, Viên, Nước tăng lực, Rượu ủ lâu năm, Xì gà, Hàng nhái, Điện tử, Cổ vật đến Hải sản), tự thiết kế nhà máy hoàn toàn tự động bằng **Băng chuyền + AGV + Cánh tay Robot + Bảng PLC + Xe tải/Drone tự động**, cân bằng mạng lưới **5+ doanh nghiệp vỏ bọc** chống lại các đợt **Tổng Kiểm Toán Hàng Tháng**.
3. **Bảng Hợp đồng Syndicate Hàng tuần (Weekly Rotating Ops):** Mỗi tuần game sinh 3 hợp đồng cỡ lớn có độ khó tăng dần: *Chuyến tàu Container Bão tố*, *Đấu giá Chợ Đêm Siêu hiếm*, *Hợp đồng Xuất khẩu Trực thăng*, *Chiến dịch Phản gián Xóa hồ sơ Liên bang* — thưởng skin xe độ, nội thất biệt thự Đồi Vàng, máy T4 độc bản.
4. **Chế độ Thử thách & 80+ Thành tựu:** Hỗ trợ bật **Chế độ Sinh tồn** (thêm thanh Đói bụng, Kiểm toán gắt, Heat lâu hạ, Permadeath nhân công) và theo dõi 80+ thành tựu trên app Thành tựu.

---

# PHẦN 4. TOÀN BỘ HỆ THỐNG GAMEPLAY & BỘ 22 MINI-GAME HOÀN CHỈNH

## 4.1 Người chơi, Hotbar 8 Ô, Tiền mặt & Chuyển khoản
- **Hotbar Đúng 8 Ô (`HotbarSystem`):** Phím `1–8` + cuộn chuột, **KHÔNG CÓ KHO ĐỒ LƯỚI** cho người chơi. Mỗi ô chứa 1 loại vật phẩm theo `sizeClass` (Tí hon: 50, Nhỏ: 20, Vừa: 8, Lớn: 2, Cồng kềnh: 1 — chiếm 2–4 ô chỉ vào được kho lớn/khoang xe). Balo chỉ tăng **% stack mỗi ô** (`+25/+50/+100%`), không tăng số ô. Vật hai tay (giỏ siêu thị, hộp lớn, bao đất) cầm trực tiếp trên tay (chậm 20%) không chiếm ô hotbar.
- **Cầm nắm thật (`ItemHoldProfile` + Two-Bone IK):** Mọi vật cầm trên tay hiện đúng model 3D theo tư thế ngón tay riêng; hỗ trợ nhặt (cao/thấp), thả, ném, đặt lên bàn/kệ, trao tay cho đồng đội co-op.
- **Tiền mặt & Ngân hàng:** HUD góc phải hiện rõ `Tiền mặt (Sạch)` và `Tiền bẩn` (màu khác) kèm toast `+$/-$`. Rút/gửi/chuyển khoản co-op không phí qua app Ngân hàng & ATM. Khi trả lương nhân công hay bỏ tiền vào Depo, tiền hóa thành vật phẩm **Phong bì tiền** có metadata số tiền. Server xác nhận 100% giao dịch chống dupe.

## 4.2 Điện thoại 3D FPS, 25 Ứng dụng, Thông báo 4 Mức & Sự kiện 4 Pha
- **Điện thoại 3D cầm tay (`PhoneController`):** Mở không dừng game, đi chậm 40%; bấm nút phóng to Overlay khi cần đọc kỹ. Có đủ 3 cấp phần cứng, **Pin** (sạc ở nhà/xe/trạm sạc/pin dự phòng), **Sóng** (mất sóng thật ở Hầm/Cống/Rừng sâu/Máy gây nhiễu), **Burner Phone** (vứt đi để cắt dấu vết), **Nghe lén** (lộ tin nhắn khi Heat cao nếu không dò bọ/dùng app mã hóa).
- **25 Ứng dụng (`IPhoneApp` đăng ký bằng `apps.json`):** Tin nhắn (2–4 nút trả lời nhanh + chat co-op), Danh bạ (Trust + lịch nhà NPC), **Bản đồ thật của thành phố** (chụp orthographic có tên 16 khu, sương mù chưa khám phá, lớp lọc Nhà NPC/Cửa hàng/Depo/Chợ đêm/Phe/Heat/Xe đang đậu/Điểm câu/Trạm bus, GPS vẽ tuyến + mũi tên HUD, ghim co-op, Fast Travel qua trạm bus/tàu), Ngân hàng, Đặt hàng, Mạng ngầm, Hợp đồng, Nhật ký/Nhiệm vụ (kèm Lịch sử mở khoá & 12 trang Sổ Cái), Tin tức, Lịch, Thị trường (biểu đồ giá), Nhà & Xe, Nhân viên, Dây chuyền Dashboard, Phe & Quan hệ, Luật pháp/Heat, Crew co-op, Câu cá (sách sưu tầm), Mini-game giải trí, Camera/Ảnh, Ghi chú, Thời tiết, Nhạc/Radio, Thành tựu, Cài đặt (mù màu/cỡ chữ/tắt hiệu ứng nhạy cảm/streamer mode), Trợ giúp (từ điển tự điền).
- **Thông báo (`NotificationService`):** 12 kênh, 4 mức ưu tiên (Khẩn cấp không tự tắt + rung + còi, Cao, Thường, Thấp), gom nhóm chống spam 5–10s, nút hành động trực tiếp, chế độ Im lặng (DND), Thẻ Mở Khoá gộp có nút "Xem", xếp hàng cho người offline, Server chống tranh chấp bấm "Chấp nhận" co-op.
- **Sự kiện Thế giới 4 Pha (40+ sự kiện):** `Warning → Start → Updates → End + Summary` (thời tiết bão/mưa/sương mù, mất điện khu vực, khan hàng, đột kích, chốt chặn, chiến tranh phe, lễ hội, convoy bị cướp, kiểm toán, đấu giá).

## 4.3 Nguồn cung, 17 Cửa hàng, Drop Box, Luồng SMS → 2 Depo & Chợ Đêm Ngầm
- **14 Nguồn cung & 17 Cửa hàng hợp pháp:** Mua trực tiếp trong nội thất hoặc đặt qua điện thoại giao về **Drop Box T1–T3** (1–24 giờ game, phí theo khoảng cách, nâng cấp ngăn lạnh/khóa/giấu, hợp đồng xe tải định kỳ, rủi ro convoy bị cướp).
- **Đặt hàng SMS → 2 Depo (45–60 điểm, 8 loại Depo):** Chọn hàng qua chat → NPC báo **Depo Trả (mang phong bì tiền tới bỏ trước hạn)** và **Depo Giao (tới lấy hàng sau 1–24h)**. Quản lý sức chứa, thời gian lưu (quá hạn mất hàng), độ kín, vùng camera, trạng thái **Depo bị "cháy" (burned)** phải bỏ, chống trộm và khóa slot trên server.
- **Chợ Đêm Cầu Vòm (công khai) & Chợ Đêm Ngầm (Chợ đen):** Vào Chợ Đêm Ngầm bằng **Người giới thiệu** hoặc **Trust >= 60 + Tiếng tăm >= 40**. Có 5 điểm di động theo tuần (báo qua Mạng ngầm), stock xoay vòng 1–3 ngày, đấu giá chợ đen, mua máy hỏng nhẹ/cũ/không giấy phép/máy nóng (`hot=true` cần rửa seri, máy nặng cần xe tải + đội lắp đặt), dịch vụ hối lộ/xóa hồ sơ/giấy tờ giả, vai **Broker** trong co-op.

## 4.4 Phương tiện 20+ (V4.1): Lên Xe Mới Chạy + Kho Đồ Riêng Từng Xe
> **QUY TẮC VÀNG CHỐNG LỖI TỐC ĐỘ (BẮT BUỘC):**
> 1. Sở hữu xe/chìa/ván trong hotbar **KHÔNG cho bất kỳ tốc độ nào**.
> 2. Chỉ khi đã **Mounted/Seated** lên xe mới di chuyển bằng `VehicleController`; lúc đó **`PlayerController` và `CharacterController` BỊ TẮT hoàn toàn** và người chơi được gắn vào socket ghế/chỗ đứng (cấm cộng dồn tốc độ).
> 3. **Trần tốc độ ngang khi KHÔNG ở trên xe `<= 6.5 m/s`** trong mọi tình huống (kể cả Sprint + hiệu ứng + thức ăn + perk). Xuống xe về Walk (`3.8 m/s`) ngay lập tức.
> 4. Hành khách ghế phụ không điều khiển được. Server quyết định ghế ngồi và mô phỏng vận tốc xe.

- **`MovementModeStateMachine`:** `Walk (3.8)` / `Sprint (6.2)` / `Crouch (1.9)` / `MountedStanding` (Ván trượt 9–12, Scooter 8–14 — gấp 1 ô hotbar, giữ E đặt xuống → E bước lên → E xuống → giữ E nhấc lên) / `MountedSeated` (Xe đạp, E-bike, Tay ga, Xe máy 7–35) / `Driver` (Ô tô, Bán tải, Van, Tải 12–35 — E mở cửa → ngồi → giữ E khởi động) / `Passenger` / `Boat` (6–20) / `Heli`. Có chìa khóa, phá khóa, đèn pha, còi, radio, phanh tay, xăng/pin, sửa chữa.
- **20+ Phương tiện & Kho đồ riêng theo Vùng (`vehicles.json`):** Mỗi xe có các vùng kho (`Cốp`, `Hộc găng`, `Ghế sau`, `Thùng sau hở`, `Khoang hàng`, `Ngăn giấu` độ thêm chống cảnh sát khám). **Mỗi ô chỉ chứa 1 loại vật phẩm**, tuân thủ bảng `sizeClass` (`Tí hon 50`, `Nhỏ 20`, `Vừa 8`, `Lớn 2`, `Cồng kềnh 1 chiếm 2–4 ô chỉ vào khoang hàng`). UI kho xe dạng tab theo vùng, kéo thả `Hotbar ↔ Ô kho`, chuột phải chia nửa/lấy 1, Shift+Click chuyển nhanh, khóa ô theo tick chống dupe co-op, mất xe tịch thu là mất cả đồ trong kho.

## 4.5 11 Chuỗi Sản xuất Hư cấu (100+ Máy), Tự dùng Sản phẩm & Đời sống
- **11 Chuỗi Sản xuất Hư cấu:** (1) Lá *Verdis* (trồng 4 giai đoạn + héo, bắt buộc đủ đất/nước/ánh sáng, không tự lớn), (2) Bột, (3) Tinh thể (mùi lộ cao), (4) Viên nén, (5) Nước tăng lực (vỏ bọc), (6) Rượu ủ thùng gỗ, (7) Thuốc lá/Xì gà, (8) Hàng nhái may mặc, (9) Sửa điện tử, (10) Phục chế/giả đồ cổ, (11) Câu cá.
- **Trạng thái Máy (`machine_states.json`):** `Idle → Loaded → Running → Done → Collected` + lỗi `NoPower, NoWater, Jam, Overheat, Broken`. Nhấn E mở trạm thao tác nạp đồ bằng tay + chơi mini-game tạo chất lượng `0..1` (nhân công/tự động chỉ đạt `60–85%` tùy kỹ năng).
- **Tự dùng Sản phẩm Hư cấu (`effects_use.json`):** Giữ chuột phải/F dùng (che khéo góc tay); **16 hiệu ứng hư cấu** (Nhanh nhẹn, Tập trung, Nhẹ tênh, Sáng rực, Hưng phấn, Buồn ngủ, Nóng bừng, Rối loạn...) dùng URP Volume Profile + bộ lọc âm thanh mượt (`0.6–1.2s`), tối đa 3 hiệu ứng cùng lúc, dùng quá nhiều gây mệt rũ/ngất đưa tới bệnh viện tốn phí + dung nạp nhẹ + NPC/cảnh sát chú ý. (Có nút tắt hiệu ứng nhạy cảm trong Cài đặt).
- **Ẩm thực, Quần áo, Tóc:** 8 nền ẩm thực × 36 món có buff nhẹ + nấu ăn tại nhà + chế độ Sinh tồn tùy chọn; 4 tiệm quần áo + 2 tiệm cắt tóc (quần áo mang hiệu ứng nhẹ & ngụy trang giảm nhận diện cảnh sát).
- **Nhân công NPC (2-Tier LOD):** 6 kênh tuyển, 14 vai trò, kiểm tra lý lịch lọc chỉ điểm/gián điệp, trả lương phong bì depo hoặc chuyển khoản, đào tạo quản lý ca, sự kiện SMS (đòi tăng lương, đình công, ăn cắp, bị bắt khai chủ nếu Trust thấp, tiền bịt miệng); `<35m` mô phỏng chi tiết, `>=35m`/offline chuyển sang `AbstractWorkerSimulator`.

---

## 4.6 BỘ 22 MINI-GAME THIẾT YẾU (CHIA 4 NHÓM — ĐẦY ĐỦ CƠ CHẾ)

> Mọi mini-game đều cấu hình qua `minigames.json`, có animation tay FPS, âm thanh phản hồi sắc nét, và **chất lượng `0..1` quyết định trực tiếp lợi nhuận, phẩm chất sản phẩm hoặc kết quả cốt truyện**.

### Nhóm A — 10 Mini-game Sản xuất & Thủ công (Chất *Schedule I × Breaking Bad*)

| # | Mini-game | Cơ chế Điều khiển | Tiêu chí Chất lượng / Hậu quả |
|---|---|---|---|
| 1 | **Đổ đất & Gieo hạt** | Mở bao đất, giữ chuột đổ đúng vạch mức trên chậu; click đặt đều 1–3 hạt rồi phủ đất. | Đúng vạch + đều hạt → tăng tốc nảy mầm & sản lượng gốc. |
| 2 | **Tưới nước (Bình tưới thật)** | Nạp nước ở vòi/bồn (thấy mực nước dâng); giữ chuột trái nghiêng bình rót vào chậu tới vùng xanh `40–80%`. | Hết nước báo *"Bình hết nước"* phải đi nạp; tưới quá `90%` làm ngập úng/héo cây. |
| 3 | **Thu hoạch Tỉa cành** | Cầm kéo tỉa; các điểm cắt sáng lần lượt trên thân cây *Verdis*, click đúng cửa sổ nhịp để cắt mảnh rơi vào giỏ. | Cắt chuẩn → chất lượng cao, nhiều đơn vị; cắt lệch → hỏng nhánh giảm sản lượng. |
| 4 | **Sấy & Lật mẻ** | Kéo thả bó lá lên móc giá phơi/máy sấy; quay lại lật mẻ đúng khung giờ hoặc chỉnh luồng gió máy sấy. | Lật đúng nhịp → khô đều, giữ nguyên sao phẩm chất. |
| 5 | **Ủ & Xả khí (Curing)** | Đóng hũ/tủ ủ; mở nắp xả khí theo nhịp mỗi ngày trong cửa sổ xanh. | Đều đặn → nâng cấp bậc chất lượng (Thường → Bạc → Vàng). |
| 6 | **Pha chế (`Mixing Station`)** | Chọn nền + phụ gia từ khay, giữ chuột **đổ đúng vạch tỉ lệ**, sau đó **xoay chuột theo vòng xoáy** khuấy đều thấy màu đổi mượt, tự đặt tên thương hiệu. | Sai tỉ lệ → giảm chất lượng hoặc tạo biến thể bất ổn; hoàn hảo → mở hiệu ứng tổ hợp độc quyền! |
| 7 | **Cân bằng Nhiệt & Áp suất** *(Bồn phản ứng / Kết tinh hư cấu)* | Điều khiển 2 thanh van Nhiệt & Áp suất giữ kim nằm trong vùng xanh suốt chu kỳ. | Rời vùng đỏ quá lâu → **quá nhiệt / xả mùi lộ cao** (tăng Heat khu vực) hoặc hỏng mẻ. |
| 8 | **Nhịp dập Ép viên** | Gạt cần, bấm đúng thời điểm piston chạm đỉnh lặp N lần; nếu lệch nhịp gây kẹt (`Jam`) phải gạt cần gỡ kẹt. | Chuỗi combo hoàn hảo → viên nén đồng đều, giá bán +25%. |
| 9 | **Chưng cất Rượu / Chọn đoạn thu** | Chỉnh van lửa ổn định và bấm chuyển bình hứng đúng **cửa sổ tinh túy** (bỏ đoạn đầu/cuối kém chất lượng). | Thu chuẩn → độ tinh khiết cao, ủ thùng gỗ tăng giá cấp số nhân. |
| 10 | **Đóng gói, Vuốt hàn & Thủ công Đường kẻ** *(Đóng túi, May hàng nhái, Hàn điện tử, Phục chế cổ vật)* | Kéo đủ số lượng vào túi/khay → **kéo chuột vuốt đường hàn kín** → dán tem; với May/Hàn/Phục chế/Cuốn: kéo con trỏ bám sát đường kẻ mẫu. | Bám đường >90% → hàng chuẩn đẹp; lệch mạnh → làm hỏng cổ vật/hàng lỗi. |

### Nhóm B — 7 Mini-game Giới ngầm, Đàm phán & Pháp luật (Chất *Schedule I × Breaking Bad × Peaky Blinders*)

| # | Mini-game | Bối cảnh Kích hoạt | Cơ chế Điều khiển & Chiến thuật |
|---|---|---|---|
| 11 | **Chào hàng & Mặc cả Trước cửa (`Street Haggle`)** | Gõ cửa nhà NPC / gặp khách ngoài phố | Giao diện 3 lượt: xem **Thanh Nhu cầu & Kiên nhẫn** của khách; chọn **Đưa mẫu thử miễn phí** (tăng mạnh thiện cảm), **Khoe phẩm chất/tên thương hiệu**, hoặc **Chốt giá cao hơn thị trường**. Đẩy quá mức kiên nhẫn → khách sập cửa (`NPC_Door_Slam_Angry`) trừ Trust. |
| 12 | **Đàm phán Phòng kín (`Syndicate Poker-Face`)** | Ngồi bàn với 7 Boss phe & Fixer cấp cao | Đọc **3 chỉ số tâm lý Ông trùm** (Kiêu hãnh, Tham lam, Thận trọng) và biểu cảm khuôn mặt; mỗi lượt tung 1 thẻ chiến thuật (*Nhượng bộ khéo, Tung tin tình báo, Ép giá lạnh lùng, Đánh vào danh dự, Đặt cược địa bàn*). Thắng giúp giảm giá 20–35%, giành độc quyền khu hoặc đảo ngược chiến tranh phe! |
| 13 | **Rửa tiền & Cân bằng Sổ sách (`Ledger Audit`)** | Tại bàn kế toán doanh nghiệp vỏ bọc / cuối tuần | Bảng kéo-thả dòng tiền bẩn vào các mục doanh thu hợp lý của vỏ bọc (Hóa đơn bàn ăn, Doanh số tiệm giặt, Sửa xe...) sao cho **không vượt công suất ảo** và giữ thanh **Rủi ro Kiểm toán (`AuditRisk`)** dưới vạch đỏ trước khi Thanh tra thuế chấm điểm. Sai lệch → bị phạt tiền + tăng bằng chứng. |
| 14 | **Phá khóa & Mở két sắt (`Lockpick & Safe`)** | Phá khóa xe không chìa, mở nhà bỏ hoang, mở két sắt nhiệm vụ | **Khóa thường:** Xoay chốt căng bằng `A/D` + dò góc kẹp bằng chuột tới điểm rung nhẹ rồi xoay mở (nhấn mạnh quá gãy dụng cụ). **Két sắt:** Xoay núm số lắng nghe tiếng *"tách"* trầm khác biệt ở 3 mã số. |
| 15 | **Nối dây Trộm xe & Rửa số seri (`Hotwire & Serial Scrub`)** | Lấy xe không chìa / Xử lý máy nóng (`hot=true`) tại xưởng | **Nối dây:** Ghép đúng 3 cặp dây đánh lửa theo sơ đồ màu trong thời gian đếm ngược trước khi còi báo động hú. **Rửa seri:** Giữ máy mài chạy dọc dãy số trên thân máy, nhả kịp lúc trước khi thanh **Nhiệt độ kim loại** chạm đỏ để không làm cháy mạch/giảm độ bền máy. |
| 16 | **Dò bọ Nghe lén (`Bug Sweep`)** | Khi Heat cao / nghi ngờ Vance gài nghe lén gara, văn phòng, xe | Cầm **Máy dò tần số** di chuyển quanh phòng/xe; nhìn kim đồng hồ nhiễu sóng + nghe tiếng *bíp-bíp* tăng tốc khi lại gần vị trí máy nghe lén giấu sau tủ/gầm bàn/cốp xe → giữ E gỡ bỏ (hoặc chọn **cố tình giữ lại để tung tin giả** lừa cảnh sát!). |
| 17 | **Biện hộ Tòa án (`Courtroom Showdown`)** | Sau khi bị bắt & qua đêm giam (Act 2 trở đi) | 3 vòng đối chất với Công tố viên cùng Luật sư Mira: chọn đúng **Bằng chứng phản bác / Lỗ hổng thủ tục / Chứng cứ ngoại phạm** hoặc thương lượng án phạt/bảo lãnh để giảm tối đa án tù, giữ lại xe/xưởng và giảm Heat. |

### Nhóm C — 1 Mini-game Câu cá Kiểu Stardew Valley (Đầy đủ chiều sâu)

| # | Mini-game | Cơ chế Điều khiển | Nội dung Mở rộng |
|---|---|---|---|
| 18 | **Câu cá Thanh dọc (`Stardew Fishing`)** | Giữ chuột nạp lực quăng phao → chờ 2–12s → nghe *"ting"* + dấu `!` bấm giật trong `0.6s` → giữ chuột nâng thanh xanh / nhả để rơi bám theo biểu tượng cá (5 hành vi: `Mixed, Dart, Smooth, Sinker, Floater`, độ khó 1–10). | 4 bậc cần (Tre → Sợi thủy tinh → Carbon → Chuyên nghiệp), mồi & phụ kiện, **40+ loài cá** theo vùng/giờ/thời tiết, **5 Cá huyền thoại**, bắt rương kho báu giữa lúc kéo cá, bẫy cua trên bến, hoàn hảo (không trượt 1 lần) tăng sao. |

### Nhóm D — 4 Mini-game Phố, Chợ Đêm & Quán Rượu Co-op (Xã hội & Giải trí)

| # | Mini-game | Địa điểm | Cơ chế & Phần thưởng |
|---|---|---|---|
| 19 | **Ném vòng & Bắn bóng Chợ Đêm** | Chợ Đêm Cầu Vòm (18:00–04:00) | Canh góc & lực ném vật lý ngắn gọn; đổi vé lấy đồ trang trí căn hộ, thú bông/vật phẩm tặng tăng Trust NPC. |
| 20 | **Phi tiêu & Bi-a Quán Rượu** | Quán Bar Phố Cổ / Pub Bến Cảng | Canh tâm rung tay phóng phi tiêu / canh cơ bi-a chơi 1 mình hoặc **đấu cược Co-op**; thắng dân địa phương để moi tin đồn chợ đen & giảm Heat phố. |
| 21 | **Xì tố / Xúc xắc Ngầm (`Underground Poker/Dice`)** | Phòng sau Casino Phố Neon / Hầm Hội Ngã Tư | Chơi bài/xúc xắc tố cược tiền mặt hoặc **đặt cược Tin tình báo / Vị trí Depo bí mật** (cực hợp chất *Peaky Blinders*, hỗ trợ tối đa 4–8 người co-op ngồi cùng bàn!). |
| 22 | **Nấu ăn Gia đình & Đua Scooter/Ván trượt** | Bếp căn hộ / Đường phố Cảng Meridian | **Nấu ăn:** Canh thanh nhiệt & thời điểm đảo chảo chế biến cá/nông sản thành món buff. **Đua đường phố:** Chạy qua chuỗi cổng checkpoint bằng ván trượt/scooter/xe máy nhận thưởng tiền sạch & Tiếng tăm. |

---

## 4.7 Màn hình Chính, Chơi Offline, Host Online 1 Nút & Dedicated Server

- **Luồng khởi động (`Splash → Loading → MainMenu.unity`):** Nền 3D thành phố Cảng Meridian sống động ngày/đêm, nhạc chủ đề, UI *Schedule I* style: **Chơi Offline**, **Chơi Online**, **Tiếp tục**, **Nhân vật**, **Cài đặt**, **Credits**, **Thoát**.
- **Chơi Offline:** Dùng chung 1 codebase — chạy chế độ **Host cục bộ không mở mạng**, lưu tại `Application.persistentDataPath/Worlds/<id>/`, hỗ trợ chọn độ khó, bật/tắt cốt truyện, Sinh tồn/Sandbox.
- **Host Online 1 Nút (Không cần mở cổng Router):** Bấm **Bắt đầu** → tự động tuần tự: `UGS Authentication ẩn danh` → `Tạo Relay Allocation (2–8 người)` → `Khởi động Host (NGO/FishNet dùng Relay Transport)` → `Tạo Lobby công khai/riêng tư + Heartbeat` → hiện **Mã phòng (nút Sao chép)** & danh sách người chơi. Hỗ trợ dự phòng `IP:Port`, kiểm tra phiên bản, lưu tiến trình theo ID người chơi khi vào giữa chừng, và lưu an toàn khi host thoát.
- **Dedicated Server (24/7):** Build target headless Windows/Linux (`-batchmode -nographics -config server.json`), console admin (`kick/ban/save/broadcast`), autosave tăng dần, thống kê tick & băng thông.

---

# PHẦN 5. NGÂN SÁCH TỐI ƯU HÓA TOÀN DIỆN (GTX 1060 / 60 FPS / 8 NGƯỜI CO-OP)

| Hạng mục | Ngân sách Bắt buộc (`perf_budgets.json`) |
|---|---|
| Khung hình (1080p Medium, GTX 1060) | **60 FPS** (`< 16.6 ms`), tối thiểu `45 FPS` ở cảnh đông nhất |
| Draw Call (SetPass) | `< 1,500` ngoài trời, `< 700` trong nội thất |
| Triangles trên màn hình | `< 2.5 triệu` |
| VRAM / RAM | VRAM `< 2 GB` (Atlas + Trim dùng chung); RAM Client `< 6 GB`, Server `< 8 GB` |
| Thời gian tải | `< 20s` vào thành phố, `< 2s` vào Interior Pocket |
| Băng thông mạng | `< 50 KB/s` trung bình mỗi client |
| NPC Tầng A | Tối đa `60 NPC` đồng thời trên toàn server (8 người chơi) |

**Kỹ thuật bắt buộc:** SRP Batcher, GPU Instancing (nhà/cây/prop lặp), Static Batching, Occlusion Culling, LOD0–LOD2 + Silhouette LOD, tối đa 4 đèn real-time gần + Baked Lighting cho nội thất, Stream Chunk `96m`, Addressables, **Object Pooling toàn diện** (cấm `Instantiate/Destroy` trong vòng lặp nóng), 3 tầng LOD NPC + tắt IK ngoài `20m`, Jobs/Burst cho giao thông/đám đông, cấm cấp phát GC trong `Update`, tách Canvas tĩnh/động, Interest Management theo khu, tick mạng phân tầng (`Player 30Hz`, `NPC gần 15Hz`, `NPC xa 5Hz`, `Máy theo sự kiện`), lưu nền tăng dần không hitch, có đủ preset đồ họa `Low / Medium / High / Custom`.

---

# PHẦN 6. LỘ TRÌNH 8 ĐỢT THỰC THI TUẦN TỰ TRÊN 1 MÁY (DÁN CHO ANTIGRAVITY)

> **Quy tắc chạy:** Giao từng Đợt cho Antigravity. Chỉ chuyển sang Đợt tiếp theo khi **Tiêu chí nghiệm thu** đạt 100% và `validate_all.py` báo 0 lỗi.

## ĐỢT 1 — KHÓA TOÀN BỘ DATA CONTRACT, STORY BIBLE 1 TUẦN + 1 THÁNG & VALIDATOR

```text
Đọc kỹ `Docs/ANTIGRAVITY_MASTER_PROMPT_SINGLE_PC.md` (toàn tập V5).
Thực hiện trọn vẹn Đợt 1 trên 1 máy:

1. Dựng cấu trúc thư mục ở Phần 0 và ghi trọn Phần 1 vào `.agent/rules.md`.
2. Sinh trọn bộ JSON thực chiến (KHÔNG viết sơ sài/stub) trong `UnityProject/Assets/_Project/Data/`:
   - Lõi & Điện thoại: `apps.json` (25 app), `notifications.json` (12 kênh, 4 ưu tiên), `unlocks.json`, `events.json` (40 sự kiện đủ 4 pha warning/start/updates/end), `message_templates.json`.
   - Thế giới & Thành phố: `districts.json` (16 khu Cảng Meridian), `buildings.json` (HouseKit v2), `prop_rules.json` (150+ street furniture), `interiors.json` & `shops_interiors.json` (12 mẫu nội thất + 2 Chợ Đêm), `loot_tables.json` (10 loại điểm nhặt + 4 kiểu thùng rác).
   - Kinh tế, Sản xuất & Mini-game: `items.json` (đầy đủ `sizeClass`, `stackSize`, `slotCost`, `ItemHoldProfile`), `recipes.json` (11 chuỗi hư cấu + `mix_rules.json`), `machines.json` (100+ máy), `machine_states.json`, `minigames.json` (đủ 22 mini-game 4 nhóm ở Mục 4.6), `shops_suppliers.json` (17 cửa hàng + nhà cung cấp), `depots.json` (48 điểm depo, 8 loại), `orders.json`, `blackmarket.json`, `blackmarket_machines.json`, `access_rules.json` (Giới thiệu / Trust>=60 + Fame>=40, KHÔNG mật khẩu).
   - Phương tiện & Đời sống: `vehicles.json` (20+ xe với `seats`, `speed`, `storage.zones`, `upgrades`), `effects_use.json` (16 hiệu ứng hư cấu), `fish.json` (40+ cá + 5 huyền thoại), `foods.json` (36 món), `restaurants.json` (8 nền ẩm thực), `clothing.json`, `hairstyles.json` (24 tóc + 10 râu).
   - NPC & Phe phái: `npc_archetypes.json` (30 kiểu cư dân), `routines.json` (lịch 24h), `workers.json` (14 vai trò), `hiring_channels.json`, `factions.json` & `faction_trade.json` (7 phe + 10 kiểu giao dịch + ma trận đối địch), `special_npcs.json` (22 Hero NPCs kèm `visualPreset`, `uiThemeId`, `homeDoorId`).
   - Cốt truyện 1 tuần + 1 tháng trong `Data/story/`:
     * `acts.json` & `quests_main.json`: Đủ 40–48 nhiệm vụ chính chia theo 7 Ngày chơi thực tế (M01..M40+ từ Phần 2.2), có cờ lựa chọn lớn (`flags`) và nhánh hậu quả.
     * `endings.json`: 6 kết thúc chính + 2 kết thúc ẩn đầy đủ điều kiện.
     * `quests_origins.json` (8 nền tảng x 4 = 32), `quests_factions.json` (7 x 6 = 42), `quests_districts.json` (16 x 3 = 48), `quests_regulars.json` (12 khách quen), `ledger_pages.json` (12 trang Sổ Cái), `endgame_weekly.json` (Turf War động & Weekly Syndicate Ops).
     * `dialogues/*.json`: Thoại 2–4 lựa chọn có sắc thái Schedule I / Breaking Bad / Peaky Blinders, ảnh hưởng Trust/Fame/Reputation/Flags.
   - Hệ thống: `perf_budgets.json`, `menu_online_config.json`, `localization_vi.json`, `localization_en.json` (100% key).
3. Sinh `Contract/AssetRequests.csv` liệt kê 100% Model, HouseKit v2, 20+ Xe, 22 Hero NPCs, 120+ Animation, Icon 256x256, Portrait & 80+ SFX.
4. Viết `Pipeline/tools/validate_all.py` kiểm tra toàn bộ ràng buộc: không vật phẩm vô nguồn; mọi máy/xe/NPC có `modelId` hợp lệ; mọi `unlock`/`event`/`depo`/`access_rule` chuẩn; toàn bộ đồ thị nhiệm vụ chính/phụ không ngõ cụt & 8 kết thúc đều đạt được; 100% key VI/EN tồn tại. Chạy tới khi đạt **0 errors, 0 warnings**.
```

---

## ĐỢT 2 — BLENDER PIPELINE V2 (GỌT MODEL + CHỐNG KHỐI HỘP), 120+ ANIMATION, ICON & AUDIO

```text
Đọc `.agent/rules.md` (Tạo hình V2 Mục 1.1–1.4) và `Contract/AssetRequests.csv`.
Xây dựng Pipeline Blender (MCP/CLI) + Python trên 1 máy:

### BƯỚC 2A — Gói Mẫu Duyệt Mắt V2 (BẮT BUỘC DỪNG ĐỂ TÔI DUYỆT)
1. Chạy `palette_trim_gen.py` sinh `palette_main.png` + `trim_urban_v2.png` và viết `art_gate_check.py` (tự động kiểm tra tỷ lệ Volume/BBox `<0.82` prop, `<0.60` NPC/cây, Bevel 2–3 seg, Vertex Color AO).
2. Dựng 8 mẫu chuẩn V2 (tuyệt đối KHÔNG còn khối hộp trơn):
   - 1 cụm nhà `HouseKit_v2` (thân nhà có lỗ cửa + phụ kiện + mái) + `DoorUnit_Wood_A.fbx` rời (có `Door_Pivot`, `Peephole_Slide`, `Foyer 1.5m`, `Window_Glow_Mesh`).
   - `Base_NPC_V2.fbx` (5,500 tris, đầu điêu khắc rõ hàm/má/mũi, tóc khối 3D, quần áo dày dạng mảnh rời chung skeleton) + `FPS_Arms.fbx` kèm clip `FPS_Phone_Raise` & `FPS_Interact_Knock`.
   - 2 Hero NPC chứng minh bản sắc: `NPC_Special_HungMay_Fixer.fbx` (trench-coat/áo thợ chui, mũ, kính) & `NPC_Special_DonValdoro.fbx` (vest 3 mảnh pinstripe, khăn đỏ, xì gà).
   - `MCH_Pot_Small` + 4 giai đoạn cây *Verdis* (lá cong 3D rung gió) + trạng thái Héo.
   - `Tool_WateringCan_T1.fbx` (có mesh mực nước bên trong) & `MCH_MixingStation_T2.fbx` (có `Mixer_Blade_Pivot`).
   - `VEH_Sedan_A.fbx` (tách 4 bánh, cửa tài xế, `Trunk_Pivot`, `Socket_Seat_Driver/01..03`).
3. Chạy `art_gate_check.py` (100% PASS) và `render_preview.py` xuất ảnh 4 góc + Silhouette đen trắng + In-engine lighting vào `Pipeline/previews/`. Dừng lại báo cáo để tôi duyệt mắt.

### BƯỚC 2B — Batch Full Toàn bộ Asset 3D, 120+ Animation, Icon 256x256 & 80+ SFX
(Chạy ngay sau khi Bước 2A được duyệt):
1. `build_props_items.py` & `build_depots_dropbox.py`: 3 cấp điện thoại, Burner, Trạm sạc, Phong bì tiền, Bình tưới T1–T3, Cần câu 4 bậc, 40+ loài cá, 36 món ăn, dụng cụ mini-game (máy dò bọ, bộ phá khóa, máy mài seri, bài/xúc xắc), 8 loại Depo, Drop Box T1–T3, 4 kiểu thùng rác mở nắp được.
2. `build_machines_plants.py`: 12 chassis modular sinh đủ model cho 100+ máy T1–T4 + cây trồng + hệ thống băng chuyền/PLC/an ninh.
3. `build_housekit_city.py` & `build_interiors.py`: Đủ bộ HouseKit v2 cho 16 khu (12 thân/khu, 6 mái, 10 DoorUnit, 8 cửa sổ, 20 phụ kiện), 150+ street furniture, 20+ cây/cỏ/đá, 3 cầu, hải đăng, 12 mẫu Interior Pocket + 40 quầy Chợ Đêm.
4. `build_vehicles.py`: Đủ 20+ phương tiện (ván trượt, scooter, xe đạp, e-bike, tay ga, xe máy, hatchback, sedan, SUV, thể thao, sedan sang, van, bán tải, xe tải, thuyền nhỏ/máy, trực thăng, bus/taxi) với đủ socket ghế và cốp/khoang hàng.
5. `build_characters.py`: Đủ bộ mảnh tùy chỉnh (30 áo, 20 quần, 10 giày, 12 mũ, 8 kính, 8 túi, 24 tóc, 10 râu), 20 bộ đồng phục nhân công và toàn bộ **22 Hero NPCs** (Chú Tám, Hùng Máy, Vance, Mira, Don & Lucia Valdoro, Ramiro Sierra, Kiko, Elena Voss, Halvorsen, Kruger, Selene, Calloway, Jade, Marcus, Linh, Ông Bảo, Priya, Danny/Fiona/Gus, Gấu Xám).
6. `build_animations.py`: Bake & export đủ **120+ clip FBX** (Mục 1.4).
7. `generate_icons.py` & `generate_audio.py`: Xuất đủ 256x256 PNG (App, Thông báo, Item, Máy, 7 Gia huy, 40 Cá, 36 Món, Portrait biểu cảm 22 Hero NPCs) và 80+ SFX chuẩn hóa -14 LUFS (gõ cửa, mắt thần, tưới nước, kéo tỉa, câu cá, phá khóa, tiếng bíp dò bọ, máy mài seri, động cơ xe, nhạc vùng & Radio).
8. Chạy `art_gate_check.py` + `validate_all.py` xác nhận 100% file tồn tại & đạt chuẩn.
```

---

## ĐỢT 3 — UNITY CORE LÕI: DI CHUYỂN/XE V4.1, HOTBAR 8 Ô, CẢM GIÁC TAY, GÕ CỬA & MINI-GAME SẢN XUẤT

```text
Kết nối Unity MCP với `UnityProject`. Cài Netcode for GameObjects (hoặc FishNet) theo kiến trúc Server-Authoritative 8 người chơi.

Triển khai Đợt 3 (Core Gameplay Loop chuẩn Schedule I):
1. **AssetPostprocessor & Prefab Builder:** Tự gán Palette + Trim + Vertex Color AO shader, cấu hình chung Humanoid Avatar từ `Base_NPC_V2.fbx`, dựng Animator Controller (Blend Tree 8 chiều + Layer 1 `Mask_UpperBody` + Two-Bone IK/Foot IK/Look-At IK), đóng gói Prefab cho DoorUnit, Depo, Máy, Xe.
2. **`MovementModeStateMachine` & Quy tắc Vàng Tốc độ (V4.1 Mục 4.4):**
   - Walk `3.8`, Sprint `6.2`, Crouch `1.9`; khóa cứng trần tốc độ ngang `<= 6.5 m/s` khi không ở trên xe.
   - Ván trượt/Scooter nằm 1 ô hotbar (giữ E đặt → E bước lên mới chạy). Ô tô/Xe máy/Thuyền: E mở cửa → ngồi vào (`PlayerController` TẮT, `VehicleController` chạy) → giữ E khởi động; ghế phụ không lái được.
   - Xây dựng **Kho đồ riêng từng xe** (`ContainerUI` dùng chung với thùng/Depo/Drop Box) theo vùng kho + `sizeClass`/stack, chống dupe co-op.
3. **Hotbar 8 Ô, Cầm nắm IK & Tiền:**
   - Đúng 8 ô (cấm kho đồ lưới), `ItemHoldProfile` + Two-Bone IK, nhặt/thả/ném/trao tay co-op.
   - HUD Tiền mặt sạch/bẩn, Ngân hàng, chuyển khoản co-op, Phong bì tiền vật lý.
4. **Trạm Thao tác & 10 Mini-game Sản xuất (Nhóm A) + Cây trồng thật:**
   - Cây *Verdis* cần đủ đất/nước/ánh sáng mới lớn qua 4 giai đoạn (thiếu/ngập sẽ héo); Bình tưới có mực nước (hết phải nạp ở vòi/bồn).
   - E mở trạm nạp tay + chơi đủ 10 mini-game sản xuất (Đổ đất/gieo, Tưới, Tỉa thu hoạch, Sấy/Lật, Ủ/Xả khí, `Mixing Station` đổ+khuấy+đặt tên, Cân bằng Nhiệt-Áp suất, Ép viên, Chưng cất, Đóng gói/Hàn/Thủ công).
5. **Tự dùng Sản phẩm (16 hiệu ứng URP Volume) & Câu cá Stardew (Mini-game #18):**
   - Dùng trực tiếp từ hotbar, trộn Volume mượt, quá liều đưa tới bệnh viện.
   - Đủ quy trình Câu cá (quăng, chờ, giật `0.6s`, thanh dọc 5 hành vi cá, hoàn hảo, rương kho báu, 40+ loài, bẫy cua).
6. **Điện thoại 3D FPS, Thông báo 4 mức, Nhà NPC Gõ cửa & Luồng SMS → 2 Depo:**
   - Giơ điện thoại 3D thật, Pin/Sóng/Burner/Nghe lén, `NotificationService` 12 kênh + 4 ưu tiên + DND + chống spam.
   - 5 App lõi đầu tiên (Tin nhắn, Danh bạ, Bản đồ thật + GPS, Đặt hàng Drop Box, Mạng ngầm Depo) + cơ chế gõ cửa `DoorUnit` 4 kịch bản (chưa dùng mật khẩu cho Chợ Đêm Ngầm).
7. Dựng Scene `Dev_VerticalSlice.unity` đầy đủ thành phần và chạy PlayMode Test 0 lỗi Console.
```

---

## ĐỢT 4 — THÀNH PHỐ 16 KHU, 12 NỘI THẤT, 420+ NPC, 8 BỘ UI ĐẶC TRƯNG & 11 MINI-GAME GIỚI NGẦM/PHỐ

```text
Xây dựng toàn bộ Thành phố Cảng Meridian sống động và chiều sâu giao dịch/xã hội:

1. **Dựng `MainCity.unity` (`CityBuilder` + `BuildingGenerator` HouseKit v2):**
   - Đủ 16 khu vực, địa hình Terrain + Sông Lam + 3 cầu + biển + 2 đảo (Đảo Hải Đăng & Đá Muối), chunk `96m`, 150+ street furniture, 4 kiểu thùng rác lục đồ được, giao thông xe NPC + trạm bus/tàu fast travel.
   - Ảnh nền **Bản đồ thành phố thật** (chụp orthographic 16 khu) nạp vào App Bản đồ điện thoại kèm sương mù khám phá & vị trí xe đậu.
2. **12 Mẫu Interior Pocket (Vào/ra đồng bộ co-op không rơi xuyên sàn):**
   - Siêu thị (tự nhặt hàng trên kệ + giỏ hai tay ra quầy tính tiền, camera/bảo vệ), 4 Tiệm quần áo, 2 Tiệm cắt tóc, 8 Nhà hàng (36 món), Quán cà phê/Bar/Pub, Ngân hàng, Căn hộ/Xưởng tùy biến nội thất, **Chợ Đêm Cầu Vòm** (18:00–04:00) và **Chợ Đêm Ngầm** (vào bằng Giới thiệu hoặc Trust>=60 + Fame>=40).
3. **420+ NPC Đa dạng & 3 Tầng LOD:**
   - `NPCAppearanceGenerator` (chống trùng quá 2/6 trong 30m), 30 archetype, lịch sinh hoạt 24h (sáng mở cửa đi làm, tối về nhà bật `Window_Glow_Mesh`).
4. **8 Bộ Giao diện UI Đặc trưng (`NPCUIThemeRegistry`) & 7 Băng đảng:**
   - Triển khai đủ 8 bộ Skin/Audio/Camera/Portrait riêng cho 22 Hero NPCs (Mục 1.3B).
   - Ngoại giao 7 phe (`-100..+100`), Offer Generator, 10 kiểu giao dịch, hiệu ứng domino, cấm vận, nhân chứng.
5. **11 Mini-game Giới ngầm & Phố (Nhóm B + D — Mục 4.6):**
   - Chào hàng Trước cửa (`Street Haggle`), Đàm phán Phòng kín (`Syndicate Poker-Face`), Rửa tiền & Cân bằng Sổ sách (`Ledger Audit`), Phá khóa & Mở két sắt, Nối dây Trộm xe & Rửa số seri, Dò bọ Nghe lén (`Bug Sweep`), Biện hộ Tòa án (`Courtroom Showdown`), Ném vòng/Bắn bóng Chợ Đêm, Phi tiêu & Bi-a Quán rượu, Xì tố/Xúc xắc Ngầm co-op, Nấu ăn & Đua đường phố.
6. **Hoàn thiện đủ 25 App Điện thoại + 11 Chuỗi Sản xuất (100+ Máy) + Nhân công 2-Tier LOD:**
   - Đăng ký đủ 20 app còn lại từ `apps.json`; hoàn thiện đặt máy lưới/snap băng chuyền/điện/lọc mùi/PLC/an ninh; hoàn thiện 6 kênh tuyển + 2-Tier LOD (`35m`) cho nhân công NPC.
```

---

## ĐỢT 5 — TÍCH HỢP TOÀN BỘ CỐT TRUYỆN CHÍNH (1 TUẦN), CỐT TRUYỆN PHỤ & ENDGAME (1 THÁNG+)

```text
Đấu nối toàn bộ kịch bản trong `Data/story/` vào thế giới `MainCity.unity`:

1. **Quest & Narrative Director (`StoryManager`):**
   - Kích hoạt liền mạch **Prologue + 5 Act (7 Ngày chơi thực tế: M01..M40+)** với đầy đủ cắt cảnh in-engine (dùng camera cận cảnh + animation + Portrait), 12 Quyết định lớn lưu cờ xuyên Act, các Set-piece trọng tâm (Đêm đòi nợ gara, Bữa tối Valdoro, Phiên tòa Mira, Vụ phục kích & Dò bọ Vance, Cuộc đột kích xưởng, Vượt biển đêm mở Đảo Hải Đăng, Siêu bão 4 pha Cấp 12, Đêm Sổ Cái) và **6 Kết thúc chính + 2 Kết thúc ẩn**.
   - Hỗ trợ **Co-op Story Sync:** Bỏ phiếu quyết định lớn theo nhóm (hoặc kích hoạt Kết thúc 6 *Chia rẽ* nếu bất đồng sâu sắc).
2. **Hệ thống Tuyến phụ & Chơi dài hạn 1 Tháng+:**
   - 8 Tuyến Nền tảng cá nhân (32 quest), 7 Tuyến Phe phái (42 quest), 16 Tuyến Địa phương (48 quest), 12 Tuyến Khách quen kỳ quặc (Schedule I), Cuộc săn 12 Trang Sổ Cái & 16 Bộ sưu tập trưng bày.
   - **Endgame Post-Game:** Hệ thống **Chiến tranh Địa bàn Động** trên 16 khu, **Bảng Hợp đồng Syndicate Hàng tuần**, **Tổng Kiểm Toán Hàng Tháng**, 80+ Thành tựu, Biệt thự Đồi Vàng & Chế độ Sinh tồn/Sandbox.
3. **Tạo & Chỉnh Nhân vật (`CharacterCreator`) + Sự kiện 4 Pha:**
   - Hoàn thiện màn hình tạo nhân vật (Menu + Gương tại nhà), 3 bộ đồ lưu nhanh, Skinned Mesh Combine, đồng bộ ngoại hình co-op; kích hoạt đầy đủ 40 sự kiện 4 pha gắn app Lịch.
```

---

## ĐỢT 6 — MENU CHÍNH, OFFLINE, HOST ONLINE 1 NÚT & DEDICATED SERVER

```text
Triển khai trọn vẹn Phần 4.7:
1. Dựng `Splash.unity` → `MainMenu.unity` (nền 3D Cảng Meridian ngày/đêm, nhạc, UI Schedule I style) với đầy đủ: Chơi Offline, Chơi Online, Tiếp tục, Nhân vật, Cài đặt, Credits, Thoát.
2. **Offline:** Host cục bộ không mở mạng, quản lý nhiều thế giới lưu trữ, cài đặt Sinh tồn/Sandbox/Cốt truyện.
3. **Host Online 1 Nút:** Tích hợp Unity Gaming Services (Authentication → Relay Allocation → NGO/FishNet Host → Lobby + Heartbeat) + Tham gia bằng mã phòng / danh sách công khai + dự phòng IP:Port + kiểm tra phiên bản + đồng bộ người vào giữa chừng. Khóa cấu hình để trong `ServiceConfig` (không hardcode secret).
4. **Dedicated Server:** Build target headless Windows/Linux (`-batchmode -nographics -config server.json`), console admin & autosave nền.
5. Viết `Pipeline/tools/build_game.py` tự động build `Build/Windows/Game.exe`, `Build/Server/` và chạy smoke test.
```

---

## ĐỢT 7 — TỐI ƯU HÓA TOÀN BỘ & ĐẠT NGÂN SÁCH 60 FPS

```text
Thực hiện toàn bộ Phần 5 (Tối ưu hóa) và kiểm chứng bằng `PerfBudgetTest`:
1. Cấu hình SRP Batcher, GPU Instancing (HouseKit/Cây/Props), Static Batching, Occlusion Culling, LOD0–2 + Silhouette LOD, Baked Lighting cho 12 Interior Pockets, Object Pooling toàn diện, 3 tầng LOD NPC + tắt IK >20m, Jobs/Burst giao thông, Interest Management & phân tầng tick mạng, lưu tăng dần ở luồng nền, và bộ Cài đặt Đồ họa Low/Medium/High/Custom.
2. Viết `PerfBudgetTest` bay tự động qua 16 khu đông NPC + giao thông; chạy **Soak Test 8 giờ** giả lập 8 client co-op.
3. Xuất báo cáo `Pipeline/reports/perf_report.md` và tối ưu cho tới khi đạt 100% chỉ số `perf_budgets.json` (60 FPS mục tiêu GTX 1060, RAM không rò rỉ >5%).
```

---

## ĐỢT 8 — BỘ 32 CA KIỂM THỬ TỰ ĐỘNG (PASS 32/32) & BUILD BÀN GIAO CUỐI

```text
Viết và chạy toàn bộ 32 ca EditMode & PlayMode Automated Test trong `UnityProject/Assets/_Project/Tests/` qua Unity MCP/Batchmode. Tự động sửa mọi ca Fail tới khi đạt **32/32 PASS**, sau đó xuất bản build cuối cùng:

1.  **Asset, Rig & Door Integrity:** 0 Missing Script/Material, Humanoid Avatar hợp lệ, mọi `Door_Pivot`/`Peephole_Slide`/`Trunk_Pivot`/`Mixer_Blade_Pivot` xoay đúng trục, vượt cổng `art_gate_check.py`.
2.  **Contract & Supply Graph:** `validate_all.py` báo 0 lỗi, không vật phẩm vô nguồn, 100% key VI/EN.
3.  **Door-Knocking & Schedule:** Gõ cửa đúng giờ mở cửa + NPC ra sảnh Foyer; giờ đi làm không mở; `Window_Glow_Mesh` bật/tắt đúng lịch.
4.  **Special NPC Distinct UI:** Tương tác 22 Hero NPCs (8 nhóm) tải đúng `uiThemeId`, Portrait, màu sắc, SFX, không rơi về UI mặc định.
5.  **Production & Mixing Chain:** Đầu-cuối chuỗi *Verdis* (trồng → tỉa → sấy → ủ → trộn Mixing → đặt tên → đóng gói) tính đúng phẩm chất & giá.
6.  **Anti-Spam & DND:** 20 thông báo cùng `groupKey` trong 3s gộp thành 1; DND chặn Thường, vẫn bật Khẩn cấp.
7.  **Sóng & Burner Phone:** Vào Hầm/Cống mất sóng chặn SMS; vứt Burner chạy animation và cắt dấu vết.
8.  **Co-op Race Condition (Chống Dupe):** 2 client bấm chấp nhận hợp đồng / lấy cùng 1 ô Depo cùng tick → Server duyệt 1 người, 0 dupe.
9.  **Depo Quá hạn, Cháy & Rửa seri:** Trễ Depo Trả trừ Trust/mất hàng; máy `hot=true` tăng bằng chứng → sau mini-game Rửa seri hết báo động.
10. **Faction Diplomacy & Domino:** Tăng điểm Phe A tự giảm điểm Phe B đối địch theo ma trận.
11. **Worker 2-Tier LOD & Stress:** 40 nhân công cho 8 client chuyển mượt NavMesh ↔ Abstract Simulator tại ngưỡng `35m`.
12. **Event 4 Pha & Save/Load Toàn cục:** Bão 4 pha làm mất điện xưởng; Save/Load giữ nguyên 100% cây, đơn Depo, hợp đồng, xe, nhân công, quest.
13. **Đa dạng Nhà HouseKit v2:** Không 2 nhà liền kề trùng `(thân+màu+mái)`, `DoorUnit` tách rời hoàn toàn mặt nhà.
14. **Đa dạng NPC:** Trong bán kính `30m` không 2 NPC trùng quá `2/6` đặc điểm; lịch sáng ra khỏi nhà / tối về nhà hoạt động thật.
15. **Mini-game Sản xuất:** Không tự chạy khi bấm E; bắt buộc nạp đồ; máy chuyển đủ trạng thái & lỗi.
16. **Cây & Bình tưới:** Cây không lớn khi thiếu nước/sáng, héo khi khô/ngập; bình tưới cạn nước báo hết & phải nạp lại.
17. **Trần Tốc độ Đi bộ (V4.1):** Không ở trên xe tốc độ ngang **KHÔNG BAO GIỜ `> 6.5 m/s`** (kể cả hiệu ứng); cầm ván/scooter/chìa chưa lên xe vẫn Walk; xuống xe về Walk ngay.
18. **Hotbar 8 Ô:** Đúng 8 ô, không kho đồ lưới, stack chuẩn `sizeClass`, nhặt/thả/trao tay co-op không dupe.
19. **Tiền & Chuyển khoản:** HUD sạch/bẩn đúng, chuyển khoản co-op chính xác, server chặn gian lận.
20. **Tự dùng Sản phẩm:** Đủ 16 hiệu ứng, giới hạn 3 đồng thời, hết thời hạn Volume hồi về 0 không kẹt; quá liều đưa viện.
21. **Câu cá Stardew:** Quăng/chờ/giật `0.6s`/mini-game thanh dọc/hoàn hảo/rương, lọc cá đúng vùng-giờ-thời tiết.
22. **12 Interior Pockets:** Vào/ra Siêu thị, Tiệm đồ, Tiệm tóc, Nhà hàng, Chợ Đêm Cầu Vòm & Ngầm không xuyên sàn, đồng bộ co-op.
23. **Vào Chợ Đêm Ngầm (V4):** Chỉ mở bằng Giấy giới thiệu hoặc `Trust>=60 + Fame>=40`, sổ đen bị chặn, không còn mật khẩu.
24. **Menu & Host Online 1 Nút:** Offline chạy; Host tạo phòng nhận mã; Client vào bằng mã; sai phiên bản bị chặn.
25. **PerfBudget & Soak 8h:** Đạt ngân sách GTX 1060 / 60 FPS; soak 8h không leak RAM.
26. **Cốt truyện Chính 1 Tuần (M01..M40+) & 8 Kết thúc:** Chạy tuần tự toàn bộ 5 Act không kẹt cờ, đạt đủ 6 kết thúc chính + 2 kết thúc ẩn, Save/Load giữa quest chuẩn.
27. **Ghế Xe & Điều khiển (V4.1):** Hành khách không lái được; `PlayerController` tắt khi lái; tốc độ bằng đúng tốc độ xe không cộng dồn.
28. **Kho Xe Riêng (V4.1):** Mỗi ô 1 loại, đúng `sizeClass`, vật Cồng kềnh chỉ vào khoang hàng, Hộc găng chặn vật Lớn, co-op không dupe, Save/Load giữ nguyên, tịch thu xe mất cả đồ bên trong.
29. **7 Mini-game Giới ngầm & 4 Mini-game Phố:** Kiểm chứng đầu-cuối Street Haggle, Boss Poker-Face, Ledger Audit (kiểm toán), Lockpick/Safe, Hotwire/Serial Scrub, Bug Sweep (gỡ bọ), Courtroom Showdown, Poker/Dice co-op.
30. **Nhịp độ & Set-piece 7 Ngày:** Xác nhận mọi điểm nối Act, 12 quyết định lớn đổi nhánh đúng (ví dụ Kiko/Hùng/Mira/Vance/Làng Chài), không soft-lock.
31. **Endgame 1 Tháng+:** Kiểm chứng 8 Origin Arcs, 42 Faction Quests, 48 District Quests, 12 Regulars, 12 trang Sổ Cái, Dynamic Turf Control & Weekly Syndicate Ops sinh nhiệm vụ mới đúng chu kỳ.
32. **Build Smoke Test Cuối:** Chạy `build_game.py` → mở `Game.exe` & `DedicatedServer`, vào MainMenu → tạo nhân vật → vào Offline & Host Online 1 nút → thoát an toàn không crash.
```

---

# PHẦN 7. CHECKLIST NGHIỆM THU BẢN HOÀN CHỈNH (GOLDEN MASTER)

- [ ] Mở `Game.exe` vào **Màn hình chính 3D** có Offline / Online (Host 1 nút nhận mã) / Tiếp tục / Tạo nhân vật / Cài đặt / Dedicated Server.
- [ ] Đồ họa V2 sạch chất **Schedule I** (không còn khối hộp trơn, vượt cổng anti-boxy, có Vertex Color AO + Trim Sheet).
- [ ] **Thành phố Cảng Meridian 16 khu** hoàn chỉnh (địa hình, Sông Lam 3 cầu, biển, 2 đảo, 150+ street furniture, thùng rác lục được, 12 nội thất vào được, Chợ Đêm Cầu Vòm & Chợ Đêm Ngầm vào bằng Giới thiệu).
- [ ] **HouseKit v2** không trùng nhà, **`DoorUnit` rời** có Foyer + đèn cửa sổ + gõ cửa 4 kịch bản; **420+ NPC đa dạng** sáng đi làm tối về nhà.
- [ ] **22 Nhân vật Đặc biệt** (Chú Tám, Hùng Máy, Vance, Mira, 7 Boss phe...) có model độc bản + **8 bộ giao diện UI Theme riêng**.
- [ ] **Hotbar 8 ô** (không kho lưới) + Cầm nắm IK + HUD Tiền mặt/Tiền bẩn/Chuyển khoản.
- [ ] **Phương tiện 20+ (V4.1):** Chưa lên xe tốc độ `<= 6.5 m/s`; ngồi/đứng trên xe mới chạy; kho đồ riêng từng xe chia vùng & `sizeClass` hợp lý.
- [ ] **Đủ 22 Mini-game** (10 Sản xuất + 7 Giới ngầm/Pháp luật + Câu cá Stardew + 4 Phố/Quán rượu), bình tưới hết nước phải nạp, cây không tự lớn, tự dùng sản phẩm 16 hiệu ứng Volume.
- [ ] **Điện thoại 3D FPS + 25 App + Bản đồ thành phố thật + Thông báo 4 mức + Sự kiện 4 pha + SMS 2 Depo + Nhân công 2-Tier LOD.**
- [ ] **Cốt truyện chính đủ 1 tuần chơi (40–55 giờ)** đậm chất *Schedule I × Breaking Bad × Peaky Blinders* với 12 quyết định lớn & 8 kết thúc; **Cốt truyện phụ & Endgame đủ chơi dài hạn 1 tháng+ (120–200 giờ)**.
- [ ] **120+ Animation mượt**, đạt **60 FPS trên cấu hình mục tiêu**, Soak test 8 giờ ổn định và **32/32 Automated Tests PASS**.