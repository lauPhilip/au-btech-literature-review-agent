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

Versions 0.9.2, 0.9.1 and 0.9.0 are in [docs/changelog/changelog-0.9.md](docs/changelog/changelog-0.9.md), version 0.8.0 is in [docs/changelog/changelog-0.8.md](docs/changelog/changelog-0.8.md), version 0.7.0 is in [docs/changelog/changelog-0.7.md](docs/changelog/changelog-0.7.md), version 0.6.0 is in [docs/changelog/changelog-0.6.md](docs/changelog/changelog-0.6.md), and versions 0.5.0 and earlier are in [docs/changelog/changelog-archive.md](docs/changelog/changelog-archive.md), so that this file stays under 300 lines.

## [Unreleased]

## [0.10.0] - 2026-12-09

> **Dev note:** A big patch, so it gets a new minor number. You can now frame the question, add your own fields to the extraction and check the model's screening against your own. Every reference is checked against its record. And the server can run on OpenAI, Gemini or Claude as well as Mistral.
> — The TraceableAI team

### 🌟 Patch highlights

The New review form can frame the question with PICOC or SPIDER, and take up to six extraction fields of your own, each filled with a quote. You can screen a blind sample yourself, and the paper reports how often you and the model agreed. When the two screenings disagree, a third reading now decides, where before the record always got in. A run that keeps fewer than 3 studies now pauses and suggests new search phrases. The introduction can cite earlier reviews on the subject. Every reference is checked against Crossref, OpenAlex or arXiv. A sentence that cites two papers under one claim now holds each paper to that claim. The abstract follows PRISMA 2020 for Abstracts, with headed parts written mostly in code. A multivocal paper now checks itself, as a systematic one does. A new run can screen, cite and word its paper differently from 0.9.3.

### 🔬 Systematic review

#### The question

> A review question framed with PICOC or SPIDER says what the review looks for. The form had no place for it, or for the data a reviewer wanted from each study.

