"""Reports, for every commit in a window, how the agent's time between commits split between working and waiting.

Reads the Claude Code session transcripts (one JSON record per line, each timestamped) and the repository's commit
times. Every gap between consecutive transcript records is classified:

  working    the agent was producing output: the gap ends at an assistant record and no tool call is in flight
  tool       a foreground tool call was in flight (the gap lies between a tool call and its result)
  idle       the agent's turn had ended and the gap ends at a task notification, wake-up, goal check-in or hook
             prompt, i.e. the agent was sitting on background work or a timer
  delegated  as idle, but a subagent the session launched or resumed was running (excluded: the subagents' own
             time is counted instead)
  user       the agent's turn had ended and the gap ends at a genuine human message (the user's time, excluded)
  system     anything else, such as context compaction (excluded)

"Waiting" is tool + idle. Tool and idle time are also broken down by what was running (verify-all, build, focused
checks, audit, and so on), taken from the command text of the in-flight foreground call or the running background job.

Subagents are part of the session's time, not a pass from it. Each subagent's own transcript (the session folder's
`subagents/agent-*.jsonl`) is classified the same way and added to the session's totals: a subagent writing code is
working, a subagent waiting on a tool is waiting, and subagents running at once each count. A subagent's time between
finishing and being resumed is not counted; it was not running.

Usage: python tools/agent-time-report.py [--hours 24]
       python tools/agent-time-report.py --head   (post-commit check of the latest commit)
"""

import argparse
import collections
import glob
import json
import os
import re
import subprocess
import sys
from datetime import datetime, timedelta, timezone


def parse_time(text):
    return datetime.fromisoformat(text.replace("Z", "+00:00"))


def classify_command(name, tool_input):
    """Names what a tool call ran, from its tool name and command text."""
    if name not in ("Bash", "PowerShell"):
        return name
    command = tool_input.get("command", "")
    for marker, label in (("verify-all", "verify-all"), ("slice.ps1", "slice script"), ("bl.sh", "build"), ("dotnet build", "build"),
                          ("runv.sh", "focused checks"), ("SuperMetroid.Verification.dll", "focused checks"),
                          ("enemy_typed_gen.py", "generator"), ("_wire.py", "edit scripts"), ("_tests.py", "edit scripts"),
                          ("_rest", "edit scripts"), ("git push", "git"),
                          ("git commit", "git")):
        if marker in command:
            return label
    return name + " (other)"


def transcript_directories():
    """The session-transcript folders for this repository: its main checkout and any worktrees inside it."""
    common = subprocess.run(["git", "rev-parse", "--path-format=absolute", "--git-common-dir"],
                            check=True, capture_output=True, text=True).stdout.strip()
    checkout = os.path.dirname(os.path.normpath(common))
    # Session folders are named after the working directory with every ':', '\', '/', ' ' and '.' replaced by '-'.
    prefix = re.sub(r"[:\\/ .]", "-", checkout)
    root = os.path.expanduser(os.path.join("~", ".claude", "projects"))
    if not os.path.isdir(root):
        return []
    return [os.path.join(root, name) for name in os.listdir(root)
            if name.lower() == prefix.lower() or name.lower().startswith(prefix.lower() + "-")]


#: A timestamp field, read from a record's raw line.
TIMESTAMP = re.compile(r'"timestamp":"([^"]+)"')


def read_records(path, start, subagent):
    """One transcript file's records from the start time on, in time order. A subagent's file holds only sidechain
    records, which a session's own file skips."""
    records = []
    earliest = start - timedelta(hours=6)
    # A transcript nothing wrote to since the window opened has no record in it; skipping it unread keeps the
    # post-commit check from parsing every old session on every commit.
    if datetime.fromtimestamp(os.path.getmtime(path), timezone.utc) < earliest:
        return records
    with open(path, encoding="utf-8") as handle:
        for number, line in enumerate(handle, 1):
            # A line of nothing but zero bytes is a hole where writing the transcript was cut off: the file had grown
            # before its bytes were written, and no record was kept there.
            if line.rstrip("\r\n") and not line.rstrip("\r\n").strip("\0"):
                continue
            # Timestamps are read from the raw line first, so lines before the window are never decoded. A line is
            # skipped only when every timestamp in it is old: a nested one in a tool result must not hide its record.
            stamps = TIMESTAMP.findall(line)
            if stamps and all(parse_time(stamp) < earliest for stamp in stamps):
                continue
            try:
                record = json.loads(line)
            except json.JSONDecodeError as error:
                raise ValueError(f"{path}, line {number}, is not a transcript record: {error}") from error
            stamp = record.get("timestamp")
            # Only conversation records bound a gap; housekeeping records (turn durations, queue operations,
            # attachments) sit inside gaps and would otherwise split an idle wait into "working". A queued task
            # notification is kept, but only to end the background job or subagent it reports (see session_gaps).
            if stamp is None or (record.get("isSidechain") and not subagent):
                continue
            if record.get("type") not in ("assistant", "user") and not is_queued_notification(record):
                continue
            when = parse_time(stamp)
            if when >= earliest:
                records.append((when, record))
    records.sort(key=lambda item: item[0])
    return records


