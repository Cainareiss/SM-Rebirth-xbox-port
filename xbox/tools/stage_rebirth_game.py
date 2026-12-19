"""Stage Rebirth 1.5.9 with a separately built UWP NativeAOT Engine.dll.

Do not supply the DLL from the Windows desktop release: its runtime imports
and packaging contract are different. This command intentionally requires the
UWP DLL as an explicit input, and refuses the known desktop DLL hash.
"""
from pathlib import Path
import hashlib
import shutil
import struct
import sys


def original_pck(executable: Path) -> bytes:
    with executable.open('rb') as stream:
        stream.seek(0, 2)
        length = stream.tell()
        stream.seek(length - 12)
        pack_size, magic = struct.unpack('<QI', stream.read(12))
        if magic != 0x43504447 or pack_size > length - 12 or pack_size < 112:
            raise ValueError('The executable has no valid trailing Godot PCK')
        stream.seek(length - pack_size - 12)
        pack = stream.read(pack_size)
    magic, version, major, minor, patch, flags, base, directory = struct.unpack_from('<6I2Q', pack)
    if (magic, version, major, minor, patch, flags) != (0x43504447, 4, 4, 7, 2, 2):
        raise ValueError('Expected an unencrypted Godot 4.7.2 PCK v4')
    if base > len(pack) or directory > len(pack) - 4:
        raise ValueError('Invalid PCK offsets')
    count = struct.unpack_from('<I', pack, directory)[0]
    if not 300 < count < 100000:
        raise ValueError(f'Unexpected Rebirth resource count: {count}')
    paths = []
    offset = directory + 4
    for _ in range(count):
        name_length = struct.unpack_from('<I', pack, offset)[0]
        if name_length > 10000 or offset + name_length + 40 > len(pack):
            raise ValueError('Invalid resource entry')
        offset += 4
        name = pack[offset:offset+name_length].rstrip(b'\0').decode('utf-8')
        offset += name_length
        file_offset, file_size = struct.unpack_from('<QQ', pack, offset)
        checksum = pack[offset+16:offset+32]
        flags = struct.unpack_from('<I', pack, offset+32)[0]
        offset += 36
        if flags & 1 or flags & 8 or base + file_offset + file_size > len(pack):
            raise ValueError(f'Unsupported PCK resource: {name} (flags {flags})')
        if hashlib.md5(pack[base+file_offset:base+file_offset+file_size]).digest() != checksum:
            raise ValueError(f'PCK resource digest mismatch: {name}')
        paths.append(name)
    if 'project.binary' not in paths or not any('game_loop.tscn' in p for p in paths) or not any('game_definition' in p for p in paths):
        raise ValueError('Rebirth game loop or definition missing: ' + repr(paths[-8:]))
    print(f'Original Rebirth PCK verified: {count} resources, {len(pack)} bytes')
    return pack


def require_uwp_library(path: Path, desktop: Path) -> None:
    data = path.read_bytes()
    if hashlib.sha256(data).digest() == hashlib.sha256(desktop.read_bytes()).digest():
        raise ValueError('This is the desktop Engine.dll. Rebuild NativeAOT for UWP.')
    if data[:2] != b'MZ':
        raise ValueError('Engine.dll is not a PE image')
    pe = struct.unpack_from('<I', data, 0x3c)[0]
    if pe + 24 > len(data) or data[pe:pe+4] != b'PE\0\0' or struct.unpack_from('<H', data, pe+4)[0] != 0x8664:
        raise ValueError('Engine.dll must be x64 PE')
    optional_header = pe + 24
    optional_header_size = struct.unpack_from('<H', data, pe+20)[0]
    if optional_header_size < 2 or optional_header + optional_header_size > len(data):
        raise ValueError('Engine.dll has an incomplete PE optional header')
    magic = struct.unpack_from('<H', data, optional_header)[0]
    if magic == 0x20b:
        data_directories = optional_header + 112
    elif magic == 0x10b:
        data_directories = optional_header + 96
    else:
        raise ValueError('Engine.dll has an unsupported PE optional header')
    if data_directories + 15 * 8 > optional_header + optional_header_size:
        raise ValueError('Engine.dll has an incomplete PE data directory')
    clr_rva, clr_size = struct.unpack_from('<II', data, data_directories + 14 * 8)
    if clr_rva or clr_size:
        raise ValueError('Engine.dll has a CLR header; publish it as NativeAOT Shared for UWP')
    if b'godotsharp_game_main_init' not in data:
        raise ValueError('NativeAOT Godot entrypoint not found in Engine.dll')
    # UWP API compatibility cannot be proven from an import-name check.
    # The binary still requires an actual installation/launch in AppContainer.


