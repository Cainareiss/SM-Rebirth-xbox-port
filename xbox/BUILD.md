# Compilação reproduzível

> O alvo é Godot 4.7.2 com o código do Rebirth **v1.5.9**, não o `main` atual. Os arquivos de `upstream/` e os binários compilados são locais e ignorados pelo Git.

Base: arquivo oficial `godot-4.7.2-stable.tar.gz`, com o patch `godot-uwp.patch` deste pacote. Nenhuma alteração precisa ser feita manualmente sobre arquivos gerados.

Build reproduzido no Windows 11 com Python 3.13.17, SCons 4.11.1, LLVM-MinGW **20261202 UCRT x86_64**, clang 23.1.7, .NET SDK 10.0.405, Visual Studio Community 2026 18.13.1 e Windows SDK 10.0.26100. O NIR estático oficial **25.3.1-3 / x86_64 LLVM** também é necessário. O manifesto de hashes e o resultado do build estão em [`reports/godot-uwp-windows-build.json`](reports/godot-uwp-windows-build.json).

URLs de origem:

- https://github.com/godotengine/godot/archive/refs/tags/4.7.2-stable.tar.gz
- https://github.com/godotengine/godot-nir-static/releases/download/25.3.1-3/godot-nir-static-x86_64-llvm-release.zip
- https://github.com/mstorsjo/llvm-mingw/releases/tag/20261202
- https://github.com/MrJackSpade/SuperMetroidDecomp/releases/tag/v1.5.9

Exemplo PowerShell executado neste checkpoint, na pasta `xbox/`. Extraia os arquivos listados acima para `upstream/`, o NIR para `godot-4.7.2-stable/bin/build_deps/mesa-x86_64-llvm/` e aplique o patch antes da compilação:

```powershell
$root = (Resolve-Path .).Path
$source = Join-Path $root 'upstream\godot-4.7.2-stable'
$toolchain = Join-Path $root 'upstream\llvm-mingw-20261202-ucrt-x86_64'
$dotnet = Join-Path $env:LOCALAPPDATA 'CodexTools\dotnet10.0.405'
$python = Join-Path $env:LOCALAPPDATA 'Programs\Python\Python313\python.exe'
$nirRoot = Join-Path $source 'bin\build_deps\mesa-x86_64-llvm'
$git = 'C:\Program Files\Microsoft Visual Studio\18\Community\Common7\IDE\CommonExtensions\Microsoft\TeamFoundation\Team Explorer\Git\cmd\git.exe'
$env:MINGW_PREFIX = $toolchain
$env:DOTNET_ROOT = $dotnet
$env:PATH = "$toolchain\bin;$dotnet;$env:PATH"
& $git -C $source apply --check (Join-Path $root 'godot-uwp.patch')
& $git -C $source apply (Join-Path $root 'godot-uwp.patch')
& $git -C $source apply --check (Join-Path $root 'godot-d3d12-root-signature-direct-call-v036.patch')
& $git -C $source apply (Join-Path $root 'godot-d3d12-root-signature-direct-call-v036.patch')
& $git -C $source apply --check (Join-Path $root 'godot-uwp-dualsense-v038.patch')
& $git -C $source apply (Join-Path $root 'godot-uwp-dualsense-v038.patch')
& $git -C $source apply --check (Join-Path $root 'godot-uwp-dualsense-diagnostics-v039.patch')
& $git -C $source apply (Join-Path $root 'godot-uwp-dualsense-diagnostics-v039.patch')
& $git -C $source apply --check (Join-Path $root 'godot-uwp-dualsense-v310.patch')
& $git -C $source apply (Join-Path $root 'godot-uwp-dualsense-v310.patch')
& $git -C $source apply --check (Join-Path $root 'godot-uwp-dualsense-hid-fallback-v311.patch')
& $git -C $source apply (Join-Path $root 'godot-uwp-dualsense-hid-fallback-v311.patch')
& $git -C $source apply --check (Join-Path $root 'godot-uwp-dualsense-raw14-v312.patch')
& $git -C $source apply (Join-Path $root 'godot-uwp-dualsense-raw14-v312.patch')
& $git -C $source apply --check (Join-Path $root 'godot-uwp-userdir-slashes-v314.patch')
& $git -C $source apply (Join-Path $root 'godot-uwp-userdir-slashes-v314.patch')
& $python -m SCons -C $source platform=uwp target=template_release arch=x86_64 use_llvm=yes use_mingw=yes "mingw_prefix=$toolchain" "mesa_libs=$nirRoot" lto=none module_mono_enabled=yes module_openxr_enabled=no module_jolt_physics_enabled=no module_raycast_enabled=no module_upnp_enabled=no -j6
```

