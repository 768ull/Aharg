#!/usr/bin/env python3
"""Capture real PNG screenshots of the Algorithomus Android and Googlebook apps in an AVD."""
from __future__ import annotations

import argparse
import hashlib
import json
import re
import subprocess
import time
import urllib.request
import zipfile
from datetime import datetime, timezone
from pathlib import Path

import websocket

ADB = ["adb"]
PNG_SIGNATURE = b"\x89PNG\r\n\x1a\n"
STATE_JS = r"""
(() => {
  const visible = (el) => {
    if (!el) return false;
    const s = getComputedStyle(el), r = el.getBoundingClientRect();
    return s.display !== "none" && s.visibility !== "hidden" &&
      Number(s.opacity || 1) > 0.02 && r.width > 1 && r.height > 1;
  };
  const home = document.querySelector("#home");
  const lock = document.querySelector("#lock");
  const intro = document.querySelector("#intro-warn");
  const appLayer = document.querySelector("#appLayer");
  return {
    ready: document.readyState,
    url: location.href,
    title: document.title,
    introVisible: visible(intro),
    homeVisible: visible(home),
    lockVisible: visible(lock),
    bootVisible: visible(document.querySelector("#bootProgress")),
    homeCount: (document.querySelector("#homeGrid")?.children.length || 0) +
      (document.querySelector("#homeGridSecondary")?.children.length || 0),
    page: document.querySelector("#homeTab1")?.getAttribute("aria-selected") === "true" ? 1 : 0,
    appLayerVisible: visible(appLayer),
    appChildren: appLayer?.children.length || 0,
    appLayerHtml: (appLayer?.innerHTML || "").length,
    appIframes: appLayer?.querySelectorAll("iframe").length || 0,
    appText: (appLayer?.innerText || "").trim().slice(0, 250),
    bootText: (document.querySelector("#bootStep")?.innerText || "").trim()
  };
})()
"""
TARGETS_JS = r"""
(() => {
  const containers = ["homeGrid", "homeGridSecondary", "homeDock"];
  const selector = 'button,[role="button"],a,[data-action],[data-app],[onclick]';
  const skip = new Set(["home-page", "finish-home-edit", "home-edit", "toggle-shade"]);
  const result = [];
  for (const id of containers) {
    const root = document.getElementById(id);
    if (!root) continue;
    Array.from(root.children).forEach((child, index) => {
      if (child.matches(".home-widget,[data-widget]")) return;
      const nodes = [];
      if (child.matches(selector)) nodes.push(child);
      nodes.push(...child.querySelectorAll(selector));
      let target = nodes.find(el => {
        const action = el.getAttribute("data-action") || "";
        return !skip.has(action) && !el.closest(".home-widget");
      });
      if (!target && child.querySelector("img,svg")) target = child;
      if (!target) return;
      const img = target.querySelector("img") || child.querySelector("img");
      const label = (target.getAttribute("aria-label") ||
        child.getAttribute("aria-label") || target.title || child.title ||
        target.dataset.app || target.dataset.id || target.innerText ||
        img?.alt || "").replace(/\s+/g, " ").trim();
      const action = target.getAttribute("data-action") || "";
      if (skip.has(action) || target.matches(".home__dot,.home-widget__resize,.home__edit-done")) return;
      if (!label && !target.querySelector("img,svg")) return;
      const dataKey = target.dataset.app || target.dataset.id ||
        target.dataset.slug || target.dataset.package || "";
      result.push({
        container: id, index, label: label || (dataKey || ("item-" + index)),
        key: dataKey || label || (id + "-" + index),
        action, tag: target.tagName, className: String(target.className || ""),
        targetTag: target.tagName === child.tagName ? "self" : target.tagName.toLowerCase()
      });
    });
  }
  return result;
})()
"""
CLICK_TARGET_JS = r"""
(({containerId, index}) => {
  const root = document.getElementById(containerId);
  const child = root?.children[index];
  if (!child) return false;
  const selector = 'button,[role="button"],a,[data-action],[data-app],[onclick]';
  const target = child.matches(selector) ? child : (child.querySelector(selector) || child);
  target.click();
  return true;
})(ARGS)
"""
ENSURE_PAGE_JS = r"""
((page) => {
  const button = document.getElementById("homeTab" + page);
  if (button && button.getAttribute("aria-selected") !== "true") button.click();
  return true;
})(PAGE)
"""
OPEN_STATE_JS = r"""
(() => {
  const visible = (el) => {
    if (!el) return false;
    const s = getComputedStyle(el), r = el.getBoundingClientRect();
    return s.display !== "none" && s.visibility !== "hidden" &&
      Number(s.opacity || 1) > 0.02 && r.width > 1 && r.height > 1;
  };
  const home = document.querySelector("#home");
  const layer = document.querySelector("#appLayer");
  return {
    homeVisible: visible(home),
    layerVisible: visible(layer),
    layerChildren: layer?.children.length || 0,
    layerText: (layer?.innerText || "").trim().slice(0, 300),
    layerHtml: (layer?.innerHTML || "").length,
    iframes: layer?.querySelectorAll("iframe").length || 0
  };
})()
"""
SCROLL_JS = r"""
(() => {
  const root = document.querySelector("#appLayer");
  if (!root) return {changed:false};
  const all = [root, ...root.querySelectorAll("*")];
  const candidates = all.filter(el => {
    const s = getComputedStyle(el), r = el.getBoundingClientRect();
    return r.width > 40 && r.height > 40 && s.display !== "none" &&
      s.visibility !== "hidden" && el.scrollHeight > el.clientHeight + 140 &&
      !el.matches("html,body");
  }).sort((a,b) => (b.scrollHeight-b.clientHeight) - (a.scrollHeight-a.clientHeight));
  const el = candidates[0];
  if (!el) return {changed:false};
  const before = el.scrollTop;
  const max = el.scrollHeight - el.clientHeight;
  el.scrollTop = Math.min(max, before + Math.max(240, el.clientHeight * 0.78));
  return {changed:el.scrollTop > before + 10, top:el.scrollTop, max, tag:el.tagName};
})()
"""

