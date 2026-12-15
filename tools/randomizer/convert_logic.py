"""
Makes the randomizer's logic (Mods/randomizer/<version>/randomizer/logic.json, the newest version's) from sm-json-data, in this game's names.

Usage:
    python tools/randomizer/convert_logic.py --smjson DIR --geometry room_geometry.json --vanilla-map vanilla_map.json
        --rom "Super Metroid.smc" [--out Mods/randomizer/1.3.0/randomizer/logic.json]

sm-json-data (https://github.com/vg-json-data/sm-json-data, CC BY 4.0) describes every room as nodes (doors, items,
junctions) and strats: ways from one node to another, each with what it requires. Map Rando's room geometry
(https://github.com/blkerby/MapRandomizer, MIT) and vanilla map give each room's place on the map, by which the rooms
are joined to this game's scenes; the ROM gives each item's block, by which the items are joined to this game's items.
Neither is written into the logic: it names only this game's rooms, exits and items.

What the logic keeps is a small set of requirements the game reads (game/randomizer/Requirement.cs): all, any, an item
of equipment, a technique, a flag, an obstacle of the room cleared or not, a capacity of an amount, an energy total and a
runway's length. Every requirement of sm-json-data is turned into those or into "never": a strat whose requirement the
game cannot judge (momentum carried in through a door, glitched suits, resources run low on purpose) is left out, so a
seed the game proves finishable is finishable with the strats it kept.
"""
import argparse
import collections
import glob
import json
import math
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
GODOT = os.path.join(REPO, 'godot')
LEGACY = os.path.join(REPO, 'tools', 'godot-rooms', 'legacy-definitions.json')

# sm-json-data's items, as this game's equipment, or as an amount it has at least one of.
EQUIPMENT = {
    'Morph': 'morph_ball', 'Bombs': 'bombs', 'Charge': 'charge_beam', 'HiJump': 'hi_jump_boots', 'Spazer': 'spazer',
    'Varia': 'varia_suit', 'SpeedBooster': 'speed_booster', 'Ice': 'ice_beam', 'Gravity': 'gravity_suit',
    'Wave': 'wave_beam', 'SpringBall': 'spring_ball', 'XRayScope': 'xray_scope', 'Plasma': 'plasma_beam',
    'Grapple': 'grapple_beam', 'SpaceJump': 'space_jump', 'ScrewAttack': 'screw_attack',
}
AMOUNTS = {'missile': 'missiles', 'super': 'super_missiles', 'powerBomb': 'power_bombs',
           'Missile': 'missiles', 'Super': 'super_missiles', 'PowerBomb': 'power_bombs',
           'regularEnergy': 'energy', 'reserveEnergy': 'reserve_energy', 'RegularEnergy': 'energy',
           'ReserveEnergy': 'reserve_energy', 'Energy': 'energy'}
EXPANSIONS = {'Missile': ('missiles', 1), 'Super': ('super_missiles', 1), 'PowerBomb': ('power_bombs', 1),
              'ETank': ('energy', 199), 'ReserveTank': ('reserve_energy', 1)}
# Map Rando's own items, which sm-json-data's branch for it names: the wall jump is everyone's in this game, as on the
# cartridge, and the boosters are not this game's.
ALWAYS = {'WallJump'}
NEVER = {'BlueBooster', 'SparkBooster'}
# Map Rando's flags of how its own patches change the game, as this game plays (as the cartridge does): its stations
# refill what the cartridge's do, its shinesparks cost energy, its enemies drop what they drop, and the barriers its
# objectives raise before Mother Brain are none (the cartridge has none); none of the rest of Map Rando's changes (its
# camera fixes, its quicker elevators, its leniencies) is this game's.
ALWAYS |= {'i_ammoRefill', 'i_energyStationRefill', 'i_ShinesparksCostEnergy', 'i_enemyDrops',
           'i_MotherBrainBarrier1Clear', 'i_MotherBrainBarrier2Clear', 'i_MotherBrainBarrier3Clear',
           'i_MotherBrainBarrier4Clear'}
