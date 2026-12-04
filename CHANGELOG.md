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

Version 0.8.0 is in [docs/changelog-0.8.md](docs/changelog-0.8.md), version 0.7.0 is in [docs/changelog-0.7.md](docs/changelog-0.7.md), version 0.6.0 is in [docs/changelog-0.6.md](docs/changelog-0.6.md), and versions 0.5.0 and earlier are in [docs/changelog-archive.md](docs/changelog-archive.md), so that this file stays under 300 lines.

## [Unreleased]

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

## [0.9.1] - 2026-12-03

> **Dev note:** A repair patch for the end of the paper. In 0.9.0, one stubborn sentence could cost a paper its whole discussion or conclusion. Now that one sentence goes instead, with a note. The Docker image is back too.
> — The TraceableAI team

### 🌟 Patch highlights

A review no longer loses its discussion, or its limitations, implications, future research and conclusion, to one sentence the checks keep rejecting; that sentence is dropped instead, with a note. A new run can word its text differently from 0.9.0, since the writing prompts changed, and it differs most where 0.9.0 would have lost one of those sections. The answers no longer use a citation as a sentence's subject, and they call a review a review. The self-check no longer reports two faults that were not faults. The Docker image builds again, and a pull request now builds it too, so a broken image shows up before a release. A review started in the review widget can now be stopped from the widget, and the link to it lets the visitor change it on the site. The first page reads better too: the rationale no longer opens on something it has not named, and the language edit no longer splits a list from its count.

### 🔬 Systematic review

#### Discussion and closing sections

> In the gallery's pilot run, one uncited sentence cost the paper its discussion, and one conclusion sentence that repeated an answer cost it four closing parts.

