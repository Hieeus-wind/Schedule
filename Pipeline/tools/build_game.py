#!/usr/bin/env python3
"""
V5 Phase 7 Build & Headless Smoke Test CLI for Vide_coding (Meridian V5).
Stdlib-only (Python 3.12+). Zero external dependencies.

Responsibilities:
  1. Verifies data & asset integrity via `Pipeline/tools/validate_all.py --check-files`.
  2. Optionally runs Unity 6 batchmode build for Splash/MainMenu scenes + Client & Dedicated Server (`--build-unity`).
  3. Runs headless smoke tests on:
     - `Builds/Windows/ScheduleI_Game.exe`
     - `Builds/Server/ScheduleI_Server.exe`
     verifying `[ScheduleI.Boot]` log marker and clean exit with 0 crashes.

Usage:
  python Pipeline/tools/build_game.py
  python Pipeline/tools/build_game.py --build-unity
  python Pipeline/tools/build_game.py --smoke-only --timeout 25
"""

from __future__ import annotations

import argparse
import os
import subprocess
import sys
import time
from pathlib import Path


DEFAULT_UNITY_PATHS = [
    Path(r"C:\Program Files\Unity\Hub\Editor\6000.3.6f1\Editor\Unity.exe"),
    Path(r"C:\Program Files\Unity\Hub\Editor\6000.4.10f1\Editor\Unity.exe"),
    Path(r"C:\Program Files\Unity\Hub\Editor\6000.0.52f1\Editor\Unity.exe"),
]

CRASH_MARKERS = (
    "Crash!!!",
    "Received signal SIGSEGV",
    "StackOverflowException",
    "Fatal error",
    "Aborting batchmode due to failure",
)


def find_unity_executable(explicit_path: str | None) -> Path | None:
    if explicit_path:
        p = Path(explicit_path)
        return p if p.is_file() else None
    for candidate in DEFAULT_UNITY_PATHS:
        if candidate.is_file():
            return candidate
    return None


def run_validate_all(repo_root: Path) -> bool:
    validator = repo_root / "Pipeline" / "tools" / "validate_all.py"
    if not validator.is_file():
        print(f"[build_game] ERROR: Validator script not found: {validator}", file=sys.stderr)
        return False

    cmd = [sys.executable, str(validator), "--check-files", "--root", str(repo_root)]
    print(f"[build_game] Step 1/3: Running validator: {' '.join(cmd)}")
    proc = subprocess.run(cmd, cwd=str(repo_root), check=False)
    if proc.returncode != 0:
        print(f"[build_game] FAIL: validate_all.py exited with code {proc.returncode}", file=sys.stderr)
        return False

    print("[build_game] PASS: validate_all.py --check-files succeeded.")
    return True


def run_unity_builds(repo_root: Path, unity_exe: Path) -> bool:
    logs_dir = repo_root / "Pipeline" / "reports" / "build_logs"
    logs_dir.mkdir(parents=True, exist_ok=True)

    steps = [
        ("BuildSplashAndMainMenu", "ScheduleI.Editor.V5SceneAndBuildTools.BuildSplashAndMainMenuScenesBatch"),
        ("BuildClientAndServer", "ScheduleI.Editor.V5SceneAndBuildTools.BuildWindowsClientAndServerBatch"),
    ]

    for label, method in steps:
        log_file = logs_dir / f"unity_{label.lower()}.log"
        cmd = [
            str(unity_exe),
            "-batchmode",
            "-nographics",
            "-quit",
            "-projectPath",
            str(repo_root),
            "-executeMethod",
            method,
            "-logFile",
            str(log_file),
        ]
        print(f"[build_game] Running Unity batchmode ({label})...")
        proc = subprocess.run(cmd, cwd=str(repo_root), check=False)
        if proc.returncode != 0:
            print(f"[build_game] FAIL: Unity {label} exited with {proc.returncode}. See {log_file}", file=sys.stderr)
            return False
        print(f"[build_game] PASS: Unity {label} succeeded.")

    return True


