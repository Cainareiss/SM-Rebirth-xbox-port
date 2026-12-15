"""Writes the Godot project's room scenes from the old code's room definitions.

    python tools/godot-rooms/generate_rooms.py

Each room of the game becomes one scene under godot/game/rooms/<area>/. What a room is made of is read from the C#
port's definition files as text (see legacy.py), and from files the asset extractor writes into godot/assets: where
each door's blocks lie, and the look each room's enemies are drawn in where the cartridge draws them in colours of the
room's own. Nothing of the old game is run.

A room's scene holds:
- its place on the map and its versions (the old code's "states"), each with the condition it is chosen on, its
  layout and its music;
- its terrain, which loads the layout of the version in force;
- an exit for each door, leading to the exit it arrives at in the room beyond;
- a marker for each place play can begin at in it: where a save resumes, where an elevator sets down, where Samus
  is set down in Ceres and where her gunship lands;
- its camera zones, and the triggers that open and close them (see camera.py);
- its liquid and its room effects: heat, rain, fog, spores, the Fireflea rooms' dark (see fx.py);
- its room sequences with what they are given, and its backdrop (see sequences.py);
- its enemies, each with the settings its placement gives it (see enemies.py) and the look it is drawn in there
  where it has more than one, and its room objects: door caps,
  items, stations, gates and the rest (see objects.py). One placed in some versions of the room and not in others is
  present only when one of those versions is the one in force.

It also lists every room in the game's definition, and names the room and marker a new game begins at.
"""
from __future__ import annotations

import collections
import dataclasses
import glob
import json
import os
import re
import sys

sys.path.insert(0, os.path.dirname(__file__))
import camera  # noqa: E402
import enemies  # noqa: E402
import fx  # noqa: E402
import legacy  # noqa: E402
import objects  # noqa: E402
import sequences  # noqa: E402

GODOT = os.path.normpath(os.path.join(os.path.dirname(__file__), '..', '..', 'godot'))
BLOCK = 16
SCREEN = 256
# The ways through a door, in the order of the game's Door.Way.
DOOR_WAYS = ['Right', 'Left', 'Down', 'Up']


def shows_only_what_stands_in_it(room: legacy.Room) -> bool:
    """Whether a room shows only what stands in it through its doors, and so no tiles through a passage's scroll."""
    return 'ObjectsOnly' in room.properties.get('DoorTransition', '')