def adb(*args: str, check: bool = True) -> bytes:
    proc = subprocess.run(
        ADB + [str(arg) for arg in args],
        stdout=subprocess.PIPE, stderr=subprocess.PIPE, check=False
    )
    if check and proc.returncode:
        raise RuntimeError(
            "adb " + " ".join(map(str, args)) + " falhou: " +
            proc.stderr.decode("utf-8", errors="replace")[-1500:]
        )
    return proc.stdout

def wait_for_device() -> None:
    adb("wait-for-device")
    deadline = time.time() + 150
    while time.time() < deadline:
        if adb("shell", "getprop", "sys.boot_completed", check=False).decode().strip() == "1":
            return
        time.sleep(2)
    raise TimeoutError("O Android virtual não terminou de iniciar.")

def png_screenshot(destination: Path) -> str:
    data = adb("exec-out", "screencap", "-p")
    if not data.startswith(PNG_SIGNATURE):
        raise RuntimeError("O Android virtual não retornou uma imagem PNG válida.")
    if len(data) < 4096:
        raise RuntimeError("A captura de tela veio vazia ou incompleta.")
    destination.parent.mkdir(parents=True, exist_ok=True)
    destination.write_bytes(data)
    return hashlib.sha256(data).hexdigest()

class DevTools:
    def __init__(self, ws_url: str):
        self.socket = websocket.create_connection(ws_url, timeout=15, suppress_origin=True)
        self.sequence = 0

    def close(self) -> None:
        try:
            self.socket.close()
        except Exception:
            pass

    def command(self, method: str, params: dict | None = None, timeout: float = 20):
        self.sequence += 1
        command_id = self.sequence
        self.socket.send(json.dumps({"id": command_id, "method": method, "params": params or {}}))
        deadline = time.time() + timeout
        while time.time() < deadline:
            raw = self.socket.recv()
            message = json.loads(raw)
            if message.get("id") != command_id:
                continue
            if "error" in message:
                raise RuntimeError(f"DevTools {method}: {message['error']}")
            return message.get("result", {})
        raise TimeoutError(f"Timeout na chamada DevTools: {method}")

    def evaluate(self, expression: str, timeout: float = 20):
        result = self.command("Runtime.evaluate", {
            "expression": expression,
            "awaitPromise": True,
            "returnByValue": True,
            "userGesture": True
        }, timeout=timeout)
        if result.get("exceptionDetails"):
            raise RuntimeError("JavaScript falhou: " + json.dumps(result["exceptionDetails"])[:1200])
        remote = result.get("result", {})
        return remote.get("value")

