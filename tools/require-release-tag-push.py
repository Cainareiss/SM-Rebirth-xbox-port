"""Claude Code PreToolUse hook: refuses a shell command that makes a tag on GitHub without pushing it: `gh release
create`, which makes the release's tag on GitHub when it does not exist, and `gh api` on the repository's tags
(`git/refs` with `refs/tags`, or `git/tags`).

The owner's rule (2026-12-10): a release is tagged on its release branch, never on main. In the owner's words: "I want
to start blocking pushing version tags to main because in every instance I said to push from the branch", and "-test
tags on main should still be allowed" (a test tag is an unstable build's now, vX.Y.Z-unstable.N: the owner's word, 2026-12-14). The push hook (.githooks/pre-push) refuses a release tag on a commit of main;
a tag made on GitHub is never pushed and so is never checked. A tag is pushed with git, and the push of a release tag
makes the release (.github/workflows/release.yml), so nothing needs these commands.

Reads the hook payload on stdin; prints a deny decision for a refused command and nothing otherwise."""
import json
import re
import sys

#: `gh release create`, as a command line or as a list of arguments in a script.
RELEASE_CREATE = re.compile(r"\bgh(?:\.exe)?[\"']?\s+release\s+create\b|[\"']release[\"']\s*,\s*[\"']create[\"']")

#: `gh api` on the repository's tags.
TAG_API = re.compile(r"\bgh(?:\.exe)?[\"']?\s+api\b[^\n|;&]*(?:git/refs[^\n|;&]*refs/tags|git/tags)")


def deny(reason: str) -> None:
    print(json.dumps({"hookSpecificOutput": {"hookEventName": "PreToolUse", "permissionDecision": "deny", "permissionDecisionReason": reason}}))
    sys.exit(0)


def main() -> None:
    payload = json.load(sys.stdin)
    command = str(payload.get("tool_input", {}).get("command", ""))
    if RELEASE_CREATE.search(command) or TAG_API.search(command):
        deny("Refused: a tag is not made on GitHub (`gh release create`, `gh api` on tags). Push it with git, where "
             ".githooks/pre-push checks it: a release tag (vX.Y.Z) is pushed from its release branch, never on a "
             "commit of main; an unstable build's tag (vX.Y.Z-unstable.N) may be on main. The pushed tag makes the release "
             "(.github/workflows/release.yml). The owner's rule, 2026-12-10 (tools/require-release-tag-push.py).")


if __name__ == "__main__":
    main()
