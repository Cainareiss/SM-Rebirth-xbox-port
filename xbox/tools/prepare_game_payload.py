"""Prepare real PCK and validated ROM-derived data; no DLL or false MSIX."""
from pathlib import Path
import hashlib
import shutil
import sys

from stage_rebirth_game import original_pck


def main() -> None:
    if len(sys.argv) != 7:
        raise SystemExit('prepare_game_payload.py engine-uwp.exe original-desktop.exe extracted-assets icons-folder validated-rom.sfc output-folder')
    engine, original, assets, icons, rom, output = map(Path, sys.argv[1:])
    if output.exists():
        raise ValueError('Output must be absent')
    if hashlib.sha256(rom.read_bytes()).hexdigest() != '12b77c4bc9c1832cee8881244659065ee1d84c70c3d29e6eaf92e6798cc2ca72':
        raise ValueError('Incorrect ROM revision')
    if not (assets.parent/'assets.made').exists():
        raise ValueError('Missing extraction version marker')
    count = sum(p.is_file() for p in assets.rglob('*'))
    if count < 14000:
        raise ValueError(f'Incomplete extracted assets: {count}')
    pck = original_pck(original)
    output.mkdir(parents=True)
    shutil.copy2(engine, output/'SuperMetroidRebirth.exe')
    (output/'SuperMetroidRebirth.pck').write_bytes(pck)
    shutil.copytree(assets, output/'assets')
    shutil.copy2(assets.parent/'assets.made', output/'assets.made')
    (output/'Assets').mkdir()
    for name in ('Store.png', 'Tile.png', 'Small.png', 'Splash.png'):
        shutil.copy2(icons/name, output/'Assets'/name)
    shutil.copy2(rom, output/'Assets/sm.sfc')
    (output/'README.txt').write_text('Rebirth 1.5.9 integration payload.\n'
        'NOT INSTALLABLE: UWP NativeAOT Engine.dll is missing.\n'
        'Do not package the Windows desktop release Engine.dll: it is not validated for UWP.\n'
        'Build tools/publish_nativeaot_uwp.ps1 on Windows/Visual Studio 2026,\n'
        'then stage the verified DLL with tools/stage_rebirth_game.py.\n'
        'Xbox Dev Mode game/DirectX 12 execution and memory still require console validation.\n')
    print(f'Prepared {count} ROM-derived assets and original game PCK without a placeholder DLL')


if __name__ == '__main__':
    main()