def main() -> None:
    if len(sys.argv) != 8:
        raise SystemExit('stage_rebirth_game.py engine-uwp.exe original-desktop.exe extracted-assets uwp-Engine.dll icons-folder validated-rom.sfc empty-output-folder')
    engine, released_exe, assets, uwp_dll, icons, rom_path, output = map(Path, sys.argv[1:])
    if output.exists():
        raise ValueError('Choose a new empty staging directory')
    reference_dll = released_exe.parent/'data_Engine_windows_x86_64/Engine.dll'
    require_uwp_library(uwp_dll, reference_dll)
    expected = '12b77c4bc9c1832cee8881244659065ee1d84c70c3d29e6eaf92e6798cc2ca72'
    rom = rom_path.read_bytes()
    if hashlib.sha256(rom).hexdigest() != expected:
        raise ValueError('Supplied ROM checksum is different from the validated revision')
    pck = original_pck(released_exe)
    file_count = sum(path.is_file() for path in assets.rglob('*'))
    if file_count < 14000 or not (assets.parent/'assets.made').exists():
        raise ValueError('Assets are incomplete or the extraction version marker is absent')
    output.mkdir(parents=True)
    shutil.copy2(engine, output/'SuperMetroidRebirth.exe')
    (output/'SuperMetroidRebirth.pck').write_bytes(pck)
    dll_target = output/'data_Engine_windows_x86_64'
    dll_target.mkdir()
    shutil.copy2(uwp_dll, dll_target/'Engine.dll')
    shutil.copytree(assets, output/'assets')
    # Keep package metadata separate from the lowercase game data folder. Windows
    # filesystems are case-insensitive, so "Assets" would collide with "assets".
    package_assets = output/'PackageAssets'
    package_assets.mkdir()
    for name in ('Store.png', 'Tile.png', 'Small.png', 'Splash.png'):
        shutil.copy2(icons/name, package_assets/name)
    shutil.copy2(rom_path, package_assets/'sm.sfc')
    (output/'AppxManifest.xml').write_text('''<?xml version="1.0" encoding="utf-8"?>
<Package xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10" xmlns:uap="http://schemas.microsoft.com/appx/manifest/uap/windows10" IgnorableNamespaces="uap">
 <Identity Name="DarcReis.SMRebirthGodotGame" Publisher="CN=DarcReis UWP Lab" Version="0.3.9.0" ProcessorArchitecture="x64"/>
 <Properties><DisplayName>Super Metroid Rebirth UWP</DisplayName><PublisherDisplayName>Dar'C Reis</PublisherDisplayName><Logo>PackageAssets\\Store.png</Logo></Properties>
 <Dependencies><TargetDeviceFamily Name="Windows.Universal" MinVersion="10.0.19041.0" MaxVersionTested="10.0.26100.0"/></Dependencies>
 <Resources><Resource Language="pt-BR"/></Resources>
 <Applications><Application Id="Game" Executable="SuperMetroidRebirth.exe" EntryPoint="DarcReis.SMRebirthGodotGame.App">
  <uap:VisualElements DisplayName="Super Metroid Rebirth UWP" Description="Rebirth 1.5.9 Godot UWP DirectX 12" BackgroundColor="#000000" Square150x150Logo="PackageAssets\\Tile.png" Square44x44Logo="PackageAssets\\Small.png">
   <uap:SplashScreen Image="PackageAssets\\Splash.png" BackgroundColor="#000000"/>
  </uap:VisualElements>
 </Application></Applications>
</Package>
''')
    notices = output/'Notices'
    notices.mkdir()
    notice_sources = [
        (Path(__file__).resolve().parents[1]/'godot-4.7.2-stable'/'COPYRIGHT.txt', 'Godot-COPYRIGHT.txt'),
        (Path(__file__).resolve().parents[1]/'godot-4.7.2-stable'/'LICENSE.txt', 'Godot-LICENSE.txt'),
        (released_exe.parent/'CREDITS.md', 'Rebirth-CREDITS.md'),
    ]
    for source, name in notice_sources:
        if source.is_file():
            shutil.copy2(source, notices/name)
    print(f'Staged Rebirth game: {file_count} extracted assets, new NativeAOT UWP library')


if __name__ == '__main__':
    main()