O patch `godot-uwp-dualsense-v038.patch` deve ser aplicado depois do patch-base. Ele reconhece o DualSense e o DualSense Edge pelos IDs USB/Bluetooth `054C:0CE6` e `054C:0DF2`, usa `GamepadReading` quando o Windows oferece o mapeamento padrão e recorre a `RawGameController` para mapear rótulos de botões, direcional, analógicos e gatilhos quando necessário. O host informa o nome `DualSense Wireless Controller` ao jogo para que a interface use os prompts PlayStation já suportados pelo Rebirth. O mapeamento foi compilado, mas a resposta física do controle ainda depende de teste manual neste PC.

O overlay `godot-uwp-dualsense-diagnostics-v039.patch` Ele registra mudanças no número de dispositivos UWP, o VID/PID do primeiro RawGameController, a conexão ao Godot e a primeira amostra não neutra de botões/eixos no log do engine. Isso permite separar detecção do dispositivo de mapeamento de entrada durante o teste no Xbox.

Gere os quatro assets do MSIX com a arte fornecida, sem recortar o desenho:

```powershell
powershell.exe -ExecutionPolicy Bypass -File .\tools\build_package_icons.ps1 `
  -SourceImage C:\caminho\da\logo.jpg `
  -OutputDirectory .\game-payload\rebirth-icons-v0.3.9
```

O build completo levou **19 min 16,82 s** e terminou com sucesso. O resultado foi inspecionado como PE32+ AMD64 e copiado para `game-payload/godot-uwp-candidate/SuperMetroidRebirth.exe` (75.815.936 bytes; SHA-256 `8DB663A7C28600034D7F43B1F756F4D173F4B3C8380026E3D118BD5CE1C8CC5E`). O relatório registra dois avisos de variáveis/constante não usadas no driver D3D12. O executável ainda não foi lançado em Windows AppContainer nem no Xbox.

O executável resultante é `godot-4.7.2-stable/bin/godot.uwp.template_release.x86_64.llvm.mono.exe`. Para este alvo ele é instalado com o nome **SuperMetroidRebirth.exe**, correspondente ao caminho que a plataforma informa ao Godot. O pacote de dados fica ao lado: **SuperMetroidRebirth.pck**. O template não aceita `--path`/`--main-pack`; o host resolve a localização instalada automaticamente.

O módulo Mono está compilado no motor, mas a cena GDScript não seleciona a feature `dotnet`; nenhuma DLL NativeAOT é carregada no teste. Isso permite validar o motor independentemente do bloqueio de runtime C#.

Para reconstruir a cena e o pacote, partindo de diretório `package/` inexistente:

```bash
python3 tools/make_pck.py probe SuperMetroidRebirth.pck
python3 tools/stage_probe.py /caminho/do/motor.exe /caminho/dos/Assets-da-logo
# Acrescente os avisos de licença de Godot, dependências e Rebirth em package/Notices.
export MAKEMSIX=/caminho/makemsix
export OSSLSIGNCODE=/caminho/osslsigncode
python3 tools/package_layout.py package SM-Rebirth-Godot-DX12-Teste-Motor-v2.msix
python3 tools/audit_package.py SM-Rebirth-Godot-DX12-Teste-Motor-v2.msix SM-Rebirth-Godot-DX12-Teste-Motor-v2.cer reports/package-audit.json
```

Esse fluxo reconstrói somente o pacote de diagnóstico do motor. Ele usa o Microsoft MSIX SDK (`microsoft/msix-packaging`) e `osslsigncode`, com `cryptography` para gerar um certificado de desenvolvimento temporário. Ele não gera o MSIX completo descrito abaixo.

## Payload completo e MSIX v0.3.2 (histórico)

Neste checkpoint, a ROM Japan/USA v1.0 fornecida pelo usuário foi validada localmente e processada pelo extrator oficial Rebirth v1.5.9. O extrator gerou 14.815 assets; os 1.802 recursos do PCK original passaram a conferência MD5. O hash da ROM não é registrado nos relatórios.