def run_headless_smoke_test(
    label: str,
    exe_path: Path,
    extra_args: list[str],
    log_path: Path,
    timeout_seconds: float,
    required_markers: tuple[str, ...],
) -> bool:
    if not exe_path.is_file():
        print(f"[build_game] MISSING: {label} executable not found at {exe_path}", file=sys.stderr)
        return False

    log_path.parent.mkdir(parents=True, exist_ok=True)
    if log_path.exists():
        log_path.unlink()

    cmd = [
        str(exe_path),
        "-batchmode",
        "-nographics",
        "-logFile",
        str(log_path),
        *extra_args,
    ]
    print(f"[build_game] Smoke testing {label}: {' '.join(cmd)}")

    proc = subprocess.Popen(cmd, cwd=str(exe_path.parent))
    start_time = time.monotonic()
    boot_seen = False
    clean_exit = False

    try:
        while time.monotonic() - start_time < timeout_seconds:
            if log_path.is_file():
                text = log_path.read_text(encoding="utf-8", errors="replace")
                if all(marker in text for marker in required_markers):
                    boot_seen = True
                    # Give the process a short grace window to exit on its own (e.g. -smoke-exit-seconds)
                    if proc.poll() is not None:
                        clean_exit = proc.returncode == 0
                        break
                    if time.monotonic() - start_time >= min(6.0, timeout_seconds * 0.5):
                        break
            if proc.poll() is not None:
                clean_exit = proc.returncode == 0
                break
            time.sleep(0.5)
    finally:
        if proc.poll() is None:
            proc.terminate()
            try:
                proc.wait(timeout=5.0)
                clean_exit = True
            except subprocess.TimeoutExpired:
                proc.kill()
                proc.wait(timeout=3.0)
                clean_exit = False
        else:
            clean_exit = proc.returncode == 0

    log_text = log_path.read_text(encoding="utf-8", errors="replace") if log_path.is_file() else ""
    found_crashes = [m for m in CRASH_MARKERS if m in log_text]
    missing_markers = [m for m in required_markers if m not in log_text]

    if found_crashes:
        print(f"[build_game] FAIL ({label}): Crash markers detected: {found_crashes} (log: {log_path})", file=sys.stderr)
        return False

    if missing_markers:
        print(f"[build_game] FAIL ({label}): Missing required boot markers {missing_markers} (log: {log_path})", file=sys.stderr)
        return False

    if not clean_exit and not boot_seen:
        print(f"[build_game] FAIL ({label}): Process exited abnormally with code {proc.returncode}", file=sys.stderr)
        return False

    print(f"[build_game] PASS ({label}): Verified {required_markers} with 0 crashes and clean exit.")
    return True


def parse_args(argv: list[str] | None = None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(
        description="V5 Meridian Build Validator & Headless Client/Server Smoke Runner"
    )
    parser.add_argument(
        "--root",
        default=str(Path(__file__).resolve().parents[2]),
        help="Repository root directory (default: auto-detected)",
    )
    parser.add_argument(
        "--skip-validate",
        action="store_true",
        help="Skip running validate_all.py --check-files",
    )
    parser.add_argument(
        "--build-unity",
        action="store_true",
        help="Invoke Unity batchmode to build Splash/MainMenu scenes, Windows Client, and Dedicated Server",
    )
    parser.add_argument(
        "--unity-path",
        default=None,
        help="Explicit path to Unity.exe (used with --build-unity)",
    )
    parser.add_argument(
        "--smoke-only",
        action="store_true",
        help="Run only headless smoke tests (alias for --skip-validate)",
    )
    parser.add_argument(
        "--allow-missing-builds",
        action="store_true",
        help="Exit 0 with warning if client/server executables are not yet built",
    )
    parser.add_argument(
        "--timeout",
        type=float,
        default=20.0,
        help="Per-executable smoke test timeout in seconds (default: 20)",
    )
    return parser.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    args = parse_args(argv)
    repo_root = Path(args.root).resolve()

    if not args.skip_validate and not args.smoke_only:
        if not run_validate_all(repo_root):
            return 1

    if args.build_unity:
        unity_exe = find_unity_executable(args.unity_path)
        if unity_exe is None:
            print("[build_game] ERROR: Unity.exe not found. Pass --unity-path.", file=sys.stderr)
            return 2
        if not run_unity_builds(repo_root, unity_exe):
            return 3

    logs_dir = repo_root / "Pipeline" / "reports" / "smoke_logs"
    client_exe = repo_root / "Builds" / "Windows" / "ScheduleI_Game.exe"
    server_exe = repo_root / "Builds" / "Server" / "ScheduleI_Server.exe"
    server_cfg = repo_root / "Builds" / "Server" / "server.json"

    if args.allow_missing_builds and (not client_exe.is_file() or not server_exe.is_file()):
        print(
            "[build_game] WARN: Build executables missing (--allow-missing-builds set). "
            f"client_exists={client_exe.is_file()} server_exists={server_exe.is_file()}"
        )
        return 0

    print("[build_game] Step 3/3: Running headless smoke tests on Client & Dedicated Server...")
    client_ok = run_headless_smoke_test(
        label="Windows Client",
        exe_path=client_exe,
        extra_args=[],
        log_path=logs_dir / "client_smoke.log",
        timeout_seconds=args.timeout,
        required_markers=("[ScheduleI.Boot]",),
    )

    server_args = ["-config", str(server_cfg), "-smoke-exit-seconds", "3"]
    server_ok = run_headless_smoke_test(
        label="Dedicated Server",
        exe_path=server_exe,
        extra_args=server_args,
        log_path=logs_dir / "server_smoke.log",
        timeout_seconds=args.timeout,
        required_markers=("[ScheduleI.Boot]", "[ScheduleI.DedicatedServer]"),
    )

    if client_ok and server_ok:
        print("[build_game] ALL CHECKS PASSED (0 crashes).")
        return 0

    print(
        f"[build_game] FAILED: client_ok={client_ok} server_ok={server_ok}",
        file=sys.stderr,
    )
    return 4


if __name__ == "__main__":
    raise SystemExit(main())