# Map Rando's All Items Spawn patch, on in its default settings, puts the items the cartridge's room states hold only
# under a state of the world (the Wrecked Ship's once Phantoon is defeated, the Final Missile's and the Morph Ball Room's
# power bombs once Zebes is awake, the Pit Room's once Samus has the Morph Ball and missiles) in every state: a
# randomizer game of this one does so too (#4931, the rooms' scenes, generate_rooms.py's ALL_ITEMS_SPAWN), and each
# item's lock holds by it.
ALWAYS |= {'i_AllItemsSpawn'}
NEVER |= {'i_ammoRefillAll', 'i_AcidChozoWithoutSpaceJump', 'i_ClimbWithoutLava', 'i_CrocomireCameraFix',
          'i_KraidCameraFix', 'i_LowerNorfairElevatorUpwardFrames', 'i_MainHallElevatorFrames',
          'i_blueGateGlitchLeniency', 'i_heatedBlueGateGlitchLeniency',
          'i_canEscapeMorphLocation', 'i_equipmentScreenCycleFrames', 'i_SupersDoubleDamageMotherBrain'}
# The requirements whose value is a number, given as itself or by a numeric's name.
NUMERIC_FORMS = {'heatFrames', 'simpleHeatFrames', 'gravitylessHeatFrames', 'suitlessHeatFrames', 'lavaFrames',
                 'gravitylessLavaFrames', 'acidFrames', 'gravitylessAcidFrames', 'spikeHits', 'thornHits',
                 'electricityHits', 'hibashiHits', 'draygonElectricityFrames', 'samusEaterCycles', 'metroidFrames',
                 'cycleFrames', 'simpleCycleFrames', 'shineChargeFrames'}
AREAS = ['Crateria', 'Brinstar', 'Norfair', 'WreckedShip', 'Maridia', 'Tourian']
# Rooms whose names differ in more than spelling, sm-json-data's to this game's.
# The Homing Geemer Room is the cartridge's twin of West Ocean, which this game plays as a room of its own.
ROOM_ALIASES = {
    'Blue Brinstar Elevator Room': 'ElevatorToBlueBrinstar',
    'Forgotten Highway Kago Room': 'ForgottenHighwayKagos',
    'Homing Geemer Room': 'PreBowling',
}


def norm(name: str) -> str:
    return re.sub(r'[^a-z0-9]', '', name.lower())


# ---------------------------------------------------------------- requirements, simplified as they are built

def all_of(parts):
    flat = []
    for part in parts:
        if part is False:
            return False
        if part is True:
            continue
        if isinstance(part, dict) and 'and' in part:
            flat.extend(part['and'])
        elif part not in flat:
            flat.append(part)
    if not flat:
        return True
    return flat[0] if len(flat) == 1 else {'and': flat}


def any_of(parts):
    flat = []
    for part in parts:
        if part is True:
            return True
        if part is False:
            continue
        if isinstance(part, dict) and 'or' in part:
            flat.extend(part['or'])
        elif part not in flat:
            flat.append(part)
    if not flat:
        return False
    return flat[0] if len(flat) == 1 else {'or': flat}


def item(name):
    return f'item:{name}'


def capacity(amount, at_least):
    return True if at_least <= 0 else {'capacity': [amount, int(at_least)]}


def energy(damage):
    return True if damage <= 0 else {'energy': int(math.ceil(damage))}


def suited(damage_suitless, varia_share, gravity_share, gravity_counts=True):
    """Damage taken without a suit, with Varia, and with Gravity, as shares of the suitless damage."""
    options = [energy(damage_suitless)]
    options.append(all_of([item('varia_suit'), energy(damage_suitless * varia_share)]))
    if gravity_counts:
        options.append(all_of([item('gravity_suit'), energy(damage_suitless * gravity_share)]))
    return any_of(options)


