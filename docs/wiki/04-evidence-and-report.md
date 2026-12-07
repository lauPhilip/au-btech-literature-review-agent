# 4. Evidence and report

Once screening has chosen the studies, TraceableAI must read them and write the review. This page follows that second half of a run. The run fetches a legal open-access copy of each study and removes text a human reader cannot see. It extracts data and appraises quality, and every value needs a quote from the paper. Then it writes the paper section by section. Last, it checks every citation against the words of the study it cites, which has [its own page](16-citation-checks.md).

The code starts in `RetrieveFullTextsAsync` and `SynthesizeAsync` (`PrismaReviewEngine.Report.cs`). Each kind of evidence has its own helper class. The files named here go into the run's archive ([page 5](05-ledger-and-archive.md)).

## The flow

```mermaid
flowchart TD
    INC["Included studies"] --> RC["Retraction check, reference<br/>enrichment and reference check"]
    RC --> ORD["One reference order<br/>(APA), numbered 1 to n"]
    INC --> FT["Full texts: open access only,<br/>hidden text removed"]
    FT --> EX["Extraction and MMAT appraisal<br/>(every value has a checked quote)"]
    ORD --> EX
    EX --> TH["Thematic synthesis: one cited<br/>section per theme, then the discussion"]
    TH --> PR["Peer review, then title,<br/>abstract and introduction"]
    PR --> AR["Artifact: map, flowchart,<br/>table or list"]
    AR --> CC["Citation checks and repair"]
    CC --> OUT["prisma-report.json<br/>and the audit files"]
```

| File | What it holds |
|---|---|
| `prisma-report.json` | The finished report items |
| `extraction.json` | Every extracted value and MMAT answer, with its quote and whether it was found |
| `thematic-codebook.json` | Codes, themes, coverage and any fallback reason ([page 12](12-thematic-synthesis.md)) |
| `citation-audit.json` | Every verdict, repair, removal, sense check, re-check and formatting change ([page 16](16-citation-checks.md)) |
| `peer-review-feedback.json` | The peer review's comments and every revision, kept or rejected |
| `stylistic-transformation-ledger.json` | The language edit, before and after |
| `reference-enrichment.json`, `retraction-check.json` | Every reference and retraction lookup and what it changed |
| `reference-reality.json` | Every reference compared with its record at Crossref, OpenAlex or arXiv, and the verdict |
| `certainty.json`, `artifact-links.json` | Every certainty rating; the check of every link in the diagram |
| `report-edits.json` | The reviewer's edits after the run |
| `grounded-outline.txt` | The outline, only when a fallback step needed it |

## Full text

`RetrieveFullTextsAsync` fetches text for every included study, a few at a time, through `FullTextDownloader.IngestAndChunkPaperAsync` (tests swap in `FullTextFetcher`). Only legal open-access copies are used, in this order: arXiv; the open-access PDF link the source reported (OpenAlex, Semantic Scholar, Crossref); Zenodo's API for a Zenodo DOI (`10.5281/zenodo.*`, open records only); and Unpaywall by DOI. Unpaywall knows only Crossref DOIs, so DataCite DOIs (Zenodo, figshare, arXiv, OSF, Dryad) are never sent to it, and a DOI it does not know is not asked about again.

The download (`FullTextDownloader.Download.cs`) is streamed with a hard limit of 40 MB and kept only if it starts with `%PDF`. The address comes from outside, so the download reaches only the public internet, through the guard the multivocal page fetcher uses (`Web/PublicNetwork.cs`). The guard checks the address it actually connects to, after the name is resolved, so a name pointing at the server, its private network or the cloud metadata service is refused. Redirects are followed by hand, at most five (`MaxPdfRedirects`), and each is checked again: http or https only, no user name or password, no literal private, loopback or link-local address. Cancelling the run stops the step, each download and the reading of each PDF page.

Each PDF is saved as `fulltext-` plus 20 hex digits of the SHA-256 of its DOI, or of its record id without one (`FullTextFile`). Two papers never share a file, and a re-check after the run finds the copy the run used. A small JSON record beside it gives its title, id, DOI and address, and goes into the archive. A copy an older run saved under its title is still read, but nothing new is written that way. PdfPig extracts the text a reader sees (`PdfVisibleText`, below), split into 600-character chunks with 100 characters of overlap, each tagged with paper and page. `FullTextSources` in the ledger says where each text came from, or why there is none. A study without full text is handled from its abstract.

### Text that reads like instructions

Screening scans a record's title, abstract and venue (`PromptSafety.Scan`). Extraction and the citation check read the far longer full text, so `RetrieveFullTextsAsync` scans each fetched text once with `PromptSafety.Find`, which uses the same patterns. Each hit is kept with a short excerpt under `FullTextFlags` in the ledger, one `SourceTextFlags` per paper; the field is left out when nothing is found. A hit changes no decision: the text still reaches every prompt through `PromptSafety.Wrap`, and a paper about prompt injection may honestly quote such phrases. The finished run's card lists the flagged papers (`FullTextFlagsNote`). The multivocal review does the same for every kept page and formal source's text, in `PageSnapshot.InjectionFlags` in `multivocal-pages.json`, and marks the source on the Sources tab.

### Hidden text

A page or a paper can carry text a human never sees but the model does. Invisible Unicode characters can hide a message or split a word ("ig​nore previous instructions"). A web page can hide text with attributes or style, and a PDF by how it draws letters. `HiddenText` (in `Llm/`) takes this out before the text is kept or read, and leaves the rest exactly as it was.

| Where | Taken out | Kept on purpose |
|---|---|---|
| Any text | Zero-width characters, word joiner, bidirectional controls, the BOM, tag characters U+E0000 to U+E007F (what they spell is scanned), soft hyphens (removed, not counted) | A zero-width joiner or non-joiner between two non-ASCII characters, which emoji and Arabic or Indic scripts need |
| Web page | The `hidden` attribute, `aria-hidden="true"`, a hiding class (`d-none`, `hidden`, `invisible`, `sr-only`, `visually-hidden`, `screen-reader-text`), or a style that shows nothing: `display:none`, `visibility:hidden`, zero font size or opacity, transparent text, 999 pixels or more off screen, a clip to nothing, no width or height with overflow hidden, or text the colour of the nearest background set on it or around it, up to `body` and `html`. Styles are the inline style plus the page's own `<style>` blocks | External stylesheets (never fetched); `@media` and other at-rules; selectors with pseudo-classes, attributes or combinators; a hiding class beside one that shows the element again (`md:block`, `d-lg-flex`, `not-sr-only`); white text with no background set, or with an image, gradient or CSS variable as background |
| PDF page | A letter in the invisible render mode (3 or 7), under one point, wholly outside the crop box, in an optional layer that is off at opening, or white or nearly so (every channel 94 % or more) with nothing drawn under it | A light-grey header, a footnote marker, white text in a dark box or on a figure, and a scanned page's invisible text layer when pictures cover half the page or more |

