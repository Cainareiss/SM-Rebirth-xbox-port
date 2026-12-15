"""Claude Code PreToolUse hook: refuses a shell command that makes a tag whose name is neither a full version nor an
unstable build's: `git tag NAME`, with or without -a/-s/-m and the like.

The owner's rule (2026-12-14): a tag is a full version (vX.Y.Z) or an unstable build of one (vX.Y.Z-unstable.N), and
nothing else; the word for a test build is now "unstable". In the owner's words: "Add a hook to force us to only tag with
full versions or test tags, but the new test word is "unstable" and not test, so like "*-unstable.1" or whatever". The
push hook (.githooks/pre-push) refuses pushing such a tag; this refuses making one.

It is a rule of this repository alone (the owner, 2026-12-15: "The hook is only supposed to apply to the SuperMetroidDecomp
repo"): a tag made in another, as our fork of Godot, whose engine builds have names of their own (docs/releases.md), is let
be. Which repository a `git tag` is run in is the folder the command is in by then: the shell's, moved by each `cd` before
it and by its own -C. A folder that cannot be told from the command's text, as one in a variable, is taken as this one.

Reads the hook payload on stdin; prints a deny decision for a refused command and nothing otherwise."""
import json
import os
import re
import shlex
import subprocess
import sys

#: The names a tag may have: vX.Y.Z, or vX.Y.Z-unstable.N with N from 1.
NAME = re.compile(r"v(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(-unstable\.[1-9]\d*)?")

#: `git tag` where a command begins (the line's start, or after ;, &, | or an opening bracket), and what follows it up to
#: the end of the command: the words "git tag" within a message or a string are no command.
PATH = r"(?:\"[^\"]*\"|'[^']*'|[^\s;&|]+)"
GIT_TAG = re.compile(rf"(?:^|[;&|(\n])\s*git(?:\.exe)?\s+(?P<options>(?:-C\s+{PATH}\s+|-c\s+{PATH}\s+)*)tag\b(?P<arguments>[^\n|;&]*)")

#: `cd FOLDER` where a command begins, and the folder a `git` option -C names.
CHANGE_FOLDER = re.compile(rf"(?:^|[;&|(\n])\s*cd\s+(?P<folder>{PATH})")
GIT_FOLDER = re.compile(rf"-C\s+({PATH})")

#: This repository, by the name its remote ends in.
REPOSITORY = "SuperMetroidDecomp"

#: Options of `git tag` that take a value, written apart from it.
WITH_VALUE = {"-m", "--message", "-F", "--file", "-u", "--local-user", "--cleanup", "--sort", "--format", "--contains",
              "--no-contains", "--merged", "--no-merged", "--points-at", "--color", "--column", "-n"}

#: Options of `git tag` that list, check or delete tags rather than make one.
NOT_MAKING = {"-l", "--list", "-d", "--delete", "-v", "--verify", "-n", "--contains", "--no-contains", "--merged",
              "--no-merged", "--points-at", "--sort", "--format"}


def deny(reason: str) -> None:
    print(json.dumps({"hookSpecificOutput": {"hookEventName": "PreToolUse", "permissionDecision": "deny", "permissionDecisionReason": reason}}))
    sys.exit(0)


def made(arguments: str) -> str | None:
    """The name of the tag `git tag` makes with these arguments, or None when it makes none."""
    try:
        words = shlex.split(arguments)
    except ValueError:
        words = arguments.split()
    names = []
    skip = False
    for word in words:
        if skip:
            skip = False
            continue
        if word in NOT_MAKING:
            return None
        if word in WITH_VALUE:
            skip = True
            continue
        if word.startswith("-"):
            continue
        names.append(word)
    return names[0] if names else None


def moved(folder: str, to: str) -> str:
    """The folder `to`, as a shell in `folder` names it: quoted or not, and /c/... as Git Bash writes C:/..."""
    to = re.sub(r"^/([A-Za-z])(?=/|$)", r"\1:", to.strip("\"'"))
    return os.path.join(folder, to)


def is_here(folder: str) -> bool:
    """Whether a tag made in `folder` is this repository's: it is, unless the folder is in a repository of another name."""
    if not os.path.isdir(folder):
        return True
    remote = subprocess.run(["git", "-C", folder, "remote", "get-url", "origin"], capture_output=True, text=True, check=False)
    if remote.returncode != 0:
        return True
    return re.split(r"[/:\\]", remote.stdout.strip().removesuffix(".git"))[-1] == REPOSITORY


def main() -> None:
    payload = json.load(sys.stdin)
    command = str(payload.get("tool_input", {}).get("command", ""))
    changes = list(CHANGE_FOLDER.finditer(command))
    for match in GIT_TAG.finditer(command):
        name = made(match.group("arguments"))
        folder = str(payload.get("cwd", ""))
        for to in [change.group("folder") for change in changes if change.start() < match.start()] + GIT_FOLDER.findall(match.group("options")):
            folder = moved(folder, to)
        if name is not None and not NAME.fullmatch(name) and is_here(folder):
            deny(f"Refused: the tag \"{name}\" is neither a full version (vX.Y.Z) nor an unstable build of one "
                 "(vX.Y.Z-unstable.N); the word for a test build is \"unstable\", not \"test\". The owner's rule, "
                 "2026-12-14 (tools/require-tag-name.py; .githooks/pre-push refuses pushing one).")


if __name__ == "__main__":
    main()
