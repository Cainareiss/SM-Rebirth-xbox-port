# Super Metroid: Rebirth — port experimental para Xbox Dev Mode

## v0.3.14 para testar os crashes de mapas no Xbox (23/12/2026)

MSIX assinado: `Downloads/SM-Rebirth-UWP-v0.3.14.msix` (128814481 bytes; SHA-256 `F7785C58D8D8CA87ABBA3DB30D09912B482F831C3B0BC6D1018E8286E9FDAD07`). Certificado público: `Downloads/SM-Rebirth-UWP-v0.3.14.cer`. [Relatório de build](reports/rebirth-game-msix-build-v0.3.14.json).

Os novos logs do Xbox confirmam que a v0.3.13 passou por Ceres e chegou à Landing Site. Duas execuções terminaram após entrar em `crateria/statues_hallway.tscn` e `brinstar/spore_spawn.tscn`, sem exceção registrada. Esses são os primeiros mapas visitados com `HeatGlow` ativo: o efeito usa dois SubViewports, um shader de suavização e leitura GPU→CPU. A memória do aplicativo estava em cerca de 1,35 GB, abaixo do orçamento de 5,37 GB.

A v0.3.14 [mantém o brilho visível e pula só a luz suavizada de HeatGlow no UWP](rebirth-uwp-heatglow-baked-light-fallback-v314.patch). O [host UWP normaliza o caminho de dados](godot-uwp-userdir-slashes-v314.patch), corrigindo a falha de abertura de `user://` para o cache de shaders. No PC, o aplicativo chegou a `TitleMode`, permaneceu respondendo e criou 40 arquivos de cache sem o aviso anterior. **Os mapas ainda precisam ser testados no Xbox.**

