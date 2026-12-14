"""
Makes the escape's timings of the Randomizer mod (Mods/randomizer/<version>/randomizer/escape.json) from Map Rando's
(rust/data/escape_timings.json of https://github.com/blkerby/MapRandomizer), in this game's rooms and exits, so that a
world of MAP times its escape as Map Rando does: the shortest way from Mother Brain's room to the ship.

Each room's timings are kept as Map Rando gives them, from a door to another of its room, in seconds of play with the
share of the time that is not scaled by the escape's multiplier; a timing with conditions holds only where they are
met. Its rooms are named as the maps name theirs, by their scenes' paths within the rooms' folder. A room is matched
by its sm-json-data id, through the names sm-json-data gives its ids (--names: a JSON object of
id to name, of the branch Map Rando reads) and the logic's names of this game's rooms (logic.json); a door by its cell in
the room and the way it is left by, as this game's exits are placed, where the logic does not name its node. The ship is the Landing Site's door named "Ship".

    python tools/randomizer/convert_escape.py --timings escape_timings.json --names room_names.json
"""
from __future__ import annotations

import argparse
import json
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import rooms as room_scenes  # noqa: E402

ROOT = room_scenes.ROOT
MOD = room_scenes.MOD
SHIP = 'ship'
WAY = {'right': 0, 'left': 1, 'down': 2, 'up': 3}


def seconds(raw: float) -> float:
    """Map Rando's in-game time, whole seconds and frames written as hundredths, in seconds."""
    whole = int(raw)
    frames = round((raw - whole) * 100)
    if frames >= 60:
        raise ValueError(f'{raw} gives {frames} frames.')
    return whole + frames / 60


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.split('\n\n')[0])
    parser.add_argument('--timings', required=True)
    parser.add_argument('--names', required=True)
    arguments = parser.parse_args()
    with open(arguments.timings, encoding='utf-8') as file:
        timings = json.load(file)['rooms']
    with open(arguments.names, encoding='utf-8') as file:
        names = {int(ident): name for ident, name in json.load(file).items()}
    with open(os.path.join(MOD, 'logic.json'), encoding='utf-8') as file:
        logic = json.load(file)
    scene_of = {room['name']: scene for scene, room in logic['rooms'].items()}
    world = room_scenes.read_world()
    problems = []
    rooms: dict[str, list[dict]] = {}
    start = None
    for room in timings:
        scene = scene_of.get(names.get(room['room_id'], ''))
        if scene is None:
            problems.append(f'No room of the logic is {room["room_name"]} (id {room["room_id"]}, {names.get(room["room_id"])}).')
            continue
        exits = world[scene].exits.values()
        doors = logic['rooms'][scene]['doors']

        def end(door: dict) -> str | None:
            if room['room_id'] == 8 and door['name'] == 'Ship':
                return SHIP
            # The logic's exit of the door's node; else, for a node the logic does not name (a door's unlocked node, a
            # sand entrance), the exit of the room in the door's cell, left the door's way, a doorway's further blocks
            # following their door.
            if str(door['node_id']) in doors:
                return doors[str(door['node_id'])]
            matching = [exit for exit in exits if exit.cell == (door['x'], door['y']) and exit.travel == WAY[door['direction']]]
            leading = [exit for exit in matching if exit.to is None or world[exit.to[0]].exits[exit.to[1]].to == exit.ref] or matching
            if len(leading) != 1:
                problems.append(f'{room["room_name"]}\'s {door["name"]} meets {[exit.name for exit in matching]} of {scene}.')
                return None
            return leading[0].name

        ways = []
        for group in room['timings']:
            source = end(group['from_door'])
            if room['room_id'] == 238 and group['from_door']['direction'] == 'left':
                start = {'room': scene, 'exit': source}
            for timing in group['to']:
                target = end(timing['to_door'])
                if timing.get('in_game_time') is not None:
                    ways.append({'from': source, 'to': target, 'seconds': seconds(timing['in_game_time']),
                                 'unscaled': timing.get('simple_fraction', 0.0), 'requires': []})
                for condition in timing.get('conditions', []):
                    ways.append({'from': source, 'to': target, 'seconds': seconds(condition['in_game_time']),
                                 'unscaled': condition.get('simple_fraction', 0.0), 'requires': condition['requires']})
        rooms[scene] = ways
    if start is None:
        problems.append('No timing leaves Mother Brain\'s room by its left door.')
    if problems:
        raise SystemExit('\n'.join(problems))
    out = os.path.join(MOD, 'escape.json')
    with open(out, 'w', encoding='utf-8', newline='\n') as file:
        # Rooms named short, as the maps name them (room_scenes.short).
        json.dump({'start': {'room': room_scenes.short(start['room']), 'exit': start['exit']},
                   'ship': {'room': room_scenes.short(scene_of['Landing Site']), 'exit': SHIP},
                   'rooms': [{'room': room_scenes.short(scene), 'ways': ways} for scene, ways in sorted(rooms.items())]},
                  file, separators=(',', ':'), sort_keys=True)
        file.write('\n')
    print(f'{sum(len(ways) for ways in rooms.values())} timings of {len(rooms)} rooms written to {os.path.relpath(out, ROOT)}')
    return 0


if __name__ == '__main__':
    sys.exit(main())