class Converter:
    def __init__(self, smjson):
        self.root = smjson
        self.helpers = {}
        helpers = load(os.path.join(smjson, 'helpers.json'))
        for category in helpers['helperCategories']:
            for helper in category['helpers']:
                self.helpers[helper['name']] = helper['requires']
        self.techs = {}
        tech = load(os.path.join(smjson, 'tech.json'))

        def add(entry):
            self.techs[entry['name']] = entry
            for extension in entry.get('extensionTechs', []):
                add(extension)
        for category in tech['techCategories']:
            for entry in category['techs']:
                add(entry)
        self.enemies = {}
        for path in glob.glob(os.path.join(smjson, 'enemies', '**', '*.json'), recursive=True):
            for enemy in load(path).get('enemies', []):
                self.enemies[enemy['name']] = enemy
        self.numbers = {}
        numerics = os.path.join(smjson, 'numerics.json')
        if os.path.exists(numerics):
            for category in load(numerics)['numericCategories']:
                for numeric in category['numerics']:
                    self.numbers[numeric['name']] = numeric['value']
        weapons = load(os.path.join(smjson, 'weapons', 'main.json'))
        self.weapons = weapons['weapons']
        self.flags_set = set()
        self.memo = {}
        self.unsupported = collections.Counter()
        self.unknown = set()
        self.room = None

    def convert(self, req):
        if isinstance(req, list):
            return all_of(self.convert(part) for part in req)
        if isinstance(req, str):
            return self.word(req)
        if isinstance(req, dict):
            return self.form(req)
        raise ValueError(f'A requirement neither a word, a list nor an object: {req!r}')

    def word(self, word):
        if word in self.memo:
            return self.memo[word]
        self.memo[word] = False  # a helper or technique that requires itself requires what cannot be had
        if word == 'never':
            result = False
        elif word == 'free':
            result = True
        elif word in self.helpers:
            result = self.convert(self.helpers[word])
        elif word in self.techs:
            entry = self.techs[word]
            result = all_of([f'tech:{word}'] + [self.convert(t) for t in entry.get('techRequires', [])]
                            + [self.convert(entry.get('otherRequires', []))])
        elif word in EQUIPMENT:
            result = item(EQUIPMENT[word])
        elif word in EXPANSIONS:
            result = capacity(*EXPANSIONS[word])
        elif word == 'PowerBeam':
            result = True
        elif word.startswith('f_'):
            result = f'flag:{word}'
        elif word in ALWAYS:
            result = True
        elif word in NEVER:
            result = False
        else:
            self.unknown.add(word)
            result = False
        self.memo[word] = result
        return result

    def num(self, value):
        """A number, given as itself or by the name of one of sm-json-data's numerics."""
        if isinstance(value, (int, float)):
            return value
        if isinstance(value, str) and value in self.numbers:
            return self.num(self.numbers[value])
        if isinstance(value, dict) and len(value) == 1:
            (operation, operands), = value.items()
            numbers = [self.num(operand) for operand in operands]
            if operation == 'mul':
                return math.prod(numbers)
            if operation == 'add':
                return sum(numbers)
        raise ValueError(f'Not a number: {value!r}')

    def form(self, req):
        (key, value), = req.items()
        if key in NUMERIC_FORMS:
            value = self.num(value)
        if key == 'resourceAtMost':
            # Energy can always be lost, and the Baby's drain takes it whatever the player does.
            return True
        if key == 'not':
            # A thing the player must not have or have done is no part of a world that only grows: never judged so.
            self.unsupported[key] += 1
            return False
        if key == 'and':
            return all_of(self.convert(part) for part in value)
        if key == 'or':
            return any_of(self.convert(part) for part in value)
        if key in ('cycleFrames', 'simpleCycleFrames', 'disableEquipment', 'refill', 'partialRefill', 'ammoDrain',
                   'noBlueSuit', 'noFlashSuit', 'shineChargeFrames'):
            return True
        if key in ('heatFrames', 'simpleHeatFrames', 'heatFramesWithEnergyDrops'):
            frames = self.num(value['frames']) if isinstance(value, dict) else value
            return any_of([item('varia_suit'), item('gravity_suit'), energy(frames / 4)])
        if key == 'gravitylessHeatFrames':
            return any_of([item('varia_suit'), energy(value / 4)])
        if key == 'suitlessHeatFrames':
            return energy(value / 4)
        if key in ('lavaFrames', 'lavaFramesWithEnergyDrops'):
            frames = self.num(value['frames']) if isinstance(value, dict) else value
            return any_of([item('gravity_suit'), all_of([item('varia_suit'), energy(frames / 4)]), energy(frames / 2)])
        if key == 'gravitylessLavaFrames':
            return any_of([all_of([item('varia_suit'), energy(value / 4)]), energy(value / 2)])
        if key == 'acidFrames':
            return suited(value * 1.5, 0.5, 0.25)
        if key == 'gravitylessAcidFrames':
            return suited(value * 1.5, 0.5, 0.25, gravity_counts=False)
        if key == 'spikeHits':
            return suited(value * 60, 0.5, 0.25)
        if key == 'thornHits':
            return suited(value * 16, 0.5, 0.25)
        if key == 'electricityHits':
            return suited(value * 30, 0.5, 0.25)
        if key == 'hibashiHits':
            return suited(value * 30, 0.5, 0.25)
        if key == 'draygonElectricityFrames':
            return suited(value, 0.5, 0.25)
        if key == 'samusEaterCycles':
            return suited(value * 160 / 8, 0.5, 0.25)
        if key == 'metroidFrames':
            return suited(value * 0.75, 0.5, 0.25)
        if key == 'enemyDamage':
            return self.enemy_damage(value)
        if key == 'enemyKill':
            return self.enemy_kill(value)
        if key == 'shinespark':
            return all_of([item('speed_booster'), self.word('canShinespark'), energy(self.num(value.get('frames', 0)))])
        if key in ('canShineCharge', 'getBlueSpeed'):
            return all_of([item('speed_booster'), {'runway': int(value.get('usedTiles', 0)) + (1 if value.get('openEnd', 0) else 0)}])
        if key == 'speedBall':
            return all_of([item('speed_booster'), item('morph_ball'), {'runway': int(value.get('runway', {}).get('usedTiles', 0) if isinstance(value.get('runway'), dict) else 0)}])
        if key == 'ammo':
            return capacity(AMOUNTS[value['type']], self.num(value['count']))
        if key in ('resourceCapacity', 'resourceAvailable', 'resourceConsumed'):
            return all_of(self.resource(entry) for entry in value)
        if key == 'obstaclesCleared':
            return all_of(f'obstacle:{obstacle}' for obstacle in value)
        if key == 'obstaclesNotCleared':
            return all_of(f'!obstacle:{obstacle}' for obstacle in value)
        if key == 'doorUnlockedAtNode':
            return self.room.unlock(value) if self.room else False
        if key == 'notable':
            return f'notable:{self.room.name}|{value}' if self.room else False
        if key == 'tech':
            return self.word(value)
        if key == 'ridleyKill':
            return all_of([energy(300), any_of([all_of([item('charge_beam'), item('plasma_beam')]), capacity('super_missiles', 30), capacity('missiles', 100)])])
        # What the game does not judge: carrying states in, running resources low on purpose, glitched suits.
        self.unsupported[key] += 1
        return False

    def resource(self, entry):
        amount = AMOUNTS[entry['type']]
        if amount in ('energy', 'reserve_energy'):
            return energy(self.num(entry['count']))
        return capacity(amount, self.num(entry['count']))

    def enemy_damage(self, value):
        enemy = self.enemies[value['enemy']]
        attack = next(a for a in enemy['attacks'] if a['name'] == value['type'])
        return suited(attack['baseDamage'] * self.num(value['hits']), 0.5, 0.25)

    def weapon_options(self, value):
        explicit = value.get('explicitWeapons')
        excluded = set(value.get('excludedWeapons', []))
        def named(weapon, names):
            return weapon['name'] in names or bool(set(weapon.get('categories', [])) & set(names))
        options = []
        for weapon in self.weapons:
            if weapon.get('situational'):
                continue
            if explicit is not None and not named(weapon, explicit):
                continue
            if named(weapon, excluded):
                continue
            options.append(weapon)
        return options

    def enemy_kill(self, value):
        needs = []
        options = self.weapon_options(value)
        for group in value['enemies']:
            per_enemy = []
            for name in group:
                enemy = self.enemies.get(name)
                if enemy is None:
                    raise ValueError(f'An unknown enemy to kill: {name}')
                ways = []
                for weapon in options:
                    if weapon['name'] in enemy.get('invul', []) or set(weapon.get('categories', [])) & set(enemy.get('invul', [])):
                        continue
                    multiplier = next((m['value'] for m in enemy.get('damageMultipliers', []) if m['weapon'] == weapon['name']), 1)
                    damage = weapon.get('damage', 0) * multiplier
                    if damage <= 0:
                        continue
                    use = self.convert(weapon.get('useRequires', []))
                    ammo = {'Missile': 'missiles', 'Super': 'super_missiles', 'PowerBomb': 'power_bombs'}.get(weapon['name'])
                    if ammo:
                        shots = math.ceil(enemy['hp'] / damage)
                        if weapon.get('hitsGroup'):
                            shots = math.ceil(max(self.enemies[n]['hp'] for n in group) / damage)
                        ways.append(all_of([use, capacity(ammo, shots)]))
                    else:
                        ways.append(use)
                per_enemy.append(any_of(ways))
            needs.append(all_of(per_enemy))
        return all_of(needs)


