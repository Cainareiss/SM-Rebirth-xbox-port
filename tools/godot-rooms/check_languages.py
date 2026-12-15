"""Checks every language the made assets offer against the English (#4834): the same names, the same placeholders, and
words every lettering that draws them can draw.

A language is a file of the assets' languages folder. Each must have exactly the names the English file has, and under
each name the same placeholders in braces, which the game fills. Every character of every language's words must be one
the lettering that draws them has (a space always is): the lettering a data file places them in ("words" beside
"lettering"), or, for words the game's code draws, the lettering their kind is drawn in (KINDS below), or the font of the
Godot game's own menus. It prints each problem, naming the language, the words and the character, and how much wider
than the English a language's words laid at the cartridge's places from their left are, for their layouts to be looked at
(words the cartridge laid in the middle of something keep their middle).

    python tools/godot-rooms/check_languages.py [assets folder]     (prints "0 problems"; the worktree's godot/assets by default)
"""
import glob
import json
import os
import re
import sys

from fontTools.ttLib import TTFont

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
MENU_FONTS = ['godot/game/fonts/super-metroid-snes/super-metroid-snes.ttf', 'godot/game/fonts/super-metroid-large-snes/super-metroid-large-snes.ttf']
# The font both menu fonts fall back on: the flags beside the languages' names (#4870).
MENU_FALLBACKS = ['godot/game/fonts/noto-color-emoji-flags/noto-color-emoji-flags.ttf']

# The letterings the words the game's code draws are drawn in, by what their names begin or end with.
KINDS = [
    (re.compile(r'_title$'), ['messages/lettering/title_font.json']),
    (re.compile(r'_(description|controls.*|cartridge)$|_completed$|_confirmation$|^message_'), ['messages/lettering/text_font.json']),
    (re.compile(r'^intro_(?!first_card|space_colony)'), ['cinematics/intro/narration_font.json']),
    (re.compile(r'^intro_space_colony$'), ['cinematics/intro/caption_font.json']),
    (re.compile(r'^ceres_self_destruct_warning$'), ['text/typed/ceres_self_destruct_warning_font.json']),
    (re.compile(r'^zebes_time_bomb_warning$'), ['text/typed/zebes_time_bomb_warning_font.json']),
    (re.compile(r'^ending_clear_time$'), ['cinematics/ending/clear_time_font.json']),
    (re.compile(r'^ending_(completed_successfully|operation_was)$'), ['cinematics/ending/completion_font.json']),
    (re.compile(r'^ending_final_message$'), ['cinematics/ending/final_large_font.json']),
    (re.compile(r'^ending_item_percentage$'), ['cinematics/ending/percentage_small_font.json']),
    (re.compile(r'^file_select_[abc]$'), ['menus/lettering/small_0.json']),
]

# The words of the Godot game's own screens, drawn in its menus' fonts.
MENU_WORDS = re.compile(r'^(menu|mapping|setup|difficulty|randomizer|import|title_menu|touch|glitch|mods)_|^language(_flag)?$')

# Words no lettering draws: what a language says of itself, and the pause screen's CONFIG, in a font of the game's own.
UNDRAWN = {'cartridge_language', 'locale', 'pause_config'}

# The words of the setup that has the assets made, drawn in Godot's own font before there are any assets (#4834), and
# those of a diagnostic run (#4907) and of the shaders drawn before play (#4951, #4970), drawn in it too.
SETUP_WORDS = re.compile(r'^(assets|diagnostic|shaders?)_')


def placeholders(words):
    return sorted(re.findall(r'\{[a-z_]+\}', words))


def drawn(words):
    """The characters of words that a lettering draws: not their placeholders or line breaks."""
    return set(re.sub(r'\{[a-z_]+\}', '', words)) - {'\n', ' '}


