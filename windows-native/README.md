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

    %APPDATA%\Algorithomus\server-url.txt

O botão "Servidor local" abre esse arquivo no Bloco de Notas. Exemplo de endereço em uma rede local:

    http://192.168.1.20:8080/

Salve o endereço e clique em "Recarregar". Para voltar ao servidor oficial, deixe:

    https://algorithomus.com.br/

Sem servidor local ou internet, o aplicativo usa os arquivos offline incluídos.

## Dependências e instalador

O instalador EXE inclui:
- Executável desktop e bibliotecas WPF/WebView2 do aplicativo.
- Arquivos HTML, JavaScript, CSS, imagens, vídeos, áudios, fontes e demais mídias locais que passaram pela auditoria offline.
- Ícone ICO oficial.
- Instalador autônomo x64 do Microsoft Edge WebView2 Runtime, instalado somente quando o Runtime ainda não existe no computador.
- Instalador offline do Microsoft .NET Framework 4.8, executado somente quando a versão necessária não está instalada.

A preparação Windows chama o mesmo prepare_release_assets.py da versão Android antes de copiar o payload para o aplicativo desktop. Assim, a lista de arquivos não é inventada nem reduzida manualmente para o pacote Windows.

## Compilação

O workflow .github/workflows/windows-native.yml executa em Windows x64:
1. Baixa a Release Android com os três arquivos-fonte originais.
2. Extrai, mescla, deduplica e audita o site e suas referências locais.
3. Copia o payload offline auditado e gera o ícone Windows.
4. Restaura e compila o projeto WPF com WebView2.
5. Baixa os instaladores offline oficiais de dependências Microsoft e verifica suas assinaturas Authenticode.
6. Cria o instalador EXE com Inno Setup, publica uma Release Windows separada e salva um artefato de build.

## Limites conhecidos

O primeiro instalador é x64; não é destinado a Windows de 32 bits ou Windows ARM64. A compilação automática confirma que o código foi construído e os arquivos foram empacotados, mas não substitui o teste do aplicativo em computadores físicos, drivers de touchpad, modelos de gamepad ou configurações particulares de Windows.