def load_sessions(transcript_dirs, start):
    """Each session file's transcript records from the start time on, in time order. Sessions stay separate: several
    agents can work in one repository at once, and merging their timelines would charge one agent with another's
    waits and let one session's pending tool swallow the other's gaps."""
    sessions = {}
    paths = [path for directory in transcript_dirs for path in glob.glob(os.path.join(directory, "*.jsonl"))]
    for path in paths:
        records = read_records(path, start, subagent=False)
        if records:
            sessions[path] = records
    return sessions


def subagent_records(session_path, start):
    """The transcripts of the subagents a session ran, each in time order."""
    folder = os.path.join(os.path.splitext(session_path)[0], "subagents")
    return [records for records in (read_records(path, start, subagent=True)
                                    for path in glob.glob(os.path.join(folder, "agent-*.jsonl"))) if records]


def gaps_with_subagents(session_path, records, start):
    """A session's gaps followed by every gap of the subagents it ran. A subagent's gaps while it was stopped
    (finished, waiting to be resumed) are excluded; its waits are labelled as the agents'."""
    gaps = session_gaps(records)
    for agent in subagent_records(session_path, start):
        for gap_start, gap_end, kind, label in session_gaps(agent):
            if kind in ("user", "delegated") or (kind == "idle" and label == "timer or hook"):
                kind, label = "stopped", "stopped"
            elif kind in ("tool", "idle"):
                label = "agents: " + label
            gaps.append((gap_start, gap_end, kind, label))
    return gaps


def committing_session(sessions, previous, when):
    """The session that made the commit at `when`: the one whose latest `git commit` or `git merge` tool call between the previous
    commit and this one is closest before it, or None when no session recorded the commit."""
    best = None
    # Git records commit times in whole seconds, so the tool call can carry a later fraction of the commit's second.
    latest = when + timedelta(seconds=1)
    for path, records in sessions.items():
        for stamp, record in records:
            if not previous <= stamp < latest:
                continue
            for part in content_parts(record):
                if (isinstance(part, dict) and part.get("type") == "tool_use" and
                        re.search(r"git (commit|merge)\b", str(part.get("input", {}).get("command", "")))):
                    if best is None or stamp > best[0]:
                        best = (stamp, path)
    return None if best is None else best[1]


def is_queued_notification(record):
    """Whether a record is the queue's enqueue of a task notification, which is how a subagent's completion arrives."""
    return (record.get("type") == "queue-operation" and record.get("operation") == "enqueue"
            and "<task-notification>" in str(record.get("content", "")))


def session_gaps(records):
    """Every gap of one session's timeline. Queued notifications end jobs but do not bound gaps."""
    conversation = [(when, record) for when, record in records if record.get("type") in ("assistant", "user")]
    return list(classify_gaps(conversation, background_jobs(records)))


def content_parts(record):
    content = (record.get("message") or {}).get("content")
    return content if isinstance(content, list) else []


def text_of(record):
    if record.get("type") == "queue-operation":
        return str(record.get("content", ""))
    content = (record.get("message") or {}).get("content")
    if isinstance(content, str):
        return content
    return " ".join(part.get("text", "") for part in content_parts(record) if isinstance(part, dict))


#: The label of a background job that is a subagent the session launched or resumed.
AGENTS_LABEL = "agents"


def background_jobs(records):
    """Each background job's (start, end, label), matching launches to their completion notifications. A subagent
    launched by the Agent tool or resumed by SendMessage is a job too: it runs until its task notification."""
    launches = {}
    by_tool_use = {}
    for when, record in records:
        for part in content_parts(record):
            if not (isinstance(part, dict) and part.get("type") == "tool_use"):
                continue
            if part.get("name") in ("Agent", "SendMessage"):
                by_tool_use[part["id"]] = (when, AGENTS_LABEL)
            elif part.get("input", {}).get("run_in_background"):
                by_tool_use[part["id"]] = (when, classify_command(part["name"], part["input"]))
        for part in content_parts(record):
            if isinstance(part, dict) and part.get("type") == "tool_result" and part.get("tool_use_id") in by_tool_use:
                result = part.get("content")
                result_text = result if isinstance(result, str) else " ".join(
                    item.get("text", "") for item in result or [] if isinstance(item, dict))
                match = (re.search(r"with ID: (\w+)", result_text) or re.search(r"agentId: (\w+)", result_text)
                         or re.search(r'"resumedAgentId":"(\w+)"', result_text))
                if match:
                    launches[match.group(1)] = by_tool_use[part["tool_use_id"]]
    jobs = []
    for when, record in records:
        match = re.search(r"<task-id>(\w+)</task-id>", text_of(record))
        if match and match.group(1) in launches and "<task-notification>" in text_of(record):
            started, label = launches.pop(match.group(1))
            jobs.append((started, when, label))
    return jobs