O staging completo foi montado por `tools/stage_rebirth_game.py` em `game-payload/rebirth-game-stage-v0.3.2-full/`. A interface do script, da pasta `xbox/`, é:

```powershell
python .\tools\stage_rebirth_game.py `
  C:\caminho\SuperMetroidRebirth.exe `
  C:\caminho\release-original\SuperMetroidRebirth.exe `
  C:\caminho\assets-extraidos `
  C:\caminho\Engine.dll `
  C:\caminho\icones `
  C:\caminho\validated-rom.sfc `
  .\game-payload\rebirth-game-stage-v0.3.2-full
```

O último diretório precisa estar vazio ou não existir. Para o build v0.3.2, a pasta de ícones recebeu a logo original enviada pelo usuário. `Store.png` (50×50), `Tile.png` (150×150), `Small.png` (44×44) foram reduzidos com HighQualityBicubic sem recorte; `Splash.png` (620×300) mostra a imagem inteira centralizada em fundo preto. O staging preserva avisos de licença/créditos e usa `PackageAssets` para evitar colisões de nomes no Windows. ROM, PCK, assets extraídos, ícones, executáveis e staging permanecem locais e são ignorados pelo Git.

O MSIX histórico v0.3.2 (128.823.828 bytes; SHA-256 `7FDDBD01EA6CCE8DD402F331FFA3B77EB1A1EC5F697D9B9C58EC8DECB2DEBCB9`) foi assinado, confiado, instalado e iniciado. O app fechou após falhas de serialização D3D12 e erros de shader.

O relatório [`reports/rebirth-game-msix-build-v0.3.2.json`](reports/rebirth-game-msix-build-v0.3.2.json) documenta essa tentativa. O CRC e a assinatura do pacote foram verificados; o runtime não confirmou jogabilidade. Não publique ROM, PCK ou assets derivados.

Teste de lógica usado, com o editor Godot Linux oficial 4.7.2:

```bash
Godot_v4.7.2-stable_linux.x86_64 --main-pack "$PWD/SuperMetroidRebirth.pck" --headless --audio-driver Dummy --verbose --quit-after 120 -- --smoke-test
```

Esse comando confirma carregamento da cena e persistência, não renderização DX12. `reports/godot-uwp-final-build.log` é um log histórico de uma compilação incremental; o build Windows completo mais recente está registrado em `reports/godot-uwp-windows-build.json`.

## Histórico de diagnóstico até v0.3.6

O executável UWP foi recompilado com detalhes no caminho de erro de assinatura raiz. A alteração completa desde a release oficial está em [`godot-d3d12-root-signature-diagnostics.patch`](godot-d3d12-root-signature-diagnostics.patch); ela preserva o fallback 1.1 para 1.0 e registra flags, parâmetros, tabelas e exports D3D12. Na v0.3.5, os logs mostraram que o módulo carregado não expunha os exports esperados. A v0.3.6 passou a chamar o serializador importado diretamente e inicializou o dispositivo D3D12.

As tentativas v0.3.2–v0.3.6 estão registradas nos relatórios versionados em `reports/`. Elas foram instaladas e iniciadas nesta máquina, mas as versões anteriores à v0.3.7 encerravam durante a inicialização.

## Runtime atual v0.3.7

O MSIX atual, `game-payload/rebirth-msix-v0.3.7/SM-Rebirth-UWP-v0.3.7.msix`, foi assinado, verificado e instalado. Tamanho assinado: 128.757.388 bytes; SHA-256 `E5F13C93EA56E93DEA9386530E7A989E51E4C3A31FEBBA1BF67351CFD8CA0AD0`. Relatório: [`reports/rebirth-game-msix-build-v0.3.7.json`](reports/rebirth-game-msix-build-v0.3.7.json).

O host UWP chamava `Main::start()` como booleano. O retorno `EXIT_SUCCESS` é zero, então o código pulava `OS_UWP::run()` e encerrava após carregar a cena. A v0.3.7 compara o retorno explicitamente com `EXIT_SUCCESS` e propaga falhas de inicialização. A mudança está em [`godot-uwp-start-result-v037.patch`](godot-uwp-start-result-v037.patch); a compilação incremental do motor terminou em 2m18s e o executável tem SHA-256 `1443568C65F3B6BE9045F6396417B3CB9EFDD51C2E75ADFDA41B90D5B06EEBC5`.

Em Windows AppContainer, o processo segue respondendo e o log mostra `AttractDemoMode` percorrendo várias salas até a Landing Site na atualização 21052. Ainda faltam confirmação manual dos controles e de uma partida, áudio, saves, suspensão/retomada e execução no Xbox. O app não conseguiu criar o shader cache em `user://`, mas continuou executando.

