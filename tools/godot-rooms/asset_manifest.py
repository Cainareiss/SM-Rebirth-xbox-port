"""Lists every asset file the Godot project names, and what reads each.

    python tools/godot-rooms/asset_manifest.py

The Godot project commits no assets: the asset extractor writes them. This writes down what it must write, as
godot/engine/content/asset-manifest.md, by reading the project's scenes and scripts as text:

- each data file a scene gives a thing, with the type that reads it and the values that type takes from it by name:
  the names its values class (core/Rebirth.Core/Values, named by the type's NewValues or by the field it keeps its
  values in, _values or _data) reads, as the generated JSON reader names them;
- each room layout, with the terrain patches the project asks it for by name;
- every other file a scene or a script names: pictures, timelines, shots, effects.

What lies inside each kind of file is described beside it, in asset-formats.md, and exactly in the remarks of the
type that reads it.
"""
from __future__ import annotations

import os
import re

GODOT = os.path.normpath(os.path.join(os.path.dirname(__file__), '..', '..', 'godot'))
VALUES = os.path.normpath(os.path.join(os.path.dirname(__file__), '..', '..', 'core', 'Rebirth.Core', 'Values'))
ASSET = re.compile(r'"([a-z0-9_]+(?:/[a-z0-9_{}]+)+\.(?:json|png|ogg|wav))"')


def files(extension: str) -> list[str]:
    found = []
    for folder, _, names in os.walk(GODOT):
        if '.godot' in folder or os.sep + 'tests' in folder or os.sep + 'assets' in folder:
            continue
        found += [os.path.join(folder, name) for name in names if name.endswith(extension)]
    return sorted(found)


def read(path: str) -> str:
    with open(path, encoding='utf-8-sig') as source:
        return source.read()


def snake(name: str) -> str:
    """A property's name in snake case, as the generated JSON reader writes it (Rebirth.Json.Generator's Snake)."""
    out = ''
    for index, letter in enumerate(name):
        if letter.isupper():
            after_word = index > 0 and (name[index - 1].islower() or name[index - 1].isdigit())
            ends_capitals = index > 0 and name[index - 1].isupper() and index + 1 < len(name) and name[index + 1].islower()
            if (after_word or ends_capitals) and out and out[-1] != '_':
                out += '_'
            out += letter.lower()
        else:
            out += letter
    return out


class ValueClasses:
    """The values classes of core/Rebirth.Core/Values: each one's base, and the names its JSON reader reads."""

    PROPERTY = re.compile(r'\b(\w+)\s*\{\s*get;\s*(?:\w+\s+)?set;')

    def __init__(self) -> None:
        self.base: dict[str, str] = {}
        self.names: dict[str, list[str]] = {}
        for folder, _, names in os.walk(VALUES):
            for file in sorted(name for name in names if name.endswith('.cs')):
                self.read(read(os.path.join(folder, file)))

    def read(self, text: str) -> None:
        declared = re.search(r'\bclass (\w+)\s*(?::\s*(\w+))?', text)
        if not declared:
            return
        name = declared.group(1)
        pascal = 'JsonCase.Pascal' in text[:declared.start()]
        self.base[name] = declared.group(2) or ''
        found = self.names.setdefault(name, [])
        attributes = ''
        for line in text[declared.end():].split('\n'):
            stripped = line.strip()
            if stripped.startswith('['):
                attributes += stripped
                continue
            matched = self.PROPERTY.search(stripped)
            if matched and ' static ' not in f' {stripped} ' and 'JsonIgnore' not in attributes:
                named = re.search(r'JsonName\("([^"]+)"\)', attributes)
                found.append(named.group(1) if named else matched.group(1) if pascal else snake(matched.group(1)))
            if stripped and not stripped.startswith('///'):
                attributes = ''

    def all_names(self, name: str) -> list[str]:
        names: list[str] = []
        while name:
            names += self.names.get(name, [])
            name = self.base.get(name, '')
        return names


class Types:
    """The project's types that take values from data files: each one's base, and the values class it reads them into."""

    def __init__(self) -> None:
        self.base: dict[str, str] = {}
        self.reads: dict[str, str] = {}
        self.of_script: dict[str, str] = {}
        self.classes = ValueClasses()
        for path in files('.cs'):
            text = read(path)
            declared = re.search(r'\bclass (\w+)(?:<[^>]*>)?\s*(?:\([^)]*\))?\s*:\s*(\w+)', text) or re.search(r'\bclass (\w+)', text)
            if not declared:
                continue
            name = declared.group(1)
            self.base[name] = declared.group(2) if declared.lastindex and declared.lastindex > 1 else ''
            values = re.search(r'\b(?:override|virtual) (\w+) NewValues\(\)', text)
            kept = re.search(r'\bprivate (\w+)\?? _(?:values|data)\b', text)
            if values:
                self.reads[name] = values.group(1)
            elif kept and kept.group(1) in self.classes.names:
                self.reads[name] = kept.group(1)
            self.of_script['res://' + os.path.relpath(path, GODOT).replace(os.sep, '/')] = name

    def all_values(self, name: str) -> list[str]:
        while name and name not in self.reads:
            name = self.base.get(name, '')
        return sorted(set(self.classes.all_names(self.reads[name]))) if name else []


