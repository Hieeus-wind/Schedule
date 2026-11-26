#!/usr/bin/env python3
"""
V5 Phase 1 & Phase 2 Data Contract, Supply Graph, Story Graph & Asset Validator for Vide_coding.
Stdlib-only (Python 3.12+). Zero external dependencies.

Usage:
    python Pipeline/tools/validate_all.py
    python Pipeline/tools/validate_all.py --check-files
    python Pipeline/tools/validate_all.py --root D:/3D/Vide_coding
"""

from __future__ import annotations

import argparse
import csv
import json
import sys
from collections import deque
from pathlib import Path
from typing import Any


REQUIRED_DIRS = [
    ".agent",
    "Contract",
    "Pipeline/blender",
    "Pipeline/icons",
    "Pipeline/audio",
    "Pipeline/tools",
    "Pipeline/previews",
    "Assets/_Project/Data",
    "Assets/_Project/Data/story",
    "Assets/_Project/Data/story/dialogues",
    "Assets/_Project/Art/Materials",
    "Assets/_Project/Art/Models/Props",
    "Assets/_Project/Art/Models/Depots",
    "Assets/_Project/Art/Models/Machines",
    "Assets/_Project/Art/Models/Buildings",
    "Assets/_Project/Art/Models/Characters",
    "Assets/_Project/Art/Animations",
    "Assets/_Project/Art/Icons",
    "Assets/_Project/Audio",
    "Assets/_Project/Prefabs",
    "Assets/_Project/Scenes",
    "Assets/_Project/Scripts",
]

REQUIRED_JSON_FILES: dict[str, str] = {
    # Core & Localization (@v5-validator)
    "apps.json": "v5-validator",
    "notifications.json": "v5-validator",
    "unlocks.json": "v5-validator",
    "loot_tables.json": "v5-validator",
    "message_templates.json": "v5-validator",
    "localization_vi.json": "v5-validator",
    "localization_en.json": "v5-validator",
    # World, City & System Config (@v5-world)
    "districts.json": "v5-world",
    "buildings.json": "v5-world",
    "prop_rules.json": "v5-world",
    "interiors.json": "v5-world",
    "shops_interiors.json": "v5-world",
    "access_rules.json": "v5-world",
    "events.json": "v5-world",
    "depots.json": "v5-world",
    "orders.json": "v5-world",
    "perf_budgets.json": "v5-world",
    "menu_online_config.json": "v5-world",
    "npc_houses_schedules.json": "v5-world",
    # Economy, Vehicles, Minigames, Life & NPCs (@v5-gameplay)
    "items.json": "v5-gameplay",
    "recipes.json": "v5-gameplay",
    "mix_rules.json": "v5-gameplay",
    "machines.json": "v5-gameplay",
    "machine_states.json": "v5-gameplay",
    "minigames.json": "v5-gameplay",
    "shops_suppliers.json": "v5-gameplay",
    "blackmarket.json": "v5-gameplay",
    "blackmarket_machines.json": "v5-gameplay",
    "vehicles.json": "v5-gameplay",
    "effects_use.json": "v5-gameplay",
    "fish.json": "v5-gameplay",
    "foods.json": "v5-gameplay",
    "restaurants.json": "v5-gameplay",
    "clothing.json": "v5-gameplay",
    "hairstyles.json": "v5-gameplay",
    "npc_archetypes.json": "v5-gameplay",
    "routines.json": "v5-gameplay",
    "factions.json": "v5-gameplay",
    "faction_trade.json": "v5-gameplay",
    "special_npcs.json": "v5-gameplay",
    "workers.json": "v5-gameplay",
    "hiring_channels.json": "v5-gameplay",
    # Story Bible (@v5-story)
    "story/acts.json": "v5-story",
    "story/quests_main.json": "v5-story",
    "story/endings.json": "v5-story",
    "story/quests_origins.json": "v5-story",
    "story/quests_factions.json": "v5-story",
    "story/quests_districts.json": "v5-story",
    "story/quests_regulars.json": "v5-story",
    "story/ledger_pages.json": "v5-story",
    "story/endgame_weekly.json": "v5-story",
}

REQUIRED_PRIORITIES = {"emergency", "high", "normal", "low"}
REQUIRED_EVENT_PHASES = ("warning", "start", "updates", "end")

REQUIRED_V5_UI_THEMES = {
    "theme_dark_terminal",
    "theme_velvet_gold",
    "theme_desert_freight",
    "theme_graffiti_grunge",
    "theme_corporate_audit",
    "theme_maritime_manifest",
    "theme_police_dossier",
    "theme_cinematic_story",
}

LEGACY_TO_V5_UI_THEMES = {
    "dark_underground_terminal": "theme_dark_terminal",
    "velvet_gold_ledger": "theme_velvet_gold",
    "desert_stencil_freight": "theme_desert_freight",
    "graffiti_grunge": "theme_graffiti_grunge",
    "clean_corporate_audit": "theme_corporate_audit",
    "maritime_manifest": "theme_maritime_manifest",
    "confidential_police_dossier": "theme_police_dossier",
    "cinematic_story_dialogue": "theme_cinematic_story",
}

ASSET_REF_FIELDS = {
    "modelId",
    "buildingModelId",
    "hqBuildingModelId",
    "doorModelId",
    "vehicleModelId",
    "iconId",
    "portraitIconId",
    "crestIconId",
    "animId",
    "idleAnimId",
    "sfxId",
}

NON_LOCALIZATION_KEY_FIELDS = {
    "groupKey",
    "dedupeKey",
    "sortKey",
    "cacheKey",
    "apiKey",
    "flagKey",
    "saveKey",
    "hotKey",
    "hotkey",
    "primaryKey",
    "foreignKey",
    "configKey",
    "prefabKey",
    "sceneKey",
    "statKey",
    "metricKey",
    "inputKey",
    "bindingKey",
    "key",
}


class ValidationReport:
    def __init__(self) -> None:
        self.errors: list[tuple[str, str]] = []
        self.warnings: list[tuple[str, str]] = []
        self.stats: dict[str, Any] = {}

    def error(self, owner: str, message: str) -> None:
        self.errors.append((owner, message))

    def warn(self, owner: str, message: str) -> None:
        self.warnings.append((owner, message))

    def print_summary(self) -> None:
        print("=" * 76)
        print("VIDE_CODING V5 PHASE 1 / PHASE 2 VALIDATION REPORT")
        print("=" * 76)
        if self.stats:
            print("\n--- Metrics ---")
            for k, v in self.stats.items():
                print(f"  {k}: {v}")

        if self.warnings:
            print(f"\n--- Warnings ({len(self.warnings)}) ---")
            for owner, msg in self.warnings:
                print(f"  [WARN][@{owner}] {msg}")

        if self.errors:
            print(f"\n--- Errors ({len(self.errors)}) ---")
            for owner, msg in self.errors:
                print(f"  [ERR ][@{owner}] {msg}")

        print("\n" + "=" * 76)
        status = "PASS" if (not self.errors and not self.warnings) else "FAIL"
        print(
            f"RESULT: {status} | Errors: {len(self.errors)} | Warnings: {len(self.warnings)}"
        )
        print("=" * 76)


def extract_list(data: Any, candidate_keys: tuple[str, ...]) -> list[Any] | None:
    if isinstance(data, list):
        return data
    if isinstance(data, dict):
        for k in candidate_keys:
            val = data.get(k)
            if isinstance(val, list):
                return val
    return None


def get_id(obj: Any, keys: tuple[str, ...] = ("id", "Id")) -> str | None:
    if isinstance(obj, dict):
        for k in keys:
            v = obj.get(k)
            if isinstance(v, str) and v.strip():
                return v.strip()
    return None


def collect_unique_ids(
    items: list[Any],
    id_keys: tuple[str, ...],
    label: str,
    owner: str,
    report: ValidationReport,
) -> set[str]:
    seen: set[str] = set()
    for idx, entry in enumerate(items):
        eid = get_id(entry, id_keys)
        if not eid:
            report.error(owner, f"{label}[{idx}] missing non-empty ID ({id_keys})")
            continue
        if eid in seen:
            report.error(owner, f"{label} has duplicate ID '{eid}'")
        seen.add(eid)
    return seen


def load_json_files(data_dir: Path, report: ValidationReport) -> dict[str, Any]:
    loaded: dict[str, Any] = {}
    for rel_path, owner in REQUIRED_JSON_FILES.items():
        fpath = data_dir / rel_path
        if not fpath.is_file():
            report.error(owner, f"Missing required JSON file: Assets/_Project/Data/{rel_path}")
            continue
        try:
            with fpath.open("r", encoding="utf-8") as f:
                loaded[rel_path] = json.load(f)
        except json.JSONDecodeError as exc:
            report.error(owner, f"Invalid JSON in {rel_path}: {exc}")
        except OSError as exc:
            report.error(owner, f"Could not read {rel_path}: {exc}")

    # Also load all story/dialogues/*.json and any extra *.json under Data/
    if data_dir.is_dir():
        for fpath in sorted(data_dir.rglob("*.json")):
            rel = fpath.relative_to(data_dir).as_posix()
            if rel in loaded:
                continue
            owner = "v5-story" if rel.startswith("story/") else "v5-validator"
            try:
                with fpath.open("r", encoding="utf-8") as f:
                    loaded[rel] = json.load(f)
            except json.JSONDecodeError as exc:
                report.error(owner, f"Invalid JSON in {rel}: {exc}")
            except OSError as exc:
                report.error(owner, f"Could not read {rel}: {exc}")

    report.stats["json_files_loaded"] = len(loaded)
    return loaded


def validate_directories_and_rules(root: Path, report: ValidationReport) -> None:
    for rel in REQUIRED_DIRS:
        p = root / rel
        if not p.is_dir():
            report.error("v5-validator", f"Missing required directory: {rel}")

    rules_path = root / ".agent" / "rules.md"
    if not rules_path.is_file():
        report.error("v5-validator", "Missing required file: .agent/rules.md")
    else:
        text = rules_path.read_text(encoding="utf-8", errors="ignore")
        size = len(text.encode("utf-8"))
        report.stats["rules.md_bytes"] = size
        if size < 2000:
            report.error(
                "v5-validator",
                f".agent/rules.md is too small ({size} bytes); expected full V5 Constitution",
            )
        for token in ("0.82", "0.60", "trim_urban_v2.png", "DoorUnit", "6.5", "HouseKit v2"):
            if token not in text:
                report.error(
                    "v5-validator",
                    f".agent/rules.md missing mandatory V5 Constitution token '{token}'",
                )


