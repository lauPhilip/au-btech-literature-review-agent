"""Checks the house rules for commits on a pull request (CONTRIBUTING.md, AGENTS.md):

    python3 tools/ReleaseCheck/commit_rules.py <base sha>..<head sha>

Every commit that is not a merge starts with "(feat): ", "(fix): ", "(add): " or "(docs): ", changes at most three
files (a rename counts once), and carries the line "Co-Authored-By: Philip Lau <philip15@live.dk>" in its trailers,
the last paragraph of its message. A pull request has at most nine such commits. Merge commits are exempt. The
"Release check and changelog" job in ci.yml runs it on every pull request, except Dependabot's, and fails on any
fault; each fault is printed as a GitHub annotation. Standard library only.
"""

from __future__ import annotations

import subprocess
import sys
from dataclasses import dataclass

PREFIXES = ("(feat): ", "(fix): ", "(add): ", "(docs): ")
CO_AUTHOR = "Co-Authored-By: Philip Lau <philip15@live.dk>"
MAX_FILES = 3
MAX_COMMITS = 9


@dataclass(frozen=True)
class Commit:
    sha: str
    parents: int
    message: str
    files: tuple[str, ...]


def faults(commits: list[Commit]) -> list[str]:
    found = []
    own = [c for c in commits if c.parents < 2]
    for commit in own:
        short = commit.sha[:7]
        subject = commit.message.splitlines()[0] if commit.message else ""
        if not subject.startswith(PREFIXES):
            found.append(f"{short} \"{subject}\" does not start with one of {', '.join(p.strip() for p in PREFIXES)}")
        if len(commit.files) > MAX_FILES:
            found.append(f"{short} changes {len(commit.files)} files; a commit changes at most {MAX_FILES}")
        trailers = commit.message.strip().split("\n\n")[-1].splitlines()
        if CO_AUTHOR not in (line.strip() for line in trailers):
            found.append(f"{short} does not end with the line \"{CO_AUTHOR}\"")
    if len(own) > MAX_COMMITS:
        found.append(f"the pull request has {len(own)} commits besides merges; it has at most {MAX_COMMITS}")
    return found


def git(*args: str) -> str:
    return subprocess.run(["git", *args], capture_output=True, text=True, check=True).stdout


def read_commits(revision_range: str) -> list[Commit]:
    commits = []
    for sha in git("rev-list", "--reverse", revision_range).split():
        parents = len(git("rev-list", "--parents", "-n", "1", sha).split()) - 1
        message = git("show", "-s", "--format=%B", sha)
        files = tuple(git("diff-tree", "--no-commit-id", "--name-only", "-r", "-M", "--root", sha).split("\n"))
        commits.append(Commit(sha, parents, message, tuple(f for f in files if f)))
    return commits


def main(argv: list[str]) -> int:
    if len(argv) != 2:
        print("Usage: commit_rules.py <base>..<head>", file=sys.stderr)
        return 2
    commits = read_commits(argv[1])
    found = faults(commits)
    for fault in found:
        print(f"::error::{fault}")
    print(f"{len(commits)} commits read, {len(found)} faults.")
    return 1 if found else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