## Biblioteca NativeAOT para UWP

No Windows, instale Visual Studio 2026 com os workloads Universal Windows Platform e Desktop Development with C++, Windows SDK 10.0.26100 e .NET SDK 10.0.405. Extraia a fonte oficial `SuperMetroidDecomp` da tag `v1.5.9` e execute o script PowerShell incluído:

```powershell
powershell.exe -ExecutionPolicy Bypass -File .\tools\publish_nativeaot_uwp.ps1 `
  -SourceRoot C:\caminho\SuperMetroidDecomp-v1.5.9 `
  -OutputDirectory .\game-payload\nativeaot-engine-candidate
```

Antes de publicar a DLL, aplique [`rebirth-gradedview-ready.patch`](rebirth-gradedview-ready.patch), [`rebirth-ceres-transition-diagnostics.patch`](rebirth-ceres-transition-diagnostics.patch), [`rebirth-uwp-zebes-mosaic-fallback-v313.patch`](rebirth-uwp-zebes-mosaic-fallback-v313.patch) e [`rebirth-uwp-heatglow-baked-light-fallback-v314.patch`](rebirth-uwp-heatglow-baked-light-fallback-v314.patch) à fonte Rebirth, nessa ordem. Eles corrigem o SubViewport inicial, registram Ceres, evitam o shader de mosaico na transição e pulam a luz calculada de HeatGlow no UWP. Aplique cada patch uma vez por árvore limpa:

```powershell
$sourceRoot = 'C:\caminho\SuperMetroidDecomp-v1.5.9'
$git = 'C:\Program Files\Microsoft Visual Studio\18\Community\Common7\IDE\CommonExtensions\Microsoft\TeamFoundation\Team Explorer\Git\cmd\git.exe'
foreach ($patchName in @('rebirth-gradedview-ready.patch', 'rebirth-ceres-transition-diagnostics.patch', 'rebirth-uwp-zebes-mosaic-fallback-v313.patch', 'rebirth-uwp-heatglow-baked-light-fallback-v314.patch')) {
    $patch = Join-Path (Resolve-Path .).Path $patchName
    & $git -C $sourceRoot apply --check $patch
    if ($LASTEXITCODE -ne 0) { throw "Patch check failed: $patchName" }
    & $git -C $sourceRoot apply $patch
    if ($LASTEXITCODE -ne 0) { throw "Patch failed: $patchName" }
}
```

O script usa `NativeLib=Shared`, `UseUwp=true`, TFM `net10.0-windows10.0.26100.0` e runtime `win-x64`. `tools/nativeaot-uwp-overrides.props` restringe essas propriedades ao projeto `Engine` e permite os blocos inseguros usados pelo ABI CsWinRT. Ao concluir, ele valida que `Engine.dll` é PE x64 sem cabeçalho CLR, confirma `godotsharp_game_main_init` e grava `Engine.imports.txt` via `dumpbin`.

O build verificado em 16/12/2026 emitiu `IL2104` e `IL3053` para `GodotSharp`. A DLL NativeAOT foi carregada no AppContainer pela v0.3.7; o Xbox ainda não foi testado. O resumo de hash, imports e limites está em [`reports/rebirth-nativeaot-uwp-build.json`](reports/rebirth-nativeaot-uwp-build.json).

## MSIX v0.3.9 para teste no Xbox

A v0.3.9 reutiliza a DLL NativeAOT v0.3.8, recompila o host UWP com os overlays DualSense e diagnósticos, e monta o MSIX com a logo fornecida. O manifesto aponta para os quatro arquivos gerados por `tools/build_package_icons.ps1`. O MSIX local foi assinado e passou `signtool verify /pa /v`; não foi instalado no PC. O usuário fará o teste no Xbox Dev Mode.