def connect_devtools(package: str) -> DevTools:
    raw_pid = adb("shell", "pidof", package, check=False).decode().strip()
    if not raw_pid:
        raise RuntimeError(f"Não encontrei o processo Android do pacote {package}.")
    pid = raw_pid.split()[0]
    socket_name = f"webview_devtools_remote_{pid}"
    adb("forward", "--remove", "tcp:9222", check=False)
    adb("forward", "tcp:9222", f"localabstract:{socket_name}")
    deadline = time.time() + 45
    last_error = ""
    while time.time() < deadline:
        try:
            with urllib.request.urlopen("http://127.0.0.1:9222/json", timeout=5) as response:
                targets = json.loads(response.read().decode("utf-8"))
            pages = [t for t in targets if t.get("type") == "page" and t.get("webSocketDebuggerUrl")]
            if pages:
                page = next((t for t in pages if "algorithomus" in t.get("url", "").lower()), pages[0])
                devtools = DevTools(page["webSocketDebuggerUrl"])
                devtools.command("Runtime.enable")
                return devtools
        except Exception as exc:
            last_error = str(exc)
        time.sleep(1)
    raise TimeoutError(f"WebView sem sessão DevTools ativa ({socket_name}): {last_error}")

def state(devtools: DevTools) -> dict:
    return devtools.evaluate(STATE_JS) or {}

def wait_until(devtools: DevTools, predicate, seconds: int, description: str) -> dict:
    deadline = time.time() + seconds
    last = {}
    while time.time() < deadline:
        try:
            last = state(devtools)
            if predicate(last):
                return last
        except Exception:
            pass
        time.sleep(1)
    return last

def slug(value: str) -> str:
    value = re.sub(r"[^\w.-]+", "-", value.strip(), flags=re.UNICODE)
    value = re.sub(r"-+", "-", value).strip("-._")
    return (value[:64] or "tela").lower()

def visible_scroll_screens(devtools: DevTools, folder: Path, prefix: str,
                           hashes: set[str], max_pages: int = 4) -> int:
    made = 0
    for page_number in range(2, max_pages + 2):
        result = devtools.evaluate(SCROLL_JS) or {}
        if not result.get("changed"):
            break
        time.sleep(0.6)
        destination = folder / f"{prefix}-rolagem-{page_number:02d}.png"
        digest = png_screenshot(destination)
        if digest in hashes:
            destination.unlink(missing_ok=True)
            break
        hashes.add(digest)
        made += 1
    return made

def tap_home(devtools: DevTools) -> dict:
    devtools.evaluate("""
      (() => {
        const button = document.querySelector('#navBar [data-action="home"]');
        if (button) { button.click(); return true; }
        return false;
      })()
    """)
    current = wait_until(devtools, lambda s: s.get("homeVisible"), 8, "retorno à tela inicial")
    if not current.get("homeVisible"):
        adb("shell", "input", "keyevent", "4", check=False)
        current = wait_until(devtools, lambda s: s.get("homeVisible"), 8, "voltar para a tela inicial")
    return current

