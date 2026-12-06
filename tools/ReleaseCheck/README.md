# tools/ReleaseCheck

`release_check.py` is the check that `.github/workflows/release.yml` runs when a version tag is pushed, before anything is published. It reads the annotated tag, `CHANGELOG.md` and `CITATION.cff`, and either prints the release's title and writes its notes, or stops with every reason it found.

| The check | What stops the release |
|---|---|
| The tag | It is not `v` and a Semantic Version (`v0.1.0`, `v0.2.0-rc.1`), or it is a lightweight tag, or its message is empty |
| The title | Taken from the first line of the tag's message: `git tag -a v0.1.0 -m "Research questions"` gives "v0.1.0 - Research questions" |
| `CHANGELOG.md` | It has no section `## [0.1.0]`, or the section is empty. The section becomes the release notes |
| `CITATION.cff` | Its top-level `version` is not `0.1.0`, or its `date-released` is not the day the tag was made |
| Readability | The notes score below 60 for Flesch Reading Ease, which is plain English |
| Patch-notes style | For [Unreleased] and versions after 0.6.0 (`release_style.py`): the text above the first `###` is a blockquote that starts with `**Dev note:**`; the first `###` is Patch highlights; the areas are known and in order; Bug fixes, if present, is last and a list whose items start with "Fixed"; every `###` heading has exactly one emoji at its start, and no emoji is anywhere else; a bullet with ⇒ is `- **label**: old ⇒ new` with one arrow |
| Emoji, old form | For 0.6.0 and older, which keep the Keep a Changelog form and are never rewritten: the notes do not have exactly one emoji |

The readability score is 206.835 − 1.015 × (words per sentence) − 84.6 × (syllables per word). Headings, link addresses, code marks and blockquote marks are not read, and a list item, such as a stat line, ends a sentence even without a full stop; the arrow ⇒ is not a word. Syllables are estimated from groups of vowels, so a score can be a point or two off a dictionary count. An emoji made of several characters, such as a flag or a family, counts once. Whether the notes explain what changed for someone running a review, and are a bit playful, is for the person who reviews the pull request.

The emoji count and readability score live in `release_notes.py` and the patch-notes style in `release_style.py`; `release_check.py` reads the tag and the two files and applies them.

`release_body.py` composes the body of the GitHub release, which `release.yml` asks for with `--body-out`. It adds nothing of its own about the version, so the same files give the same body every time. The body follows the shape of the notes: the dev note first, then a table of the areas, then the areas themselves.

| Part of the body | Where it comes from |
|---|---|
| The dev note at the top | The blockquote above the section's first `###` heading, as written |
| "In this patch" | A table with one row per `###` area and how many changes it lists: its bullets, or its paragraphs when it has no bullets |
| The areas | Each `###` section as written, one heading level up, so a `####` stage becomes a `###` |
| "Cite this version" | The concept DOI, title, authors and date in `CITATION.cff`; the version DOI follows once Zenodo has archived the release |
| The folded list of pull requests | GitHub's generated notes since the previous version tag (`--generated-notes`) |
| The comparison link | The previous version tag (`--previous-tag`) and this one |

A version with a pre-release part, such as `v0.2.0-rc.1`, is published as a pre-release. The script uses only Python's standard library.

Try it on your own tag before pushing it:

```bash
python3 tools/ReleaseCheck/release_check.py v0.1.0 --notes-out release-notes.md --body-out release-body.md --previous-tag v0.0.9
```

The tests sit beside the scripts. `test_release_feature.py` builds small git repositories with good and bad tags. `test_release_notes.py` checks the readability score and the emoji count on texts whose answer is known. `test_release_style.py` checks each rule of the patch-notes style on its own. `test_release_body.py` checks where each part of the release body comes from. `test_release_check.py` checks each rule on its own and also checks the repository's own `CHANGELOG.md` and `CITATION.cff`, including that the `[Unreleased]` section would pass as release notes, and that versions up to 0.6.0 keep the old rules. `newest_tag.py` tells release.yml whether a tag is the newest version in Semantic Versioning order, and `test_newest_tag.py` tests it. `test_workflows.py` checks how the workflows wire the release and the deploy, and `test_site_health.py` checks the deploy's health script. `test_change_map.py` checks that `docs/change-map.json` agrees with the change table in `AGENTS.md`, the folders git tracks, `tools/test-scope.sh` and the scope table on wiki page 07. `commit_rules.py` checks the house rules for the commits of a pull request: each commit that is not a merge starts with `(feat): `, `(fix): `, `(add): ` or `(docs): `, changes at most three files and has the line `Co-Authored-By: Philip Lau <philip15@live.dk>` among its trailers, and the pull request has at most nine such commits. The CI job runs it on every pull request except Dependabot's, and `test_commit_rules.py` tests it. Run it on your branch before you push with `python3 tools/ReleaseCheck/commit_rules.py origin/master..HEAD`. They run in CI on every pull request:

```bash
python3 -m unittest discover -s tools/ReleaseCheck -v
```

How to publish a version, step by step, is in [CONTRIBUTING.md](../../CONTRIBUTING.md#publishing-a-version).
