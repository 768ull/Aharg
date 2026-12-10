# Algorithomus para Windows

Aplicativo desktop para Windows 10 x64 (versão 1809 ou posterior) e Windows 11 x64. A janela e os comandos externos são integrados em WPF; o conteúdo do simulador existente é apresentado no Microsoft Edge WebView2, dentro do aplicativo.

## Recursos da versão Windows

- Tela cheia imersiva, sem moldura ou barra de tarefas visível enquanto o Algorithomus está aberto.
- Alternância entre tela cheia e modo janela redimensionável pelo atalho **F11** ou pelo menu **Exibição** no cabeçalho. No modo janela, o Windows mostra sua própria barra de título e o botão X nativo; o X vermelho integrado ao Algorithomus fica oculto para evitar dois botões de fechar. Ao voltar para tela cheia, o X integrado reaparece. O último tamanho e posição da janela são lembrados.
- Ao perder o foco, libera a prioridade superior da janela para o menu Iniciar do Windows, o ícone do Windows, a barra de tarefas e os aplicativos fixados aparecerem normalmente; ao voltar ao jogo, restaura a tela cheia.
- Cabeçalho integrado ao aplicativo com botão X para sair; Esc e Alt+F4 também fecham o aplicativo.
- Telefone virtual mantido em retrato, centralizado e ampliado automaticamente até o máximo que cabe na área útil, sem cortar a moldura ou a tela.
- Na tela inicial do telefone, as setas esquerda/direita trocam as páginas e a seta para baixo abre a central de notificações e controles.
- Os atalhos direcionais não interceptam os comandos dentro dos aplicativos ou dos jogos Snake e Tetris.
- Entrada nativa do Windows: mouse, teclado físico, touchpad de notebook e tela sensível ao toque.
- Leitura de controles compatíveis pela Gamepad API do WebView2, com encaminhamento dos comandos aos jogos integrados reconhecidos.
- Cópia offline completa do Algorithomus, extraída e verificada a partir dos mesmos pacotes originais usados para preparar a versão Android; as rotas dos aplicativos são convertidas para apontar diretamente ao respectivo `index.html`, e o WebView2 usa o mapeamento nativo de host virtual sem interceptar os recursos.
- O jogo abre diretamente na página original e mostra o aviso original de luzes piscantes, com o botão original; não existe uma segunda tela de aviso do Windows.
- O WebView2 permanece visível desde a abertura, com fundo escuro definido antes da inicialização; o aviso original pode aparecer assim que o documento estiver pronto, sem esperar o término de toda a navegação.
- Os efeitos de flash que pertencem ao próprio jogo permanecem inalterados; o aplicativo não os desativa.
- Cabeçalho, status e botão X do aplicativo Windows usam contraste reforçado para permanecerem legíveis.
- Entrada por toque no telefone virtual e redimensionamento automático quando a tela do notebook/tablet muda de orientação ou resolução no Windows 10/11.
- Ícone oficial gerado a partir da arte-mestre do projeto.
- A cópia local abre imediatamente para preservar o aviso original. Quando o usuário já confirmou esse aviso e uma queda de internet é detectada, o Windows alterna para os arquivos locais e volta automaticamente ao servidor quando a conexão retorna. A confirmação do aviso fica preservada durante a sessão, inclusive nas trocas entre os dois modos. O vídeo e o iframe decorativo da página original ficam ocultos até todas as folhas CSS carregarem; isso impede que o WebView2 mostre seus quadros padrão sem estilo antes do aviso original.
- Salvamento automático dos dados do navegador em disco, com restauração na próxima abertura e compartilhamento da cópia de salvamento entre os modos online e offline.

## Teclas do computador

- **Seta esquerda/direita:** muda entre as páginas da tela inicial do telefone, somente quando nenhum aplicativo está aberto.
- **Seta para baixo:** abre a área de notificações e controles rápidos do telefone, somente na tela inicial.
- **Esc:** fecha o Algorithomus.
- **F11:** alterna entre tela cheia e modo janela. O mesmo comando está disponível no menu **Exibição**, com as opções “Modo janela” e “Tela cheia”.
- **Alt+F4:** fecha o Algorithomus.
- **F5:** faz uma verificação nativa de conexão sem recarregar o jogo quando a origem atual continua válida. Se o aplicativo já está usando a cópia local e a internet está disponível, mantém a sessão local; se não houver internet, mostra claramente que o jogo está funcionando offline. A troca para o servidor acontece quando uma queda real é recuperada ou quando o endereço configurado é alterado.
- **Ctrl+Shift+S:** abre a configuração do servidor no Bloco de Notas.

As setas são deixadas para os próprios jogos e aplicativos quando eles estão abertos, para não atrapalhar a jogabilidade.

## Salvamento automático

O Windows mantém uma cópia de segurança por origem do localStorage e do sessionStorage usados pelo simulador e pelos jogos incorporados. As alterações são copiadas automaticamente para:

    %LOCALAPPDATA%\Algorithomus\PersistentStorage\browser-storage.json

A cópia é atualizada após alterações e também periodicamente, inclusive em quadros de jogos incorporados que usam uma origem diferente. Na próxima abertura, os dados de cada origem são restaurados antes de os scripts daquela página carregarem. O mesmo arquivo reúne a versão online e a versão offline, evitando que a troca de conexão crie dois salvamentos separados. Salvamentos antigos também são migrados para o novo formato.

Os jogos Snake e Tetris já gravam seus recordes automaticamente no armazenamento do navegador; o backup do Windows mantém esses dados entre as sessões do aplicativo. A barra do Windows não tem botão de salvamento manual; controles identificados exatamente como ações de salvar jogo/progresso são ocultados porque o salvamento é automático.

