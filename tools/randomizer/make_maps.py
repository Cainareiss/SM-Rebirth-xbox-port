"""
Makes the pool of maps the Randomizer's MAP draws from (#4886), ahead of time, by Map Rando's rules (its map generator,
https://github.com/blkerby/map-gen, and its randomizer, https://github.com/blkerby/MapRandomizer): every room of Zebes
is laid on one map, a door joined only to a door of its kind it meets there, and the map is then parted into the six
areas, each drawn on its own area's map. The maps are written in this game's rooms and exits, read from the room scenes
(`godot/game/rooms`), each room named by its scene's path within that folder (`crateria/landing_site`), to
`Mods/randomizer/<version>/randomizer/maps.json`, a file of the Randomizer mod. None of Map Rando's maps is used.

As Map Rando's generator lays them:
- every room of Zebes is free, the Landing Site, Tourian and the escape's rooms with the rest; Ceres, which is no part
  of Map Rando's maps, stays as it is;
- a room takes its own cells of the map (its map cells), an elevator its shaft with them;
- a door is joined to one it meets that faces it, of its kind: across, up and down, or an elevator's, met at the end of
  its shaft; a fall through sand to the way in below it that it meets; a door that meets none leads nowhere, and the
  game walls it up;
- the rooms of this game that are parts of one room of Map Rando's move with it (the East Pants Room with the Pants
  Room, the Homing Geemer Room with the West Ocean); the Toilet crosses one other room, at a column of it Map Rando
  allows (`toilet_crossings.json`, its `toilet_crossing_x`);
- the map is no more than 72 cells across and down, and is parted into the six areas by its doors, each area grown from
  its landmark (Map Rando's default landmarks: the Ship in Crateria, Kraid in Brinstar, Ridley in Norfair, Phantoon in
  the Wrecked Ship, Draygon in Maridia, Mother Brain in Tourian), each no more than its area's map holds and of 80 to 400
  cells.

A map is kept as Map Rando's randomizer keeps one: a player holding nothing but what the settings begin with reaches a
place an item lies from the ship, and comes back to it (an initially bireachable item location); the escape's way from
Mother Brain's room to the ship is there (`escape.json`); and the game judges it by the randomizer's own logic: a player
holding everything, as the base settings judge them, reaches the end, and the randomizer's fill places the items in a
world proven finishable (the scene `res://game/tests/randomizer/map_judge.tscn`, run headless with the Godot of
`GODOT4_BIN`, on the project as last built). As in Map Rando, a room no player comes to may be on a map. A cluster is
laid at an end the player comes to where one will go there, so that few are.
A loose judgement of its own sets aside first what cannot pass: it walks the logic as the game does, the flags of the
world reached on the way, the doors' locks and the obstacles each room's ways clear with them, every requirement but a
technique, a named strat, a runway, a flag, an obstacle or "never" taken as met.

The pool only grows, since the maps already shipped stay in it: a run adds `--count` new maps after those the file
holds, never one it holds already. Its seed is by default the number of maps held, so each run makes new ones.

    python tools/randomizer/make_maps.py [--count 50] [--seed N]
"""
from __future__ import annotations

import argparse
import collections
import concurrent.futures
import json
import os
import random
import re
import subprocess
import sys
import tempfile

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
GODOT = os.path.join(ROOT, 'godot')
MOD = os.path.join(ROOT, 'Mods', 'randomizer', '1.1.0', 'randomizer')
OUT = os.path.join(MOD, 'maps.json')
DEFINITION = os.path.join(GODOT, 'game', 'game_definition.tres')
LEGACY = os.path.join(ROOT, 'tools', 'godot-rooms', 'legacy-definitions.json')
CROSSINGS = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'toilet_crossings.json')
DOOR_SCRIPT = 'res://game/rooms/doors/Door.cs'
# The folder the rooms' scenes are in, which a map names its rooms within.
ROOMS = 'res://game/rooms/'
ROOM_SCRIPT = 'res://engine/world/Room.cs'

# The six areas the map is parted into, each drawn on its own area's map, and those that stay as they are.
AREAS = ['crateria', 'brinstar', 'norfair', 'wrecked_ship', 'maridia', 'tourian']
KEPT_AREAS = {'ceres'}
# Map Rando's default landmarks: the room each area is grown from.
LANDMARKS = {
    'res://game/rooms/crateria/landing_site.tscn': 'crateria',
    'res://game/rooms/brinstar/kraid.tscn': 'brinstar',
    'res://game/rooms/norfair/ridley.tscn': 'norfair',
    'res://game/rooms/wrecked_ship/phantoon.tscn': 'wrecked_ship',
    'res://game/rooms/maridia/draygon.tscn': 'maridia',
    'res://game/rooms/tourian/mother_brain.tscn': 'tourian',
}
TOILET = 'res://game/rooms/maridia/toilet.tscn'
# Mother Brain's room's left door, where the escape begins (Map Rando's escape timer's).
ESCAPE_DOOR = ('res://game/rooms/tourian/mother_brain.tscn', 'ToTourianEscape1')
# The rooms of this game that are parts of one room of Map Rando's (map-gen's room_definitions/zebes.json), with that
# room: the East Pants Room is the Pants Room's east, and the Homing Geemer Room a part of the West Ocean's.
MERGED = {
    'res://game/rooms/maridia/east_pants.tscn': 'res://game/rooms/maridia/pants.tscn',
    'res://game/rooms/crateria/pre_bowling.tscn': 'res://game/rooms/crateria/west_ocean.tscn',
}

