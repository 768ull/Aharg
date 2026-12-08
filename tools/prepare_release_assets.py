#!/usr/bin/env python3
"""Extract prerelease web assets, merge unique files and verify the offline app payload."""
from __future__ import annotations
import hashlib, io, mimetypes, os, re, shutil, tempfile, zipfile
from email import policy
from email.parser import BytesParser
from html.parser import HTMLParser
from pathlib import Path, PurePosixPath
from urllib.parse import unquote, urlsplit
from PIL import Image, ImageOps

ROOT = Path(__file__).resolve().parents[1]
WWW = ROOT / "app/src/main/assets/www"
INPUT = Path(os.environ.get("ALG_RELEASE_INPUT", ""))
SOURCE_HTML = ROOT / "text 1.txt"
MHTML_REPO = ROOT / "Algorithomus — O final.html"
SOURCE_APK = ROOT / "Algorithomus ARG.apk"

def digest(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()

def safe_path(name: str) -> Path | None:
    name = name.replace("\\", "/")
    path = PurePosixPath(name)
    if path.is_absolute() or any(part in ("..", "") for part in path.parts):
        return None
    parts = [part for part in path.parts if part not in ("", ".")]
    return Path(*parts) if parts else None

def merge_tree(src: Path, dst: Path, conflicts: dict[str, int]) -> None:
    if not src.is_dir():
        return
    for item in sorted(src.rglob("*")):
        if not item.is_file():
            continue
        rel = item.relative_to(src)
        if any(part in ("__MACOSX", ".git") for part in rel.parts) or item.name in (".DS_Store", "Thumbs.db"):
            continue
        target = dst / rel
        target.parent.mkdir(parents=True, exist_ok=True)
        data = item.read_bytes()
        if target.is_file():
            previous = target.read_bytes()
            if digest(previous) == digest(data):
                continue
            conflicts[rel.as_posix()] = conflicts.get(rel.as_posix(), 0) + 1
        target.write_bytes(data)

def extract_zip(archive: Path, destination: Path) -> None:
    if not zipfile.is_zipfile(archive):
        raise RuntimeError(f"Anexo não é um ZIP válido: {archive.name}")
    total = 0
    destination.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(archive) as zf:
        for info in zf.infolist():
            if info.is_dir():
                continue
            rel = safe_path(info.filename)
            if rel is None:
                print(f"[ZIP] caminho inseguro ignorado: {info.filename}")
                continue
            total += info.file_size
            if total > 2_000_000_000:
                raise RuntimeError(f"Extração acima de 2 GB em {archive.name}; interrompida.")
            target = destination / rel
            target.parent.mkdir(parents=True, exist_ok=True)
            with zf.open(info) as src, target.open("wb") as dst:
                shutil.copyfileobj(src, dst)
    print(f"[ZIP] {archive.name}: {total} bytes extraídos")

def find_root(folder: Path) -> Path:
    candidates = [folder] + [p for p in folder.rglob("*") if p.is_dir()]
    markers = (("js/main.js", 1000), ("js/engine.js", 500), ("css/tokens.css", 250),
               ("assets/img/icon.webp", 120), ("index.html", 50))
    best, best_score = folder, -1
    for candidate in candidates:
        score = sum(weight for marker, weight in markers if (candidate / marker).is_file())
        if score > best_score:
            best, best_score = candidate, score
    if best_score <= 0:
        children = [p for p in folder.iterdir() if p.is_dir()]
        if len(children) == 1:
            return children[0]
    return best

def mhtml_resource_path(location: str | None, mime: str, cid: str | None) -> Path | None:
    if location:
        path = unquote(urlsplit(location.strip()).path).lstrip("/")
        if path:
            rel = safe_path(path)
            if rel is not None:
                return rel
    if cid:
        token = re.sub(r"[^A-Za-z0-9._-]+", "_", cid.strip("<>"))
        ext = mimetypes.guess_extension(mime.split(";")[0].strip()) or ".bin"
        return Path("__mhtml_cid__") / (token + ext)
    return None

def extract_mhtml(source: Path, target: Path, html_candidates: list[tuple[str, bytes]]) -> bool:
    try:
        message = BytesParser(policy=policy.default).parsebytes(source.read_bytes())
    except Exception as exc:
        print(f"[MHTML] {source.name}: falha ao analisar: {exc}")
        return False
    if not message.is_multipart():
        return False
    cid_map: dict[str, Path] = {}
    count = 0
    for part in message.walk():
        if part.is_multipart():
            continue
        payload = part.get_payload(decode=True)
        if payload is None:
            continue
        mime = part.get_content_type()
        location = part.get("Content-Location")
        cid_header = part.get("Content-ID")
        cid = cid_header.strip("<>") if cid_header else None
        rel = mhtml_resource_path(location, mime, cid)
        if rel is None:
            continue
        if cid:
            cid_map[cid] = rel
        if mime in ("text/html", "application/xhtml+xml"):
            html_candidates.append((f"{source.name}:{location or 'embedded-html'}", payload))
            continue
        output = target / rel
        output.parent.mkdir(parents=True, exist_ok=True)
        output.write_bytes(payload)
        count += 1
    if cid_map:
        for item in target.rglob("*"):
            if not item.is_file() or item.suffix.lower() not in (".html", ".htm", ".css", ".js", ".json"):
                continue
            try:
                content = item.read_text(encoding="utf-8")
            except UnicodeDecodeError:
                continue
            for cid, rel in cid_map.items():
                replacement = Path(os.path.relpath(target / rel, item.parent)).as_posix()
                content = content.replace("cid:" + cid, replacement)
                content = content.replace("cid:<" + cid + ">", replacement)
            item.write_text(content, encoding="utf-8")
    print(f"[MHTML] {source.name}: {count} mídias/folhas de estilo extraídas")
    return True

def html_score(label: str, payload: bytes) -> int:
    content = payload.decode("utf-8", errors="replace")
    scripts = len(re.findall(r"<script\b[^>]*\bsrc\s*=", content, re.I))
    styles = len(re.findall(r"<link\b[^>]*\bstylesheet", content, re.I))
    score = scripts * 100 + styles * 12 + min(len(payload) // 1000, 100)
    if "algorithomus" in content.lower():
        score += 100
    if "js/main.js" in content and "js/engine.js" in content:
        score += 1000
    if label == SOURCE_HTML.name:
        score += 200
    return score

def rewrite_urls(www: Path) -> None:
    absolute = re.compile(r"https?://(?:www\.)?algorithomus\.com\.br/(assets|css|js|apps)/", re.I)
    root_relative = re.compile(r"(?<![\w:.])/(assets|css|js|apps)/", re.I)
    for item in www.rglob("*"):
        if not item.is_file() or item.suffix.lower() not in (".html", ".htm", ".css", ".js", ".json"):
            continue
        try:
            original = item.read_text(encoding="utf-8")
        except UnicodeDecodeError:
            continue
        content = absolute.sub(lambda match: match.group(1) + "/", original)
        content = root_relative.sub(lambda match: match.group(1) + "/", content)
        if content != original:
            item.write_text(content, encoding="utf-8")

class RefParser(HTMLParser):
    def __init__(self):
        super().__init__()
        self.values: list[str] = []
    def handle_starttag(self, tag, attrs):
        values = dict(attrs)
        for key in ("src", "href", "data-src", "poster"):
            if values.get(key):
                self.values.append(values[key])
        if values.get("srcset"):
            self.values.extend(x.strip().split(" ")[0] for x in values["srcset"].split(",") if x.strip())

def find_missing(www: Path, html: str) -> list[str]:
    parser = RefParser()
    parser.feed(html)
    references: list[tuple[str, Path]] = [(value, www) for value in parser.values]
    for css_file in www.rglob("*.css"):
        try:
            css = css_file.read_text(encoding="utf-8")
        except UnicodeDecodeError:
            continue
        references.extend((value, css_file.parent) for value in re.findall(r"url\(\s*['\"]?([^)'\"\s]+)", css, re.I))
        references.extend((value, css_file.parent) for value in re.findall(r"@import\s+['\"]([^'\"]+)", css, re.I))

    missing, seen = [], set()
    for value, base in references:
        value = value.strip()
        if not value or value.startswith(("#", "data:", "javascript:", "mailto:", "tel:", "blob:", "//")):
            continue
        parsed = urlsplit(value)
        if parsed.scheme or parsed.netloc:
            continue
        raw_path = unquote(parsed.path)
        # Fragment-only references such as /#section are navigation anchors, not files.
        if not raw_path or (not raw_path.strip("/") and parsed.fragment):
            continue
        if raw_path.lstrip("/").startswith("#"):
            continue
        target = www / raw_path.lstrip("/") if raw_path.startswith("/") else base / raw_path
        try:
            target.resolve().relative_to(www.resolve())
        except ValueError:
            continue
        if not target.is_file():
            shown = target.relative_to(www).as_posix()
            if shown not in seen:
                seen.add(shown)
                missing.append(shown)
    return missing

def read_icon(www: Path) -> Image.Image:
    for name in ("assets/img/icon.webp", "assets/img/icon.png", "assets/img/icon.jpg", "assets/img/icon.jpeg"):
        candidate = www / name
        if candidate.is_file():
            return Image.open(candidate).convert("RGBA")
    if SOURCE_APK.is_file() and zipfile.is_zipfile(SOURCE_APK):
        with zipfile.ZipFile(SOURCE_APK) as apk:
            for name in ("res/mipmap-nodpi-v4/app_icon_xxxhdpi", "res/mipmap-nodpi-v4/splash_icon_xxxhdpi"):
                try:
                    return Image.open(io.BytesIO(apk.read(name))).convert("RGBA")
                except KeyError:
                    pass
    raise RuntimeError("Ícone oficial não encontrado no pacote ou nos arquivos extraídos.")

def write_icons(www: Path) -> None:
    image = read_icon(www)
    web_icon = www / "assets/img/icon.webp"
    web_icon.parent.mkdir(parents=True, exist_ok=True)
    if not web_icon.is_file():
        image.save(web_icon, "WEBP", quality=95, method=6)
    res = ROOT / "app/src/main/res"
    foreground_dir = res / "drawable-nodpi"
    foreground_dir.mkdir(parents=True, exist_ok=True)
    fit = ImageOps.contain(image, (294, 294), method=Image.Resampling.LANCZOS)
    foreground = Image.new("RGBA", (432, 432), (0, 0, 0, 0))
    foreground.alpha_composite(fit, ((432 - fit.width) // 2, (432 - fit.height) // 2))
    foreground.save(foreground_dir / "ic_launcher_foreground.png", "PNG")
    for density, px in {"mdpi":48, "hdpi":72, "xhdpi":96, "xxhdpi":144, "xxxhdpi":192}.items():
        folder = res / f"mipmap-{density}"
        folder.mkdir(parents=True, exist_ok=True)
        icon = ImageOps.fit(image, (px, px), method=Image.Resampling.LANCZOS)
        icon.save(folder / "ic_launcher.png", "PNG")
        icon.save(folder / "ic_launcher_round.png", "PNG")
    adaptive = res / "mipmap-anydpi-v26"
    adaptive.mkdir(parents=True, exist_ok=True)
    xml = ('<?xml version="1.0" encoding="utf-8"?>\n'
           '<adaptive-icon xmlns:android="http://schemas.android.com/apk/res/android">\n'
           '  <background android:drawable="@color/ic_launcher_background" />\n'
           '  <foreground android:drawable="@drawable/ic_launcher_foreground" />\n'
           '</adaptive-icon>\n')
    (adaptive / "ic_launcher.xml").write_text(xml, encoding="utf-8")
    (adaptive / "ic_launcher_round.xml").write_text(xml, encoding="utf-8")
    print(f"[ícone] Origem incorporada: {image.width}x{image.height}")

def main() -> None:
    if not INPUT.is_dir():
        raise SystemExit(f"Diretório de entrada inexistente: {INPUT}")
    archives = [INPUT / "New.Folder.zip", INPUT / "New.Folder.1.1.zip"]
    for archive in archives:
        if not archive.is_file():
            raise SystemExit(f"Anexo do pré-lançamento ausente: {archive.name}")
    with tempfile.TemporaryDirectory(prefix="algorithomus-") as temp_name:
        temp = Path(temp_name)
        merged = temp / "payload"
        merged.mkdir()
        candidates: list[tuple[str, bytes]] = []
        conflicts: dict[str, int] = {}
        if SOURCE_HTML.is_file():
            candidates.append((SOURCE_HTML.name, SOURCE_HTML.read_bytes()))
        captured = INPUT / "Algorithomus.Copy.Copy.html"
        if captured.is_file():
            extract_mhtml(captured, merged, candidates)
        if MHTML_REPO.is_file():
            extract_mhtml(MHTML_REPO, merged, candidates)
        # The later 1.1 package overrides only conflicting paths; byte-identical files are deduplicated.
        for archive in archives:
            extracted = temp / archive.stem.replace(".", "_")
            extract_zip(archive, extracted)
            root = find_root(extracted)
            merge_tree(root, merged, conflicts)
            for page in root.rglob("*"):
                if page.is_file() and page.suffix.lower() in (".html", ".htm"):
                    candidates.append((f"{archive.name}:{page.relative_to(root)}", page.read_bytes()))
        if WWW.exists():
            shutil.rmtree(WWW)
        WWW.mkdir(parents=True)
        merge_tree(merged, WWW, conflicts)
        if not candidates:
            raise RuntimeError("Nenhum HTML foi encontrado nos arquivos de origem.")
        chosen_name, chosen_html = max(candidates, key=lambda pair: html_score(pair[0], pair[1]))
        (WWW / "index.html").write_bytes(chosen_html)
        print(f"[HTML principal] {chosen_name}: {len(chosen_html)} bytes")
        rewrite_urls(WWW)
        html = (WWW / "index.html").read_text(encoding="utf-8", errors="replace")
        core = [p for p in ("js/main.js", "js/engine.js", "css/tokens.css") if not (WWW / p).is_file()]
        if core:
            raise RuntimeError("Módulos centrais ausentes dos pacotes: " + ", ".join(core))
        write_icons(WWW)
        missing = find_missing(WWW, html)
        if missing:
            print("[arquivos locais referenciados e ausentes]")
            for path in missing[:150]:
                print(" - " + path)
            raise RuntimeError(f"{len(missing)} referências locais sem arquivo. Build offline bloqueado.")
        count = sum(1 for p in WWW.rglob("*") if p.is_file())
        size = sum(p.stat().st_size for p in WWW.rglob("*") if p.is_file())
        print(f"[offline completo] {count} arquivos; {size} bytes")
        print(f"[deduplicação] {len(conflicts)} caminhos tiveram versões diferentes; pacote 1.1 prevaleceu.")
        print("[OK] arquivos essenciais, ícone e referências HTML/CSS conferidos.")

if __name__ == "__main__":
    main()