def load_asset_requests(
    root: Path, report: ValidationReport, check_files: bool
) -> set[str]:
    csv_path = root / "Contract" / "AssetRequests.csv"
    asset_ids: set[str] = set()
    if not csv_path.is_file():
        report.error("v5-validator", "Missing required file: Contract/AssetRequests.csv")
        return asset_ids

    anim_count = 0
    sfx_count = 0
    row_count = 0
    ready_count = 0
    pending_count = 0
    missing_files = 0

    try:
        with csv_path.open("r", encoding="utf-8-sig", newline="") as f:
            reader = csv.DictReader(f)
            if not reader.fieldnames:
                report.error("v5-validator", "Contract/AssetRequests.csv has no header row")
                return asset_ids

            field_map = {fn.strip().lower(): fn for fn in reader.fieldnames if fn}
            id_col = field_map.get("assetid") or field_map.get("asset_id") or field_map.get("id")
            type_col = (
                field_map.get("type")
                or field_map.get("assettype")
                or field_map.get("asset_type")
                or field_map.get("category")
            )
            path_col = (
                field_map.get("outputpath")
                or field_map.get("output_path")
                or field_map.get("filepath")
                or field_map.get("path")
            )
            status_col = field_map.get("status")

            if not id_col:
                report.error(
                    "v5-validator",
                    f"Contract/AssetRequests.csv missing asset ID column (found: {reader.fieldnames})",
                )
                return asset_ids

            for row_idx, row in enumerate(reader, start=2):
                row_count += 1
                aid = (row.get(id_col) or "").strip()
                if not aid:
                    report.error("v5-validator", f"AssetRequests.csv row {row_idx} has empty asset ID")
                    continue
                if aid in asset_ids:
                    report.error("v5-validator", f"AssetRequests.csv row {row_idx} duplicate asset ID '{aid}'")
                asset_ids.add(aid)

                atype = (row.get(type_col) or "").strip().lower() if type_col else ""
                apath = (row.get(path_col) or "").strip() if path_col else ""
                astatus = (row.get(status_col) or "").strip().lower() if status_col else ""
                if astatus == "ready":
                    ready_count += 1
                elif astatus == "pending":
                    pending_count += 1

                aid_lower = aid.lower()
                apath_lower = apath.lower()

                if "anim" in atype or "/animations/" in apath_lower or "\\animations\\" in apath_lower:
                    anim_count += 1

                if (
                    "sfx" in atype
                    or "audio" in atype
                    or "sound" in atype
                    or aid_lower.startswith("sfx_")
                    or "/audio/" in apath_lower
                    or "\\audio\\" in apath_lower
                    or apath_lower.endswith((".wav", ".ogg", ".mp3"))
                ):
                    sfx_count += 1

                if check_files:
                    if not apath:
                        report.error(
                            "v5-validator",
                            f"AssetRequests.csv row {row_idx} ('{aid}') has empty file path (--check-files)",
                        )
                        missing_files += 1
                    else:
                        disk_path = Path(apath)
                        if not disk_path.is_absolute():
                            disk_path = root / apath
                        if not disk_path.is_file():
                            report.error(
                                "v5-validator",
                                f"[--check-files] Missing asset file for '{aid}': {apath}",
                            )
                            missing_files += 1
                        elif disk_path.stat().st_size <= 0:
                            report.error(
                                "v5-validator",
                                f"[--check-files] Empty (0 bytes) asset file for '{aid}': {apath}",
                            )
                            missing_files += 1
    except Exception as exc:
        report.error("v5-validator", f"Failed to parse Contract/AssetRequests.csv: {exc}")
        return asset_ids

    report.stats["asset_requests_total"] = row_count
    report.stats["asset_requests_ready"] = ready_count
    report.stats["asset_requests_pending"] = pending_count
    report.stats["asset_requests_animations"] = anim_count
    report.stats["asset_requests_sfx"] = sfx_count
    if check_files:
        report.stats["asset_files_missing_or_empty"] = missing_files

    if anim_count < 120:
        report.error(
            "v5-validator",
            f"Contract/AssetRequests.csv has {anim_count} animations; V5 requires >= 120",
        )
    if sfx_count < 80:
        report.error(
            "v5-validator",
            f"Contract/AssetRequests.csv has {sfx_count} SFX/audio; V5 requires >= 80",
        )

    return asset_ids


def validate_core_phone_and_events(
    data: dict[str, Any], asset_ids: set[str], report: ValidationReport
) -> set[str]:
    # --- notifications.json ---
    notif_template_ids: set[str] = set()
    notif_data = data.get("notifications.json")
    if notif_data is not None:
        channels = extract_list(notif_data, ("channels", "notificationChannels"))
        if channels is None:
            report.error("v5-validator", "notifications.json missing 'channels' list")
        else:
            ch_ids = collect_unique_ids(
                channels, ("id", "channelId"), "notifications.channels", "v5-validator", report
            )
            report.stats["notification_channels"] = len(ch_ids)
            if len(ch_ids) != 12:
                report.error(
                    "v5-validator",
                    f"notifications.json must have 12 channels, found {len(ch_ids)}",
                )

        found_priorities: set[str] = set()
        if isinstance(notif_data, dict):
            prios = notif_data.get("priorities") or notif_data.get("priorityLevels")
            if isinstance(prios, dict):
                found_priorities = {k.strip().lower() for k in prios.keys()}
            elif isinstance(prios, list):
                for p in prios:
                    if isinstance(p, str):
                        found_priorities.add(p.strip().lower())
                    elif isinstance(p, dict):
                        pid = get_id(p, ("id", "level", "name", "priority"))
                        if pid:
                            found_priorities.add(pid.lower())
            if not found_priorities and channels:
                for ch in channels:
                    if isinstance(ch, dict):
                        pr = ch.get("defaultPriority") or ch.get("priority")
                        if isinstance(pr, str):
                            found_priorities.add(pr.strip().lower())

        missing_prios = REQUIRED_PRIORITIES - found_priorities
        if missing_prios:
            report.error(
                "v5-validator",
                f"notifications.json missing priority levels: {sorted(missing_prios)}",
            )

        templates = extract_list(
            notif_data, ("templates", "notificationTemplates", "unlockTemplates")
        )
        if isinstance(notif_data, dict) and isinstance(notif_data.get("templates"), dict):
            notif_template_ids.update(notif_data["templates"].keys())
        elif templates is not None:
            notif_template_ids.update(
                collect_unique_ids(
                    templates, ("id", "templateId"), "notifications.templates", "v5-validator", report
                )
            )
        if isinstance(notif_data, dict):
            extra_t = notif_data.get("unlockCardTemplates")
            if isinstance(extra_t, list):
                notif_template_ids.update(
                    collect_unique_ids(
                        extra_t,
                        ("id", "templateId"),
                        "notifications.unlockCardTemplates",
                        "v5-validator",
                        report,
                    )
                )
            elif isinstance(extra_t, dict):
                notif_template_ids.update(extra_t.keys())
        report.stats["notification_templates"] = len(notif_template_ids)

    # --- unlocks.json ---
    unlock_ids: set[str] = set()
    unlocks_data = data.get("unlocks.json")
    if unlocks_data is not None:
        unlocks = extract_list(unlocks_data, ("unlocks", "entries", "items"))
        if unlocks is None:
            report.error("v5-validator", "unlocks.json must contain an 'unlocks' list")
        else:
            unlock_ids = collect_unique_ids(
                unlocks, ("id", "unlockId"), "unlocks", "v5-validator", report
            )
            report.stats["unlocks"] = len(unlock_ids)
            for idx, u in enumerate(unlocks):
                if not isinstance(u, dict):
                    continue
                uid = get_id(u, ("id", "unlockId")) or f"#{idx}"
                ntid = u.get("notificationTemplateId")
                if not isinstance(ntid, str) or not ntid.strip():
                    report.error("v5-validator", f"unlocks.json '{uid}' missing 'notificationTemplateId'")
                elif notif_template_ids and ntid not in notif_template_ids:
                    report.error(
                        "v5-validator",
                        f"unlocks.json '{uid}' references unknown notificationTemplateId '{ntid}'",
                    )

    # --- apps.json ---
    apps_data = data.get("apps.json")
    if apps_data is not None:
        apps = extract_list(apps_data, ("apps", "phoneApps"))
        if apps is None:
            report.error("v5-validator", "apps.json must contain an 'apps' list")
        else:
            app_ids = collect_unique_ids(apps, ("id", "appId"), "apps", "v5-validator", report)
            report.stats["apps"] = len(app_ids)
            if len(apps) != 25:
                report.error("v5-validator", f"apps.json must have exactly 25 apps, found {len(apps)}")
            for idx, app in enumerate(apps):
                if not isinstance(app, dict):
                    continue
                aid = get_id(app, ("id", "appId")) or f"#{idx}"
                icon_id = app.get("iconId")
                if not isinstance(icon_id, str) or not icon_id.strip():
                    report.error("v5-validator", f"apps.json '{aid}' missing 'iconId'")
                elif asset_ids and icon_id not in asset_ids:
                    report.error(
                        "v5-validator",
                        f"apps.json '{aid}' iconId '{icon_id}' not found in AssetRequests.csv",
                    )
                unlock_id = app.get("unlockId")
                if not isinstance(unlock_id, str) or not unlock_id.strip():
                    report.error("v5-validator", f"apps.json '{aid}' missing 'unlockId'")
                elif unlock_ids and unlock_id not in unlock_ids:
                    report.error(
                        "v5-validator",
                        f"apps.json '{aid}' unlockId '{unlock_id}' not found in unlocks.json",
                    )

    # --- events.json (V5: 40+ 4-phase events, evt_storm_blackout) ---
    events_data = data.get("events.json")
    if events_data is not None:
        events = extract_list(events_data, ("events", "worldEvents"))
        if events is None:
            report.error("v5-world", "events.json must contain an 'events' list")
        else:
            ev_ids = collect_unique_ids(events, ("id", "eventId"), "events", "v5-world", report)
            report.stats["events"] = len(ev_ids)
            if len(events) < 40:
                report.error("v5-world", f"events.json must have >= 40 V5 events, found {len(events)}")
            if "evt_storm_blackout" not in ev_ids:
                report.error("v5-world", "events.json missing required 'evt_storm_blackout' event")
            for idx, ev in enumerate(events):
                if not isinstance(ev, dict):
                    continue
                eid = get_id(ev, ("id", "eventId")) or f"#{idx}"
                phases_obj = ev.get("phases") if isinstance(ev.get("phases"), dict) else ev
                missing_phases = [
                    p for p in REQUIRED_EVENT_PHASES if p not in phases_obj or phases_obj[p] is None
                ]
                if missing_phases:
                    report.error(
                        "v5-world",
                        f"events.json '{eid}' missing required phase(s): {missing_phases}",
                    )

    return unlock_ids


