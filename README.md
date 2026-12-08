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
