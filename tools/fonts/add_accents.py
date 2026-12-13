"""Adds the accented capitals of the western languages, and the stops either lacks, to the Godot game's own two fonts (#4834).

The options menu and the other screens of the Godot game's own draw their words in godot/game/fonts'
super-metroid-snes.ttf and super-metroid-large-snes.ttf, FontStruct fonts of square bricks a pixel each. Each accented
capital is made of the font's own letter and a mark, by the rules the asset extractor completes the cartridge's
letterings by (extractor/SuperMetroid.AssetExtraction.Rebirth/LetteringCompletion.cs): a mark of two rows where three
lie clear above the letter within the font's height, else of one row, the letter made shorter to leave the mark and a
row between clear; the cedilla below; a mark as wide a stroke as the font's letters. A font without an apostrophe gets the
top two rows of its exclamation mark, and one without a colon its full stop and the full stop again half a capital
higher. One without a slash gets a diagonal of its stroke across its capital E's height and width, rising to the right,
and one without an underscore its E's bottom bar: a GitHub repository is typed and named with them on the page of mods
(#4860). One without square brackets gets, for an opening one, its E's upright stroke and its top and bottom bars cut
to three strokes wide, and the same turned about for a closing one: the page of mods shows a mod's game versions as
NuGet writes a range of them (#4860). One without an upward arrow gets a shaft of its stroke up the middle of its E's
box and a head widening a pixel each side a row from the top to its E's width: the page of mods marks a mod with a
newer version so (#4904). A character the font already has is left as it is, so the tool may be run again.

    python tools/fonts/add_accents.py        (from the root of the working tree)
"""
import functools
import math
import os
import sys
from collections import Counter

from fontTools.pens.basePen import BasePen
from fontTools.pens.ttGlyphPen import TTGlyphPen
from fontTools.ttLib import TTFont

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
FONTS = ['godot/game/fonts/super-metroid-snes/super-metroid-snes.ttf', 'godot/game/fonts/super-metroid-large-snes/super-metroid-large-snes.ttf']

ACCENTED = [
    ('À', 'A', 'grave'), ('Á', 'A', 'acute'), ('Â', 'A', 'circumflex'), ('Ã', 'A', 'tilde'), ('Ä', 'A', 'diaeresis'),
    ('Ç', 'C', 'cedilla'),
    ('È', 'E', 'grave'), ('É', 'E', 'acute'), ('Ê', 'E', 'circumflex'), ('Ë', 'E', 'diaeresis'),
    ('Ì', 'I', 'grave'), ('Í', 'I', 'acute'), ('Î', 'I', 'circumflex'), ('Ï', 'I', 'diaeresis'),
    ('Ñ', 'N', 'tilde'),
    ('Ò', 'O', 'grave'), ('Ó', 'O', 'acute'), ('Ô', 'O', 'circumflex'), ('Õ', 'O', 'tilde'), ('Ö', 'O', 'diaeresis'),
    ('Ù', 'U', 'grave'), ('Ú', 'U', 'acute'), ('Û', 'U', 'circumflex'), ('Ü', 'U', 'diaeresis'),
    ('Ý', 'Y', 'acute'),
]

# Each mark's pixels, two rows high and one: a step across from the letter's middle, a stroke wide, and its row.
MARKS = {
    'grave': ([(-1, 0), (0, 1)], [(-1, 0)]),
    'acute': ([(1, 0), (0, 1)], [(1, 0)]),
    'circumflex': ([(0, 0), (-1, 1), (1, 1)], [(0, 0)]),
    'tilde': ([(0, 0), (1, 0), (-1, 1), (0, 1)], [(-1, 0), (0, 0), (1, 0)]),
    'diaeresis': ([(-1, 0), (1, 0)], [(-1, 0), (1, 0)]),
    'cedilla': ([(0, 0), (-1, 1)], [(0, 0)]),
}


class Outline(BasePen):
    """A glyph's contours as polygons."""

    def __init__(self, glyphs):
        super().__init__(glyphs)
        self.contours, self._points = [], []

    def _moveTo(self, point):
        self._points = [point]

    def _lineTo(self, point):
        self._points.append(point)

    def _curveToOne(self, *points):
        self._points.append(points[-1])

    _qCurveToOne = _curveToOne

    def _closePath(self):
        self.contours.append(self._points)
        self._points = []

    _endPath = _closePath


