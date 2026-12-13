"""
Makes the pool of maps the Randomizer's MAP draws from (#4886), ahead of time, as Map Rando makes its own: each map puts
every room of Zebes on the map of an area, any area, so that no two overlap, joins the doors that meet, links the
areas' maps by doors between them, and leaves the rest of the doors leading nowhere, for the game to wall up. The maps
are written in this game's rooms and exits, read from the room scenes (`godot/game/rooms`), to
`Mods/randomizer/<version>/randomizer/maps.json`, a file of the Randomizer mod. None of Map Rando's maps is used.

Rooms that cannot be parted move together, as they lie on their own map (a cluster):
- rooms whose rectangles on their area's map overlap, as a room drawn over another (the Toilet, the east of the Pants
  Room) or a room nested in another's corner;
- rooms joined by a fall through sand, which lands at its way in below;
- rooms joined by a door the logic lets Samus through one way alone, or neither, as the settings judge it holding
  everything (a fall into sand, the Toilet): such a door stays joined as authored;
- the escape's way from Tourian to the ship (the Landing Site, the Parlor and the Climb), which its time is set for;
- the start: what a player holding nothing but what the settings begin with reaches in the authored world (down the
  Pit's elevator to the Morph Ball), whose doors stay joined as authored, so that a fill of the items begins on every
  map as it does in the authored world; of its rooms, those of one area move together.
Ceres and Tourian stay as they are, on their own maps, and so does every door into them; so does a door that leads to
another that does not lead back.

A map is kept only once the game judges it by the randomizer's own logic: a player holding everything, as the base
settings judge them, reaches every room, every place an item lies that they reach in the authored world, and the end
(the scene `res://game/tests/randomizer/map_judge.tscn`, run headless with the Godot of `GODOT4_BIN`, on the project as
last built). A loose judgement of its own sets aside first what cannot pass: it walks the logic as the game does, the
flags of the world reached on the way, the doors' locks and the obstacles each room's ways clear with them, every
requirement but a technique, a named strat, a runway, a flag, an obstacle or "never" taken as met.

The pool only grows, since the maps already shipped stay in it: a run adds `--count` new maps after those the file
holds, never one it holds already. Its seed is by default the number of maps held, so each run makes new ones.

    python tools/randomizer/make_maps.py [--count 50] [--seed N]
"""
from __future__ import annotations

import argparse
import collections
import json
import os
import random
import re
import subprocess
import sys
import tempfile

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
GODOT = os.path.join(ROOT, 'godot')
MOD = os.path.join(ROOT, 'Mods', 'randomizer', '1.0.0', 'randomizer')
OUT = os.path.join(MOD, 'maps.json')
DEFINITION = os.path.join(GODOT, 'game', 'game_definition.tres')
LEGACY = os.path.join(ROOT, 'tools', 'godot-rooms', 'legacy-definitions.json')
DOOR_SCRIPT = 'res://game/rooms/doors/Door.cs'
ROOM_SCRIPT = 'res://engine/world/Room.cs'

# The areas whose maps the rooms of Zebes are laid on, and those that stay as they are.
FREE_MAPS = ['crateria', 'brinstar', 'norfair', 'wrecked_ship', 'maridia']
KEPT_AREAS = {'ceres', 'tourian'}
# The rooms of the escape's way to the ship, which move together.
ESCAPE = ['res://game/rooms/crateria/landing_site.tscn', 'res://game/rooms/crateria/parlor.tscn', 'res://game/rooms/crateria/climb.tscn']