def scene_nodes(path: str, types: Types, roots: dict[str, tuple[str, str]]):
    """Each node of a scene that has a script or is an instance: (type name, its properties)."""
    text = read(path)
    scripts = dict(re.findall(r'\[ext_resource type="Script" path="([^"]+)" id="([^"]+)"\]', text))
    scripts = {ident: script for script, ident in scripts.items()}
    scenes = dict(re.findall(r'\[ext_resource type="PackedScene" path="([^"]+)" id="([^"]+)"\]', text))
    scenes = {ident: scene for scene, ident in scenes.items()}
    for block in text.split('\n\n'):
        head = re.match(r'\[node name="[^"]+"(.*?)\]', block)
        if not head:
            continue
        properties = dict(re.findall(r'^(\w+) = (.*)$', block, re.M))
        script = re.search(r'ExtResource\("([^"]+)"\)', properties.get('script', ''))
        instance = re.search(r'instance=ExtResource\("([^"]+)"\)', head.group(1))
        if script:
            yield types.of_script.get(scripts[script.group(1)], ''), properties, None
        elif instance:
            yield '', properties, scenes[instance.group(1)]


def main() -> None:
    types = Types()
    scene_paths = files('.tscn')
    # Each scene's root: its type, and the data file it names.
    roots: dict[str, tuple[str, str]] = {}
    for path in scene_paths:
        for kind, properties, _ in scene_nodes(path, types, roots):
            roots['res://' + os.path.relpath(path, GODOT).replace(os.sep, '/')] = (kind, properties.get('DataFile', '').strip('"'))
            break

    data: dict[str, set[str]] = {}
    layouts: dict[str, set[str]] = {}
    others: dict[str, set[str]] = {}
    for path in scene_paths:
        where = os.path.relpath(path, GODOT).replace(os.sep, '/')
        text = read(path)
        for kind, properties, instanced in scene_nodes(path, types, roots):
            if instanced:
                kind, file = roots.get(instanced, ('', ''))
                file = properties.get('DataFile', '"' + file + '"').strip('"')
            else:
                file = properties.get('DataFile', '').strip('"')
            if file:
                data.setdefault(file, set()).add(kind)
        for layout in re.findall(r'LayoutFile = "([^"]+)"', text):
            layouts.setdefault(layout, set())
        if '/rooms/' in where:
            patches = set()
            for listed in re.findall(r'^Patches = PackedStringArray\((.*)\)$', text, re.M):
                patches |= set(re.findall(r'"([^"]+)"', listed))
            patches |= set(re.findall(r'^\w*Patch = "([^"]+)"$', text, re.M))
            patches |= set(re.findall(r'^AppliesPatch = "([^"]+)"$', text, re.M))
            for listed in re.findall(r'^\w*Patches = Array\[String\]\(\[(.*)\]\)$', text, re.M):
                patches |= set(re.findall(r'"([^"]+)"', listed))
            for layout in set(re.findall(r'LayoutFile = "([^"]+)"', text)):
                layouts[layout] |= patches
        for file in ASSET.findall(text):
            if file not in data and file not in layouts:
                others.setdefault(file, set()).add(where)
    for path in files('.cs'):
        where = os.path.relpath(path, GODOT).replace(os.sep, '/')
        code = re.sub(r'^\s*///.*$', '', read(path), flags=re.M)
        for file in ASSET.findall(code):
            if file not in data and file not in layouts:
                others.setdefault(file, set()).add(where)

    lines = ['# What the project asks of the assets', '',
             'Written by `tools/godot-rooms/asset_manifest.py`; do not edit it by hand. It lists every asset file the',
             "project's scenes and scripts name. What lies inside each kind of file is in",
             '[asset-formats.md](asset-formats.md).', '',
             '## Data files given to things', '',
             'Each is read by the type shown, which takes the listed values from it by name: every value its values',
             'class in core/Rebirth.Core/Values reads, as its JSON reader names them.', '',
             '| File | Read by | Values by name |', '| --- | --- | --- |']
    for file in sorted(data):
        kinds = sorted(kind for kind in data[file] if kind)
        values = sorted({value for kind in kinds for value in types.all_values(kind)})
        lines.append(f'| `{file}` | {", ".join(f"`{kind}`" for kind in kinds)} | {", ".join(values)} |')
    lines += ['', '## Room layouts', '',
              'Each is a terrain layout. Those with patches listed must hold patches of those names.', '',
              '| File | Patches |', '| --- | --- |']
    for file in sorted(layouts):
        lines.append(f'| `{file}` | {", ".join(sorted(layouts[file]))} |')
    lines += ['', '## Other files named', '', '| File | Named in |', '| --- | --- |']
    for file in sorted(others):
        named = sorted(others[file])
        shown = ', '.join(f'`{where}`' for where in named[:3]) + (f' and {len(named) - 3} more' if len(named) > 3 else '')
        lines.append(f'| `{file}` | {shown} |')
    target = os.path.join(GODOT, 'engine', 'content', 'asset-manifest.md')
    with open(target, 'w', encoding='utf-8', newline='\n') as output:
        output.write('\n'.join(lines) + '\n')
    print(f'{len(data)} data files, {len(layouts)} layouts and {len(others)} other files named')


if __name__ == '__main__':
    main()