def inside(contours, x, y):
    winding = 0
    for contour in contours:
        for index, (x0, y0) in enumerate(contour):
            x1, y1 = contour[(index + 1) % len(contour)]
            side = (x1 - x0) * (y - y0) - (x - x0) * (y1 - y0)
            if y0 <= y < y1 and side > 0:
                winding += 1
            elif y1 <= y < y0 and side < 0:
                winding -= 1
    return winding != 0


def kept_rows(rows, height):
    """Which rows keep a letter `height` rows high: as the extractor's Shape.Rows chooses them."""
    kept = list(range(len(rows)))
    while len(kept) > height:
        middle = (len(kept) - 1) / 2
        order = sorted(range(1, max(0, len(kept) - 2) + 1), key=lambda at: (abs(at - middle), at))
        same = [at for at in order if rows[kept[at]] == rows[kept[at - 1]]]
        kept.pop(same[0] if same else (order[0] if order else len(kept) - 1))
    return kept


def main():
    for path in FONTS:
        font = TTFont(os.path.join(ROOT, path))
        glyphs, cmap = font.getGlyphSet(), font.getBestCmap()
        # A brick is the greatest measure the capitals' outlines and advances share: a pixel.
        capitals = [cmap[ord(letter)] for letter in 'ABCDEFGHIJKLMNOPQRSTUVWXYZ']
        brick = functools.reduce(math.gcd, [abs(round(v)) for name in capitals for c in outline_of(glyphs, name).contours for p in c for v in p if round(v)]
                                 + [font['hmtx'][name][0] for name in capitals])
        ascent = font['hhea'].ascent // brick
        descent = -font['hhea'].descent // brick

        def pixels(name):
            contours = outline_of(glyphs, name).contours
            advance = font['hmtx'][name][0] // brick
            return {(x, row) for row in range(ascent + descent) for x in range(advance)
                    if inside(contours, (x + 0.5) * brick, (ascent - row - 0.5) * brick)}

        runs = Counter()
        for letter in 'ABCDEFGHIJKLMNOPQRSTUVWXYZ':
            drawn = pixels(cmap[ord(letter)])
            for row in {row for _, row in drawn}:
                run = 0
                for x in range(-1, 20):
                    if (x, row) in drawn:
                        run += 1
                    elif run:
                        runs[run] += 1
                        run = 0
        stroke = min(2, max(1, runs.most_common(1)[0][0]))
        added = []
        for accented, letter, mark in ACCENTED:
            if ord(accented) in cmap:
                continue
            base = cmap[ord(letter)]
            drawn = pixels(base)
            top, bottom = min(row for _, row in drawn), max(row for _, row in drawn)
            left, right = min(x for x, _ in drawn), max(x for x, _ in drawn)
            rows = [''.join('#' if (x, row) in drawn else '.' for x in range(left, right + 1)) for row in range(top, bottom + 1)]
            if mark == 'cedilla':
                below = ascent + descent - 1 - bottom
                if below < 1:
                    keep = kept_rows(rows, len(rows) - 1)
                    drawn = {(x, top + index) for index, at in enumerate(keep) for x in range(left, right + 1) if rows[at][x - left] == '#'}
                    bottom -= 1
                    below = 1
                shape, first = (MARKS[mark][0] if below >= 2 else MARKS[mark][1]), bottom + 1
            else:
                tall = top >= 3 and mark != 'diaeresis'
                need = 3 if tall else 2
                if top < need:
                    by = need - top
                    keep = kept_rows(rows, len(rows) - by)
                    drawn = {(x, top + by + index) for index, at in enumerate(keep) for x in range(left, right + 1) if rows[at][x - left] == '#'}
                    top = need
                shape, first = (MARKS[mark][0] if tall else MARKS[mark][1]), top - need
            middle = left + (right - left) // 2 - (stroke - 1) // 2
            for across, row in shape:
                for wide in range(stroke):
                    drawn.add((middle + across * stroke + wide, first + row))
            pen = TTGlyphPen(glyphs)
            for x, row in sorted(drawn):
                x0, y0 = x * brick, (ascent - row - 1) * brick
                pen.moveTo((x0, y0))
                pen.lineTo((x0, y0 + brick))
                pen.lineTo((x0 + brick, y0 + brick))
                pen.lineTo((x0 + brick, y0))
                pen.closePath()
            name = f'uni{ord(accented):04X}'
            font['glyf'].glyphs[name] = pen.glyph()
            font['hmtx'][name] = (font['hmtx'][base][0], min(x for x, _ in drawn) * brick)
            for table in font['cmap'].tables:
                if table.isUnicode():
                    table.cmap[ord(accented)] = name
            added.append(name)
        capital = max(row for _, row in pixels(cmap[ord('E')])) - min(row for _, row in pixels(cmap[ord('E')])) + 1
        stops = []
        if ord("'") not in cmap and ord('!') in cmap:
            mark = pixels(cmap[ord('!')])
            top = min(row for _, row in mark)
            stops.append(("'", '!', {(x, row) for x, row in mark if row < top + 2}))
        if ord(':') not in cmap and ord('.') in cmap:
            stop = pixels(cmap[ord('.')])
            stops.append((':', '.', stop | {(x, row - (capital + 1) // 2) for x, row in stop}))
        letter_e = pixels(cmap[ord('E')])
        e_top, e_bottom = min(row for _, row in letter_e), max(row for _, row in letter_e)
        e_left, e_right = min(x for x, _ in letter_e), max(x for x, _ in letter_e)
        if ord('/') not in cmap:
            span = max(1, e_bottom - e_top)
            slash = {(e_left + (e_bottom - row) * (e_right - e_left - (stroke - 1)) // span + wide, row)
                     for row in range(e_top, e_bottom + 1) for wide in range(stroke)}
            stops.append(('/', 'E', slash))
        if ord('_') not in cmap:
            stops.append(('_', 'E', {(x, row) for x, row in letter_e if row == e_bottom}))
        if ord('[') not in cmap or ord(']') not in cmap:
            # E's upright is its leftmost stroke; its top and bottom bars are the rows of its top and bottom half that
            # reach its right edge.
            middle = (e_top + e_bottom) / 2
            reach = {row for x, row in letter_e if x == e_right}
            bars = {row for row in reach if row < middle} | {row for row in reach if row > middle}
            wide = 3 * stroke
            opening = {(x, row) for x, row in letter_e if x < e_left + stroke} | {(x, row) for row in bars for x in range(e_left, e_left + wide)}
            if ord('[') not in cmap:
                stops.append(('[', 'E', opening))
            if ord(']') not in cmap:
                stops.append((']', 'E', {(e_left + wide - 1 - (x - e_left), row) for x, row in opening}))
        if ord('↑') not in cmap:
            # An upward arrow in E's box: a shaft of its stroke up the middle, and a head from its top whose rows widen a
            # pixel each side a row, to E's width.
            middle = e_left + (e_right - e_left) // 2 - (stroke - 1) // 2
            arrow = {(middle + wide, row) for row in range(e_top, e_bottom + 1) for wide in range(stroke)}
            for row in range(e_top, e_bottom + 1):
                spread = row - e_top
                if middle - spread < e_left or middle + stroke - 1 + spread > e_right:
                    break
                arrow |= {(x, row) for x in range(middle - spread, middle + stroke + spread)}
            stops.append(('↑', 'E', arrow))
        for character, base, drawn in stops:
            pen = TTGlyphPen(glyphs)
            for x, row in sorted(drawn):
                x0, y0 = x * brick, (ascent - row - 1) * brick
                pen.moveTo((x0, y0))
                pen.lineTo((x0, y0 + brick))
                pen.lineTo((x0 + brick, y0 + brick))
                pen.lineTo((x0 + brick, y0))
                pen.closePath()
            name = f'uni{ord(character):04X}'
            font['glyf'].glyphs[name] = pen.glyph()
            font['hmtx'][name] = (font['hmtx'][cmap[ord(base)]][0], min(x for x, _ in drawn) * brick)
            for table in font['cmap'].tables:
                if table.isUnicode():
                    table.cmap[ord(character)] = name
            added.append(name)
        order = font.getGlyphOrder() + added
        font.setGlyphOrder(order)
        font['glyf'].setGlyphOrder(order)
        font.save(os.path.join(ROOT, path))
        print(f'{path}: {len(added)} characters added, a stroke {stroke} wide')


def outline_of(glyphs, name):
    outline = Outline(glyphs)
    glyphs[name].draw(outline)
    return outline


if __name__ == '__main__':
    sys.exit(main())
