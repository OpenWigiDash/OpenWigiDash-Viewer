# OpenWigiDash Viewer

Mostra os decks do [OpenWigiDash](https://github.com/OpenWigiDash/OpenWigiDashManager) em outra tela: no Windows
(várias janelas, uma por deck), no Android e no iPhone/iPad (um deck por vez, em tela cheia, com a tela sempre acesa).

O Viewer só exibe. Quem desenha o deck e roda os widgets é o OpenWigiDash Manager do PC; o Viewer recebe a imagem
pela rede e manda o toque de volta. Dá para instalar só o Viewer, sem o Manager.

## Como usar

1. No PC com o OpenWigiDash, abra **Conexões > Dispositivos na rede** e pareie um aparelho.
2. No Viewer, cole o link (o mesmo do QR, `http://ip-do-pc:47800/?t=código`) em **Adicionar deck**.
3. Abra o deck. A grade se ajusta ao tamanho da tela (ou da janela).

## Janela principal

- **Windows:** menu à esquerda com **Decks** (cards com o estado de cada deck: na tela, fechado ou esperando o monitor,
  e "Mover e ajustar" / "Fechar"), **Ajustes** (versão, **Verificar agora**, beta, abrir com o Windows, pasta dos dados)
  e **Sobre**. Fechar a janela só a esconde: o Viewer fica no **ícone da bandeja**, cujo menu abre e fecha cada deck e
  tem "Sair do Viewer".
- **Celular:** as mesmas páginas, com abas embaixo. O deck abre em tela cheia; no celular a atualização é pelo APK da
  página de versões.

## Janela do deck (Windows)

Como o Dispositivo virtual do Manager: cada deck numa janela **sem borda, presa a um ponto de um monitor** (um de 5"
embaixo do principal, ou um pedaço de uma tela).

- **Não rouba o foco:** o clique vira toque e quem estava digitando em outra janela continua nela. Fica fora da barra de
  tarefas e do Alt+Tab.
- **Botão direito:** Mover e ajustar, Tela cheia, Mostrar a borda da janela, Cantos arredondados, Camada (sempre por cima, comum,
  atrás de todas), Reconectar, Abrir a lista de decks, Fechar e Sair do Viewer.
- **Ctrl** com o mouse em cima mostra a moldura de mover na hora. **Ctrl + arrastar** move; **Ctrl + cantos ou bordas** e **Ctrl + roda do mouse** mudam o tamanho. O modo de mover não põe a moldura do Windows. Deck novo abre no modo de mover.
- **Tela cheia** (menu): o Windows cobre o monitor inteiro do deck, sem borda e por cima da barra de tarefas. Fica salva e volta assim. Sai pelo menu ou com **Ctrl + arrastar** (só quando arrasta de fato), com o aviso "Saiu da tela cheia". As notificações do Windows só aparecem no monitor principal: com o deck em outro monitor, elas não cobrem o deck.
- O lugar é guardado pelo monitor: desligou o monitor, a janela some e volta com ele. Decks abertos voltam abertos.
- **Abrir com o Windows** (na lista): o Viewer entra só com os decks, sem a lista (`--background`). Fechar a lista com
  decks na tela só esconde a lista.
- Só um Viewer por usuário: abrir de novo mostra a lista. `OpenWigiDashViewer.exe --add <link> [--name <nome>]` mostra
  o deck do link (salva se for novo e abre no modo de mover); é como o Manager pede "exibir neste PC". O caminho do exe
  fica em `HKCU\Software\OpenWigiDash\Viewer\ExePath`.

## Instalar e atualizar (Windows)

- **Instalador próprio:** `OpenWigiDashViewer-Setup.exe` (o que se baixa; leva o ícone e o logo do Viewer) com o
  `OpenWigiDashViewer.msi` dentro, por usuário. Não pede administrador e não precisa do Manager:
  vai para `%LOCALAPPDATA%\Programs\OpenWigiDash Viewer`, com atalho no menu Iniciar. Os decks salvos ficam em
  `%LOCALAPPDATA%\OpenWigiDash\Viewer` e sobrevivem a atualizar e desinstalar.
- **Atualização automática:** o Viewer procura versão nova nas releases deste repositório ao abrir e uma vez por dia.
  Achou, aparece uma notificação do Windows (toast, uma vez por versão) e uma faixa no alto da janela, as duas com **Atualizar**. Ele baixa o MSI, confere com o `SHA256SUMS.txt` da
  release, fecha, instala (`msiexec /qb-`, sem UAC) e abre de novo. Com "Receber versões de teste (beta)" ligado (na janela principal), também recebe as betas (`-beta.N`); quem já está numa beta começa com a chave ligada.
  O registro fica em `%TEMP%\OpenWigiDash\Viewer\update\update.log`.
- **Publicar uma versão:** Actions > **Release** > Run workflow, com a versão sem o "v" (ex.: `0.2.0`). Sai a release
  `v0.2.0` com o Setup.exe, o MSI, o APK e o `SHA256SUMS.txt`. Para gerar os dois na máquina: `pwsh scripts/Build-Installer.ps1 -Version 0.2.0`.

## Android (APK)

Por enquanto o app do Android sai só como APK, na release do GitHub (`OpenWigiDashViewer.apk`), para instalar à mão
(Configurações > permitir instalar apps desta fonte). Atualizar = baixar o APK novo e instalar por cima.

- O workflow **Release** assina o APK sempre com a mesma chave (secrets `ANDROID_KEYSTORE_BASE64` e
  `ANDROID_KEYSTORE_PASSWORD`, alias `openwigidash-viewer`). Perder a chave = não dá mais para atualizar por cima;
  guarde um backup fora do GitHub.
- O APK do CI (dos PRs) é assinado com a chave de depuração: serve para testar, mas para trocar por um da release é
  preciso desinstalar antes.

## Projetos

| Projeto | O que é |
| --- | --- |
| `src/OpenWigi.Viewer.Core` | O protocolo: link de pareamento, WebSocket, RGB565, toque, reconexão. Sem interface. |
| `src/OpenWigi.Viewer` | A interface em Avalonia, igual nos três apps. |
| `src/OpenWigi.Viewer.Desktop` | O app do Windows (e o modo `--apply-update` que instala a atualização). |
| `installer` | O MSI por usuário (WiX 6) e, em `installer/Bundle`, o Setup.exe com ícone e logo. |
| `src/OpenWigi.Viewer.Android` | O app do Android (tela cheia, tela acesa). |
| `src/OpenWigi.Viewer.iOS` | O app do iPhone/iPad. |
| `tests/OpenWigi.Viewer.Core.Tests` | Testes do protocolo contra um servidor de mentira. |

## Protocolo

O mesmo da página do navegador do Manager (`NetworkDevices`): `ws://pc:47800/ws?t=código&w=largura&h=altura`.

- **PC → Viewer:** mensagens binárias com 8 bytes de cabeçalho (topo, linhas, largura e altura da tela; u16
  little-endian) e as linhas em RGB565.
- **Viewer → PC:** o toque em texto, `d x y` enquanto o dedo está na tela e `u x y` ao soltar, em pixels da tela do PC.
- **Fechamento 4000:** o link foi aberto em outro lugar. O Viewer para e oferece "Mostrar aqui".
- **Fechamento 1011:** o PC recusou, com o motivo.

## Build

Precisa do .NET 10. O CI compila os três: Windows (testes e o MSI de teste, versão `0.0.N`), Android (APK assinado com a chave de depuração,
para instalar à mão) e iOS (simulador, sem assinatura; no Mac do runner).
