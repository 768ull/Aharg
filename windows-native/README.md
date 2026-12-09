# Algorithomus para Windows

Aplicativo desktop para Windows 10 x64 (versão 1809 ou posterior) e Windows 11 x64. A janela e os comandos externos são integrados em WPF; o conteúdo do simulador existente é apresentado no Microsoft Edge WebView2, dentro do aplicativo.

## Recursos da versão Windows

- Janela desktop redimensionável que inicia maximizada.
- Telefone virtual mantido em retrato, centralizado e ampliado automaticamente até o máximo que cabe na área útil, sem cortar a moldura ou a tela.
- Entrada nativa do Windows: mouse, teclado físico, touchpad de notebook e tela sensível ao toque.
- Leitura de controles compatíveis pela Gamepad API do WebView2, com encaminhamento dos comandos aos jogos integrados reconhecidos.
- Cópia offline completa do Algorithomus, extraída e verificada a partir dos mesmos três pacotes originais usados para preparar a versão Android.
- Ícone oficial gerado a partir da arte-mestre do projeto.
- Alternância entre o servidor configurado e os arquivos locais embutidos no instalador.

## Como funciona a conexão

Ao iniciar, o aplicativo testa o endereço configurado. Se o servidor estiver acessível, usa a versão online. Se não estiver, abre a cópia offline incluída no aplicativo. Enquanto está aberto, verifica novamente a conexão a cada 25 segundos e volta ao servidor quando ele responde.

A rede Wi-Fi, sozinha, não é um servidor de jogo. Para usar um servidor dentro da rede local, é necessário que exista um servidor HTTP ou HTTPS ativo e acessível no computador ou dispositivo que o hospeda.

O endereço é configurado em:

    %APPDATA%\\Algorithomus\\server-url.txt

O botão "Servidor local" abre esse arquivo no Bloco de Notas. Exemplo de endereço em uma rede local:

    http://192.168.1.20:8080/

Salve o endereço e clique em "Recarregar". Para voltar ao servidor oficial, deixe:

    https://algorithomus.com.br/

Sem servidor local ou internet, o aplicativo usa os arquivos offline incluídos.

## Instaladores do Windows

A versão compacta é a opção principal e mantém dentro do EXE todos os arquivos do jogo, vídeos, áudios, imagens, scripts, fontes e o ícone oficial. Ela inclui pequenos instaladores de dependências: se o .NET Framework 4.8 ou o WebView2 Runtime já estiver instalado, eles são ignorados; se estiverem faltando, o instalador compacto baixa os componentes necessários da Microsoft durante a instalação. Portanto, em um PC que não tenha essas dependências, é necessária uma conexão com a internet durante essa etapa.

A versão Offline Setup também inclui os instaladores completos do .NET Framework 4.8 e do WebView2 Runtime. Ela serve para instalar o aplicativo e suas dependências sem precisar de internet, mas ocupa muito mais espaço.

Em ambas as versões, os arquivos do próprio Algorithomus permanecem disponíveis localmente depois da instalação; o modo offline do jogo não depende da internet.

## Compilação

O workflow .github/workflows/windows-native.yml:
1. Baixa os três pacotes-fonte originais usados pela versão Android.
2. Extrai, mescla, deduplica e audita o site offline completo.
3. Copia o payload auditado e gera o ícone Windows.
4. Restaura, compila e publica o aplicativo WPF com WebView2.
5. Baixa os instaladores web e offline oficiais das dependências Microsoft e verifica suas assinaturas Authenticode.
6. Compila os dois instaladores EXE, publica-os em uma Release Windows separada e salva ambos como artefatos do workflow.

## Limites conhecidos

O instalador é x64; não é destinado a Windows de 32 bits ou Windows ARM64. A compilação automática confirma que o código foi construído e os arquivos foram empacotados, mas não substitui o teste do aplicativo em computadores físicos, drivers de touchpad, modelos de gamepad ou configurações particulares do Windows.