# Map Rando's map: 72 cells across and down (map-gen's configs/zebes.json, map_size).
GRID = 72
# How much of an area's map of 64 by 32 cells an area may fill: the HUD's little map reads two cells past an edge (Map
# Rando's area_bounding_box is 62 by 31).
COLUMNS, ROWS = 60, 30
FIRST_COLUMN, FIRST_ROW = 2, 1
# Map Rando's least and most cells of an area (min_area_size, max_area_size).
LEAST_AREA, MOST_AREA = 80, 400
# A room's pixels to a map cell.
CELL = 256
# The most candidates tried for one open door, while the map is grown.
CANDIDATES_TRIED = 60
# The fewest ends left open while the map is grown, so that it does not close before every room is laid.
FRONTIER = 2
# While the player comes to fewer open ends than this, a cluster that brings more ends is laid first.
THIN = 8
# How many times the mean of the begun areas' cells an area may hold before a room laid beside it goes elsewhere.
BALANCE = 1.5
# How much nearer the area of the room a cluster is laid beside counts than it lies.
BESIDE = 0.6
# Every so many clusters laid the map is kept, to be taken up again there, with other choices, where it cannot go on;
# and so many times in all.
KEEP_EVERY, TAKEN_UP = 10, 40
# The most clusters tried at the ends the escape comes to, for one by which it reaches the ship.
HOMING_TRIED = 40
# The most clusters tried beside the Landing Site for one by which an item is reached holding nothing.
START_TRIED = 400
# The most maps begun for each map asked for, before the run gives up.
TRIES = 3000

WAYS = {0: (1, 0), 1: (-1, 0), 2: (0, 1), 3: (0, -1)}  # Door.Way: Right, Left, Down, Up
OPPOSITE = {0: 1, 1: 0, 2: 3, 3: 2}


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


class Logic:
    """
    The randomizer's logic, judged loosely by the base settings' techniques, strats and runway: holding everything, or
    holding nothing but what the settings begin with (bare).
    """

    def __init__(self):
        with open(os.path.join(MOD, 'logic.json'), encoding='utf-8') as file:
            logic = json.load(file)
        with open(os.path.join(MOD, 'randomizer.json'), encoding='utf-8') as file:
            settings = json.load(file)
        self.techniques, self.notables, self.runway = set(settings['techniques']), set(settings['notables']), settings['runway']
        self.starting, self.energy_share = settings['starting'], settings['energy_share']
        self.start = (logic['start']['room'], str(logic['start']['node']))
        self.rooms = logic['rooms']
        self.node_of: dict[tuple[str, str], tuple[str, str]] = {}
        self.exit_of: dict[tuple[str, str], tuple[str, str]] = {}
        self.item_nodes = {(scene, str(node)) for scene, room in self.rooms.items() for node in room['items']}
        self.goal = logic['goal']
        # Every way and lock, and what a way sets and clears, holding everything and bare; a way never let through is none.
        self.ways: dict[tuple[str, str], list[tuple[tuple[str, str], object, list[str], frozenset[str]]]] = collections.defaultdict(list)
        self.bare_ways: dict[tuple[str, str], list[tuple[tuple[str, str], object, list[str], frozenset[str]]]] = collections.defaultdict(list)
        self.locks: dict[tuple[str, str], object] = {}
        self.bare_locks: dict[tuple[str, str], object] = {}
        self.yields: dict[tuple[str, str], list[str]] = {}
        for scene, room in self.rooms.items():
            for node, exit in room['doors'].items():
                self.node_of[(scene, exit)] = (scene, node)
                self.exit_of[(scene, node)] = (scene, exit)
            for link in room['links']:
                for bare, ways in ((False, self.ways), (True, self.bare_ways)):
                    requires = self.compiled(link['requires'], bare)
                    if requires is not False:
                        ways[(scene, str(link['from']))].append(
                            ((scene, str(link['to'])), requires, link.get('sets', []), frozenset(link.get('clears', []))))
            for node, lock in room.get('locks', {}).items():
                self.locks[(scene, str(node))] = self.compiled(lock, False)
                self.bare_locks[(scene, str(node))] = self.compiled(lock, True)
            for node, flags in room.get('yields', {}).items():
                self.yields[(scene, str(node))] = flags

    def holds(self, requirement, flags: set[str] | None, cleared: frozenset[str] | None = None, bare: bool = False) -> bool:
        """
        Whether a requirement holds, with <flags> held and the room's obstacles <cleared>, holding everything or bare;
        with no flags given, every flag is taken as held and every obstacle as cleared or not, as asked.
        """
        if isinstance(requirement, str):
            if requirement in ('free', 'never'):
                return requirement == 'free'
            kind, _, what = requirement.partition(':')
            if kind == 'tech':
                return what in self.techniques
            if kind == 'notable':
                return what in self.notables
            if kind == 'flag':
                return flags is None or what in flags
            if kind in ('obstacle', '!obstacle'):
                return flags is None or (what in cleared) == (kind == 'obstacle')
            if kind == 'item':
                return not bare
            return True
        if 'and' in requirement:
            return all(self.holds(each, flags, cleared, bare) for each in requirement['and'])
        if 'or' in requirement:
            return any(self.holds(each, flags, cleared, bare) for each in requirement['or'])
        if 'runway' in requirement:
            return requirement['runway'] >= self.runway
        if bare and 'capacity' in requirement:
            amount, least = requirement['capacity']
            return self.starting.get(amount, 0) >= least
        if bare and 'energy' in requirement:
            return self.starting.get('energy', 0) > requirement['energy'] * self.energy_share
        return True

    def compiled(self, requirement, bare: bool):
        """
        A requirement made ready to ask: True or False where the settings alone decide it, else a test of the flags held
        and the room's obstacles cleared.
        """
        if isinstance(requirement, str):
            kind, _, what = requirement.partition(':')
            if kind == 'flag':
                return lambda flags, cleared: what in flags
            if kind in ('obstacle', '!obstacle'):
                wanted = kind == 'obstacle'
                return lambda flags, cleared: (what in cleared) == wanted
            return self.holds(requirement, None, None, bare)
        if 'and' in requirement or 'or' in requirement:
            every = 'and' in requirement
            parts = [self.compiled(each, bare) for each in requirement['and' if every else 'or']]
            if (False if every else True) in parts:
                return not every
            tests = [part for part in parts if part is not True and part is not False]
            if not tests:
                return every
            if every:
                return lambda flags, cleared: all(test(flags, cleared) for test in tests)
            return lambda flags, cleared: any(test(flags, cleared) for test in tests)
        return self.holds(requirement, None, None, bare)

    @staticmethod
    def asks(requirement, flags: set[str], cleared: frozenset[str]) -> bool:
        return requirement if requirement is True or requirement is False else requirement(flags, cleared)

    def reached(self, leads: dict[tuple[str, str], tuple[str, str]], bare: bool = False,
                origin: tuple[str, str] | None = None) -> tuple[set[tuple[str, str]], bool]:
        """
        The nodes a player holding everything, or bare, reaches from where play begins (or from <origin>), as the game's
        traversal walks, and whether they reach what finishes the game.
        """
        ways, locks = (self.bare_ways, self.bare_locks) if bare else (self.ways, self.locks)
        # The flags held only ever let through more, so a way or lock a flag held back is tried again as flags come.
        flags: set[str] = set()
        none: frozenset[str] = frozenset()
        start = (origin or self.start, none)
        seen, todo = {start}, [start]
        held_back: list[tuple[object, tuple[tuple[str, str], frozenset[str]], list[str]]] = []
        while True:
            found: set[str] = set()
            while todo:
                at, cleared = todo.pop()
                found.update(self.yields.get(at, []))
                onward = []
                for to, requires, sets, clears in ways[at]:
                    if self.asks(requires, flags, cleared):
                        found.update(sets)
                        onward.append((to, cleared | clears))
                    else:
                        held_back.append(((requires, cleared), (to, cleared | clears), sets))
                if at in self.exit_of and (to := leads.get(self.exit_of[at])) is not None and to in self.node_of:
                    if at not in locks or self.asks(locks[at], flags, cleared):
                        onward.append((self.node_of[to], none))
                    else:
                        held_back.append(((locks[at], cleared), (self.node_of[to], none), []))
                for next_state in onward:
                    if next_state not in seen:
                        seen.add(next_state)
                        todo.append(next_state)
            found -= flags
            # Each new flag may let through what was held back, which may set more.
            while found:
                flags |= found
                found = set()
                still: list = []
                for (requires, cleared), next_state, sets in held_back:
                    if self.asks(requires, flags, cleared):
                        found.update(sets)
                        if next_state not in seen:
                            seen.add(next_state)
                            todo.append(next_state)
                    else:
                        still.append(((requires, cleared), next_state, sets))
                held_back = still
                found -= flags
            if not todo:
                return {node for node, _ in seen}, self.holds(self.goal, flags, none)

    def reaches_an_item_and_back(self, leads: dict[tuple[str, str], tuple[str, str]]) -> bool:
        """
        Whether a player holding nothing but what the settings begin with reaches a place an item lies from where play
        begins, at the ship, and comes back from it: Map Rando's initially bireachable item location.
        """
        bare, _ = self.reached(leads, bare=True)
        return any(self.start in self.reached(leads, bare=True, origin=item)[0] for item in bare & self.item_nodes)


