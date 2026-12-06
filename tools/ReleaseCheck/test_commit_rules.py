"""Tests for commit_rules.py, the house rules for a pull request's commits. Run from the repository root:

    python3 -m unittest discover -s tools/ReleaseCheck -v

Each rule is checked on its own with made-up commits, and once end to end on a small git repository with a merge.
"""

from __future__ import annotations

import os
import subprocess
import tempfile
import unittest

from commit_rules import CO_AUTHOR, Commit, faults, read_commits

GOOD = f"(feat): Do a thing\n\nWhy it is done.\n\n{CO_AUTHOR}\nCo-Authored-By: Claude <noreply@anthropic.com>\n"


def commit(message: str = GOOD, files: int = 1, parents: int = 1, renames: int = 0) -> Commit:
    return Commit("abcdef1234", parents, message, tuple(f"f{i}.txt" for i in range(files)), renames)


class CommitRuleTests(unittest.TestCase):

    def test_a_good_commit_passes_with_every_prefix(self):
        for prefix in ("(feat): ", "(fix): ", "(add): ", "(docs): "):
            with self.subTest(prefix=prefix):
                self.assertEqual([], faults([commit(GOOD.replace("(feat): ", prefix), files=3)]))
        self.assertEqual([], faults([commit(files=8, renames=1)]), "a rename with its mentions may change more files (D1)")

    def test_each_broken_rule_is_one_fault(self):
        cases = {
            "prefix": commit(GOOD.replace("(feat): ", "feat: ")),
            "files": commit(files=4),
            "co-author": commit(GOOD.replace(CO_AUTHOR, "")),
            "co-author in the body only": commit(f"(fix): X\n\n{CO_AUTHOR}\n\nSigned-off-by: Someone <a@b.c>\n"),
        }
        for name, bad in cases.items():
            with self.subTest(rule=name):
                self.assertEqual(1, len(faults([bad])), faults([bad]))

    def test_merges_are_exempt_and_not_counted(self):
        merge = commit("Merge branch 'master' into feature", files=40, parents=2)
        self.assertEqual([], faults([commit()] * 9 + [merge]))

    def test_ten_commits_are_too_many(self):
        found = faults([commit()] * 10)
        self.assertEqual(1, len(found))
        self.assertIn("10 commits", found[0])

    def test_reads_a_real_history_with_a_merge_and_a_rename(self):
        with tempfile.TemporaryDirectory() as repo:
            env = {k: v for k, v in os.environ.items() if not k.startswith("GIT_")}
            env.update(GIT_AUTHOR_NAME="t", GIT_AUTHOR_EMAIL="t@example.org", GIT_COMMITTER_NAME="t",
                       GIT_COMMITTER_EMAIL="t@example.org")

            def git(*args: str) -> str:
                return subprocess.run(["git", "-c", "commit.gpgsign=false", *args], cwd=repo, env=env,
                                      capture_output=True, text=True, check=True).stdout.strip()

            def write(name: str, text: str) -> None:
                with open(os.path.join(repo, name), "w", encoding="utf-8") as handle:
                    handle.write(text)

            git("init", "-q", "-b", "main")
            write("a.txt", "a\n" * 20)
            git("add", "-A"); git("commit", "-q", "-m", "start")
            git("checkout", "-q", "-b", "feature")
            for name in ("b.txt", "c.txt", "d.txt", "e.txt"):
                write(name, name)
            git("add", "-A"); git("commit", "-q", "-m", "(add): Four files\n\n" + CO_AUTHOR)
            git("mv", "a.txt", "renamed.txt"); git("commit", "-q", "-m", "(fix): A rename\n\n" + CO_AUTHOR)
            git("checkout", "-q", "main"); write("m.txt", "m"); git("add", "-A"); git("commit", "-q", "-m", "moved")
            git("checkout", "-q", "feature"); git("merge", "-q", "--no-edit", "main")

            cwd = os.getcwd()
            os.chdir(repo)
            try:
                commits = read_commits("main..feature")
            finally:
                os.chdir(cwd)

        self.assertEqual([1, 1, 2], sorted(c.parents for c in commits))
        self.assertEqual(("renamed.txt",), next(c.files for c in commits if c.message.startswith("(fix)")))
        found = faults(commits)
        self.assertEqual(1, len(found), found)
        self.assertIn("changes 4 files", found[0])


if __name__ == "__main__":
    unittest.main()
