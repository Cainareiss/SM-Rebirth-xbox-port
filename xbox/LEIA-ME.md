# Rebirth UWP / DX12 — v0.3.14

MSIX: `Downloads/SM-Rebirth-UWP-v0.3.14.msix` (128814481 bytes; SHA-256 `F7785C58D8D8CA87ABBA3DB30D09912B482F831C3B0BC6D1018E8286E9FDAD07`). Certificado público ao lado. [Relatório](reports/rebirth-game-msix-build-v0.3.14.json).

A v0.3.13 passou por Ceres no Xbox, mas os novos logs terminaram após entrar em `statues_hallway` e `spore_spawn`. Ambos ativam `HeatGlow`, que usa shader, SubViewports e leitura da GPU. A v0.3.14 mantém o brilho dos cenários e evita apenas a luz calculada no UWP; também corrige o caminho de `user://`. No PC, abriu até `TitleMode` e criou o cache de shaders. Falta confirmar os dois mapas no Xbox.

O upstream estável v2.1.8 e o `main` foram baixados e analisados. A operação suspeita continua no upstream; migrar o jogo completo requer adaptar os bindings e os assets. Este pacote mantém a base Rebirth v1.5.9 com correções UWP.

## v0.3.13 (histórico)

O MSIX v0.3.13 ([relatório](reports/rebirth-game-msix-build-v0.3.13.json)) está em `Downloads/SM-Rebirth-UWP-v0.3.13.msix` (128.816.645 bytes; SHA-256 `81B1B6D99BBD1FBA9F106863EF7F400A81D52E0794FC8A37311D5CB43F89F06E`); o certificado público está na mesma pasta.

O novo log do Xbox termina em `FadingInZebes` após a explosão, antes de `ClearingZebes`. A imagem de Zebes usa um shader de mosaico que só passa a desenhar ali. Esta versão mostra a imagem sem o efeito no UWP e registra o início/fim de cada quadro da passagem. É um teste direcionado, pois o log não identifica a exceção ou comprova a causa. O último botão B ocorreu antes da cinemática. A v0.3.13 não foi instalada neste PC; aguarda teste no Xbox.

## Histórico anterior

O MSIX v0.3.12 está em `Downloads/SM-Rebirth-UWP-v0.3.12.msix` (128.812.041 bytes; SHA-256 `E44CB620E21E3AC419753DA98268266B12217595DC4B8B7603185AB2A5C67C8F`). O certificado público está na mesma pasta. [Relatório completo](reports/rebirth-game-msix-build-v0.3.12.json).

No Windows, a v0.3.11 passou pela destruição de Ceres e chegou a Zebes. O botão B do controle Xbox não fechou o aplicativo; a janela foi fechada manualmente. A v0.3.12 corrige o fallback para os 14 botões sem rótulo do DualSense. O teste físico Sony e o teste no Xbox seguem pendentes.

## Histórico anterior

**Estado:** o MSIX com a nova logo foi assinado, verificado, instalado e aberto neste PC. O app continua respondendo; `AttractDemoMode` percorreu várias salas e chegou à Landing Site na atualização 21052.

## Pacote instalado

- MSIX: `game-payload/rebirth-msix-v0.3.7/SM-Rebirth-UWP-v0.3.7.msix`
- SHA-256: `E5F13C93EA56E93DEA9386530E7A989E51E4C3A31FEBBA1BF67351CFD8CA0AD0`
- Versão: `0.3.7.0`, x64
- Certificado público: `game-payload/rebirth-msix-v0.3.7/SM-Rebirth-UWP-v0.3.7.cer`
- Relatório: [`reports/rebirth-game-msix-build-v0.3.7.json`](reports/rebirth-game-msix-build-v0.3.7.json)

## O que mudou

O host UWP agora inicia o loop do Godot quando `Main::start()` retorna `EXIT_SUCCESS` (0). Antes, a condição invertida carregava a cena e encerrava o processo sem executar o loop. A correção está em [`godot-uwp-start-result-v037.patch`](godot-uwp-start-result-v037.patch).

A logo enviada foi aplicada sem recriar ou recortar a arte. O certificado de desenvolvimento está confiado em `LocalMachine\TrustedPeople`.

## Limites restantes

- A entrada pelo controle e o início manual de uma partida não foram confirmados.
- Áudio, saves e suspensão/retomada ainda precisam ser verificados.
- O teste foi feito no Windows AppContainer deste PC; Xbox Dev Mode ainda não foi testado.
- Godot informou que não criou a pasta de shader cache `user://`; o jogo continuou sem cache.

Os logs ficam em `%LOCALAPPDATA%\Packages\DarcReis.SMRebirthGodotGame_adw9enc9gzf28\LocalState\`. Não publique a ROM, os assets extraídos ou o PCK.
## MSIX v0.3.9 para teste no Xbox (19/12/2026)

O MSIX v0.3.9 foi gerado e assinado para teste direto no Xbox: `game-payload/rebirth-msix-v0.3.9/SM-Rebirth-UWP-v0.3.9.msix` (128.837.069 bytes; SHA-256 `87C686A3489C716ACF87F41D59477993C88FA4271BA5185A592E7E7566F409BD`). O certificado público está na mesma pasta. Ele não foi instalado novamente neste PC.

O usuário informou que o DualSense não respondeu na v0.3.8 instalada no PC. A v0.3.9 mantém a tentativa de entrada e inclui registros para identificar dispositivos UWP, VID/PID, conexão e primeira leitura. O controle ainda precisa ser testado no Xbox; não há confirmação de suporte funcional.

Também inclui a correção que adia o ajuste do `GradedView` para `_Ready()`, depois da criação do `SubViewport`. Os logs anteriores registram o erro de viewport durante `Intro.Enter()`, mas não comprovam a transição de volta para `TitleMode` relatada. Na v0.3.8 o erro de viewport não se repetiu e a cena chegou a `TitleMode`; uma observação posterior mostrou que o processo havia encerrado sem um evento de falha registrado. O motivo e a reprodução da partida continuam pendentes.

Os assets do pacote UWP são gerados diretamente do JPG fornecido com proporção preservada: Store 50×50, Tile 150×150, Small 44×44 e Splash 620×300 com a arte centralizada sobre preto. A cena interna de título do Rebirth usa outra imagem.

