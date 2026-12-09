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

def media_pdf(items,path,version,styles):
    r,b,s=styles
    counts={k:sum(x.kind==k for x in items) for k in ("image","audio","video")}
    story=[Spacer(1,20*mm),Paragraph("Algorithomus",s["title"]),
      Paragraph("Catálogo integral de mídias e imagens dos APKs",s["sub"]),
      Paragraph(f"Edições Android e Googlebook OS - versão {html.escape(version)}",s["sub"]),
      Paragraph(f"Total de arquivos encontrados: {len(items)}",s["body"])]
    rows=[["Tipo","Arquivos"],["Imagens",str(counts["image"])],["Áudios",str(counts["audio"])],["Vídeos",str(counts["video"])],["TOTAL",str(len(items))]]
    table=Table(rows,colWidths=[65*mm,45*mm],repeatRows=1)
    table.setStyle(TableStyle([("BACKGROUND",(0,0),(-1,0),colors.HexColor("#173B54")),("TEXTCOLOR",(0,0),(-1,0),colors.white),
      ("FONTNAME",(0,0),(-1,-1),r),("FONTNAME",(0,0),(-1,0),b),("GRID",(0,0),(-1,-1),.4,colors.HexColor("#CBD6DE")),
      ("ROWBACKGROUNDS",(0,1),(-1,-1),[colors.white,colors.HexColor("#F3F7FA")]),("VALIGN",(0,0),(-1,-1),"MIDDLE"),
      ("LEFTPADDING",(0,0),(-1,-1),7),("TOPPADDING",(0,0),(-1,-1),7),("BOTTOMPADDING",(0,0),(-1,-1),7)]))
    story += [Spacer(1,7*mm),table,Spacer(1,7*mm),Paragraph("Arquivos originais",s["head"]),
      Paragraph("Cada arquivo original está incorporado integralmente como anexo do PDF. Abra o painel de anexos de um leitor compatível para salvar o binário. Cada página mostra a edição, o caminho interno, o tipo MIME, o tamanho e o SHA-256. Imagens animadas mostram a primeira prévia, mas o arquivo completo permanece anexado.",s["body"]),PageBreak()]
    for i,item in enumerate(items,1):
        story.append(Paragraph(f"{i:04d}. {html.escape(item.path)}",s["item"]))
        details=[["Edição",item.edition],["Caminho no APK",item.path],["Tipo",f"{item.kind} ({item.mime})"],
                 ["Tamanho",size(item.size)],["SHA-256",item.sha],["Anexo",item.attachment]]
        t=Table([[Paragraph(html.escape(str(k)),s["small"]),Paragraph(html.escape(str(v)),s["small"])] for k,v in details],colWidths=[38*mm,130*mm])
        t.setStyle(TableStyle([("BACKGROUND",(0,0),(0,-1),colors.HexColor("#EDF3F6")),("GRID",(0,0),(-1,-1),.35,colors.HexColor("#D5DFE6")),
          ("VALIGN",(0,0),(-1,-1),"TOP"),("LEFTPADDING",(0,0),(-1,-1),6),("TOPPADDING",(0,0),(-1,-1),5),("BOTTOMPADDING",(0,0),(-1,-1),5)]))
        story += [t,Spacer(1,4*mm)]
        data=read_item(item)
        if item.kind=="image":
            try:
                if item.path.lower().endswith((".svg",".svgz")):
                    import cairosvg, gzip
                    if item.path.lower().endswith(".svgz"): data=gzip.decompress(data)
                    image_data=cairosvg.svg2png(bytestring=data,output_width=1400)
                else:
                    with Image.open(BytesIO(data)) as im:
                        frames=getattr(im,"n_frames",1); im.seek(0); im=ImageOps.exif_transpose(im); im.thumbnail((1500,1000))
                        if im.mode in ("RGBA","LA") or "transparency" in im.info:
                            rgba=im.convert("RGBA"); bg=Image.new("RGBA",rgba.size,(255,255,255,255)); bg.alpha_composite(rgba); im=bg.convert("RGB")
                        else: im=im.convert("RGB")
                        buff=BytesIO(); im.save(buff,"PNG",optimize=True); image_data=buff.getvalue()
                with Image.open(BytesIO(image_data)) as im: w,h=im.size
                factor=min(165*mm/w,100*mm/h,1.0)
                story.append(PdfImage(BytesIO(image_data),width=w*factor,height=h*factor))
                story.append(Paragraph("Prévia visual; o arquivo de imagem original está anexado.",s["small"]))
            except Exception as exc:
                story.append(Paragraph(f"Prévia indisponível para este formato ({type(exc).__name__}); original integral anexado.",s["small"]))
        elif item.kind=="audio":
            story.append(Paragraph("Arquivo de áudio original integral anexado ao PDF.",s["small"]))
        else:
            story.append(Paragraph("Arquivo de vídeo original integral anexado ao PDF.",s["small"]))
        if i<len(items): story.append(PageBreak())
    SimpleDocTemplate(str(path),pagesize=A4,rightMargin=18*mm,leftMargin=18*mm,topMargin=17*mm,bottomMargin=22*mm,
      title="Algorithomus - catálogo de mídias",author="Projeto Algorithomus").build(story,onFirstPage=footer,onLaterPages=footer)
    embedded=path.with_suffix(".embedded.pdf"); doc=fitz.open(path)
    try:
        for item in items:
            doc.embfile_add(item.attachment,read_item(item),filename=item.attachment,ufilename=item.attachment,
              desc=f"{item.edition} | {item.path} | {item.mime} | SHA-256 {item.sha}")
        doc.set_metadata({"title":"Algorithomus - catálogo integral de mídias e imagens","author":"Projeto Algorithomus",
          "subject":f"{len(items)} originais anexados; versão {version}","keywords":"Algorithomus, imagens, áudio, vídeo"})
        doc.save(embedded,garbage=4,deflate=True)
    finally: doc.close()
    embedded.replace(path)
    check=fitz.open(path)
    try:
        if check.embfile_count()!=len(items): raise RuntimeError(f"Anexos faltantes: {check.embfile_count()} de {len(items)}.")
        if check.page_count<len(items)+1: raise RuntimeError("Faltam páginas no catálogo.")
        for n in range(check.embfile_count()): check.embfile_get(n)
    finally: check.close()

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
    if not items: raise SystemExit("Nenhum arquivo de imagem, áudio ou vídeo encontrado.")
    a.output_dir.mkdir(parents=True,exist_ok=True)
    media=a.output_dir/f"Algorithomus-Midias-e-Imagens-APK-{a.version}.pdf"
    history=a.output_dir/f"Algorithomus-Historia-e-Desenvolvimento-{a.version}.pdf"
    print(f"[inventário] {len(items)} arquivos; "+", ".join(f"{k}={sum(x.kind==k for x in items)}" for k in ("image","audio","video")))
    st=setup_styles(); media_pdf(items,media,a.version,st); history_pdf(history,a.version,st)
    print(f"[OK] {media} ({media.stat().st_size} bytes)")
    print(f"[OK] {history} ({history.stat().st_size} bytes)")
    print(f"[OK] {len(items)} arquivos originais anexados e conferidos.")

if __name__=="__main__": main()
