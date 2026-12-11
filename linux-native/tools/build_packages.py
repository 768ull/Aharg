#!/usr/bin/env python3
from __future__ import annotations

import argparse
import hashlib
import json
import shutil
import subprocess
import tarfile
import zipfile
from pathlib import Path

APPS = (
    "calculadora", "cobrinha", "configuracoes", "galeria", "mensagens",
    "sem-nome", "telefone", "tetris", "y",
)


def digest(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def write_text(path: Path, content: str, executable: bool = False) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(content, encoding="utf-8")
    if executable:
        path.chmod(0o755)


def inject_before_body(html_path: Path, addition: str) -> None:
    content = html_path.read_text(encoding="utf-8")
    if addition.strip() in content:
        return
    marker = "</body>"
    position = content.lower().rfind(marker)
    if position >= 0:
        content = content[:position] + addition + "\n" + content[position:]
    else:
        content += "\n" + addition + "\n"
    html_path.write_text(content, encoding="utf-8")


def make_icons(root: Path, site: Path) -> dict:
    from PIL import Image

    import sys
    sys.path.insert(0, str(root / "android-native" / "tools"))
    import make_icons

    master = make_icons.load_master()
    icon_dir = site / "assets" / "desktop-icons"
    icon_dir.mkdir(parents=True, exist_ok=True)
    outputs = []
    for size in (192, 512):
        image = master.resize((size, size), Image.Resampling.LANCZOS)
        target = icon_dir / f"algorithomus-{size}.png"
        image.save(target, format="PNG", optimize=True)
        outputs.append(target.relative_to(site).as_posix())
    return {"iconSource": "android-native official artwork master", "icons": outputs}


def prepare_site(root: Path, source_site: Path, destination: Path, version: str) -> dict:
    required = (
        "index.html", "js/main.js", "js/engine.js", "css/tokens.css",
        *[f"apps/{app}/index.html" for app in APPS],
    )
    missing = [item for item in required if not (source_site / item).is_file()]
    if missing:
        raise SystemExit("O payload do Aharg está incompleto: " + ", ".join(missing))

    if destination.exists():
        shutil.rmtree(destination)
    shutil.copytree(source_site, destination)

    support_source = root / "android-native" / "app" / "src" / "googlebook" / "assets"
    support_files = ("googlebook-desktop.js", "googlebook-gamepad.js")
    support_dir = destination / "assets" / "desktop-support"
    support_dir.mkdir(parents=True, exist_ok=True)
    for filename in support_files:
        src = support_source / filename
        if not src.is_file():
            raise SystemExit("Script desktop Googlebook ausente: " + str(src))
        shutil.copy2(src, support_dir / filename)

    root_scripts = (
        '<script src="/assets/desktop-support/googlebook-desktop.js?v=' + version + '"></script>\n'
        '<script src="/assets/desktop-support/googlebook-gamepad.js?v=' + version + '"></script>'
    )
    inject_before_body(destination / "index.html", root_scripts)

    injected_app_pages = []
    gamepad_script = '<script src="/assets/desktop-support/googlebook-gamepad.js?v=' + version + '"></script>'
    for app in APPS:
        for html in sorted((destination / "apps" / app).rglob("*.html")):
            inject_before_body(html, gamepad_script)
            injected_app_pages.append(html.relative_to(destination).as_posix())

    icons = make_icons(root, destination)
    manifest = {
        "id": "/",
        "name": "Algorithomus",
        "short_name": "Algorithomus",
        "description": "Simulador original Algorithomus para Linux e Chrome OS.",
        "start_url": "/",
        "scope": "/",
        "display": "standalone",
        "display_override": ["standalone", "minimal-ui"],
        "orientation": "any",
        "background_color": "#050506",
        "theme_color": "#050506",
        "categories": ["games", "entertainment"],
        "icons": [
            {"src": "/" + icons["icons"][0], "sizes": "192x192", "type": "image/png", "purpose": "any"},
            {"src": "/" + icons["icons"][1], "sizes": "512x512", "type": "image/png", "purpose": "any maskable"},
        ],
    }
    (destination / "manifest.webmanifest").write_text(
        json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8"
    )

    html_path = destination / "index.html"
    html = html_path.read_text(encoding="utf-8")
    pwa_head = (
        '\n<link rel="manifest" href="/manifest.webmanifest">\n'
        '<meta name="theme-color" content="#050506">\n'
        '<meta name="mobile-web-app-capable" content="yes">\n'
        '<meta name="apple-mobile-web-app-capable" content="yes">\n'
        '<meta name="apple-mobile-web-app-title" content="Algorithomus">\n'
        '<link rel="icon" href="/' + icons["icons"][0] + '" sizes="192x192">\n'
    )
    if "rel=\"manifest\"" not in html and "rel='manifest'" not in html:
        head_end = html.lower().rfind("</head>")
        if head_end < 0:
            raise SystemExit("A página principal do Aharg não contém </head>.")
        html = html[:head_end] + pwa_head + html[head_end:]

    sw_register = (
        '\n<script>\n'
        'if ("serviceWorker" in navigator) {\n'
        '  window.addEventListener("load", function () {\n'
        '    navigator.serviceWorker.register("/sw.js", {scope: "/"})'
        '.catch(function (error) { console.warn("Algorithomus PWA cache:", error); });\n'
        '  });\n'
        '}\n'
        '</script>\n'
    )
    if "navigator.serviceWorker.register" not in html:
        body_end = html.lower().rfind("</body>")
        html = html[:body_end] + sw_register + html[body_end:] if body_end >= 0 else html + sw_register
    html_path.write_text(html, encoding="utf-8")

    (destination / "offline.html").write_text(
        """<!doctype html><html lang="pt-BR"><meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>Algorithomus sem conexão</title>
<style>body{margin:0;min-height:100vh;display:grid;place-items:center;background:#050506;color:#fff;font:16px system-ui}
main{max-width:34rem;padding:2rem;text-align:center}button{padding:.8rem 1.2rem;border:0;border-radius:.8rem;font:inherit}</style>
<main><h1>Algorithomus</h1><p>A página solicitada não está no cache local.</p>
<p>Reconecte à internet e tente novamente.</p><button onclick="location.reload()">Tentar novamente</button></main></html>
""",
        encoding="utf-8",
    )

    precache_paths = [
        "/" + item.relative_to(destination).as_posix()
        for item in sorted(destination.rglob("*"))
        if item.is_file() and item.name != "sw.js"
    ]
    cache_name = "algorithomus-aharg-" + version
    precache_json = json.dumps(precache_paths, ensure_ascii=False)
    service_worker = r"""/* Algorithomus Aharg desktop PWA — __CACHE_NAME__. */
const CACHE_NAME = "__CACHE_NAME__";
const PRECACHE_URLS = __PRECACHE_PATHS__;

self.addEventListener("install", event => {
  event.waitUntil((async () => {
    const cache = await caches.open(CACHE_NAME);
    await Promise.allSettled(PRECACHE_URLS.map(url => cache.add(url)));
    await self.skipWaiting();
  })());
});

self.addEventListener("activate", event => {
  event.waitUntil((async () => {
    const keys = await caches.keys();
    await Promise.all(keys
      .filter(key => key.startsWith("algorithomus-aharg-") && key !== CACHE_NAME)
      .map(key => caches.delete(key)));
    await self.clients.claim();
  })());
});

self.addEventListener("fetch", event => {
  const request = event.request;
  if (request.method !== "GET") return;
  const url = new URL(request.url);
  if (url.origin !== self.location.origin) return;
  if (url.pathname === "/healthz" || url.pathname === "/api" || url.pathname.startsWith("/api/")) return;

  event.respondWith((async () => {
    const cache = await caches.open(CACHE_NAME);
    const lookup = new URL(request.url);
    if (lookup.pathname.endsWith("/")) lookup.pathname += "index.html";
    const cached = await cache.match(lookup.toString(), {ignoreSearch: true});
    const network = fetch(request).then(response => {
      if (response && response.ok && response.type === "basic") {
        cache.put(request, response.clone()).catch(() => {});
      }
      return response;
    });
    if (cached) {
      event.waitUntil(network.catch(() => undefined));
      return cached;
    }
    try {
      return await network;
    } catch (error) {
      if (request.mode === "navigate") {
        return (await cache.match("/offline.html")) || new Response("Sem conexão.", {
          status: 503, headers: {"Content-Type":"text/plain; charset=utf-8"}
        });
      }
      throw error;
    }
  })());
});
"""
    service_worker = service_worker.replace("__CACHE_NAME__", cache_name)
    service_worker = service_worker.replace("__PRECACHE_PATHS__", precache_json)
    (destination / "sw.js").write_text(service_worker, encoding="utf-8")

    files = [item for item in destination.rglob("*") if item.is_file()]
    return {
        "sourceSite": str(source_site),
        "siteFiles": len(files),
        "siteBytes": sum(item.stat().st_size for item in files),
        "requiredApps": list(APPS),
        "desktopScripts": list(support_files),
        "desktopInjectedAppPages": injected_app_pages,
        "pwaManifest": "manifest.webmanifest",
        "serviceWorker": "sw.js",
        "precacheFiles": len(precache_paths),
        "precachePaths": precache_paths,
        **icons,
    }


def write_runtime(destination: Path, site: Path, server: Path, launcher: Path, readme: str) -> None:
    destination.mkdir(parents=True, exist_ok=True)
    shutil.copytree(site, destination / "www")
    shutil.copy2(server, destination / "server.mjs")
    shutil.copy2(launcher, destination / "launch.sh")
    (destination / "launch.sh").chmod(0o755)
    write_text(destination / "README.txt", readme)


def build_deb(work: Path, out: Path, version: str, site: Path, server: Path, launcher: Path) -> Path:
    package_root = work / "deb-root"
    if package_root.exists():
        shutil.rmtree(package_root)
    app_root = package_root / "opt" / "algorithomus"
    shutil.copytree(site, app_root / "www")
    shutil.copy2(server, app_root / "server.mjs")
    shutil.copy2(launcher, app_root / "launch.sh")
    (app_root / "launch.sh").chmod(0o755)

    control = f"""Package: algorithomus
Version: {version}
Section: games
Priority: optional
Architecture: all
Depends: nodejs (>= 18), xdg-utils
Maintainer: Algorithomus project
Description: Algorithomus original simulator for Linux and Chrome OS
 Uses the same offline web payload as Android and Windows builds.
 Launches in the system Chrome/Chromium browser without bundling Electron.
"""
    write_text(package_root / "DEBIAN" / "control", control)
    write_text(package_root / "usr" / "bin" / "algorithomus",
               '#!/bin/sh\nexec /opt/algorithomus/launch.sh "$@"\n', True)
    write_text(package_root / "usr" / "share" / "applications" / "algorithomus.desktop",
               """[Desktop Entry]
Version=1.0
Type=Application
Name=Algorithomus
Comment=Simulador original Algorithomus
Exec=algorithomus
Icon=algorithomus
Terminal=false
Categories=Game;Entertainment;
StartupNotify=true
""")
    icon_source = site / "assets" / "desktop-icons" / "algorithomus-512.png"
    icon_target = package_root / "usr" / "share" / "icons" / "hicolor" / "512x512" / "apps" / "algorithomus.png"
    icon_target.parent.mkdir(parents=True, exist_ok=True)
    shutil.copy2(icon_source, icon_target)

    output = out / f"algorithomus_{version}_all.deb"
    subprocess.run(["dpkg-deb", "--build", "--root-owner-group", str(package_root), str(output)], check=True)
    return output


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--site", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--work", type=Path, default=Path("build/linux-chromeos-work"))
    parser.add_argument("--version", default="1.0.16")
    args = parser.parse_args()

    root = Path(__file__).resolve().parents[2]
    server = root / "linux-native" / "server.mjs"
    launcher = root / "linux-native" / "launch.sh"
    if not server.is_file() or not launcher.is_file():
        raise SystemExit("linux-native/server.mjs ou linux-native/launch.sh ausente.")
    if not args.site.is_dir():
        raise SystemExit("Payload original preparado não encontrado: " + str(args.site))

    if args.work.exists():
        shutil.rmtree(args.work)
    args.work.mkdir(parents=True, exist_ok=True)
    args.out.mkdir(parents=True, exist_ok=True)
    for item in args.out.iterdir():
        shutil.rmtree(item) if item.is_dir() else item.unlink()

    site = args.work / "site"
    report = prepare_site(root, args.site, site, args.version)

    linux_readme = (
        "Algorithomus para Linux.\n"
        "Requer Node.js 18+ e Chrome/Chromium instalado no sistema.\n"
        "Debian/Ubuntu: instale algorithomus_VERSION_all.deb com sudo apt install ./arquivo.deb.\n"
        "Outras distribuições: extraia o pacote portátil e execute ./launch.sh.\n"
        "O conteúdo offline vem do mesmo payload preparado pelo build Android/Windows.\n"
        "Chamadas /api/ e recursos locais ausentes são encaminhados ao servidor oficial.\n"
    ).replace("VERSION", args.version)
    portable_root = args.work / "portable" / "algorithomus"
    write_runtime(portable_root, site, server, launcher, linux_readme)
    portable = args.out / f"Algorithomus-Linux-Portable-{args.version}.tar.gz"
    with tarfile.open(portable, "w:gz", compresslevel=6) as archive:
        archive.add(portable_root, arcname="algorithomus")

    chromeos_root = args.work / "chromeos" / "Algorithomus-ChromeOS"
    chromeos_readme = (
        "Algorithomus PWA para Chrome OS.\n"
        "1. Ative o ambiente Linux (Crostini) nas configurações do Chrome OS.\n"
        "2. Extraia esta pasta em Arquivos > Arquivos do Linux.\n"
        "3. No Terminal Linux, execute: sudo apt update && sudo apt install nodejs xdg-utils\n"
        "4. Entre nesta pasta e execute: ./start-chromeos.sh\n"
        "5. No Chrome aberto, use Instalar Algorithomus no menu do navegador.\n"
        "Mantenha o ambiente Linux ativo durante o uso da PWA.\n"
        "As chamadas /api/ continuam usando o servidor oficial.\n"
    )
    write_runtime(chromeos_root, site, server, launcher, chromeos_readme)
    write_text(
        chromeos_root / "start-chromeos.sh",
        '#!/usr/bin/env bash\nset -euo pipefail\nHERE="$(cd -- "$(dirname -- "$0")" && pwd)"\nexec "$HERE/launch.sh" --chromeos\n',
        True,
    )
    chromeos_zip = args.out / f"Algorithomus-ChromeOS-PWA-{args.version}.zip"
    with zipfile.ZipFile(chromeos_zip, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as archive:
        for item in sorted(chromeos_root.rglob("*")):
            if item.is_file():
                archive.write(item, (Path("Algorithomus-ChromeOS") / item.relative_to(chromeos_root)).as_posix())

    deb = build_deb(args.work, args.out, args.version, site, server, launcher)
    outputs = [deb, portable, chromeos_zip]
    sums = [f"{digest(item.read_bytes())}  {item.name}" for item in outputs]
    (args.out / "SHA256SUMS").write_text("\n".join(sums) + "\n", encoding="utf-8")
    report["version"] = args.version
    report["outputs"] = [
        {"name": item.name, "bytes": item.stat().st_size, "sha256": digest(item.read_bytes())}
        for item in outputs
    ]
    (args.out / "build-report.json").write_text(
        json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8"
    )
    print(json.dumps({
        "siteFiles": report["siteFiles"],
        "siteBytes": report["siteBytes"],
        "requiredApps": report["requiredApps"],
        "desktopInjectedAppPages": len(report["desktopInjectedAppPages"]),
        "precacheFiles": report["precacheFiles"],
        "iconSource": report["iconSource"],
        "outputs": report["outputs"],
    }, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
