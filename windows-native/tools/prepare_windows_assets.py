#!/usr/bin/env python3
"""Copy the same offline website payload used by Android and create the Windows icon."""
from __future__ import annotations

import re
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

    # WebView2's virtual-host folder mapping is a static-file mapper. The Android
    # AssetLoader/browser route accepts "apps/name/" as an app index route, but
    # Windows must request the exact file to avoid the Chromium directory error.
    app_config = WINDOWS_WWW / "js" / "config.js"
    if not app_config.is_file():
        raise SystemExit("O pacote Android não contém js/config.js.")
    config_text = app_config.read_text(encoding="utf-8")
    route_pattern = re.compile(r"""(\burl\s*:\s*['"])(apps/[^'"]+)(['"])""")
    rewritten_routes = 0

    def use_explicit_app_index(match: re.Match[str]) -> str:
        nonlocal rewritten_routes
        route = match.group(2)
        path, separator, query = route.partition("?")
        if path.endswith("/"):
            path += "index.html"
            rewritten_routes += 1
        return match.group(1) + path + (separator + query if separator else "") + match.group(3)

    config_text = route_pattern.sub(use_explicit_app_index, config_text)
    if rewritten_routes < 6:
        raise SystemExit(
            f"Poucas URLs de aplicativos puderam ser convertidas para index.html: {rewritten_routes}."
        )
    app_config.write_text(config_text, encoding="utf-8")
    print(f"[Windows] {rewritten_routes} rotas de aplicativos convertidas para index.html explícito.")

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
    print("[Windows] pacote HTML, JavaScript, CSS e mídia espelhado do payload Android mais recente.")


if __name__ == "__main__":
    main()