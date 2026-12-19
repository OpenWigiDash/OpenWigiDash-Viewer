# OpenWigiDash Viewer

Mostra os decks do [OpenWigiDash](https://github.com/OpenWigiDash/OpenWigiDashManager) em outra tela: no Windows
(várias janelas, uma por deck), no Android e no iPhone/iPad (um deck por vez, em tela cheia, com a tela sempre acesa).

O Viewer só exibe. Quem desenha o deck e roda os widgets é o OpenWigiDash Manager do PC; o Viewer recebe a imagem
pela rede e manda o toque de volta. Dá para instalar só o Viewer, sem o Manager.

## Como usar

1. No PC com o OpenWigiDash, abra **Conexões > Dispositivos na rede** e pareie um aparelho.
2. No Viewer, cole o link (o mesmo do QR, `http://ip-do-pc:47800/?t=código`) em **Adicionar deck**.
3. Abra o deck. A grade se ajusta ao tamanho da tela (ou da janela).

## Projetos

| Projeto | O que é |
| --- | --- |
| `src/OpenWigi.Viewer.Core` | O protocolo: link de pareamento, WebSocket, RGB565, toque, reconexão. Sem interface. |
| `src/OpenWigi.Viewer` | A interface em Avalonia, igual nos três apps. |
| `src/OpenWigi.Viewer.Desktop` | O app do Windows. |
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

Precisa do .NET 10. O CI compila os três: Windows (com os testes), Android (APK assinado com a chave de depuração,
para instalar à mão) e iOS (simulador, sem assinatura; no Mac do runner).