def load(path):
    with open(path, encoding='utf-8') as file:
        return json.load(file)


# ---------------------------------------------------------------- this game's world, read from its scenes

NODE = re.compile(r'^\[node name="([^"]+)"(.*)\]$')


def read_scenes():
    """Every room scene's top-level nodes: name -> properties, with the room's own name, area and map cell."""
    rooms = {}
    for path in sorted(glob.glob(os.path.join(GODOT, 'game', 'rooms', '*', '*.tscn'))):
        scene = 'res://' + os.path.relpath(path, GODOT).replace('\\', '/')
        nodes, current, props = {}, None, {}
        for line in open(path, encoding='utf-8').read().split('\n') + ['[']:
            if line.startswith('['):
                if current is not None:
                    nodes[current] = props
                match = NODE.match(line)
                current = match.group(1) if match and 'parent="."' in match.group(2) else None
                props = {'_head': match.group(2) if match else ''}
                continue
            if current is not None and ' = ' in line:
                key, value = line.split(' = ', 1)
                props[key.strip()] = value.strip()
        rooms[scene] = nodes
    return rooms


def vector(text):
    numbers = re.findall(r'-?\d+(?:\.\d+)?', text[text.index('('):])
    return float(numbers[0]), float(numbers[1])


def unquote(text):
    return text.strip('"')