class Escape:
    """The escape's timings (`escape.json`): whether a world's ship is reached from Mother Brain's room, as Map Rando asks."""

    def __init__(self, logic: Logic):
        with open(os.path.join(MOD, 'escape.json'), encoding='utf-8') as file:
            escape = json.load(file)
        self.start = (scene_of(escape['start']['room']), escape['start']['exit'])
        self.ship = (scene_of(escape['ship']['room']), escape['ship']['exit'])
        held = {
            'can_mid_air_morph': 'canMidAirMorph' in logic.techniques,
            'can_acid_dive': 'canSuitlessLavaDive' in logic.techniques,
            'can_kago': 'canKago' in logic.techniques,
            'can_moonfall': 'canMoonfall' in logic.techniques,
            'can_off_camera_shot': 'canOffScreenSuperShot' in logic.techniques,
            'can_reverse_gate': 'canHyperGateShot' in logic.techniques,
            'can_hero_shot': 'canHeroShot' in logic.techniques,
            'can_one_tap_shortcharge': logic.runway <= 25,
            'enemies_cleared': False,
            'can_use_power_bombs': False,
        }
        self.across: dict[tuple[str, str], set[tuple[str, str]]] = collections.defaultdict(set)
        for room in escape['rooms']:
            scene = scene_of(room['room'])
            for way in room['ways']:
                if all(held[requirement] for requirement in way['requires']):
                    self.across[(scene, way['from'])].add((scene, way['to']))

    def ends_reached(self, leads: dict[tuple[str, str], tuple[str, str]]) -> set[tuple[str, str]]:
        """Every end the escape comes to from Mother Brain's room, as the world's exits lead."""
        seen, todo = {self.start}, [self.start]
        while todo:
            at = todo.pop()
            onward = set(self.across.get(at, ()))
            if at in leads:
                onward.add(leads[at])
            for next_end in onward - seen:
                seen.add(next_end)
                todo.append(next_end)
        return seen

    def reached(self, leads: dict[tuple[str, str], tuple[str, str]]) -> bool:
        return self.ship in self.ends_reached(leads)

    def to_ship(self, leads: dict[tuple[str, str], tuple[str, str]]) -> set[tuple[str, str]]:
        """Every end the escape comes to the ship from, as the world's exits lead."""
        back: dict[tuple[str, str], set[tuple[str, str]]] = collections.defaultdict(set)
        for at, onward in self.across.items():
            for to in onward:
                back[to].add(at)
        for at, to in leads.items():
            back[to].add(at)
        seen, todo = {self.ship}, [self.ship]
        while todo:
            for before in back.get(todo.pop(), ()):
                if before not in seen:
                    seen.add(before)
                    todo.append(before)
        return seen


