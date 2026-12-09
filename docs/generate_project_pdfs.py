#!/usr/bin/env python3
from __future__ import annotations
import argparse, hashlib, html, mimetypes, re, zipfile
from dataclasses import dataclass
from io import BytesIO
from pathlib import Path, PurePosixPath
import pymupdf as fitz
from PIL import Image, ImageOps
from reportlab.lib import colors
from reportlab.lib.pagesizes import A4
from reportlab.lib.styles import getSampleStyleSheet, ParagraphStyle
from reportlab.lib.units import mm
from reportlab.pdfbase import pdfmetrics
from reportlab.pdfbase.ttfonts import TTFont
from reportlab.platypus import SimpleDocTemplate, Paragraph, Spacer, PageBreak, Table, TableStyle, Image as PdfImage

IMG={".png",".jpg",".jpeg",".gif",".webp",".bmp",".tif",".tiff",".ico",".icns",".svg",".svgz",".avif",".heic",".heif",".jxl",".apng",".jfif",".wbmp"}
AUD={".mp3",".wav",".wave",".m4a",".aac",".ogg",".oga",".opus",".flac",".mid",".midi",".amr",".3ga",".aiff",".aif",".wma"}
VID={".mp4",".m4v",".mov",".webm",".mkv",".avi",".mpeg",".mpg",".3gp",".3g2",".wmv",".flv",".ts",".mts",".m2ts",".ogv"}

@dataclass(frozen=True)
class Item:
    edition:str; apk:Path; path:str; size:int; kind:str; mime:str; sha:str; attachment:str

def detect(path, head):
    ext=PurePosixPath(path).suffix.lower()
    mime,_=mimetypes.guess_type(path)
    if ext in IMG or (mime and mime.startswith("image/")): return "image",mime or "image/unknown"
    if ext in AUD or (mime and mime.startswith("audio/")): return "audio",mime or "audio/unknown"
    if ext in VID or (mime and mime.startswith("video/")): return "video",mime or "video/unknown"
    if head.startswith(b"\x89PNG\r\n\x1a\n"): return "image","image/png"
    if head.startswith(b"\xff\xd8\xff"): return "image","image/jpeg"
    if head.startswith((b"GIF87a",b"GIF89a")): return "image","image/gif"
    if len(head)>12 and head[:4]==b"RIFF" and head[8:12]==b"WEBP": return "image","image/webp"
    if len(head)>12 and head[4:8]==b"ftyp": return "video","video/mp4"
    if head.startswith(b"\x1a\x45\xdf\xa3"): return "video","video/webm"
    if head.startswith((b"ID3",b"fLaC",b"OggS")): return "audio",mime or "audio/unknown"
    if len(head)>12 and head[:4]==b"RIFF" and head[8:12]==b"WAVE": return "audio","audio/wav"
    low=path.lower()
    if ext==".xml" and (low.startswith("res/drawable") or low.startswith("res/mipmap")) and (b"<vector" in head or b"<animated-vector" in head):
        return "image","image/vnd.android.xml-drawable"
    if head.lstrip().lower().startswith(b"<svg"): return "image","image/svg+xml"
    return None

def scan(apk, edition):
    items=[]
    with zipfile.ZipFile(apk) as z:
        for info in z.infolist():
            if info.is_dir(): continue
            with z.open(info) as stream:
                head=stream.read(8192); kind_data=detect(info.filename,head)
                if not kind_data: continue
                kind,mime=kind_data
                # Documento exclusivamente visual: não inventariar áudio nem vídeo.
                if kind != "image":
                    continue
                h=hashlib.sha256(head)
                for block in iter(lambda:stream.read(1024*1024),b""): h.update(block)
            sha=h.hexdigest()
            base=re.sub(r"[^A-Za-z0-9._-]+","_",PurePosixPath(info.filename).name or "media.bin")[:80]
            key=hashlib.sha256((edition+"::"+info.filename).encode()).hexdigest()[:10]
            items.append(Item(edition,apk,info.filename,info.file_size,kind,mime,sha,f"{edition}-{key}-{sha[:10]}-{base}"))
    return items

def read_item(item):
    with zipfile.ZipFile(item.apk) as z: return z.read(item.path)