def capture_variant(apk: Path, package: str, edition: str, output: Path,
                    landscape: bool = False) -> dict:
    if not apk.is_file():
        raise FileNotFoundError(f"APK de captura ausente: {apk}")
    edition_dir = output / edition
    app_dir = edition_dir / "Aplicativos"
    edition_dir.mkdir(parents=True, exist_ok=True)
    app_dir.mkdir(parents=True, exist_ok=True)

    adb("shell", "settings", "put", "global", "window_animation_scale", "0")
    adb("shell", "settings", "put", "global", "transition_animation_scale", "0")
    adb("shell", "settings", "put", "global", "animator_duration_scale", "0")
    if landscape:
        adb("shell", "settings", "put", "system", "accelerometer_rotation", "0")
        adb("shell", "settings", "put", "system", "user_rotation", "1")
    else:
        adb("shell", "settings", "put", "system", "accelerometer_rotation", "0")
        adb("shell", "settings", "put", "system", "user_rotation", "0")
    time.sleep(2)

    adb("shell", "am", "force-stop", package, check=False)
    adb("shell", "pm", "clear", package, check=False)
    adb("install", "-r", str(apk))
    adb("shell", "monkey", "-p", package, "1")
    time.sleep(4)
    devtools = connect_devtools(package)
    saved: list[dict] = []
    duplicate_hashes: set[str] = set()
    app_results: list[dict] = []
    try:
        initial = wait_until(devtools, lambda s: s.get("ready") == "complete" and
                             (s.get("introVisible") or s.get("homeCount", 0) > 0 or s.get("lockVisible")),
                             100, "primeira tela do Algorithomus")
        time.sleep(2)
        if initial.get("introVisible"):
            path = edition_dir / "00-Aviso-original.png"
            digest = png_screenshot(path)
            duplicate_hashes.add(digest)
            saved.append({"file": str(path.relative_to(output)), "type": "aviso", "sha256": digest})
            devtools.evaluate("""
              (() => { const b=document.querySelector('#intro-warn-btn'); if(b) b.click(); return !!b; })()
            """)
            time.sleep(2)

        # Wait for the app's own boot and startup sequence to settle.
        current = wait_until(devtools,
            lambda s: (s.get("homeVisible") and s.get("homeCount", 0) > 0) or
                      (s.get("lockVisible") and s.get("homeCount", 0) > 0 and not s.get("bootVisible")),
            130, "tela inicial ou tela de bloqueio após a inicialização")
        time.sleep(3)
        startup = edition_dir / "01-Tela-do-aplicativo.png"
        digest = png_screenshot(startup)
        duplicate_hashes.add(digest)
        saved.append({"file": str(startup.relative_to(output)), "type": "abertura", "sha256": digest})

        # A single normal upward swipe is allowed to pass the simulated lock's
        # first resting screen. The automation does not guess or defeat a pattern.
        if not current.get("homeVisible") and current.get("lockVisible"):
            wm_size = adb("shell", "wm", "size").decode("utf-8", errors="replace")
            matches = re.findall(r"(\d+)x(\d+)", wm_size)
            width, height = map(int, matches[-1]) if matches else (1080, 1920)
            adb("shell", "input", "swipe", str(width // 2), str(int(height * 0.88)),
                str(width // 2), str(int(height * 0.38)), "550", check=False)
            time.sleep(2)
            current = state(devtools)
            if not current.get("homeVisible"):
                lock_path = edition_dir / "02-Tela-de-bloqueio.png"
                digest = png_screenshot(lock_path)
                if digest not in duplicate_hashes:
                    duplicate_hashes.add(digest)
                    saved.append({"file": str(lock_path.relative_to(output)), "type": "bloqueio", "sha256": digest})

        if not current.get("homeVisible") and current.get("homeCount", 0) > 0:
            # Use the app's own Home control if it is available; no app state
            # or puzzle value is overwritten by the screenshot runner.
            devtools.evaluate("""
              (() => { const b=document.querySelector('#navBar [data-action="home"]'); if(b) b.click(); return !!b; })()
            """)
            current = wait_until(devtools, lambda s: s.get("homeVisible"), 8, "home do telefone")
        if not current.get("homeVisible"):
            print(f"[{edition}] A tela inicial não ficou acessível; captura de abertura/bloqueio preservada.")
            return {
                "edition": edition, "package": package, "screenshots": saved,
                "apps": app_results, "home_accessible": False,
                "note": "O simulador permaneceu na tela inicial/bloqueio; não foi tentado adivinhar um padrão."
            }

        # Capture the two real home pages.
        for page in (0, 1):
            devtools.evaluate(ENSURE_PAGE_JS.replace("PAGE", str(page)))
            time.sleep(1.2)
            path = edition_dir / f"{2 + page:02d}-Tela-inicial-pagina-{page + 1}.png"
            digest = png_screenshot(path)
            if digest not in duplicate_hashes:
                duplicate_hashes.add(digest)
                saved.append({"file": str(path.relative_to(output)), "type": "tela-inicial", "page": page + 1, "sha256": digest})
        devtools.evaluate(ENSURE_PAGE_JS.replace("PAGE", "0"))
        time.sleep(1)

        candidates = devtools.evaluate(TARGETS_JS) or []
        # Remove duplicate items from the dock and app pages by their app ID/name.
        unique = []
        seen = set()
        for item in candidates:
            key = slug(str(item.get("key") or item.get("label") or ""))
            if not key or key in seen:
                continue
            seen.add(key)
            item["slug"] = key
            unique.append(item)

        print(f"[{edition}] Ícones/aplicativos navegáveis encontrados: {len(unique)}")
        for index, item in enumerate(unique, start=1):
            page = 1 if item.get("container") == "homeGridSecondary" else 0
            devtools.evaluate(ENSURE_PAGE_JS.replace("PAGE", str(page)))
            time.sleep(0.5)
            expression = CLICK_TARGET_JS.replace("ARGS", json.dumps({
                "containerId": item["container"], "index": item["index"]
            }))
            clicked = devtools.evaluate(expression)
            if not clicked:
                app_results.append({"name": item["label"], "status": "não clicável"})
                continue
            opened = wait_until(devtools,
                lambda s: (s.get("appLayerVisible") and
                  (s.get("appChildren", 0) > 0 or s.get("appLayerHtml", 0) > 20 or s.get("appIframes", 0) > 0))
                  or not s.get("homeVisible"),
                9, f"abertura de {item['label']}")
            time.sleep(2.5)
            if not (opened.get("appChildren", 0) or opened.get("appLayerHtml", 0) > 20 or
                    opened.get("appIframes", 0) or not opened.get("homeVisible")):
                app_results.append({"name": item["label"], "status": "não abriu pela tela inicial"})
                tap_home(devtools)
                continue

            prefix = f"{index:02d}-{item['slug']}"
            screen = app_dir / f"{prefix}.png"
            digest = png_screenshot(screen)
            duplicate = digest in duplicate_hashes
            if duplicate:
                screen.unlink(missing_ok=True)
                app_results.append({"name": item["label"], "status": "tela repetida", "file": None})
            else:
                duplicate_hashes.add(digest)
                saved.append({"file": str(screen.relative_to(output)), "type": "aplicativo",
                              "name": item["label"], "sha256": digest})
                scrolls = visible_scroll_screens(devtools, app_dir, prefix, duplicate_hashes)
                app_results.append({"name": item["label"], "status": "capturado",
                                    "file": str(screen.relative_to(output)), "scroll_screens": scrolls})
            returned_home = tap_home(devtools)
            time.sleep(0.7)
            if not returned_home.get("homeVisible"):
                app_results.append({"name": item["label"], "status": "navegação não retornou à tela inicial"})
                break

        return {
            "edition": edition,
            "package": package,
            "screenshots": saved,
            "apps": app_results,
            "home_accessible": True,
            "navigable_items_found": len(unique),
            "apps_captured": sum(1 for item in app_results if item["status"] == "capturado")
        }
    finally:
        devtools.close()
        adb("forward", "--remove", "tcp:9222", check=False)
        adb("shell", "am", "force-stop", package, check=False)

def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--android-apk", required=True, type=Path)
    parser.add_argument("--googlebook-apk", required=True, type=Path)
    parser.add_argument("--output-dir", required=True, type=Path)
    parser.add_argument("--zip", required=True, type=Path)
    args = parser.parse_args()

    wait_for_device()
    # Keep the emulator offline so both packages use the exact bundled offline
    # content instead of a changing remote website.
    adb("shell", "svc", "wifi", "disable", check=False)
    adb("shell", "svc", "data", "disable", check=False)
    time.sleep(3)

    if args.output_dir.exists():
        import shutil
        shutil.rmtree(args.output_dir)
    args.output_dir.mkdir(parents=True, exist_ok=True)

    results = []
    results.append(capture_variant(args.android_apk, "br.com.algorithomus.android",
                                   "Android", args.output_dir, landscape=False))
    results.append(capture_variant(args.googlebook_apk, "br.com.algorithomus.android.googlebook",
                                   "Googlebook-OS", args.output_dir, landscape=True))

    images = sorted(args.output_dir.rglob("*.png"))
    if len(images) < 2:
        raise RuntimeError(f"Capturas insuficientes: {len(images)} imagens PNG.")
    for image in images:
        if not image.read_bytes().startswith(PNG_SIGNATURE):
            raise RuntimeError(f"Imagem PNG inválida: {image}")

    manifest = {
        "project": "Algorithomus",
        "source": "APKs de captura executados em Android Virtual Device",
        "created_utc": datetime.now(timezone.utc).isoformat(),
        "device": {
            "api_level": adb("shell", "getprop", "ro.build.version.sdk").decode().strip(),
            "model": adb("shell", "getprop", "ro.product.model").decode().strip(),
            "resolution": adb("shell", "wm", "size").decode().strip()
        },
        "image_count": len(images),
        "editions": results,
        "format": "PNG",
        "note": "Capturas estáticas reais do ecrã do Android virtual. Não são PDFs nem imagens geradas."
    }
    (args.output_dir / "manifest.json").write_text(
        json.dumps(manifest, ensure_ascii=False, indent=2), encoding="utf-8"
    )

    args.zip.parent.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(args.zip, "w", compression=zipfile.ZIP_STORED) as archive:
        for image in images:
            archive.write(image, image.relative_to(args.output_dir).as_posix())
        archive.write(args.output_dir / "manifest.json", "manifest.json")

    print(f"[OK] {len(images)} imagens PNG reais capturadas.")
    for edition in results:
        print(f"[{edition['edition']}] {len(edition['screenshots'])} imagens; "
              f"{edition.get('apps_captured', 0)} aplicativos capturados.")
    print(f"[ZIP] {args.zip} ({args.zip.stat().st_size} bytes)")

if __name__ == "__main__":
    main()