Baixei o [upstream estável v2.1.8](https://github.com/MrJackSpade/SuperMetroidDecomp/releases/tag/v2.1.8) e o `main` mais recente. A v2.1.8 ainda usa a leitura GPU→CPU em `HeatGlow`. A migração integral mudou bindings GodotSharp, cenas, PCK e extração dos assets; este MSIX mantém Rebirth v1.5.9 e aplica as correções específicas do port.

## v0.3.13 para isolar o crash no Xbox (22/12/2026)

O MSIX assinado ([relatório](reports/rebirth-game-msix-build-v0.3.13.json)) está em `Downloads/SM-Rebirth-UWP-v0.3.13.msix` (128.816.645 bytes; SHA-256 `81B1B6D99BBD1FBA9F106863EF7F400A81D52E0794FC8A37311D5CB43F89F06E`), com o certificado público `SM-Rebirth-UWP-v0.3.13.cer` ao lado. O pacote mantém o executável, os dados e a logo da v0.3.12; somente a biblioteca NativeAOT do jogo foi recompilada.

O novo log do Xbox chega a `CeresDestruction` em `elapsed=705 phase=FadingInZebes` e termina antes de `ClearingZebes`. Na mesma passagem no Windows, a v0.3.11 chegou a `ClearingZebes`, `GameLoad` e `Arrival`. A memória registrada no Xbox era 1,02 GB para um orçamento de 5,37 GB. O último B do controle ocorreu antes da cinemática, então não coincide com este encerramento.

A imagem de Zebes fica visível pela primeira vez nessa fase e usa um shader de mosaico exclusivo. O [patch v0.3.13](rebirth-uwp-zebes-mosaic-fallback-v313.patch) desativa apenas esse shader no UWP, mantém a imagem e o fade e acrescenta logs por quadro na passagem. **Ainda não há prova de que o shader causou a falha; o Xbox precisa testar este pacote.** O log não contém exceção nem HRESULT final.

## v0.3.12 para teste no Xbox (21/12/2026)

O MSIX assinado está em `Downloads/SM-Rebirth-UWP-v0.3.12.msix`, com o certificado público `SM-Rebirth-UWP-v0.3.12.cer` ao lado. Tamanho: 128.812.041 bytes. SHA-256: `E44CB620E21E3AC419753DA98268266B12217595DC4B8B7603185AB2A5C67C8F`. [Relatório de build](reports/rebirth-game-msix-build-v0.3.12.json).

A v0.3.11 restaurou o patch D3D12 v036 que faltou na v0.3.10. No teste local, Ceres terminou e o jogo chegou a `GameLoad` e `Arrival`. O botão B do controle Xbox gerou `mapped-mask=8` e o jogo continuou; o usuário fechou a janela manualmente. O host trata `GamepadB` e `GoBack` como eventos consumidos e o manifesto usa uma entrada nativa UWP.

A v0.3.12 habilita o fallback de botões para o DualSense Bluetooth que expôs 14 botões sem rótulos neste PC. O pacote foi assinado e inspecionado, mas não foi instalado neste PC. Os botões Sony e o Xbox ainda precisam de teste; a passagem por Ceres no Windows não confirma a correção do crash no Xbox.

Este diretório contém o trabalho para executar Rebirth v1.5.9 em UWP x64 com DirectX 12. O código-fonte do jogo vem da tag `v1.5.9`; os binários, a ROM e os assets usados no teste ficam apenas nesta máquina.

## Estado do candidato v0.3.9 para Xbox em 19/12/2026

O usuário confirmou que o DualSense não respondeu na v0.3.8 instalada no PC. A v0.3.8 chegou a `TitleMode`, mas o processo encerrou durante uma inicialização observada depois; os logs não mostram o erro de `viewport_set_canvas_transform` e o Windows não registrou um evento de falha. O motivo do encerramento segue indeterminado.

A v0.3.8 também não tinha aplicado a imagem enviada: seus assets ainda mostravam o ícone “R” antigo. O candidato v0.3.9 está sendo recompilado com logs de contagem/dispositivo/leitura do controle e receberá `IMG_0956bae7-fa7d-4060-849c-e4ab625eff37.jpg` nos ícones Store/Tile/Small e na tela Splash. A logo fica no pacote UWP; a cena de título do jogo usa sua própria arte.

O MSIX v0.3.9 foi gerado e assinado, sem instalação no PC para deixar o teste para o Xbox. Arquivo: `game-payload/rebirth-msix-v0.3.9/SM-Rebirth-UWP-v0.3.9.msix` (128.837.069 bytes; SHA-256 `87C686A3489C716ACF87F41D59477993C88FA4271BA5185A592E7E7566F409BD`). O certificado público fica ao lado do pacote. O relatório completo está em [`reports/rebirth-game-msix-build-v0.3.9.json`](reports/rebirth-game-msix-build-v0.3.9.json).

A arte enviada foi aplicada aos quatro assets referenciados pelo manifesto (`Store.png`, `Tile.png`, `Small.png` e `Splash.png`). O teste do controle e da partida no Xbox continua pendente.

O log fornecido para o retorno à tela inicial não registra uma transição posterior para `TitleMode`. Ele registra um erro de viewport durante `Intro.Enter()`; a correção de ciclo de vida foi incluída neste candidato, mas a reprodução do relato segue pendente.

## Estado verificado em 17/12/2026

| Parte | Resultado | Limite |
| --- | --- | --- |
| Godot 4.7.2 UWP x64 e DirectX 12 | Compilado, instalado e em execução neste PC | Xbox Dev Mode ainda não testado |
| Biblioteca C# NativeAOT | Carregada no AppContainer; jogo avançou até a cena da Landing Site | Controles e jogabilidade manual ainda não verificados |
| MSIX v0.3.7 | Assinado, verificado e instalado; identidade `DarcReis.SMRebirthGodotGame`, versão `0.3.7.0` | Certificado de desenvolvimento autoassinado |
| Logo | Aplicada diretamente aos ícones e ao splash | Arte original preservada |
| Runtime | `AttractDemoMode` percorreu várias salas; chegou à Landing Site na atualização 21052 e o processo segue respondendo | Entrada por controle, áudio, saves e retomada pendentes |

O MSIX está em `game-payload/rebirth-msix-v0.3.7/SM-Rebirth-UWP-v0.3.7.msix` (128.757.388 bytes; SHA-256 `E5F13C93EA56E93DEA9386530E7A989E51E4C3A31FEBBA1BF67351CFD8CA0AD0`). O certificado público está ao lado. O relatório completo está em [`reports/rebirth-game-msix-build-v0.3.7.json`](reports/rebirth-game-msix-build-v0.3.7.json).

## Correção que fez o app permanecer aberto

O host chamava `Main::start()` como uma condição booleana. No Godot, sucesso é `EXIT_SUCCESS` (0), então o loop UWP era pulado e o processo terminava logo após carregar a cena. O host agora executa `OS_UWP::run()` quando o resultado é `EXIT_SUCCESS` e retorna falhas de inicialização. A alteração está em [`godot-uwp-start-result-v037.patch`](godot-uwp-start-result-v037.patch) e também foi incorporada ao patch-base [`godot-uwp.patch`](godot-uwp.patch).

O app está aberto neste PC. Os logs atuais ficam em:

- `%LOCALAPPDATA%\Packages\DarcReis.SMRebirthGodotGame_adw9enc9gzf28\LocalState\rebirth-boot.log`
- `%LOCALAPPDATA%\Packages\DarcReis.SMRebirthGodotGame_adw9enc9gzf28\LocalState\rebirth-engine.log`

O único aviso de inicialização observado até agora é que Godot não conseguiu criar a pasta de shader cache `user://`; o app continuou sem cache de shaders.

## Próximas verificações

1. Confirmar imagem e resposta do controle durante a demo e ao iniciar uma partida.
2. Verificar áudio, gravação de saves, foco e suspensão/retomada.
3. Instalar no Xbox Dev Mode e medir memória e desempenho antes de chamar o port de jogável.

## Arquivos e relatórios

- [`BUILD.md`](BUILD.md): dependências e comandos para reproduzir o motor UWP e o payload.
- [`INTEGRACAO-v3.md`](INTEGRACAO-v3.md): histórico das versões e estado de integração.
- [`LEIA-ME.md`](LEIA-ME.md): resumo atual em português.
- [`godot-platform/uwp/`](godot-platform/uwp/): fontes da plataforma UWP.
- [`tools/`](tools/): staging, publicação NativeAOT e auditorias.
- [`reports/`](reports/): hashes e evidências de build e runtime.

ROM, PCK original, assets extraídos, MSIX e chaves privadas não devem ser publicados.