O executável UWP usado foi `godot-uwp-candidate-v0.3.9/SuperMetroidRebirth.exe` (75.830.784 bytes; SHA-256 `193D5771F13C1628576172A4B128FC2C393F6B669E01B635416DEB706B8ABE5C`). O pacote assinado tem 128.837.069 bytes e SHA-256 `87C686A3489C716ACF87F41D59477993C88FA4271BA5185A592E7E7566F409BD`. Consulte [`reports/rebirth-game-msix-build-v0.3.9.json`](reports/rebirth-game-msix-build-v0.3.9.json) para o manifesto de hashes e validações.

## MSIX v0.3.12 para teste no Xbox

A v0.3.10 omitiu o patch D3D12 v036 e a janela fechou com erro de serialização `0x80070057`. A v0.3.11 restaurou o patch e, no teste Windows UWP, chegou a `CeresDestruction`, `GameLoad` e `Arrival`. B gerou a máscara `8` e o jogo continuou. O host consome `GamepadB=196` e `GoBack=166`; o usuário fechou a janela manualmente.

O DualSense Bluetooth `054C:0CE6` expôs 14 botões, um switch e seis eixos, com rótulos `None`. O patch v312 habilita o fallback HID para esse dispositivo. Executável x64: SHA-256 `8DB55CB10C92377182B29C39152EA6F323765EF5037615F8330B19351BDD6E38`. MSIX assinado: 128.812.041 bytes; SHA-256 `E44CB620E21E3AC419753DA98268266B12217595DC4B8B7603185AB2A5C67C8F`. [Relatório](reports/rebirth-game-msix-build-v0.3.12.json).

A v0.3.12 não foi instalada neste PC. Os botões Sony e o crash anterior no Xbox ainda precisam de teste no hardware. ROM, PCK, assets, MSIX e chave privada ficam fora do Git.

## MSIX v0.3.13 para teste no Xbox

O log Xbox da v0.3.12 termina em `CeresDestruction`, `elapsed=705 phase=FadingInZebes`, sem exceção final. A memória estava em 1.022.046.208 bytes para orçamento de 5.368.709.120. O último botão B precede a cinemática. Nesta fase, `MosaicPicture` se torna visível com seu shader de pixelização; o patch v313 elimina somente esse shader no UWP e registra cada quadro até `ClearingZebes`. Isso é um teste de hipótese, não uma correção confirmada no hardware.

A biblioteca NativeAOT recompilada tem 31.963.136 bytes e SHA-256 `CFF1A2850DEA5ABADC968FB63D2C303F32543AD6A3A160E8A1B3D6851FDA14FF`. O executável Godot e o PCK da v0.3.12 foram mantidos. O MSIX v0.3.13.0 assinado tem 128.816.645 bytes e SHA-256 `81B1B6D99BBD1FBA9F106863EF7F400A81D52E0794FC8A37311D5CB43F89F06E`; o [relatório de build](reports/rebirth-game-msix-build-v0.3.13.json) registra hashes, assinatura e limites da validação. O teste no Xbox ainda está pendente.

## MSIX v0.3.14 para testar os mapas no Xbox

O pacote mantém a base Rebirth v1.5.9, o PCK e a logo da v0.3.13. O patch `godot-uwp-userdir-slashes-v314.patch` normaliza `OS_UWP::get_user_data_dir()`, permitindo que `DirAccessWindows` abra `user://`. O patch `rebirth-uwp-heatglow-baked-light-fallback-v314.patch` mantém os sprites de brilho e evita apenas `Baked`/`PointLight2D` e a leitura GPU→CPU no UWP. Aplique os patches após v312 e v313, respectivamente.

Godot UWP x64: SHA-256 `C557EDD1CE15B737690B716C7B8AA37D781DF0E41F1431A43E5B01080586A6E2`. Engine.dll NativeAOT: SHA-256 `BA42019B603640696E18360BF579B56FDC28E4D2548C6AA7BEC5E92A5584A921`. MSIX assinado: 128814481 bytes; SHA-256 `F7785C58D8D8CA87ABBA3DB30D09912B482F831C3B0BC6D1018E8286E9FDAD07`. No PC, o aplicativo chegou a `TitleMode` e criou o cache de shaders sem o aviso anterior. O [relatório](reports/rebirth-game-msix-build-v0.3.14.json) registra os hashes e o limite do teste; os mapas ainda exigem validação no Xbox.

O upstream v2.1.8 foi baixado e revisado. A migração integral exige atualizar bindings GodotSharp, estrutura do projeto, PCK e assets, e essa versão ainda contém a leitura GPU→CPU em HeatGlow.