- **An uncited sentence that reads as a finding**: the whole discussion lost ⇒ sent back once, then the sentence is dropped with a note (#936)
- **A conclusion sentence that repeats an answer**: four closing parts lost ⇒ sent back once, then the sentence is dropped with a note (#937)
- If nothing of the conclusion is left, the paper says so in its place and keeps the limitations, implications and future research (#937)
- **A soft check on the last try**: the whole discussion lost when two hard checks used the first tries ⇒ the text is kept, with a note (#942)
- **A sentence left pointing back after a drop**: "These designs" with no designs named ⇒ the closing is sent back once, and every drop notes it (#947)
- **A citation as a sentence's subject**: "gains [1]; [7] demonstrates" kept ⇒ sent back, as a soft check (#950)
- **The rule on citations**: asked for "[4] identifies X" ⇒ asks for "X [4]" or "a case study [4] identifies X" (#950)
- **A citation left as a subject after a semicolon**: kept as it was ⇒ named in code, "Study [7] demonstrates" (#950)
- An earlier review is called a review in the answers, not listed among frameworks or tools (#950)

#### Theme subsections

> In the same run, one theme said the same gap twice, and another wrote "high unsafe behavior rates" with no figure.

- **A sentence that repeats the one before it, with the same citations**: kept ⇒ sent back, as a soft check (#945)
- **"X is reported by [5]"**: kept ⇒ sent back, as a soft check (#946)
- **A comparative such as "high rates" with no figure**: kept ⇒ sent back for the figure the finding gives (#946)
- **The peer review asking for a citation on the review's own reading**: the revision added it ⇒ sent back once, then the revision is not applied (#957)

#### Front matter and methods

> In a small test run, the paper's first sentence spoke of "The protocols" before it named any, and the abstract counted one item twice.

- **Rationale opening on "The" and a new plural**: passed ⇒ sent back, as a soft check (#944)
- **A count split from its list by the language edit**: kept ⇒ the edit is refused, and the text before it is kept (#949)
- **Two models in the statement on AI use**: "was used" ⇒ "were used" (#948)
- **Venue types with no papers**: "0 transactions" ⇒ left out (#948)

### ✅ Self-check

#### Numbers and result figures

> In the gallery's pilot run, the self-check reported two faults that a reader would not find.

- **"Full text was read for five included studies"**: read as five studies included ⇒ read as five full texts, which it is (#938)
- **Answers written in code**: quoted a figure the results already give ⇒ leave that finding out and name the theme that gives it (#939)
- **A discussion that holds only its failure notice**: counted as written ⇒ counted as missing, as a note (#943)

### 🌐 Site

#### Review widget

> A visitor who started a review in the widget could read it on the site but not stop it, delete it or edit its text.

- **Link to the review**: the run's address only ⇒ the address with the edit key after `#`, which the browser never sends to the server and the site moves into its own storage at once (#925)
- **Stop button**: none ⇒ the run page's cancel card, shown while the review waits or runs (#925)

### 🐛 Bug fixes

- Fixed a bug where a visitor who started a review in the widget could not stop, delete or edit it on the website, because the key was kept only in the frame (#925).
- Fixed a bug where a paper had no discussion because one uncited sentence of the review's own reading used a design word such as "quantitative" (#936).
- Fixed a bug where a paper had no limitations, implications, future research or conclusion because one conclusion sentence repeated an answer (#937).
- Fixed a bug where the self-check called a true sentence on the full texts read a wrong count of included studies (#938).
- Fixed a bug where answers written in code repeated a figure from the results, and the self-check counted it as a fault (#939).
- Fixed a bug where a paper had no discussion because a soft check sent it back on its last try (#942).
- Fixed a bug where the self-check said all parts were there when the discussion was only its failure notice (#943).
- Fixed a bug where the Docker image for v0.8.0 and v0.9.0 was never published, because the image restored its packages before the rest of the app was copied in.

## [0.9.0] - 2026-12-03

> **Dev note:** This patch is about a paper that judges itself the way a journal reviewer would. It now checks itself against AMSTAR 2 and ROBIS, says how it made its synthesis, and sets its findings against earlier reviews. Behind the scenes, two copies of the site can share one waiting line, and other sites and assistants can use the API and MCP more safely. Other sites can also frame a small review form, or call the API from their own server with a ready-made package.
> — The TraceableAI team

### 🌟 Patch highlights

The paper now ends with a table that rates the review against AMSTAR 2's 16 items, with a short reason for each, and sums up the four ROBIS domains. The limitations now name the review's weak points plainly. The methods name the nine SWiM items and what the synthesis did for each. When a run includes reviews of other studies, the discussion says where the findings agree or differ with them. Future research is now one to four points, each naming who or where and what should be measured. The self-check has one new check, so it has thirteen. A new run can differ from 0.8.0: the discussion, the limitations and future research can read differently, and main.tex has two more tables in its appendix. The report page now shows the SWiM text too, and an assistant on MCP can read a finished review as resources. Other sites can show a review form at `/embed/review` in a frame, once the site's owner lists them, and their servers can call the API through a package for Node or for .NET.

### 🔬 Systematic review

#### Self-appraisal

> The paper judged its own review only with the PRISMA 2020 checklist, which asks what was reported, not how well it was done.

- **Self-appraisal against AMSTAR 2 and ROBIS**: PRISMA 2020 only ⇒ also a table of AMSTAR 2's 16 items, each Yes, Partial yes, No or Not applicable with the reason that is true for the run, and the four ROBIS domains in one sentence each (#849, #878)
- **Critical weaknesses in the limitations**: they now also say plainly that no second person screened, the protocol was not registered, no grey literature or registry was searched, one model extracted and appraised once, and no meta-analysis or check for reporting bias was done (#849).

#### Synthesis methods

> A reader could not tell how the studies were grouped and compared, only that the synthesis was thematic.

- **SWiM**: the methods named thematic synthesis only ⇒ a subsection names each of SWiM's nine items and says what the synthesis did, an appendix table maps them, and PRISMA item 13d points to it (#848, #878)

#### Writing

> A review that finds other reviews should say how it fits with them, and future research is only useful when it says who and what to study.

- **Earlier reviews**: when the run included reviews of other studies, the discussion now says how the findings agree or disagree with them, and names them as earlier reviews, not primary evidence (#850).
- **Future research**: one free paragraph ⇒ one to four points framed with EPICOT. Each names a population or setting and an outcome; a point without them is sent back once, then kept with a note (#850).
- **Future research as data**: the paragraph only ⇒ also each point and its parts in prisma-report.json and the API. A point you edit away drops out of the data too (#909).

### 📄 Report page

#### Methods

> The paper named the nine SWiM items, but the page left them out.

- **SWiM on the page**: main.tex only ⇒ also section 2.7 of the page. The citation check moves to 2.8 (#912).

#### Fitting the screen

> On a phone, the page should never scroll sideways or hide its links.

- **One frame**: the whole page scrolled ⇒ the header and footer stay put and only the content scrolls, from 320 px wide (#904).
- **Phone menu**: the start page had no menu on a phone ⇒ it has one, which Escape closes (#911).

### ✅ Self-check

> A discussion that leaves out the reviews the run itself found misses the easiest comparison it could make.

- **Self-check**: twelve checks ⇒ thirteen. The new note, "Earlier reviews", appears when the run found reviews among its studies and the discussion cites none of them (#850).

### 🌐 Site

#### Review widget

> A site that wants to offer reviews should not have to build its own form, and must never see its visitor's key.

- **Widget for other sites**: none ⇒ a form, the step of seven and a link to the finished review at `/embed/review`, on the visitor's own key (#843, #928).
- **Who may frame it**: no site ⇒ only the sites listed in `Embed:AllowedOrigins`. With the list empty the widget answers 404, and every other page still refuses any frame.
- The widget sets no cookie and keeps the key out of the address and out of browser storage.

#### Client packages

> A site's backend should call the API in a few lines, and a browser should never hold a key.

- **Client packages**: none ⇒ `@traceableai/client` for Node and `TraceableAI.Client` for .NET, with start, poll, report, evidence, citations, plan, files and cancel (#836, #924).
- Both refuse to run in a browser and say why. A test fails when the API's description changes and the clients do not.
- Publishing them on a release is off until the owner sets up npm and NuGet (#920).

#### API and MCP

> Other sites and assistants should be able to use TraceableAI without risk to them or to us.

- **Key check**: a made-up Mistral key took a place in the line ⇒ it gets 401 at once, before any place is taken (#908).
- **Limits on a start**: a start refused for its address still used up the key's start ⇒ both are checked before either is taken (#908).
- **MCP resources**: tools only ⇒ also a finished review's report, main.tex, references, evidence and citations to read, and a `literature-review` prompt (#907).
- **Text from papers**: sent as is ⇒ still sent as is, but text that reads like an order to an assistant is flagged in a new `flags` field (#917).
- **Other sites on MCP**: any page could call it ⇒ a page from another site gets 403, unless it is listed (#888).
- **Errors**: an unexpected error gave a bare 500 ⇒ a plain problem answer that is never cached (#892).
- The API's description now lists the 429 and 500 answers on every call (#902, #913).

#### Running more than one instance

> Two copies of the site behind one load balancer must share their runs and count their limits alike.

- **Shared store for the key ring**: a folder or PostgreSQL ⇒ a folder or MySQL (`ConnectionStrings:Runs`). The ready check now also checks that the database answers and is MySQL 8.0 or newer.
- **Shared waiting line**: two instances never run more than `Runs:MaxConcurrentRuns` together, and a cancel sent to one reaches a run held by the other.
- **Lost instance**: a run that another live instance holds is left alone. A run held by an instance that went silent ends as Interrupted and frees its slot.
- **Limits across instances**: the run quota and the API's limits per minute and per start now count in the shared database, under HMAC names. If the database does not answer, they count in memory.
- A test host now runs two instances side by side.
- The free-run counter starts again at zero once after this update, because its name is now an HMAC.
- **Racing starts**: two instances could both take the last free run ⇒ only one gets it (#916).
- **Left-over places**: a place in the line whose run was gone stayed there ⇒ it is swept away (#916).

#### Signed downloads

> A researcher who downloads a version should be able to prove it was built from the tagged code by our own workflow.

- **Release files**: GitHub's source archives only ⇒ also the app as a zip, its checksum and its signed build provenance, which `gh attestation verify` checks with no key (#872).
- The Docker image on ghcr.io now carries the same kind of signed proof.

### 🐛 Bug fixes

- Fixed a bug where the Docker image for a release did not build, because the wiki pages it needs were left out (#870).
- Fixed a bug where the wiki pages at /docs had two footers for a screen reader (#911).
- Fixed a bug where the footer broke onto two lines on a 320 px screen (#911).

[Unreleased]: https://github.com/lauPhilip/au-btech-literature-review-agent/compare/v0.9.0...HEAD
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