def classify_gaps(records, jobs):
    """Yields (start, end, kind, label) for every gap between consecutive records."""
    pending = {}
    turn_ended = False
    for (start, record), (end, following) in zip(records, records[1:]):
        for part in content_parts(record):
            if not isinstance(part, dict):
                continue
            if part.get("type") == "tool_use" and not part.get("input", {}).get("run_in_background"):
                pending[part["id"]] = classify_command(part["name"], part.get("input", {}))
            if part.get("type") == "tool_result":
                pending.pop(part.get("tool_use_id"), None)
        if record.get("type") == "assistant":
            turn_ended = not any(isinstance(p, dict) and p.get("type") == "tool_use" for p in content_parts(record))
        elif record.get("type") == "user" and any(isinstance(p, dict) and p.get("type") == "tool_result" for p in content_parts(record)):
            turn_ended = False

        origin = (following.get("origin") or {}).get("kind")
        if pending:
            yield start, end, "tool", next(iter(pending.values()))
        elif following.get("isCompactSummary"):
            yield start, end, "system", "compaction"
        elif turn_ended and following.get("type") == "user" and origin == "human":
            yield start, end, "user", "user"
        elif turn_ended and following.get("type") == "user":
            running = [label for began, finished, label in jobs if began <= start and finished >= end]
            if AGENTS_LABEL in running:
                yield start, end, "delegated", AGENTS_LABEL
            else:
                yield start, end, "idle", running[0] if running else "timer or hook"
        else:
            yield start, end, "working", "working"


def commits(hours):
    """Commit (time, short hash, subject) pairs for the window, plus the commit just before it as a starting edge."""
    since = (datetime.now(timezone.utc) - timedelta(hours=hours)).isoformat()
    output = subprocess.run(["git", "log", "--first-parent", "--format=%cI%x09%h%x09%s", f"--since={since}"],
                            check=True, capture_output=True, text=True).stdout
    window = [(parse_time(line.split("\t")[0]), line.split("\t")[1], line.split("\t")[2])
              for line in output.splitlines() if line]
    window.sort()
    if not window:
        raise SystemExit("No commits in the window.")
    before = subprocess.run(["git", "log", "-1", "--format=%cI%x09%h%x09%s", f"{window[0][1]}^"],
                            check=True, capture_output=True, text=True).stdout.strip().split("\t")
    return [(parse_time(before[0]), before[1], before[2])] + window


def overlap(a_start, a_end, b_start, b_end):
    return max(0.0, (min(a_end, b_end) - max(a_start, b_start)).total_seconds())


def split_interval(gaps, previous, when):
    """Seconds of each kind, and of waiting by cause, between two commit times."""
    kinds = collections.Counter()
    waits = collections.Counter()
    for start, end, kind, label in gaps:
        seconds = overlap(start, end, previous, when)
        if seconds:
            kinds[kind] += seconds
            if kind in ("tool", "idle"):
                waits[label] += seconds
    return kinds, waits


def waiting_share(kinds):
    """Waiting as a percentage of agent time (working + waiting, the subagents' included), or None when the agent
    did nothing."""
    counted = kinds["working"] + kinds["tool"] + kinds["idle"]
    return 100 * (kinds["tool"] + kinds["idle"]) / counted if counted else None


WARN_PERCENT = 20
AGGRESSIVE_PERCENT = 50