class GameRoom:
    def __init__(self, scene, nodes):
        self.scene = scene
        self.exits = {n: p for n, p in nodes.items() if 'Travel' in p}
        self.items = {unquote(p['RememberedAs']): p for n, p in nodes.items() if 'RememberedAs' in p and 'instance=' in p['_head'] and 'TypeFile' in p}


# ---------------------------------------------------------------- joining sm-json-data's rooms to this game's

def join_rooms(sm_rooms, geometry, vanilla, legacy, scenes_by_name):
    ours = {}
    for name, room in legacy['rooms'].items():
        ours[name] = (room['area'], tuple(room['map_cell']['$tuple']), tuple(room['screens']['$tuple']))
    by_norm = {norm(name): name for name in ours}
    by_address = {}
    for index, room in enumerate(geometry):
        x, y = vanilla['rooms'][index]
        place = (AREAS[vanilla['area'][index]], (x, y), (len(room['map'][0]), len(room['map'])))
        by_address[room['rom_address']] = place
    # The map's offset from this game's cells, area by area: there may be more than one (East Crateria lies apart).
    offsets = collections.defaultdict(collections.Counter)
    for sm in sm_rooms:
        place = by_address.get(int(sm['roomAddress'], 16))
        name = by_norm.get(norm(sm['name'])) or by_norm.get(norm(sm['name'].replace(' Room', '')))
        if place and name and ours[name][0] == place[0]:
            offsets[place[0]][(place[1][0] - ours[name][1][0], place[1][1] - ours[name][1][1])] += 1
    at = collections.defaultdict(list)
    for name, (area, cell, size) in ours.items():
        for (dx, dy), count in offsets.get(area, {}).items():
            if count >= 3:
                at[(area, cell[0] + dx, cell[1] + dy, size)].append(name)
    joined = {}
    missing = []
    for sm in sm_rooms:
        name = None
        if sm['name'] in ROOM_ALIASES:
            name = ROOM_ALIASES[sm['name']]
        else:
            place = by_address.get(int(sm['roomAddress'], 16))
            if place:
                hits = at.get((place[0], place[1][0], place[1][1], place[2]), [])
                if len(hits) == 1:
                    name = hits[0]
            if name is None:
                name = by_norm.get(norm(sm['name'])) or by_norm.get(norm(sm['name'].replace(' Room', '')))
        if name is None or name not in scenes_by_name:
            missing.append(f'{sm["name"]} (address {sm["roomAddress"]}, place {by_address.get(int(sm["roomAddress"], 16))}, name {name})')
            continue
        joined[sm['id']] = scenes_by_name[name]
    if missing:
        raise ValueError('No room of this game is sm-json-data\'s:\n' + '\n'.join(missing))
    scenes = list(joined.values())
    duplicates = [s for s, c in collections.Counter(scenes).items() if c > 1]
    if duplicates:
        raise ValueError(f'Rooms of this game joined to more than one of sm-json-data\'s: {duplicates}')
    return joined


