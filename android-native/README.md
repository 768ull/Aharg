# Algorithomus — Android nativo

Projeto Android independente, separado dos demais arquivos do repositório.

## Conteúdo
- `app/`: aplicativo nativo Kotlin, AndroidX WebKit e recursos offline.
- `tools/`: preparação das mídias, verificação de recursos e geração do ícone oficial.
- `build.gradle.kts`, `settings.gradle.kts` e `gradle.properties`: configuração Gradle deste projeto.

## Compilação
Na raiz do repositório:

```bash
python android-native/tools/prepare_release_assets.py
gradle --no-daemon --stacktrace -p android-native :app:assembleRelease
```

O workflow do GitHub Actions fica em `.github/workflows/android-native.yml`, pois o GitHub exige esse caminho. Ele compila este projeto, assina o APK com V1/V2/V3/V4 e envia o APK e o arquivo `.idsig` à Release **Android**.

Os arquivos HTML/MHTML e os pacotes de origem permanecem separados na raiz/Release; a pasta `android-native/` contém somente o projeto nativo e suas ferramentas.
