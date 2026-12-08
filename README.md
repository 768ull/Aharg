# Algorithomus — Android nativo

Aplicativo Android nativo em Kotlin, com WebView e AndroidX WebKit.

## Características
- APK Android instalável, não um atalho de navegador.
- WebView com AndroidX WebKit 1.18.0.
- Online: abre https://algorithomus.com.br/.
- Offline: incorpora HTML, CSS, JavaScript, imagens, áudio e vídeo extraídos dos pacotes do pré-lançamento Android.
- Tenta abrir o servidor primeiro e usa recursos locais quando a rede ou o servidor falha.
- Tela imersiva de ponta a ponta, incluindo recortes/câmera frontal e barras do sistema ocultas.
- Ícone original extraído dos recursos existentes.
- Validação das referências locais antes de compilar. O build é interrompido se faltar recurso referenciado.

## Ambiente
- Android SDK / compileSdk 37 / targetSdk 37
- Android Gradle Plugin 9.5.0
- Gradle 9.9.3
- JDK 27
- AndroidX WebKit 1.18.0

## Assinatura
O workflow gera V1, V2, V3 e V4. As assinaturas V1/V2/V3 ficam dentro do APK; V4 é entregue em arquivo .idsig separado.

Configure estes GitHub Actions secrets:
- ANDROID_KEYSTORE_BASE64
- ANDROID_KEYSTORE_PASSWORD
- ANDROID_KEY_ALIAS
- ANDROID_KEY_PASSWORD

## Build
O workflow em .github/workflows/android-native.yml baixa os pacotes únicos do pré-lançamento Android, extrai e combina as mídias, valida os arquivos offline, compila, assina e envia o APK e o .idsig ao mesmo pré-lançamento.