class RoomLogic:
    def __init__(self, converter, sm, game_room, scene):
        self.converter, self.sm, self.game, self.scene = converter, sm, game_room, scene
        self.name = sm['name']
        self.nodes = {node['id']: node for node in sm['nodes']}

    def unlock(self, node_id):
        """
        What leaving the room through the door at `node_id` requires, opening its lock or its coloured cap; or, for an
        item's node, what taking the item requires: its lock, as Map Rando takes an item only through its lock (#4931).
        """
        node = self.nodes[node_id]
        parts = []
        for lock in node.get('locks', []):
            # A lock of the escape holds once Zebes is set ablaze, after what the logic proves: it binds nothing before.
            # Any other lock that holds under a condition is taken to hold, the condition being something that comes.
            if 'f_ZebesSetAblaze' in json.dumps(lock.get('lock')):
                continue
            ways = []
            for strat in lock.get('unlockStrats', []):
                if 'entranceCondition' in strat or 'exitCondition' in strat:
                    continue
                ways.append(self.converter.convert(strat.get('requires', [])))
            parts.append(any_of(ways))
        cap = {'red': 'h_openRedDoor', 'green': 'h_openGreenDoor', 'yellow': 'h_openYellowDoor', 'eye': 'h_openEyeDoor'}.get(node.get('nodeSubType'))
        if cap:
            parts.append(self.converter.word(cap))
        return all_of(parts)


