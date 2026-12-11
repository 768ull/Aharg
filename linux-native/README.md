# Algorithomus para Linux e Chrome OS

A pasta `linux-native/` contém a distribuição desktop da mesma base offline usada pelos projetos Android/Googlebook e Windows deste repositório.

## Linux

**Debian/Ubuntu:** baixe `algorithomus_1.0.16_all.deb` na release Linux/Chrome OS e instale:

```bash
sudo apt install ./algorithomus_1.0.16_all.deb
```

Abra **Algorithomus** no menu de aplicativos. Requisitos: Node.js 18+ e Chrome/Chromium ou navegador padrão do sistema.

**Outras distribuições:** extraia `Algorithomus-Linux-Portable-1.0.16.tar.gz` e execute `./launch.sh`.

O Linux usa o Chrome/Chromium do computador em modo de aplicativo, sem empacotar Electron ou um navegador próprio. Os dados do jogo ficam no perfil dedicado do navegador.

## Chrome OS

Esta distribuição é uma PWA instalada pelo Chrome OS e usa o ambiente Linux (Crostini) apenas para manter o servidor local que fornece os arquivos offline.

1. Ative o ambiente Linux nas configurações do Chrome OS.
2. Extraia `Algorithomus-ChromeOS-PWA-1.0.16.zip` em **Arquivos > Arquivos do Linux**.
3. Abra o Terminal Linux e execute:

   `sudo apt update && sudo apt install nodejs xdg-utils`

4. Entre na pasta `Algorithomus-ChromeOS` e execute `./start-chromeos.sh`.
5. No Chrome que abrir, use o menu e escolha **Instalar Algorithomus**.

O endereço local é `http://localhost:41816`. O servidor local precisa permanecer em execução durante o uso da PWA.

> O APK Googlebook OS continua disponível separadamente na release Android-Googlebook. A PWA Chrome OS é uma edição adicional para instalar como aplicativo do Chrome.

## Internet e modo offline

- A interface, o código, os estilos e as mídias são extraídos do mesmo payload original preparado pelo workflow Android.
- O Chrome/Chromium executa os arquivos locais e a PWA guarda cópias estáticas em cache.
- As chamadas `/api/` e arquivos ausentes no payload local são encaminhados ao servidor oficial `algorithomus.com.br`.
- Operações que dependem de dados do servidor continuam precisando de internet. O cache offline preserva os arquivos estáticos, não transforma APIs remotas em APIs offline.

## Limite

Esta versão é uma distribuição desktop da aplicação web original, não uma reconstrução de cada tela como widgets nativos de GTK ou do Chrome OS. Ela não usa o WebView do APK Android nem incorpora Electron. Usa o navegador do sistema.
