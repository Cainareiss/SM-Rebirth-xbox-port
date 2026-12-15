# Rebirth 1.5.9 para Xbox UWP — integração v3

> Registro do checkpoint local. O arquivo privado `Dados-Pendentes-DLL.zip`, a ROM, os assets e os binários citados abaixo não fazem parte deste repositório público.

Estado em 15/12/2026: **motor e pacote de dados integrados na árvore de preparação; execução do jogo ainda bloqueada pela DLL NativeAOT UWP. Não há um MSIX jogável nesta entrega.**

O motor Godot 4.7.2 x64 compila com CoreWindow, DirectX 12, entrada Windows.Gaming.Input, XAudio2 e carregamento de biblioteca por `LoadPackagedLibrary`. O caminho de `GodotSharpDirs` foi corrigido: sob UWP ele aponta para `data_Engine_windows_x86_64` dentro do pacote instalado. O PCK original foi extraído da release Windows v1.5.9 e seus **1.802** recursos tiveram o MD5 interno verificado. A pasta contém **14.815** assets preparados a partir da ROM de CRC32 `D63ED5F8`, a ROM fornecida, a logo autorizada e o motor recompilado.

O arquivo `SM-Rebirth-Godot-UWP-v3-Dados-Pendentes-DLL.zip` é **material de integração**, não é um aplicativo instalável. A DLL de 27 MB da release Windows foi expressamente recusada pelo empacotador; ela não prova compatibilidade UWP. Não assine um MSIX jogável com ela. O teste anterior `Teste-Motor-v2.msix` continua sendo somente teste de renderização.

Desde 2026, a Microsoft documenta .NET 10 Native AOT para UWP com `UseUwp=true` e Visual Studio 2026. O script `tools/publish_nativeaot_uwp.ps1` prepara a tentativa de publicação da biblioteca Godot C# com essa opção e valida a exportação `godotsharp_game_main_init`. **O script não foi executado:** este ambiente é Linux, sem .NET SDK nem Visual Studio. A compatibilidade do SDK Godot.NET.Sdk com esse alvo de publicação, os imports, o carregamento no AppContainer, a execução no Xbox e o consumo ≤5 GB ainda não foram comprovados.

Para continuar num Windows com Visual Studio 2026, workload UWP, Windows SDK 26100 e .NET 10.0.405:

1. Extraia `upstream/SuperMetroidDecomp-v1.5.9.tar.gz` e rode `tools/publish_nativeaot_uwp.ps1 -SourceRoot <pasta da fonte> -OutputDirectory <pasta de saída>`.
2. Resolva quaisquer erros reais de compilação/interop; examine `Engine.imports.txt`. Não altere o coletor de lixo ou substitua APIs de contexto de thread por retornos fictícios.
3. Execute `tools/stage_rebirth_game.py` com `Engine.dll` recém-compilada. O script exige o PCK/ROM corretos e impede que a DLL desktop conhecida entre no pacote.
4. Teste instalação e carregamento no AppContainer e no Xbox Dev Mode, acompanhe `rebirth-boot.log` e `rebirth-engine.log`, valide controles, som, saves e memória com o jogo rodando.
5. Só então empacote e assine o MSIX final. A assinatura verifica o pacote; não certifica o funcionamento do jogo.

O bootstrap do motor passa `--assets=<pasta instalada>/assets` para o jogo. Assim `ContentLibrary.IsFolderAsked` evita chamar o extrator desktop via `Process.Start`, e o jogo lê os recursos originais empacotados. O registro `user://` continua em ApplicationData.LocalFolder. Isso foi conferido pelos fontes; a execução C# permanece pendente.

Fontes de referência:

- https://learn.microsoft.com/windows/uwp/dotnet-native/modernize-uwp-apps-with-dotnet
- https://learn.microsoft.com/dotnet/core/deploying/native-aot/
- https://github.com/MrJackSpade/SuperMetroidDecomp/releases/tag/v1.5.9
