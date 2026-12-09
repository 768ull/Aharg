# Algorithomus — Android nativo e Googlebook OS

Projeto Android nativo baseado no APK estável **1.0.8**, com duas edições independentes geradas pelo mesmo projeto Gradle.

## Edição Android
- Mantém o identificador de pacote original `br.com.algorithomus.android`.
- Mantém o modo retrato e o controle pela tela sensível ao toque.
- Teclado virtual do Android continua disponível para digitação.
- Teclados físicos, mouse e controles externos continuam bloqueados nesta edição.

## Edição Googlebook OS
- APK Android nativo separado, com pacote `br.com.algorithomus.android.googlebook`.
- Usa o mesmo aplicativo nativo, WebView, arquivos offline, mídia, salvamento e detecção de conectividade da base Android.
- Atividade redimensionável, sem bloqueio de orientação, preparada para janelas, paisagem, retrato e multitarefa.
- Mantém as barras e controles do sistema visíveis, deixando a janela e o gerenciamento de janelas para o Googlebook OS.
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

O workflow `.github/workflows/android-native.yml` valida separadamente a política de entrada das duas edições, compila ambos os APKs e os assina com V1/V2/V3/V4. A edição Android continua na Release **Android-APK-1.0.8**. A nova edição será publicada separadamente como **Googlebook-OS-APK-1.0.8**.

A edição Googlebook usa o mesmo conteúdo web offline e os mesmos recursos nativos já empacotados no APK Android. Nenhum componente do Windows é executado dentro do Googlebook OS.

## Testes
O CI verifica compilação, manifestos, scripts JavaScript, assinatura e integridade dos APKs. A confirmação final de janelas redimensionáveis, teclado, trackpad e gamepad requer teste em um dispositivo Googlebook OS real ou no ambiente desktop oficial do Android Studio.
