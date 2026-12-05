# Changelog

All notable changes to TraceableAI are listed here, newest first. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/spec/v2.0.0.html). While the version starts with 0, the method and the output may still change between minor versions.

Each version's section becomes the notes of its GitHub release, so write it like a game's patch notes, for someone deciding which version to use or cite. Versions after 0.6.0, and [Unreleased], follow the shape below; the release check stops the release when they break it. Versions up to 0.6.0 stay in the older Keep a Changelog form (**Added**, **Changed** and **Fixed**, with exactly one emoji) and are never rewritten. Changes that are merged but not yet released go under [Unreleased]. How to publish a version is in [CONTRIBUTING.md](CONTRIBUTING.md#publishing-a-version).

A section starts with a signed dev note: a blockquote that begins `> **Dev note:**`, two to four casual sentences on what the patch is about and why, and the signature `> — The TraceableAI team`. Then comes `### 🌟 Patch highlights`, one short paragraph with the headline changes for someone running a review and whether a new run can differ from the last version. After it come the areas that have changes, one `###` section each, in the order of the table. Inside an area, a `####` heading names a stage or a feature, such as Screening or Themes. Under it a short "why" quote (`>`) says why it changed, and one bullet follows for each change. A change with a before and after is written as `- **Label**: old ⇒ new`, with one arrow and exact values; a change without a clean before and after is a plain bullet. The last section, `### 🐛 Bug fixes`, is a list in which every item starts with "Fixed a bug where".

| Area | Emoji |
|---|---|
| Patch highlights | 🌟 |
| Systematic review | 🔬 |
| Multivocal review (preview) | 🧭 |
| Report page | 📄 |
| Self-check | ✅ |
| Search and sources | 🔍 |
| Site | 🌐 |
| Bug fixes | 🐛 |

Each `###` heading has exactly one emoji, at its start, and no emoji appears anywhere else. The notes must score at least 60 for Flesch Reading Ease.

Versions 0.9.1 and 0.9.0 are in [docs/changelog-0.9.md](docs/changelog-0.9.md), version 0.8.0 is in [docs/changelog-0.8.md](docs/changelog-0.8.md), version 0.7.0 is in [docs/changelog-0.7.md](docs/changelog-0.7.md), version 0.6.0 is in [docs/changelog-0.6.md](docs/changelog-0.6.md), and versions 0.5.0 and earlier are in [docs/changelog-archive.md](docs/changelog-archive.md), so that this file stays under 300 lines.

## [Unreleased]

> **Dev note:** Fixes from the first live runs of 0.9.2. Screening now knows what a review is about, the paper's first and last pages say what was found plainly, and a run with a dead key stops instead of pretending to finish.
> — The TraceableAI team

### 🌟 Patch highlights

Screening asks whether a record is about the thing the topic and the questions share, not about each question's focus. A paper on that thing that misses a question's focus now fails the criteria, not the subject check. A concept map no longer has sentences in its boxes, and every box must cite a study. A map where most boxes have no link is shown as a list of its concepts, and the methods say why. The abstract gives measured results as found, the conclusion ends on one sentence on how certain the evidence is, and the introduction says why the review was needed. A run whose model key is refused or expired now stops as failed, and the start form checks a typed key first. A theme now gives a review's findings as what the review found, and the certainty table marks the reviews. A new run can screen records, word its abstract, introduction, themes and conclusion, and draw its concept map differently from 0.9.2.

### 🔬 Systematic review

#### Screening

> In a live run, two papers on agent frameworks were left out as off-topic, because they were not about safety. Safety was the focus of one question, not the subject of the review.

- **Screening prompt**: screening-v9 ⇒ screening-v10
- The screener is given the topic beside the questions. The subject is the object they share, and the rest is left to the criteria (#982).
- The screening test tool gives the screener the same subject as a run, from its topic and questions.

#### Concept map

> In a pilot run, a repair wrote a long sentence back into a box, and 13 of 16 boxes stood alone with no link.

- A repaired box that is not a short concept is left out, with a note (#985).
- A box that cites no study is sent back, and left out on the last try (#986).
- **Map with fewer than half its boxes linked**: a map of lone boxes ⇒ a list of its concepts, with a line in the methods (#986)
- The caption no longer speaks about links. The note under the figure says how the links were drawn, from the checks.
- The self-check notes when the map was shown as a list, and says why.

#### Abstract and conclusion

> In a pilot run, the abstract put "may" on figures the studies had measured, and the conclusion ended "these mechanisms are suggested".

- A figure a study measured is stated as found. The abstract is sent back when such a sentence says "may", or when most of its sentences hedge (#987).
- **Certainty in the conclusion**: written by the model inside a sentence ⇒ its own sentence, written in code from the rating (#987)
- A conclusion sentence that ends on a bare "are suggested" is sent back.

#### Introduction

> In the same run, the rationale gave the review's own findings before the method, and the objectives were one bare sentence.

- The rationale asks for the problem and the gap, and cites a study only for context. A sentence that copies a theme's finding is sent back (#987).
- **Objectives**: "The review set out to answer two research questions." ⇒ the objective, then what the review set out to find for each question

#### Model key

> Four runs with an expired key had every model call refused, and the page still said the report was ready.

- **Run with a refused or expired key**: complete, with an empty report ⇒ stopped as failed, with the date the key expired (#983)
- A run where every model call failed also stops as failed, and is left off the Metrics page.
- The start form asks Mistral about a typed key before the run starts, as the API did.

#### Reviews among the studies

> In a live run, a theme gave a review's pooled figures as if one study had measured them, and the certainty table did not mark the review.

- A theme sentence that cites only a review, and does not say so, is sent back once. If it stays, a note goes on file (#988).
- The certainty table marks the reviews behind each answer under "secondary study".

#### Acronyms

> In the same run, a theme read HIL as human-in-the-loop in a paper where it means hardware-in-the-loop.

- A finding writes out an acronym the paper defines, with the paper's own words: "hardware-in-the-loop (HIL)" (#984).
- The theme prompt reads an acronym in the cited study's own field.

### 🌐 Site

#### Server stops

> Two runs died with the server in the same step, and nothing on file said whether memory was the cause.

- A run notes the server's memory as each step begins, in its ledger and in a small file a crash cannot lose (#980).
- /health gives the server's memory now. It does not change the status.

### 🐛 Bug fixes

- Fixed a bug where the server could stop in the middle of a run. It used a memory setting made for big servers, which a small 32-bit host runs out of room for (#980).
- Fixed a bug where removing a concept-map box moved the next boxes onto the wrong link checks.
- Fixed a bug where the methods said "0 are supported, and the other 11 are the review's own reading".
- Fixed a bug where the Metrics page counted runs in which every model call had failed.
- Fixed a bug where a run cut off by a server restart while writing said it stopped at Evidence (#981).
- Fixed a bug where the main.tex of an unfinished run gave no sign that the run had not finished. It now opens with a notice that names the step.

## [0.9.2] - 2026-12-04

> **Dev note:** A patch for the words in the paper and for what gets in. Screening now checks that a paper is on the subject, and a review built on one study says so. The conclusion reads as prose, and the downloads live in one place.
> — The TraceableAI team

### 🌟 Patch highlights

The conclusion of a systematic review is now one or two paragraphs of prose. It answers the questions in turn, with no headings, and says nothing the results and discussion did not already say. The language edit can no longer leave the rationale opening on "They" after it splits a cited sentence. Small wording slips in the methods and the certainty text are fixed. The paper page shows each download once, and it now has the section on what the review did not assess and the AMSTAR 2 table. Screening now asks first whether a record is about the subject of the research questions, so a paper that only shares a word with the criteria is left out. A synthesis that rests on one study now says so, keeps to one theme, and no longer calls that study's result essential or true of the field. A new run can screen, theme and word its text differently from 0.9.1. The Docker image has a new name from this release on.

### 🔬 Systematic review

#### Conclusion

> Lau wanted the conclusion to read like a paper's conclusion, not like a list of questions and answers.

- **Conclusion shape**: list of questions and answers, then prose ⇒ one or two paragraphs of prose
- A conclusion is sent back when it has a question label, a list, a heading, a new reference or a new idea.

#### Screening

> A review of agentic AI frameworks let in a paper on testing computer chips, because both used the word "framework".

- **Screening prompt**: screening-v8 ⇒ screening-v9
- The screener first says what a record is about and whether that is the subject of the questions. A record off the subject is left out as off-topic, in code, and both answers are kept in the ledger (#962).

#### One-study syntheses

> In a pilot run, the whole synthesis rested on one simulation study, and the text claimed more than that study could carry.

- **Themes from one coded study**: two or more ⇒ exactly one (codebook prompt thematic-codebook-v2)
- An answer or conclusion that rests on one study names it and its setting, and is sent back when it speaks for the whole field (#962).
- With one study, the discussion is sent back for words like "essential", "demonstrates" or an untested "significantly"; an uncited sentence that keeps them is dropped (#967).
- **Concept-map boxes**: any length ⇒ at most eight words, with no claim words (#967)
- A theme sentence that repeats another theme's sentence nearly word for word, and cites nothing new, is left out with a note (#967).

#### Language edit

> In a pilot run, the edit split a cited sentence, and the rationale lost its first two parts.

- **Language edit prompt**: language-edit-v6
- The edit is refused when it leaves more sentences without a citation than before.

### 📄 Report page

#### Downloads

> The same downloads sat in two places, and Lau wanted one.

- **Where the downloads are**: header bar and Download card ⇒ Download card only
- On a narrow screen the card sits under a Download button above the paper.

#### Parts the text points to

> The page pointed to a section and a table that only the downloadable paper had.

- The page shows "What This Review Did Not Assess" and the AMSTAR 2 table, with the page's own section names.

### 🌐 Site

#### Docker image

> The image carried the repository's name, not the tool's.

- **Image name**: ghcr.io/lauphilip/au-btech-literature-review-agent ⇒ ghcr.io/lauphilip/traceableai

### 🐛 Bug fixes

- Fixed a bug where the certainty text said no answer rested on fewer than two studies when both did.
- Fixed a bug where the certainty text said "All one study are empirical".
- Fixed a bug where a search was called close to saturation when every string found a new record.
- Fixed a bug where the methods said "most of them in 2026" when two years were tied.
- Fixed a bug where the methods said "all 1 source", "one transactions article" or showed a stray "1".

[Unreleased]: https://github.com/lauPhilip/au-btech-literature-review-agent/compare/v0.9.2...HEAD
[0.9.2]: https://github.com/lauPhilip/au-btech-literature-review-agent/compare/v0.9.1...v0.9.2
[0.9.1]: https://github.com/lauPhilip/au-btech-literature-review-agent/compare/v0.9.0...v0.9.1
[0.9.0]: https://github.com/lauPhilip/au-btech-literature-review-agent/compare/v0.8.0...v0.9.0
[0.8.0]: https://github.com/lauPhilip/au-btech-literature-review-agent/compare/v0.7.0...v0.8.0
[0.7.0]: https://github.com/lauPhilip/au-btech-literature-review-agent/compare/v0.6.0...v0.7.0
[0.6.0]: https://github.com/lauPhilip/au-btech-literature-review-agent/compare/v0.5.0...v0.6.0
[0.5.0]: https://github.com/lauPhilip/au-btech-literature-review-agent/compare/v0.4.0...v0.5.0
[0.4.0]: https://github.com/lauPhilip/au-btech-literature-review-agent/compare/v0.3.0...v0.4.0
[0.3.0]: https://github.com/lauPhilip/au-btech-literature-review-agent/compare/v0.2.3...v0.3.0
[0.2.3]: https://github.com/lauPhilip/au-btech-literature-review-agent/compare/v0.2.2...v0.2.3
[0.2.2]: https://github.com/lauPhilip/au-btech-literature-review-agent/compare/v0.2.1...v0.2.2
[0.2.1]: https://github.com/lauPhilip/au-btech-literature-review-agent/compare/v0.2.0...v0.2.1
[0.2.0]: https://github.com/lauPhilip/au-btech-literature-review-agent/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/lauPhilip/au-btech-literature-review-agent/releases/tag/v0.1.0
