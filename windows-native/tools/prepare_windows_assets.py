#!/usr/bin/env python3
"""Copy the same offline website payload used by Android and create the Windows icon."""
from __future__ import annotations

import shutil
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
ANDROID_TOOLS = ROOT / "android-native" / "tools"
ANDROID_WWW = ROOT / "android-native" / "app" / "src" / "main" / "assets" / "www"
WINDOWS_ASSETS = ROOT / "windows-native" / "app" / "Assets"
WINDOWS_WWW = WINDOWS_ASSETS / "www"


def main() -> None:
    required = (
        ANDROID_WWW / "index.html",
        ANDROID_WWW / "offline.html",
        ANDROID_WWW / "js" / "main.js",
        ANDROID_WWW / "js" / "engine.js",
        ANDROID_WWW / "css" / "tokens.css",
    )
    missing = [str(path.relative_to(ROOT)) for path in required if not path.is_file()]
    if missing:
        raise SystemExit("A preparação offline do Android não terminou. Arquivos ausentes: " + ", ".join(missing))

    WINDOWS_ASSETS.mkdir(parents=True, exist_ok=True)
    if WINDOWS_WWW.exists():
        shutil.rmtree(WINDOWS_WWW)
    shutil.copytree(ANDROID_WWW, WINDOWS_WWW)

    sys.path.insert(0, str(ANDROID_TOOLS))
    from make_icons import load_master

    icon = load_master()
    icon_path = WINDOWS_ASSETS / "Algorithomus.ico"
    icon.save(
        icon_path,
        format="ICO",
        sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)],
    )

    files = [path for path in WINDOWS_WWW.rglob("*") if path.is_file()]
    total_bytes = sum(path.stat().st_size for path in files)
    if len(files) < 10 or total_bytes < 1_000_000:
        raise SystemExit(f"Payload Windows inesperado: {len(files)} arquivos e {total_bytes} bytes.")

    print(f"[Windows] cópia offline: {len(files)} arquivos, {total_bytes} bytes.")
    print(f"[Windows] ícone oficial gerado: {icon_path}")
    print("[Windows] pacote de HTML, JavaScript, CSS e mídia espelhado do payload Android mais recente.")


if __name__ == "__main__":
    main()