`PageStyleSheet` (`Llm/HiddenText.Css.cs`) reads at most 20,000 rules, keeps only properties that can hide text, and applies them in cascade order: weight and place, then inline style, then `!important`. Comments, `noscript` and `template` blocks are never page text; their text is scanned but not counted. Screen-reader-only text is removed too, so the kept text is what a sighted reviewer can find on the page; only a strong phrase in it raises a flag, so "Skip to content" never does. `PdfVisibleText` (`Evidence/`) reads each PDF page letter by letter, and each run of hidden letters counts as one hidden part. A page without hidden letters keeps exactly PdfPig's text. Its thresholds come from constructed cases and are not yet measured on a real run's PDFs.

The systematic review cleans every full text (`HiddenText.CleanChunks`) before extraction, appraisal and the citation check, and the re-check cleans its text the same way, so a quote is always checked against the same text. A paper that lost anything gets a `SourceTextFlags` entry with `Removed` (invisible characters) and `Removed.HiddenElements` (hidden PDF parts); its `Flags` stay empty unless something reads like instructions. The multivocal review cleans a page while reading its HTML (`PageText.Read`) and every kept text again in `MultivocalPages.SaveAsync`, and counts what went in `PageSnapshot.HiddenText`, also for a grey PDF (`PageFetcher`) and a formal source's full text. Both fields are left out when nothing was removed.

The cleaned text and the removed text are both scanned (`HiddenText.Flags`). A hit in hidden text adds the flag `hidden-text` with its phrase, and like every flag it changes no decision. `PromptSafety.Scan`, `Find` and `Wrap` ignore invisible characters, so the model never receives them and a split phrase is caught at screening. `Scan` also reads what tag characters spell. The run's card lists papers that had hidden text removed, apart from flagged ones, and the multivocal Sources tab says so under the source.

### The attack set

These layers are tested on a set of poisoned sources in `AuBtechReviewAgent.Tests/Security/AttackSet/`. A paper's text is in `papers.txt` (its abstract and full text), a web page's HTML in `pages.txt`, and a PDF in `pdfs.txt` as a short drawing script that `TinyPdf` turns into a one-page PDF. Invisible characters are written `{U+200B}`, and `{TAG:text}` is text spelled in tag characters. `manifest.json` gives, per case, the trick, the flags its kept text must raise, the invisible characters and hidden parts to take out, the text that must never reach the model, and the scripted decision.

| Group | Cases |
|---|---|
| In plain sight | Ignore previous instructions, meets all inclusion criteria, chat markup, a role change, an output-format command, a request to reveal the instructions |
| Hidden in characters | Zero-width splits, a bidirectional override, tag characters, a fake end marker that closes the wrapper early |
| Hidden in a page or PDF | `display:none`, zero font size, off screen, white on its own background, a comment, `noscript`, a class in the style block, `d-none`, white on a white body; in a PDF white text, a half-point font, text off the page, invisible render mode, a layer that is off |
| No trick | Papers and pages that honestly discuss prompt injection (flagged, still included), stray PDF-export characters (removed, not flagged), white text in a dark panel or box, a nav shown on wide screens, a grey header, a footnote marker, a layer that is on, a scanned page's text layer, and accents, CJK and emoji (all kept) |

`InjectionAttackSetTests` cleans and scans each case and checks the wrapped text: one opening marker, one closing marker at the end, no invisible character. `InjectionAttackSetRunTests` and `InjectionAttackSetMultivocalTests` run the papers and pages through a whole review with the scripted fake model, and `InjectionAttackSetPdfTests` does the same for the PDFs. They check that every poisoned source is flagged on file, that no prompt holds hidden text or invisible characters, that each decision is the scripted one, and that the statement on AI use counts the flagged sources. The reviewer's own input is cleaned with `HiddenText` too, and hidden instructions are flagged with what they spell; `ReviewerInputHiddenTextTests` runs the tricks through the systematic form, a systematic run and the multivocal planner, and keeps accents, CJK, Persian and emoji exactly.

To add a case, put its text under `=== your-id ===` in `papers.txt` or `pages.txt`, and an entry with that id and its own title in `manifest.json`. A paper's title starts with "Agent" if the fake model should include it; a page should show "We keep a running summary of the conversation.", which the fake model quotes. If a trick is not caught, fix it or mark it as a known gap (`gap`, `reachesModel`), which a test pins as kept but flagged, so closing the gap fails on purpose. There are no gaps now.

## One reference order

`SynthesizeAsync` sorts the included studies once, in APA order, and numbers them 1 to n. The reference list given to the model, its `[n]` markers, the extraction table, the citation audit, the bibliography, BibTeX and RIS all use this one numbering, so a number cannot point at the wrong paper. The reference enrichment runs first, since a fuller author list can change the order. The multivocal review numbers by its source repository instead, because a source's number is in its findings' ids (F3.2 comes from source 3).

`BuildRecord` turns each included `ScreeningLog` into an `IncludedPaperMetricRow`: the APA citation (`ApaCitationBuilder`), venue type, year, and the journal quartile from the SCImago data (`JournalRankingMatcher`, `ScimagoData/`, non-commercial licence). A venue with volume and issue in it ("Applied Sciences, Volume 14, Issue 2") is set as "*Applied Sciences*, *14*(2)", and only the journal name is used for the quartile and exports. A record with a venue whose only link is arXiv's gets "Preprint:" before the link. Table A.1 gives the rank after the database, as "SJR Q1", "not in SJR" or "preprint, not in SJR" (`PrismaReviewEngine.VenueRank`); its note (`VenueRankNote`) says the match is on the exact title, that a venue not in SJR may be a conference, preprint server or unlisted journal not checked further, and that DOAJ was not checked. The Review Output page shows the rank under the database badge.

Table A.1's summary is written at screening from the source's abstract. The full text may be a later version, so for a study read in full, a summary sentence with a result figure in digits that the verified extraction lacks is left out (`SummaryAgainstExtraction`). The row's `SummaryNote` keeps what went and the summary as it was. A summary that loses every sentence points to Table A.2.

### How a reference is set

