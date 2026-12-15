"""Build an unencrypted Godot PCK v2 from a self-contained probe project."""
from pathlib import Path
import hashlib
import struct
import sys

source, output = map(Path, sys.argv[1:])
files = sorted(p for p in source.rglob('*') if p.is_file() and '.godot' not in p.parts)
entries, payload, offset = [], bytearray(), 0
for file in files:
    data = file.read_bytes()
    name = ('res://' + file.relative_to(source).as_posix()).encode()
    name += bytes((-len(name)) % 4)
    entries.append(struct.pack('<I', len(name)) + name + struct.pack('<QQ', offset, len(data))
                   + hashlib.md5(data).digest() + struct.pack('<I', 0))
    payload.extend(data)
    payload.extend(bytes((-len(data)) % 16))
    offset = len(payload)
table = struct.pack('<I', len(entries)) + b''.join(entries)
filebase = 96 + len(table)
padding = bytes((-filebase) % 16)
filebase += len(padding)
header = struct.pack('<6IQ', 0x43504447, 2, 4, 7, 2, 2, filebase) + bytes(64)
output.parent.mkdir(parents=True, exist_ok=True)
output.write_bytes(header + table + padding + payload)
print(f'{output.name}: {len(files)} files, {output.stat().st_size} bytes')
