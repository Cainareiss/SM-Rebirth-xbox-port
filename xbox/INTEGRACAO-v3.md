# Rebirth 1.5.9 para Xbox UWP — integração v3

> Estado local em 17/12/2026. ROM, PCK, assets derivados e MSIX ficam fora do repositório.

## Candidato atual v0.3.7

O MSIX x64 com a logo enviada foi assinado com o certificado já confiado, verificado pelo SignTool, instalado e iniciado neste PC. A identidade é `DarcReis.SMRebirthGodotGame`, versão `0.3.7.0`, publisher `CN=DarcReis UWP Lab`.

- Pacote: `game-payload/rebirth-msix-v0.3.7/SM-Rebirth-UWP-v0.3.7.msix`
- Tamanho: 128.757.388 bytes
- SHA-256: `E5F13C93EA56E93DEA9386530E7A989E51E4C3A31FEBBA1BF67351CFD8CA0AD0`
- Certificado público: `game-payload/rebirth-msix-v0.3.7/SM-Rebirth-UWP-v0.3.7.cer`
- Relatório: [`reports/rebirth-game-msix-build-v0.3.7.json`](reports/rebirth-game-msix-build-v0.3.7.json)

A correção que manteve o jogo executando foi trocar a interpretação booleana de `Main::start()` por uma comparação com `EXIT_SUCCESS`. O retorno 0 significa sucesso; antes, a condição pulava `OS_UWP::run()` e fechava o processo após carregar a cena. O patch reproduzível está em [`godot-uwp-start-result-v037.patch`](godot-uwp-start-result-v037.patch).

## Runtime observado

O processo `SuperMetroidRebirth` segue responsivo. O log registrou `AttractDemoMode` percorrendo várias salas e chegou a `res://game/rooms/crateria/landing_site.tscn` na atualização 21052. A execução do loop e o carregamento C# no AppContainer foram confirmados.

Ainda não foram confirmados entrada por controle, partida manual, saída de áudio, saves, suspensão/retomada ou execução no Xbox Dev Mode. O app registrou um aviso de cache: não conseguiu criar `user://` para shader cache, mas continuou executando sem esse cache.

Logs locais:

- `%LOCALAPPDATA%\Packages\DarcReis.SMRebirthGodotGame_adw9enc9gzf28\LocalState\rebirth-boot.log`
- `%LOCALAPPDATA%\Packages\DarcReis.SMRebirthGodotGame_adw9enc9gzf28\LocalState\rebirth-engine.log`

## Histórico de falhas resolvidas

- v0.3.2: fechava com falhas de serialização de root signature D3D12.
- v0.3.3: os caminhos de serialização 1.1 e fallback 1.0 ainda retornavam `0x80070057`.
- v0.3.5: mostrou que o módulo carregado não expunha as funções de serialização.
- v0.3.6: usou a chamada importada do serializador e passou pela inicialização D3D12; ainda encerrava antes do loop UWP por causa da condição invertida de `Main::start()`.
- v0.3.7: corrigiu o fluxo de inicialização e permanece no jogo em execução.

ROM, PCK original, assets derivados e MSIX são arquivos locais e ignorados pelo Git. Não publique esses dados.
# v0.3.9 — pacote para teste no Xbox (19/12/2026)

O MSIX v0.3.9 foi assinado e verificado com sucesso. A imagem fornecida foi aplicada aos quatro assets do manifesto. O build UWP inclui mensagens de diagnóstico de conexão e leitura do controle; o usuário relatou que o DualSense não respondeu na v0.3.8 do PC, portanto suporte funcional segue sem confirmação. A v0.3.9 não foi instalada no PC; o próximo teste será no Xbox Dev Mode.

Pacote local: `game-payload/rebirth-msix-v0.3.9/SM-Rebirth-UWP-v0.3.9.msix`. Relatório: [`reports/rebirth-game-msix-build-v0.3.9.json`](reports/rebirth-game-msix-build-v0.3.9.json).