def validate_v5_world_city_and_config(
    data: dict[str, Any], report: ValidationReport
) -> set[str]:
    # --- districts.json (16 Meridian districts) ---
    district_ids: set[str] = set()
    d_data = data.get("districts.json")
    if d_data is not None:
        districts = extract_list(d_data, ("districts", "regions", "zones"))
        if districts is None:
            report.error("v5-world", "districts.json missing 'districts' list")
        else:
            district_ids = collect_unique_ids(
                districts, ("id", "districtId"), "districts", "v5-world", report
            )
            report.stats["districts"] = len(district_ids)
            if len(district_ids) != 16:
                report.error(
                    "v5-world",
                    f"districts.json must have exactly 16 Meridian districts, found {len(district_ids)}",
                )

    # --- buildings.json (HouseKit v2) ---
    b_data = data.get("buildings.json")
    if b_data is not None and isinstance(b_data, dict):
        hk = b_data.get("houseKitV2") if isinstance(b_data.get("houseKitV2"), dict) else b_data
        door_units = extract_list(hk, ("doorUnits", "doors", "doorPrefabs")) or extract_list(
            b_data, ("doorUnits", "doors", "doorPrefabs")
        )
        roofs = extract_list(hk, ("roofStyles", "roofs")) or extract_list(b_data, ("roofStyles", "roofs"))
        wall_colors = extract_list(hk, ("wallColors", "wallPalettes")) or extract_list(
            b_data, ("wallColors", "wallPalettes")
        )
        trim_colors = extract_list(hk, ("trimColors", "trimPalettes")) or extract_list(
            b_data, ("trimColors", "trimPalettes")
        )
        bodies = extract_list(hk, ("buildingBodies", "bodies", "bodyTemplates", "districtBodies")) or extract_list(
            b_data, ("buildingBodies", "bodies", "bodyTemplates", "districtBodies")
        )
        if bodies is None and isinstance(hk.get("bodiesByDistrict"), dict):
            bodies = []
            for blist in hk["bodiesByDistrict"].values():
                if isinstance(blist, list):
                    bodies.extend(blist)
        report.stats["housekit_door_units"] = len(door_units) if door_units else 0
        report.stats["housekit_roofs"] = len(roofs) if roofs else 0
        report.stats["housekit_bodies"] = len(bodies) if bodies else 0
        if not door_units or len(door_units) < 10:
            report.error(
                "v5-world",
                f"buildings.json HouseKit v2 requires >= 10 DoorUnits, found {len(door_units) if door_units else 0}",
            )
        if not roofs or len(roofs) < 6:
            report.error(
                "v5-world",
                f"buildings.json HouseKit v2 requires >= 6 roof styles, found {len(roofs) if roofs else 0}",
            )
        if not wall_colors or len(wall_colors) < 8:
            report.error(
                "v5-world",
                f"buildings.json HouseKit v2 requires >= 8 wall colors, found {len(wall_colors) if wall_colors else 0}",
            )
        if not trim_colors or len(trim_colors) < 6:
            report.error(
                "v5-world",
                f"buildings.json HouseKit v2 requires >= 6 trim colors, found {len(trim_colors) if trim_colors else 0}",
            )
        if not bodies or len(bodies) < 12:
            report.error(
                "v5-world",
                f"buildings.json HouseKit v2 requires >= 12 building bodies, found {len(bodies) if bodies else 0}",
            )

    # --- prop_rules.json (150+ street furniture + 4 lootable trash bins) ---
    pr_data = data.get("prop_rules.json")
    if pr_data is not None:
        props = extract_list(pr_data, ("props", "streetFurniture", "furniture", "propTypes"))
        if props is None:
            report.error("v5-world", "prop_rules.json missing 'props'/'streetFurniture' list")
        else:
            p_ids = collect_unique_ids(props, ("id", "propId"), "prop_rules", "v5-world", report)
            report.stats["street_furniture_props"] = len(p_ids)
            if len(p_ids) < 150:
                report.error(
                    "v5-world",
                    f"prop_rules.json requires >= 150 street furniture types, found {len(p_ids)}",
                )
            loot_bins = [
                p
                for p in props
                if isinstance(p, dict)
                and (
                    p.get("isLootableTrashBin") is True
                    or p.get("lootable") is True
                    or "trash" in str(p.get("category", "")).lower()
                    or "bin" in str(p.get("category", "")).lower()
                    or "dumpster" in str(p.get("id", "")).lower()
                )
            ]
            if isinstance(pr_data, dict) and isinstance(pr_data.get("lootableTrashBins"), list):
                loot_bin_count = len(pr_data["lootableTrashBins"])
            else:
                loot_bin_count = len(loot_bins)
            report.stats["lootable_trash_bins"] = loot_bin_count
            if loot_bin_count < 4:
                report.error(
                    "v5-world",
                    f"prop_rules.json requires >= 4 interactive lootable trash bin types, found {loot_bin_count}",
                )

    # --- interiors.json & shops_interiors.json (12 Interior Pockets + 2 Night Markets) ---
    int_data = data.get("interiors.json")
    if int_data is not None:
        pockets = extract_list(int_data, ("interiors", "interiorPockets", "templates", "pockets"))
        if pockets is None:
            report.error("v5-world", "interiors.json missing 'interiors'/'interiorPockets' list")
        else:
            p_ids = collect_unique_ids(pockets, ("id", "interiorId", "templateId"), "interiors", "v5-world", report)
            report.stats["interior_pockets"] = len(p_ids)
            if len(p_ids) < 12:
                report.error(
                    "v5-world",
                    f"interiors.json requires >= 12 Interior Pocket templates, found {len(p_ids)}",
                )

    # --- access_rules.json (CRITICAL: usesPassword == false!) ---
    ar_data = data.get("access_rules.json")
    if ar_data is not None:
        found_uses_password = False

        def walk_access(node: Any, path: str) -> None:
            nonlocal found_uses_password
            if isinstance(node, dict):
                for k, v in node.items():
                    if k == "usesPassword":
                        found_uses_password = True
                        if v is not False:
                            report.error(
                                "v5-world",
                                f"access_rules.json {path}.usesPassword MUST be false (V4/V5 prohibits passwords), found {v!r}",
                            )
                    elif k in ("password", "secretPassword", "doorPassword") and v:
                        report.error(
                            "v5-world",
                            f"access_rules.json {path}.{k} contains a password ({v!r}); V4/V5 prohibits passwords!",
                        )
                    else:
                        walk_access(v, f"{path}.{k}")
            elif isinstance(node, list):
                for i, elem in enumerate(node):
                    walk_access(elem, f"{path}[{i}]")

        walk_access(ar_data, "access_rules")
        if not found_uses_password:
            report.error(
                "v5-world",
                "access_rules.json must explicitly declare 'usesPassword': false",
            )

    # --- perf_budgets.json ---
    pb_data = data.get("perf_budgets.json")
    if pb_data is not None and isinstance(pb_data, dict):
        txt = json.dumps(pb_data)
        if "60" not in txt:
            report.error("v5-world", "perf_budgets.json missing 60 FPS target budget")

    # --- menu_online_config.json ---
    mo_data = data.get("menu_online_config.json")
    if mo_data is not None and isinstance(mo_data, dict):
        txt = json.dumps(mo_data).lower()
        for kw in ("offline", "relay", "lobby", "dedicated"):
            if kw not in txt:
                report.error(
                    "v5-world",
                    f"menu_online_config.json missing required '{kw}' configuration",
                )

    # --- depots.json (48+ depots across 16 districts, 8 depot types) & orders.json ---
    depot_ids: set[str] = set()
    depots_data = data.get("depots.json")
    if depots_data is not None:
        depots = extract_list(depots_data, ("depots", "points"))
        if depots is None:
            report.error("v5-world", "depots.json missing 'depots' list")
        else:
            depot_ids = collect_unique_ids(depots, ("id", "depotId"), "depots", "v5-world", report)
            depot_districts = {
                d.get("districtId")
                for d in depots
                if isinstance(d, dict) and isinstance(d.get("districtId"), str) and d.get("districtId").strip()
            }
            depot_types = {
                d.get("depotType") or d.get("type")
                for d in depots
                if isinstance(d, dict) and isinstance(d.get("depotType") or d.get("type"), str)
            }
            report.stats["depots"] = len(depot_ids)
            report.stats["depot_districts"] = len(depot_districts)
            report.stats["depot_types"] = len(depot_types)
            if len(depot_ids) < 48:
                report.error("v5-world", f"depots.json requires >= 48 depots for V5, found {len(depot_ids)}")
            if len(depot_districts) < 16:
                report.error(
                    "v5-world",
                    f"depots.json must cover all 16 districts, found {len(depot_districts)}",
                )
            if len(depot_types) < 8:
                report.error(
                    "v5-world",
                    f"depots.json must cover all 8 depot types, found {len(depot_types)}",
                )

    orders_data = data.get("orders.json")
    if orders_data is not None:
        depot_ref_count = 0

        def walk_orders(node: Any, path: str) -> None:
            nonlocal depot_ref_count
            if isinstance(node, dict):
                for k, v in node.items():
                    kl = k.lower()
                    if kl in ("paydepotid", "dropdepotid", "depotid", "defaultdepotid"):
                        if isinstance(v, str) and v.strip():
                            depot_ref_count += 1
                            if depot_ids and v not in depot_ids:
                                report.error(
                                    "v5-world",
                                    f"orders.json {path}.{k} references unknown depot '{v}'",
                                )
                    elif kl in ("depotids", "paydepotids", "dropdepotids", "alloweddepots", "preferreddepots"):
                        if isinstance(v, list):
                            for elem in v:
                                if isinstance(elem, str) and elem.strip():
                                    depot_ref_count += 1
                                    if depot_ids and elem not in depot_ids:
                                        report.error(
                                            "v5-world",
                                            f"orders.json {path}.{k} references unknown depot '{elem}'",
                                        )
                    else:
                        walk_orders(v, f"{path}.{k}")
            elif isinstance(node, list):
                for i, elem in enumerate(node):
                    walk_orders(elem, f"{path}[{i}]")

        walk_orders(orders_data, "orders")
        report.stats["order_depot_refs"] = depot_ref_count
        if depot_ref_count == 0:
            report.error("v5-world", "orders.json contains 0 depot references")

    return district_ids