def main():
    parser = argparse.ArgumentParser(description='Makes the randomizer\'s logic from sm-json-data.')
    parser.add_argument('--smjson', required=True)
    parser.add_argument('--geometry', required=True)
    parser.add_argument('--vanilla-map', required=True)
    parser.add_argument('--rom', required=True)
    parser.add_argument('--out', default=os.path.join(REPO, 'Mods', 'randomizer', '1.2.0', 'randomizer', 'logic.json'))
    args = parser.parse_args()

    converter = Converter(args.smjson)
    paths = sorted(glob.glob(os.path.join(args.smjson, 'region', '**', '*.json'), recursive=True))
    # Ceres is played before the randomized world begins.
    paths = [p for p in paths if os.sep + 'ceres' + os.sep not in p]
    sm_rooms = [r for r in (load(p) for p in paths) if 'nodes' in r]
    geometry = load(args.geometry)
    vanilla = load(args.vanilla_map)
    legacy = load(LEGACY)
    scenes = read_scenes()
    scenes_by_name = {}
    for scene in scenes:
        stem = os.path.splitext(os.path.basename(scene))[0]
        scenes_by_name[''.join(part.capitalize() for part in stem.split('_'))] = scene
    for name in legacy['rooms']:
        if name not in scenes_by_name:
            match = [s for s in scenes if norm(os.path.splitext(os.path.basename(s))[0]) == norm(name)]
            if len(match) == 1:
                scenes_by_name[name] = match[0]
    joined = join_rooms(sm_rooms, geometry, vanilla, legacy, scenes_by_name)
    game_rooms = {scene: GameRoom(scene, nodes) for scene, nodes in scenes.items()}
    rom = open(args.rom, 'rb').read()
    header = 512 if len(rom) % 1024 == 512 else 0

    # Which sm-json-data door each of a room's doors meets, from the connections.
    partner = {}
    for path in glob.glob(os.path.join(args.smjson, 'connection', '**', '*.json'), recursive=True):
        for connection in load(path)['connections']:
            a, b = connection['nodes']
            if a['area'] == 'Ceres' or b['area'] == 'Ceres':
                continue
            partner[(a['roomid'], a['nodeid'])] = (b['roomid'], b['nodeid'])
            if connection['direction'] == 'Bidirectional':
                partner[(b['roomid'], b['nodeid'])] = (a['roomid'], a['nodeid'])

    ways = {'left': '1', 'right': '0', 'up': '3', 'down': '2'}
    out_rooms = {}
    problems = []
    for sm in sm_rooms:
        scene = joined[sm['id']]
        game = game_rooms[scene]
        logic = RoomLogic(converter, sm, game, scene)
        converter.room = logic
        doors, items = {}, {}
        for node in sm['nodes']:
            if node['nodeType'] in ('door', 'exit', 'entrance'):
                there = partner.get((sm['id'], node['id']))
                came_from = [k for k, v in partner.items() if v == (sm['id'], node['id'])]
                if there is None and not came_from:
                    continue
                other_scene = joined.get(there[0]) if there else joined.get(came_from[0][0])
                if other_scene is None:
                    continue  # it meets a room left out of the logic
                candidates = [name for name, p in game.exits.items()
                              if 'LeadsToRoom' in p and unquote(p['LeadsToRoom']) == other_scene]
                # One that only leads in: a door of the other room leads to it.
                if not candidates:
                    candidates = [unquote(p['LeadsToExit']) for p in game_rooms[other_scene].exits.values()
                                  if 'LeadsToRoom' in p and unquote(p['LeadsToRoom']) == scene]
                if len(candidates) > 1 and 'doorOrientation' in node:
                    way = ways[node['doorOrientation']]
                    candidates = [c for c in candidates if game.exits[c].get('Travel') == way] or candidates
                if len(candidates) > 1:
                    tiles = {(x, y) for y, row in enumerate(node['mapTileMask']) for x, v in enumerate(row) if v == 2}
                    def screen(exit):
                        (x, y), (w, h) = vector(exit['position']), vector(exit.get('Size', 'Vector2i(16, 64)'))
                        return int(x + w / 2) // 256, int(y + h / 2) // 256
                    candidates = [c for c in candidates if screen(game.exits[c]) in tiles] or candidates
                if len(candidates) > 1:
                    # The door the other room's door arrives at, which is the room's own and no further block of it.
                    arrived = {unquote(p['LeadsToExit']) for p in game_rooms[other_scene].exits.values()
                               if 'LeadsToRoom' in p and unquote(p['LeadsToRoom']) == scene}
                    candidates = [c for c in candidates if c in arrived] or candidates
                if len(candidates) != 1:
                    problems.append(f'{sm["name"]} node {node["id"]} ({node["name"]}): exits {candidates}')
                    continue
                if candidates[0] in doors.values():
                    problems.append(f'{sm["name"]} node {node["id"]} ({node["name"]}): the exit {candidates[0]} is another node\'s')
                    continue
                doors[str(node['id'])] = candidates[0]
            elif node['nodeType'] == 'item':
                address = int(node['nodeAddress'], 16) + header
                x, y = rom[address + 2], rom[address + 3]
                hits = [name for name, p in game.items.items() if tuple(int(v) // 16 for v in vector(p['position'])) == (x, y)]
                if len(hits) != 1:
                    problems.append(f'{sm["name"]} item node {node["id"]} at block {(x, y)}: items {hits}')
                    continue
                items[str(node['id'])] = hits[0]
        links = []
        for strat in sm['strats']:
            entrance = strat.get('entranceCondition')
            if 'exitCondition' in strat:
                continue
            # Coming in normally is plain play, through the Toilet or not; any other way in carries a state the game
            # does not judge.
            if entrance is not None and (set(entrance) - {'comeInNormally', 'comesInHeated', 'comesThroughToilet'}
                                         or entrance.get('comesThroughToilet') == 'yes'):
                continue
            requires = converter.convert(strat.get('requires', []))
            if requires is False:
                continue
            frm, to = strat['link']
            link = {'from': str(frm), 'to': str(to), 'requires': 'free' if requires is True else requires}
            if strat.get('clearsObstacles'):
                link['clears'] = strat['clearsObstacles']
            if strat.get('setsFlags'):
                link['sets'] = strat['setsFlags']
                converter.flags_set.update(strat['setsFlags'])
            links.append(link)
        locks = {}
        for node_id in [*doors, *items]:
            needs = logic.unlock(int(node_id))
            if needs is not True:
                locks[node_id] = 'never' if needs is False else needs
        yields = {str(n['id']): n['yields'] for n in sm['nodes'] if n.get('yields')}
        for flags in yields.values():
            converter.flags_set.update(flags)
        spawn = {str(n['id']): str(n['spawnAt']) for n in sm['nodes'] if 'spawnAt' in n}
        room = {'name': sm['name'], 'doors': doors, 'items': items, 'obstacles': [o['id'] for o in sm.get('obstacles', [])],
                'links': links}
        if locks:
            room['locks'] = locks
        if yields:
            room['yields'] = yields
        if spawn:
            room['spawn'] = spawn
        out_rooms[scene] = room
    if converter.unknown:
        problems.append('Unknown words in requirements: ' + ', '.join(sorted(converter.unknown)))
    if problems:
        sys.exit('The logic cannot be made:\n' + '\n'.join(problems))

    start_scene = joined[next(r['id'] for r in sm_rooms if r['name'] == 'Landing Site')]
    start_node = next(n['id'] for r in sm_rooms if r['name'] == 'Landing Site' for n in r['nodes'] if n['name'] == 'Ship')
    logic = {
        'credits': 'Made from sm-json-data (https://github.com/vg-json-data/sm-json-data), by the A Link to the Past '
                   'Randomizer & Super Metroid Randomizer communities, licensed CC BY 4.0, by '
                   'tools/randomizer/convert_logic.py.',
        'start': {'room': start_scene, 'node': str(start_node)},
        'goal': 'flag:f_DefeatedMotherBrain',
        'notables': sorted({f'{r["name"]}|{n["name"]}' for r in sm_rooms for n in r.get('notables', [])}),
        'rooms': out_rooms,
    }
    os.makedirs(os.path.dirname(args.out), exist_ok=True)
    with open(args.out, 'w', encoding='utf-8', newline='\n') as file:
        json.dump(logic, file, indent=1, ensure_ascii=False)
        file.write('\n')
    doors = sum(len(r['doors']) for r in out_rooms.values())
    items = sum(len(r['items']) for r in out_rooms.values())
    links = sum(len(r['links']) for r in out_rooms.values())
    print(f'{len(out_rooms)} rooms, {doors} doors, {items} items and {links} ways written to {args.out}')
    print('left out, by what they required:', dict(converter.unsupported.most_common()))


if __name__ == '__main__':
    main()