def main():
    assets = sys.argv[1] if len(sys.argv) > 1 else os.path.join(ROOT, 'godot', 'assets')
    languages = {os.path.splitext(os.path.basename(path))[0]: json.load(open(path, encoding='utf-8'))
                 for path in glob.glob(os.path.join(assets, 'languages', '*.json'))}
    english = languages['english']
    problems = []

    letterings = {}

    def lettering(file):
        if file not in letterings:
            data = json.load(open(os.path.join(assets, file), encoding='utf-8'))
            widths = data.get('widths') or [data['cell']['width']] * len(data['characters'])
            letterings[file] = dict(zip(data['characters'], widths))
        return letterings[file]

    # Where the data places each name's words, in which lettering: under a key named for one of the cartridge's languages,
    # only for the languages laid out as it (their "cartridge_language").
    placed = {}
    left_aligned = set()

    def walk(value, layout=None):
        if isinstance(value, dict):
            if isinstance(value.get('words'), str) and isinstance(value.get('lettering'), str):
                placed.setdefault(value['words'], set()).add((value['lettering'], layout))
                if not value.get('centred'):
                    left_aligned.add(value['words'])
            for key, inner in value.items():
                walk(inner, key if key in ('english', 'japanese') else layout)
        elif isinstance(value, list):
            for inner in value:
                walk(inner, layout)

    for path in glob.glob(os.path.join(assets, '**', '*.json'), recursive=True):
        relative = os.path.relpath(path, assets).replace('\\', '/')
        if relative.startswith('languages/') or relative == 'pictures.json':
            continue
        try:
            walk(json.load(open(path, encoding='utf-8')))
        except (UnicodeDecodeError, json.JSONDecodeError):
            continue

    menu_characters = set.intersection(*(set(map(chr, TTFont(os.path.join(ROOT, font)).getBestCmap())) for font in MENU_FONTS)).union(
        *(set(map(chr, TTFont(os.path.join(ROOT, font)).getBestCmap())) for font in MENU_FALLBACKS))

    growth = []
    for language, words in sorted(languages.items()):
        if set(words) != set(english):
            missing, extra = sorted(set(english) - set(words)), sorted(set(words) - set(english))
            problems.append(f'{language} lacks {missing or "nothing"} and has {extra or "nothing"} the English has not')
        for name, text in sorted(words.items()):
            if name not in english:
                continue
            if placeholders(text) != placeholders(english[name]):
                problems.append(f'{language}: {name} has the placeholders {placeholders(text)}, the English {placeholders(english[name])}')
            if name in UNDRAWN or SETUP_WORDS.search(name):
                continue
            # Words placed only in the other cartridge layout are not drawn in this language.
            files = sorted(file for file, layout in placed.get(name, ()) if layout in (None, words['cartridge_language']))
            if not files and name in placed:
                continue
            if not files:
                files = next((kind_files for pattern, kind_files in KINDS if pattern.search(name)), [])
            if not files and MENU_WORDS.search(name):
                missing = sorted(drawn(text) - menu_characters)
                if missing:
                    problems.append(f'{language}: {name} has {"".join(missing)}, which the menus\' fonts do not draw')
                continue
            if not files:
                problems.append(f'{language}: nothing says which lettering draws {name}')
                continue
            for file in files:
                characters = lettering(file)
                missing = sorted(drawn(text) - set(characters))
                if missing:
                    problems.append(f'{language}: {name} has {"".join(missing)}, which {file} does not draw')
                elif name in left_aligned and language != 'english' and '\n' not in text:
                    width = sum(characters.get(character, characters.get(' ', 0)) for character in re.sub(r'\{[a-z_]+\}', 'A', text))
                    was = sum(characters.get(character, characters.get(' ', 0)) for character in re.sub(r'\{[a-z_]+\}', 'A', english[name]))
                    if width > was:
                        growth.append(f'{language}: {name} is {width - was} pixels wider than the English ({width} against {was}) in {file}')

    for line in growth:
        print(line)
    for problem in problems:
        print(problem)
    print(f'{len(problems)} problems; {len(languages)} languages of {len(english)} names')
    return 1 if problems else 0


if __name__ == '__main__':
    sys.exit(main())