def head_check(revision):
    """Checks the interval from a commit's first parent to the commit and warns when the agent spent too much of it waiting."""
    parents = subprocess.run(["git", "log", "-1", "--format=%P", revision], check=True, capture_output=True, text=True).stdout.split()
    if not parents:
        return
    when = parse_time(subprocess.run(["git", "log", "-1", "--format=%cI", revision], check=True, capture_output=True,
                                     text=True).stdout.strip())
    previous = parse_time(subprocess.run(["git", "log", "-1", "--format=%cI", parents[0]], check=True,
                                         capture_output=True, text=True).stdout.strip())
    directories = transcript_directories()
    if not directories:
        print("agent time check: no agent session transcripts for this repository on this machine.", file=sys.stderr)
        return
    sessions = load_sessions(directories, previous)
    session = committing_session(sessions, previous, when)
    if session is None:
        print("agent time check: no agent session recorded this commit.", file=sys.stderr)
        return
    kinds, waits = split_interval(gaps_with_subagents(session, sessions[session], previous), previous, when)
    share = waiting_share(kinds)
    if share is None:
        print("agent time check: no agent activity since the previous commit.", file=sys.stderr)
        return
    causes = ", ".join(f"{label} {seconds / 60:.1f} min" for label, seconds in waits.most_common(5)) or "none"
    summary = (f"agent time since the previous commit, subagents included: working {kinds['working'] / 60:.1f} min, waiting "
               f"{(kinds['tool'] + kinds['idle']) / 60:.1f} min ({share:.0f}% waiting). Waiting by cause: {causes}.")
    if share > AGGRESSIVE_PERCENT:
        bar = "!" * 100
        print(f"""
{bar}
STOP. {share:.0f}% OF YOUR TIME SINCE THE LAST COMMIT WAS SPENT WAITING ON TOOLS, NOT WORKING.
{summary}
This is over {AGGRESSIVE_PERCENT}%. You are wasting the user's time. Before doing ANY more work, identify exactly which
commands caused this waiting and why you ran them, tell the user, and resolve the waste: stop running slow steps you
were not asked for, build once instead of repeatedly, run only the checks that cover the change, and never sit idle on
background work. Do not continue the previous pattern. See "Agent turnaround time" in AGENTS.md.
{bar}
""", file=sys.stderr)
    elif share > WARN_PERCENT:
        print(f"""
WARNING: {share:.0f}% of your time since the last commit was spent waiting on tools (limit {WARN_PERCENT}%).
{summary}
That is too high. Cut the waiting before the next commit; see "Agent turnaround time" in AGENTS.md.
""", file=sys.stderr)
    else:
        print(summary, file=sys.stderr)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--hours", type=float, default=24)
    parser.add_argument("--head", nargs="?", const="HEAD", metavar="COMMIT",
                        help="check only the interval since the previous commit (default HEAD) and warn when waiting "
                             "is too high; the post-commit hook runs this")
    args = parser.parse_args()
    if args.head:
        head_check(args.head)
        return

    edges = commits(args.hours)
    directories = transcript_directories()
    if not directories:
        raise SystemExit("No agent session transcripts for this repository on this machine.")
    sessions = load_sessions(directories, edges[0][0])
    gaps_by_session = {path: gaps_with_subagents(path, records, edges[0][0]) for path, records in sessions.items()}

    def minutes(seconds):
        return f"{seconds / 60:6.1f}"

    header = f"{'commit':9} {'subject':46} {'span':>6} {'work':>6} {'tool':>6} {'idle':>6} {'user':>6} {'wait%':>6}  top waits (min)"
    print(header)
    print("-" * len(header))
    totals = collections.Counter()
    wait_totals = collections.Counter()
    for (previous, _, _), (when, short, subject) in zip(edges, edges[1:]):
        # Each commit is measured against the session that made it; a commit no session recorded shows no agent time.
        session = committing_session(sessions, previous, when)
        kinds, waits = split_interval(gaps_by_session[session] if session else [], previous, when)
        totals.update(kinds)
        wait_totals.update(waits)
        share = waiting_share(kinds) or 0
        top = ", ".join(f"{label} {seconds / 60:.1f}" for label, seconds in waits.most_common(3))
        span = (when - previous).total_seconds()
        print(f"{short:9} {subject[:46]:46} {minutes(span)} {minutes(kinds['working'])} {minutes(kinds['tool'])} "
              f"{minutes(kinds['idle'])} {minutes(kinds['user'])} {share:5.0f}%  {top}")

    print("-" * len(header))
    print(f"Totals over {len(edges) - 1} commits, subagents included: working {totals['working'] / 60:.0f} min, "
          f"waiting {(totals['tool'] + totals['idle']) / 60:.0f} min "
          f"(foreground tools {totals['tool'] / 60:.0f}, idle on background or timers {totals['idle'] / 60:.0f}); "
          f"waiting is {waiting_share(totals) or 0:.0f}% of agent time. "
          f"Excluded: user {totals['user'] / 60:.0f} min, system {totals['system'] / 60:.0f} min.")
    print("Waiting by cause (min): " + ", ".join(f"{label} {seconds / 60:.0f}" for label, seconds in wait_totals.most_common()))


if __name__ == "__main__":
    try:
        main()
    except Exception:
        import traceback
        traceback.print_exc(file=sys.stderr)
        sys.exit(1)
