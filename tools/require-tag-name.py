"""Claude Code PreToolUse hook: refuses a shell command that makes a tag whose name is neither a full version nor an
unstable build's: `git tag NAME`, with or without -a/-s/-m and the like.

The owner's rule (2026-12-14): a tag is a full version (vX.Y.Z) or an unstable build of one (vX.Y.Z-unstable.N), and
nothing else; the word for a test build is now "unstable". In the owner's words: "Add a hook to force us to only tag with
full versions or test tags, but the new test word is "unstable" and not test, so like "*-unstable.1" or whatever". The
push hook (.githooks/pre-push) refuses pushing such a tag; this refuses making one.

Reads the hook payload on stdin; prints a deny decision for a refused command and nothing otherwise."""
import json
import re
import shlex
import sys

#: The names a tag may have: vX.Y.Z, or vX.Y.Z-unstable.N with N from 1.
NAME = re.compile(r"v(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(-unstable\.[1-9]\d*)?")

#: `git tag` where a command begins (the line's start, or after ;, &, | or an opening bracket), and what follows it up to
#: the end of the command: the words "git tag" within a message or a string are no command.
GIT_TAG = re.compile(r"(?:^|[;&|(\n])\s*git(?:\.exe)?\s+(?:-C\s+\S+\s+|-c\s+\S+\s+)*tag\b([^\n|;&]*)")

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


def main() -> None:
    payload = json.load(sys.stdin)
    command = str(payload.get("tool_input", {}).get("command", ""))
    for match in GIT_TAG.finditer(command):
        name = made(match.group(1))
        if name is not None and not NAME.fullmatch(name):
            deny(f"Refused: the tag \"{name}\" is neither a full version (vX.Y.Z) nor an unstable build of one "
                 "(vX.Y.Z-unstable.N); the word for a test build is \"unstable\", not \"test\". The owner's rule, "
                 "2026-12-14 (tools/require-tag-name.py; .githooks/pre-push refuses pushing one).")


if __name__ == "__main__":
    main()