- The New review form has a "+ Frame the question" button for PICOC or SPIDER, one line per element (#1026). The protocol and the methods list the frame, written in code.
- A run can carry up to six extraction fields of your own, such as the setting or the country (#1028). Each value needs a quote from the paper and shows in Table A.2.

#### Who decides

> When the two screenings disagreed, the record always got in. In one benchmark run that let 9 of 42 included studies in by mistake.

- **Screening disagreements**: always included ⇒ settled by a third reading on the main model (#1138)
- A new option lets you screen a blind sample of 10 to 40 records yourself, without seeing the model's answers (#1029). Code then gives raw agreement, Cohen's kappa and PABAK, and you settle each disagreement.

#### Too few studies

> A colleague's topic found plenty of records, but screening kept almost none, because the field uses other words. The run went on and wrote an empty review.

- A run from the web form now pauses after screening when fewer than 3 studies are included (#1384). The model suggests 3 to 5 new search phrases, and code counts the matches of each in every database.
- You pick a phrase, write your own or go on. A new phrase starts a new run, and the two runs are linked on file.

#### Earlier reviews

> The introduction could cite only the review's own studies, so it could not say what earlier reviews found (PRISMA 2020 item 3).

- The run looks for up to 15 earlier reviews in OpenAlex and screens them for the subject (#1025). The rationale may cite them, through the same citation check. They are never counted as evidence.

#### Screening

> In a benchmark run, "are full papers in English" in the inclusion criterion excluded 34 records the screener had included, because no abstract can show it with a quote.

- **Screening prompt**: screening-v10 ⇒ screening-v11 (#1111)
- A part of the inclusion criterion about the record's form (language, full paper, publication type, peer review) can now be met without a quote, and is noted as not checked. A part about the content still needs its quote.
- A part the screener copies from the criterion with one word changed or left out now counts as copied. Before, such answers were sent back until the record was dropped as "could not be screened": 89 of 211 records in one benchmark run (#1113).

#### Abstract

> The abstract is the part most readers see, and the model wrote all of it in one paragraph. The tool's own checklist marked PRISMA item 2 as only in part.

- **Abstract shape**: one model-written paragraph of 150 to 250 words ⇒ headed parts to PRISMA 2020 for Abstracts, about 300 words (#1030)
- The objectives, methods (sources and search day, criteria, MMAT, synthesis), the record and study counts, funding and registration are written in code.
- The model writes only the background, the findings, the limitations of the evidence and the interpretation, with the same checks as before.
- A new appendix table maps the twelve items of PRISMA 2020 for Abstracts to the abstract, and PRISMA item 2 now reads Reported.
- The facts the abstract is written from now count the records the peer-reviewed-only filter excluded, so screened equals included plus excluded there too (#1105).
- The findings no longer say the record counts again. The prompt says code gives them, and findings that repeat them are sent back once (#1115).

#### Citation check

> In one run, a figure from a paper on hardware testing was cited under a claim about human oversight. The figure was right, so the check passed it.

- **Check prompt**: citation-check-v1 ⇒ citation-check-v2
- A claim before a colon is put in front of each later paper's part, and that paper must back its part as a case of the claim (#984).

#### Closing parts

> In one run, a single sentence without a citation cost the paper its conclusion, limitations, implications and future research.

- On the last try, a sentence without a citation that still reads as a finding is dropped, and the rest is kept (#1008).
- A part that still fails is left out on its own, and the paper says so in its place. Only a failed conclusion or answer still costs all four.
- An answer to a research question that cites more than three papers in one sentence is sent back until the last try. If it still does, it is not kept, and the next step writes the answers (#1127).

#### Figures and sources

> In one run, the abstract gave "an 85.7% fault rate" as if it were a result. It was the share of faulty nodes the system withstood.

- The abstract and the answers are sent back once for a figure that names a condition but not what was measured (#1009).
- An answer is sent back once for a plural, such as "reports describe", that cites only one source.
- The same two checks now also run on the answers that the closing step writes itself, when the discussion wrote none (#1009).

#### Themes

> In one run, a theme on three studies was a single sentence, with nothing to say what the studies show together.

- A theme of three or more studies written as one sentence is sent back once, to say what the studies show together (#1010).

#### Coding

> In one run, a study passed screening and was then coded as off topic. Its benchmark answered a question on how agents are evaluated.

- A study the coding leaves out is coded once more with the research questions in view (#1011).
- A study left out again is listed as included at screening but bearing on no question, and the synthesis overview says so.

#### References

> The model never writes a reference, but a database can give a DOI to the wrong paper. Nothing checked that the paper behind each reference is real.

- After the references are completed, each one is looked up by its DOI, its arXiv number or its title, and its title, first author and year are compared with the record.
- A reference that differs or is not found keeps its text and gets a note under its title in Table A.1.
- The methods say how many references were confirmed, and every lookup and verdict is in `reference-reality.json`.

#### Send-backs

> A rejected answer was written again from nothing. Each time took a minute or more and thousands of tokens.

- A new setting, `Llm:RetryAsEdit`, sends a rejected answer back for the model to fix in place (#1037). It is off for now, so runs do not change.
- Every run keeps the answers code rejected, with the reason, in `llm-answers.json.gz` (#627). It is in your archive only, since answers quote the papers.

#### Reasoning effort

> Most of a run's cost is the model thinking. A language edit thought as hard as an extraction.

- A new setting, `Llm:StageReasoningEffort`, sets the reasoning effort for single stages, such as `style` (#1036). It is empty for now, so runs do not change.
- A model that rejects one effort now loses only that effort, not the setting for every stage.

#### Bookkeeping tests

> The counts, themes and citations of a review were checked on a few fixed examples. Random ones find the cases nobody writes by hand.

- Property tests now run the flow diagram, the screening methods, the codebook and the citation checks on many random ledgers (#1016). They check that the flow balances, that each study sits in a theme or is listed with a reason, and that every citation points at a reference.

### 🧭 Multivocal review (preview)

#### Self-check

> The thirteen checks in code that look for faults a reader would notice ran only on systematic papers.

- A multivocal paper now runs the self-check too, saves `self-check.json` and shows it on its paper page (#1097).
- Its formal references are checked against their registry records, as a systematic paper's are.

### ✅ Self-check

#### References

> A sentence can name "Smith et al. (2023)" in plain words, with no [n], and no check looked at it.

- Check 8 marks a reference whose title or first author differs from its record as a fault, and a year that differs or a missing record as a note.
- Check 8 marks an author named with a year in the text as a fault when no reference starts with that author and year.

### 🔍 Search and sources

#### Publication years

> In two test runs, about four in ten records a database sent back were older than the years the review asked for. They were found, counted and thrown away.

- **Year range**: checked only after the search ⇒ sent to every database with the search, then checked again (#1114)
- arXiv, OpenAlex, Semantic Scholar, Crossref, IEEE Xplore and Scopus each get the years in their own filter. Scopus is asked for one year more, as it filters on the issue date.
- The note under the search strategy table now names the databases that got the years.

#### Records and abstracts

> A reader could not tell whether 20 records were 20 of 25 or 20 of 12,000. And Scopus records reached screening with no abstract.

- The search table shows "7 of 1,250", the records taken out of what the database matched (#1027).
- A Scopus record with a DOI and no abstract gets one from OpenAlex before screening. A record with no citation count gets one too, so it can be a seed.

### 🌐 Site

#### Run timeline

> A run took over twenty minutes, and nobody could say which steps held it up. The call log had the start of each call, but not its end.

- The call log now records when each model call ended, as well as when it started (#1035).
- Each run writes `run-timeline.json`: per stage, when it ran, how long, and how many calls ran at once. It also names the chain of calls that set the run's length.
- The Metrics page shows where the newest run's time went, as a table with a bar per stage. Runs made before this show no timeline.

#### Model providers

> Mistral was the only choice. Some readers want to run a review on the model their own group uses.

- **Providers**: Mistral ⇒ Mistral, OpenAI, Gemini or Claude (#1120)
- The server sets the provider. The live site stays on Mistral, and a visitor's own Mistral key is never sent to another provider.
- The API and the MCP server take a key for any of the four. A provider other than Mistral is offered to visitors only after its benchmark run.

#### Landing page

- **Headline**: the old line ⇒ "Literature reviews you can trace to the source" (#1373)
- The hero keeps only the headline and two buttons. The pause button of the example shows on hover or focus.

### 🐛 Bug fixes

- Fixed a bug where Scopus sent only records from the year after the review's last year, so none reached screening. Its answer is now sorted by relevance (#1121).
- Fixed a bug where Scopus refused a search string that held the word "and", "or" or "not". These words are now left out, and the note under the search table says so (#1122).
- Fixed a bug where Scopus refused a search for more than 25 records. It is now asked for 25 at a time, page by page (#1123).
- Fixed a bug where the range check let a citation range such as [2–60] through in a list of ten references (#1016).
- Fixed a bug where the methods said "Of 1 records screened, 1 were included".
- Fixed a bug where the paged report could end a sheet on the heading of the certainty table, with the table on the next sheet.

## [0.9.3] - 2026-12-05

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