def setup_styles():
    reg=Path("/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf")
    bold=Path("/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf")
    if reg.exists() and bold.exists():
        pdfmetrics.registerFont(TTFont("AlgSans",str(reg))); pdfmetrics.registerFont(TTFont("AlgBold",str(bold)))
        r,b="AlgSans","AlgBold"
    else: r,b="Helvetica","Helvetica-Bold"
    base=getSampleStyleSheet()
    return r,b,{
      "title":ParagraphStyle("AT",parent=base["Title"],fontName=b,fontSize=22,leading=28,alignment=1,textColor=colors.HexColor("#173B54")),
      "sub":ParagraphStyle("AS",parent=base["Normal"],fontName=r,fontSize=10,leading=15,alignment=1,textColor=colors.HexColor("#526575")),
      "head":ParagraphStyle("AH",parent=base["Heading2"],fontName=b,fontSize=14,leading=18,textColor=colors.HexColor("#173B54"),spaceBefore=8,spaceAfter=7,keepWithNext=True),
      "body":ParagraphStyle("AB",parent=base["BodyText"],fontName=r,fontSize=9,leading=13,spaceAfter=7,splitLongWords=1),
      "small":ParagraphStyle("ASM",parent=base["BodyText"],fontName=r,fontSize=7.5,leading=10,textColor=colors.HexColor("#526575"),splitLongWords=1),
      "item":ParagraphStyle("AI",parent=base["Heading2"],fontName=b,fontSize=12,leading=16,textColor=colors.HexColor("#173B54"),splitLongWords=1)
    }

def footer(canvas,doc):
    canvas.saveState(); canvas.setStrokeColor(colors.HexColor("#D6E0E7")); canvas.line(18*mm,15*mm,A4[0]-18*mm,15*mm)
    f="AlgSans" if "AlgSans" in pdfmetrics.getRegisteredFontNames() else "Helvetica"
    canvas.setFont(f,7); canvas.setFillColor(colors.HexColor("#6B7C89"))
    canvas.drawString(18*mm,10*mm,"Algorithomus | Documentação do projeto"); canvas.drawRightString(A4[0]-18*mm,10*mm,f"Página {doc.page}")
    canvas.restoreState()

def size(n):
    v=float(n)
    for u in ("B","KB","MB","GB"):
        if v<1024 or u=="GB": return f"{v:.1f} {u}".replace(".",",")
        v/=1024
    return str(n)

def android_attr(element, name, default=None):
    return element.attrib.get("{http://schemas.android.com/apk/res/android}" + name,
                              element.attrib.get(name, default))

def android_color(value, alpha=1.0):
    if not value or value == "@null":
        return "none", 0.0
    value = value.strip()
    if value.startswith("#"):
        raw = value[1:]
        if len(raw) == 8:  # Android #AARRGGBB
            return "#" + raw[2:], max(0.0, min(1.0, int(raw[:2], 16) / 255 * alpha))
        if len(raw) == 4:  # Android #ARGB
            rgb = "".join(ch * 2 for ch in raw[1:])
            return "#" + rgb, max(0.0, min(1.0, int(raw[0] * 2, 16) / 255 * alpha))
        if len(raw) == 3:
            return "#" + "".join(ch * 2 for ch in raw), alpha
        if len(raw) == 6:
            return value, alpha
    if value.startswith("@") or value.startswith("?"):
        return "#000000", alpha
    return value, alpha