class World:
    """The rooms, their doors, what moves together, and what of them cannot move or be joined anew."""

    def __init__(self, rooms: dict[str, Room], logic: Logic):
        self.rooms = rooms
        self.logic = logic
        self.escape = Escape(logic)
        self.exits = {exit.ref: exit for room in rooms.values() for exit in room.exits.values()}
        for exit in self.exits.values():
            if exit.to is not None and exit.to not in self.exits:
                raise ValueError(f'{exit.written()} leads to {exit.to}, which is no exit.')
        with open(CROSSINGS, encoding='utf-8') as file:
            self.crossings: dict[str, list[int]] = json.load(file)['columns']
        self.kept = {scene for scene, room in rooms.items() if room.area in KEPT_AREAS}
        parent = {scene: scene for scene in rooms}

        def find(scene: str) -> str:
            while parent[scene] != scene:
                parent[scene] = parent[parent[scene]]
                scene = parent[scene]
            return scene

        # The rooms of this game that are parts of one room of Map Rando's move with it.
        for scene, room_of in MERGED.items():
            parent[find(scene)] = find(room_of)
        self.clusters: dict[str, list[str]] = collections.defaultdict(list)
        for scene in rooms:
            self.clusters[find(scene)].append(scene)
        self.cluster_of = {scene: find(scene) for scene in rooms}
        for scene in self.kept:
            if any(rooms[other].area not in KEPT_AREAS for other in self.clusters[self.cluster_of[scene]]):
                raise ValueError(f'The kept room {scene} moves with rooms of Zebes.')
        # Where the Toilet may cross a room: its cells between its own over one or more of the room's in a column Map
        # Rando allows, its own clear of the room. Each is the room and the Toilet's cell from the room's.
        toilet = rooms[TOILET]
        own = set(toilet.shape)
        between = [y for y in range(toilet.screens[1]) if (0, y) not in own]
        self.toilet_crossings: list[tuple[str, tuple[int, int]]] = []
        for scene, columns in self.crossings.items():
            cells = set(rooms[scene].shape)
            for column in columns:
                for dy in range(-toilet.screens[1], toilet.screens[1] + 8):
                    if any((column, dy + y) in cells for _, y in toilet.shape):
                        continue
                    if any((column, dy + y) in cells for y in between):
                        self.toilet_crossings.append((scene, (column, dy)))
        if self.cluster_of[TOILET] != TOILET or len(self.clusters[TOILET]) != 1:
            raise ValueError('The Toilet moves with another room.')
        landmark_clusters = [self.cluster_of[scene] for scene in LANDMARKS]
        if len(set(landmark_clusters)) != len(landmark_clusters):
            raise ValueError('Two landmarks move together.')

        # The ends a map joins anew: doors that lead both ways, falls through sand and the ways in they fall to. A door's
        # further blocks of its doorway follow the door: the one whose way leads back to it is the door.
        self.follows: dict[tuple[str, str], tuple[str, str]] = {}
        self.fixed: dict[tuple[str, str], tuple[str, str]] = {}
        self.ends: dict[str, list[tuple[Exit, str]]] = collections.defaultdict(list)
        for exit in sorted(self.exits.values(), key=lambda each: each.written()):
            if exit.to is None:
                continue
            target = self.exits[exit.to]
            internal = exit.room in self.kept or exit.to[0] in self.kept or self.cluster_of[exit.room] == self.cluster_of[exit.to[0]]
            if target.way_in:
                if internal:
                    self.fixed[exit.ref] = exit.to
                else:
                    self.ends[exit.room].append((exit, 'fall'))
                    self.ends[target.room].append((target, 'way in'))
                continue
            if target.to != exit.ref:
                main = next((other for other in rooms[exit.room].exits.values()
                             if other is not exit and other.to == exit.to and self.exits[other.to].to == other.ref), None)
                if main is not None:
                    self.follows[exit.ref] = main.ref
                else:
                    self.fixed[exit.ref] = exit.to
                continue
            if internal:
                self.fixed[exit.ref] = exit.to
            else:
                self.ends[exit.room].append((exit, 'door'))

        # How many of its room's other ends a player holding everything comes to from each end, within the room, the
        # flags of the world taken as held: a room is entered first by an end that opens the rest of it, as Map Rando's
        # generator joins its rooms' parts by their connections.
        self.opens: dict[tuple[str, str], int] = {}
        for scene, ends in self.ends.items():
            nodes = {logic.node_of.get(exit.ref): exit.ref for exit, _ in ends}
            for exit, _ in ends:
                start = logic.node_of.get(exit.ref)
                seen, todo = {start}, [start]
                while todo:
                    for to, requires, _, _ in logic.ways.get(todo.pop(), ()):
                        if to not in seen and requires is not False:
                            seen.add(to)
                            todo.append(to)
                self.opens[exit.ref] = sum(1 for node in nodes if node is not None and node != start and node in seen)

    def kind(self, exit: Exit, role: str) -> tuple:
        """What an end is joined to: a door to a door of its kind facing it, a fall to a way in facing it."""
        if role != 'door':
            return ('sand', exit.travel if role == 'fall' else OPPOSITE[exit.travel])
        if exit.travel in (0, 1):
            return ('across', exit.travel in (0,))
        partner = self.exits[exit.to]
        lift = exit.step == 0 or partner.step == 0
        return ('elevator' if lift else 'up and down', exit.travel == 2)

    def key(self, end: tuple[Exit, str], meeting: bool = False) -> tuple:
        """
        What an end is, by its kind and the way it faces; with <meeting>, what an end meeting it is: so that an end
        meets those whose key is its meeting key.
        """
        exit, role = end
        travel = OPPOSITE[exit.travel] if meeting else exit.travel
        if role == 'door':
            return self.kind(exit, role)[0], travel
        other = {'fall': 'way in', 'way in': 'fall'}[role] if meeting else role
        return other, travel

    def meets(self, one: tuple[Exit, str], other: tuple[Exit, str]) -> bool:
        """Whether two ends may be joined: of one kind, facing each other."""
        (a, a_role), (b, b_role) = one, other
        if a.travel != OPPOSITE[b.travel] or {a_role, b_role} not in ({'door'}, {'fall', 'way in'}):
            return False
        return a_role != 'door' or self.kind(a, a_role)[0] == self.kind(b, b_role)[0]

    def own_cells(self, scene: str) -> list[tuple[int, int]]:
        return self.rooms[scene].shape

    def end_cell(self, exit: Exit, role: str) -> tuple[int, int]:
        """The cell of the room an end is in, as Map Rando's room maps place it: an elevator's at the end of its shaft."""
        if role == 'door' and self.kind(exit, role)[0] == 'elevator':
            column = [y for x, y in self.rooms[exit.room].shape if x == exit.cell[0]]
            return exit.cell[0], (max(column) if exit.travel == 2 else min(column))
        return exit.cell


