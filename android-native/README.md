# Algorithomus — Android nativo e Googlebook OS

Projeto Android nativo baseado na versão **1.0.10**, com duas edições independentes geradas pelo mesmo projeto Gradle e publicadas juntas na mesma página de lançamento.

## Edição Android
- Mantém o identificador de pacote original `br.com.algorithomus.android`.
- Mantém o modo retrato e o controle pela tela sensível ao toque.
- Teclado virtual do Android continua disponível para digitação.
- Teclados físicos, mouse e controles externos continuam bloqueados nesta edição.

## Edição Googlebook OS
- APK Android nativo separado, com pacote `br.com.algorithomus.android.googlebook`.
- Usa o mesmo aplicativo nativo, WebView, arquivos offline, mídia, salvamento e detecção de conectividade da base Android.
- Atividade redimensionável, sem bloqueio de orientação, preparada para janelas, paisagem, retrato e multitarefa.
- Abre em tela cheia imersiva, ocultando as barras de status e navegação do Android, inclusive quando instalado e testado em um telefone.
- Continua com atividade redimensionável, sem bloqueio de orientação, preparada para janelas, paisagem, retrato e multitarefa no Googlebook OS.
- Aceita teclado físico, mouse, trackpad, toque e controles compatíveis.
- Inclui layout desktop com o telefone virtual centralizado e dimensionado dinamicamente, atalhos de teclado e mapeamento opcional de gamepad.
- Os recursos de entrada e layout foram adaptados a partir da edição Windows, sem dependência de WPF, Win32 ou mensagens nativas do WebView2 do Windows.
- Preserva o funcionamento online/offline nativo do Android por meio de `ConnectivityManager`.

## Compilação
Na raiz do repositório:

```bash
python android-native/tools/prepare_release_assets.py
gradle --no-daemon --stacktrace -p android-native :app:assembleAndroidRelease :app:assembleGooglebookRelease
```

O workflow `.github/workflows/android-native.yml` valida separadamente a política de entrada e o modo de tela cheia das duas edições, compila ambos os APKs e os assina com V1/V2/V3/V4. Os dois arquivos — **Algorithomus-Android-Native-1.0.10.apk** e **Algorithomus-Googlebook-OS-1.0.10.apk** — são publicados juntos na mesma página **Android-Googlebook-1.0.10**, com downloads separados. O APK de telefone mantém retrato e touch-only; o APK Googlebook usa tela cheia, orientação livre e controles físicos.

A edição Googlebook usa o mesmo conteúdo web offline e os mesmos recursos nativos já empacotados no APK Android. Nenhum componente do Windows é executado dentro do Googlebook OS.

## Estabilidade da inicialização offline

A página principal mantém os elementos de vídeo e animação decorativa ocultos até que todas as folhas de estilo do aplicativo sejam carregadas. Isso evita que o WebView mostre os elementos HTML em seu tamanho padrão durante a primeira renderização. Se um CSS ou JavaScript essencial da cópia local falhar, a atividade tenta recarregar a página local uma única vez sem usar o cache; a tentativa é compartilhada pelas edições Android e Googlebook.

## Capturas reais do aplicativo

O workflow `.github/workflows/capture-app-screenshots.yml` usa um Android Virtual Device para abrir os APKs temporários de captura das edições Android e Googlebook OS. O capturador aceita o aviso original, espera a inicialização, registra as telas iniciais e tenta abrir cada ícone/aplicativo visível pela interface normal. Quando a tela do aplicativo tem rolagem, também salva capturas adicionais das partes seguintes.

- Os resultados são arquivos PNG reais, separados em pastas `Android` e `Googlebook-OS`.
- O ZIP também inclui um manifesto com as capturas que foram abertas e eventuais telas que não puderam ser acessadas.
- O Android virtual é mantido offline para usar o conteúdo incluído no APK.
- O build temporário `capture` habilita Chrome DevTools Protocol apenas durante a automação. Os builds `release` continuam com `WebView.setWebContentsDebuggingEnabled(false)`.
- O ZIP é publicado numa release separada chamada `Capturas-Algorithomus-1.0.10`; não é criado PDF.

O capturador não tenta adivinhar ou contornar padrões de bloqueio da experiência. Se a progressão normal deixar a tela inicial bloqueada, a imagem da tela de bloqueio fica registrada no manifesto.

## Testes
O CI verifica compilação, manifestos, scripts JavaScript, assinatura e integridade dos APKs. A confirmação final de janelas redimensionáveis, teclado, trackpad e gamepad requer teste em um dispositivo Googlebook OS real ou no ambiente desktop oficial do Android Studio.