def extract_item_id_from_ref(entry: Any) -> str | None:
    if isinstance(entry, str) and entry.strip():
        return entry.strip()
    if isinstance(entry, dict):
        for k in ("itemId", "id", "item"):
            v = entry.get(k)
            if isinstance(v, str) and v.strip():
                return v.strip()
    return None


def validate_economy_gameplay_and_npcs(
    data: dict[str, Any],
    unlock_ids: set[str],
    asset_ids: set[str],
    report: ValidationReport,
) -> tuple[set[str], set[str], set[str], set[str]]:
    # --- items.json ---
    item_ids: set[str] = set()
    chains_in_items: set[str] = set()
    valid_size_classes = {"tiny", "small", "medium", "large", "bulky"}
    items_data = data.get("items.json")
    if items_data is not None:
        items = extract_list(items_data, ("items", "catalog"))
        if items is None:
            report.error("v5-gameplay", "items.json must contain an 'items' list")
        else:
            item_ids = collect_unique_ids(items, ("id", "itemId"), "items", "v5-gameplay", report)
            report.stats["items"] = len(item_ids)
            missing_v5_fields = 0
            for item in items:
                if not isinstance(item, dict):
                    continue
                iid = get_id(item, ("id", "itemId")) or "?"
                sc = item.get("sizeClass")
                if not isinstance(sc, str) or sc.lower() not in valid_size_classes:
                    missing_v5_fields += 1
                    if missing_v5_fields <= 10:
                        report.error(
                            "v5-gameplay",
                            f"items.json '{iid}' missing/invalid V5 'sizeClass' ({sc!r})",
                        )
                if item.get("slotCost") is None:
                    missing_v5_fields += 1
                    if missing_v5_fields <= 10:
                        report.error("v5-gameplay", f"items.json '{iid}' missing V5 'slotCost'")
                if not item.get("holdProfile"):
                    missing_v5_fields += 1
                    if missing_v5_fields <= 10:
                        report.error("v5-gameplay", f"items.json '{iid}' missing V5 'holdProfile'")

                cid = item.get("chainId")
                if isinstance(cid, str) and cid.strip() and cid.strip().lower() not in {
                    "none", "tool", "tools", "utility", "misc", "general",
                    "additive", "additives", "packaging", "supply", "supplies",
                    "fish", "food", "bait", "minigame", "antique", "quest", "life",
                }:
                    chains_in_items.add(cid.strip())
            if missing_v5_fields > 10:
                report.error(
                    "v5-gameplay",
                    f"items.json has {missing_v5_fields} total missing/invalid V5 fields (sizeClass/slotCost/holdProfile)",
                )

    # --- shops_suppliers.json ---
    shop_sold_items: set[str] = set()
    shops_data = data.get("shops_suppliers.json")
    if shops_data is not None:
        shops = extract_list(shops_data, ("shops", "legalShops"))
        suppliers = (
            extract_list(shops_data, ("suppliers", "wholesaleSuppliers"))
            if isinstance(shops_data, dict)
            else []
        )
        if shops is None:
            report.error("v5-gameplay", "shops_suppliers.json missing 'shops' list")
        else:
            collect_unique_ids(shops, ("shopId", "id"), "shops_suppliers.shops", "v5-gameplay", report)
            legal_shops = [
                s
                for s in shops
                if isinstance(s, dict)
                and str(s.get("type", s.get("shopType", "legal"))).lower()
                not in {"supplier", "underground_supplier", "industrial_supplier", "farmer_supplier"}
            ]
            report.stats["legal_shops"] = len(legal_shops)
            report.stats["suppliers"] = len(suppliers or [])
            if len(legal_shops) < 17:
                report.error("v5-gameplay", f"shops_suppliers.json requires >= 17 legal shops, found {len(legal_shops)}")
            for container in (shops, suppliers or []):
                for entry in container:
                    if not isinstance(entry, dict):
                        continue
                    inv = entry.get("inventory") or entry.get("items") or entry.get("stock") or []
                    if isinstance(inv, list):
                        for inv_item in inv:
                            iid = extract_item_id_from_ref(inv_item)
                            if iid:
                                shop_sold_items.add(iid)

    # --- loot_tables.json ---
    loot_droppable_items: set[str] = set()
    loot_data = data.get("loot_tables.json")
    if loot_data is not None:
        locations = extract_list(loot_data, ("locations", "lootTables", "tables", "locationTypes"))
        if locations is None and isinstance(loot_data, dict):
            locations = [
                {"id": k, **(v if isinstance(v, dict) else {"entries": v})}
                for k, v in loot_data.items()
                if not k.startswith("_") and k not in {"version", "schemaVersion"}
            ]
        if not locations:
            report.error("v5-validator", "loot_tables.json has no loot location types")
        else:
            loc_ids = collect_unique_ids(
                locations, ("id", "locationType", "locationId", "type"), "loot_tables", "v5-validator", report
            )
            report.stats["loot_location_types"] = len(loc_ids)
            if len(loc_ids) < 10:
                report.error("v5-validator", f"loot_tables.json requires >= 10 location types, found {len(loc_ids)}")
            for loc in locations:
                if not isinstance(loc, dict):
                    continue
                lid = get_id(loc, ("id", "locationType", "locationId", "type")) or "?"
                drops = (
                    loc.get("drops") or loc.get("entries") or loc.get("items")
                    or loc.get("loot") or loc.get("table") or []
                )
                if isinstance(drops, list):
                    for d in drops:
                        iid = extract_item_id_from_ref(d)
                        if iid:
                            loot_droppable_items.add(iid)
                            if item_ids and iid not in item_ids:
                                report.error(
                                    "v5-validator",
                                    f"loot_tables.json location '{lid}' references unknown itemId '{iid}'",
                                )

    # --- fish.json (40+ fish + 5 legendaries) ---
    fish_item_ids: set[str] = set()
    fish_data = data.get("fish.json")
    if fish_data is not None:
        fishes = extract_list(fish_data, ("fish", "species", "fishes"))
        if fishes is None:
            report.error("v5-gameplay", "fish.json missing 'fish'/'species' list")
        else:
            f_ids = collect_unique_ids(fishes, ("id", "fishId"), "fish", "v5-gameplay", report)
            legendaries = [
                f for f in fishes
                if isinstance(f, dict)
                and (f.get("isLegendary") is True or str(f.get("rarity", "")).lower() == "legendary")
            ]
            for f in fishes:
                if isinstance(f, dict):
                    iid = f.get("itemId") or f.get("id")
                    if isinstance(iid, str):
                        fish_item_ids.add(iid)
            report.stats["fish_species"] = len(f_ids)
            report.stats["fish_legendaries"] = len(legendaries)
            if len(f_ids) < 40:
                report.error("v5-gameplay", f"fish.json requires >= 40 fish species, found {len(f_ids)}")
            if len(legendaries) < 5:
                report.error("v5-gameplay", f"fish.json requires >= 5 Legendary fish, found {len(legendaries)}")

    # --- foods.json (36 foods) & restaurants.json (8 cuisines) ---
    food_item_ids: set[str] = set()
    foods_data = data.get("foods.json")
    if foods_data is not None:
        foods = extract_list(foods_data, ("foods", "dishes", "items"))
        if foods is None:
            report.error("v5-gameplay", "foods.json missing 'foods'/'dishes' list")
        else:
            fd_ids = collect_unique_ids(foods, ("id", "foodId", "dishId"), "foods", "v5-gameplay", report)
            for fd in foods:
                if isinstance(fd, dict):
                    iid = fd.get("itemId") or fd.get("id")
                    if isinstance(iid, str):
                        food_item_ids.add(iid)
            report.stats["foods"] = len(fd_ids)
            if len(fd_ids) < 36:
                report.error("v5-gameplay", f"foods.json requires >= 36 dishes, found {len(fd_ids)}")

    rest_data = data.get("restaurants.json")
    if rest_data is not None:
        cuisines = extract_list(rest_data, ("restaurants", "cuisines"))
        if cuisines is None:
            report.error("v5-gameplay", "restaurants.json missing 'restaurants'/'cuisines' list")
        else:
            c_ids = collect_unique_ids(cuisines, ("id", "cuisineId", "restaurantId"), "restaurants", "v5-gameplay", report)
            report.stats["cuisines"] = len(c_ids)
            if len(c_ids) < 8:
                report.error("v5-gameplay", f"restaurants.json requires >= 8 cuisines/restaurants, found {len(c_ids)}")

    # --- recipes.json, mix_rules.json & Supply Graph ---
    recipe_produced_items: set[str] = set()
    recipe_edges: list[tuple[str, list[str], list[str]]] = []
    chains_in_recipes: set[str] = set()
    recipes_data = data.get("recipes.json")
    if recipes_data is not None:
        recipes = extract_list(recipes_data, ("recipes", "formulas"))
        if recipes is None:
            report.error("v5-gameplay", "recipes.json must contain a 'recipes' list")
        else:
            rec_ids = collect_unique_ids(recipes, ("id", "recipeId"), "recipes", "v5-gameplay", report)
            report.stats["recipes"] = len(rec_ids)

            mixing_rules = None
            if isinstance(recipes_data, dict):
                mixing_rules = (
                    recipes_data.get("mixingRules")
                    or recipes_data.get("mixingStationRules")
                    or recipes_data.get("mixing_rules")
                )
            if not mixing_rules and data.get("mix_rules.json") is not None:
                mr_doc = data["mix_rules.json"]
                mixing_rules = extract_list(mr_doc, ("rules", "mixingRules", "mixRules", "combinations"))
            if not mixing_rules:
                report.error("v5-gameplay", "Missing non-empty mixing rules in recipes.json / mix_rules.json")
            else:
                report.stats["mixing_rules"] = len(mixing_rules)

            for r in recipes:
                if not isinstance(r, dict):
                    continue
                rid = get_id(r, ("id", "recipeId")) or "?"
                cid = r.get("chainId")
                if isinstance(cid, str) and cid.strip():
                    chains_in_recipes.add(cid.strip())

                raw_in = r.get("inputs") or r.get("ingredients") or []
                raw_out = r.get("outputs") or r.get("results") or []
                if isinstance(r.get("output"), (str, dict)):
                    raw_out = [r["output"]]

                in_ids = [iid for x in (raw_in if isinstance(raw_in, list) else []) if (iid := extract_item_id_from_ref(x))]
                out_ids = [iid for x in (raw_out if isinstance(raw_out, list) else []) if (iid := extract_item_id_from_ref(x))]
                recipe_produced_items.update(out_ids)
                recipe_edges.append((rid, in_ids, out_ids))

            all_chains = chains_in_recipes | chains_in_items
            report.stats["production_chains"] = len(all_chains)
            if len(all_chains) < 11:
                report.error(
                    "v5-gameplay",
                    f"Expected >= 11 production chains, found {len(all_chains)}: {sorted(all_chains)}",
                )

            base_sources = shop_sold_items | loot_droppable_items | fish_item_ids | food_item_ids
            valid_sources = base_sources | recipe_produced_items
            for rid, in_ids, out_ids in recipe_edges:
                for iid in in_ids:
                    if item_ids and iid not in item_ids:
                        report.error("v5-gameplay", f"recipes.json '{rid}' input '{iid}' not in items.json")
                    elif iid not in valid_sources:
                        report.error(
                            "v5-gameplay",
                            f"Supply Graph orphan: recipes.json '{rid}' input '{iid}' has NO source",
                        )
                for oid in out_ids:
                    if item_ids and oid not in item_ids:
                        report.error("v5-gameplay", f"recipes.json '{rid}' output '{oid}' not in items.json")

            reachable = set(base_sources)
            changed = True
            while changed:
                changed = False
                for _rid, in_ids, out_ids in recipe_edges:
                    if all(i in reachable for i in in_ids):
                        for o in out_ids:
                            if o not in reachable:
                                reachable.add(o)
                                changed = True

            for rid, in_ids, _out_ids in recipe_edges:
                for iid in in_ids:
                    if iid in valid_sources and iid not in reachable:
                        report.error(
                            "v5-gameplay",
                            f"Supply Graph cycle/unobtainable: recipes.json '{rid}' input '{iid}' unreachable",
                        )

    # --- machines.json & machine_states.json ---
    machine_ids: set[str] = set()
    machines_data = data.get("machines.json")
    required_machine_fields = (
        "modelId", "inputs", "outputs", "power", "noise", "smell", "heat", "unlockRank", "unlockId"
    )
    if machines_data is not None:
        machines = extract_list(machines_data, ("machines", "equipment"))
        if machines is None:
            report.error("v5-gameplay", "machines.json must contain a 'machines' list")
        else:
            machine_ids = collect_unique_ids(machines, ("id", "machineId"), "machines", "v5-gameplay", report)
            report.stats["machines"] = len(machine_ids)
            if len(machines) < 100:
                report.error("v5-gameplay", f"machines.json requires >= 100 machines, found {len(machines)}")
            for idx, m in enumerate(machines):
                if not isinstance(m, dict):
                    continue
                mid = get_id(m, ("id", "machineId")) or f"#{idx}"
                for field in required_machine_fields:
                    if field not in m or m[field] is None:
                        report.error("v5-gameplay", f"machines.json '{mid}' missing required field '{field}'")
                model_id = m.get("modelId")
                if isinstance(model_id, str) and model_id.strip() and asset_ids and model_id not in asset_ids:
                    report.error("v5-validator", f"machines.json '{mid}' modelId '{model_id}' not in AssetRequests.csv")
                uid = m.get("unlockId")
                if isinstance(uid, str) and uid.strip() and unlock_ids and uid not in unlock_ids:
                    report.error("v5-gameplay", f"machines.json '{mid}' unlockId '{uid}' not in unlocks.json")

    ms_data = data.get("machine_states.json")
    if ms_data is not None:
        ms_txt = json.dumps(ms_data)
        for st in ("Idle", "Loaded", "Running", "Done", "Collected", "NoPower", "NoWater", "Jam", "Overheat", "Broken"):
            if st not in ms_txt:
                report.error("v5-gameplay", f"machine_states.json missing required state/fault '{st}'")

    # --- minigames.json (22 minigames across 4 groups) ---
    mg_data = data.get("minigames.json")
    if mg_data is not None:
        mgs = extract_list(mg_data, ("minigames", "games"))
        if mgs is None:
            report.error("v5-gameplay", "minigames.json missing 'minigames' list")
        else:
            mg_ids = collect_unique_ids(mgs, ("id", "minigameId"), "minigames", "v5-gameplay", report)
            report.stats["minigames"] = len(mg_ids)
            if len(mg_ids) < 22:
                report.error("v5-gameplay", f"minigames.json requires >= 22 minigames, found {len(mg_ids)}")

    # --- vehicles.json (20+ vehicles, V4.1 Golden Speed Rule <= 6.5 m/s off-vehicle) ---
    veh_data = data.get("vehicles.json")
    if veh_data is not None:
        vehicles = extract_list(veh_data, ("vehicles", "fleet"))
        if vehicles is None:
            report.error("v5-gameplay", "vehicles.json missing 'vehicles' list")
        else:
            v_ids = collect_unique_ids(vehicles, ("id", "vehicleId"), "vehicles", "v5-gameplay", report)
            report.stats["vehicles"] = len(v_ids)
            if len(v_ids) < 20:
                report.error("v5-gameplay", f"vehicles.json requires >= 20 vehicles, found {len(v_ids)}")

            # Check global or per-vehicle offVehicleMaxSpeedMs <= 6.5
            found_speed_cap = False

            def check_speed_cap(node: Any, path: str) -> None:
                nonlocal found_speed_cap
                if isinstance(node, dict):
                    for k, v in node.items():
                        if k == "offVehicleMaxSpeedMs" and isinstance(v, (int, float)):
                            found_speed_cap = True
                            if v > 6.5:
                                report.error(
                                    "v5-gameplay",
                                    f"vehicles.json {path}.offVehicleMaxSpeedMs = {v} violates V4.1 Golden Speed Rule (<= 6.5 m/s)!",
                                )
                        elif k == "requiresMountForSpeed" and v is not True:
                            report.error(
                                "v5-gameplay",
                                f"vehicles.json {path}.requiresMountForSpeed must be true",
                            )
                        else:
                            check_speed_cap(v, f"{path}.{k}")
                elif isinstance(node, list):
                    for i, elem in enumerate(node):
                        check_speed_cap(elem, f"{path}[{i}]")

            check_speed_cap(veh_data, "vehicles")
            if not found_speed_cap:
                report.error(
                    "v5-gameplay",
                    "vehicles.json must explicitly declare 'offVehicleMaxSpeedMs' (<= 6.5)",
                )

    # --- effects_use.json (16 fictional effects) ---
    eff_data = data.get("effects_use.json")
    if eff_data is not None:
        effs = extract_list(eff_data, ("effects", "selfUseEffects"))
        if effs is None:
            report.error("v5-gameplay", "effects_use.json missing 'effects' list")
        else:
            e_ids = collect_unique_ids(effs, ("id", "effectId"), "effects_use", "v5-gameplay", report)
            report.stats["effects_use"] = len(e_ids)
            if len(e_ids) < 16:
                report.error("v5-gameplay", f"effects_use.json requires >= 16 effects, found {len(e_ids)}")

    # --- hairstyles.json (24 hair + 10 beards) ---
    hair_data = data.get("hairstyles.json")
    if hair_data is not None and isinstance(hair_data, dict):
        hairs = extract_list(hair_data, ("hairstyles", "hairs", "hair"))
        beards = extract_list(hair_data, ("beards", "facialHair"))
        report.stats["hairstyles"] = len(hairs) if hairs else 0
        report.stats["beards"] = len(beards) if beards else 0
        if not hairs or len(hairs) < 24:
            report.error("v5-gameplay", f"hairstyles.json requires >= 24 hairstyles, found {len(hairs) if hairs else 0}")
        if not beards or len(beards) < 10:
            report.error("v5-gameplay", f"hairstyles.json requires >= 10 beards, found {len(beards) if beards else 0}")

    # --- clothing.json ---
    cloth_data = data.get("clothing.json")
    if cloth_data is not None and isinstance(cloth_data, dict):
        # Support either categorized lists or flat items list
        tops = cloth_data.get("tops")
        if isinstance(tops, list):
            report.stats["clothing_tops"] = len(tops)
            if len(tops) < 30:
                report.error("v5-gameplay", f"clothing.json requires >= 30 tops, found {len(tops)}")
        else:
            all_cloth = extract_list(cloth_data, ("items", "clothing", "pieces", "garments"))
            report.stats["clothing_pieces"] = len(all_cloth) if all_cloth else 0
            if not all_cloth or len(all_cloth) < 90:
                report.error(
                    "v5-gameplay",
                    f"clothing.json requires >= 90 total pieces (30 tops+20 bottoms+10 shoes+12 hats+8 glasses+8 bags+10 acc), found {len(all_cloth) if all_cloth else 0}",
                )

    # --- npc_archetypes.json (30 archetypes) & routines.json ---
    arch_data = data.get("npc_archetypes.json")
    if arch_data is not None:
        archs = extract_list(arch_data, ("archetypes", "npcArchetypes"))
        if archs is None:
            report.error("v5-gameplay", "npc_archetypes.json missing 'archetypes' list")
        else:
            a_ids = collect_unique_ids(archs, ("id", "archetypeId"), "npc_archetypes", "v5-gameplay", report)
            report.stats["npc_archetypes"] = len(a_ids)
            if len(a_ids) < 30:
                report.error("v5-gameplay", f"npc_archetypes.json requires >= 30 archetypes, found {len(a_ids)}")

    # --- blackmarket.json & blackmarket_machines.json ---
    bm_data = data.get("blackmarket.json")
    if bm_data is not None:
        locs = extract_list(bm_data, ("locations", "mobileLocations", "sites"))
        if locs is None:
            report.error("v5-gameplay", "blackmarket.json missing 'locations' list")
        else:
            loc_ids = collect_unique_ids(locs, ("id", "locationId"), "blackmarket.locations", "v5-gameplay", report)
            report.stats["blackmarket_locations"] = len(loc_ids)
            if len(loc_ids) < 5:
                report.error("v5-gameplay", f"blackmarket.json requires >= 5 locations, found {len(loc_ids)}")

    bm_mch_data = data.get("blackmarket_machines.json")
    if bm_mch_data is not None:
        listings = extract_list(bm_mch_data, ("listings", "machines", "blackMarketMachines", "entries"))
        if not listings:
            report.error("v5-gameplay", "blackmarket_machines.json has no machine listings")
        else:
            report.stats["blackmarket_machine_listings"] = len(listings)
            for idx, entry in enumerate(listings):
                if not isinstance(entry, dict):
                    continue
                mid = entry.get("machineId")
                if not isinstance(mid, str) or not mid.strip():
                    report.error("v5-gameplay", f"blackmarket_machines.json[{idx}] missing 'machineId'")
                elif machine_ids and mid not in machine_ids:
                    report.error(
                        "v5-gameplay",
                        f"blackmarket_machines.json[{idx}] machineId '{mid}' not in machines.json",
                    )

    # --- factions.json & faction_trade.json ---
    faction_ids: set[str] = set()
    factions_data = data.get("factions.json")
    if factions_data is not None:
        factions = extract_list(factions_data, ("factions",))
        if factions is None:
            report.error("v5-gameplay", "factions.json missing 'factions' list")
        else:
            faction_ids = collect_unique_ids(factions, ("id", "factionId"), "factions", "v5-gameplay", report)
            report.stats["factions"] = len(faction_ids)
            if len(faction_ids) != 7:
                report.error("v5-gameplay", f"factions.json must have 7 factions, found {len(faction_ids)}")

            domino_checked = 0
            if isinstance(factions_data, dict) and isinstance(factions_data.get("dominoMatrix"), dict):
                for src, targets in factions_data["dominoMatrix"].items():
                    if src not in faction_ids:
                        report.error("v5-gameplay", f"factions.json dominoMatrix unknown source '{src}'")
                    if isinstance(targets, dict):
                        for tgt in targets.keys():
                            domino_checked += 1
                            if tgt not in faction_ids:
                                report.error("v5-gameplay", f"factions.json dominoMatrix['{src}'] unknown target '{tgt}'")
            for fac in factions:
                if not isinstance(fac, dict):
                    continue
                fid = get_id(fac, ("id", "factionId")) or "?"
                dm = fac.get("dominoMatrix") or fac.get("dominoEffects") or fac.get("relations")
                if isinstance(dm, dict):
                    for tgt in dm.keys():
                        domino_checked += 1
                        if tgt not in faction_ids:
                            report.error("v5-gameplay", f"factions.json '{fid}' dominoMatrix unknown target '{tgt}'")
            if domino_checked == 0:
                report.error("v5-gameplay", "factions.json missing dominoMatrix entries")

    ft_data = data.get("faction_trade.json")
    if ft_data is not None:
        trade_types = extract_list(ft_data, ("tradeTypes", "dealTypes", "types"))
        if trade_types is None:
            report.error("v5-gameplay", "faction_trade.json missing 'tradeTypes'/'dealTypes' list")
        else:
            tt_ids = {
                (t.strip() if isinstance(t, str) else get_id(t, ("id", "type", "dealType", "tradeType")))
                for t in trade_types
            }
            tt_ids.discard(None)
            tt_ids.discard("")
            report.stats["faction_trade_types"] = len(tt_ids)
            if len(tt_ids) < 10:
                report.error("v5-gameplay", f"faction_trade.json requires >= 10 trade types, found {len(tt_ids)}")

    # --- special_npcs.json (22+ Hero NPCs covering all 8 V5 UI themes) ---
    npc_ids: set[str] = set()
    door_ids: set[str] = set()
    houses_data = data.get("npc_houses_schedules.json")
    if houses_data is not None:
        houses = extract_list(houses_data, ("houses", "doors", "schedules", "npcHouses", "entries"))
        if houses is not None:
            door_ids = collect_unique_ids(
                houses, ("homeDoorId", "doorId", "id"), "npc_houses_schedules", "v5-world", report
            )
            report.stats["npc_home_doors"] = len(door_ids)

    npcs_data = data.get("special_npcs.json")
    if npcs_data is not None:
        npcs = extract_list(npcs_data, ("npcs", "specialNpcs", "heroNpcs", "characters"))
        if npcs is None:
            report.error("v5-gameplay", "special_npcs.json missing 'npcs' list")
        else:
            npc_ids = collect_unique_ids(npcs, ("id", "npcId"), "special_npcs", "v5-gameplay", report)
            report.stats["special_npcs"] = len(npc_ids)
            if len(npc_ids) < 22:
                report.error("v5-gameplay", f"special_npcs.json requires >= 22 Hero NPCs for V5, found {len(npc_ids)}")
            found_v5_themes: set[str] = set()
            for idx, npc in enumerate(npcs):
                if not isinstance(npc, dict):
                    continue
                nid = get_id(npc, ("id", "npcId")) or f"#{idx}"
                theme = npc.get("uiThemeId")
                if not isinstance(theme, str) or not theme.strip():
                    report.error("v5-gameplay", f"special_npcs.json '{nid}' missing 'uiThemeId'")
                else:
                    t = theme.strip()
                    if t in REQUIRED_V5_UI_THEMES:
                        found_v5_themes.add(t)
                    elif t in LEGACY_TO_V5_UI_THEMES:
                        found_v5_themes.add(LEGACY_TO_V5_UI_THEMES[t])
                if not npc.get("visualPreset"):
                    report.error("v5-gameplay", f"special_npcs.json '{nid}' missing 'visualPreset'")
                mid = npc.get("modelId")
                if not isinstance(mid, str) or not mid.strip():
                    report.error("v5-gameplay", f"special_npcs.json '{nid}' missing 'modelId'")
                elif asset_ids and mid not in asset_ids:
                    report.error("v5-validator", f"special_npcs.json '{nid}' modelId '{mid}' not in AssetRequests.csv")
                pid = npc.get("portraitIconId")
                if not isinstance(pid, str) or not pid.strip():
                    report.error("v5-gameplay", f"special_npcs.json '{nid}' missing 'portraitIconId'")
                elif asset_ids and pid not in asset_ids:
                    report.error("v5-validator", f"special_npcs.json '{nid}' portraitIconId '{pid}' not in AssetRequests.csv")

            missing_themes = REQUIRED_V5_UI_THEMES - found_v5_themes
            if missing_themes:
                report.error(
                    "v5-gameplay",
                    f"special_npcs.json missing V5 UI theme(s): {sorted(missing_themes)}",
                )

    # --- workers.json, hiring_channels.json, message_templates.json ---
    channel_ids: set[str] = set()
    hc_data = data.get("hiring_channels.json")
    if hc_data is not None:
        channels = extract_list(hc_data, ("channels", "hiringChannels"))
        if channels is not None:
            channel_ids = collect_unique_ids(channels, ("id", "channelId"), "hiring_channels", "v5-gameplay", report)
            report.stats["hiring_channels"] = len(channel_ids)
            if len(channel_ids) != 6:
                report.error("v5-gameplay", f"hiring_channels.json must have 6 channels, found {len(channel_ids)}")

    workers_data = data.get("workers.json")
    if workers_data is not None:
        roles = extract_list(workers_data, ("roles", "workerRoles", "workers"))
        variants = (
            extract_list(workers_data, ("visualVariants", "variants", "models", "workerVariants"))
            if isinstance(workers_data, dict)
            else None
        )
        if roles is not None:
            role_ids = collect_unique_ids(roles, ("id", "roleId"), "workers.roles", "v5-gameplay", report)
            report.stats["worker_roles"] = len(role_ids)
            if len(role_ids) != 14:
                report.error("v5-gameplay", f"workers.json must have 14 worker roles, found {len(role_ids)}")
        if variants is not None:
            report.stats["worker_visual_variants"] = len(variants)
            if len(variants) < 20:
                report.error("v5-gameplay", f"workers.json requires >= 20 visual variants, found {len(variants)}")

    mt_data = data.get("message_templates.json")
    if mt_data is not None:
        templates = extract_list(mt_data, ("templates", "messageTemplates", "messages"))
        if templates:
            mt_ids = collect_unique_ids(templates, ("id", "templateId"), "message_templates", "v5-validator", report)
            report.stats["message_templates"] = len(mt_ids)
            for idx, t in enumerate(templates):
                if not isinstance(t, dict):
                    continue
                tid = get_id(t, ("id", "templateId")) or f"#{idx}"
                qrs = t.get("quickReplies") or t.get("replies") or t.get("options")
                if not isinstance(qrs, list) or not (2 <= len(qrs) <= 4):
                    cnt = len(qrs) if isinstance(qrs, list) else 0
                    report.error("v5-validator", f"message_templates.json '{tid}' must have 2-4 quick replies, found {cnt}")

    return item_ids, machine_ids, faction_ids, npc_ids