O perfil original do WebView2 também é mantido em:

    %LOCALAPPDATA%\Algorithomus\WebView2

Os arquivos de salvamento não são removidos durante a atualização ou desinstalação comum do aplicativo.

## Como funciona a conexão

Ao iniciar, o aplicativo abre imediatamente a cópia local incluída no instalador, sem esperar uma verificação de internet. Assim o aviso original aparece sem atraso. Depois que o aviso for confirmado, o aplicativo acompanha a disponibilidade da rede e as mudanças de endereço do Windows, além de verificar o servidor HTTPS a cada 5 segundos. Se a internet cair enquanto o servidor remoto está aberto, ele retorna à cópia offline; quando o servidor voltar a responder, reconecta automaticamente. A detecção também cobre o caso em que o Wi-Fi continua conectado, mas perde o acesso validado à internet. **F5 é uma verificação, não um comando de reiniciar:** quando a cópia local já está em uso e o servidor responde, o aplicativo preserva a tela e a sessão atuais e informa que a internet está disponível. Sem internet, informa que o jogo continua funcionando pelos arquivos locais. A troca de origem só ocorre após uma queda real recuperada ou quando o endereço de servidor foi alterado.

A rede Wi-Fi, sozinha, não é um servidor de jogo. Para usar um servidor dentro da rede local, é necessário que exista um servidor HTTP ou HTTPS ativo e acessível no computador ou dispositivo que o hospeda.

O endereço é configurado em:

    %APPDATA%\Algorithomus\server-url.txt

Use **Ctrl+Shift+S** para abrir esse arquivo no Bloco de Notas. Depois de salvar uma alteração, pressione **F5** para recarregar. Exemplo de endereço em uma rede local:

    http://192.168.1.20:8080/

Salve o endereço e pressione F5. Para voltar ao servidor oficial, deixe:

    https://algorithomus.com.br/

Sem servidor local ou internet, o aplicativo usa os arquivos offline incluídos. O cabeçalho integrado e o indicador no próprio jogo distinguem “internet disponível — cópia local ativa” de “sem internet — jogo funcionando offline”.

## Instaladores do Windows

A versão compacta é a opção principal e mantém dentro do EXE todos os arquivos do jogo, vídeos, áudios, imagens, scripts, fontes e o ícone oficial. Ela inclui pequenos instaladores de dependências: se o .NET Framework 4.8 ou o WebView2 Runtime já estiver instalado, eles são ignorados; se estiverem faltando, o instalador compacto baixa os componentes necessários da Microsoft durante a instalação. Portanto, em um PC que não tenha essas dependências, é necessária uma conexão com a internet durante essa etapa.

A versão Offline Setup também inclui os instaladores completos do .NET Framework 4.8 e do WebView2 Runtime. Ela serve para instalar o aplicativo e suas dependências sem precisar de internet, mas ocupa muito mais espaço.

Em ambas as versões, os arquivos do próprio Algorithomus permanecem disponíveis localmente depois da instalação; o modo offline do jogo não depende da internet.

## Compilação

O workflow .github/workflows/windows-native.yml:
1. Baixa os três pacotes-fonte originais usados pela versão Android.
2. Extrai, mescla, deduplica e audita o site offline completo.
3. Copia o payload auditado e gera o ícone Windows; uma segunda auditoria verifica as referências locais de todas as páginas HTML/CSS dos aplicativos.
4. Restaura, compila e publica o aplicativo WPF com WebView2.
5. Valida os arquivos de controle de teclado e salvamento automático, além da arquitetura x64 do executável e do carregador WebView2.
6. Baixa os instaladores web e offline oficiais das dependências Microsoft e verifica suas assinaturas Authenticode.
7. Compila os dois instaladores EXE, publica-os em uma Release Windows separada e salva ambos como artefatos do workflow.

## Controles pelo teclado do PC

- **Enter ou Espaço:** ativa o controle ou aplicativo sob o cursor do mouse; no início, confirma o botão original “Entendi” do jogo.
- **Setas esquerda/direita:** troca entre as páginas da tela inicial do telefone, sem capturar essas teclas enquanto um aplicativo/jogo está aberto.
- **Seta para baixo:** abre a central de notificações/controles rápidos; pressionar novamente fecha a mesma central.
- **Seta para cima:** abre a etapa de senha/padrão quando a tela de bloqueio do telefone está visível; pressionada novamente, executa o gesto para recolher essa etapa.
- **Volume + / Volume -:** usa as teclas multimídia do teclado, com captura nativa pelo WebView2 mesmo quando o foco está na tela de bloqueio; também aceita as teclas + e -.
- **P:** aciona o botão lateral de energia do telefone quando a tela inicial está aberta. Teclas multimídia Power/Sleep também são aceitas quando o teclado as disponibiliza.
- **Backspace:** botão Voltar do telefone.
- **Home:** botão Início do telefone.
- **End:** botão Recentes do telefone.
- **Esc ou Alt+F4:** fecha o Algorithomus após concluir a gravação local.

A tecla **Windows** permanece reservada ao próprio Windows. A barra de tarefas não é mais ocultada pelo aplicativo: em tela cheia ela fica atrás do jogo, e o menu Iniciar pode aparecer normalmente quando a tecla Windows é pressionada. Ao fechar o menu Iniciar, o foco retorna ao Algorithomus.

## Limites conhecidos

O instalador é x64; não é destinado a Windows de 32 bits ou Windows ARM64. A compilação automática confirma que o código foi construído e os arquivos foram empacotados, mas não substitui o teste do aplicativo em computadores físicos, drivers de touchpad, modelos de gamepad ou configurações particulares do Windows.
