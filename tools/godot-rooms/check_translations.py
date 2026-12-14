"""Checks the translations the asset extractor carries against each other and against the game's own words, from the
sources alone (#4922): no assets need be made.

The translations are the files of extractor/SuperMetroid.AssetExtraction.Rebirth/Languages, each one object of words by
name. Making the assets refuses a translation without exactly the English's names, but the English is only known once
the cartridge has been read, and the refusal came on the player's device. This check finds what it can before then:

- every translation has exactly the names every other has, and under each name the same placeholders in braces;
- every one of the Godot game's own words (EngineAssetWriter.OwnWords.cs), which the cartridge has none of and where new
  words are added, is in every translation, with the English's placeholders.

    python tools/godot-rooms/check_translations.py        (prints "0 problems")
"""
import ast
import glob
import json
import os
import re
import sys
import traceback

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
EXTRACTOR = os.path.join(ROOT, 'extractor', 'SuperMetroid.AssetExtraction.Rebirth')
LANGUAGES = os.path.join(EXTRACTOR, 'Languages')
OWN_WORDS = os.path.join(EXTRACTOR, 'EngineAssetWriter.OwnWords.cs')


def placeholders(words: str) -> list[str]:
    return sorted(re.findall(r'\{[^{}]*\}', words))


def unique_object(pairs: list[tuple[str, object]]) -> dict[str, object]:
    names = [name for name, _ in pairs]
    twice = sorted({name for name in names if names.count(name) > 1})
    if twice:
        raise ValueError(f'gives {", ".join(twice)} twice')
    return dict(pairs)


def own_words() -> dict[str, str]:
    """The Godot game's own English words, by name, as the extractor's table of them gives them."""
    with open(OWN_WORDS, encoding='utf-8-sig') as source:
        text = source.read()
    table = re.search(r'OwnWords = new Dictionary<string, string>\s*\{(.*?)\n    \};', text, re.S)
    if table is None:
        raise SystemExit(f'{OWN_WORDS} has no table OwnWords.')
    words: dict[str, str] = {}
    for name, literal in re.findall(r'^\s*\["([a-z0-9_]+)"\] = ("(?:[^"\\]|\\.)*")', table.group(1), re.M):
        # A C# string's escapes, as far as the table uses them: \n, \", \\ and \U0001F1FA.
        words[name] = ast.literal_eval(literal)
    if not words:
        raise SystemExit(f'{OWN_WORDS}\'s table OwnWords gives no words this check can read.')
    return words


def main() -> int:
    problems: list[str] = []
    translations: dict[str, dict[str, str]] = {}
    for path in sorted(glob.glob(os.path.join(LANGUAGES, '*.json'))):
        name = os.path.basename(path)
        with open(path, encoding='utf-8-sig') as source:
            try:
                words = json.load(source, object_pairs_hook=unique_object)
            except ValueError as wrong:
                problems.append(f'{name} cannot be read: {wrong}')
                continue
        if not isinstance(words, dict) or not all(isinstance(each, str) for each in words.values()):
            problems.append(f'{name} is not one object of words by name')
            continue
        translations[name] = words
    if not translations:
        raise SystemExit(f'{LANGUAGES} holds no translations.')

    english = own_words()
    for name, words in translations.items():
        for missing in sorted(set(english) - set(words)):
            problems.append(f'{name} lacks the game\'s own words "{missing}" ("{english[missing]}")')
        for shared in sorted(set(english) & set(words)):
            if placeholders(words[shared]) != placeholders(english[shared]):
                problems.append(f'{name} gives "{shared}" the placeholders {placeholders(words[shared])}, the English {placeholders(english[shared])}')

    every = sorted(set().union(*(set(words) for words in translations.values())))
    for name, words in translations.items():
        for missing in every:
            if missing not in words:
                others = [other for other, theirs in translations.items() if missing in theirs]
                problems.append(f'{name} lacks "{missing}", which {", ".join(others)} has')
    for shared in every:
        given = {name: placeholders(words[shared]) for name, words in translations.items() if shared in words}
        if len({tuple(each) for each in given.values()}) > 1:
            problems.append(f'the translations give "{shared}" different placeholders: {given}')

    for problem in problems:
        print(problem)
    print(f'{len(problems)} problems; {len(translations)} translations of {len(every)} names, {len(english)} of the game\'s own words')
    return 1 if problems else 0


if __name__ == '__main__':
    try:
        sys.exit(main())
    except Exception:
        traceback.print_exc()
        sys.exit(1)
