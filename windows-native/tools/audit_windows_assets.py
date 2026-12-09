#!/usr/bin/env python3
"""Audit every bundled HTML app and stylesheet for local resources used offline."""
from __future__ import annotations

import re
import sys
from html.parser import HTMLParser
from pathlib import Path
from urllib.parse import unquote, urlsplit

ROOT = Path(__file__).resolve().parents[2]
WWW = ROOT / "windows-native" / "app" / "Assets" / "www"
ROOT_SEGMENTS = {"assets", "apps", "css", "js"}


class ResourceParser(HTMLParser):
    def __init__(self) -> None:
        super().__init__(convert_charrefs=True)
        self.references: list[str] = []

    def handle_starttag(self, tag: str, attrs) -> None:
        values = dict(attrs)
        for name in ("src", "data-src", "poster", "data"):
            value = values.get(name)
            if value:
                self.references.append(value)

        if tag == "link":
            rel = (values.get("rel") or "").lower().split()
            if any(token in rel for token in ("stylesheet", "icon", "preload", "modulepreload", "manifest")):
                if values.get("href"):
                    self.references.append(values["href"])

        if values.get("srcset"):
            for item in values["srcset"].split(","):
                candidate = item.strip().split()
                if candidate:
                    self.references.append(candidate[0])

        if values.get("style"):
            self.references.extend(
                re.findall(r"url\(\s*['\"]?([^)'\"\s]+)", values["style"], re.I)
            )


def is_inside_root(candidate: Path) -> bool:
    try:
        candidate.resolve().relative_to(WWW.resolve())
        return True
    except ValueError:
        return False


def candidate_paths(reference: str, base: Path) -> list[Path]:
    reference = reference.strip().strip("\"'")
    if not reference or reference.startswith(("#", "//")):
        return []
    parsed = urlsplit(reference)
    if parsed.scheme or parsed.netloc:
        return []
    raw = unquote(parsed.path)
    if not raw or raw.startswith(("#", "data:", "javascript:", "blob:", "mailto:", "tel:")):
        return []

    normalized = raw.replace("\\", "/")
    parts = [part for part in normalized.split("/") if part not in ("", ".")]
    candidates: list[Path] = []

    if raw.startswith("/"):
        candidates.append(WWW / raw.lstrip("/"))
    else:
        candidates.append(base / Path(*parts))
        candidates.append(WWW / Path(*parts))

    # Windows WebView2 also repairs root-style paths that were made relative
    # during source-package normalization (for example apps/a/assets/x.png).
    for index, part in enumerate(parts):
        if part.lower() in ROOT_SEGMENTS:
            candidates.append(WWW / Path(*parts[index:]))

    unique: list[Path] = []
    seen: set[str] = set()
    for candidate in candidates:
        try:
            resolved = candidate.resolve()
        except OSError:
            continue
        key = str(resolved).lower()
        if key not in seen and is_inside_root(resolved):
            seen.add(key)
            unique.append(resolved)
    return unique


def audit_reference(reference: str, base: Path) -> bool:
    candidates = candidate_paths(reference, base)
    if not candidates:
        return True
    return any(candidate.is_file() for candidate in candidates)


def main() -> None:
    if not (WWW / "index.html").is_file():
        raise SystemExit("Payload Windows não contém index.html.")

    html_files = sorted([*WWW.rglob("*.html"), *WWW.rglob("*.htm")])
    css_files = sorted(WWW.rglob("*.css"))
    if len(html_files) < 6:
        raise SystemExit(f"Foram encontrados poucos documentos HTML para o telefone e aplicativos: {len(html_files)}.")

    app_indexes = sorted((WWW / "apps").glob("*/index.html")) if (WWW / "apps").is_dir() else []
    if len(app_indexes) < 6:
        raise SystemExit(f"Poucos aplicativos offline completos: {len(app_indexes)} index.html encontrados.")

    # The launcher opens apps dynamically in iframe URLs. The Windows payload
    # normalizes each folder URL to a concrete index.html request before auditing.
    app_config = WWW / "js" / "config.js"
    if not app_config.is_file():
        raise SystemExit("O arquivo js/config.js que registra os aplicativos não foi encontrado.")
    app_config_text = app_config.read_text(encoding="utf-8", errors="replace")
    app_routes = re.findall(r"""\burl\s*:\s*['"]((?:apps/)[^'"]+)['"]""", app_config_text)
    if len(app_routes) < 6:
        raise SystemExit(f"Poucas rotas dinâmicas de aplicativos encontradas em js/config.js: {len(app_routes)}.")
    missing_app_routes: list[str] = []
    for route in app_routes:
        route_path = unquote(urlsplit(route).path).lstrip("/")
        target = WWW / route_path
        if route_path.endswith("/") or not target.suffix:
            target = target / "index.html"
        if not target.is_file():
            missing_app_routes.append(route)
    if missing_app_routes:
        raise SystemExit("Rotas de aplicativos sem index.html: " + ", ".join(missing_app_routes))

    missing: list[tuple[str, str]] = []
    checked = 0

    for html_path in html_files:
        parser = ResourceParser()
        try:
            parser.feed(html_path.read_text(encoding="utf-8", errors="replace"))
        except OSError as exc:
            missing.append((str(html_path.relative_to(WWW)), f"não foi possível ler: {exc}"))
            continue

        for reference in parser.references:
            checked += 1
            if not audit_reference(reference, html_path.parent):
                missing.append((str(html_path.relative_to(WWW)), reference))

    for css_path in css_files:
        try:
            css = css_path.read_text(encoding="utf-8", errors="replace")
        except OSError as exc:
            missing.append((str(css_path.relative_to(WWW)), f"não foi possível ler: {exc}"))
            continue

        references = re.findall(r"url\(\s*['\"]?([^)'\"\s]+)", css, re.I)
        references.extend(re.findall(r"@import\s+['\"]([^'\"]+)", css, re.I))
        for reference in references:
            checked += 1
            if not audit_reference(reference, css_path.parent):
                missing.append((str(css_path.relative_to(WWW)), reference))

    if missing:
        print("[FALHAS] Recursos locais não encontrados nos documentos offline:")
        for source, reference in missing[:200]:
            print(f" - {source} -> {reference}")
        raise SystemExit(f"Auditoria offline bloqueada: {len(missing)} referências ausentes.")

    total_bytes = sum(path.stat().st_size for path in WWW.rglob("*") if path.is_file())
    print(f"[OK] {len(app_indexes)} aplicativos com index.html.")
    print(f"[OK] {len(html_files)} páginas HTML e {len(css_files)} folhas CSS auditadas.")
    print(f"[OK] {checked} referências locais verificadas; nenhuma ausente.")
    print(f"[OK] Payload local: {total_bytes} bytes.")


if __name__ == "__main__":
    main()