def vector_xml_to_svg(data, apk, source_path):
    import xml.etree.ElementTree as ET
    root = ET.fromstring(data)
    if root.tag.endswith("animated-vector"):
        drawable = android_attr(root, "drawable", "") or ""
        target = drawable.split("/")[-1]
        if not target:
            raise ValueError("animated-vector sem drawable de origem")
        with zipfile.ZipFile(apk) as z:
            candidates = [n for n in z.namelist()
                          if n.startswith("res/drawable") and n.endswith(".xml")
                          and PurePosixPath(n).stem == target]
            if not candidates:
                raise ValueError(f"drawable vetorial não encontrado: {drawable}")
            data = z.read(sorted(candidates)[0])
        root = ET.fromstring(data)
    if not root.tag.endswith("vector"):
        raise ValueError(f"XML não é VectorDrawable: {source_path}")
    vw = float(android_attr(root, "viewportWidth", "0"))
    vh = float(android_attr(root, "viewportHeight", "0"))
    if vw <= 0 or vh <= 0:
        raise ValueError("VectorDrawable sem viewport válida")
    width = re.sub(r"[^0-9.]", "", android_attr(root, "width", str(vw))) or str(vw)
    height = re.sub(r"[^0-9.]", "", android_attr(root, "height", str(vh))) or str(vh)
    chunks = []

    def walk(parent):
        for child in list(parent):
            tag = child.tag.rsplit("}", 1)[-1]
            if tag == "group":
                rotation = float(android_attr(child, "rotation", "0"))
                px = float(android_attr(child, "pivotX", "0"))
                py = float(android_attr(child, "pivotY", "0"))
                sx = float(android_attr(child, "scaleX", "1"))
                sy = float(android_attr(child, "scaleY", "1"))
                tx = float(android_attr(child, "translateX", "0"))
                ty = float(android_attr(child, "translateY", "0"))
                transform = (f"translate({tx + px:g} {ty + py:g}) "
                             f"rotate({rotation:g}) scale({sx:g} {sy:g}) "
                             f"translate({-px:g} {-py:g})")
                chunks.append(f'<g transform="{transform}">')
                walk(child)
                chunks.append("</g>")
            elif tag == "path":
                path_data = android_attr(child, "pathData", "")
                if not path_data:
                    continue
                fill, fill_opacity = android_color(android_attr(child, "fillColor", "#000000"),
                                                   float(android_attr(child, "fillAlpha", "1")))
                stroke, stroke_opacity = android_color(android_attr(child, "strokeColor", "@null"),
                                                       float(android_attr(child, "strokeAlpha", "1")))
                rule = "evenodd" if android_attr(child, "fillType", "nonZero") == "evenOdd" else "nonzero"
                attrs = [f'd="{html.escape(path_data, quote=True)}"',
                         f'fill="{fill}"', f'fill-opacity="{fill_opacity:g}"',
                         f'fill-rule="{rule}"']
                if stroke != "none":
                    attrs += [f'stroke="{stroke}"', f'stroke-opacity="{stroke_opacity:g}"',
                              f'stroke-width="{float(android_attr(child, "strokeWidth", "1")):g}"',
                              f'stroke-linecap="{android_attr(child, "strokeLineCap", "butt")}"',
                              f'stroke-linejoin="{android_attr(child, "strokeLineJoin", "miter")}"']
                chunks.append("<path " + " ".join(attrs) + "/>")
    walk(root)
    if not chunks:
        raise ValueError("VectorDrawable sem caminhos renderizáveis")
    return (f'<svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="{height}" '
            f'viewBox="0 0 {vw:g} {vh:g}">' + "".join(chunks) + "</svg>").encode("utf-8")

def render_image(item):
    """Gera prévia completa, mantendo proporção e sem recortar."""
    data = read_item(item)
    ext = PurePosixPath(item.path).suffix.lower()
    if ext in {".svg", ".svgz"} or item.mime == "image/svg+xml":
        import cairosvg, gzip
        if ext == ".svgz":
            data = gzip.decompress(data)
        png = cairosvg.svg2png(bytestring=data, output_width=1800)
        with Image.open(BytesIO(png)) as im:
            return png, im.width, im.height
    if ext == ".xml" or item.mime == "image/vnd.android.xml-drawable":
        import cairosvg
        svg = vector_xml_to_svg(data, item.apk, item.path)
        png = cairosvg.svg2png(bytestring=svg, output_width=1800)
        with Image.open(BytesIO(png)) as im:
            return png, im.width, im.height
    try:
        from pillow_heif import register_heif_opener
        register_heif_opener()
    except ImportError:
        pass
    try:
        import pillow_avif  # noqa: F401
    except ImportError:
        pass
    with Image.open(BytesIO(data)) as source:
        source.seek(0)  # primeiro quadro de GIF/APNG; original integral fica anexado
        im = ImageOps.exif_transpose(source).copy()
        im.load()
    if im.width < 1 or im.height < 1:
        raise ValueError("imagem sem dimensões")
    if max(im.size) > 6000:
        im.thumbnail((6000, 6000), Image.Resampling.LANCZOS)
    im = im.convert("RGBA")
    out = BytesIO()
    im.save(out, format="PNG", optimize=True)
    return out.getvalue(), im.width, im.height

