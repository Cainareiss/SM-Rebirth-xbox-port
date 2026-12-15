"""Inspect the signed MSIX payload without claiming Xbox execution."""
from pathlib import Path
import hashlib
import json
import struct
import sys
import xml.etree.ElementTree as ET
import zipfile

package, certificate, report = map(Path, sys.argv[1:])
with zipfile.ZipFile(package) as archive:
    assert archive.testzip() is None, 'ZIP checksum error'
    names = archive.namelist()
    for name in ('AppxSignature.p7x', 'AppxBlockMap.xml', '[Content_Types].xml',
                 'SuperMetroidRebirth.exe', 'SuperMetroidRebirth.pck'):
        assert name in names, f'Missing {name}'
    manifest = ET.fromstring(archive.read('AppxManifest.xml'))
    ns = {'p': 'http://schemas.microsoft.com/appx/manifest/foundation/windows10'}
    identity = manifest.find('p:Identity', ns)
    assert identity.attrib['ProcessorArchitecture'] == 'x64'
    assert identity.attrib['Name'] == 'DarcReis.SMRebirthGodotTest'
    assert identity.attrib['Publisher'] == 'CN=DarcReis UWP Lab'
    exe = archive.read('SuperMetroidRebirth.exe')
    assert exe[:2] == b'MZ'
    pe = struct.unpack_from('<I', exe, 0x3c)[0]
    assert exe[pe:pe+4] == b'PE\0\0'
    assert struct.unpack_from('<H', exe, pe+4)[0] == 0x8664
    optional = pe + 24
    assert struct.unpack_from('<H', exe, optional)[0] == 0x20b
    assert struct.unpack_from('<H', exe, optional+68)[0] == 2
    assert struct.unpack_from('<H', exe, optional+70)[0] & 0x1000
    pck = archive.read('SuperMetroidRebirth.pck')
    magic, version = struct.unpack_from('<2I', pck)
    assert (magic, version) == (0x43504447, 2)
    filebase = struct.unpack_from('<Q', pck, 24)[0]
    count = struct.unpack_from('<I', pck, 96)[0]
    cursor, resources = 100, []
    for _ in range(count):
        length = struct.unpack_from('<I', pck, cursor)[0]
        cursor += 4
        name = pck[cursor:cursor+length].rstrip(b'\0').decode()
        cursor += length
        offset, size = struct.unpack_from('<QQ', pck, cursor)
        expected = pck[cursor+16:cursor+32]
        cursor += 36
        assert hashlib.md5(pck[filebase+offset:filebase+offset+size]).digest() == expected, name
        resources.append(name)
    assert 'res://main.gd' in resources
    assert not any(name.endswith('Engine.dll') for name in names)
result = {
    'package': package.name, 'size': package.stat().st_size,
    'sha256': hashlib.sha256(package.read_bytes()).hexdigest(),
    'certificate_sha256': hashlib.sha256(certificate.read_bytes()).hexdigest(),
    'identity': identity.attrib, 'architecture': 'AMD64 / PE32+ / Windows GUI / AppContainer',
    'exe_sha256': hashlib.sha256(exe).hexdigest(), 'pck_resources': resources,
    'zip_checksums': 'passed', 'pck_checksums': 'passed',
    'signature': 'Verified separately using osslsigncode and the included development certificate',
    'scope': 'Engine/shader test. No full game, no Xbox runtime validation.'
}
report.parent.mkdir(parents=True, exist_ok=True)
report.write_text(json.dumps(result, indent=2))
print(json.dumps(result, indent=2))