# How much of an area's map of 64 by 32 cells a map may fill: the HUD's little map reads two cells past an edge.
COLUMNS, ROWS = 60, 30
FIRST_COLUMN, FIRST_ROW = 2, 1
# A room's pixels to a map cell.
CELL = 256
# The doors between areas' maps a map gives beyond those that join them all.
EXTRA_LINKS = 10
# The most times one map is begun again while its rooms will not all go on.
TRIES = 200
# The most joins tried, while a room is not reached, for one that reaches more.
REPAIRS_TRIED = 40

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

    def within(self, start: tuple[str, str]) -> set[tuple[str, str]]:
        seen, todo = {start}, [start]
        while todo:
            for to, _, _, _ in self.ways[todo.pop()]:
                if to not in seen:
                    seen.add(to)
                    todo.append(to)
        return seen

    def both_ways(self, exit: tuple[str, str]) -> bool:
        """Whether a door can be come in by and gone out by: another node of its room is reached from it, and it from one."""
        if exit not in self.node_of:
            return False
        scene, node = self.node_of[exit]
        others = [(scene, other) for other in self.rooms[scene]['doors'] if other != node]
        if not others:
            return True
        return bool(self.within((scene, node)) - {(scene, node)}) and any((scene, node) in self.within(other) for other in others)

    def reached(self, leads: dict[tuple[str, str], tuple[str, str]], bare: bool = False) -> tuple[set[tuple[str, str]], bool]:
        """
        The nodes a player holding everything, or bare, reaches from where play begins, as the game's traversal walks,
        and whether they reach what finishes the game.
        """
        ways, locks = (self.bare_ways, self.bare_locks) if bare else (self.ways, self.locks)
        # The flags held only ever let through more, so a way or lock a flag held back is tried again as flags come.
        flags: set[str] = set()
        none: frozenset[str] = frozenset()
        start = (self.start, none)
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

    def reaches_every_room(self, leads: dict[tuple[str, str], tuple[str, str]]) -> bool:
        nodes, finishes = self.reached(leads)
        return finishes and {scene for scene, _ in nodes} == set(self.rooms)


class World:
    """The rooms, their doors, and what of them cannot move or be joined anew."""

    def __init__(self, rooms: dict[str, Room], logic: Logic):
        self.rooms = rooms
        self.logic = logic
        self.exits = {exit.ref: exit for room in rooms.values() for exit in room.exits.values()}
        for exit in self.exits.values():
            if exit.to is not None and exit.to not in self.exits:
                raise ValueError(f'{exit.written()} leads to {exit.to}, which is no exit.')
        parent = {scene: scene for scene in rooms}

        def find(scene: str) -> str:
            while parent[scene] != scene:
                parent[scene] = parent[parent[scene]]
                scene = parent[scene]
            return scene

        def union(one: str, other: str) -> None:
            parent[find(one)] = find(other)

        by_area = collections.defaultdict(list)
        for room in rooms.values():
            by_area[room.area].append(room)
        for area, members in by_area.items():
            for i, one in enumerate(members):
                for other in members[i + 1:]:
                    if one.rect() & other.rect():
                        union(one.scene, other.scene)
        for exit in self.exits.values():
            if exit.to is not None and (self.exits[exit.to].way_in or not logic.both_ways(exit.ref) or not logic.both_ways(exit.to)):
                union(exit.room, exit.to[0])
        # The start, as a player holding nothing reaches it in the authored world, keeps its doors as authored.
        authored = {exit.ref: exit.to for exit in self.exits.values() if exit.to is not None}
        bare, _ = logic.reached(authored, bare=True)
        self.start_doors = {exit.ref for exit in self.exits.values() if exit.to is not None
                            and logic.node_of.get(exit.ref) in bare and logic.node_of.get(exit.to) in bare}
        for ref in self.start_doors:
            if rooms[ref[0]].area == rooms[self.exits[ref].to[0]].area:
                union(ref[0], self.exits[ref].to[0])
        for scene in ESCAPE[1:]:
            union(ESCAPE[0], scene)
        kept = [scene for scene, room in rooms.items() if room.area in KEPT_AREAS]
        self.clusters: dict[str, list[str]] = collections.defaultdict(list)
        for scene in rooms:
            self.clusters[find(scene)].append(scene)
        self.cluster_of = {scene: find(scene) for scene in rooms}
        self.kept = set(kept)
        for scene in kept:
            if any(self.rooms[other].area not in KEPT_AREAS for other in self.clusters[self.cluster_of[scene]]):
                raise ValueError(f'The kept room {scene} moves with rooms of Zebes.')

        # A door's further blocks of its doorway follow the door: the one whose way leads back to it is the door.
        self.follows: dict[tuple[str, str], tuple[str, str]] = {}
        self.free: list[Exit] = []
        self.fixed: dict[tuple[str, str], tuple[str, str]] = {}
        for exit in sorted(self.exits.values(), key=lambda each: each.written()):
            if exit.to is None:
                continue
            back = self.exits[exit.to].to
            if back != exit.ref:
                main = next((other for other in rooms[exit.room].exits.values()
                             if other is not exit and other.to == exit.to and self.exits[other.to].to == other.ref), None)
                if main is not None:
                    self.follows[exit.ref] = main.ref
                else:
                    self.fixed[exit.ref] = exit.to
                continue
            if (exit.room in self.kept or exit.to[0] in self.kept or exit.ref in self.start_doors
                    or self.cluster_of[exit.room] == self.cluster_of[exit.to[0]]):
                self.fixed[exit.ref] = exit.to
            else:
                self.free.append(exit)

    def kind(self, exit: Exit) -> str:
        if exit.travel in (0, 1):
            return 'across'
        partner = self.exits[exit.to] if exit.to is not None else None
        return 'elevator' if exit.step == 0 or (partner is not None and partner.step == 0) else 'up and down'