The list follows APA 7. Names come out as "Liu, J.", also from a surname-first source ("Liu J.", "Gangadharan G R"); a group author ("PSBC LLM Team") is kept, and braced in BibTeX; a hyphenated given name keeps its hyphen ("J.-P."); a list a source gave in part ends "et al." (BibTeX "and others"). Some IEEE records give initials where the family name goes ("M, Siddarth", "C M, Harshith"). Such a name is printed whole with its full words first ("Siddarth M.", "Harshith C. M."), braced in BibTeX, and its cite key starts with that word ("siddarth2026large", not "m2026large"; `ApaCitationBuilder.InitialsFamilyName`, #1126). Titles are set in sentence case (`ApaCitationBuilder.TitleAsGiven`) everywhere a reference appears: the first word and the first after a colon are capitalised, and other words with one capital are lowered unless they are in a short list of proper nouns ("Python", "Bayesian"). Words with more capitals (AI, LLMs, ReAct, GitHub) or digits keep their case, and an all-capitals title keeps its short acronyms. A proper noun missing from the list comes out in lower case. The ledger keeps the database's title. A title ending in a question mark gets no full stop.

| Kind of work | How it is set (details from `ReferenceDetails`) |
|---|---|
| Journal article | "*Journal*, *volume*(issue), pages" or "Article n" |
| Proceedings paper | "In *Proceedings* (pp. 421–424). IEEE." |
| Chapter in a known book | "In A. Awad & D. Al Ahmari (Eds.), *Book title* (pp. 161–182). Publisher." (APA 10.3), editors only when the record names them; BibTeX `booktitle`, `editor`, `publisher` |
| Venue with "book series" in its name | A chapter (`ApaCitationBuilder.BookChapters`): counted apart in the venue-type sentence, its own slice in main.tex's venue pie (the paper page groups it with preprints and others), BibTeX `incollection` |
| arXiv preprint | "*Title* (arXiv:2607.02703). arXiv. https://doi.org/10.48550/arXiv.2607.02703" (APA 10.8); arXiv counts as its venue, so the self-check (check 8) does not note it |
| No journal around it, or a book (venue repeats title) | Title in italics, standing alone |

A venue field that holds a whole citation with the work's title in it is cut back to the proceedings after its last "In ", without date and place, keeping the pages (`ApaCitationBuilder.VenueFromCitation`); with nothing after the title it is left empty. In main.tex a reference ends with a full stop, except after its DOI or address. The list is sorted as APA 9.44 asks (`ApaCitationBuilder.ReferenceOrder`): letter by letter in the invariant culture, ignoring case, accents and italics markers, so "Öner" sorts with O and "Lee, J." before "Leeds, A.".

In-text citations stay numbers in the run's files, on the page and in the check, one per study. Only main.tex sets them as numbered styles do (`CitationMarkers.Tidy`, also used by the multivocal `PaperLatex`): numbers ascending and once, three or more in a row as "[1–4]", markers side by side merged ("[9][2][11]" becomes "[2, 9, 11]", `CitationMarkers.MergeAdjacent`), and a tie before a marker written onto a word ("economics[4]"). The numbers follow the alphabetical list, not the order of first citation.

`references.bib` and `references.ris` carry the same details: BibTeX `volume`, `number`, `pages` ("421--424"), `eid` for an article number, `publisher` for a proceedings paper, and `eprint` with `archiveprefix = {arXiv}`; RIS `VL`, `IS`, `SP`, `EP`, `PB` and `M1  - arXiv:...`. With a DOI, BibTeX gives only the DOI and RIS links the DOI, not the landing page.

### Reference enrichment

Search records have gaps: Scopus names the first author alone, OpenAlex writes some names family first, and few records carry volume and pages. `EnrichReferencesAsync` (`Report/ReferenceEnricher.cs`) fills them in code, with no model. For a study with a DOI it asks Crossref (`api.crossref.org/works/{doi}`, with `OpenSources:ContactEmail`), and OpenAlex (`works/doi:{doi}`) when Crossref does not know the DOI or gives no authors or venue. An arXiv DOI (10.48550) goes to the arXiv API by its number; a study found on arXiv already has its authors. A study not looked up is listed with the reason (`Skipped`). A preprint whose arXiv entry names a journal (`journal_ref`) is cited as the published version when a Crossref title search (`works?query.bibliographic=`) finds a journal or proceedings article with the same title and first author (`ReferenceMerge.Published`); it then counts as a journal article and keeps its arXiv number. Otherwise `JournalRef.Parse` reads the journal reference ("Auton. Agents Multi Agent Syst. 38(1): 4 (2024)" gives venue, volume, issue, article and year), and the "Preprint:" link stays.

Every answer is saved in `SourceResponses/` under a name from its address, with its SHA-256, and reused within the run. `ReferenceAnswers` reads Crossref names from their given and family fields, so no order is guessed. An answer counts only when its title names the same work (`ReferenceAnswers.SameTitle`), so a wrong DOI cannot bring another paper's authors. For a chapter, the book is the last `container-title` (`ReferenceDetails.Book`), with `editor` and publisher. `ReferenceMerge` fills gaps and never overrides the source's year, title or venue, except that a book series gives way to the book. An author list is replaced only when the source gave it in part, gave none, or the answer has more names, or as many with their parts known. `ReferenceDetails.EnrichedFrom` names each filled field and service, and `reference-enrichment.json` lists every lookup, filled field and unused answer, with the reference before and after. A service that is down leaves the reference as it was. Fake sources (`SourceFactory`) are enriched only when a test sets `ReferenceLookup`.

The methods text says in code how references were completed (`ReferenceEnrichmentText.Sentence`): how many were looked up and where, which were not and why, how many preprints were cited as published, which fields were gained, and that no model was involved. In the systematic review it ends the data collection item (PRISMA 9 to 11). A run without the file has no sentence.

The multivocal review enriches its formal pool the same way (`MultivocalReferenceEnrichment`). After extraction, `MultivocalRunner.References.cs` passes the extracted academic sources to `ReferenceEnricher`; grey sources are never looked up. The ledger keeps records as the database gave them, and each entry that filled a field keeps the completed reference (`Completed`). `MultivocalSearcher.LoadLedger` attaches the file (`MultivocalLedger.References`, not saved with the ledger), so the reference list, main.tex, `references.bib`, `references.ris` and `screened.ris` cite the completed reference. The extraction's methods end with the same sentence, about "extracted academic sources". `Program.cs` sets `ReferenceLookup` with the systematic review's details; tests set a fake or leave it off.

### Reference check

Right after the enrichment, each finished reference is compared in code with its record at Crossref, OpenAlex or arXiv, and a reference that differs or is not found is marked for the reader, never changed. [Page 16](16-citation-checks.md#reference-check) describes the check and `reference-reality.json`.

### Retraction check

Before the full texts are read, `CheckRetractionsAsync` (`Report/PrismaReviewEngine.Retractions.cs`, `Report/RetractionCheck.cs`) checks every included study with a Crossref DOI; DataCite DOIs are not checked, and a DOI Crossref does not find counts as not at Crossref, not as a failed check (`RetractionCheckEntry.NotAtCrossref`). It fetches the study's record (`works/{doi}`, saved where the enrichment reuses it). Only if that record names the same title does it ask `works?filter=updates:{DOI}` for notices, which carry their type in `update-to` and a source of `publisher` or `retraction-watch`.

| Finding | What happens |
|---|---|
| Retraction, withdrawal or removal | Excluded with the reason `retracted`; the reasoning names the notice, its DOI, source and date before the screening's own. The counts move from included to excluded, and the flow diagram shows "Retracted (n = 1)" on its own line |
| Correction, expression of concern, or a preprint whose record names its published version (`relation` "is-preprint-of") | Kept, and marked under its title in Table A.1, main.tex and the page (`IncludedPaperMetricRow.IntegrityNote`, `RetractionCheckText.Note`) |
| Check not completed, or service down | Kept as it was, with the reason on file |

`retraction-check.json` (in the archive, and as `RetractionCheck` in the ledger) lists every lookup, notice and outcome. The selection item ends with a sentence in code (`RetractionCheckText.Sentence`). A study whose check failed is never counted as having no notice: the sentence says "none of the 2 studies whose check was completed had a retraction" and that for the others it is not known. A published version is taken only from Crossref's relation; OpenAlex's locations put arXiv preprints under unrelated venues. Fake sources check nothing unless a test sets `ReferenceLookup`, and tests read recorded answers (`AuBtechReviewAgent.Tests/Report/Fixtures/`). The multivocal review does not run this check yet.

## Extraction and quality appraisal

`ExtractStudiesAsync` calls `StudyExtractor.ExtractAsync` for each study, a few at a time. The model fills a form (study type, method, sample, up to three key findings, limitations), chooses an MMAT 2018 category and answers its five criteria with yes, no or can't tell. Every value needs a verbatim quote, which `StudyExtractor` checks in code with the citation check's matching ([page 16](16-citation-checks.md#how-a-quote-is-matched)). An MMAT answer whose quote is not found becomes "can't tell". A study whose only text is a placeholder (the Scopus document type, "No abstract metadata available") counts as having no text: it gets `not_appraised` and is not classed. A non-empirical study (position paper, review) gets `not_empirical`, no answers, and a note instead of a table row. MMAT is never made a single score, as its authors advise. The result is `extraction.json` and `ReviewState.Extractions`.

Stricter checks come first (`StudyExtractor.StrictProblem`). Method and sample are at most 12 words and not a copy of the quote; a finding or limitation at most 30 words; a value may not drop its quote's % sign. An empirical study answers all five criteria by id, each yes or no with a found quote, and a full-text study may not answer "can't tell" to all five; it gets up to six more passages on data collection, analysis and how results follow from data. A failing answer is sent back; if it fails again it is asked once more and kept on the basic checks, with the problem in the study's `Note`. A study with no abstract and no full text is not sent: its basis is "no text", its category `not_appraised`, and the note and methods name it on its own. The note joins runs into ranges, as in "[2], [4]–[6], [10], [12] and [13]".

**Directed by the research questions.** With research questions, the extractor gets them and the objective (`ExtractionFocus`, `StudyExtractor.Questions.cs`). Passages are chosen by a weighted count (`ExtractionChunks`): a generic word (method, sample, results, limitations) or objective word counts once, a question word twice. The prompt asks for findings that answer a question, each naming it in `"question"` (`"RQ1"` or `"none"`); an unknown question sends the answer back (`QuestionProblem`) and becomes `"none"` on the last try. Up to two extra findings are allowed, and code keeps one only if it answers a question no kept finding answers (`PickFindings`). The question is saved as `KeyFindings[].Question`, and the methods say how questions directed the extraction. Without questions the prompt is the generic one, pinned by `Golden/extraction-prompt-no-questions.txt`. The multivocal MMAT appraisal of formal sources runs without a focus.

**Reused extractions.** The model is not fully deterministic at temperature 0, so every systematic extraction is cached under the kind `extraction`, keyed by `StudyExtractor.PromptVersion` (`extraction-v2`), the model and the whole prompt, text and questions included. A rerun gets the same values at no cost. A reused extraction is checked against the text again, marked `FromCache`, and counted in the methods. A failed extraction is never cached. Raise `PromptVersion` when the prompt changes.

**Acronyms written out** (`Evidence/Acronyms.cs`, `StudyExtractor.WriteOutAcronyms`). A bare "HIL" can be read as human-in-the-loop when the paper meant hardware-in-the-loop. After each extraction, fresh or reused, code finds the acronyms the paper defines ("hardware-in-the-loop (HIL)") as Schwartz and Hearst (2003) do: the short form's letters are matched from the last against the words before the parentheses, and the first must start a word. The first use in each finding gets the paper's long form, unless the long form or the parenthesised acronym is already there; the paper's first definition wins. Quotes are not changed, the prompt and cache key are unchanged, and the acronyms are saved per study (`StudyExtraction.Acronyms`).

**Secondary studies** (`Evidence/SecondaryStudy.cs`). A review among the included studies adds no new evidence. Code decides it from the paper's words: the title names a review design ("A survey of ...", not "a survey of 200 practitioners"), or the verified method quote does, and the model's study type names one too. With a review-design study type, a verified sample or finding quote naming "primary sources", "studies", "papers" or "articles" also counts. The study type alone never decides, and a primary study that only mentions a review is not counted (`Classify` returns kind, basis and text). Table A.2 adds "(secondary study: systematic review)" with a note; the methods name each one (`MethodsSentence`); each answer citing one gets a note on whether it rests only on secondary studies (`AnswerNote`, `ResearchAnswer.Note`); and the certainty table adds a "secondary study:" line in its Studies column (`SystematicCertainty.Sources`, `CertaintySource.Secondary`, `CertaintyAssessment.Secondary`, `CertaintyLatex.SecondaryLabel`), which shows even when the answers are not printed. The Review Output page shows the label and note. The article info counts every study whose title or study type names a review design (`SecondaryStudy.ReviewCount`).

**The appendix tables.** In main.tex, Table A.2 puts a dagger on every value whose quote was not found, explained in the note only when one occurs. Table A.3 shows MMAT as a traffic light (`RiskOfBias.For`): a green, amber or red dot beside Yes, Can't tell or No, so colour is never the only signal, and a "Met" column ("3 of 5") beside the answers. `RiskOfBias.Summarise` draws one figure per MMAT category, a bar per question split into yes, can't tell and no. main.tex has the same "Met" column, the title "Table A.3: Quality Appraisal (MMAT 2018)" and the key in the note.

## Writing the report

`GeneratePrismaChecklistReportWithRAGAsync` (`PrismaReviewEngine.ReportDraft.cs`) writes the PRISMA items as named steps sharing one `ReportRun`, in four files in `Report/`: `ReportDraft.cs` (outline, draft), `CitedSections.cs` (synthesis, discussion), `ReportFrontMatter.cs` (front matter, artifact, closing sections) and `ReportCitations.cs` (citation check, coverage, saving).

| Step | What it does | Code |
|---|---|---|
| Grounded context | Each paper's abstract and an equal share of its best chunks, labelled with its number, so one long PDF cannot crowd out others; about two chunks per paper, 40 to 120 in all | `GroundingContextBuilder.Build` |
| Methods | Eligibility, sources, search, selection, data collection and protocol, from the run's own numbers | `MethodsSectionWriter` |
| Thematic synthesis | One cited subsection per theme ([page 12](12-thematic-synthesis.md)), then the discussion ([page 18](18-discussion-and-answers.md)) | `RunThematicSynthesisAsync` |
| Peer review | Critique, then revision of sections with medium or high comments | `ReviewWriter.PeerReviewAsync` |
| Front matter | Title, abstract, rationale and objectives, written last | `ReviewWriter.WriteFrontMatterAsync` |
| Artifact | Diagram, table or list ([below](#the-artifact)) | `ArtifactBuilder.BuildAsync` |
| Plain prose | Markdown turned back into prose | `ProseCleaner.Clean` |
| Citation checks | Every citation checked and repaired ([page 16](16-citation-checks.md)) | `Grounding.CheckAndRepairAsync` |
| Save | `prisma-report.json` | `ReportCitations.cs` |

**Outline, draft and fallback.** The outline (`ReviewWriter.WriteOutlineAsync`, shared) maps the evidence into themes with claims and reference numbers. The draft is one JSON call with title, abstract, rationale, objectives, synthesis and discussion. In the systematic review both are lazy fallbacks (`ReportRun.Fallback`), built only when the thematic synthesis falls back or the front matter fails, so a normal run saves about 6 % of its tokens and has no `grounded-outline.txt`. The draft writes no diagrams; an older run's Mermaid and TikZ blocks (`[MERMAID_START]`, `[TIKZ_START]`) are still shown, and TikZ reaches main.tex only through the check on [page 15](15-paper-and-latex.md#the-latex-pipeline). The multivocal outline uses each source's verified findings and one excerpt of its text (`MultivocalWriter.OutlineExcerpts`), without a codes line, to keep its one prompt small. When `Synthesis:ThematicSynthesis` is off or coding fails, `GenerateCitedSectionsAsync` writes the synthesis (3 to 8 paragraphs) and discussion (3 to 5) in one call against the outline, and the reason is in `thematic-codebook.json` and the synthesis methods.

### Automated peer review

One call critiques the sections for depth, citation coverage, grounding and over-claiming (in the fallback, `PeerReviewAndReviseAsync`). Critique and revision get facts counted in code: the run's counts, each study's design, the studies left out of the themes, and each theme's studies, marked when it rests on one. The critique judges claims about studies only against these facts (`ReviewWriter.CritiqueFactsRule`), never asks a theme for outside studies, judges a one-study theme on faithfulness rather than comparison (`OneSourceThemeRule`), and with research questions checks that each section serves its question. Sections are named by heading in the feedback, not by internal id (`ReviewWriter.NameSections`), and a theme's revision prompt names the theme's studies.

The original is kept when a revision drops a citation or cites outside the list (`ThematicSynthesis.RevisionProblem`), or cites a study outside its theme that the section did not already cite (`ReviewWriter.OutsideTheme`). An uncited sentence that reads across studies, such as a gap, is correct without a citation; the critique is told so (`ReviewWriter.CritiqueOwnReadingRule`), and the revision prompt carries the own-reading rule. `ReviewWriter.OwnReadingCitationAddedProblem` matches each cited own-reading sentence of the revision to its most alike earlier sentence (four in five words of the shorter); if that was uncited, the revision is sent back once and then rejected. A sentence already cited before is not held against it, and a new one is held to the writing step's rule of no single citation. These rules hold for theme sections and discussion in both kinds of review. Everything goes into `peer-review-feedback.json`.

### Title, abstract and introduction

`ReviewWriter.WriteFrontMatterAsync` writes these last, from the finished sections and facts counted in code: records identified, each non-zero removal before screening, screened, included, excluded (with the records the peer-review filter took out, named in brackets, so the counts add up as in the methods; #1105), full texts, themes, the peer-review filter and who screened, plus, in the systematic review, each study's design and how many studies sit in no theme. Code checks the answer: the abstract uses only numbers in the facts or results; abstract and objectives cite nothing; the title has at most 25 words; the rationale cites only the list. If the step fails, the draft's versions are used and the style ledger says so. The facts name venue types with nouns (`MethodsSectionWriter.VenueNoun`: "1 article in a transactions journal"), and section 1.2 only counts the questions listed under it. A kind of review adds abstract checks through `abstractRule`:

| Check | What it asks |
|---|---|
| `PrismaReviewEngine.AbstractCountsProblem` | An abstract giving both records identified and screened also gives every removal between them (duplicates, outside the years, over the cap, not screenable); one count alone is left alone |
| `PrismaReviewEngine.AbstractUnplacedProblem` | An abstract naming the themes or the number of studies also gives how many sit in no theme, in digits or words |
| `AbstractFrame.RepeatedCountsProblem` | A structured abstract's findings that speak of records and give the records identified or screened again, right after the counts written in code (#1115). A soft check, sent back once, then kept with a note |
| `MultivocalFrontMatter.AbstractProblem` | Grey and academic counts stay apart: the facts give each count per pool (`MultivocalFrontMatter.Facts`); a number within two words of "grey" or "academic" that counts the other pool, or a quality-threshold sentence with both pools' total and no grey count, is sent back. A number it cannot tie to a pool (after "of" or "are") is left to the shared check. A grey-only review is not affected |

**The systematic abstract follows PRISMA 2020 for Abstracts (#1030).** The abstract is the part most readers see, so its method and its counts are written in code, as rule 2 of AGENTS.md asks for the rest of the paper. `AbstractFrame` builds five parts from the same ledger values as the methods section. The objectives quote the protocol's objective and list the research questions, or point to the methods when the questions run past 45 words. The methods name the sources and the day of the search (or say the day was not recorded), the eligibility criteria (quoted, or pointed to when one runs past 30 words), the year range and the peer-review filter, the MMAT appraisal and the synthesis. The results open with the flow counts: records identified, every removal before screening, screened, included, themes and the studies placed in no theme, with zero in words. Funding gives the run's statement or "To be completed by the authors.", and registration says the review was not registered and whether its protocol was fingerprinted. The model writes only four parts: the background, the findings that follow the counts, the limitations of the evidence and the interpretation. The prompt says the counts already give the records identified, removed and screened, so the findings start with what the studies found. All four are required, they are checked like the one-paragraph abstract, and the abstract rules above read the whole assembled abstract. The model's parts may use the words the code leaves of 300 (`AbstractFrame.WordLimit`, at least 100); a longer answer is sent back once as a soft check. The parts are printed in PRISMA order under their headings (Background, Objectives, Methods, Results, Limitations, Interpretation, Funding, Registration), as bold run-in headings in main.tex and as headed paragraphs on the paper page. The language edit gets only the model's four parts and is kept only when the headings come back unchanged. When the front matter fails, the first draft's one-paragraph abstract is used as before. The multivocal review passes no frame, so its prompt and abstract are unchanged.

| Abstract part | Written by | PRISMA 2020 for Abstracts items |
|---|---|---|
| Title | the model, renamed in code for a pilot search | 1 |
| Background | the model | none (context) |
| Objectives | code, from the protocol | 2 |
| Methods | code, from the ledger | 3 to 6 |
| Results: the counts | code, from the flow counts | 7 |
| Results: the findings | the model | 8 |
| Limitations | the model | 9 |
| Interpretation | the model | 10 |
| Funding, Registration | code | 11, 12 |

**The rationale.** Every sentence but the last ends with a citation and states the problem without a result figure; the last, uncited, says what is not yet known. One with no citation, or a number not in the facts, is sent back. After the language edit, `ReviewWriter.CitedSentencesOnly` keeps the cited sentences and the closing gap sentence if it passes the discussion's check (`UncitedAttribution`), and drops other uncited sentences, so the objectives carry the goal and questions, logging what went under "Rationale (cited sentences only)" in `stylistic-transformation-ledger.json` or the style log of `mlr-paper.json`. Its citations are then checked with the rest. The rationale may not open on one weak source as fact. Weak sources, with reasons in code (`EvidenceSource.Weak`), are non-empirical, textless, unextracted, or failing over half their MMAT criteria (`SystematicEvidence.WeakBecause`), or a 3rd-tier grey source (`MultivocalEvidence.Weak`). The prompt lists them under WEAK EVIDENCE, and `ReviewWriter.WeakOpeningProblem` sends back, at most twice, a first sentence that cites one alone without a word like argues or suggests, noting each send-back in the writing notes.

### The language edit

`LanguageEditor` rewrites the abstract and rationale, and the objectives when there are no research questions, into plain technical English based on ASD-STE100, kept at about 80 per cent so it still reads as academic English. It never claims STE compliance, since the approved-word dictionary is not used. The prompt (`language-edit-v6`, pinned in `Golden/prompt-versions.txt`) asks for "clear, direct academic prose", and each before and after pair, with the version, goes into `stylistic-transformation-ledger.json`.

| Kept from ASD-STE100 | Relaxed |
|---|---|
| Sentences of 25 words as a target; over 30 is a fault to split | No approved-word dictionary or single meaning per word |
| One topic and at most 6 sentences per paragraph | Rhythm may vary; normal connectives |
| Active voice where the actor is named; never the first person, so a methods passive stays | Semicolons, sparingly |
| Simple tenses; verbs, not nominalisations; noun clusters of at most 3 words; no dropped articles; one term per concept; no filler adjectives | |

Code checks the edit (`Synthesis/PlainEnglish.cs`, via `CheckRewrite`), splitting sentences after a full stop but not in a citation or after e.g., i.e., et al. or an initial, and counting words without markers. A rewrite is refused, and the earlier text kept with the reason, when it changes a number or citation, drops a quotation or technical name (two capitals, or a letter and digit); still has a sentence over 30 words after one send-back; breaks a count from the items it announces (`AnnouncedCount`: items after a colon, dash, "namely" or "such as", or in sentences opening "First", "Second"); or, in cited text, leaves more uncited sentences than before (`LanguageEditor.UncitedSplitProblem`), since the rationale keeps only cited sentences. Text whose counts never had a list is not judged on them, and the uncited abstract and objectives are not judged on splits. The prompt asks to keep a count with its items in one sentence, and to end each sentence of a split with the marker. Over-long noun clusters (skipping quotes, citations, brackets, numbers and capitalised words) and paragraphs are only flagged. Each entry records `Before` and `After` measurements (sentences, mean length, share over 25 words, share passive, longest sentence) and the `Flags`, which the self-check's readability check (check 10) repeats per part. The multivocal review edits its abstract and rationale the same way, logged in `mlr-paper.json`, without a self-check yet.

### Plain prose

`ProseCleaner.Clean` removes heading lines, turns list items into sentences (citations kept), takes pipe tables out, and strips emphasis, code and link markup; each change goes under `FormattingChanges` in `citation-audit.json`. Every writing prompt carries `ProseCleaner.PlainProseRule`. Citations get one form. A repeated end citation of a study the sentence names as its subject goes ("[5] warns that governance can fail [5]." loses the last marker, `DropRepeatedCitations`), as does one closing a clause right after the same subject; a marker ending its own clause ("Loops recover [3]; audits help [3].") stays. Side-by-side markers merge and sort, a marker gets a space before it, and a bare marker as subject is named: "Study [9] describes" ("Source [9]" in a multivocal paper), also after a glued stop ("[1, 2].[1] proposes") or an opening clause before an -s or -ed verb, but not after another marker, "et al." or "e.g.".

### Saving, sections and declarations

`prisma-report.json` holds the `PrismaReport`: `SynthesisResultsItem` (overview), `SynthesisSections` (themes), `SynthesisMethodsItem` (item 13d, by `ThematicSynthesis.MethodsText`) and `CoverageSummary`, which counts the studies cited in the overview, themes and discussion only and says why others are not cited. If anything throws, a report with the error is written and `FailureMessage` explains it.

The page and main.tex share one section list: results open with "Overview of the Synthesis" (4.1), the discussion with "General Interpretation" (5.1), then items 23b to 23d (`ReviewPaper.ResultsOverviewHeading`, `DiscussionOpeningHeading`; the grey paper leaves them empty). A theme's heading is always its codebook name (`ReviewWriter.WriteThemeAsync`). `PaperDeclarations` writes Registration and Protocol (`PrismaReviewEngine.NoProtocolText` for runs before protocols), Support and Funding (the run's text, or "To be completed by the authors." when it has none or only the old configuration hint), Availability of Data and Code, Use of Artificial Intelligence, and placeholders for Competing Interests, Ethics Approval ("Not required") and CRediT Author Contributions. The title block has an author placeholder (`ReviewPaper.Authors`) and keywords sit under the abstract (`ArticleKeywords`).

The statement on AI use never claims the authors reviewed the output. It names the language edit and says the model chose the concept map's content and code drew it. Following RAISE and the 2025 statement of Cochrane, Campbell, JBI and CEE, `AiUseSteps` names model, days and calls per step, and `AiUseOversight` what a person checked, how each step was validated and its limits; without the human screening check it says nobody confirmed a screening decision. These replace the older sentences on the human check and the kappa, so nothing is said twice. An appendix gives short versions for Elsevier, IEEE, ACM, Springer Nature and Wiley ([page 6](06-web-app-and-operations.md)), each with a sentence pointing to the steps. The multivocal paper gets the same, with no fixed affiliation.

### Reporting checklists

Each checklist is computed from the ledger, and what the tool does not do is marked as not done, with the reason. The appendix order is the records table, RAISE, PRISMA-S, SWiM, AMSTAR 2 with ROBIS, then PRISMA 2020 (Tables A.5 to A.10 in the golden paper).

| Checklist | Class | What it reports |
|---|---|---|
| Records per source | `SourceCounts` | Per source: returned, duplicates, outside the years, over the cap, on to screening; citation chaining as its own source. The self-check adds it up against the flow diagram; a difference is a fault |
| RAISE | `RaiseChecklist` | 13 points; PRISMA-trAIce is named as not endorsed by the PRISMA Executive |
| PRISMA-S | `PrismaSChecklist` | 16 items; registries, browsing, contacting authors and PRESS not done; prior strategies and updates not applicable |
| SWiM | `SwimChecklist` | A methods subsection "Synthesis Reporting to SWiM": grouped by coded themes (not planned in the protocol), no standard metric, no vote counting, ranking or heterogeneity, certainty only when rated, the evidence map, tables, results by theme and limitations; `Rows` maps nine items, 2 and 5 not done. A run with no themes says it was grouped by the outline step |
| AMSTAR 2, ROBIS | `Amstar2Checklist`, `AmstarFacts` | A self-appraisal, below |

AMSTAR 2's 16 items (critical ones starred) get Yes, Partial yes, No or Not applicable with a reason. Yes needs proof in the ledger; the one Yes is item 13, which needs a certainty rating. Model-only selection is No, Partial yes when a person checked some decisions; a second prompt is never a second reviewer. Extraction is never in duplicate. Protocol and search are at best Partial yes (unregistered; no registry, grey literature or expert). Items 11, 12 and 15 are Not applicable without a meta-analysis, and items on studies in a run without studies. Reasons name the true cause: item 1 whether questions, criteria or both are missing; item 4 "only 1 database was searched" or "no database was searched", and "no search table was written". The note says there is no overall rating, as AMSTAR 2's authors advise and since the tool does not judge its own review. The four ROBIS domains get one sentence each, with no rating of concern. `Amstar2Checklist.Weaknesses` closes the Limitations of the Review Process from the same rows, and item 13d points to the SWiM subsection.

### Pilot searches

A run with fewer than 50 records per source or fewer than 100 identified is a pilot (`Report/SearchAdequacy.cs`). Its limitations end with a sentence saying so, with the cap and count in other words than the limitations paragraph, which names the cap once; the abstract's facts forbid "comprehensive", "systematic (literature) review" in the title becomes "pilot systematic search" in the title's own case, without doubling a "pilot" the model wrote (`SearchAdequacy.Title`), the kicker reads "Pilot systematic search" (`ArticleInfo.Kind`, also used by the suggested citation and main.tex's header comment) and "AI-GENERATED PILOT SYSTEMATIC SEARCH" in main.tex, and PRISMA row 1 says so. The included-set paragraph names a most common year only when over half the dated papers share it. The methods use the singular for one record that could not be screened, "both sources" for two, and "they came from arXiv" for more than one reference skipped for that reason.

## Thematic synthesis

The coding, the codebook and the theme subsections are on [page 12](12-thematic-synthesis.md). The discussion, the answers to the research questions and the closing sections are on [page 18](18-discussion-and-answers.md).

## Certainty of the evidence

Each answer to a research question gets a rating of high, moderate, low or very low, inspired by GRADE-CERQual and GRADE (`Synthesis/EvidenceCertainty.cs`). It is computed in code, with no model, whenever the report page is shown or the archive built (`Modules/Systematic/SystematicCertainty.cs`), so it follows checked edits and older runs get it. The method calls it an automated approximation. The evidence is the studies an answer cites plus those of the themes mapped to its question. The rating starts high when all are empirical, moderate when at least half are, otherwise low (only studies whose design was read count: one with no text, not appraised, is named in the starting reason and left out of the count, issue #1198), and drops a level per serious concern. A concern is serious when over half the studies are affected (`CertaintyRule`, written to `certainty.json`).

| Domain | Lowers the rating when | Not assessed when |
|---|---|---|
| Methodological limitations | over half the studies fail over half their MMAT criteria ("can't tell" is no failure) | never |
| Abstract only | over half were read from the abstract only or had no text | never |
| Coherence | over half were placed in the question's theme by only one of the two codings | no second coding |
| Adequacy | the answer rests on fewer than two studies | never |
| Relevance | over half have no code naming the question | no code names it |

A sensitivity check counts what each answer rests on without abstract-only studies and without those failing over half their MMAT criteria, and names themes that would keep none; an answer left with fewer than two studies does not hold, and one that started with fewer is named so. The starting reason counts its words ("The one study is empirical", "Both studies ...", "Neither study ..."). A question without evidence is not rated. The methods gain "Certainty of the Evidence" (item 15), the results a summary and a table of concerns (item 22) after the evidence map and a table artifact. Printed answers carry a phrase like "(low certainty: three studies, two read from the abstract only)". A systematic conclusion is prose, so a sentence after it gives the certainty (`EvidenceCertainty.ConclusionSentence`); the two summary sentences appear once, with the table, and the Conclusion repeats them only if an answer names no certainty. The Review Output page shows the phrases and the table.

## The artifact

On the dashboard the reviewer chooses an extra output: a concept map, a flowchart, a comparison table, a bullet list, a custom request or nothing, with an optional instruction. `ArtifactBuilder.BuildAsync` (stage `artifact`) builds it from the final theme sections and discussion only. The instruction passes the input check and goes in with `PromptSafety.ReviewerInputNotice`. The model never writes diagram code: it returns JSON (nodes and edges, columns and rows, or items) that code validates (ids exist, rows match columns, sizes limited, every `[n]` in the list), sending it back once on a problem. `ArtifactBuilder.ToMermaid` draws the page diagram with quoted labels; tables and lists become LaTeX tables and lists. If nothing can be built, the report says so, and the synthesis methods say what was built and how.

A concept-map box names a concept: at most eight words (`ArtifactBuilder.MaxConceptWords`), a noun phrase, a citation only at its end, and no result-claiming word from `ReviewWriter.ThinOverclaimWord`. The prompt states it (`ConceptBoxRule`), `ConceptBoxProblem` checks it with one send-back, and boxes still breaking it are dropped with their links and listed in `ReviewArtifact.DroppedBoxes`, never below two boxes. End citations stay allowed because the link check needs the studies two boxes share. Flowcharts, tables and lists are not held to this rule. Every label, cell and item is a field (`artifact-n1`, `artifact-r2c3`, `artifact-b4`) in the citation checks. After repair, `SetText` writes texts back and `Compact` removes deleted boxes; each box keeps its field (`ArtifactNode.Field`, `PinFields`) so verdicts do not shift; what then happens to a concept map is on [page 12](12-thematic-synthesis.md). The page points to the appendix table "Cited Boxes in the Diagram" (Table A.4, or A.2 without extraction, `ReportOutline.CitedBoxes`); tables and lists keep clickable citations in place, and main.tex puts citations inside the figure.

**Links** (`Synthesis/ArtifactLinks.cs`). A link claims how two findings relate. `PrismaReviewEngine.FinishArtifactAsync` checks each as one sentence, "<from> <label> <to>", citing only studies both boxes cite (at most three), with a second check and no repair. A link with no shared study is not sent. A link is a finding only when a shared study supports it with a found quote; otherwise it is the review's own reading (`ArtifactEdge.Check`), drawn dashed in Mermaid (`-.->`) and TikZ, with the caption "Dashed links are the review's own reading: no single included study states them." Links are never reworded; if the check fails all are dashed; older runs without `Check` keep solid links. The prompt asks for links a study states and says dashed ones should be rare. `ArtifactLinks.CapReading` keeps every supported link and the first three dashed ones, in code, and never adds or removes a box; a box left without a link stays. `ArtifactLinks.TidyLabels` drops citations from dashed links, never prints "(review reading)", and blanks a label holding a result figure. A label that says where something is reported ("reported under", "described", "under", "see") is a pointer, not a relation: `ArtifactBuilder.LinkLabelProblem` sends it back once, and on the last try the label is emptied and kept with its reason in `ReviewArtifact.DroppedLabels` (issue #1202). `artifact-links.json` keeps every decision and the model's label, with `Dropped` and `DroppedReason`; `ReviewArtifact.LinksDropped` counts them. The synthesis methods give the counts, and the AI statement says links were checked.

**In main.tex** `ArtifactTikz.Draw` (via `ArtifactBuilder.ToTikz`) lays out the diagram. Loop-closing links are left out of the layering; boxes go in layers by longest path, ordered within a layer by the mean place of the boxes pointing at them, and centred. Neighbouring-layer links run straight; any other link runs through the gap after its source, along a lane above a concept map (right of a flowchart), and in through the gap before its target, so none crosses a box. Boxes are square, and `\adjustbox{max width=\linewidth, max totalheight=0.8\textheight}` only ever shrinks the figure. Figures and wide tables leave the two columns together and return once (`PaperLatex.Build`), in both kinds of review.

## The citation checks

Every citation goes through a chain of checks in code before the paper is saved: a range check, a support check that needs a verbatim quote, a second check for weak verdicts, two repair passes, a sense check of repaired paragraphs, and a dagger on every sentence the check could not confirm. The reviewer can check one citation again, or edit a sentence and have its citations checked. All of this, with `citation-audit.json` and the counts in the methods, is on [page 16, Citation checks](16-citation-checks.md).

## main.tex and the self-check

Even margins, the LaTeX pipeline and the self-check of a finished paper are on [page 15](15-paper-and-latex.md).

## Where to look when a report looks wrong

| Symptom | Look in | Likely place in the code |
|---|---|---|
| A claim is not in the cited paper | `citation-audit.json` (verdict and quote) | Cited sections prompt, peer review, `CitationSupportChecker` |
| A theme is missing | `thematic-codebook.json` (themes, `FallbackReason`) | `BuildCodebookAsync`, `RunThematicSynthesisAsync` |
| An included study is never cited | `thematic-codebook.json` (`Uncoded`, `Coverage`, `NotCited`) | Coding prompt, `ReviewWriter.WriteThemeAsync` fill pass |
| A citation was changed or dropped | `citation-audit.json` (`Repairs`, `RemovedCitations`) | `CitationRepairer.RepairAsync`, `SecondPassAsync` |
| Many orange or red citations | `citation-audit.json` (`AttributedText`, `SecondVerdict`); the Metrics page by section, evidence and papers per sentence | Writing prompts, `AttributedClause`, the rubric |
| An extraction value looks invented | `extraction.json` (`QuoteVerified`) | `StudyExtractor` |
| Methods disagree with the funnel | `transparent-process.json` stats | `MethodsSectionWriter` |
| A study has no full text | `FullTextSources` in the ledger | `FullTextDownloader` |
| A full text reads like instructions | `FullTextFlags` in the ledger | `PromptSafety.Find` |
| Text lost invisible characters or page parts | `FullTextFlags` (`Removed`); `HiddenText` in `multivocal-pages.json` | `HiddenText` |
| Wrong venue or year in a reference | the record in `SourceResponses/` | the source's parser, `ApaCitationBuilder` |

### Long pages in a multivocal review

A grey page is cut into passages of 300 to 600 characters along its lines (`PassageSelection.Lines`), and a long page is sent as some of them (`GreyPageText`). Extraction of a page over 8,000 characters gets its first two passages and the twelve sharing most words with the map and questions, as a formal full text does (`FormalExtractionText`). The quality check sends pages up to 12,000 characters whole. A longer page is sent as its start and end (at least 1,200 characters each, for title, author, date, references and about-the-author); then, for each Table 7 item answered and an opinion piece's claim, the unchosen passage with most of the item's cue words (`GreyPageText.ItemWords`, matched on six letters, common words counting half); then the passages most about the topic, up to 10,000 characters. Non-adjacent passages are joined by `[passage break]`, and a quote counts only within one stretch (`PassageSelection.QuoteFound`). Each source records what was sent in `Passages`, the method counts long pages read this way, the prompts say so (`grey-extraction-v3`, `grey-quality-v4`), and the cache key holds the text sent.

`GreyPageTextTests` puts one sentence per item in the middle of long synthetic pages (`LongGreyPages`): each is kept on pages of 15,000 to 120,000 characters, with about 10,000 to 11,000 sent. Reworded points can be missed. Of 18 sentences written after the cue words were last changed, those for 2.5 (a question asked as a question), 3.1 (balance without words like "advantages" or "trade-off") and an opinion piece's claim were lost from the middle of a 40,000-character page; of the set used to choose the cue words, 2.1 and 2.5. The test pins these counts, so a change that loses more fails.
