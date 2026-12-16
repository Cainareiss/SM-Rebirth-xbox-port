# Super Metroid: Rebirth — port experimental para Xbox Dev Mode

Este diretório reúne o trabalho feito para executar **Rebirth v1.5.9** em **UWP x64 com DirectX 12**. O fork acompanha o `main` atual do projeto original, mas **o patch do motor e os scripts de integração aqui são para a tag `v1.5.9`**, que deve ser obtida separadamente. Não aplique o patch ao Godot incluído no projeto nem considere o `main` atual já portado.

## Estado verificado em 15/12/2026

| Parte | Estado | Limite da verificação |
| --- | --- | --- |
| Alvo Godot 4.7.2 UWP x64, CoreWindow, DX12, XAudio2 e entrada WinRT | Compilado com LLVM-MinGW | Não foi executado em Xbox neste ambiente |
| Teste isolado de shaders da Morph Ball e Power Bomb | Cena carregou e executou em Godot Linux headless; MSIX de teste foi assinado e auditado | Demo sintética, sem jogo; DX12 e controle físico não foram verificados no Xbox |
| PCK original da release v1.5.9 | 1.802 recursos conferidos por MD5 | Arquivo original não é incluído no Git |
| Assets extraídos da ROM fornecida | 14.815 arquivos preparados localmente | Arquivos e ROM não são publicados neste fork |
| Biblioteca C# `Engine.dll` NativeAOT UWP | **Pendente** | A DLL da release Windows é desktop e não pode ser considerada compatível com UWP |
| Rebirth jogável, saves, efeitos reais no Xbox e memória ≤ 5 GB | **Não verificado** | Não há MSIX jogável produzido por este diretório |

O pacote de teste do motor e o port anterior baseado em Recomp são produtos diferentes. O teste do motor não contém o jogo. Assinar um MSIX também não comprova que a DLL C# carrega no AppContainer.

## O que há aqui

- [`godot-uwp.patch`](godot-uwp.patch): alterações no **Godot 4.7.2-stable** para UWP, incluindo backend D3D12 e carregamento da biblioteca C# a partir do pacote.
- [`godot-platform/uwp/`](godot-platform/uwp/): cópia navegável dos arquivos da nova plataforma; o patch acima também inclui as alterações em outras áreas do Godot e é a fonte para aplicar a mudança inteira.
- [`probe/`](probe/): cena de diagnóstico com shaders do Rebirth v1.5.9 e teste de entrada, áudio e persistência; a animação da cena não é a simulação do jogo.
- [`tools/`](tools/): extração dos shaders de referência, geração do PCK de teste, preparação local do jogo, tentativa de publicação NativeAOT, empacotamento e auditoria.
- [`BUILD.md`](BUILD.md): parâmetros de compilação usados e dependências. Os arquivos `upstream/` mencionados no checkpoint privado não são incluídos aqui; obtenha-os nas URLs informadas nesse documento.
- [`INTEGRACAO-v3.md`](INTEGRACAO-v3.md): estado da tentativa de integrar o jogo completo.
- [`reports/`](reports/): evidências de compilação, inspeção estática e teste headless. Esses registros não são um teste no console.

## O que falta para rodar o jogo

1. Num Windows com Visual Studio 2026, suporte UWP, Windows SDK 26100 e .NET 10, usar a **tag `v1.5.9`** e executar `tools/publish_nativeaot_uwp.ps1` para tentar publicar `godot/Engine.csproj` como NativeAOT UWP. O script é uma hipótese de integração e **ainda não foi executado**. Resolver erros reais de compilação e incompatibilidades de APIs do runtime, sem criar stubs para funções críticas da coleta de lixo ou da captura do contexto de threads.
2. Inspecionar imports e a exportação `godotsharp_game_main_init`; instalar um pacote de desenvolvimento no AppContainer e confirmar que o Godot carrega essa DLL e alcança a primeira cena C#. A DLL desktop da release foi deliberadamente rejeitada pela ferramenta de preparação.
3. Com uma ROM **Japan/USA v1.0** obtida pelo próprio usuário, gerar os assets pelo fluxo original e preparar o pacote localmente com `tools/stage_rebirth_game.py`. Não publicar a ROM, os assets extraídos ou o PCK derivado de release. Integrar erros de inicialização, caminhos de leitura, opções, saves e controles no Xbox.
4. Confirmar iluminação, shaders, efeitos 3D, áudio, troca de foco, suspensão e retomada no console. Medir pico e orçamento de memória em cenas representativas; adaptar carregamento e qualidade para respeitar **5 GB** antes de afirmar que o jogo é estável.
5. Só depois dessas verificações, empacotar e assinar o **MSIX jogável** com identidade e certificado apropriados e validá-lo no Xbox Dev Mode. `tools/package_layout.py` produz uma assinatura de desenvolvimento temporária; a cadeia de confiança precisa ser instalada no dispositivo de teste.

Para reproduzir o motor, consulte [`BUILD.md`](BUILD.md) e os downloads indicados nele. No checkout do Godot 4.7.2, aplique o patch com `git apply --check` e `git apply` antes de compilar. O fork principal do Rebirth não recebe alterações no jogo até a integração ser comprovada.

## Arquivos excluídos do repositório público

ROM, assets gerados da ROM, executáveis/PCK da release, MSIX de teste, certificados, chaves privadas, SDKs e binários de terceiros. O projeto original também exige que o jogador forneça a própria ROM. Este diretório contém os fontes necessários para prosseguir com o port, não uma distribuição de dados do jogo.
