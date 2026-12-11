# Algorithomus

Este repositório reúne os arquivos de origem do Algorithomus e o aplicativo Android nativo.

## Projeto Android nativo

O projeto Android foi separado na pasta [`android-native/`](android-native/), incluindo:
- módulo Android em Kotlin;
- configuração Gradle própria;
- scripts de preparação das mídias offline;
- arte mestre e gerador do ícone oficial.

O APK é compilado e assinado pelo workflow [`android-native.yml`](.github/workflows/android-native.yml) e publicado como arquivo separado na Release **Android**. O binário não é versionado na raiz do Git para evitar aumentar o histórico do repositório.

## Arquivos de origem

Os arquivos originais HTML/MHTML, PDFs e pacotes usados para montar a experiência offline permanecem na raiz e/ou como anexos da Release. Eles são entradas do processo de compilação, não arquivos de saída do projeto Android.

## Projeto para Linux e Chrome OS

A pasta [linux-native/](linux-native/) contém a distribuição para computadores Linux e Chromebooks:
- Linux: pacote Debian/Ubuntu (.deb) e pacote portátil (.tar.gz), usando o Chrome/Chromium do próprio sistema.
- Chrome OS: PWA instalável pelo Chrome, com servidor local iniciado pelo ambiente Linux (Crostini).
- Ambos usam o mesmo payload offline preparado pelos builds Android/Googlebook e Windows, inclusive os nove miniaplicativos.
- A interface local é armazenada em cache; as rotas de API e os recursos ausentes continuam conectados ao servidor oficial.

A compilação e publicação são automatizadas pelo workflow [linux-chromeos.yml](.github/workflows/linux-chromeos.yml). Os downloads são publicados na Release [Linux-ChromeOS-1.0.16](https://github.com/768ull/Aharg/releases/tag/Linux-ChromeOS-1.0.16).

A versão Chrome OS PWA é adicional ao APK Googlebook OS já publicado na release Android-Googlebook.