def validate_v5_story_graph(data: dict[str, Any], report: ValidationReport) -> None:
    # Collect all flags that can be set in story quests & dialogues
    settable_flags: set[str] = set()

    def collect_flags(node: Any) -> None:
        if isinstance(node, dict):
            for k, v in node.items():
                kl = k.lower()
                if kl in ("setsflags", "setflags", "flags", "grantflags", "outputflags", "flagsset", "outcomeFlags".lower()):
                    if isinstance(v, list):
                        for item in v:
                            if isinstance(item, str) and item.strip():
                                settable_flags.add(item.strip())
                            elif isinstance(item, dict):
                                fid = item.get("flag") or item.get("id") or item.get("name")
                                if isinstance(fid, str) and fid.strip():
                                    settable_flags.add(fid.strip())
                    elif isinstance(v, dict):
                        for fk in v.keys():
                            if isinstance(fk, str) and fk.strip():
                                settable_flags.add(fk.strip())
                elif kl in ("flag", "setflag", "flagid") and isinstance(v, str) and v.strip():
                    settable_flags.add(v.strip())
                else:
                    collect_flags(v)
        elif isinstance(node, list):
            for elem in node:
                collect_flags(elem)

    # --- story/acts.json ---
    acts_data = data.get("story/acts.json")
    if acts_data is not None:
        acts = extract_list(acts_data, ("acts", "chapters"))
        days = extract_list(acts_data, ("days", "playDays", "realPlayDays")) if isinstance(acts_data, dict) else None
        report.stats["story_acts"] = len(acts) if acts else 0
        if days:
            report.stats["story_play_days"] = len(days)
        if not acts or len(acts) < 5:
            report.error("v5-story", f"story/acts.json requires >= 5 acts (Prologue + 5 Acts), found {len(acts) if acts else 0}")

    # --- story/quests_main.json (40+ quests, DAG reachability, 0 dead-ends) ---
    qm_data = data.get("story/quests_main.json")
    main_quest_ids: set[str] = set()
    if qm_data is not None:
        collect_flags(qm_data)
        quests = extract_list(qm_data, ("quests", "mainQuests"))
        if quests is None:
            report.error("v5-story", "story/quests_main.json missing 'quests'/'mainQuests' list")
        else:
            main_quest_ids = collect_unique_ids(quests, ("id", "questId"), "story/quests_main", "v5-story", report)
            report.stats["story_main_quests"] = len(main_quest_ids)
            if len(main_quest_ids) < 40:
                report.error("v5-story", f"story/quests_main.json requires >= 40 quests, found {len(main_quest_ids)}")

            # Build DAG
            adj: dict[str, list[str]] = {qid: [] for qid in main_quest_ids}
            prereqs_map: dict[str, list[str]] = {}
            roots: list[str] = []
            max_day = 0

            for q in quests:
                if not isinstance(q, dict):
                    continue
                qid = get_id(q, ("id", "questId"))
                if not qid:
                    continue
                day = q.get("day") or q.get("playDay") or 0
                if isinstance(day, int) and day > max_day:
                    max_day = day
                prereqs = q.get("prerequisiteQuestIds") or q.get("prerequisites") or []
                nexts = q.get("nextQuestIds") or q.get("nextQuests") or []
                prereqs_map[qid] = [p for p in prereqs if isinstance(p, str)] if isinstance(prereqs, list) else []
                if not prereqs_map[qid]:
                    roots.append(qid)
                for p in prereqs_map[qid]:
                    if p not in main_quest_ids:
                        report.error("v5-story", f"story/quests_main.json '{qid}' prerequisite '{p}' does not exist")
                    else:
                        if qid not in adj[p]:
                            adj[p].append(qid)
                if isinstance(nexts, list):
                    for n in nexts:
                        if isinstance(n, str) and n.strip():
                            if n not in main_quest_ids:
                                report.error("v5-story", f"story/quests_main.json '{qid}' nextQuestId '{n}' does not exist")
                            elif n not in adj[qid]:
                                adj[qid].append(n)

            # BFS from roots (or M01)
            start_nodes = roots if roots else (["M01"] if "M01" in main_quest_ids else [])
            visited: set[str] = set()
            dq: deque[str] = deque(start_nodes)
            while dq:
                cur = dq.popleft()
                if cur in visited:
                    continue
                visited.add(cur)
                for nxt in adj.get(cur, []):
                    if nxt not in visited:
                        dq.append(nxt)

            unreachable = sorted(main_quest_ids - visited)
            if unreachable:
                report.error(
                    "v5-story",
                    f"story/quests_main.json has {len(unreachable)} unreachable quest(s) from root: {unreachable[:10]}",
                )

            # Dead-end check: any quest before the final day with no outgoing edge
            # Terminal quests are allowed only on max_day or if explicitly marked isFinale/triggersEnding
            dead_ends: list[str] = []
            for q in quests:
                if not isinstance(q, dict):
                    continue
                qid = get_id(q, ("id", "questId"))
                if not qid:
                    continue
                is_terminal = bool(q.get("isFinale") or q.get("triggersEnding") or q.get("endingIds"))
                day = q.get("day") or q.get("playDay") or 0
                if not adj.get(qid) and not is_terminal and isinstance(day, int) and max_day > 0 and day < max_day:
                    dead_ends.append(qid)
            if dead_ends:
                report.error(
                    "v5-story",
                    f"story/quests_main.json has dead-end non-finale quest(s): {dead_ends}",
                )

    # --- story/dialogues/*.json ---
    dialogue_files = [k for k in data.keys() if k.startswith("story/dialogues/") and k.endswith(".json")]
    report.stats["story_dialogue_files"] = len(dialogue_files)
    if len(dialogue_files) < 12:
        report.error(
            "v5-story",
            f"Assets/_Project/Data/story/dialogues/ requires >= 12 dialogue JSON files, found {len(dialogue_files)}",
        )
    total_dialogue_nodes = 0
    for df in sorted(dialogue_files):
        doc = data[df]
        collect_flags(doc)
        nodes = extract_list(doc, ("nodes", "dialogueNodes", "conversations", "dialogues"))
        if not nodes:
            report.error("v5-story", f"{df} has no dialogue nodes")
            continue
        total_dialogue_nodes += len(nodes)
        # Validate choice counts where choices exist
        for idx, node in enumerate(nodes):
            if not isinstance(node, dict):
                continue
            choices = node.get("choices") or node.get("playerChoices") or node.get("options")
            if isinstance(choices, list) and len(choices) > 0:
                if not (2 <= len(choices) <= 4):
                    nid = get_id(node, ("id", "nodeId")) or f"#{idx}"
                    report.error(
                        "v5-story",
                        f"{df} node '{nid}' has {len(choices)} choices; V5 requires 2-4 choices",
                    )
    report.stats["story_dialogue_nodes"] = total_dialogue_nodes

    # --- story/ledger_pages.json (12 pages) ---
    lp_data = data.get("story/ledger_pages.json")
    if lp_data is not None:
        collect_flags(lp_data)
    for extra_story in ("story/quests_origins.json", "story/quests_factions.json", "story/quests_districts.json", "story/quests_regulars.json", "story/endgame_weekly.json"):
        if data.get(extra_story) is not None:
            collect_flags(data[extra_story])
    if lp_data is not None:
        pages = extract_list(lp_data, ("pages", "ledgerPages"))
        if pages is None:
            report.error("v5-story", "story/ledger_pages.json missing 'pages'/'ledgerPages' list")
        else:
            lp_ids = collect_unique_ids(pages, ("id", "pageId"), "story/ledger_pages", "v5-story", report)
            report.stats["story_ledger_pages"] = len(lp_ids)
            if len(lp_ids) != 12:
                report.error("v5-story", f"story/ledger_pages.json must have 12 pages, found {len(lp_ids)}")

    # --- story/endings.json (8 endings: 6 main + 2 secret, all reachable) ---
    end_data = data.get("story/endings.json")
    if end_data is not None:
        endings = extract_list(end_data, ("endings",))
        if endings is None:
            report.error("v5-story", "story/endings.json missing 'endings' list")
        else:
            e_ids = collect_unique_ids(endings, ("id", "endingId"), "story/endings", "v5-story", report)
            report.stats["story_endings"] = len(e_ids)
            if len(e_ids) != 8:
                report.error("v5-story", f"story/endings.json must have 8 endings (6 main + 2 secret), found {len(e_ids)}")
            secret_count = sum(
                1 for e in endings
                if isinstance(e, dict) and (e.get("isSecret") is True or str(e.get("category", "")).lower() == "secret")
            )
            report.stats["story_secret_endings"] = secret_count
            if secret_count < 2:
                report.error("v5-story", f"story/endings.json requires >= 2 secret endings, found {secret_count}")
            for e in endings:
                if not isinstance(e, dict):
                    continue
                eid = get_id(e, ("id", "endingId")) or "?"
                req_flags = e.get("requiredFlags") or []
                if isinstance(req_flags, list) and settable_flags:
                    for fl in req_flags:
                        if isinstance(fl, str) and fl.strip() and fl.strip() not in settable_flags:
                            report.error(
                                "v5-story",
                                f"story/endings.json '{eid}' requires flag '{fl}' which is never set in quests_main/dialogues/ledger_pages",
                            )

    # --- story/quests_origins.json (32 quests) ---
    qo_data = data.get("story/quests_origins.json")
    if qo_data is not None:
        o_quests = extract_list(qo_data, ("quests", "originQuests"))
        if o_quests is None and isinstance(qo_data, dict):
            # Might be grouped by origins: [{quests: [...]}]
            origins = extract_list(qo_data, ("origins", "originArcs", "arcs"))
            if origins:
                o_quests = []
                for o in origins:
                    if isinstance(o, dict) and isinstance(o.get("quests"), list):
                        o_quests.extend(o["quests"])
        if o_quests is None:
            report.error("v5-story", "story/quests_origins.json missing origin quests list")
        else:
            oq_ids = collect_unique_ids(o_quests, ("id", "questId"), "story/quests_origins", "v5-story", report)
            report.stats["story_origin_quests"] = len(oq_ids)
            if len(oq_ids) < 32:
                report.error("v5-story", f"story/quests_origins.json requires >= 32 quests (8x4), found {len(oq_ids)}")

    # --- story/quests_factions.json (42 quests) ---
    qf_data = data.get("story/quests_factions.json")
    if qf_data is not None:
        f_quests = extract_list(qf_data, ("quests", "factionQuests"))
        if f_quests is None and isinstance(qf_data, dict):
            arcs = extract_list(qf_data, ("factions", "factionArcs", "arcs"))
            if arcs:
                f_quests = []
                for a in arcs:
                    if isinstance(a, dict) and isinstance(a.get("quests"), list):
                        f_quests.extend(a["quests"])
        if f_quests is None:
            report.error("v5-story", "story/quests_factions.json missing faction quests list")
        else:
            fq_ids = collect_unique_ids(f_quests, ("id", "questId"), "story/quests_factions", "v5-story", report)
            report.stats["story_faction_quests"] = len(fq_ids)
            if len(fq_ids) < 42:
                report.error("v5-story", f"story/quests_factions.json requires >= 42 quests (7x6), found {len(fq_ids)}")

    # --- story/quests_districts.json (48 quests) ---
    qd_data = data.get("story/quests_districts.json")
    if qd_data is not None:
        d_quests = extract_list(qd_data, ("quests", "districtQuests"))
        if d_quests is None and isinstance(qd_data, dict):
            arcs = extract_list(qd_data, ("districts", "districtArcs", "arcs"))
            if arcs:
                d_quests = []
                for a in arcs:
                    if isinstance(a, dict) and isinstance(a.get("quests"), list):
                        d_quests.extend(a["quests"])
        if d_quests is None:
            report.error("v5-story", "story/quests_districts.json missing district quests list")
        else:
            dq_ids = collect_unique_ids(d_quests, ("id", "questId"), "story/quests_districts", "v5-story", report)
            report.stats["story_district_quests"] = len(dq_ids)
            if len(dq_ids) < 48:
                report.error("v5-story", f"story/quests_districts.json requires >= 48 quests (16x3), found {len(dq_ids)}")

    # --- story/quests_regulars.json (12 regulars) ---
    qr_data = data.get("story/quests_regulars.json")
    if qr_data is not None:
        regs = extract_list(qr_data, ("regulars", "customers", "npcs", "quests"))
        if regs is None:
            report.error("v5-story", "story/quests_regulars.json missing 'regulars' list")
        else:
            reg_ids = collect_unique_ids(regs, ("id", "regularId", "npcId", "questId"), "story/quests_regulars", "v5-story", report)
            report.stats["story_regulars"] = len(reg_ids)
            if len(reg_ids) < 12:
                report.error("v5-story", f"story/quests_regulars.json requires >= 12 regulars, found {len(reg_ids)}")

    # --- story/endgame_weekly.json (80+ achievements) ---
    eg_data = data.get("story/endgame_weekly.json")
    if eg_data is not None and isinstance(eg_data, dict):
        achs = extract_list(eg_data, ("achievements",))
        report.stats["story_achievements"] = len(achs) if achs else 0
        if not achs or len(achs) < 80:
            report.error("v5-story", f"story/endgame_weekly.json requires >= 80 achievements, found {len(achs) if achs else 0}")


