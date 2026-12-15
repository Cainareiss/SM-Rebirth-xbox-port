"""Copy exact shader strings from the pinned Rebirth 1.5.9 C# sources."""
from pathlib import Path
import hashlib
import json
import re
import sys
import textwrap

source, dest = map(Path, sys.argv[1:])
dest.mkdir(parents=True, exist_ok=True)

def shader(file, name, substitutions=None):
    text = (source / file).read_text()
    raw = r'"""[\s\S]*?"""'
    term = r'(?:' + raw + r'|\w+(?:\.\w+)*)'
    expression = re.search(r'const string ' + name + r'\s*=\s*(' + raw +
                           r'(?:\s*\+\s*' + term + r')*)\s*;', text)
    if not expression:
        raise ValueError(f'Missing {file}:{name}')
    pieces = re.split(r'"""', expression.group(1))
    value = ''
    for i, piece in enumerate(pieces):
        if i % 2:
            value += textwrap.dedent(piece).strip('\n') + '\n'
        elif piece.strip():
            symbol = piece.strip().strip('+').strip()
            value += (substitutions or {})[symbol]
    return value

noise = shader('EffectNoise.cs', 'Code')
outputs = {
    'morph_shell.gdshader': shader('MorphBallInDepth.cs', 'ShellShader'),
    'morph_shine.gdshader': shader('MorphBallInDepth.cs', 'ShineCode'),
    'power_bend.gdshader': shader('PowerBombInDepth.cs', 'BendCode'),
    'power_blast.gdshader': shader('PowerBombInDepth.cs', 'BlastCode', {'EffectNoise.Code': noise}),
}
for name, content in outputs.items():
    (dest / name).write_text(content)
(dest / 'provenance.json').write_text(json.dumps({
    'release': 'MrJackSpade/SuperMetroidDecomp v1.5.9',
    'source_hashes': {name: hashlib.sha256((source/name).read_bytes()).hexdigest()
                      for name in ('MorphBallInDepth.cs', 'PowerBombInDepth.cs', 'EffectNoise.cs')},
    'shader_hashes': {name: hashlib.sha256(content.encode()).hexdigest() for name, content in outputs.items()},
    'scope': 'Exact shader text; demo timing is synthetic, not the game simulation.'
}, indent=2))
print(f'{len(outputs)} original shader programs extracted')