class Layout:
    """One map being made: where each room lies on the one map, which ends are joined, and the areas."""

    def __init__(self, world: World, rng: random.Random):
        self.world, self.rng = world, rng
        self.place: dict[str, tuple[int, int]] = {}  # room -> the map's cell of its MapCell
        self.occupied: dict[tuple[int, int], str] = {}
        self.reserved: set[tuple[int, int]] = set()  # the Toilet's cells between its own, crossed or left empty
        self.joined: dict[tuple[str, str], tuple[str, str]] = {}
        self.area: dict[str, str] = {}
        self.sizes: dict[str, int] = {}
        self.sums: dict[str, tuple[int, int]] = {}
        self.boxes: dict[str, tuple[int, int, int, int]] = {}
        # The room the Toilet crosses, and the Toilet's cell from that room's: it is laid with that room.
        self.toilet: tuple[str, tuple[int, int]] = rng.choice(world.toilet_crossings)

    def cells_of(self, scene: str, moved: tuple[int, int]) -> list[tuple[int, int]]:
        room = self.world.rooms[scene]
        return [(room.cell[0] + moved[0] + x, room.cell[1] + moved[1] + y) for x, y in room.shape]

    def toilet_moved(self, members: list[str], moved: tuple[int, int]) -> tuple[int, int] | None:
        """How far the Toilet is moved, laid with the cluster <members> moved so far, if it crosses a room of it."""
        crossed, (dx, dy) = self.toilet
        if crossed not in members:
            return None
        room, toilet = self.world.rooms[crossed], self.world.rooms[TOILET]
        return room.cell[0] + moved[0] + dx - toilet.cell[0], room.cell[1] + moved[1] + dy - toilet.cell[1]

    def gaps_of(self, moved: tuple[int, int]) -> list[tuple[int, int]]:
        """The Toilet's cells of its column between its own, which it crosses another room through."""
        room = self.world.rooms[TOILET]
        own = set(room.shape)
        return [(room.cell[0] + moved[0], room.cell[1] + moved[1] + y) for y in range(room.screens[1]) if (0, y) not in own]

    def moved_of(self, scene: str) -> tuple[int, int]:
        room = self.world.rooms[scene]
        return self.place[scene][0] - room.cell[0], self.place[scene][1] - room.cell[1]

    def at(self, exit: Exit, role: str) -> tuple[int, int]:
        x, y = self.place[exit.room]
        cell = self.world.end_cell(exit, role)
        return x + cell[0], y + cell[1]

    def outward(self, exit: Exit, role: str) -> tuple[int, int]:
        x, y = self.at(exit, role)
        dx, dy = WAYS[exit.travel]
        return x + dx, y + dy

    def open_ends(self, reached_only: bool) -> list[tuple[Exit, str]]:
        """
        The ends of the rooms laid that are joined to none, with nothing beyond them; with <reached_only>, those alone a
        player holding everything reaches in the map as it is laid so far, where a cluster is laid first, so that the
        player comes to it.
        """
        ends = [end for scene in self.place for end in self.world.ends[scene]
                if end[0].ref not in self.joined and self.outward(*end) not in self.occupied and self.outward(*end) not in self.reserved]
        if not reached_only:
            return ends
        reached, _ = self.world.logic.reached(self.leads())
        node_of = self.world.logic.node_of
        return [end for end in ends if node_of.get(end[0].ref) in reached]

    def fits(self, cluster: list[str], moved: tuple[int, int]) -> bool:
        cells = [cell for scene in cluster for cell in self.cells_of(scene, moved)]
        toilet = self.toilet_moved(cluster, moved)
        if toilet is not None:
            # The Toilet comes with the room it crosses: its own cells free, and its cells between them the crossed
            # room's or free, so that it crosses that room alone.
            crossed = set(self.cells_of(self.toilet[0], moved))
            gaps = self.gaps_of(toilet)
            if any(cell in self.occupied or cell in self.reserved for cell in gaps):
                return False
            if any(cell in gaps and cell not in crossed for cell in cells):
                return False
            cells = cells + self.cells_of(TOILET, toilet)
        if any(cell in self.occupied or cell in self.reserved for cell in cells):
            return False
        every = list(self.occupied) + cells
        xs, ys = [c[0] for c in every], [c[1] for c in every]
        return max(xs) - min(xs) < GRID and max(ys) - min(ys) < GRID

    def put(self, cluster: list[str], moved: tuple[int, int], area: str) -> None:
        toilet = self.toilet_moved(cluster, moved)
        laid = [(scene, moved) for scene in cluster] + ([(TOILET, toilet)] if toilet is not None else [])
        for scene, by in laid:
            room = self.world.rooms[scene]
            self.place[scene] = (room.cell[0] + by[0], room.cell[1] + by[1])
            self.area[scene] = area
            for cell in self.cells_of(scene, by):
                self.occupied[cell] = scene
                self.sizes[area] = self.sizes.get(area, 0) + 1
                total = self.sums.get(area, (0, 0))
                self.sums[area] = (total[0] + cell[0], total[1] + cell[1])
                old = self.boxes.get(area, (cell[0], cell[1], cell[0], cell[1]))
                self.boxes[area] = (min(old[0], cell[0]), min(old[1], cell[1]), max(old[2], cell[0]), max(old[3], cell[1]))
        if toilet is not None:
            self.reserved |= {cell for cell in self.gaps_of(toilet) if cell not in self.occupied}
        # Every end of the cluster that meets one facing it, of its kind, is joined to it.
        for scene, _ in laid:
            for end in self.world.ends[scene]:
                if end[0].ref in self.joined:
                    continue
                beyond = self.outward(*end)
                other_room = self.occupied.get(beyond)
                if other_room is None:
                    continue
                for other in self.world.ends[other_room]:
                    if (other[0].ref not in self.joined and self.world.meets(end, other)
                            and self.at(*other) == beyond and self.outward(*other) == self.at(*end)):
                        self.joined[end[0].ref], self.joined[other[0].ref] = other[0].ref, end[0].ref
                        break

    def grow(self) -> bool:
        """
        Lays every cluster of Zebes on the map, each joined by an end to one already laid, at random: but a cluster with
        an end of a rare kind (sand, an elevator), the Toilet or a landmark first, whenever it can be laid, so that it
        is laid while an end it meets is open. Each cluster is given an area as it is laid, as Map Rando's generator gives
        one (`area_for`).
        """
        world, rng = self.world, self.rng
        clusters = [members for members in world.clusters.values() if not set(members) & world.kept and TOILET not in members]
        rng.shuffle(clusters)
        first = next(members for members in clusters if 'res://game/rooms/crateria/landing_site.tscn' in members)
        clusters.remove(first)
        self.put(first, (0, 0), LANDMARKS['res://game/rooms/crateria/landing_site.tscn'])
        if not self.lay_start(clusters):
            return False
        kept: list[tuple] = []
        taken_up = 0
        while clusters:
            if len(clusters) % KEEP_EVERY == 0 and (not kept or kept[-1][0] != len(clusters)):
                kept.append((len(clusters), self.state(clusters)))
            every = self.open_ends(reached_only=False)
            # The open ends a cluster still to be laid could meet, and so the ends that keep the map open.
            wanted = {key for members in clusters for scene in members for key in map(world.key, world.ends[scene])}
            usable = sum(1 for end in every if world.key(end, meeting=True) in wanted)
            # Mother Brain's room is come to by its right door, as the player comes to her; until her escape reaches the
            # ship, a cluster is laid first at an open end her escape comes to that makes it reach the ship, her room's
            # left door first, as Map Rando's maps give the escape its way, while the rest of the map grows first at the
            # ends the escape comes to the ship from, so that the two meet.
            homeward: set[tuple[str, str]] = set()
            placed = False
            if ESCAPE_DOOR[0] in self.place and not world.escape.reached(self.leads()):
                homeward = world.escape.to_ship(self.leads())
                came = world.escape.ends_reached(self.leads())
                escaping = sorted((end for end in every if end[0].ref in came), key=lambda end: end[0].ref != ESCAPE_DOOR)
                placed = self.lay_one(clusters, escaping, usable, wanted, homeward, homing=True)
            elif ESCAPE_DOOR[0] not in self.place:
                homeward = world.escape.to_ship(self.leads())
            placed = placed or bool(self.lay_one(clusters, self.open_ends(reached_only=True), usable, wanted, homeward)
                                    or self.lay_one(clusters, every, usable, wanted, homeward))
            if not placed:
                # Taken up again where it was last kept, a kept place given up once it has failed twice.
                if taken_up >= TAKEN_UP or not kept:
                    return False
                taken_up += 1
                if taken_up % 2 == 0 and len(kept) > 1:
                    kept.pop()
                clusters = self.restore(kept[-1][1])
        return True

    def lay_start(self, clusters: list[list[str]]) -> bool:
        """
        Lays a cluster beside the Landing Site by which a player holding nothing but what the settings begin with reaches
        a place an item lies from the ship and comes back, as Map Rando's generator is made to give its maps one (its
        reward for an initial item); whether one is laid.
        """
        world, rng = self.world, self.rng
        # A cluster with an end beyond the one it is joined by, so that the Landing Site is not shut in behind it.
        options = [(end, members, other) for end in self.open_ends(reached_only=False)
                   for members in clusters if sum(len(world.ends[scene]) for scene in members) > 1
                   for scene in members for other in world.ends[scene] if world.meets(end, other)]
        rng.shuffle(options)
        for end, members, other in options[:START_TRIED]:
            beyond = self.outward(*end)
            room = world.rooms[other[0].room]
            cell = world.end_cell(*other)
            moved = (beyond[0] - room.cell[0] - cell[0], beyond[1] - room.cell[1] - cell[1])
            if not self.fits(members, moved) or (area := self.area_for(members, moved, end[0].room)) is None:
                continue
            before = self.state(clusters)
            self.put(members, moved, area)
            if world.logic.reaches_an_item_and_back(self.leads()):
                clusters.remove(members)
                return True
            self.restore(before)
        return False

    def state(self, clusters: list[list[str]]) -> tuple:
        return (dict(self.place), dict(self.occupied), set(self.reserved), dict(self.joined), dict(self.area),
                dict(self.sizes), dict(self.sums), dict(self.boxes), [list(members) for members in clusters])

    def restore(self, state: tuple) -> list[list[str]]:
        place, occupied, reserved, joined, area, sizes, sums, boxes, clusters = state
        self.place, self.occupied, self.reserved, self.joined = dict(place), dict(occupied), set(reserved), dict(joined)
        self.area, self.sizes, self.sums, self.boxes = dict(area), dict(sizes), dict(sums), dict(boxes)
        return [list(members) for members in clusters]

    def lay_one(self, clusters: list[list[str]], ends: list[tuple[Exit, str]], usable: int, wanted: set,
                homeward: set[tuple[str, str]], homing: bool = False) -> bool:
        """
        Lays one of <clusters> at one of the open <ends>, the rare first, keeping the map open, at an end the escape comes
        to the ship from (<homeward>) first; with <homing>, only one by which the escape then reaches the ship, of the
        first tried. Whether one is laid.
        """
        world, rng = self.world, self.rng
        tried = 0
        usable_here = sum(1 for end in ends if world.key(end, meeting=True) in wanted)
        options_of = []
        for members in clusters:
            # A cluster laid takes one open end and brings its own others: the map is kept open enough for the rest.
            brings = sum(1 for scene in members for end in world.ends[scene] if world.key(end) in wanted) - 1
            if usable - 1 + brings < min(FRONTIER, len(clusters) - 1):
                continue
            options = [(end, other) for scene in members for other in world.ends[scene] for end in ends if world.meets(end, other)]
            if options:
                # While the player comes to few open ends, a cluster that brings more is laid first.
                options_of.append((0 if self.rare(members) else 1, -brings if usable_here < THIN else 0, rng.random(), members, options))
        options_of.sort(key=lambda each: each[:3])
        for _, _, _, members, options in options_of:
            # Mother Brain's room by the door the player comes to her by; at an end the escape comes home from first; then
            # entered by an end that opens the most of it.
            rng.shuffle(options)
            if ESCAPE_DOOR[0] in members:
                options = [option for option in options if option[1][0].ref != ESCAPE_DOOR]
            options.sort(key=lambda option: (option[0][0].ref not in homeward, -world.opens[option[1][0].ref]))
            for end, other in options[:CANDIDATES_TRIED]:
                beyond = self.outward(*end)
                room = world.rooms[other[0].room]
                cell = world.end_cell(*other)
                # The cluster is moved so that its end's cell lies beyond the open end's.
                moved = (beyond[0] - room.cell[0] - cell[0], beyond[1] - room.cell[1] - cell[1])
                if not self.fits(members, moved):
                    continue
                area = self.area_for(members, moved, end[0].room)
                if area is None:
                    continue
                if homing:
                    tried += 1
                    if tried > HOMING_TRIED:
                        return False
                    before = self.state(clusters)
                    self.put(members, moved, area)
                    if world.escape.reached(self.leads()):
                        clusters.remove(members)
                        return True
                    self.restore(before)
                    continue
                self.put(members, moved, area)
                clusters.remove(members)
                return True
        return False

    def rare(self, members: list[str]) -> bool:
        """Whether a cluster has an end of a rare kind, sand or an elevator's, brings the Toilet, or is a landmark."""
        return self.toilet[0] in members or any(scene in LANDMARKS for scene in members) or any(
            role != 'door' or self.world.kind(exit, role)[0] == 'elevator' for scene in members for exit, role in self.world.ends[scene])

    def area_for(self, members: list[str], moved: tuple[int, int], beside: str) -> str | None:
        """
        The area a cluster laid so is given: a landmark's own; else the area of the room it is laid beside, or failing
        that another already begun, the emptiest first; each held to its area's map and to Map Rando's most cells. An
        area is begun by its landmark alone. None when no area has room for it.
        """
        cells = [cell for scene in members for cell in self.cells_of(scene, moved)]
        toilet = self.toilet_moved(members, moved)
        if toilet is not None:
            cells += self.cells_of(TOILET, toilet)
        landmarks = [LANDMARKS[scene] for scene in members if scene in LANDMARKS]
        if landmarks:
            choices = landmarks
        else:
            # The begun area whose cells lie nearest it, the area beside it nearer by a share, so that each area lies
            # together, as Map Rando's generator holds each near its place; but none far the largest begun while another
            # has room, so that the areas grow as one another.
            x = sum(c[0] for c in cells) / len(cells)
            y = sum(c[1] for c in cells) / len(cells)
            mean = sum(self.sizes.values()) / len(self.sizes)

            def distance(area: str) -> float:
                cx, cy = self.sums[area][0] / self.sizes[area], self.sums[area][1] / self.sizes[area]
                near = ((x - cx) ** 2 + (y - cy) ** 2) ** 0.5 * (BESIDE if area == self.area[beside] else 1)
                return near + (1000 if self.sizes[area] > BALANCE * mean else 0)

            choices = sorted(self.boxes, key=lambda area: (distance(area), self.rng.random()))
        xs, ys = [c[0] for c in cells], [c[1] for c in cells]
        for area in choices:
            box = (min(xs), min(ys), max(xs), max(ys))
            if area in self.boxes:
                old = self.boxes[area]
                box = (min(box[0], old[0]), min(box[1], old[1]), max(box[2], old[2]), max(box[3], old[3]))
            if box[2] - box[0] < COLUMNS and box[3] - box[1] < ROWS and self.sizes.get(area, 0) + len(cells) <= MOST_AREA:
                return area
        return None

    def areas_large_enough(self) -> bool:
        """Whether every area is begun and holds Map Rando's fewest cells."""
        return all(self.sizes.get(area, 0) >= LEAST_AREA for area in AREAS)

    def occupied_cells(self, scene: str) -> list[tuple[int, int]]:
        return self.cells_of(scene, self.moved_of(scene))

    def leads(self) -> dict[tuple[str, str], tuple[str, str]]:
        world = self.world
        leads = dict(world.fixed)
        leads.update(self.joined)
        for ref, main in world.follows.items():
            if main in leads:
                leads[ref] = leads[main]
        return leads

    def written(self) -> dict:
        world = self.world
        places = {}
        for area in AREAS:
            scenes = [scene for scene, where in self.area.items() if where == area]
            cells = [cell for scene in scenes for cell in self.occupied_cells(scene)]
            xs, ys = [c[0] for c in cells], [c[1] for c in cells]
            shift = (FIRST_COLUMN + (COLUMNS - (max(xs) - min(xs) + 1)) // 2 - min(xs),
                     FIRST_ROW + (ROWS - (max(ys) - min(ys) + 1)) // 2 - min(ys))
            for scene in scenes:
                at = self.place[scene]
                places[short(scene)] = f'{area}|{at[0] + shift[0]}|{at[1] + shift[1]}'
        for scene in world.kept:
            room = world.rooms[scene]
            places[short(scene)] = f'{room.area}|{room.cell[0]}|{room.cell[1]}'
        leads = {f'{short(ref[0])}|{ref[1]}': f'{short(to[0])}|{to[1]}' for ref, to in self.leads().items()}
        return {'places': dict(sorted(places.items())), 'leads': dict(sorted(leads.items()))}


def short(scene: str) -> str:
    """A room's name in a map: its scene's path within the rooms' folder, without its ending (`PoolMap.SceneOf`)."""
    if not scene.startswith(ROOMS) or not scene.endswith('.tscn'):
        raise ValueError(f'{scene} is no room of the rooms\' folder.')
    return scene[len(ROOMS):-len('.tscn')]


def scene_of(room: str) -> str:
    """The scene of the room a map names so (`PoolMap.SceneOf`)."""
    return f'{ROOMS}{room}.tscn'


def judge(candidates: list[dict]) -> list[int]:
    """The numbers of the candidate maps the game's judge passes."""
    godot = os.environ.get('GODOT4_BIN')
    if not godot:
        raise SystemExit('GODOT4_BIN names no Godot to judge the maps with.')
    with tempfile.TemporaryDirectory() as folder:
        given, verdict = os.path.join(folder, 'candidates.json'), os.path.join(folder, 'verdict.json')
        with open(given, 'w', encoding='utf-8') as file:
            json.dump({'maps': candidates}, file)
        run = subprocess.run([godot, '--headless', '--path', GODOT, 'res://game/tests/randomizer/map_judge.tscn', '--', given, verdict],
                             capture_output=True, text=True, encoding='utf-8', errors='replace')
        if run.returncode != 0 or not os.path.exists(verdict):
            raise SystemExit(f'The map judge failed ({run.returncode}):\n{run.stdout}\n{run.stderr}')
        with open(verdict, encoding='utf-8') as file:
            return json.load(file)


# Each worker's world, made once as the worker begins.
_worker: tuple[Logic, Escape, World] | None = None


def begin_worker() -> None:
    global _worker
    logic = Logic()
    world = World(read_world(), logic)
    _worker = (logic, world.escape, world)


def attempt(seed: float) -> tuple[str, dict | None]:
    """One map begun from <seed>: what it failed by, or 'made' and the map written."""
    logic, escape, world = _worker
    layout = Layout(world, random.Random(seed))
    if not layout.grow():
        return 'grow', None
    if not layout.areas_large_enough():
        return 'areas', None
    leads = layout.leads()
    if not logic.reached(leads)[1]:
        return 'unfinishable', None
    if not logic.reaches_an_item_and_back(leads):
        return 'item from the ship', None
    if not escape.reached(leads):
        return 'escape', None
    return 'made', layout.written()


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.split('\n\n')[0])
    parser.add_argument('--count', type=int, default=50, help='how many maps to add to the pool')
    parser.add_argument('--seed', type=int, default=None, help='by default, the number of maps the pool holds')
    parser.add_argument('--workers', type=int, default=max(1, (os.cpu_count() or 2) - 4), help='processes that make maps at once')
    arguments = parser.parse_args()
    # The pool only grows: the maps it holds stay as they are, in their order, and the new ones follow them.
    pool = []
    if os.path.exists(OUT):
        with open(OUT, encoding='utf-8') as file:
            pool = json.load(file)['maps']
    seen = {json.dumps(held, sort_keys=True) for held in pool}
    seed = len(pool) if arguments.seed is None else arguments.seed
    logic = Logic()
    world = World(read_world(), logic)
    print(f'{len(world.rooms)} rooms in {len(world.clusters)} clusters, '
          f'{sum(len(ends) for ends in world.ends.values())} ends joined anew, {len(world.fixed)} kept, {len(world.follows)} following their door; '
          f'{len(pool)} maps held, seed {seed}, {arguments.workers} workers', flush=True)
    rng = random.Random(seed)
    maps = []
    tries = 0
    failed = collections.Counter()
    with concurrent.futures.ProcessPoolExecutor(arguments.workers, initializer=begin_worker) as workers:
        while len(maps) < arguments.count:
            candidates = []
            while len(candidates) < 2 * (arguments.count - len(maps)):
                if tries >= arguments.count * TRIES:
                    raise SystemExit(f'Only {len(maps)} maps could be made in {tries} tries ({dict(failed)}); the pool is left as it was.')
                # Each map's seed is drawn in order, so that the maps made do not hang on which worker makes them.
                seeds = [rng.random() for _ in range(arguments.workers * 4)]
                tries += len(seeds)
                for outcome, written in workers.map(attempt, seeds):
                    failed[outcome] += 1
                    if written is None:
                        continue
                    key = json.dumps(written, sort_keys=True)
                    if key not in seen:
                        seen.add(key)
                        candidates.append(written)
                print(f'{tries} tries: {dict(failed)}; {len(candidates)} candidates', flush=True)
            passed = judge(candidates)
            print(f'{len(passed)} of {len(candidates)} candidates pass the game\'s judgement', flush=True)
            maps.extend(candidates[at] for at in passed[:arguments.count - len(maps)])
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with open(OUT, 'w', encoding='utf-8', newline='\n') as file:
        json.dump({'maps': pool + maps}, file, separators=(',', ':'))
        file.write('\n')
    print(f'{len(maps)} maps added in {tries} tries to the {len(pool)} held: {len(pool) + len(maps)} in '
          f'{os.path.relpath(OUT, ROOT)} ({os.path.getsize(OUT) // 1024} KiB)')
    return 0


if __name__ == '__main__':
    sys.exit(main())