def validate_global_asset_refs_and_localization(
    data: dict[str, Any], asset_ids: set[str], report: ValidationReport
) -> None:
    referenced_assets: set[str] = set()
    missing_assets: list[tuple[str, str, str]] = []
    referenced_loc_keys: dict[str, list[str]] = {}

    def walk(node: Any, fname: str, path: str) -> None:
        if isinstance(node, dict):
            for k, v in node.items():
                if k in ASSET_REF_FIELDS:
                    if isinstance(v, str) and v.strip():
                        referenced_assets.add(v.strip())
                        if asset_ids and v.strip() not in asset_ids:
                            missing_assets.append((fname, f"{path}.{k}", v.strip()))
                    elif isinstance(v, list):
                        for i, elem in enumerate(v):
                            if isinstance(elem, str) and elem.strip():
                                referenced_assets.add(elem.strip())
                                if asset_ids and elem.strip() not in asset_ids:
                                    missing_assets.append((fname, f"{path}.{k}[{i}]", elem.strip()))
                if k.endswith("Key") and k not in NON_LOCALIZATION_KEY_FIELDS:
                    if isinstance(v, str) and v.strip():
                        referenced_loc_keys.setdefault(v.strip(), []).append(f"{fname}:{path}.{k}")
                    elif isinstance(v, list):
                        for i, elem in enumerate(v):
                            if isinstance(elem, str) and elem.strip():
                                referenced_loc_keys.setdefault(elem.strip(), []).append(
                                    f"{fname}:{path}.{k}[{i}]"
                                )
                walk(v, fname, f"{path}.{k}")
        elif isinstance(node, list):
            for i, elem in enumerate(node):
                walk(elem, fname, f"{path}[{i}]")

    for fname, content in data.items():
        if fname in ("localization_vi.json", "localization_en.json"):
            continue
        walk(content, fname, fname)

    report.stats["json_referenced_assets"] = len(referenced_assets)
    report.stats["json_referenced_loc_keys"] = len(referenced_loc_keys)

    seen_missing_assets: set[str] = set()
    for _fname, loc, aid in missing_assets:
        if aid not in seen_missing_assets:
            seen_missing_assets.add(aid)
            if len(seen_missing_assets) <= 50:
                report.error(
                    "v5-validator",
                    f"Asset ID '{aid}' referenced at {loc} is missing from Contract/AssetRequests.csv",
                )
    if len(seen_missing_assets) > 50:
        report.error(
            "v5-validator",
            f"AssetRequests.csv missing {len(seen_missing_assets) - 50} more asset IDs (total missing: {len(seen_missing_assets)})",
        )

    loc_vi_raw = data.get("localization_vi.json")
    loc_en_raw = data.get("localization_en.json")

    def normalize_loc(raw: Any, fname: str) -> dict[str, str]:
        if not isinstance(raw, dict):
            report.error("v5-validator", f"{fname} must be a JSON object")
            return {}
        mapping = raw
        if "strings" in raw and isinstance(raw["strings"], dict):
            mapping = raw["strings"]
        elif "entries" in raw and isinstance(raw["entries"], dict):
            mapping = raw["entries"]
        result: dict[str, str] = {}
        for k, v in mapping.items():
            if k.startswith("_") or k in ("locale", "language", "version", "schemaVersion"):
                continue
            if not isinstance(v, str) or not v.strip():
                report.error("v5-validator", f"{fname} key '{k}' has empty or non-string value")
            else:
                result[k] = v
        return result

    loc_vi = normalize_loc(loc_vi_raw, "localization_vi.json") if loc_vi_raw is not None else {}
    loc_en = normalize_loc(loc_en_raw, "localization_en.json") if loc_en_raw is not None else {}

    report.stats["localization_vi_keys"] = len(loc_vi)
    report.stats["localization_en_keys"] = len(loc_en)

    missing_vi = sorted(k for k in referenced_loc_keys if k not in loc_vi)
    missing_en = sorted(k for k in referenced_loc_keys if k not in loc_en)

    for k in missing_vi[:40]:
        report.error(
            "v5-validator",
            f"localization_vi.json missing key '{k}' (used at {referenced_loc_keys[k][0]})",
        )
    if len(missing_vi) > 40:
        report.error(
            "v5-validator",
            f"localization_vi.json missing {len(missing_vi) - 40} more keys (total missing: {len(missing_vi)})",
        )

    for k in missing_en[:40]:
        report.error(
            "v5-validator",
            f"localization_en.json missing key '{k}' (used at {referenced_loc_keys[k][0]})",
        )
    if len(missing_en) > 40:
        report.error(
            "v5-validator",
            f"localization_en.json missing {len(missing_en) - 40} more keys (total missing: {len(missing_en)})",
        )

    only_in_vi = sorted(set(loc_vi.keys()) - set(loc_en.keys()))
    only_in_en = sorted(set(loc_en.keys()) - set(loc_vi.keys()))
    if only_in_vi:
        report.error(
            "v5-validator",
            f"localization_en.json missing {len(only_in_vi)} key(s) present in localization_vi.json (e.g. {only_in_vi[:5]})",
        )
    if only_in_en:
        report.error(
            "v5-validator",
            f"localization_vi.json missing {len(only_in_en)} key(s) present in localization_en.json (e.g. {only_in_en[:5]})",
        )