def media_pdf(items, path, version, styles):
    if not items:
        raise RuntimeError("Nenhuma imagem foi encontrada nos APKs.")
    previews, failures = [], []
    for item in items:
        try:
            data, width, height = render_image(item)
            if width <= 0 or height <= 0:
                raise ValueError("dimensões inválidas")
            previews.append((item, data, width, height))
        except Exception as exc:
            failures.append(f"{item.edition}:{item.path} ({type(exc).__name__}: {exc})")
    if failures:
        raise RuntimeError("Prévia indisponível para uma ou mais imagens; o PDF não será publicado "
                           "com páginas brancas:\n" + "\n".join(failures))

    # Cada página tem a mesma proporção da imagem: sem cortes, deformação ou legenda.
    from reportlab.pdfgen import canvas
    from reportlab.lib.utils import ImageReader
    c = canvas.Canvas(str(path), pagesize=(595.0, 842.0), pageCompression=1)
    c.setTitle("Algorithomus - galeria completa de imagens")
    c.setAuthor("Projeto Algorithomus")
    c.setSubject(f"{len(previews)} imagens originais Android e Googlebook {version}")
    max_side = 842.0
    for item, image_data, pixel_w, pixel_h in previews:
        scale = max_side / max(pixel_w, pixel_h)
        page_w, page_h = pixel_w * scale, pixel_h * scale
        c.setPageSize((page_w, page_h))
        c.drawImage(ImageReader(BytesIO(image_data)), 0, 0, width=page_w, height=page_h,
                    preserveAspectRatio=False, mask="auto")
        c.showPage()
    c.save()

    # Anexa somente os binários originais de imagem. Áudios e vídeos são excluídos.
    embedded = path.with_suffix(".embedded.pdf")
    doc = fitz.open(path)
    try:
        for item, _, _, _ in previews:
            doc.embfile_add(item.attachment, read_item(item), filename=item.attachment,
                            ufilename=item.attachment,
                            desc=f"{item.edition} | {item.path} | {item.mime} | SHA-256 {item.sha}")
        doc.set_metadata({"title": "Algorithomus - galeria completa de imagens",
                          "author": "Projeto Algorithomus",
                          "subject": f"{len(previews)} imagens; sem áudio ou vídeo; versão {version}",
                          "keywords": "Algorithomus, galeria, imagens, Android, Googlebook"})
        doc.save(embedded, garbage=4, deflate=True)
    finally:
        doc.close()
    embedded.replace(path)

    # Valida todas as páginas, a cobertura integral e todos os anexos antes de publicar.
    check = fitz.open(path)
    try:
        if check.page_count != len(previews):
            raise RuntimeError(f"Páginas incorretas: {check.page_count} para {len(previews)} imagens.")
        if check.embfile_count() != len(previews):
            raise RuntimeError(f"Anexos incorretos: {check.embfile_count()} para {len(previews)} imagens.")
        for index, page in enumerate(check):
            page_images = page.get_images(full=True)
            if len(page_images) != 1:
                raise RuntimeError(f"Página {index + 1} sem exatamente uma imagem visível.")
            rects = page.get_image_rects(page_images[0][0])
            pr = page.rect
            if not rects or not any(abs(r.x0-pr.x0)<0.5 and abs(r.y0-pr.y0)<0.5
                                    and abs(r.x1-pr.x1)<0.5 and abs(r.y1-pr.y1)<0.5
                                    for r in rects):
                raise RuntimeError(f"Imagem cortada ou página vazia na página {index + 1}.")
        for index in range(check.embfile_count()):
            name = check.embfile_info(index).get("name", "").lower()
            if PurePosixPath(name).suffix not in IMG and PurePosixPath(name).suffix != ".xml":
                raise RuntimeError(f"Anexo que não é imagem: {name}")
            check.embfile_get(index)
    finally:
        check.close()

