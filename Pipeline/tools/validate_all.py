#!/usr/bin/env python3
"""
Phase 1 & Phase 2 Data Contract & Asset Validator for Vide_coding.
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
    # @data-core
    "apps.json": "data-core",
    "notifications.json": "data-core",
    "unlocks.json": "data-core",
    "events.json": "data-core",
    "loot_tables.json": "data-core",
    "localization_vi.json": "data-core",
    "localization_en.json": "data-core",
    # @data-economy
    "items.json": "data-economy",
    "recipes.json": "data-economy",
    "machines.json": "data-economy",
    "shops_suppliers.json": "data-economy",
    # @data-world
    "depots.json": "data-world",
    "orders.json": "data-world",
    "blackmarket.json": "data-world",
    "blackmarket_machines.json": "data-world",
    "factions.json": "data-world",
    "faction_trade.json": "data-world",
    "special_npcs.json": "data-world",
    "npc_houses_schedules.json": "data-world",
    "workers.json": "data-world",
    "hiring_channels.json": "data-world",
    "message_templates.json": "data-world",
}

REQUIRED_PRIORITIES = {"emergency", "high", "normal", "low"}
REQUIRED_EVENT_PHASES = ("warning", "start", "updates", "end")
REQUIRED_SPECIAL_UI_THEMES = {
    "dark_underground_terminal",
    "velvet_gold_ledger",
    "desert_stencil_freight",
    "graffiti_grunge",
    "clean_corporate_audit",
    "maritime_manifest",
    "confidential_police_dossier",
    "cinematic_story_dialogue",
}

# Asset reference field names to cross-check against Contract/AssetRequests.csv
ASSET_REF_FIELDS = {
    "modelId",
    "buildingModelId",
    "hqBuildingModelId",
    "iconId",
    "portraitIconId",
    "crestIconId",
    "animId",
    "idleAnimId",
}

# Technical *Key fields that are NOT localization keys
NON_LOCALIZATION_KEY_FIELDS = {
    "groupKey",
    "dedupeKey",
    "sortKey",
    "cacheKey",
    "apiKey",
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
        print("=" * 72)
        print("VIDE_CODING PHASE 1 / PHASE 2 VALIDATION REPORT")
        print("=" * 72)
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

        print("\n" + "=" * 72)
        status = "PASS" if (not self.errors and not self.warnings) else "FAIL"
        print(
            f"RESULT: {status} | Errors: {len(self.errors)} | Warnings: {len(self.warnings)}"
        )
        print("=" * 72)


def extract_list(data: Any, candidate_keys: tuple[str, ...]) -> list[Any] | None:
    """Extract a list either directly from top-level JSON or from a known key."""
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


def load_json_files(
    data_dir: Path, report: ValidationReport
) -> dict[str, Any]:
    loaded: dict[str, Any] = {}
    for fname, owner in REQUIRED_JSON_FILES.items():
        fpath = data_dir / fname
        if not fpath.is_file():
            report.error(owner, f"Missing required JSON file: Assets/_Project/Data/{fname}")
            continue
        try:
            with fpath.open("r", encoding="utf-8") as f:
                loaded[fname] = json.load(f)
        except json.JSONDecodeError as exc:
            report.error(owner, f"Invalid JSON in {fname}: {exc}")
        except OSError as exc:
            report.error(owner, f"Could not read {fname}: {exc}")
    return loaded


def validate_directories_and_rules(root: Path, report: ValidationReport) -> None:
    for rel in REQUIRED_DIRS:
        p = root / rel
        if not p.is_dir():
            report.error("data-core", f"Missing required directory: {rel}")

    rules_path = root / ".agent" / "rules.md"
    if not rules_path.is_file():
        report.error("data-core", "Missing required file: .agent/rules.md")
    else:
        size = rules_path.stat().st_size
        report.stats["rules.md_bytes"] = size
        if size < 500:
            report.error(
                "data-core",
                f".agent/rules.md is too small ({size} bytes); expected full Art/Rig/Export Constitution",
            )


def load_asset_requests(
    root: Path, report: ValidationReport, check_files: bool
) -> set[str]:
    csv_path = root / "Contract" / "AssetRequests.csv"
    asset_ids: set[str] = set()
    if not csv_path.is_file():
        report.error("data-core", "Missing required file: Contract/AssetRequests.csv")
        return asset_ids

    anim_count = 0
    sfx_count = 0
    row_count = 0
    missing_files = 0

    try:
        with csv_path.open("r", encoding="utf-8-sig", newline="") as f:
            reader = csv.DictReader(f)
            if not reader.fieldnames:
                report.error("data-core", "Contract/AssetRequests.csv has no header row")
                return asset_ids

            field_map = {fn.strip().lower(): fn for fn in reader.fieldnames if fn}
            id_col = (
                field_map.get("assetid")
                or field_map.get("asset_id")
                or field_map.get("id")
            )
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
                or field_map.get("file_path")
                or field_map.get("path")
                or field_map.get("targetpath")
                or field_map.get("target_path")
            )

            if not id_col:
                report.error(
                    "data-core",
                    f"Contract/AssetRequests.csv missing asset ID column (found: {reader.fieldnames})",
                )
                return asset_ids

            for row_idx, row in enumerate(reader, start=2):
                row_count += 1
                aid = (row.get(id_col) or "").strip()
                if not aid:
                    report.error("data-core", f"AssetRequests.csv row {row_idx} has empty asset ID")
                    continue
                if aid in asset_ids:
                    report.error("data-core", f"AssetRequests.csv row {row_idx} duplicate asset ID '{aid}'")
                asset_ids.add(aid)

                atype = (row.get(type_col) or "").strip().lower() if type_col else ""
                apath = (row.get(path_col) or "").strip() if path_col else ""
                aid_lower = aid.lower()
                apath_lower = apath.lower()

                if (
                    "anim" in atype
                    or "/animations/" in apath_lower
                    or "\\animations\\" in apath_lower
                ):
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
                            "data-core",
                            f"AssetRequests.csv row {row_idx} ('{aid}') has empty file path (--check-files)",
                        )
                        missing_files += 1
                    else:
                        disk_path = Path(apath)
                        if not disk_path.is_absolute():
                            disk_path = root / apath
                        if not disk_path.is_file():
                            report.error(
                                "data-core",
                                f"[--check-files] Missing asset file for '{aid}': {apath}",
                            )
                            missing_files += 1
                        elif disk_path.stat().st_size <= 0:
                            report.error(
                                "data-core",
                                f"[--check-files] Empty (0 bytes) asset file for '{aid}': {apath}",
                            )
                            missing_files += 1
    except Exception as exc:
        report.error("data-core", f"Failed to parse Contract/AssetRequests.csv: {exc}")
        return asset_ids

    report.stats["asset_requests_total"] = row_count
    report.stats["asset_requests_animations"] = anim_count
    report.stats["asset_requests_sfx"] = sfx_count
    if check_files:
        report.stats["asset_files_missing_or_empty"] = missing_files

    if anim_count < 30:
        report.error(
            "data-core",
            f"Contract/AssetRequests.csv has {anim_count} animations; required >= 30",
        )
    if sfx_count < 50:
        report.error(
            "data-core",
            f"Contract/AssetRequests.csv has {sfx_count} SFX; required >= 50",
        )

    return asset_ids


def validate_notifications_unlocks_apps_events(
    data: dict[str, Any], asset_ids: set[str], report: ValidationReport
) -> set[str]:
    # --- notifications.json ---
    notif_template_ids: set[str] = set()
    notif_data = data.get("notifications.json")
    if notif_data is not None:
        channels = extract_list(notif_data, ("channels", "notificationChannels"))
        if channels is None:
            report.error("data-core", "notifications.json missing 'channels' list")
        else:
            ch_ids = collect_unique_ids(
                channels, ("id", "channelId"), "notifications.channels", "data-core", report
            )
            report.stats["notification_channels"] = len(ch_ids)
            if len(ch_ids) != 12:
                report.error(
                    "data-core",
                    f"notifications.json must have 12 channels, found {len(ch_ids)}",
                )

        # Priorities can be a list of strings/dicts or dict keyed by priority name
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
            # Also collect from templates/channels if priorities block absent
            if not found_priorities and channels:
                for ch in channels:
                    if isinstance(ch, dict):
                        pr = ch.get("defaultPriority") or ch.get("priority")
                        if isinstance(pr, str):
                            found_priorities.add(pr.strip().lower())

        missing_prios = REQUIRED_PRIORITIES - found_priorities
        if missing_prios:
            report.error(
                "data-core",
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
                    templates, ("id", "templateId"), "notifications.templates", "data-core", report
                )
            )
        # Also include unlockCardTemplates if separate
        if isinstance(notif_data, dict):
            extra_t = notif_data.get("unlockCardTemplates")
            if isinstance(extra_t, list):
                notif_template_ids.update(
                    collect_unique_ids(
                        extra_t,
                        ("id", "templateId"),
                        "notifications.unlockCardTemplates",
                        "data-core",
                        report,
                    )
                )
            elif isinstance(extra_t, dict):
                notif_template_ids.update(extra_t.keys())

        report.stats["notification_templates"] = len(notif_template_ids)
        if not notif_template_ids:
            report.error("data-core", "notifications.json has no notification templates")

    # --- unlocks.json ---
    unlock_ids: set[str] = set()
    unlocks_data = data.get("unlocks.json")
    if unlocks_data is not None:
        unlocks = extract_list(unlocks_data, ("unlocks", "entries", "items"))
        if unlocks is None:
            report.error("data-core", "unlocks.json must be a list or contain an 'unlocks' list")
        else:
            unlock_ids = collect_unique_ids(
                unlocks, ("id", "unlockId"), "unlocks", "data-core", report
            )
            report.stats["unlocks"] = len(unlock_ids)
            for idx, u in enumerate(unlocks):
                if not isinstance(u, dict):
                    continue
                uid = get_id(u, ("id", "unlockId")) or f"#{idx}"
                ntid = u.get("notificationTemplateId")
                if not isinstance(ntid, str) or not ntid.strip():
                    report.error(
                        "data-core",
                        f"unlocks.json '{uid}' missing 'notificationTemplateId'",
                    )
                elif notif_template_ids and ntid not in notif_template_ids:
                    report.error(
                        "data-core",
                        f"unlocks.json '{uid}' references unknown notificationTemplateId '{ntid}'",
                    )

    # --- apps.json ---
    apps_data = data.get("apps.json")
    if apps_data is not None:
        apps = extract_list(apps_data, ("apps", "phoneApps"))
        if apps is None:
            report.error("data-core", "apps.json must be a list or contain an 'apps' list")
        else:
            app_ids = collect_unique_ids(apps, ("id", "appId"), "apps", "data-core", report)
            report.stats["apps"] = len(app_ids)
            if len(apps) != 25:
                report.error("data-core", f"apps.json must have exactly 25 apps, found {len(apps)}")
            for idx, app in enumerate(apps):
                if not isinstance(app, dict):
                    continue
                aid = get_id(app, ("id", "appId")) or f"#{idx}"
                icon_id = app.get("iconId")
                if not isinstance(icon_id, str) or not icon_id.strip():
                    report.error("data-core", f"apps.json '{aid}' missing 'iconId'")
                elif asset_ids and icon_id not in asset_ids:
                    report.error(
                        "data-core",
                        f"apps.json '{aid}' iconId '{icon_id}' not found in AssetRequests.csv",
                    )
                unlock_id = app.get("unlockId")
                if not isinstance(unlock_id, str) or not unlock_id.strip():
                    report.error("data-core", f"apps.json '{aid}' missing 'unlockId'")
                elif unlock_ids and unlock_id not in unlock_ids:
                    report.error(
                        "data-core",
                        f"apps.json '{aid}' unlockId '{unlock_id}' not found in unlocks.json",
                    )

    # --- events.json ---
    events_data = data.get("events.json")
    if events_data is not None:
        events = extract_list(events_data, ("events", "worldEvents"))
        if events is None:
            report.error("data-core", "events.json must be a list or contain an 'events' list")
        else:
            ev_ids = collect_unique_ids(events, ("id", "eventId"), "events", "data-core", report)
            report.stats["events"] = len(ev_ids)
            if len(events) < 25:
                report.error("data-core", f"events.json must have >= 25 events, found {len(events)}")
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
                        "data-core",
                        f"events.json '{eid}' missing required phase(s): {missing_phases}",
                    )

    return unlock_ids


def extract_item_id_from_ref(entry: Any) -> str | None:
    if isinstance(entry, str) and entry.strip():
        return entry.strip()
    if isinstance(entry, dict):
        for k in ("itemId", "id", "item"):
            v = entry.get(k)
            if isinstance(v, str) and v.strip():
                return v.strip()
    return None


def validate_economy_and_supply_graph(
    data: dict[str, Any],
    unlock_ids: set[str],
    asset_ids: set[str],
    report: ValidationReport,
) -> tuple[set[str], set[str]]:
    # --- items.json ---
    item_ids: set[str] = set()
    chains_in_items: set[str] = set()
    items_data = data.get("items.json")
    if items_data is not None:
        items = extract_list(items_data, ("items", "catalog"))
        if items is None:
            report.error("data-economy", "items.json must be a list or contain an 'items' list")
        else:
            item_ids = collect_unique_ids(items, ("id", "itemId"), "items", "data-economy", report)
            report.stats["items"] = len(item_ids)
            for item in items:
                if not isinstance(item, dict):
                    continue
                cid = item.get("chainId")
                if isinstance(cid, str) and cid.strip() and cid.strip().lower() not in {
                    "none",
                    "tool",
                    "tools",
                    "utility",
                    "misc",
                    "general",
                    "additive",
                    "additives",
                    "packaging",
                    "supply",
                    "supplies",
                }:
                    chains_in_items.add(cid.strip())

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
            report.error(
                "data-economy",
                "shops_suppliers.json must contain a 'shops' (or 'legalShops') list",
            )
        else:
            shop_ids = collect_unique_ids(
                shops, ("shopId", "id"), "shops_suppliers.shops", "data-economy", report
            )
            # Count legal shops (if shops list also mixes suppliers, filter by type/isLegal if present)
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
                report.error(
                    "data-economy",
                    f"shops_suppliers.json must have 17 legal shops, found {len(legal_shops)}",
                )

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
        locations = extract_list(
            loot_data, ("locations", "lootTables", "tables", "locationTypes")
        )
        if locations is None and isinstance(loot_data, dict):
            # Might be a dict keyed by location name
            locations = [
                {"id": k, **(v if isinstance(v, dict) else {"entries": v})}
                for k, v in loot_data.items()
                if not k.startswith("_") and k not in {"version", "schemaVersion"}
            ]
        if not locations:
            report.error("data-core", "loot_tables.json has no loot location types")
        else:
            loc_ids = collect_unique_ids(
                locations, ("id", "locationType", "locationId", "type"), "loot_tables", "data-core", report
            )
            report.stats["loot_location_types"] = len(loc_ids)
            if len(loc_ids) < 10:
                report.error(
                    "data-core",
                    f"loot_tables.json must have 10 loot location types, found {len(loc_ids)}",
                )
            for loc in locations:
                if not isinstance(loc, dict):
                    continue
                lid = get_id(loc, ("id", "locationType", "locationId", "type")) or "?"
                drops = (
                    loc.get("drops")
                    or loc.get("entries")
                    or loc.get("items")
                    or loc.get("loot")
                    or loc.get("table")
                    or []
                )
                if isinstance(drops, list):
                    for d in drops:
                        iid = extract_item_id_from_ref(d)
                        if iid:
                            loot_droppable_items.add(iid)
                            if item_ids and iid not in item_ids:
                                report.error(
                                    "data-core",
                                    f"loot_tables.json location '{lid}' references unknown itemId '{iid}' (not in items.json)",
                                )

    # --- recipes.json & Supply Graph ---
    recipe_produced_items: set[str] = set()
    recipe_edges: list[tuple[str, list[str], list[str]]] = []
    chains_in_recipes: set[str] = set()
    recipes_data = data.get("recipes.json")
    if recipes_data is not None:
        recipes = extract_list(recipes_data, ("recipes", "formulas"))
        if recipes is None:
            report.error("data-economy", "recipes.json must be a list or contain a 'recipes' list")
        else:
            rec_ids = collect_unique_ids(
                recipes, ("id", "recipeId"), "recipes", "data-economy", report
            )
            report.stats["recipes"] = len(rec_ids)

            # Check mixing rules
            mixing_rules = None
            if isinstance(recipes_data, dict):
                mixing_rules = (
                    recipes_data.get("mixingRules")
                    or recipes_data.get("mixingStationRules")
                    or recipes_data.get("mixing_rules")
                )
            if not mixing_rules:
                report.error(
                    "data-economy",
                    "recipes.json missing non-empty 'mixingRules' for Mixing Station",
                )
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

                in_ids: list[str] = []
                out_ids: list[str] = []
                for x in raw_in if isinstance(raw_in, list) else []:
                    iid = extract_item_id_from_ref(x)
                    if iid:
                        in_ids.append(iid)
                for x in raw_out if isinstance(raw_out, list) else []:
                    iid = extract_item_id_from_ref(x)
                    if iid:
                        out_ids.append(iid)
                        recipe_produced_items.add(iid)

                recipe_edges.append((rid, in_ids, out_ids))

            # Validate 11 production chains
            all_chains = chains_in_recipes | chains_in_items
            report.stats["production_chains"] = len(all_chains)
            if len(all_chains) < 11:
                report.error(
                    "data-economy",
                    f"Expected at least 11 production chains across items/recipes, found {len(all_chains)}: {sorted(all_chains)}",
                )

            # Supply Graph check:
            # 1) Every recipe input & output must exist in items.json
            # 2) Every recipe input must have at least 1 valid source (shop, loot, or recipe output)
            # 3) Reachability check from base sources (shop | loot) to ensure no dead-end cycles
            valid_sources = shop_sold_items | loot_droppable_items | recipe_produced_items
            for rid, in_ids, out_ids in recipe_edges:
                for iid in in_ids:
                    if item_ids and iid not in item_ids:
                        report.error(
                            "data-economy",
                            f"recipes.json '{rid}' input '{iid}' does not exist in items.json",
                        )
                    elif iid not in valid_sources:
                        report.error(
                            "data-economy",
                            f"Supply Graph orphan: recipes.json '{rid}' input '{iid}' has NO source (not in shops_suppliers.json, loot_tables.json, or recipe outputs)",
                        )
                for oid in out_ids:
                    if item_ids and oid not in item_ids:
                        report.error(
                            "data-economy",
                            f"recipes.json '{rid}' output '{oid}' does not exist in items.json",
                        )

            # Also check mixingRules additive items exist and are sourced
            if isinstance(mixing_rules, list):
                for idx, mr in enumerate(mixing_rules):
                    if not isinstance(mr, dict):
                        continue
                    add_id = (
                        mr.get("additiveItemId")
                        or mr.get("additiveId")
                        or mr.get("itemId")
                    )
                    if isinstance(add_id, str) and add_id.strip():
                        if item_ids and add_id not in item_ids:
                            report.error(
                                "data-economy",
                                f"recipes.json mixingRules[{idx}] additive '{add_id}' not in items.json",
                            )
                        elif add_id not in valid_sources:
                            report.error(
                                "data-economy",
                                f"Supply Graph orphan: mixingRules[{idx}] additive '{add_id}' has NO source",
                            )

            # BFS reachability from base sources (shop + loot)
            reachable = set(shop_sold_items | loot_droppable_items)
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
                            "data-economy",
                            f"Supply Graph cycle/unobtainable: recipes.json '{rid}' input '{iid}' cannot be reached from any shop or loot table",
                        )

    # --- machines.json ---
    machine_ids: set[str] = set()
    machines_data = data.get("machines.json")
    required_machine_fields = (
        "modelId",
        "inputs",
        "outputs",
        "power",
        "noise",
        "smell",
        "heat",
        "unlockRank",
        "unlockId",
    )
    if machines_data is not None:
        machines = extract_list(machines_data, ("machines", "equipment"))
        if machines is None:
            report.error("data-economy", "machines.json must be a list or contain a 'machines' list")
        else:
            machine_ids = collect_unique_ids(
                machines, ("id", "machineId"), "machines", "data-economy", report
            )
            report.stats["machines"] = len(machine_ids)
            if len(machines) < 100:
                report.error(
                    "data-economy",
                    f"machines.json must have >= 100 machines, found {len(machines)}",
                )
            for idx, m in enumerate(machines):
                if not isinstance(m, dict):
                    continue
                mid = get_id(m, ("id", "machineId")) or f"#{idx}"
                for field in required_machine_fields:
                    if field not in m or m[field] is None:
                        report.error(
                            "data-economy",
                            f"machines.json '{mid}' missing required field '{field}'",
                        )
                model_id = m.get("modelId")
                if isinstance(model_id, str) and model_id.strip():
                    if asset_ids and model_id not in asset_ids:
                        report.error(
                            "data-core",
                            f"machines.json '{mid}' modelId '{model_id}' not found in Contract/AssetRequests.csv",
                        )
                uid = m.get("unlockId")
                if isinstance(uid, str) and uid.strip() and unlock_ids and uid not in unlock_ids:
                    report.error(
                        "data-economy",
                        f"machines.json '{mid}' unlockId '{uid}' not found in unlocks.json",
                    )

    return item_ids, machine_ids


def validate_world_data(
    data: dict[str, Any],
    machine_ids: set[str],
    asset_ids: set[str],
    report: ValidationReport,
) -> None:
    # --- blackmarket.json & blackmarket_machines.json ---
    bm_data = data.get("blackmarket.json")
    if bm_data is not None:
        locs = extract_list(bm_data, ("locations", "mobileLocations", "sites"))
        if locs is None:
            report.error("data-world", "blackmarket.json missing 'locations' list")
        else:
            loc_ids = collect_unique_ids(
                locs, ("id", "locationId"), "blackmarket.locations", "data-world", report
            )
            report.stats["blackmarket_locations"] = len(loc_ids)
            if len(loc_ids) != 5:
                report.error(
                    "data-world",
                    f"blackmarket.json must have 5 mobile locations, found {len(loc_ids)}",
                )

    bm_mch_data = data.get("blackmarket_machines.json")
    if bm_mch_data is not None:
        listings = extract_list(bm_mch_data, ("listings", "machines", "blackMarketMachines", "entries"))
        if not listings:
            report.error("data-world", "blackmarket_machines.json has no machine listings")
        else:
            report.stats["blackmarket_machine_listings"] = len(listings)
            for idx, entry in enumerate(listings):
                if not isinstance(entry, dict):
                    continue
                mid = entry.get("machineId")
                if not isinstance(mid, str) or not mid.strip():
                    report.error(
                        "data-world",
                        f"blackmarket_machines.json[{idx}] missing 'machineId'",
                    )
                elif machine_ids and mid not in machine_ids:
                    report.error(
                        "data-world",
                        f"blackmarket_machines.json[{idx}] machineId '{mid}' does not exist in machines.json",
                    )

    # --- depots.json & orders.json ---
    depot_ids: set[str] = set()
    depots_data = data.get("depots.json")
    if depots_data is not None:
        depots = extract_list(depots_data, ("depots", "points"))
        if depots is None:
            report.error("data-world", "depots.json must be a list or contain a 'depots' list")
        else:
            depot_ids = collect_unique_ids(depots, ("id", "depotId"), "depots", "data-world", report)
            districts = {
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
            report.stats["depot_districts"] = len(districts)
            report.stats["depot_types"] = len(depot_types)
            if len(depot_ids) < 45:
                report.error("data-world", f"depots.json must have >= 45 depots, found {len(depot_ids)}")
            if len(districts) < 10:
                report.error("data-world", f"depots.json must cover 10 districts, found {len(districts)}")
            if len(depot_types) < 8:
                report.error("data-world", f"depots.json must cover all 8 depot types, found {len(depot_types)}")

    orders_data = data.get("orders.json")
    if orders_data is not None:
        # Recursively find every depot reference field in orders.json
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
                                    "data-world",
                                    f"orders.json {path}.{k} references unknown depot '{v}'",
                                )
                    elif kl in ("depotids", "paydepotids", "dropdepotids", "alloweddepots", "preferreddepots"):
                        if isinstance(v, list):
                            for elem in v:
                                if isinstance(elem, str) and elem.strip():
                                    depot_ref_count += 1
                                    if depot_ids and elem not in depot_ids:
                                        report.error(
                                            "data-world",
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
            report.error("data-world", "orders.json contains 0 depot references")

    # --- factions.json & faction_trade.json ---
    faction_ids: set[str] = set()
    factions_data = data.get("factions.json")
    if factions_data is not None:
        factions = extract_list(factions_data, ("factions",))
        if factions is None:
            report.error("data-world", "factions.json must be a list or contain a 'factions' list")
        else:
            faction_ids = collect_unique_ids(
                factions, ("id", "factionId"), "factions", "data-world", report
            )
            report.stats["factions"] = len(faction_ids)
            if len(faction_ids) != 7:
                report.error("data-world", f"factions.json must have 7 factions, found {len(faction_ids)}")

            # Check reputation range -100..+100 (either global or per-faction)
            rep_min = None
            rep_max = None
            if isinstance(factions_data, dict):
                rep_cfg = factions_data.get("reputationRange") or factions_data.get("reputationConfig") or {}
                if isinstance(rep_cfg, dict):
                    rep_min = rep_cfg.get("min")
                    rep_max = rep_cfg.get("max")
                elif isinstance(rep_cfg, list) and len(rep_cfg) == 2:
                    rep_min, rep_max = rep_cfg[0], rep_cfg[1]
            if rep_min is None and factions:
                sample = factions[0] if isinstance(factions[0], dict) else {}
                rep_min = sample.get("reputationMin", sample.get("minReputation"))
                rep_max = sample.get("reputationMax", sample.get("maxReputation"))
            if rep_min is not None and rep_max is not None:
                if rep_min != -100 or rep_max != 100:
                    report.error(
                        "data-world",
                        f"factions.json reputation range must be -100..+100, found {rep_min}..{rep_max}",
                    )

            # Check dominoMatrix (either top-level or per-faction)
            domino_checked = 0
            if isinstance(factions_data, dict) and isinstance(factions_data.get("dominoMatrix"), dict):
                dm = factions_data["dominoMatrix"]
                for src, targets in dm.items():
                    if src not in faction_ids:
                        report.error("data-world", f"factions.json dominoMatrix unknown source faction '{src}'")
                    if isinstance(targets, dict):
                        for tgt in targets.keys():
                            domino_checked += 1
                            if tgt not in faction_ids:
                                report.error(
                                    "data-world",
                                    f"factions.json dominoMatrix['{src}'] references unknown faction '{tgt}'",
                                )
            for fac in factions:
                if not isinstance(fac, dict):
                    continue
                fid = get_id(fac, ("id", "factionId")) or "?"
                dm = fac.get("dominoMatrix") or fac.get("dominoEffects") or fac.get("relations")
                if isinstance(dm, dict):
                    for tgt in dm.keys():
                        domino_checked += 1
                        if tgt not in faction_ids:
                            report.error(
                                "data-world",
                                f"factions.json '{fid}' dominoMatrix references unknown faction '{tgt}'",
                            )
            if domino_checked == 0:
                report.error("data-world", "factions.json missing dominoMatrix entries")

    ft_data = data.get("faction_trade.json")
    if ft_data is not None:
        trade_types = extract_list(ft_data, ("tradeTypes", "dealTypes", "types"))
        if trade_types is None:
            report.error("data-world", "faction_trade.json missing 'tradeTypes' or 'dealTypes' list")
        else:
            tt_ids: set[str] = set()
            for t in trade_types:
                if isinstance(t, str) and t.strip():
                    tt_ids.add(t.strip())
                elif isinstance(t, dict):
                    tid = get_id(t, ("id", "type", "dealType", "tradeType"))
                    if tid:
                        tt_ids.add(tid)
            report.stats["faction_trade_types"] = len(tt_ids)
            if len(tt_ids) < 10:
                report.error(
                    "data-world",
                    f"faction_trade.json must have 10 trade types, found {len(tt_ids)}",
                )

        # Validate any factionId referenced in faction_trade.json
        def walk_ft(node: Any, path: str) -> None:
            if isinstance(node, dict):
                for k, v in node.items():
                    if k == "factionId" and isinstance(v, str) and v.strip():
                        if faction_ids and v not in faction_ids:
                            report.error(
                                "data-world",
                                f"faction_trade.json {path}.factionId references unknown faction '{v}'",
                            )
                    else:
                        walk_ft(v, f"{path}.{k}")
            elif isinstance(node, list):
                for i, elem in enumerate(node):
                    walk_ft(elem, f"{path}[{i}]")

        walk_ft(ft_data, "faction_trade")

    # --- special_npcs.json & npc_houses_schedules.json ---
    door_ids: set[str] = set()
    houses_data = data.get("npc_houses_schedules.json")
    if houses_data is not None:
        houses = extract_list(houses_data, ("houses", "doors", "schedules", "npcHouses", "entries"))
        if houses is None:
            report.error(
                "data-world",
                "npc_houses_schedules.json must be a list or contain a 'houses'/'doors'/'schedules' list",
            )
        else:
            door_ids = collect_unique_ids(
                houses, ("homeDoorId", "doorId", "id"), "npc_houses_schedules", "data-world", report
            )
            report.stats["npc_home_doors"] = len(door_ids)

    npcs_data = data.get("special_npcs.json")
    if npcs_data is not None:
        npcs = extract_list(npcs_data, ("npcs", "specialNpcs", "characters"))
        if npcs is None:
            report.error("data-world", "special_npcs.json must be a list or contain an 'npcs' list")
        else:
            npc_ids = collect_unique_ids(npcs, ("id", "npcId"), "special_npcs", "data-world", report)
            report.stats["special_npcs"] = len(npc_ids)
            found_themes: set[str] = set()
            for idx, npc in enumerate(npcs):
                if not isinstance(npc, dict):
                    continue
                nid = get_id(npc, ("id", "npcId")) or f"#{idx}"
                theme = npc.get("uiThemeId")
                if not isinstance(theme, str) or not theme.strip():
                    report.error("data-world", f"special_npcs.json '{nid}' missing 'uiThemeId'")
                else:
                    found_themes.add(theme.strip())

                if not npc.get("visualPreset"):
                    report.error("data-world", f"special_npcs.json '{nid}' missing 'visualPreset'")

                mid = npc.get("modelId")
                if not isinstance(mid, str) or not mid.strip():
                    report.error("data-world", f"special_npcs.json '{nid}' missing 'modelId'")
                elif asset_ids and mid not in asset_ids:
                    report.error(
                        "data-core",
                        f"special_npcs.json '{nid}' modelId '{mid}' not found in AssetRequests.csv",
                    )

                pid = npc.get("portraitIconId")
                if not isinstance(pid, str) or not pid.strip():
                    report.error("data-world", f"special_npcs.json '{nid}' missing 'portraitIconId'")
                elif asset_ids and pid not in asset_ids:
                    report.error(
                        "data-core",
                        f"special_npcs.json '{nid}' portraitIconId '{pid}' not found in AssetRequests.csv",
                    )

                hdid = npc.get("homeDoorId")
                if not isinstance(hdid, str) or not hdid.strip():
                    report.error("data-world", f"special_npcs.json '{nid}' missing 'homeDoorId'")
                elif door_ids and hdid not in door_ids:
                    report.error(
                        "data-world",
                        f"special_npcs.json '{nid}' homeDoorId '{hdid}' not found in npc_houses_schedules.json",
                    )

            missing_themes = REQUIRED_SPECIAL_UI_THEMES - found_themes
            if missing_themes:
                report.error(
                    "data-world",
                    f"special_npcs.json missing required Special NPC UI theme(s): {sorted(missing_themes)}",
                )

    # --- workers.json, hiring_channels.json, message_templates.json ---
    channel_ids: set[str] = set()
    hc_data = data.get("hiring_channels.json")
    if hc_data is not None:
        channels = extract_list(hc_data, ("channels", "hiringChannels"))
        if channels is None:
            report.error(
                "data-world",
                "hiring_channels.json must be a list or contain a 'channels'/'hiringChannels' list",
            )
        else:
            channel_ids = collect_unique_ids(
                channels, ("id", "channelId"), "hiring_channels", "data-world", report
            )
            report.stats["hiring_channels"] = len(channel_ids)
            if len(channel_ids) != 6:
                report.error(
                    "data-world",
                    f"hiring_channels.json must have 6 hiring channels, found {len(channel_ids)}",
                )

    workers_data = data.get("workers.json")
    if workers_data is not None:
        roles = extract_list(workers_data, ("roles", "workerRoles", "workers"))
        variants = (
            extract_list(workers_data, ("visualVariants", "variants", "models", "workerVariants"))
            if isinstance(workers_data, dict)
            else None
        )
        if roles is None:
            report.error("data-world", "workers.json missing 'roles' list")
        else:
            role_ids = collect_unique_ids(roles, ("id", "roleId"), "workers.roles", "data-world", report)
            report.stats["worker_roles"] = len(role_ids)
            if len(role_ids) != 14:
                report.error("data-world", f"workers.json must have 14 worker roles, found {len(role_ids)}")
            for idx, r in enumerate(roles):
                if not isinstance(r, dict):
                    continue
                rid = get_id(r, ("id", "roleId")) or f"#{idx}"
                hcs = r.get("hiringChannels") or r.get("hiringChannelIds") or r.get("channels") or []
                if not isinstance(hcs, list) or len(hcs) < 1:
                    report.error(
                        "data-world",
                        f"workers.json role '{rid}' must have >= 1 hiring channel",
                    )
                else:
                    for ch in hcs:
                        cid = ch if isinstance(ch, str) else get_id(ch, ("id", "channelId"))
                        if not cid or (channel_ids and cid not in channel_ids):
                            report.error(
                                "data-world",
                                f"workers.json role '{rid}' references unknown hiring channel '{cid}'",
                            )

        if variants is None:
            report.error("data-world", "workers.json missing 'visualVariants' list (20 variants)")
        else:
            report.stats["worker_visual_variants"] = len(variants)
            if len(variants) < 20:
                report.error(
                    "data-world",
                    f"workers.json must have 20 worker visual variants, found {len(variants)}",
                )

    mt_data = data.get("message_templates.json")
    if mt_data is not None:
        templates = extract_list(mt_data, ("templates", "messageTemplates", "messages"))
        if not templates:
            report.error("data-world", "message_templates.json has no message templates")
        else:
            mt_ids = collect_unique_ids(
                templates, ("id", "templateId"), "message_templates", "data-world", report
            )
            report.stats["message_templates"] = len(mt_ids)
            for idx, t in enumerate(templates):
                if not isinstance(t, dict):
                    continue
                tid = get_id(t, ("id", "templateId")) or f"#{idx}"
                qrs = t.get("quickReplies") or t.get("replies") or t.get("options")
                if not isinstance(qrs, list) or not (2 <= len(qrs) <= 4):
                    cnt = len(qrs) if isinstance(qrs, list) else 0
                    report.error(
                        "data-world",
                        f"message_templates.json '{tid}' must have 2-4 quick replies, found {cnt}",
                    )


def validate_global_asset_refs_and_localization(
    data: dict[str, Any], asset_ids: set[str], report: ValidationReport
) -> None:
    # 1) Cross-check ALL asset reference fields across ALL JSON files against AssetRequests.csv
    referenced_assets: set[str] = set()
    missing_assets: list[tuple[str, str, str]] = []

    # 2) Collect ALL *Key localization fields across ALL non-localization JSON files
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

    # Deduplicate missing asset errors by asset ID so report stays readable
    seen_missing_assets: set[str] = set()
    for fname, loc, aid in missing_assets:
        if aid not in seen_missing_assets:
            seen_missing_assets.add(aid)
            report.error(
                "data-core",
                f"Asset ID '{aid}' referenced at {loc} is missing from Contract/AssetRequests.csv",
            )

    # Validate localization_vi.json and localization_en.json
    loc_vi_raw = data.get("localization_vi.json")
    loc_en_raw = data.get("localization_en.json")

    def normalize_loc(raw: Any, fname: str) -> dict[str, str]:
        if not isinstance(raw, dict):
            report.error("data-core", f"{fname} must be a JSON object")
            return {}
        # Support flat {key: str} or {"strings": {key: str}} / {"entries": {key: str}}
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
                report.error("data-core", f"{fname} key '{k}' has empty or non-string value")
            else:
                result[k] = v
        return result

    loc_vi = normalize_loc(loc_vi_raw, "localization_vi.json") if loc_vi_raw is not None else {}
    loc_en = normalize_loc(loc_en_raw, "localization_en.json") if loc_en_raw is not None else {}

    report.stats["localization_vi_keys"] = len(loc_vi)
    report.stats["localization_en_keys"] = len(loc_en)

    missing_vi = sorted(k for k in referenced_loc_keys if k not in loc_vi)
    missing_en = sorted(k for k in referenced_loc_keys if k not in loc_en)

    for k in missing_vi[:50]:
        report.error(
            "data-core",
            f"localization_vi.json missing key '{k}' (used at {referenced_loc_keys[k][0]})",
        )
    if len(missing_vi) > 50:
        report.error(
            "data-core",
            f"localization_vi.json missing {len(missing_vi) - 50} more keys (total missing: {len(missing_vi)})",
        )

    for k in missing_en[:50]:
        report.error(
            "data-core",
            f"localization_en.json missing key '{k}' (used at {referenced_loc_keys[k][0]})",
        )
    if len(missing_en) > 50:
        report.error(
            "data-core",
            f"localization_en.json missing {len(missing_en) - 50} more keys (total missing: {len(missing_en)})",
        )

    # Check parity between vi and en
    only_in_vi = sorted(set(loc_vi.keys()) - set(loc_en.keys()))
    only_in_en = sorted(set(loc_en.keys()) - set(loc_vi.keys()))
    if only_in_vi:
        report.error(
            "data-core",
            f"localization_en.json missing {len(only_in_vi)} key(s) present in localization_vi.json (e.g. {only_in_vi[:5]})",
        )
    if only_in_en:
        report.error(
            "data-core",
            f"localization_vi.json missing {len(only_in_en)} key(s) present in localization_en.json (e.g. {only_in_en[:5]})",
        )


def main() -> int:
    parser = argparse.ArgumentParser(description="Validate Vide_coding Phase 1 & 2 Data Contract")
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

    unlock_ids = validate_notifications_unlocks_apps_events(data, asset_ids, report)
    _item_ids, machine_ids = validate_economy_and_supply_graph(
        data, unlock_ids, asset_ids, report
    )
    validate_world_data(data, machine_ids, asset_ids, report)
    validate_global_asset_refs_and_localization(data, asset_ids, report)

    report.print_summary()
    return 0 if (not report.errors and not report.warnings) else 1


if __name__ == "__main__":
    sys.exit(main())