class Layout:
    """One map being made: where each cluster lies and which free doors are joined."""

    def __init__(self, world: World, rng: random.Random):
        self.world, self.rng = world, rng
        self.place: dict[str, tuple[str, tuple[int, int]]] = {}  # room -> (map, cell)
        self.occupied: dict[str, dict[tuple[int, int], str]] = {area: {} for area in FREE_MAPS}
        self.joined: dict[tuple[str, str], tuple[str, str]] = {}
        self.free_by_room: dict[str, list[Exit]] = collections.defaultdict(list)
        for exit in world.free:
            self.free_by_room[exit.room].append(exit)

    def cells_of(self, scene: str, at: tuple[int, int]) -> set[tuple[int, int]]:
        """The cells a room takes: its rectangle and its own cells beyond it, as an elevator's shaft."""
        room = self.world.rooms[scene]
        return ({(at[0] + x, at[1] + y) for x in range(room.screens[0]) for y in range(room.screens[1])}
                | {(at[0] + x, at[1] + y) for x, y in room.shape})

    def door_cell(self, exit: Exit) -> tuple[str, tuple[int, int]]:
        area, at = self.place[exit.room]
        return area, (at[0] + exit.cell[0], at[1] + exit.cell[1])

    def outward(self, exit: Exit) -> tuple[str, tuple[int, int]]:
        area, cell = self.door_cell(exit)
        dx, dy = WAYS[exit.travel]
        return area, (cell[0] + dx, cell[1] + dy)

    def open_doors(self, area: str) -> list[Exit]:
        return [exit for scene, (where, _) in self.place.items() if where == area
                for exit in self.free_by_room[scene] if exit.ref not in self.joined]

    def free_doors(self, cluster: list[str]) -> int:
        return sum(len(self.free_by_room[scene]) for scene in cluster)

    def fits(self, cluster: list[str], area: str, moved: tuple[int, int]) -> bool:
        cells = set()
        for scene in cluster:
            room = self.world.rooms[scene]
            cells |= self.cells_of(scene, (room.cell[0] + moved[0], room.cell[1] + moved[1]))
        occupied = self.occupied[area]
        if any(cell in occupied for cell in cells):
            return False
        every = list(occupied) + list(cells)
        width = max(c[0] for c in every) - min(c[0] for c in every) + 1
        height = max(c[1] for c in every) - min(c[1] for c in every) + 1
        return width <= COLUMNS and height <= ROWS

    def put(self, cluster: list[str], area: str, moved: tuple[int, int]) -> None:
        for scene in cluster:
            room = self.world.rooms[scene]
            at = (room.cell[0] + moved[0], room.cell[1] + moved[1])
            self.place[scene] = (area, at)
            for cell in self.cells_of(scene, at):
                self.occupied[area][cell] = scene
        # Every free door of the cluster that meets one facing it, of its kind, is joined to it.
        for scene in cluster:
            for exit in self.free_by_room[scene]:
                if exit.ref in self.joined:
                    continue
                where, beyond = self.outward(exit)
                other_room = self.occupied[where].get(beyond)
                if other_room is None:
                    continue
                for other in self.free_by_room[other_room]:
                    if (other.ref not in self.joined and other.travel == OPPOSITE[exit.travel]
                            and self.world.kind(other) == self.world.kind(exit) and self.outward(other) == (where, self.door_cell(exit)[1])):
                        self.joined[exit.ref], self.joined[other.ref] = other.ref, exit.ref
                        break

    def grow(self) -> bool:
        world, rng = self.world, self.rng
        clusters = [members for root, members in world.clusters.items() if not set(members) & world.kept]
        rng.shuffle(clusters)
        escape = next(members for members in clusters if ESCAPE[0] in members)
        clusters.remove(escape)
        maps = FREE_MAPS[:]
        rng.shuffle(maps)
        self.put(escape, maps[0], (0, 0))
        # Each other map begins from a cluster with doors enough to grow from.
        for area in maps[1:]:
            seed = next(members for members in clusters if self.free_doors(members) >= 3)
            clusters.remove(seed)
            self.put(seed, area, (0, 0))
        stuck = 0
        while clusters:
            area = min(FREE_MAPS, key=lambda each: (len(self.occupied[each]), rng.random()))
            doors = self.open_doors(area)
            rng.shuffle(doors)
            placed = False
            for door in doors:
                where, beyond = self.outward(door)
                if beyond in self.occupied[where]:
                    continue
                kind = world.kind(door)
                # A map with few doors left open takes only a cluster that brings it more.
                least = 2 if len(doors) <= 2 else 1
                options = [(members, exit) for members in clusters if self.free_doors(members) >= least
                           for scene in members for exit in self.free_by_room[scene]
                           if exit.travel == OPPOSITE[door.travel] and world.kind(exit) == kind]
                rng.shuffle(options)
                for members, exit in options:
                    room = world.rooms[exit.room]
                    # The cluster is moved so that its door's cell lies beyond this one's.
                    moved = (beyond[0] - room.cell[0] - exit.cell[0], beyond[1] - room.cell[1] - exit.cell[1])
                    if self.fits(members, where, moved):
                        self.put(members, where, moved)
                        clusters.remove(members)
                        placed = True
                        break
                if placed:
                    break
            if not placed:
                # No open door of the emptiest map takes a cluster: one goes on a map where it fits by itself.
                members = clusters.pop()
                for _ in range(400):
                    target = rng.choice(FREE_MAPS)
                    cells = self.occupied[target]
                    if not cells:
                        continue
                    xs, ys = [c[0] for c in cells], [c[1] for c in cells]
                    room = world.rooms[members[0]]
                    moved = (rng.randint(max(xs) - COLUMNS, min(xs) + COLUMNS) - room.cell[0],
                             rng.randint(max(ys) - ROWS, min(ys) + ROWS) - room.cell[1])
                    if self.fits(members, target, moved):
                        self.put(members, target, moved)
                        break
                else:
                    return False
                stuck += 1
        return True

    def link(self) -> bool:
        """
        Joins the maps' pieces by doors between them until they are one world, with a few more between maps, then joins
        a door of each room still not reached, holding everything, to one of a room that is.
        """
        world, rng = self.world, self.rng
        joins = dict(self.joined)
        joins.update(world.fixed)

        parent = {scene: scene for scene in world.rooms}

        def find(scene: str) -> str:
            while parent[scene] != scene:
                parent[scene] = parent[parent[scene]]
                scene = parent[scene]
            return scene

        for (room, _), (other, _) in joins.items():
            parent[find(room)] = find(other)
        open_doors = [exit for exit in world.free if exit.ref not in self.joined]
        rng.shuffle(open_doors)
        pairs = []
        for i, one in enumerate(open_doors):
            for other in open_doors[i + 1:]:
                if one.travel == OPPOSITE[other.travel] and world.kind(one) == world.kind(other) and one.room != other.room:
                    pairs.append((one, other))
        rng.shuffle(pairs)
        used: set[tuple[str, str]] = set()
        extra = 0
        for one, other in pairs:
            if one.ref in used or other.ref in used:
                continue
            joins_parts = find(one.room) != find(other.room)
            if not joins_parts:
                if extra >= EXTRA_LINKS or self.place[one.room][0] == self.place[other.room][0]:
                    continue
                extra += 1
            parent[find(one.room)] = find(other.room)
            self.joined[one.ref], self.joined[other.ref] = other.ref, one.ref
            used |= {one.ref, other.ref}
        # While a room is not reached, a door not reached is joined to an open door that is.
        node_of = world.logic.node_of
        while True:
            reached, _ = world.logic.reached(self.leads())
            if {scene for scene, _ in reached} >= set(world.logic.rooms):
                break

            def touched(ref: tuple[str, str]) -> bool:
                return node_of.get(ref) in reached

            # A door not reached may be parted from another not reached, and a door reached from any, to join them.
            outside = [exit for exit in world.free if not touched(exit.ref)
                       and (exit.ref not in self.joined or not touched(self.joined[exit.ref]))]
            inside = [exit for exit in world.free if touched(exit.ref)]
            pairs = [(one, other) for one in outside for other in inside
                     if one.travel == OPPOSITE[other.travel] and world.kind(one) == world.kind(other)]
            # Of the joins that could be made, the first found to reach more is kept.
            rng.shuffle(pairs)
            for one, other in pairs[:REPAIRS_TRIED]:
                before = dict(self.joined)
                for door in (one.ref, other.ref):
                    if door in self.joined:
                        del self.joined[self.joined.pop(door)]
                self.joined[one.ref], self.joined[other.ref] = other.ref, one.ref
                if len(world.logic.reached(self.leads())[0]) > len(reached):
                    break
                self.joined = before
            else:
                return False
        # Every room of the logic reached, Zebes and Tourian are one world.
        return True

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
        for area in FREE_MAPS:
            cells = self.occupied[area]
            if not cells:
                continue
            xs, ys = [c[0] for c in cells], [c[1] for c in cells]
            shift = (FIRST_COLUMN + (COLUMNS - (max(xs) - min(xs) + 1)) // 2 - min(xs),
                     FIRST_ROW + (ROWS - (max(ys) - min(ys) + 1)) // 2 - min(ys))
            for scene, (where, at) in self.place.items():
                if where == area:
                    places[scene] = f'{area}|{at[0] + shift[0]}|{at[1] + shift[1]}'
        for scene in world.kept:
            room = world.rooms[scene]
            places[scene] = f'{room.area}|{room.cell[0]}|{room.cell[1]}'
        leads = {f'{ref[0]}|{ref[1]}': f'{to[0]}|{to[1]}' for ref, to in self.leads().items()}
        return {'places': dict(sorted(places.items())), 'leads': dict(sorted(leads.items()))}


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


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.split('\n\n')[0])
    parser.add_argument('--count', type=int, default=50, help='how many maps to add to the pool')
    parser.add_argument('--seed', type=int, default=None, help='by default, the number of maps the pool holds')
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
    sizes = sorted((len(members) for members in world.clusters.values()), reverse=True)
    print(f'{len(world.rooms)} rooms in {len(world.clusters)} clusters (largest {sizes[:6]}), '
          f'{len(world.free)} doors joined anew, {len(world.fixed)} kept, {len(world.follows)} following their door; '
          f'{len(pool)} maps held, seed {seed}')
    rng = random.Random(seed)
    maps = []
    tries = 0
    while len(maps) < arguments.count:
        candidates = []
        while len(candidates) < 2 * (arguments.count - len(maps)):
            tries += 1
            if tries > arguments.count * TRIES:
                raise SystemExit(f'Only {len(maps)} maps could be made in {tries - 1} tries; the pool is left as it was.')
            layout = Layout(world, random.Random(rng.random()))
            if layout.grow() and layout.link() and logic.reaches_every_room(layout.leads()):
                written = layout.written()
                key = json.dumps(written, sort_keys=True)
                if key not in seen:
                    seen.add(key)
                    candidates.append(written)
        passed = judge(candidates)
        print(f'{len(passed)} of {len(candidates)} candidates pass the game\'s judgement')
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