def main() -> int:
    parser = argparse.ArgumentParser(description="Validate Vide_coding V5 Phase 1 & 2 Data Contract")
    parser.add_argument(
        "--root",
        type=Path,
        default=Path(__file__).resolve().parents[2],
        help="Workspace root directory (default: two levels above Pipeline/tools/validate_all.py)",
    )
    parser.add_argument(
        "--check-files",
        action="store_true",
        help="Phase 2 mode: verify every file path in Contract/AssetRequests.csv exists on disk and is > 0 bytes",
    )
    args = parser.parse_args()

    root: Path = args.root.resolve()
    data_dir = root / "Assets" / "_Project" / "Data"
    report = ValidationReport()

    validate_directories_and_rules(root, report)
    asset_ids = load_asset_requests(root, report, check_files=args.check_files)
    data = load_json_files(data_dir, report)

    unlock_ids = validate_core_phone_and_events(data, asset_ids, report)
    validate_v5_world_city_and_config(data, report)
    validate_economy_gameplay_and_npcs(data, unlock_ids, asset_ids, report)
    validate_v5_story_graph(data, report)
    validate_global_asset_refs_and_localization(data, asset_ids, report)

    report.print_summary()
    return 0 if (not report.errors and not report.warnings) else 1


if __name__ == "__main__":
    sys.exit(main())
