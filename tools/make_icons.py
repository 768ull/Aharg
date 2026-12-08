#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Gera os icones oficiais do launcher a partir da arte do usuario.

A arte original (maca dividida em verde e vermelho, olho de iris amarela,
tentaculos listrados, fundo em degrade escuro e o titulo "Algorithomus
ARG") e distribuida como scripts/icon_master_com_titulo.b64 (codificacao
base64 da imagem mestre). Este script decodifica a mestre e gera:

- mipmap-*/ic_launcher.png            icone classico (SDK 21 a 25);
- mipmap-*/ic_launcher_round.png      circulo com a arte inteira visivel;
- mipmap-*/ic_launcher_background.png fundo escuro do icone adaptativo;
- mipmap-*/ic_launcher_foreground.png arte integral dentro da zona
  segura do icone adaptativo (nenhum detalhe e cortado pela mascara);
- mipmap-*/ic_launcher_monochrome.png silhueta branca para o tema de
  icones monocromaticos do Android 13 ou superior.

O icone adaptativo em si (mipmap-anydpi-v26/ic_launcher.xml) esta
comitado no repositorio e referencia essas camadas.
"""
import base64
import io
import os

from PIL import Image, ImageDraw, ImageOps

HERE = os.path.dirname(os.path.abspath(__file__))
MASTER_PATH = os.path.join(HERE, "icon_master_com_titulo.b64")
RES = os.path.normpath(os.path.join(HERE, "..", "app", "src", "main", "res"))

LEGACY = {"mdpi": 48, "hdpi": 72, "xhdpi": 96, "xxhdpi": 144, "xxxhdpi": 192}
ADAPTIVE = {"mdpi": 108, "hdpi": 162, "xhdpi": 216, "xxhdpi": 324, "xxxhdpi": 432}

# Degrade do fundo do icone adaptativo (azul profundo para quase preto),
# na mesma linha do fundo da arte original.
BG_TOP = (14, 22, 40)
BG_BOTTOM = (3, 5, 10)

# Limiar de luminancia para separar a silhueta do fundo escuro.
MONO_THRESHOLD = 60

# Proporcao da arte integral na camada frontal do icone adaptativo:
# 44% do quadro mantem TODA a arte dentro da zona segura circular
# (raio de 33dp em um quadro de 108dp), de modo que nenhum detalhe
# (olho, tentaculos, titulo, bordas do fundo) e cortado pela mascara.
SAFE_FIT = 0.44

# Proporcao da arte no icone redondo classico: 70% cabe inteira no circulo.
ROUND_FIT = 0.70


def load_master():
    with open(MASTER_PATH, "r", encoding="utf-8") as handle:
        encoded = "".join(line.strip() for line in handle if line.strip())
    raw = base64.b64decode(encoded)
    master = Image.open(io.BytesIO(raw)).convert("RGBA")
    width, height = master.size
    side = min(width, height)
    left = (width - side) // 2
    top = (height - side) // 2
    master = master.crop((left, top, left + side, top + side))
    print("[icons] arte mestre carregada (%dx%d)" % master.size)
    return master


def circle_mask(size):
    big = size * 4
    mask = Image.new("L", (big, big), 0)
    draw = ImageDraw.Draw(mask)
    draw.ellipse((0, 0, big - 1, big - 1), fill=255)
    return mask.resize((size, size), Image.Resampling.LANCZOS)


def make_round(master, size):
    canvas = make_background(size)
    inner = int(size * ROUND_FIT)
    art = master.resize((inner, inner), Image.Resampling.LANCZOS)
    off = (size - inner) // 2
    canvas.paste(art, (off, off), art)
    canvas.putalpha(circle_mask(size))
    return canvas


def make_background(size):
    image = Image.new("RGBA", (size, size))
    pixels = image.load()
    last = max(1, size - 1)
    for y in range(size):
        ratio = float(y) / last
        red = int(BG_TOP[0] + (BG_BOTTOM[0] - BG_TOP[0]) * ratio)
        green = int(BG_TOP[1] + (BG_BOTTOM[1] - BG_TOP[1]) * ratio)
        blue = int(BG_TOP[2] + (BG_BOTTOM[2] - BG_TOP[2]) * ratio)
        for x in range(size):
            pixels[x, y] = (red, green, blue, 255)
    return image


def make_foreground(master, size):
    canvas = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    inner = int(size * SAFE_FIT)
    art = master.resize((inner, inner), Image.Resampling.LANCZOS)
    off = (size - inner) // 2
    canvas.paste(art, (off, off), art)
    return canvas


def make_monochrome(master, size):
    inner = int(size * SAFE_FIT)
    art = master.resize((inner, inner), Image.Resampling.LANCZOS)
    gray = ImageOps.grayscale(art)
    alpha = gray.point(lambda value: 255 if value > MONO_THRESHOLD else 0)
    canvas = Image.new("RGBA", (size, size), (255, 255, 255, 0))
    silhouette = Image.new("RGBA", (inner, inner), (255, 255, 255, 255))
    off = (size - inner) // 2
    canvas.paste(silhouette, (off, off), alpha)
    return canvas


def save(image, folder, name):
    path = os.path.join(RES, folder, name)
    image.save(path, optimize=True)
    print("[icons] %s" % path)


def write_adaptive_xml():
    adaptive = os.path.join(RES, "mipmap-anydpi-v26")
    os.makedirs(adaptive, exist_ok=True)
    xml = '''<?xml version="1.0" encoding="utf-8"?>
<adaptive-icon xmlns:android="http://schemas.android.com/apk/res/android">
    <background android:drawable="@mipmap/ic_launcher_background"/>
    <foreground android:drawable="@mipmap/ic_launcher_foreground"/>
    <monochrome android:drawable="@mipmap/ic_launcher_monochrome"/>
</adaptive-icon>
'''
    for name in ("ic_launcher.xml", "ic_launcher_round.xml"):
        with open(os.path.join(adaptive, name), "w", encoding="utf-8") as handle:
            handle.write(xml)


def main():
    master = load_master()
    for density, size in LEGACY.items():
        folder = "mipmap-%s" % density
        os.makedirs(os.path.join(RES, folder), exist_ok=True)
        save(master.resize((size, size), Image.Resampling.LANCZOS), folder, "ic_launcher.png")
        save(make_round(master, size), folder, "ic_launcher_round.png")
    for density, size in ADAPTIVE.items():
        folder = "mipmap-%s" % density
        os.makedirs(os.path.join(RES, folder), exist_ok=True)
        save(make_background(size), folder, "ic_launcher_background.png")
        save(make_foreground(master, size), folder, "ic_launcher_foreground.png")
        save(make_monochrome(master, size), folder, "ic_launcher_monochrome.png")
    write_adaptive_xml()
    print("[icons] concluido: arte mestre original em todas as densidades e camadas adaptativas")


if __name__ == "__main__":
    main()