def history_pdf(path,version,styles):
    r,b,s=styles
    blocks=[
    ("1. O jogo original",[
    "O ponto de partida é a experiência web original do Algorithomus, publicada em https://algorithomus.com.br/. A interface apresenta um telefone virtual com tela inicial, aplicativos e jogos integrados. Os aplicativos nativos executam e integram essa experiência web em cada plataforma; o conteúdo original não foi substituído por uma recriação independente.",
    "O repositório conserva materiais capturados da experiência original e pacotes usados para montar a versão offline: um snapshot MHTML/HTML e os arquivos New.Folder.zip e New.Folder.1.1.zip, usados pela preparação. Entre os módulos centrais verificados estão js/main.js, js/engine.js e css/tokens.css.",
    "A experiência preserva elementos originais da página, incluindo o aviso sobre luzes piscantes. A documentação Windows também cita os jogos integrados Snake e Tetris. O foco do trabalho foi manter o conteúdo e acrescentar integração nativa."]),
    ("2. Preparação offline",[
    "O script android-native/tools/prepare_release_assets.py extrai os pacotes e os recursos do snapshot MHTML, reúne os arquivos em uma árvore e preserva os arquivos diferentes. Conteúdos idênticos podem ser deduplicados; quando há conflito no mesmo caminho, a versão do pacote 1.1 prevalece.",
    "A preparação seleciona a página HTML principal, ajusta referências locais, gera o ícone a partir da arte-mestre e verifica se os arquivos referenciados por HTML e CSS existem. Se referências obrigatórias estiverem ausentes, a preparação falha para evitar um pacote offline incompleto.",
    "O conteúdo validado fica em android-native/app/src/main/assets/www. Essa base web é compartilhada pelas edições Android e Googlebook. O Windows copia a mesma árvore para seus recursos locais."]),
    ("3. Versão Windows",[
    "A edição Windows é um aplicativo desktop nativo em C# com interface WPF. A experiência original é exibida pelo Microsoft Edge WebView2 dentro da janela. O projeto é direcionado a Windows 10 x64 (versão 1809 ou posterior) e Windows 11 x64.",
    "O aplicativo oferece tela cheia imersiva e integração com a área de trabalho: o menu Iniciar e a barra de tarefas podem aparecer quando o Windows recebe o foco; ao retornar ao jogo, a tela cheia é restaurada. O telefone virtual fica centralizado e redimensiona para caber na área disponível.",
    "Os controles incluem mouse, teclado físico, touchpad, tela sensível ao toque e controles compatíveis pela Gamepad API do WebView2. As setas navegam pela tela inicial quando nenhum app/jogo está aberto; dentro dos jogos, as teclas permanecem para a jogabilidade.",
    "O Windows usa uma cópia offline local e acompanha a conectividade, alternando entre arquivos locais e servidor quando necessário. F5 verifica a conexão e evita recarregar se a origem já está correta. O armazenamento do navegador é salvo em disco. O workflow compila o WPF e gera instaladores, com dependências como .NET Framework 4.8 e WebView2 Runtime."]),
    ("4. Versão Android",[
    "A edição Android usa uma Activity nativa em Kotlin e Android WebView para executar a experiência web. AndroidX WebViewAssetLoader disponibiliza os arquivos offline empacotados no APK por uma origem local. O projeto usa Gradle.",
    "O APK de telefone mantém orientação retrato e controle por toque. O teclado virtual continua disponível para digitação; teclado físico, mouse e controles externos são bloqueados nessa edição para preservar o comportamento de telefone.",
    "A conectividade é acompanhada pelo ConnectivityManager. Quando há internet validada, o app pode abrir o servidor oficial; sem acesso validado, usa a cópia offline incluída no APK. A troca pode acontecer automaticamente sem reiniciar o aplicativo.",
    "Na versão 1.0.9, o pacote de telefone é br.com.algorithomus.android."]),
    ("5. Edição Googlebook OS",[
    "Googlebook OS é uma variante Android nativa do mesmo projeto. Não é o executável Windows reempacotado: parte do módulo Android e compartilha Activity, WebView, recursos offline e lógica de rede, acrescentando layout e entrada para telas grandes.",
    "A Activity Googlebook é redimensionável, permite orientação livre e abre em tela cheia imersiva. O layout desktop mantém o telefone virtual centralizado e ajusta a escala ao espaço disponível, incluindo paisagem, retrato e janelas.",
    "A edição aceita teclado físico, mouse, trackpad, toque e controles compatíveis. Os scripts googlebook-desktop.js e googlebook-gamepad.js adaptam recursos de entrada sem depender de WPF, Win32 ou mensagens exclusivas do WebView2 Windows.",
    "Na versão 1.0.9, o pacote Googlebook é br.com.algorithomus.android.googlebook. O identificador é diferente do APK de telefone, permitindo instalar ambas as edições lado a lado."]),
    ("6. O que as versões compartilham",[
    "As três edições executam a experiência web original. O Windows usa WebView2; Android e Googlebook usam Android WebView. A integração com o sistema muda, mas o conteúdo HTML, JavaScript, CSS e mídias offline são preparados a partir da mesma fonte.",
    "O ícone é gerado a partir da arte-mestre. As rotinas de preparação verificam arquivos essenciais e referências locais para reduzir o risco de publicar uma compilação sem os recursos offline necessários."]),
    ("7. Compilação e testes",[
    "O workflow Android compila as variantes android e googlebook, valida políticas de entrada, manifestos e scripts, assina os APKs nos esquemas V1, V2, V3 e V4 e publica os dois arquivos na release Android-Googlebook-1.0.9. Os APKs são separados, mas ficam juntos na mesma página de lançamento.",
    "O workflow Windows compila a aplicação desktop e os instaladores x64. Os workflows automatizados verificam a compilação, a estrutura dos pacotes, assinaturas e regras de integração previstas no código.",
    "Uma compilação bem-sucedida no CI confirma construção e verificações automatizadas. Ela não substitui testes práticos em cada telefone, computador, trackpad, controle ou dispositivo Googlebook; o comportamento em hardware real precisa ser confirmado no aparelho."]),
    ("8. Resumo",[
    "O projeto adaptou a experiência web original do Algorithomus para três ambientes: aplicativo desktop Windows com WPF e WebView2; APK Android de telefone e toque; e APK Googlebook para telas grandes e entradas físicas. O conteúdo original continua sendo a experiência executada. As camadas nativas acrescentam integração com o sistema, controles, tela cheia, conectividade e execução offline."])
    ]
    story=[Spacer(1,16*mm),Paragraph("Algorithomus",s["title"]),
      Paragraph("História do jogo e desenvolvimento para Windows, Android e Googlebook OS",s["sub"]),
      Paragraph(f"Relatório técnico - versão de referência {html.escape(version)}",s["sub"])]
    for heading,paragraphs in blocks:
        story.append(Paragraph(heading,s["head"]))
        for p in paragraphs: story.append(Paragraph(html.escape(p),s["body"]))
    story.append(Paragraph("Referências do repositório",s["head"]))
    for ref in ["README.md - visão geral.","android-native/README.md - edições Android e Googlebook.",
      "android-native/tools/prepare_release_assets.py - preparação offline.",
      "android-native/app/src/main/kotlin/br/com/algorithomus/android/MainActivity.kt - integração Android.",
      "windows-native/README.md - recursos e compilação Windows.",
      "windows-native/tools/prepare_windows_assets.py - recursos Windows.",
      ".github/workflows/android-native.yml e windows-native.yml - fluxos de compilação."]:
        story.append(Paragraph("&#8226; "+html.escape(ref),s["body"]))
    SimpleDocTemplate(str(path),pagesize=A4,rightMargin=19*mm,leftMargin=19*mm,topMargin=18*mm,bottomMargin=22*mm,
      title="Algorithomus - história e desenvolvimento",author="Projeto Algorithomus").build(story,onFirstPage=footer,onLaterPages=footer)
    doc=fitz.open(path); tmp=path.with_suffix(".check.pdf")
    try:
        if doc.page_count<2 or sum(len(page.get_text()) for page in doc)<1000: raise RuntimeError("Relatório incompleto: páginas ou texto insuficientes.")
        doc.set_metadata({"title":"Algorithomus - história do jogo e desenvolvimento multiplataforma","author":"Projeto Algorithomus",
          "subject":f"Windows, Android e Googlebook OS - versão {version}"})
        doc.save(tmp,garbage=4,deflate=True)
    finally: doc.close()
    tmp.replace(path)