def samus_step(door: legacy.Door) -> float:
    """How far a door moves Samus on each update of its scroll: its own speed, or the default of its axis."""
    speed = door.speed.strip()
    if speed.endswith('AxisDefault'):
        # Twenty-five thirty-seconds of a pixel across, a pixel and a half up or down.
        return 25 / 32 if door.direction in ('Left', 'Right') else 1.5
    if speed.endswith('None'):
        return 0.0
    parts = [int(part) for part in re.search(r'PixelsPerStep\(([^)]*)\)', speed).group(1).split(',')]
    whole, numerator, denominator = (parts + [0, 1])[:3] if len(parts) == 1 else parts
    # The old speed is kept to 256ths of a pixel.
    return whole + (numerator * 256 // denominator) / 256
# How far above Samus the view's top makes for, by the name of a room's camera lead: while she moves any way but up,
# and while she moves up.
CAMERA_LEADS = legacy.camera_leads()
# How far from the view's left edge Samus is kept while she faces right, and while she faces left: the middle of the
# view, less and more the old lead.
_LEAD = legacy.horizontal_tracking_lead()
PLAYER_IN_VIEW = (SCREEN // 2 - _LEAD, SCREEN // 2 + _LEAD)

# How far inside a room, from the door's blocks, someone who arrives through the door is put, and how far above the
# door's sill their middle is.
ARRIVAL_INSET = 40
ARRIVAL_ABOVE_SILL = 24

# How fast the Speed Booster's room's lava rises once the item's message has closed, in pixels an update: the old
# SpeedBoosterPickupDefinitions.LavaRiseVelocity, an eighth of a pixel.
SPEED_BOOSTER_LAVA_RISE = 0.125

# How fast the acid of the Lower Norfair statue's room falls once the statue has it fall, in pixels an update: the
# old ChozoStatueFxData.LoweringVelocity, a quarter of a pixel. The fact the statue records once it has.
# The rooms whose quakes are silent (RoomDefinitions, QuakesAreSilent), and those whose boss moves the room's liquid
# by its own values, with no speed in the room's effect.
SILENT_QUAKES = {'Climb', 'BombTorizo', 'Ridley', 'Pillar', 'MotherBrain', 'TourianEscape4'}
BOSS_MOVED_LIQUIDS = {'Ridley', 'MotherBrain'}
# Rooms with a low haze over their floor (the experiment of #3999; the owner's, 2026-12-01), which the cartridge has not.
LOW_HAZE = {'BombTorizo'}

# The speed the lavaquake gives its hall's lava as it begins (SpeedBoosterEscapeDefinitions.InitialLavaquakeVelocity).
LAVAQUAKE_START = 0.5

# Lava's bubbling: the liquid's moves between one bubbling and the next, and the sounds the number's lowest three
# digits take in turn (LavaAcidWaveDefinitions: AmbientSoundPeriod, AmbientSound).
_BUBBLING = legacy.lava_bubbling()
LAVA_BUBBLING = {
    'interval': _BUBBLING['interval'],
    'sounds': ['enemy_' + enemies.snake(name) for name in _BUBBLING['sounds']],
}
CHOZO_ACID_FALL = 0.25
CHOZO_ACID_DELAY = 32
CHOZO_ACID_LOWERED = 'lower_norfair_acid_lowered'

# The door setups that start the Wrecked Ship's entrance treadmill, with the way each starts it, as the layouts'
# treadmill patches are named for it.
TREADMILLS = {
    'WreckedShipEntranceStartsTreadmillRightwards': 'rightwards',
    'WreckedShipEntranceStartsTreadmillLeftwards': 'leftwards',
}

# The acid of the escape room before the old Tourian shaft: the old setup routine that places what sets it rising,
# the point Samus passes to set it off, and how fast and after how long it then rises, in pixels an update and in
# updates (EscapeAcidRiseObjectDefinitions: TriggerPoint, RiseSpeed of 13/32, RiseDelay).
ESCAPE_ACID_SETUP = 'MediumHorizontalShakingWithRisingAcid'
ESCAPE_ACID_POINT = (240, 1344)
ESCAPE_ACID_RISE = 0.40625
# Each kind of glow a room's colour effects give, by its node's name and the properties it is placed with: hot rock,
# which lights the room about it; Tourian's throbbing red lights, a few pixels each, whose light is thrown stronger so
# that it shows on the walls about them as the rock's does (#4337); the statues' hallway's pillars' flashing red
# lights, larger, thrown less strongly (#4337); Mother Brain's red lights, which light nothing;
# and the escape's red flashes, which shine red while they show red, lighting nothing.
GLOW_KINDS = {
    'heat': ('HeatGlow', {}),
    'lights': ('ThrobbingLights', {'ThrowStrength': '60'}),
    'shine': ('ShiningLights', {'Throws': 'false'}),
    'red': ('RedFlash', {'Throws': 'false', 'GlowsRedAsShown': 'true'}),
    'holes': ('GlowingHoles', {'ThrowStrength': '12'}),
    'beacons': ('FlashingLights', {'ThrowStrength': '20'}),
}
ESCAPE_ACID_DELAY = 16

# The boss each area's "area boss", "mini boss" and "torizo" is, by the name its defeat is recorded under.
AREA_BOSSES = {
    ('Crateria', 'AreaTorizo'): 'bomb_torizo',
    ('Brinstar', 'AreaBoss'): 'kraid', ('Brinstar', 'AreaMiniBoss'): 'spore_spawn',
    ('Norfair', 'AreaBoss'): 'ridley', ('Norfair', 'AreaMiniBoss'): 'crocomire', ('Norfair', 'AreaTorizo'): 'golden_torizo',
    ('WreckedShip', 'AreaBoss'): 'phantoon',
    ('Maridia', 'AreaBoss'): 'draygon', ('Maridia', 'AreaMiniBoss'): 'botwoon',
    ('Tourian', 'AreaBoss'): 'mother_brain',
    ('Ceres', 'AreaBoss'): 'ceres_ridley',
}

# The story events whose names changed on the way over.
EVENT_NAMES = {
    'ZebesTimebombSet': 'escape_started',
    'BabyMetroidEncounterMusicSkipped': 'baby_metroid_music_skipped',
    'MaridiaNoobTubeBroken': 'maridia_tube_broken',
    'CrittersEscaped': 'animals_escaped',
}

OPPOSITE = {'Left': 'Right', 'Right': 'Left', 'Up': 'Down', 'Down': 'Up'}


def snake(name: str) -> str:
    """CamelCase as lower-case words joined by underscores."""
    spaced = re.sub(r'(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])', '_', name)
    return spaced.lower()


def room_scene(room: legacy.Room) -> str:
    return f'res://game/rooms/{snake(room.area)}/{snake(room.name)}.tscn'


class Scene:
    """A scene's text, gathered a piece at a time."""

    def __init__(self) -> None:
        self.external: dict[tuple[str, str], str] = {}
        self.sub: list[str] = []
        self.nodes: list[str] = []
        self.names: set[str] = set()
        self.promised: set[str] = set()
        self.resources: dict[tuple, str] = {}
        self._sub_count = 0

    def name(self, base: str) -> str:
        """
        A name no node of the scene has or has been promised: the base, or the base with the first free number after
        it. The name is promised to whoever asked.
        """
        name, number = base, 1
        while name in self.names or name in self.promised:
            number += 1
            name = f'{base}{number}'
        self.promised.add(name)
        return name

    def script(self, path: str) -> str:
        return self._external('Script', path)

    def packed(self, path: str) -> str:
        return self._external('PackedScene', path)

    def _external(self, kind: str, path: str) -> str:
        key = (kind, path)
        if key not in self.external:
            self.external[key] = str(len(self.external) + 1)
        return f'ExtResource("{self.external[key]}")'

    def resource(self, script: str, properties: dict[str, str]) -> str:
        # A resource holds values only, so two that would be alike are one.
        alike = (script, tuple(properties.items()))
        if alike in self.resources:
            return self.resources[alike]
        self._sub_count += 1
        ident = f'r{self._sub_count}'
        lines = [f'[sub_resource type="Resource" id="{ident}"]', f'script = {self.script(script)}']
        lines += [f'{key} = {value}' for key, value in properties.items()]
        self.sub.append('\n'.join(lines))
        self.resources[alike] = f'SubResource("{ident}")'
        return self.resources[alike]

    def node(self, name: str, parent: str | None, properties: dict[str, str], script: str | None = None,
             instance: str | None = None, kind: str = 'Node2D') -> None:
        # The root's name is its own; everything placed straight under it must differ, and so must what is placed
        # under any one of those.
        if parent == '.':
            if name in self.names:
                raise ValueError(f'Two nodes of one scene are named {name}.')
            self.names.add(name)
        head = f'[node name="{name}"'
        if instance is None:
            head += f' type="{kind}"'
        if parent is not None:
            head += f' parent="{parent}"'
        if instance is not None:
            head += f' instance={self.packed(instance)}'
        lines = [head + ']']
        if script is not None:
            lines.append(f'script = {self.script(script)}')
        lines += [f'{key} = {value}' for key, value in properties.items()]
        self.nodes.append('\n'.join(lines))

    def listed(self, script: str, items: list[str]) -> str:
        """A list of resources of one script's kind, written as the editor writes it."""
        return f'Array[{self.script(script)}]([' + ', '.join(items) + '])'

    def text(self) -> str:
        steps = len(self.external) + len(self.sub) + 1
        parts = [f'[gd_scene load_steps={steps} format=3]']
        if self.external:
            parts.append('\n'.join(
                f'[ext_resource type="{kind}" path="{path}" id="{ident}"]' for (kind, path), ident in self.external.items()))
        parts += self.sub
        parts += self.nodes
        return '\n\n'.join(parts) + '\n'


# How long something frozen stays frozen in the rooms of an area where that is not as long as a hit says: the heat
# of Norfair thaws it sooner (the old code's NorfairFreezeUpdates).
FROZEN_UPDATES = {'Norfair': 300}

# Rooms where a display taller than the camera's view shows nothing below what the view itself can reach: each hides
# something in a screen's rows the view rests short of. Elsewhere the display shows those rows. Kraid's room hides
# his body below its floor until he rises. The Plasma Spark Room's green door has the Toilet's purple tube below it,
# in rows the cartridge never shows, under the doorway frame's grey: shown, the tube changed colour partway (#4091).
# Phantoon's room has two floor rows the cartridge never shows below its last, drawn in front of what moves: shown,
# Phantoon swooping to the screen's bottom went behind them (#4709).
HIDES_BELOW_VIEW_REST = {'SporeSpawnSuper', 'CeresRidley', 'Kraid', 'ThePrecious', 'PlasmaSpark', 'Phantoon'}

# Not the cartridge's: closed screens whose closing wins over another's on a display wider than the camera's view
# (Room.PriorityScreens): where an open stretch is narrower than the display, it shows the closed side without these.
# By room, each (column, row). Parlor's hidden screen at its top left, closed beside its shaft's top. Crocomire's room's
# screens behind its wall: as the wall rumbles the screen right of the arena's first closes too, and the display, wider
# than the one screen left open, shows the arena's side, not where Crocomire waits behind the wall (#4216).
PRIORITY_SCREENS = {'Parlor': [(0, 0)], 'Crocomire': [(0, 0), (1, 0)]}

# Not the cartridge's: screens closed to the display alone (ScreenClosedToDisplay) until the player is in a place that
# opens them, the camera and play going by the room's own screens: for what the cartridge never shows before the player
# reaches it, which a wider display would. By room, each the node's name, the screen (column, row) and the place that
# opens it (x, y, width, height) in the room's pixels. The Morph Ball room's power-bomb wall: its screen, with the
# pocket behind the wall, is kept off the display until Samus is in the wall's first tile from the right, once she has
# blown it open.
SCREENS_CLOSED_TO_DISPLAY = {
    'MorphBall': [('PowerBombWall', (3, 2), (1008, 640, 16, 64))],
}

# Not the cartridge's: screens closed to the camera that the display shows (ScreenShownToDisplay), for as long as the
# room is played: rooms whose camera keeps to one screen at the room's left edge, where a wider display would stand
# about that screen and show nothing left of the room; it shows the rock of the closed screen beside it instead, the
# room's left edge kept at its own (the owner's, #4412). By room, each (column, row). The Watering Hole's shaft and the
# room below it, and the Spring Ball room's first screen, by the door from Shaktool's room. Northwest Maridia Bug's
# screens right of its left door's and of the corridor's below it, closed beside them (#4596). The Aqueduct's screen right of the
# chamber at its door from Crab Shaft, beyond the reach while the power bomb blocks below the chamber stand (#4598). The
# Precious Room's screen right of its bottom chamber, at its door from Draygon's room (#4600). The Shaktool room's
# screen right of its door from East Pants, closed while Shaktool has not dug the way (#4606). The Wasteland's screen
# right of its power bomb pocket, at its top left (#4610). The Lower Norfair Spring Ball Maze's screen right of its door
# from the Three Musketeers' room, closed while the two screens below are open: the display stood about the door's one
# screen and at the room's edge by turns as the view took in the row below, switching as Samus jumped (#4611). The
# Three Musketeers' room's two screens right of its shaft from the bottom row to its top left door: the display stood
# about the shaft's one screen as Samus climbed it, between the room's edge below and above (#4612). Kraid's room's
# screen right of its door from the Kraid eye door room, closed until Kraid has grown (#4779). The Hi Jump energy tank
# room's screen right of its lower left, at its door from the Hi Jump Boots room, closed while Samus is on that floor
# (#4924). Bubble Mountain's bottom left screen: in the bottom row's right, the reach from where Samus can get there
# begins a little within the room's left screen, and the display stood about what was left and showed past the room's
# right edge (#4953).
SCREENS_SHOWN_TO_DISPLAY = {
    'Kraid': [(1, 1)],
    'HiJumpEnergyTank': [(1, 1)],
    'WateringHole': [(1, 1), (1, 2)],
    'Springball': [(1, 0)],
    'NorthwestMaridiaBug': [(1, 0), (1, 1)],
    'Aqueduct': [(1, 1)],
    'ThePrecious': [(1, 2)],
    'Shaktool': [(1, 0)],
    'Wasteland': [(1, 0)],
    'LowerNorfairSpringBallMaze': [(1, 0)],
    'ThreeMusketeers': [(2, 0), (2, 1)],
    'BubbleMountain': [(0, 3)],
}


def rects(rectangles: list[tuple[int, int, int, int]]) -> str:
    """Rectangles as a scene writes a typed array of them."""
    return 'Array[Rect2i]([' + ', '.join(f'Rect2i({x}, {y}, {w}, {h})' for x, y, w, h in rectangles) + '])'

# Parts of rooms kept hidden on a display larger than the camera's view until Samus has been in one of the places that
# reveal them, then shown for good: secrets the cartridge hides only by the edges of its screen. Each is the node's
# name, what it hides and the places that reveal it, all rectangles (x, y, width, height) in the room's pixels: the
# column of the blocks that close it off, reached only once they are broken and before Samus is in what it hides, and
# every way in that is no secret, such as a door of its own. Each covers with black, or, where black would stand out
# against what is about it, with a cover: a picture of the room's own and the part of it laid again and again (None
# for the whole), in HIDDEN_AREA_COVERS by the node's name (#4532).
HIDDEN_AREAS = {
    'WarehouseEntrance': [
        ('HiddenPathRight', [(256, 0, 256, 512)], [(240, 112, 48, 48), (512, 0, 256, 512)]),
    ],
    'Climb': [
        # Each covers the whole closed screen column's rock about its loop, the rock it is cut through included.
        ('HiddenUpperLoop', [(512, 0, 256, 512)], [(480, 64, 48, 48), (512, 0, 256, 512)]),
        ('HiddenLowerLoop', [(512, 1536, 256, 512)], [(480, 1872, 48, 48), (512, 1536, 256, 512)]),
        ('HiddenEscapeExit', [(0, 1792, 256, 512)], [(256, 2144, 16, 64), (0, 1792, 256, 512)]),
    ],
    'BigPink': [
        # The Charge Beam's statue in its closed alcove below the room's foot: revealed in the hole down into it, or in it.
        ('HiddenChargeBeam', [(512, 1792, 256, 256)], [(672, 1752, 96, 56), (512, 1792, 256, 256)]),
        # The tunnel behind the statue, under the power bomb block, that leads left: revealed only in it, not from the
        # alcove (#4199).
        ('HiddenBehindChargeBeam', [(256, 1792, 256, 256)], [(256, 1792, 256, 256)]),
    ],
    'GreenHillZone': [
        # The Missile's pocket behind the pipe in the rock right of the room's middle, with the glass tube that leads to
        # it, which the cartridge's view keeps beyond its screen's edge, the rock of the pocket's roof and floor with it:
        # revealed in the way through the rock, from the
        # pipe's mouth, or in the pocket (#4384).
        ('HiddenBehindPipe', [(864, 320, 160, 112)], [(752, 368, 112, 32), (864, 320, 160, 112)]),
    ],
    'Caterpillar': [
        # The tunnel halfway up the right of the shaft, a closed screen: revealed at its mouth in the shaft's wall or in it.
        ('HiddenRightTunnel', [(256, 768, 256, 256)], [(232, 848, 40, 72), (256, 768, 512, 256)]),
        # The shaft below the two blocks under the way in from Hellway, from the screen's bottom the cartridge's view
        # stops above (its screen opens only to its top) to the closed screen's end below: revealed in the blocks' column
        # once they are broken, or in the shaft and the screen below it, which the door at its foot opens (#4579).
        ('HiddenShaftBelowBlocks', [(0, 1504, 256, 288)], [(80, 1440, 32, 64), (0, 1504, 256, 544)]),
    ],
    'BrinstarReserveTank': [
        # The room's right half, the closed screen past the morph ball tunnel along its floor: revealed where the
        # cartridge opens that screen, in the tunnel, or in it (#4581).
        ('HiddenRightHalf', [(256, 0, 256, 256)], [(224, 176, 16, 16), (256, 0, 256, 256)]),
    ],
    'MickeyMouse': [
        # The closed screens left of the shaft, the pocket the morph ball's tunnel in the shaft's left wall leads to among
        # them: revealed in the tunnel, past its mouth in the shaft's own screen, or in the pocket.
        ('HiddenPocket', [(0, 0, 768, 768)], [(736, 336, 48, 32), (0, 0, 768, 768)]),
    ],
    'LowerNorfairFireflea': [
        # The statue's mouth beyond its jaw, the closed screen right of it below the jaw's top: revealed where the
        # cartridge opens that screen, at the back of the jaw, or in it (#4533).
        ('HiddenStatueMouth', [(512, 800, 256, 224)], [(496, 864, 16, 48), (512, 768, 256, 256)]),
    ],
    'WreckedShipMainShaft': [
        # The secret tunnel through the shaft's left wall, the closed screen beside the shaft, from its roof to its
        # floor: revealed where the cartridge opens that screen, in the tunnel's mouth, or further along it (#4534).
        ('HiddenLeftTunnel', [(768, 1280, 256, 256)], [(992, 1392, 16, 16), (0, 1280, 1008, 256)]),
    ],
    'RedFish': [
        # The morph ball tube from the top left chamber to the shaft, through the false wall at the shaft's top left, the
        # screen left of the shaft's top that the wide display shows from the shaft: revealed in the false wall, or in
        # the chamber and the tube, which the left door reaches openly (#4539).
        ('HiddenBallTube', [(256, 0, 256, 256)], [(496, 96, 48, 16), (0, 0, 512, 256)]),
    ],
    'SingleChamber': [
        # The morph ball tunnel from the shaft's top right to the chamber of bomb blocks, the closed screen right of the
        # shaft's top, which the wide display shows from the shaft: revealed where the cartridge opens that screen, in the
        # tunnel past its mouth, or coming from the right past the wall below the chamber's end (#4576).
        ('HiddenBallTunnel', [(256, 0, 256, 256)], [(256, 0, 256, 256), (1232, 160, 16, 48)]),
    ],
    'IceBeamSnake': [
        # The way to the Ice Beam room's door, the closed screen right of the snake's middle, which the wide display
        # shows from the snake: revealed where the cartridge opens that screen, in the tunnel at the snake's right wall,
        # or in it, arriving through the door (#4578).
        ('HiddenIceBeamWay', [(256, 256, 256, 256)], [(240, 368, 16, 16), (256, 256, 256, 256)]),
    ],
    'HalfieClimb': [
        # The corridor along the room's foot right of the shaft, the closed screens past the morph ball's pipe from the
        # shaft's bottom right: revealed in the pipe past its mouth, or in the corridor, arriving through its door (#4602).
        ('HiddenCorridor', [(256, 512, 1024, 256)], [(224, 656, 32, 16), (256, 512, 1024, 256)]),
    ],
    'Pit': [
        # The shaft down from the bomb blocks in the floor at the left door, and the chamber it leads to: revealed in the
        # bombed blocks, or in the shaft and the chamber (#4554).
        ('HiddenChamber', [(0, 224, 176, 288)], [(64, 160, 48, 64), (0, 224, 176, 288)]),
    ],
}

# The covers of the hidden areas that cover with a picture of the room's own, by the node's name (HIDDEN_AREAS): the
# Lower Norfair Fireflea room's not-quite-black, its backdrop's fill, against which black would stand out (#4533), and
# the Wrecked Ship's plain wall, its tile that fills the rock about the shaft (#4534).
HIDDEN_AREA_COVERS = {
    'HiddenStatueMouth': ('backdrops/{graphics}/level_lower_norfair_fireflea.png', (240, 80, 16, 16)),
    'HiddenLeftTunnel': ('tiles/{graphics}/1023.png', None),
}

# The facts that reveal a hidden area as its room is entered, by the node's name (HIDDEN_AREAS): the Climb's escape
# route from Mother Brain's defeat on (the escape begun), so that it is there already as Samus comes to it in the escape,
# not popping out of the black (#4617).
HIDDEN_AREAS_REVEALED_BY = {
    'HiddenEscapeExit': 'escape_started',
}

# The covers of the hidden areas that cover with the room's own tiles beside them, laid again and again, by the node's
# name (HIDDEN_AREAS): the rectangle of whole tiles taken, in the room's pixels. The Pit's shaft and chamber, covered
# with the rock of mixed tiles beside them, row by row from the same rows, which one tile laid again and again would
# not match (#4554).
HIDDEN_AREA_TILE_COVERS = {
    'HiddenChamber': (176, 224, 128, 288),
}


def hidden_area_cover(name: str) -> dict[str, str]:
    """A hidden area's cover settings (HIDDEN_AREA_COVERS, HIDDEN_AREA_TILE_COVERS): none for one that covers with black."""
    if name in HIDDEN_AREA_TILE_COVERS:
        return {'CoverFrom': 'Rect2i(%d, %d, %d, %d)' % HIDDEN_AREA_TILE_COVERS[name]}
    if name not in HIDDEN_AREA_COVERS:
        return {}
    picture, part = HIDDEN_AREA_COVERS[name]
    settings = {'Cover': quoted(picture)}
    if part is not None:
        settings['CoverPart'] = 'Rect2i(%d, %d, %d, %d)' % part
    return settings


def quoted(text: str) -> str:
    return '"' + text.replace('\\', '\\\\').replace('"', '\\"') + '"'


def condition(scene: Scene, room: legacy.Room, expression: str) -> str:
    """The Condition resource for one of the old code's conditions on a room's state."""
    script = 'res://engine/world/Condition.cs'
    fact, owns, carries, all_of = 0, 2, 7, 4

    def asks(kind: int, about: str) -> str:
        return scene.resource(script, {'Kind': str(kind), 'About': quoted(about)})

    name = legacy.last_name(expression.split('(')[0])
    if name == 'BossDead':
        which = legacy.last_name(legacy.call_arguments(expression)[0])
        return asks(fact, AREA_BOSSES[(room.area, which)] + '_defeated')
    if name == 'Event':
        event = legacy.last_name(legacy.call_arguments(expression)[0])
        return asks(fact, EVENT_NAMES.get(event, snake(event)))
    if name == 'PowerBombs':
        return asks(carries, 'power_bombs')
    if name == 'MorphBallAndMissiles':
        parts = [asks(owns, 'morph_ball'), asks(carries, 'missiles')]
        return scene.resource(script, {'Kind': str(all_of), 'Parts': scene.listed(script, parts)})
    raise ValueError(f'The room {room.name} is chosen on a condition this does not know: {expression}')


def is_escape(expression: str) -> bool:
    """Whether one of the old code's conditions on a room's state asks whether the escape has begun."""
    if legacy.last_name(expression.split('(')[0]) != 'Event':
        return False
    event = legacy.last_name(legacy.call_arguments(expression)[0])
    return EVENT_NAMES.get(event, snake(event)) == 'escape_started'


# The theme of each set of music, which a state may ask for without naming it.
AREA_THEMES = {
    'EmptyCrateria': 'CrateriaArrival', 'LowerCrateria': 'LowerCrateria', 'UpperCrateria': 'SamusTheme',
    'GreenBrinstar': 'GreenBrinstar', 'RedBrinstar': 'RedBrinstar', 'UpperNorfair': 'UpperNorfair',
    'LowerNorfair': 'LowerNorfair', 'Maridia': 'EastMaridia', 'Tourian': 'Tourian', 'MotherBrain': 'MotherBrainBattle',
    'RidleyAndDraygonBattles': 'RidleyAndDraygonBattle', 'KraidAndPhantoonBattles': 'KraidAndPhantoonBattle',
    'MiniBossFight': 'MiniBossBattle', 'Ceres': 'CeresFlight', 'WreckedShip': 'WreckedShipPoweredDown',
    'BabyMetroidEncounter': 'KraidAndPhantoonBattle', 'SamusThemeUpperCrateria': 'SamusTheme',
}


def music_of(state: legacy.State, nearby_set: str) -> dict[str, str]:
    """
    What a version says about music: a name, silence, or that whatever is playing goes on; the set of music it
    names, if it names one; and whether it asks for "the theme" of whatever set is loaded. The name written for a
    theme is that of the set it names or, where it names none, of the set the rooms about it use: `nearby_set`.
    """
    named = re.search(r'MusicDataSet\.(\w+)', state.music)
    of_set = {'MusicSet': quoted(snake(named.group(1)))} if named else {}
    track = re.search(r'(?<![A-Za-z])MusicTrack\.(\w+)', state.music)
    if track:
        return {'Music': quoted(snake(track.group(1))), **of_set}
    if 'PlaysAreaTheme' in state.music:
        return {'Music': quoted(snake(AREA_THEMES[named.group(1) if named else nearby_set])), **of_set, 'MusicIsTheme': 'true'}
    if 'Silenced' in state.music:
        return {'Music': quoted(''), **of_set}
    if 'Inherited' in state.music:
        return {'KeepsMusic': 'true', **of_set}
    raise ValueError(f'The state {state.name} asks for music this does not know: {state.music}')


# Items there in every version of their room though the cartridge puts them in some alone, as Map Rando and VARIA both
# put them (#4931): the Morph Ball, which the cartridge's Morph Ball Room holds only while Zebes is asleep, is there with
# Zebes awake too, so that a randomizer game that wakes Zebes before Samus has taken it does not lose it. On the
# cartridge Zebes never wakes before she has it, and play is the same. By the name each item is remembered by.
EVERY_VERSION_ITEMS = {'morph_ball_exposed_morph_ball'}

# Items the cartridge's room states hold only under a state of the world that a randomizer game holds in every state
# (#4931), as Map Rando's All Items Spawn patch does, on in its default settings, and as the randomizer's logic counts
# on: each is there under its own condition or once the fact of a randomizer game is recorded (StoryEvents.AllItemsSpawn,
# which no game but a randomizer's records). The Wrecked Ship's seven, there only once Phantoon is defeated; the Final
# Missile and the Morph Ball Room's power bombs, only once Zebes is awake; the Pit Room's missiles, only once Samus has
# the Morph Ball and missiles. By the name each item is remembered by.
ALL_ITEMS_SPAWN = {
    'assembly_line_exposed_missile_tank', 'bowling_alley_chozo_reserve_tank', 'bowling_alley_exposed_missile_tank',
    'gravity_suit_chozo_gravity_suit', 'wrecked_ship_east_super_exposed_super_missile_tank',
    'wrecked_ship_energy_tank_exposed_energy_tank', 'wrecked_ship_west_super_exposed_super_missile_tank',
    'final_missile_exposed_missile_tank', 'morph_ball_exposed_power_bomb_tank', 'pit_exposed_missile_tank',
}


# The enemies whose fights keep the room's background: while one is in the room the X-ray scope shows none of the
# room's blocks (the old `AreaBossDefinition.XrayKeepsBackground`, by the definitions that name those bosses).
SIGHT_HIDING_ENEMIES = {'Kraid', 'Crocomire', 'CrocomireTongue', 'PhantoonBody', 'DraygonBody', 'MotherBrainHead'}


# Parts of a room played as rooms of their own, by the room's name: the name the extractor gives the part's layout,
# the room's ways in that lie in it, and the part, in the room's own pixels. A door leads from the rest of the room
# into the part, which the cartridge never shows past the door: the extractor writes the room's layout without it and
# the part's without the rest (EngineAssetWriter.Fills.cs), the room is played in the part's when entered by one of
# its ways in, and what stands in each is there only in its own (#4512).
LAYOUT_PARTS = {
    'GreenBrinstarMainShaft': ('way_down', ('ToItsLeftSide', 'ToEtecoonEnergyTank'), (256, 0, 768, 3072)),
}


def part_layout_of(room: legacy.Room, state: legacy.State) -> str:
    """The layout of the part of a state's room played as a room of its own (LAYOUT_PARTS)."""
    return layout_of(room, state)[:-len('.json')] + '_' + LAYOUT_PARTS[room.name][0] + '.json'


def in_part(room: legacy.Room, at: tuple[int, int]) -> bool:
    """Whether a place in a room lies in its part played as a room of its own (LAYOUT_PARTS)."""
    x, y, width, height = LAYOUT_PARTS[room.name][2]
    return x <= at[0] < x + width and y <= at[1] < y + height


def layout_of(room: legacy.Room, state: legacy.State) -> str:
    """
    The layout of a state: its level as drawn with its set of graphics. One level drawn with two sets, a ship with
    its power off and on, is two layouts.
    """
    return f'rooms/{snake(room.area)}/{snake(state.level)}_in_{snake(state.graphics_set)}.json'


CONDITION = 'res://engine/world/Condition.cs'

# The row of Kraid's room's lower screens, which Samus comes in on.
KRAID_LOWER_ROW = 1


class Context:
    """What a rule that places a room's objects may ask about the room, and the conditions it may build."""

    def __init__(self, generator: 'Generator', scene: Scene, room: legacy.Room, quota: int) -> None:
        self.scene, self.room, self.quota = scene, room, quota
        self.unplaced = generator.unplaced

    def _about(self, kind: int, about: str) -> str:
        return self.scene.resource(CONDITION, {'Kind': str(kind), 'About': quoted(about)})

    def _of(self, kind: int, parts: list[str]) -> str:
        return self.scene.resource(CONDITION, {'Kind': str(kind), 'Parts': self.scene.listed(CONDITION, parts)})

    def fact(self, name: str) -> str:
        return self._about(0, name)

    def gone(self, placed: str) -> str:
        return self._about(3, placed)

    def owns(self, equipment: str) -> str:
        return self._about(2, equipment)

    def killed(self, enemies_killed: int) -> str:
        return self._about(8, str(enemies_killed))

    def entered_at(self, entry_point: str) -> str:
        return self._about(9, entry_point)

    def player_above(self, height: int) -> str:
        return self._about(10, str(height))

    def hurt(self, placed: str) -> str:
        return self._about(11, placed)

    def item_taken(self) -> str:
        return self.scene.resource(CONDITION, {'Kind': '12'})

    def all_of(self, parts: list[str]) -> str:
        return self._of(4, parts)

    def any_of(self, parts: list[str]) -> str:
        return self._of(5, parts)

    def none_of(self, parts: list[str]) -> str:
        return self._of(6, parts)

    def always(self) -> str:
        return self.all_of([])

    def never(self) -> str:
        return self.any_of([])

    def boss(self, which: str) -> str:
        """The boss this room's area calls its "area boss", "area mini boss" or "area torizo"."""
        return AREA_BOSSES[(self.room.area, which)]


class Generator:
    def __init__(self) -> None:
        self.rooms = legacy.rooms()
        self.states = legacy.states()
        self.choices = legacy.state_choices()
        self.doors = legacy.doors()
        self.populations = legacy.enemy_populations()
        self.population_names = legacy.population_names()
        self.quotas = legacy.death_quotas()
        self.scroll_layouts = legacy.scroll_layouts()
        self.scroll_changes = legacy.scroll_changes()
        self.door_setups = legacy.door_setups()
        self.boss_kinds = legacy.boss_kinds()
        self.room_fx = legacy.room_fx()
        self.object_lists = legacy.object_populations()
        # The kinds of enemy no rule places yet, with how many placements of each were passed over.
        self.unplaced: dict[str, int] = {}
        # Where every room's door blocks lie in each of its levels, by exit, as the asset extractor wrote it.
        with open(os.path.join(GODOT, 'assets', 'rooms', 'door_blocks.json'), encoding='utf-8') as source:
            self.door_blocks = json.load(source)['rooms']
        # For each enemy population, the look each of its enemies is drawn in that the cartridge draws in colours of
        # the room's own, as the asset extractor wrote it.
        with open(os.path.join(GODOT, 'assets', 'enemies', 'looks_by_room.json'), encoding='utf-8') as source:
            self.room_looks = json.load(source)['populations']
        # Each layout's blue door caps, as the asset extractor wrote them: a cap is placed at every one (#4507).
        with open(os.path.join(GODOT, 'assets', 'rooms', 'blue_caps.json'), encoding='utf-8') as source:
            self.blue_caps = json.load(source)['layouts']
        self.by_name = {room.name: key for key, room in self.rooms.items()}
        # Each room's doors: the name of each, with the rectangle its blocks cover, in pixels.
        self.room_doors: dict[str, dict[str, tuple[int, int, int, int]]] = {}
        # The blocks an elevator rests on in each room that has one: their rectangle, in pixels.
        self.elevator_rests: dict[str, tuple[int, int, int, int]] = {}
        # A door whose blocks lie in more than one group apart from each other: the rectangles of the groups other
        # than the one at the room's edge, each an exit of its own that leads the same way.
        self.further_door_groups: dict[str, dict[str, list[tuple[int, int, int, int]]]] = {}
        # The doors a room's level has no blocks for, which something of the room makes later, by room.
        self.doors_made_later: dict[str, set[str]] = {}
        for key, room in self.rooms.items():
            levels = self.door_blocks.get(room.name, {})
            default_level = self.states[self.choices[key][0]].level
            blocks = levels.get(default_level) or (next(iter(levels.values())) if levels else {})
            doors = {}
            for door, cells in blocks.items():
                xs, ys = [cell['x'] for cell in cells], [cell['y'] for cell in cells]
                # The blocks an elevator rests on are marked as a door that leads nowhere; the elevator is an object,
                # which is told where they are.
                if door == 'ElevatorPseudoDoor':
                    if len(cells) != (max(xs) - min(xs) + 1) * (max(ys) - min(ys) + 1):
                        raise ValueError(f'The blocks an elevator rests on in {room.name} are not one rectangle')
                    self.elevator_rests[key] = (min(xs) * BLOCK, min(ys) * BLOCK, (max(xs) - min(xs) + 1) * BLOCK, (max(ys) - min(ys) + 1) * BLOCK)
                    continue
                groups = self.door_block_groups(room.name, door, cells)
                doors[door] = groups[0]
                if len(groups) > 1:
                    self.further_door_groups.setdefault(key, {})[door] = groups[1:]
            self.room_doors[key] = doors
        # Mother Brain's way out is a door her death makes: her room's level has no blocks for it until then. It lies
        # in the wall until the patch of her death opens it.
        escape = legacy.mother_brain_escape_door()
        door_x, door_y = escape['block']
        door_blocks = escape['blocks']
        escape_door = escape['door']
        self.room_doors[self.by_name['MotherBrain']][escape_door] = (door_x * BLOCK, door_y * BLOCK, BLOCK, door_blocks * BLOCK)
        self.doors_made_later.setdefault(self.by_name['MotherBrain'], set()).add(escape_door)

    def nearby_music_set(self, key: str) -> str:
        """The set of music the nearest room that names one uses, going outward from `key` through its doors."""
        seen, queue = {key}, [key]
        while queue:
            at = queue.pop(0)
            named = re.search(r'MusicDataSet\.(\w+)', self.states[self.choices[at][0]].music)
            if named and at != key:
                return named.group(1)
            for door in self.room_doors[at]:
                beyond = self.doors[door].to_room
                if beyond not in seen:
                    seen.add(beyond)
                    queue.append(beyond)
        raise ValueError(f'No room within reach of {key} names a set of music.')

    def door_block_groups(self, room_name: str, door: str, cells: list[dict]) -> list[tuple[int, int, int, int]]:
        """The rectangles, in pixels, of a door's blocks: one for each group of blocks that touch each other, the
        group furthest the way the door leads first. The cartridge gives a few doors blocks in more than one place
        (West Ocean, Mt. Everest, the Plasma Spark room), and each place is a way through of its own; one rectangle
        round them all would take in the room between them."""
        left = {(cell['x'], cell['y']) for cell in cells}
        groups: list[set[tuple[int, int]]] = []
        while left:
            stack = [left.pop()]
            group = set(stack)
            while stack:
                x, y = stack.pop()
                for beside in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
                    if beside in left:
                        left.remove(beside)
                        group.add(beside)
                        stack.append(beside)
            groups.append(group)
        rectangles = []
        for group in groups:
            xs, ys = [x for x, _ in group], [y for _, y in group]
            width, height = max(xs) - min(xs) + 1, max(ys) - min(ys) + 1
            if len(group) != width * height:
                raise ValueError(f'A group of the blocks of the door {door} in {room_name} is not a rectangle')
            rectangles.append((min(xs) * BLOCK, min(ys) * BLOCK, width * BLOCK, height * BLOCK))
        if len(rectangles) == 1:
            return rectangles
        definition = self.doors.get(door)
        if definition is None:
            raise ValueError(f'The extracted door blocks name a door the definitions do not have: {door}')
        furthest = {
            'Left': lambda r: (r[0], r[1]), 'Right': lambda r: (-r[0], r[1]),
            'Up': lambda r: (r[1], r[0]), 'Down': lambda r: (-r[1], r[0]),
        }[definition.direction]
        return sorted(rectangles, key=furthest)

    def exit_name(self, room: legacy.Room, door: str) -> str:
        return door[len(room.name):] if door.startswith(room.name) and len(door) > len(room.name) else door

    def arrival_in(self, key: str, door: legacy.Door) -> str | None:
        """The exit of the room `key` that someone coming through `door` arrives at, if it has one."""
        left, top = door.to_screen[0] * SCREEN, door.to_screen[1] * SCREEN
        best, best_distance = None, None
        for name, (x, y, _, _) in self.room_doors[key].items():
            other = self.doors.get(name)
            if other is None or other.direction != OPPOSITE.get(door.direction):
                continue
            distance = abs(x - left) + abs(y - top)
            inside = left <= x < left + SCREEN and top <= y < top + SCREEN
            if inside:
                return self.exit_name(self.rooms[key], name)
            if best_distance is None or distance < best_distance:
                best, best_distance = name, distance
        # A door with none facing it in the screen it leads to arrives at the nearest one that faces it, if any.
        return self.exit_name(self.rooms[key], best) if best else None

    def present_when(self, scene: Scene, room: legacy.Room, key: str, versions: set[int]) -> str | None:
        """
        The condition under which one of the room's versions in `versions` is the one in force, as a Condition
        resource; None when that is every version. Versions are numbered in the order they are tried, the one with no
        condition last.
        """
        script = 'res://engine/world/Condition.cs'
        any_of, none_of, all_of = 5, 6, 4
        expressions = [expression for expression, _ in self.choices[key][1]]
        if versions == set(range(len(expressions) + 1)):
            return None

        def gathered(kind: int, parts: list[str]) -> str:
            return scene.resource(script, {'Kind': str(kind), 'Parts': scene.listed(script, parts)})

        ways = []
        for version in sorted(versions):
            earlier = [condition(scene, room, expression) for expression in expressions[:version]]
            parts = [gathered(none_of, earlier)] if earlier else []
            if version < len(expressions):
                parts.insert(0, condition(scene, room, expressions[version]))
            ways.append(parts[0] if len(parts) == 1 else gathered(all_of, parts))
        return ways[0] if len(ways) == 1 else gathered(any_of, ways)

    def boss_extras(self, ctx: Context, room: legacy.Room, boss: enemies.Placed, links: dict[int, dict[str, object]]) -> list[enemies.Placed]:
        """
        What a boss's room has besides the boss: the encounter that records its defeat, and for Spore Spawn the husk
        it leaves. The boss itself is there only until it is beaten.
        """
        defeated = ctx.fact(boss.boss + '_defeated')
        boss.only_when = ctx.none_of([defeated])
        encounter = enemies.Placed('res://engine/world/objects/boss_encounter/BossEncounter.cs', 'Encounter', {
            'Size': f'Vector2i({room.screens[0] * SCREEN}, {room.screens[1] * SCREEN})',
            'RememberedAs': quoted(boss.boss + '_defeated')}, at=(0, 0), enemy=False)
        links[id(encounter)] = {'Boss': boss}
        extras = [encounter]
        if boss.boss == 'spore_spawn':
            extras.append(enemies.Placed(boss.scene, 'SporeSpawnHusk', {'Husk': 'true'}, at=boss.at, only_when=defeated))
            # Until it dies the view is kept from rising above its chamber: the old code's lowest place for the view's top.
            # In a randomizer game Samus may come in by the door above it, and is let be seen there, as Map Rando's camera
            # fixes have it (#5004).
            lowest = legacy.spore_spawn_lowest_camera_y()
            above = enemies.Placed('res://engine/world/ViewFloor.cs', 'AboveSporeSpawn', {}, at=(0, lowest), enemy=False,
                                   only_when=ctx.none_of([defeated, ctx.fact(objects.RANDOMIZER_GAME_FACT)]))
            links[id(boss)]['ArenaView'] = above
            extras.append(above)
        if boss.boss == 'crocomire':
            # A room where it has been beaten shows its skeleton where the old code lays it.
            extras.append(enemies.Placed(boss.scene, 'CrocomireSkeleton', {'Corpse': 'true'},
                                         at=legacy.crocomire_corpse(), only_when=defeated))
        if boss.boss == 'kraid':
            # A room where it has been beaten places the same scene as what is left of it: sunk and never seen, it
            # takes its sinking's last steps over each time the room is entered, as the old Kraid's body does in its
            # defeated room, and a door's fade in lasts the longer for the count the two share.
            extras.append(enemies.Placed(boss.scene, 'KraidSunk', {
                'Sunk': 'true', 'VictoryMusic': boss.properties['VictoryMusic']}, at=boss.at, only_when=defeated))
            # The old Kraid sets its room's screens as it is set up, and again as it has grown. Each screen it changes
            # is a zone, told its first state as the room is set up and opened by Kraid as it grows. In a randomizer game
            # Samus may come in by its right door, and the lower screens are left as the room has them, as Map Rando's
            # camera fixes leave them (#5004): what tells those their first state is a zone of its own, not there then.
            scrolls = legacy.kraid_scrolls()
            before, after = scrolls['initial'], scrolls['grown']
            told, first = [], []
            for (x, y), state in before.items():
                if after[(x, y)] == 'Closed':
                    raise ValueError('Kraid leaves a screen closed once grown, which a zone told to open cannot say.')
                at_setup = {'ToldAtSetup': enemies.quoted(camera.WORDS[state])}
                grown = {'OpensTo': str(camera.STATES.index(after[(x, y)]))}
                if y == KRAID_LOWER_ROW:
                    first.append(enemies.Placed(camera.ZONE, f'KraidScreen{x}x{y}AtFirst', at_setup, at=(x * SCREEN, y * SCREEN),
                                                enemy=False, only_when=ctx.none_of([defeated, ctx.fact(objects.RANDOMIZER_GAME_FACT)])))
                    at_setup = {}
                told.append(enemies.Placed(camera.ZONE, f'KraidScreen{x}x{y}', {**at_setup, **grown},
                                           at=(x * SCREEN, y * SCREEN), enemy=False, only_when=ctx.none_of([defeated])))
            links[id(boss)]['ToldWhenGrown'] = told
            extras.extend(told + first)
        return extras

    def place_things(self, key: str, scene: Scene, room: legacy.Room) -> None:
        """
        Places the enemies and room objects of every version of the room, each once, present in the versions that
        list it.
        """
        default, conditional = self.choices[key]
        versions = [name for _, name in conditional] + [default]
        # What each version is present under: the default's, nothing.
        expressions: list[str | None] = [expression for expression, _ in conditional] + [None]
        doors_in = [door for door in self.doors.values() if door.to_room == key]
        merged: dict[tuple, tuple[enemies.Placed, set[int], dict[str, object]]] = {}
        # The default version's things come first, in the order it lists them; the order enemies are listed in is the
        # order they act in.
        for version in reversed(range(len(versions))):
            state = self.states[versions[version]]
            things: list[enemies.Placed] = []
            # What each thing names: for each such property, the thing or things it names.
            links: dict[int, dict[str, object]] = {}
            by_index = dict(enemies.places(self.populations[state.enemies], enemies.RULES, self.unplaced))
            # An enemy the cartridge draws in colours of the room's own is drawn in the look this version's enemies are,
            # as is a room object the cartridge drew as one of its enemies.
            looks = self.room_looks.get(self.population_names[state.enemies], {})
            for index, placed in by_index.items():
                look = looks.get(self.populations[state.enemies][index].enemy)
                if look is None:
                    continue
                if not placed.enemy and not placed.takes_look:
                    raise ValueError(f'{key}: the {placed.name} is drawn in a look of the room\'s own, and is placed as no enemy.')
                placed.properties['Look'] = quoted(look)
            ctx = Context(self, scene, room, self.quotas[state.enemies])
            for placed in by_index.values():
                # What the old game steps as an enemy and the Godot game places as a room object still takes its
                # turn among the enemies, before Samus moves.
                if not placed.enemy and placed.scene.endswith('.tscn'):
                    placed.properties.setdefault('TurnsWithEnemies', 'true')
                things.append(placed)
                # A place of the list that places nothing in the Godot room is named by nothing.
                links[id(placed)] = {name: by_index[target] for name, target in placed.refers.items() if target in by_index}
                if placed.until_beaten:
                    placed.only_when = ctx.none_of([ctx.fact(placed.until_beaten + '_defeated')])
                if placed.boss:
                    things.extend(self.boss_extras(ctx, room, placed, links))
                if placed.chozo == 'WreckedShip':
                    placed.properties['WakesWhen'] = ctx.fact('phantoon_defeated')
                elif placed.chozo == 'LowerNorfair':
                    placed.properties.update({'WakesWhen': ctx.owns('space_jump'), 'RecordsFact': quoted(CHOZO_ACID_LOWERED)})
            caps = self.blue_caps[layout_of(room, state)]
            if room.name in LAYOUT_PARTS:
                # Each layout holds the caps of its own doors; the room has all of them.
                caps = caps + self.blue_caps[part_layout_of(room, state)]
            placed_objects = objects.Objects(ctx, self.object_lists[state.objects], doors_in, caps)
            # The cap of the door Samus comes in through stands open and closes behind her: each cap is told the
            # entry point of the door it closes.
            for door in doors_in:
                if door.object_block is None:
                    continue
                entered = self.arrival_in(key, door) or 'From' + door.name
                for thing in placed_objects.placed:
                    if thing.scene.endswith('door_cap/door_cap.tscn') and thing.at == objects.corner(door.object_block):
                        if thing.properties.setdefault('ClosesBehindEntry', quoted(entered)) != quoted(entered):
                            raise ValueError(f'{key}: the cap at {door.object_block} closes behind two ways in, and a cap names one.')
                        # The cartridge makes a closing door only as Samus comes in by its way in. Where the old door
                        # data puts it on another screen than the one she arrives on, it is no door of the room at
                        # all: the cap is there only in a room entered that way. So too where the room's own blocks
                        # hold no door there, one something of the room makes later: Mother Brain's way out has no
                        # shell of its own, and the blocks her death writes are the open door.
                        # A cap whose shell the level's own blocks hold is there however the room is entered.
                        made_later = any(self.exit_name(room, name) == entered for name in self.doors_made_later.get(key, ()))
                        elsewhere = (door.object_block[0] * BLOCK // SCREEN, door.object_block[1] * BLOCK // SCREEN) != door.to_screen
                        if door.object_block not in placed_objects.level_caps and (made_later or elsewhere):
                            thing.only_when = ctx.entered_at(entered)
            things.extend(placed_objects.placed)
            for boss in [thing for thing in things if thing.boss == 'phantoon']:
                # The door of Phantoon's room is drawn shut over its cap while the fight lasts, so the cap is put out
                # of sight: it still stands there, sealed, and takes the shots that meet the door.
                links.setdefault(id(boss), {})['HiddenInFight'] = [thing for thing in placed_objects.placed if thing.name.endswith('Cap')]
            for teller, name, told in placed_objects.tells:
                links.setdefault(id(teller), {})[name] = told
            # The camera's zones, and what opens and closes them: blocks Samus touches, and doors she comes in by.
            entry_points = [(self.arrival_in(key, door) or 'From' + name, door.setup)
                            for name, door in self.doors.items() if door.to_room == key]
            view = camera.Camera(self.scroll_layouts, self.scroll_changes, self.door_setups, room, state,
                                 self.object_lists[state.objects], entry_points)
            things.extend(view.placed)
            for trigger, zone in view.links:
                links[id(trigger)] = {'Target': zone}
            # A door whose setup starts a treadmill starts its belt the way that door has it, once the ship has
            # power: the old treadmill runs only if Phantoon was beaten as it was made.
            for point, setup in entry_points:
                if setup in TREADMILLS:
                    belt = enemies.Placed('res://engine/world/Relay.cs', 'Belt' + TREADMILLS[setup].title(),
                                          {'Rules': 'patches:start:treadmill_' + TREADMILLS[setup]}, at=None, enemy=False, kind='Node')
                    starts = enemies.Placed(camera.TRIGGER, 'BeltStarts' + TREADMILLS[setup].title(), {
                        'AtEntry': quoted(point), 'What': quoted('start'), 'OnlyWhen': ctx.fact('phantoon_defeated')}, at=(0, 0), enemy=False)
                    things += [belt, starts]
                    links[id(starts)] = {'Target': belt}
            # Its liquid and its room effects.
            booster = placed_objects.raises_liquid
            lowers_acid = any(thing.chozo == 'LowerNorfair' for thing in things)
            raises_acid = state.setup == ESCAPE_ACID_SETUP
            shown = fx.things(self.room_fx[state.fx], ctx,
                              lambda door: self.arrival_in(key, self.doors[door]) or 'From' + door,
                              told_speed=SPEED_BOOSTER_LAVA_RISE if booster is not None else CHOZO_ACID_FALL if lowers_acid
                                    else ESCAPE_ACID_RISE if raises_acid
                                    else LAVAQUAKE_START if any(thing.name == 'Lavaquake' for thing in placed_objects.placed) else None)
            # The Wrecked Ship without its power has the haze too, in every room (the owner's, 2026-12-03, #4407).
            unpowered_ship = snake(room.area) == 'wrecked_ship' and 'BossDead' not in (expressions[version] or '')
            if key in LOW_HAZE or unpowered_ship:
                shown.append(enemies.Placed(fx.FOG, 'LowHaze', {
                    'EffectName': quoted('fog'), 'LookFile': quoted('effects/fog.json'), 'Low': 'true'}, at=(0, 0), enemy=False))
            # Water drips where the cartridge drew drips on the ceiling, which the asset extractor takes out of the
            # layout and lists beside it (#4389).
            drips = layout_of(room, state).removesuffix('.json') + '.drips.json'
            if os.path.exists(os.path.join(GODOT, 'assets', drips)):
                shown.append(enemies.Placed(fx.DRIPS, 'DrippingWater', {'DripsFile': quoted(drips)}, at=(0, 0), enemy=False))
            # Each look of lava or acid shows the liquid placed just before it.
            for at, thing in enumerate(shown):
                if thing.scene == fx.HOT_LOOK:
                    liquid = shown[at - 1] if at > 0 else None
                    if liquid is None or liquid.scene != fx.LIQUID:
                        raise ValueError(f'{key}: a look of lava or acid follows no liquid.')
                    links[id(thing)] = {'Liquid': liquid}
            # A hot room's rock glows with the colours its heat colour effects pulse: the glow is shown their colours
            # as the tiles are, and gives off light from every pixel in a colour they change (the experiment of #3999).
            # Effects present under different conditions (by the door come in at) each glow with their own.
            heat: dict[tuple[str | None, str], list[enemies.Placed]] = {}
            for thing in shown:
                if thing.scene == fx.COLOURS and thing.name.endswith(fx.HEAT_COLOURS):
                    heat.setdefault((thing.only_when, 'heat'), []).append(thing)
                elif thing.scene == fx.COLOURS and thing.name == fx.TOURIAN_LIGHTS and room.name != 'MotherBrain':
                    # The red lights of Tourian's halls glow and light the room about them as they throb (#4337).
                    heat.setdefault((thing.only_when, 'lights'), []).append(thing)
                elif thing.scene == fx.COLOURS and thing.name == fx.BEACON_LIGHTS and room.name in fx.BEACON_ROOMS_THROWING:
                    # The statues' hallway's pillars' red lights glow and light the hall about them as they flash (#4337).
                    heat.setdefault((thing.only_when, 'beacons'), []).append(thing)
                elif thing.scene == fx.COLOURS and thing.name == fx.SPORE_HOLES:
                    # Spore Spawn's room's blue star holes glow and throw a soft light as they throb (#4327).
                    heat.setdefault((thing.only_when, 'holes'), []).append(thing)
                elif thing.scene == fx.COLOURS and thing.name in fx.SHINING_COLOURS:
                    # Mother Brain's room's red lights shine, lighting nothing.
                    heat.setdefault((thing.only_when, 'shine'), []).append(thing)
                elif thing.scene == fx.COLOURS and thing.name.rstrip('0123456789') in fx.RED_FLASH_COLOURS:
                    # The escape's red flashes shine red while they show red, lighting nothing.
                    heat.setdefault((thing.only_when, 'red'), []).append(thing)
            for (condition, kind), effects in list(heat.items()):
                name, properties = GLOW_KINDS[kind]
                glow = enemies.Placed(fx.HEAT_GLOW, name, dict(properties), at=(0, 0), enemy=False, only_when=condition)
                shown.append(glow)
                links[id(glow)] = {'GlowsWith': effects}
            if raises_acid:
                # The acid waits low until Samus passes its point, and then rises after the wait what watched for her gave it.
                liquids = [thing for thing in shown if thing.name == 'Liquid' and 'MoveSpeed' in thing.properties]
                if len(liquids) != 1:
                    raise ValueError(f'{key}: the escape sets one liquid rising, and the room has {len(liquids)} that wait to be told.')
                liquids[0].properties['MoveDelay'] = str(ESCAPE_ACID_DELAY)
                passed = sequences.past_point('PastAcidPoint', ESCAPE_ACID_POINT, room, 'rise')
                shown.append(passed)
                links[id(passed)] = {'Target': liquids[0]}
            # Lava and acid that can rise or fall keep their room shaking while they wait and move, and rumble
            # unless the room's quakes are silent.
            if any(thing.name == 'Liquid' and thing.properties.get('TypeFile', '').startswith(('"liquids/lava', '"liquids/acid'))
                   and ('MoveSpeed' in thing.properties or key in BOSS_MOVED_LIQUIDS) for thing in shown):
                shown.append(sequences.sequence('RisingLiquidQuake.cs', 'LiquidQuake', {
                    'StartsWhen': ctx.always(), 'Sound': quoted('enemy_lavaquake'),
                    **({'Silent': 'true'} if key in SILENT_QUAKES else {})}))
            # Lava bubbles while its surface is in the room; acid does not (the old RoomFxTypeDefinitions: only
            # lava's BubblesAmbiently).
            if any(thing.name == 'Liquid' and thing.properties.get('TypeFile') == quoted('liquids/lava.json')
                   and 'LiesBelowRoom' not in thing.properties for thing in shown):
                shown.append(sequences.sequence('LavaBubbling.cs', 'LavaBubbling', {
                    'StartsWhen': ctx.always(), 'Interval': str(LAVA_BUBBLING['interval']),
                    'Sounds': sequences.strings(LAVA_BUBBLING['sounds'])}))
            if lowers_acid:
                # The statue gives the acid its wait as it gives it its speed (ChozoStatueFxData.LoweringDelay).
                for thing in shown:
                    if thing.name == 'Liquid' and thing.properties.get('MoveSpeed') == repr(CHOZO_ACID_FALL):
                        thing.properties['MoveDelay'] = str(CHOZO_ACID_DELAY)
                # The statue has the acid fall, and once it has, the room is entered with the acid already down: the
                # liquid that waits raised is there until then, and one that lies low after.
                waiting = [thing for thing in shown if thing.properties.get('StartsRaised') == 'true']
                if len(waiting) != 1:
                    raise ValueError(f'{key}: the Chozo statue lowers one liquid, and the room has {len(waiting)} that wait raised.')
                raised = waiting[0]
                low = raised.properties['LowSurface']
                settled = dataclasses.replace(
                    raised, properties={name: value for name, value in raised.properties.items()
                                        if name not in ('StartsRaised', 'MoveSpeed', 'MoveDelay')} | {'HighSurface': low})
                lowered = ctx.fact(CHOZO_ACID_LOWERED)
                settled.only_when = lowered if raised.only_when is None else ctx.all_of([raised.only_when, lowered])
                raised.only_when = ctx.none_of([lowered]) if raised.only_when is None else ctx.all_of([raised.only_when, ctx.none_of([lowered])])
                shown.insert(shown.index(raised) + 1, settled)
            things.extend(shown)
            if booster is not None:
                # The item tells the room's lava to rise as its pickup ends, and the lava has its speed from that.
                liquids = [thing for thing in shown if thing.name == 'Liquid']
                if len(liquids) != 1:
                    raise ValueError(f'{key}: the Speed Booster sets one liquid rising, and the room has {len(liquids)}.')
                links.setdefault(id(booster), {})['Tells'] = liquids[0]
                booster.properties['TellsWhat'] = quoted('rise')
            # Its sequences, what they move, and its backdrop.
            by_name: dict[str, enemies.Placed] = {}
            for placed in things:
                by_name.setdefault(placed.name, placed)
            for placed in things:
                if placed.boss == 'botwoon':
                    # The old wall, as it begins to fall, opens the screens it kept the view from; a room where
                    # Botwoon has been beaten never shuts them.
                    opened = legacy.botwoon_opened_screens()
                    zones = [by_name[f'Screen{x}x{y}'] for x, y in opened if f'Screen{x}x{y}' in by_name]
                    for zone in zones:
                        zone.properties['OpensTo'] = str(camera.STATES.index('OpenAlignedToTop'))
                    # A room where Botwoon has been beaten has them open from the start.
                    for x, y in opened:
                        things.append(enemies.Placed(camera.ZONE, f'BotwoonOpened{x}x{y}', {
                            'ToldAtSetup': enemies.quoted(camera.WORDS['OpenAlignedToTop'])},
                            at=(x * SCREEN, y * SCREEN), enemy=False, only_when=ctx.fact('botwoon_defeated')))
                    links[id(placed)]['ToldWhenWallFalls'] = zones
            for placed in things:
                if placed.chozo == 'WreckedShip':
                    # The old statue opens screens of its room to the view as its hand takes her, and shuts and opens
                    # others as it frees her (ChozoStatueBehavior.WakeWreckedShipStatue, FinishWreckedShipChozoSequence).
                    statue = legacy.chozo_statue_screens()

                    def statue_screens(*listed: str) -> list[enemies.Placed]:
                        return [by_name[f'Screen{x}x{y}'] for name in listed for x, y in statue[name]]
                    links[id(placed)]['OpenedAsItTakesHer'] = statue_screens('WakingOpenScreens')
                    links[id(placed)]['OpenedToTopAsItTakesHer'] = statue_screens('WakingTopAlignedScreens')
                    links[id(placed)]['ShutAsItFreesHer'] = statue_screens('ReleaseClosedScreens', 'ReleaseClosedLastScreen')
                    links[id(placed)]['OpenedToTopAsItFreesHer'] = statue_screens('ReleaseTopAlignedScreen')
            for placed in list(things):
                if placed.name == 'BabyMetroid':
                    # The old one shuts two of its room's screens to the view as it wakes, and opens them once it has fed.
                    zones = [enemies.Placed(camera.ZONE, f'BabyMetroidScreen{x}x{y}', {'OpensTo': str(camera.STATES.index('OpenAlignedToTop'))},
                                            at=(x * SCREEN, y * SCREEN), enemy=False)
                             for x, y in legacy.baby_metroid_closing_screens()]
                    things.extend(zones)
                    links[id(placed)]['ToldOfRoom'] = zones
                if placed.boss == 'mother_brain':
                    alive = ctx.none_of([ctx.fact('mother_brain_defeated')])
                    # The turrets of her room, which the old Mother Brain sets up with herself.
                    turrets = legacy.mother_brain_turrets()
                    ways = turrets['ways']
                    for number, (x, y, starts, first, last) in enumerate(turrets['turrets'], 1):
                        things.append(enemies.Placed('res://game/bosses/mother_brain/mother_brain_turret.tscn', f'Turret{number}', {
                            'StartsPointing': str(ways.index(starts)), 'Sweep': f'Vector2i({ways.index(first)}, {ways.index(last)})',
                            'AlwaysActive': 'true'}, at=(x, y), only_when=alive))
                    # The view is shut into her end of the room as Samus is held, once the way back is walled off.
                    shut_x, shut_y = legacy.mother_brain_arena_closed_screen()
                    arena = enemies.Placed(camera.ZONE, f'MotherBrainScreen{shut_x}x{shut_y}', {},
                                           at=(shut_x * SCREEN, shut_y * SCREEN), enemy=False)
                    # The warning of her death is written out, with its second wording; she waits for it.
                    warning = sequences.sequence('TypedWarning.cs', 'EscapeWarning', {
                        'Message': quoted('zebes_time_bomb_warning'), 'Subtitle': quoted('zebes_time_bomb_subtitle')})
                    things.extend([arena, warning])
                    # Her death starts the escape's red flashes in her room, as the old one's does those of them that
                    # recolour the room's own pictures; each waits for her, and the red they show shines (#4341).
                    flashes = [fx.colour_effect(name, ctx) for name in legacy.mother_brain_escape_flashes()
                               if name in fx.ROOM_COLOUR_EFFECTS]
                    if not flashes:
                        raise ValueError("Mother Brain's death starts no red flash of the room's own pictures.")
                    for flash in flashes:
                        flash.properties['StartsActive'] = 'false'
                        flash.only_when = alive
                    name, properties = GLOW_KINDS['red']
                    red = enemies.Placed(fx.HEAT_GLOW, name, dict(properties), at=(0, 0), enemy=False, only_when=alive)
                    things.extend([*flashes, red])
                    links[id(red)] = {'GlowsWith': flashes}
                    links[id(placed)].update({'ToldWhenLocked': [arena], 'ToldWhenEscapeBegins': [warning, *flashes]})
                    placed.properties['EscapeMusic'] = quoted('escape')
            chosen_on = conditional[version][0] if version < len(conditional) else ''
            played = sequences.Sequences(room, state, chosen_on, ctx, by_name, (room_scene(self.rooms['LandingSite']), 'AtZebesArrival'), things)
            # A backdrop some of whose blocks an animation of the room's effect changes steps through its pictures:
            # the assets hold a file of them beside the backdrop, named for the animation, where it has such blocks.
            effect = self.room_fx[state.fx]['default']
            for backdrop in [thing for thing in played.placed if thing.name == 'Backdrop' and 'Picture' in thing.properties]:
                # Where the effect lays the background behind the room, the background is not shown itself but taken
                # from the room's colours, as in the cartridge's waterfall rooms.
                if effect and effect['background_behind']:
                    backdrop.properties['DarkensRoom'] = 'true'
                picture = backdrop.properties['Picture'].strip('"')
                moving = [f'{picture[:-len(".png")]}_{snake(animation)}.json' for animation in (effect['animations'] if effect else [])]
                moving = [file for file in moving
                          if os.path.exists(os.path.join(GODOT, 'assets', file.replace('{graphics}', snake(state.graphics_set))))]
                if len(moving) > 1:
                    raise ValueError(f'{key}: its backdrop is moved by {len(moving)} animations, and a backdrop steps through one set of pictures.')
                if moving:
                    backdrop.properties['MovingFile'] = quoted(moving[0])
                # What lies behind a room the escape flashes red shines red in a flash, as its tiles do (#4283).
                if any(kind == 'red' for (_, kind) in heat):
                    backdrop.properties['GlowsRedAsShown'] = 'true'
            things.extend(played.placed)
            for teller, name, told_things in played.links:
                links.setdefault(id(teller), {})[name] = told_things

            # Two alike in one version are two things; two alike in two versions are one thing in both.
            counts: dict[tuple, int] = {}
            plain: dict[int, tuple] = {}
            for placed in things:
                alike = (placed.scene, placed.name, placed.at, placed.kind, placed.only_when, tuple(sorted(placed.properties.items())))
                counts[alike] = counts.get(alike, 0) + 1
                plain[id(placed)] = alike + (counts[alike],)

            def signature(placed: enemies.Placed) -> tuple:
                named = []
                for name, target in sorted(links.get(id(placed), {}).items()):
                    named.append((name, tuple(signature(one) for one in target) if isinstance(target, list) else signature(target)))
                return plain[id(placed)] + (tuple(named),)

            for placed in things:
                mine = signature(placed)
                if mine not in merged:
                    named = {name: [signature(one) for one in target] if isinstance(target, list) else signature(target)
                             for name, target in links.get(id(placed), {}).items()}
                    merged[mine] = (placed, set(), named)
                merged[mine][1].add(version)

        # The surface's rain comes and goes with the session's weather (#4331): it is present in every version but the
        # escape's, always falls in the version in force before anything is recorded (the beginning), where the
        # cartridge rains, and otherwise falls as the weather has it; with rain's look switched off it shows the
        # cartridge's pictures in the versions the cartridge rains in.
        expressions = [expression for expression, _ in conditional]
        escape = {version for version, expression in enumerate(expressions) if is_escape(expression)}
        beginning = len(expressions)
        everywhere = set(range(len(versions)))
        for placed, present_in, _ in merged.values():
            if placed.scene != fx.RAIN:
                continue
            if beginning not in present_in:
                raise ValueError(f'{key}: it rains, and not in the version in force before anything is recorded.')
            always = scene.resource(CONDITION, {'Kind': '4', 'Parts': scene.listed(CONDITION, [])})
            placed.properties['CartridgeWhen'] = self.present_when(scene, room, key, present_in) or always
            placed.properties['AlwaysWhen'] = self.present_when(scene, room, key, {beginning}) or always
            present_in.clear()
            present_in.update(everywhere - escape)

        # A barrier remembered by one name is one barrier, whatever holds it shut in each version: where the versions
        # differ only in that, it is held shut by each version's condition while that version is in force.
        same_name: dict[tuple, list[tuple]] = {}
        for mine, (placed, _, _) in merged.items():
            if 'RememberedAs' in placed.properties and 'HeldShutBy' in placed.properties:
                same_name.setdefault((placed.scene, placed.at, placed.properties['RememberedAs']), []).append(mine)
        for group in same_name.values():
            if len(group) < 2:
                continue
            ways, everywhere = [], set()
            for mine in group:
                placed, present_in, _ = merged[mine]
                present = self.present_when(scene, room, key, present_in)
                held = placed.properties['HeldShutBy']
                ways.append(held if present is None else scene.resource(CONDITION, {'Kind': '4', 'Parts': scene.listed(CONDITION, [present, held])}))
                everywhere |= present_in
            kept = merged[group[0]]
            kept[0].properties['HeldShutBy'] = scene.resource(CONDITION, {'Kind': '5', 'Parts': scene.listed(CONDITION, ways)})
            kept[1].update(everywhere)
            for mine in group[1:]:
                del merged[mine]

        names = {mine: scene.name(placed.name) for mine, (placed, _, _) in merged.items()}
        for mine, (placed, present_in, named) in merged.items():
            properties = {}
            if placed.at is not None:
                properties['position'] = f'Vector2({placed.at[0]}, {placed.at[1]})'
            for name, value in placed.properties.items():
                if value.startswith('scene:'):
                    value = scene.packed(value[len('scene:'):])
                elif value.startswith('fact:'):
                    value = scene.resource(CONDITION, {'Kind': '0', 'About': quoted(value[len('fact:'):])})
                elif value.startswith('patches:'):
                    # A relay's one rule: the word it hears and the terrain patch it applies, and nothing more.
                    _, hears, patch = value.split(':')
                    rule = 'res://engine/world/RelayRule.cs'
                    value = scene.listed(rule, [scene.resource(rule, {'Hears': quoted(hears), 'AppliesPatch': quoted(patch)})])
                properties[name] = value
            for name, target in named.items():
                if isinstance(target, list):
                    properties[name] = 'Array[NodePath]([' + ', '.join(f'NodePath("../{names[one]}")' for one in target) + '])'
                else:
                    properties[name] = f'NodePath("../{names[target]}")'
            every_version = placed.every_version or placed.properties.get('RememberedAs', '').strip('"') in EVERY_VERSION_ITEMS
            present = None if every_version else self.present_when(scene, room, key, present_in)
            if present is not None and placed.only_when is not None:
                present = scene.resource(CONDITION, {'Kind': '4', 'Parts': scene.listed(CONDITION, [present, placed.only_when])})
            present = present or placed.only_when
            if room.name in LAYOUT_PARTS and placed.at is not None and placed.scene.endswith('.tscn'):
                # What stands in the part played as a room of its own is there only when the room is entered by one of
                # its ways in, and what stands in the rest only otherwise. The camera's zones, what moves them and
                # what is drawn behind the room are the whole room's.
                inside = in_part(room, placed.at)
                ways_in = [scene.resource(CONDITION, {'Kind': '9', 'About': quoted(way)}) for way in LAYOUT_PARTS[room.name][1]]
                if not inside and placed.only_when in ways_in:
                    # Outside the part and there only as the room is entered into it, it is never there: the cap the
                    # cartridge's door data puts on the shaft's far wall as Samus comes into the way down.
                    continue
                side_kind = '5' if inside else '6'
                side = scene.resource(CONDITION, {'Kind': side_kind, 'Parts': scene.listed(CONDITION, ways_in)})
                present = side if present is None else scene.resource(CONDITION, {'Kind': '4', 'Parts': scene.listed(CONDITION, [present, side])})
            if placed.properties.get('RememberedAs', '').strip('"') in ALL_ITEMS_SPAWN:
                if present is None:
                    raise ValueError(f'{room.name}\'s {placed.name} is listed in ALL_ITEMS_SPAWN and is there in every state already')
                spawned = scene.resource(CONDITION, {'Kind': '0', 'About': quoted(objects.RANDOMIZER_GAME_FACT)})
                present = scene.resource(CONDITION, {'Kind': '5', 'Parts': scene.listed(CONDITION, [present, spawned])})
            if present is not None:
                properties['PresentWhen'] = present
            if placed.scene == enemies.ELEVATOR:
                if key not in self.elevator_rests:
                    raise ValueError(f'{room.name} has an elevator and no blocks marked for it to rest on')
                properties['RestsOn'] = 'Rect2i(%d, %d, %d, %d)' % self.elevator_rests[key]
            if placed.scene.endswith('.tscn'):
                scene.node(names[mine], '.', properties, instance=placed.scene)
            else:
                # A script alone, or a plain node that something else moves and shows.
                scene.node(names[mine], '.', properties, script=placed.scene or None, kind=placed.kind)
            for child, script, settings in placed.children:
                scene.node(child, names[mine], settings, script=script)

    def screens_of(self, room: legacy.Room, state: legacy.State) -> dict[str, str]:
        """How each screen of a version lets the view in, and its layout's name where that is an explicit table."""
        screens, layout = camera.screens_of(self.scroll_layouts, room, state)
        if state.setup == sequences.SHAKTOOL_SETUP:
            # Shaktool's room, until its path is cleared, is set up with its first screen open, held to its top, and
            # every other screen of the room closed (ShaktoolObjects.SpawnShaktoolRoomController); the cells past the
            # room's own are its layout's.
            screens = [camera.STATES.index('OpenAlignedToTop')] + [camera.STATES.index('Closed')] * (len(screens) - 1)
        settings = {'Screens': 'PackedInt32Array(' + ', '.join(str(screen) for screen in screens) + ')'}
        if layout:
            settings['ScrollLayout'] = quoted(layout)
        return settings

    def write_room(self, key: str) -> str:
        room = self.rooms[key]
        scene = Scene()
        default, conditional = self.choices[key]

        def sight_of(state: legacy.State) -> dict[str, str]:
            # The scope shows no blocks in a room the old game marks so, nor while one of those bosses is in it.
            hides = room.properties.get('XrayRevealsNoBlocks') == 'true' or any(
                placement.enemy in SIGHT_HIDING_ENEMIES for placement in self.populations[state.enemies])
            return {'HidesBlocksFromSight': 'true'} if hides else {}

        def boss_of(state: legacy.State) -> dict[str, str]:
            # A room is a boss's, beaten or not, when its enemies as the old game lists them include a boss's kind.
            listed = any(placement.enemy in self.boss_kinds for placement in self.populations[state.enemies])
            return {'HasBoss': 'true'} if listed else {}

        def lit_of(expression: str) -> dict[str, str]:
            # Inside the Wrecked Ship, once its power is back with Phantoon beaten, the room is lit: no dark over it
            # (#4274).
            return {'Lit': 'true'} if snake(room.area) == 'wrecked_ship' and 'BossDead' in expression else {}

        versions = []
        base_state = self.states[default]
        for expression, state_name in conditional:
            state = self.states[state_name]
            settings = {
                'When': condition(scene, room, expression),
                'LayoutFile': quoted(layout_of(room, state)),
                **self.screens_of(room, state),
                **music_of(state, self.nearby_music_set(key)),
                **sight_of(state),
                **boss_of(state),
                **lit_of(expression),
            }
            patches = []
            if state.setup in sequences.ESCAPE_PATCHES:
                patches.append(sequences.ESCAPE_PATCHES[state.setup])
            if 'MotherBrainGlassDestroyed' in expression:
                # The glass of Mother Brain's tank, once broken, stays broken.
                patches.append('glass_rim_gone')
            if 'BossDead' in expression:
                beaten = AREA_BOSSES[(room.area, legacy.last_name(legacy.call_arguments(expression)[0]))]
                if beaten in enemies.BEATEN_PATCHES and any(p.enemy in enemies.BOSSES and enemies.BOSSES[p.enemy][1] == beaten
                                                            for p in self.populations[base_state.enemies]):
                    patches += enemies.BEATEN_PATCHES[beaten]
            if patches:
                settings['Patches'] = 'PackedStringArray(' + ', '.join(quoted(patch) for patch in patches) + ')'
            versions.append(scene.resource('res://engine/world/RoomVersion.cs', settings))
        base = self.states[default]
        if room.name in LAYOUT_PARTS:
            if conditional:
                raise ValueError(f'{room.name} is played in a part of its own and has versions of its own; which comes first is not decided.')
            ways_in = [scene.resource(CONDITION, {'Kind': '9', 'About': quoted(way)}) for way in LAYOUT_PARTS[room.name][1]]
            versions.append(scene.resource('res://engine/world/RoomVersion.cs', {
                'When': scene.resource(CONDITION, {'Kind': '5', 'Parts': scene.listed(CONDITION, ways_in)}),
                'LayoutFile': quoted(part_layout_of(room, base)),
                **self.screens_of(room, base),
                **music_of(base, self.nearby_music_set(key)),
                **sight_of(base),
                **boss_of(base),
            }))
        versions.append(scene.resource('res://engine/world/RoomVersion.cs', {
            'LayoutFile': quoted(layout_of(room, base)),
            **self.screens_of(room, base),
            **music_of(base, self.nearby_music_set(key)),
            **sight_of(base),
            **boss_of(base),
        }))
        falling, rising = CAMERA_LEADS[legacy.last_name(room.properties.get('CameraLead', 'RoomCameraLeads.Standard'))]

        room_settings = {
            'Area': quoted(snake(room.area)),
            'MapCell': f'Vector2i({room.map_cell[0]}, {room.map_cell[1]})',
            **({'MapCells': 'Array[Vector2i]([' + ', '.join(f'Vector2i({x}, {y})' for x, y in self.shapes[key]) + '])'} if self.shapes[key] else {}),
            'Versions': scene.listed('res://engine/world/RoomVersion.cs', versions),
            'PlayerInView': f'Vector2i({PLAYER_IN_VIEW[0]}, {PLAYER_IN_VIEW[1]})',
            'ViewAboveWhileRising': str(rising),
            'ViewAboveOtherwise': str(falling),
        }
        if room.area in FROZEN_UPDATES:
            room_settings['StatusUpdates'] = 'Dictionary[String, int]({"frozen": %d})' % FROZEN_UPDATES[room.area]
        if room.name in HIDES_BELOW_VIEW_REST:
            room_settings['HidesBelowViewRest'] = 'true'
        if room.name in PRIORITY_SCREENS:
            room_settings['PriorityScreens'] = 'Array[Vector2i]([' + ', '.join(f'Vector2i({x}, {y})' for x, y in PRIORITY_SCREENS[room.name]) + '])'
        scene.node(room.name, None, room_settings, script='res://engine/world/Room.cs')
        terrain = {'LayoutFile': quoted(layout_of(room, base))}
        layouts = sorted({layout_of(room, self.states[name]) for _, name in conditional} | {layout_of(room, base)})
        statues = fx.lit_through(GODOT, layouts)
        if statues:
            terrain['LitThrough'] = 'PackedStringArray(' + ', '.join(quoted(picture) for picture in statues) + ')'
        glass = fx.light_passes(GODOT, layouts)
        if glass:
            terrain['LightPasses'] = 'PackedStringArray(' + ', '.join(quoted(picture) for picture in glass) + ')'
        scene.node('Terrain', '.', terrain, script='res://engine/world/Terrain.cs')
        for name, (column, row), opener in SCREENS_CLOSED_TO_DISPLAY.get(room.name, []):
            scene.node(name, '.', {'position': f'Vector2({column * 256}, {row * 256})'}, script='res://engine/world/ScreenClosedToDisplay.cs')
            x, y, width, height = opener
            scene.node(f'{name}Reached', '.', {
                'position': f'Vector2({x}, {y})', 'Size': f'Vector2i({width}, {height})', 'Target': f'NodePath("../{name}")',
                'What': quoted('open'),
            }, script='res://engine/world/Trigger.cs')
        for column, row in SCREENS_SHOWN_TO_DISPLAY.get(room.name, []):
            scene.node(f'ShownToDisplay{column}x{row}', '.', {'position': f'Vector2({column * 256}, {row * 256})'},
                       script='res://engine/world/ScreenShownToDisplay.cs')
        for name, hides, reveals in HIDDEN_AREAS.get(room.name, []):
            scene.node(name, '.', {
                'RememberedAs': quoted(f'{snake(room.name)}_{snake(name)}'),
                'Hides': rects(hides),
                'Reveals': rects(reveals),
                **hidden_area_cover(name),
                **({'RevealedWhen': scene.resource('res://engine/world/Condition.cs', {
                    'Kind': '0', 'About': quoted(HIDDEN_AREAS_REVEALED_BY[name])})} if name in HIDDEN_AREAS_REVEALED_BY else {}),
            }, script='res://engine/world/objects/hidden_area/HiddenArea.cs')

        entries: list[tuple[str, int, int]] = []
        for name, (x, y, width, height) in self.room_doors[key].items():
            door = self.doors.get(name)
            if door is None:
                raise ValueError(f'The extracted door blocks name a door the definitions do not have: {name}')
            target_key = door.to_room
            target = self.rooms[target_key]
            arrives_at = self.arrival_in(target_key, door)
            if arrives_at is None:
                # Nothing faces this door where it leads: it arrives at a marker of its own there.
                arrives_at = 'From' + name
                self.markers.setdefault(target_key, []).append((arrives_at, door))
            # A door into another area exchanges the explored maps the cartridge keeps unless it says it does not; a
            # door within an area exchanges nothing, and one the cartridge has exchange there could not be written.
            between_areas = room.area != target.area
            if door.exchanges_maps and not between_areas:
                raise ValueError(f'The door {name} exchanges explored maps within the area {room.area}, which a door of the Godot game cannot say.')
            across = door.direction in ('Left', 'Right')
            # Someone arriving at this exit comes the other way through it, and is put just inside the room.
            if across:
                offset_x = ARRIVAL_INSET if door.direction == 'Left' else width - ARRIVAL_INSET
                offset_y = height - ARRIVAL_ABOVE_SILL
            else:
                offset_x = width // 2
                offset_y = ARRIVAL_INSET if door.direction == 'Up' else height - ARRIVAL_INSET
            # Each fact is the door's own side's: how Samus arrives through it is the door that arrives here's to say,
            # and a passage finds the screen she arrives in from where she is put.
            arriving = self.arriving.get((key, self.exit_name(room, name)))
            exit_settings = {
                'position': f'Vector2({x}, {y})',
                'Size': f'Vector2i({width}, {height})',
                'LeadsToRoom': quoted(room_scene(target)),
                'LeadsToExit': quoted(arrives_at),
                'ArrivalOffset': f'Vector2i({offset_x}, {offset_y})',
                'Travel': str(DOOR_WAYS.index(door.direction)),
                **({'SamusStep': repr(samus_step(arriving))} if arriving is not None else {}),
                **({'ShowsTilesThrough': 'false'} if shows_only_what_stands_in_it(room) else {}),
                **({'ExchangesExploredMaps': 'false'} if between_areas and not door.exchanges_maps else {}),
            }
            scene.node(self.exit_name(room, name), '.', exit_settings, script='res://game/rooms/doors/Door.cs')
            entries.append((name, x, y))
            # The door's blocks that lie apart from its own doorway are ways through of their own, to the same place.
            for further_x, further_y, further_width, further_height in self.further_door_groups.get(key, {}).get(name, []):
                scene.node(f'{self.exit_name(room, name)}At{further_x // BLOCK}x{further_y // BLOCK}', '.', {
                    **exit_settings,
                    'position': f'Vector2({further_x}, {further_y})',
                    'Size': f'Vector2i({further_width}, {further_height})',
                    'ArrivalOffset': f'Vector2i({further_width // 2}, {further_height // 2})',
                }, script='res://game/rooms/doors/Door.cs')

        self.place_things(key, scene, room)
        self.scenes[key] = scene
        return room_scene(room)

    def map_shapes(self) -> dict[str, list[tuple[int, int]]]:
        """
        The cells of its area's map that are each room's own, from the room's top-left cell: a cell within the
        rectangles of several rooms is the one's whose screen there is the most open, and a cell within none, or open
        in none, as an elevator's shaft or a tube between rooms is, is the nearest room's that has a cell beside it, or
        failing that the room's with the nearest cell.
        A room whose every cell another holds as its twin does (the bridge over the Moat, the east of the Pants Room)
        has none of its own.
        """
        openness: dict[str, collections.Counter] = {}
        for key, room in self.rooms.items():
            default, _ = self.choices[key]
            with open(os.path.join(GODOT, 'assets', layout_of(room, self.states[default])), encoding='utf-8') as file:
                layout = json.load(file)
            kinds = {letter: tile['kind'] for letter, tile in layout['tiles'].items()}
            open_tiles = collections.Counter()
            for y, row in enumerate(layout['rows']):
                for x, letter in enumerate(row):
                    if kinds.get(letter) != 'solid':
                        open_tiles[(x // 16, y // 16)] += 1
            openness[key] = open_tiles
        shapes: dict[str, list[tuple[int, int]]] = {key: [] for key in self.rooms}
        for path in sorted(glob.glob(os.path.join(GODOT, 'assets', 'areas', '*.json'))):
            with open(path, encoding='utf-8') as file:
                area = json.load(file)
            keys = [key for key, room in self.rooms.items() if snake(room.area) == area['name']]
            cells = sorted((cell['column'], cell['row']) for cell in area['cells'])
            owner: dict[tuple[int, int], str] = {}
            for cell in cells:
                scored = []
                for key in keys:
                    room = self.rooms[key]
                    (x, y), (w, h) = room.map_cell, room.screens
                    if x <= cell[0] < x + w and y <= cell[1] < y + h:
                        scored.append((openness[key][(cell[0] - x, cell[1] - y)], key))
                scored.sort(key=lambda each: (-each[0], each[1]))
                if scored and scored[0][0] > 0:
                    owner[cell] = scored[0][1]
            # The rest go to the nearest room with a cell beside them, a step at a time, up and down first.
            left = [cell for cell in cells if cell not in owner]
            while left:
                taken = []
                for cell in left:
                    for dx, dy in ((0, -1), (0, 1), (-1, 0), (1, 0)):
                        beside = (cell[0] + dx, cell[1] + dy)
                        if beside in owner:
                            taken.append((cell, owner[beside]))
                            break
                if not taken:
                    # A cell that lies beside no room at all goes to the room with the nearest cell.
                    cell = left[0]
                    nearest = min(owner, key=lambda other: (abs(other[0] - cell[0]) + abs(other[1] - cell[1]), other))
                    taken.append((cell, owner[nearest]))
                for cell, key in taken:
                    owner[cell] = key
                left = [cell for cell in left if cell not in owner]
            for cell, key in owner.items():
                x, y = self.rooms[key].map_cell
                shapes[key].append((cell[0] - x, cell[1] - y))
        return {key: sorted(cells) for key, cells in shapes.items()}

    def arrivals(self) -> dict[tuple[str, str], legacy.Door]:
        """A door arriving at each place a passage arrives at, by the room and the place's name there."""
        found: dict[tuple[str, str], legacy.Door] = {}
        for key in self.rooms:
            for name in self.room_doors[key]:
                door = self.doors.get(name)
                if door is None:
                    continue
                place = (door.to_room, self.arrival_in(door.to_room, door) or 'From' + name)
                earlier = found.get(place)
                if earlier is not None and samus_step(earlier) != samus_step(door):
                    raise ValueError(f'The doors {name} and the one before it arrive at {place} at different paces, which the door there cannot say.')
                found[place] = door
        return found

    def run(self) -> None:
        self.scenes: dict[str, Scene] = {}
        self.markers: dict[str, list[tuple[str, legacy.Door]]] = {}
        self.arriving = self.arrivals()
        self.shapes = self.map_shapes()
        paths = [self.write_room(key) for key in self.rooms]
        for key, markers in self.markers.items():
            for name, door in markers:
                x = door.to_screen[0] * SCREEN + SCREEN // 2
                y = door.to_screen[1] * SCREEN + SCREEN // 2
                # The foot of a one-way passage, as of a sand fall: a door with no region that leads nowhere, a way in
                # alone, which says how Samus arrives through it.
                self.scenes[key].node(name, '.', {
                    'position': f'Vector2({x}, {y})',
                    'Size': 'Vector2i(0, 0)',
                    'Travel': str(DOOR_WAYS.index(OPPOSITE[door.direction])),
                    'SamusStep': repr(samus_step(door)),
                    **({'ShowsTilesThrough': 'false'} if shows_only_what_stands_in_it(self.rooms[key]) else {}),
                }, script='res://game/rooms/doors/Door.cs')
        for station, (door, (x, y), (view_x, view_y)) in legacy.load_stations().items():
            # The Ceres elevator sets her down from the top of its shaft.
            if station == 'CeresElevator':
                y = 0
            # Play that begins at one of these puts the view where the cartridge's table of them does.
            self.scenes[self.doors[door].to_room].node(
                'At' + station, '.',
                {'position': f'Vector2({x}, {y})', 'PlacesView': 'true', 'ViewAt': f'Vector2i({view_x}, {view_y})'},
                script='res://engine/world/EntryPoint.cs', kind='Marker2D')
        for key, scene in self.scenes.items():
            path = os.path.join(GODOT, room_scene(self.rooms[key])[len('res://'):])
            os.makedirs(os.path.dirname(path), exist_ok=True)
            with open(path, 'w', encoding='utf-8', newline='\n') as output:
                output.write(scene.text())
        exits = sum(len(doors) for doors in self.room_doors.values())
        ways_in = sum(len(markers) for markers in self.markers.values())
        print(f'{len(paths)} rooms written, with {exits} exits and {ways_in} ways in alone')
        if self.unplaced:
            print('not placed yet: ' + ', '.join(f'{kind} x{count}' for kind, count in sorted(self.unplaced.items())))
        self.write_definition(sorted(paths))
        self.write_item_locations()

    def write_item_locations(self) -> None:
        """Lists every place an item lies, by the name it is remembered taken under, for the game's tester's assists."""
        path = os.path.join(GODOT, 'game', 'data', 'ItemLocations.cs')
        lines = [
            '// Written by tools/godot-rooms/generate_rooms.py from the items placed in the rooms. Do not edit.',
            'namespace Game.Data;',
            '',
            '/// <summary>Every place an item lies in this game\'s rooms, by the name its room remembers it taken under.</summary>',
            'public static class ItemLocations',
            '{',
            '    /// <summary>Every one of them.</summary>',
            '    public static IReadOnlyList<string> All { get; } =',
            '    [',
            *[f'        "{name}",' for name in sorted(objects.ITEM_LOCATIONS)],
            '    ];',
            '}',
        ]
        with open(path, 'w', encoding='utf-8', newline='\n') as output:
            output.write('\n'.join(lines) + '\n')

    def write_definition(self, paths: list[str]) -> None:
        """Lists the rooms in the game's definition, and names where a new game begins."""
        path = os.path.join(GODOT, 'game', 'game_definition.tres')
        with open(path, encoding='utf-8') as source:
            lines = [line for line in source.read().split('\n')
                     if not line.startswith(('Rooms = ', 'FirstRoom = ', 'FirstEntryPoint = '))]
        while lines and not lines[-1]:
            lines.pop()
        lines.append('FirstRoom = ' + quoted(room_scene(self.rooms['CeresElevator'])))
        lines.append('FirstEntryPoint = "AtCeresElevator"')
        lines.append('Rooms = PackedStringArray(' + ', '.join(quoted(scene) for scene in paths) + ')')
        with open(path, 'w', encoding='utf-8', newline='\n') as output:
            output.write('\n'.join(lines) + '\n')


if __name__ == '__main__':
    Generator().run()
