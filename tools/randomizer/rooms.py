"""
The rooms of the game as their scenes write them, read from the scenes' text, for the randomizer's Python tools
(convert_escape.py): their doors, where each leads and how it is passed, their cells on their areas' maps; and the names
the maps of the Randomizer's pool give them. The pool itself is made by the map maker (tools/map-maker), in C#.
"""
from __future__ import annotations

import json
import os
import re

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
GODOT = os.path.join(ROOT, 'godot')
VERSIONS = os.path.join(ROOT, 'Mods', 'randomizer')
# The newest version of the Randomizer mod, whose files the tools write.
MOD = os.path.join(VERSIONS, max(os.listdir(VERSIONS), key=lambda version: tuple(int(part) for part in version.split('.'))), 'randomizer')
DEFINITION = os.path.join(GODOT, 'game', 'game_definition.tres')
LEGACY = os.path.join(ROOT, 'tools', 'godot-rooms', 'legacy-definitions.json')
DOOR_SCRIPT = 'res://game/rooms/doors/Door.cs'
# The folder the rooms' scenes are in, which a map names its rooms within.
ROOMS = 'res://game/rooms/'
ROOM_SCRIPT = 'res://engine/world/Room.cs'
# A room's pixels to a map cell.
CELL = 256


class Exit:
    def __init__(self, room: str, name: str, fields: dict[str, str]):
        self.room, self.name = room, name
        self.x, self.y = vector(fields.get('position', 'Vector2(0, 0)'))
        self.w, self.h = vector(fields.get('Size', 'Vector2i(16, 64)'))
        to_room = unquote(fields.get('LeadsToRoom', '""'))
        self.to = (to_room, unquote(fields['LeadsToExit'])) if to_room else None
        self.travel = int(fields.get('Travel', '0'))
        self.step = float(fields.get('SamusStep', '0'))
        self.way_in = self.w == 0 and self.h == 0
        self.cell = (int(self.x) // CELL, int(self.y) // CELL)

    @property
    def ref(self) -> tuple[str, str]:
        return self.room, self.name

    def written(self) -> str:
        return f'{self.room}|{self.name}'


class Room:
    def __init__(self, scene: str, name: str, area: str, cell: tuple[int, int], shape: list[tuple[int, int]], screens: tuple[int, int]):
        self.scene, self.name, self.area, self.cell, self.shape, self.screens = scene, name, area, cell, shape, screens
        self.exits: dict[str, Exit] = {}

    def rect(self) -> set[tuple[int, int]]:
        return {(self.cell[0] + x, self.cell[1] + y) for x in range(self.screens[0]) for y in range(self.screens[1])}


def vector(text: str) -> tuple[float, float]:
    numbers = re.findall(r'-?\d+(?:\.\d+)?', text)
    return float(numbers[-2]), float(numbers[-1])


def unquote(text: str) -> str:
    return text.strip().strip('"')


def read_world() -> dict[str, Room]:
    with open(DEFINITION, encoding='utf-8') as file:
        definition = file.read()
    scenes = re.findall(r'"(res://game/rooms/[^"]+\.tscn)"', re.search(r'^Rooms = PackedStringArray\((.*)\)$', definition, re.M).group(1))
    with open(LEGACY, encoding='utf-8') as file:
        legacy = json.load(file)['rooms']
    rooms: dict[str, Room] = {}
    for scene in scenes:
        with open(os.path.join(GODOT, scene[len('res://'):]), encoding='utf-8') as file:
            text = file.read().replace('\r\n', '\n')
        scripts = dict((ident, path) for path, ident in re.findall(r'\[ext_resource type="Script" path="([^"]+)" id="([^"]+)"\]', text))
        room = None
        for section in re.split(r'\n(?=\[)', text):
            head = re.match(r'\[node name="([^"]+)"[^\]]*?\]', section)
            if not head:
                continue
            fields = dict(re.findall(r'^(\w+) = (.*)$', section, re.M))
            script = re.match(r'ExtResource\("([^"]+)"\)', fields.get('script', ''))
            path = scripts.get(script.group(1)) if script else None
            if 'parent=' not in section.split('\n', 1)[0]:
                if path != ROOM_SCRIPT:
                    raise ValueError(f'{scene} is no room.')
                name = head.group(1)
                shape = [tuple(int(n) for n in pair) for pair in re.findall(r'Vector2i\((-?\d+), (-?\d+)\)', fields.get('MapCells', ''))]
                screens = tuple(legacy[name]['screens']['$tuple'])
                room = Room(scene, name, unquote(fields.get('Area', '""')), tuple(int(n) for n in vector(fields['MapCell'])), shape, screens)
            elif path == DOOR_SCRIPT and 'parent="."' in section.split('\n', 1)[0]:
                room.exits[head.group(1)] = Exit(scene, head.group(1), fields)
        rooms[scene] = room
    return rooms


def short(scene: str) -> str:
    """A room's name in a map: its scene's path within the rooms' folder, without its ending (`PoolMap.NameOf`)."""
    if not scene.startswith(ROOMS) or not scene.endswith('.tscn'):
        raise ValueError(f'{scene} is no room of the rooms\' folder.')
    return scene[len(ROOMS):-len('.tscn')]


def scene_of(room: str) -> str:
    """The scene of the room a map names so (`PoolMap.SceneOf`)."""
    return f'{ROOMS}{room}.tscn'
