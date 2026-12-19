"""Stage the UWP engine test, not a playable Rebirth game."""
from pathlib import Path
import shutil
import sys

root = Path(__file__).resolve().parents[1]
engine, icons = map(Path, sys.argv[1:])
stage = root / 'package'
if stage.exists():
    raise SystemExit('Refusing to overwrite an existing stage. Use a clean package directory.')
stage.mkdir()
(stage / 'PackageAssets').mkdir()
for name in ('Store.png', 'Tile.png', 'Small.png', 'Splash.png'):
    shutil.copy2(icons/name, stage/'PackageAssets'/name)
shutil.copy2(engine, stage/'SuperMetroidRebirth.exe')
shutil.copy2(root/'SuperMetroidRebirth.pck', stage/'SuperMetroidRebirth.pck')
(stage/'AppxManifest.xml').write_text('''<?xml version="1.0" encoding="utf-8"?>
<Package xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10" xmlns:uap="http://schemas.microsoft.com/appx/manifest/uap/windows10" IgnorableNamespaces="uap">
 <Identity Name="DarcReis.SMRebirthGodotTest" Publisher="CN=DarcReis UWP Lab" Version="0.2.0.0" ProcessorArchitecture="x64"/>
 <Properties><DisplayName>Rebirth - Teste Godot DX12</DisplayName><PublisherDisplayName>Dar'C Reis</PublisherDisplayName><Logo>PackageAssets\\Store.png</Logo></Properties>
 <Dependencies><TargetDeviceFamily Name="Windows.Universal" MinVersion="10.0.19041.0" MaxVersionTested="10.0.26100.0"/></Dependencies>
 <Resources><Resource Language="pt-BR"/></Resources>
 <Applications><Application Id="MotorTest" Executable="SuperMetroidRebirth.exe" EntryPoint="DarcReis.SMRebirthGodotTest.App">
  <uap:VisualElements DisplayName="Rebirth - Teste Godot DX12" Description="Teste do motor UWP e shaders. Nao e o jogo completo." BackgroundColor="#0A1120" Square150x150Logo="PackageAssets\\Tile.png" Square44x44Logo="PackageAssets\\Small.png">
   <uap:SplashScreen Image="PackageAssets\\Splash.png" BackgroundColor="#0A1120"/>
  </uap:VisualElements>
 </Application></Applications>
</Package>
''')
(stage/'Build.txt').write_text('Godot 4.7.2 UWP x64 / DirectX 12 / motor v2\n'
    'Engine test only. No playable Rebirth game or NativeAOT Engine.dll in this package.\n'
    'Original shader programs: Rebirth v1.5.9 MorphBallInDepth and PowerBombInDepth.\n'
    'Synthetic demo timing; Xbox runtime validation pending.\n')
print(stage)
