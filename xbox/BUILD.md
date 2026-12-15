# Compilação reproduzível

> Este arquivo registra os comandos usados no checkpoint local. Os arquivos de `upstream/` não foram publicados no fork; baixe-os das URLs abaixo e coloque-os nesse diretório antes de executar os comandos. O alvo é Godot 4.7.2 com o código do Rebirth **v1.5.9**, não o `main` atual.

Base: arquivo oficial `godot-4.7.2.tar.gz`, com o patch `godot-uwp.patch` deste pacote. Nenhuma alteração precisa ser feita manualmente sobre arquivos gerados.

Dependências usadas: Python 3, SCons, LLVM-MinGW **20261202 UCRT Ubuntu 22.04 x86_64**, utilitários `tar`, `unzip`, `git`, e o NIR estático oficial **25.3.1-3 / x86_64 LLVM**. A toolchain LLVM não é incluída neste ZIP. Os arquivos Godot, NIR e fontes originais do Rebirth estão em `upstream/`; os hashes estão em `SHA256SUMS.txt`.

URLs de origem:

- https://github.com/godotengine/godot/archive/refs/tags/4.7.2-stable.tar.gz
- https://github.com/godotengine/godot-nir-static/releases/download/25.3.1-3/godot-nir-static-x86_64-llvm-release.zip
- https://github.com/mstorsjo/llvm-mingw/releases/tag/20261202
- https://github.com/MrJackSpade/SuperMetroidDecomp/releases/tag/v1.5.9

Exemplo de compilação, executado na raiz extraída deste checkpoint:

```bash
tar -xzf upstream/godot-4.7.2.tar.gz
git -C godot-4.7.2-stable apply --check ../godot-uwp.patch
git -C godot-4.7.2-stable apply ../godot-uwp.patch
mkdir -p godot-4.7.2-stable/bin/build_deps/mesa-x86_64-llvm
unzip upstream/godot-nir-x64.zip -d godot-4.7.2-stable/bin/build_deps/mesa-x86_64-llvm
export MINGW_PREFIX=/caminho/llvm-mingw-20261202-ucrt-ubuntu-22.04-x86_64
python3 -m SCons -C godot-4.7.2-stable platform=uwp target=template_release arch=x86_64 use_llvm=yes lto=none module_mono_enabled=yes module_openxr_enabled=no module_jolt_physics_enabled=no module_raycast_enabled=no module_upnp_enabled=no -j6
```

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

O empacotamento usa o Microsoft MSIX SDK (`microsoft/msix-packaging`) e `osslsigncode`, com `cryptography` para gerar um certificado de desenvolvimento temporário. A chave privada não está no checkpoint. Recompilar/assinar produz outro hash e outro certificado; preserve a identidade de publicação apropriada quando houver uma cadeia de atualizações real.

Teste de lógica usado, com o editor Godot Linux oficial 4.7.2:

```bash
Godot_v4.7.2-stable_linux.x86_64 --main-pack "$PWD/SuperMetroidRebirth.pck" --headless --audio-driver Dummy --verbose --quit-after 120 -- --smoke-test
```

Esse comando confirma carregamento da cena e persistência, não renderização DX12. A primeira compilação ampla precisou de correções de plataforma; a compilação final incremental levou 7,10 segundos. Logs e limites estão em `reports/`.