def main():
    p=argparse.ArgumentParser()
    p.add_argument("--android-apk",required=True,type=Path); p.add_argument("--googlebook-apk",required=True,type=Path)
    p.add_argument("--output-dir",required=True,type=Path); p.add_argument("--version",required=True)
    a=p.parse_args()
    for apk in (a.android_apk,a.googlebook_apk):
        if not apk.is_file() or not zipfile.is_zipfile(apk): raise SystemExit(f"APK inválido: {apk}")
    items=scan(a.android_apk,"Android")+scan(a.googlebook_apk,"Googlebook")
    if not items: raise SystemExit("Nenhum arquivo de imagem encontrado nos APKs.")
    a.output_dir.mkdir(parents=True,exist_ok=True)
    media=a.output_dir/f"Algorithomus-Imagens-APK-{a.version}.pdf"
    history=a.output_dir/f"Algorithomus-Historia-e-Desenvolvimento-{a.version}.pdf"
    print(f"[inventário] {len(items)} imagens; somente arquivos de imagem serão incluídos.")
    st=setup_styles(); media_pdf(items,media,a.version,st); history_pdf(history,a.version,st)
    print(f"[OK] {media} ({media.stat().st_size} bytes)")
    print(f"[OK] {history} ({history.stat().st_size} bytes)")
    print(f"[OK] {len(items)} imagens originais anexadas; uma imagem por página, sem áudio ou vídeo.")

if __name__=="__main__": main()
