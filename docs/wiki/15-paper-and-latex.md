# 15. main.tex, the LaTeX pipeline and the self-check

Every run ends with a paper. Besides the report page, it is written as `main.tex`, a LaTeX manuscript a researcher can compile, edit and submit. This page covers how that file is built so that it compiles safely and looks tidy, and how a finished systematic paper checks itself the way an editor would read it. The paper's content and where each part comes from are on [page 4](04-evidence-and-report.md) and [page 5](05-ledger-and-archive.md#how-maintex-is-built); this page picks up where they stop.

## The rapid review's brief

A rapid review is a short, summary-like brief rather than a full paper ([decision 0021](../decisions/0021-rapid-review-design.md)). Its run groups the findings into at most three themes (`RapidProfile.ThemeCap`) and does not write a discussion, answers to the research questions, or the closing parts (implications, future research, conclusion). The peer review still reads every theme, and every citation check stays. Nothing is missing on purpose, so the report keeps those parts empty and adds no "could not be written" notice.

Its `main.tex` uses the same builder as the systematic paper. The label reads "AI-generated rapid review", the section that holds the limitations is called Limitations (`ReviewPaper.DiscussionHeading`), and the paper ends with "Gaps in the evidence" in place of a conclusion. `RapidBriefText.Gaps` writes that section in code from the codebook: the themes that rest on one study, the research questions no included study spoke to, and the included studies that fit no theme, followed by a reminder that a rapid search can miss what a full one would find. The search limits are written in code too (`RapidLimitsText`, #1430): the protocol states them before the search with the reviewer's reason for the years; the method says what they removed (the records in another language, and the records with no language that were kept); and the limitations name each shortcut with its likely bias (the years, English only, the records per database, no citation chaining), following the Cochrane guidance to report restricted methods (R24).

Since #1442 the brief has its own layout on the shared report style (`PaperLatex.Brief.cs`, chosen when `ReviewPaper.Brief` is set). It keeps the header, preamble and front page of every report, but sets one column and names the abstract Summary. The table shows what each part holds and who writes it.

| Part | What it holds | Written by |
|---|---|---|
| Summary | Five sentences: the topic; the sources, years and counts; the themes; one finding; the shortcuts and the audit's kappa | Code (`RapidSummaryText`), except the fourth sentence, which is the first sentence of the findings in the run's checked abstract (else of its interpretation) |
| Scope | The topic, the reviewer's aim, the research questions and the years with their reason, then the model's checked rationale | Code, then the model |
| How this overview was made | A soft box with the counts and the shortcut table: each of the six shortcuts, what this run did and its likely bias | Code (`RapidShortcutText`) |
| Findings | The results overview, at most three themes, and the results' figures and tables | The model, with every citation checked |
| Evidence table | One row per included study: type, sample or setting, the first key finding (with a dagger when its quote was not found) and the MMAT criteria met | Code (`RapidEvidenceTable`) |
| Gaps in the evidence, Limitations, Declarations | As before | Code |

The references follow on a new page, and the appendix after them keeps everything the full paper has: the full method, the flow diagram and charts, and the appendix tables. So the brief itself stays short and nothing on file is lost. The golden file `Golden/rapid-main.tex` pins the whole brief of a fake rapid run, and CI compiles it with the other golden files. The systematic paper and its golden file are unchanged.

The appendix's method text and checklists were written for the full paper, so in a brief they point to the brief's own parts (`PaperLatex.BriefPointers`, #1448): "Full method" for the method, "Findings" for the results, "Limitations" for the discussion's limitations, "Scope" for the introduction and "Summary" for the abstract. The coverage note under the findings says what the findings cite, since a brief has no discussion. The brief leaves out the PRISMA 2020 for Abstracts table, because the summary takes the abstract's place, and the PRISMA 2020 checklist says so for items 1, 2 and 23a. Before that checklist comes a table of the six items that the interim reporting guidance for rapid reviews adds to PRISMA 2020 (PRISMA-RR; Stevens et al., 2024; `PrismaRrChecklist`, #1443).

| PRISMA-RR item | Status in a brief |
|---|---|
| RR1 Decisions planned in advance | Reported: the kappa fallback is in the protocol, and the brief says whether it fired |
| RR2 How it differs from a systematic review | Reported: the shortcut table |
| RR3 Involvement of knowledge users | In part when the reviewer said who the overview is for (the scope names them); not done when they did not. Whether those people took part, and when, only the authors can add |
| RR4 Authorship and a contact, RR5 Acknowledgements | Left to the authors |
| RR6 Peer review | Reported: the front page says the brief has not been peer reviewed |

The same six items are extra rows of a rapid run's self-check (`PaperSelfCheck.PrismaRr.cs`), after the thirteen checks every paper gets. A reported item passes, an item left to the authors and RR3 (in part or not done) are notes, and an item the run should report from its own record but cannot (no record of the targeted second screening, no shortcut table) is a fault. A brief's self-check also expects only its findings, not a discussion or closing parts, and does not ask for a separate answer to each research question.

## Even margins in main.tex

Both kinds of review build their main.tex through `PaperLatex.Build` (`Report/PaperLatex.cs`), so they share one page layout. The page has the same white space on all four sides. `\usepackage[a4paper,margin=20mm,includefoot]{geometry}` puts 20 mm between the paper's edge and the text. `includefoot` counts the page number inside the bottom margin, so the number sits 20 mm from the foot as the first line sits 20 mm from the top.

The harder part is text that runs into the right margin. TeX breaks a line only at a space or a hyphen, so a long address, a DOI or a commit hash would stick out of its column, its table cell or the page. Four things prevent that.

| Problem | What main.tex does |
|---|---|
| A web address | It is a `\url` link, which the xurl package may break anywhere |
| A hash, a time stamp or another long word | `LatexBreaks.Allow`, the last step of `PaperLatex.Escape`, lets LaTeX break a word of 20 characters or more after "/", ".", "_", "=", "?", "&", "#" and ":" when a letter or digit follows, and every 6 characters of a run of letters and digits that holds a digit. A break point prints nothing, and no hyphen is added |
| The multivocal flow diagram with two arms | Shrunk to the text width when wider (`adjustbox`, `max width=\linewidth`) |
| A table in one of the two columns of the multivocal paper | Written as a stack of one-row tables of the same column widths (`MultivocalPaperParts.ColumnTable`), so the column breaks between rows and a long "Cited" list cannot run off the page |

`\emergencystretch` of 2 em is the last resort for a justified line that cannot otherwise be filled. Measured on four papers, the result is no overfull line and no gap between the left and right margins.

| Paper | Overfull lines before | After | Widest overrun before | After |
|---|---|---|---|---|
| Systematic golden main.tex | 1 | 0 | 0.9 mm (page 1) | 0.0 mm |
| Systematic run c5ff8a41 | 5 | 0 | 10.0 mm (appendix DOIs) | 0.0 mm |
| Systematic run cce1c6e4 | 5 | 0 | 34.7 mm (commit hash) | 0.0 mm |
| Multivocal run 50e9a8e3 | 15 (and 2 overfull pages) | 0 | 57.0 mm (archived addresses) | 0.0 mm |

`PaperMarginsTests` pins the preamble and the break points. Where pdflatex is installed it also compiles a paper full of long addresses; the CI test runner has none, so there it checks the markup only, and the separate "Compile main.tex" job compiles the golden papers. `MultivocalPaperMarginsTests` pins the flow diagram's box and the one-row tables. The printed web report has even margins too: `@page { size: A4; margin: 15mm; }` in `Styles/tailwind.input.css` ([page 6](06-web-app-and-operations.md#printing-a-report-and-the-statement-on-ai-use)).

## The LaTeX pipeline

Every main.tex is written in code by `PaperLatex.Build`. Every piece of text from a source, the model or a user goes through one escape, `PaperLatex.Escape`, with `Prose`, `Heading` and `EscapeReference` built on it. A backslash, a brace, `%`, `#`, `^` and `~` therefore print as characters and never run as LaTeX. The source names and exclusion reasons of the PRISMA flow diagram and the labels of the pie charts use the same escape.

The platform pie and the sentence "By the source that first returned them" give studies found by citation chaining as their own source, not as the database whose id they carry (`PrismaReviewEngine.SourceLabel`, from the row's `Origin`; runs made before #1163 have no origin and keep the database). The venue pie counts Transactions among the journals, and a pie's legend leaves out a group with no studies.

```mermaid
flowchart LR
    T["Text from sources,<br/>the model or a user"] --> E["PaperLatex.Escape<br/>then LatexBreaks.Allow"]
    D["Flow diagram, figures,<br/>tables, artifact"] --> C["Drawn in code"]
    K["A TikZ block<br/>the model wrote"] --> V{"TikzDiagram.Check"}
    V -- passes --> R["Drawn again<br/>with fixed styles"]
    V -- rejected --> X["Left out, reason<br/>in diagram-check.json"]
    E --> M["main.tex"]
    C --> M
    R --> M
```

| What reaches main.tex | How it is made safe |
|---|---|
| Text of every section, table and caption | `PaperLatex.Escape` and its variants |
| Flow diagram, figures, tables, artifact | Drawn in code; labels through `PaperLatex.Escape`; numbers in the invariant culture |
| A TikZ block the model wrote (first draft, older runs) | Checked by `TikzDiagram.Check`, then drawn again in code, or left out |

The first draft's prompt asks for no diagram code, but a model can still answer with a `[TIKZ_START]` block. A poisoned source could steer it into `\input{/etc/passwd}`, `\openin` and `\read`, or `\write18`. `Report/TikzDiagram.cs` therefore reads such a block as boxes and arrows only. A box is `\node[...] (id) at (x,y) {label};`, optionally placed next to an earlier box. An arrow is `\draw` or `\path` from box to box with `--`, `-|`, `|-` or `edge`, an arrow style and an optional label.

Anything else rejects the whole diagram. That includes any other statement, a label that holds a command (other than `\\`, `\%`, `\&`, `\_`, `\#` and `\$`), unbalanced braces, an arrow to a box that is not drawn, too many boxes or arrows, and a `^^` character code. It also includes any command that reads or writes a file, runs a program, defines a macro or changes how TeX reads characters (`\input`, `\include`, `\openin`, `\openout`, `\read`, `\write`, `\immediate`, `\catcode`, `\def`, `\let`, `\csname`, `\usepackage` and more).

A diagram that passes is drawn again by `TikzDiagram.ToLatex` with fixed styles: the model's options are dropped and its labels escaped. When the report is written, `TikzDiagram.Checked` keeps the block only if it passes, and writes the decision, with the reason for a rejection, to `diagram-check.json` in the run folder, which is in the archive. When main.tex is built the block is checked again, so an older run gets the same treatment. A rejected diagram is left out with a LaTeX comment that names the file. `TikzDiagramTests` holds the rejected and accepted cases and the attack set's LaTeX cases: titles, abstracts, the synthesis and answers holding `\input`, `\write18`, `\openin`, `\catcode`, `\def` or `^^5c` come out escaped.

Two golden papers pin main.tex line by line: `Golden/systematic-main.tex` (`ReviewPaperTests`, a fake systematic run) and `Golden/multivocal-main.tex` (`MultivocalGoldenPaperTests`, the module kit's grey literature run). Dates, run ids, fingerprints and the tool's version are blanked. A deliberate change to a paper regenerates its golden file in the same commit, with `UPDATE_GOLDEN=1`, and the failure message names the first line that differs. CI compiles both golden files with pdflatex, without shell escape ([page 7](07-extending-and-testing.md#checking-the-paper)), so a change that stops a paper compiling fails the build.

## The self-check of a finished paper

Every finished systematic run checks its own paper once the report files are written. It does this in code, without a model call. The checks look for what an editor notices first: numbers attached to the wrong count, a question without an answer, a missing discussion nobody mentions, the same figure in every section. Each check gives a pass, a note or a fault, with the evidence (the part of the paper, its field, the sentence or the value) and a plain-English line on what it looks for. A fault changes nothing in the paper, which is already written. It is shown to the reader and the owner as it is.

| # | Check | Fault when | Note when |
|---|---|---|---|
| 1 | Numbers in the abstract and conclusion | a number is neither a run count nor in the results, or a count names the wrong thing ("34 included" when 34 were screened). The words that name a count stop at the next number, in digits or words, and "studies" alone names the included studies, so "Forty studies formed five themes" reads as 40 studies and 5 themes (#1155). A number followed by "read from (their) abstracts" or "read in full" counts the studies read that way, and a study with no text is not among those read from abstracts (#1171, #1183) | |
| 2 | Every research question answered | an answer is missing, or cites nothing and does not say why; or the answers are not printed and the conclusion that stands in for them leaves a question out (`UnansweredQuestions`, two or more questions, issue #1201) | the evidence cannot answer a question and the answer says so |
| 3 | Discussion and closing parts present | the discussion, limitations, implications, future research or conclusion is empty and the paper does not say so; the conclusion is missing, even when the paper says why. A Conclusion section that holds only the notice that the closing parts could not be written counts as missing, as does a discussion that holds only its own such notice | a part other than the conclusion is missing and the paper says so, or a part has under 15 words |
| 4 | At most 3 references per sentence | a written sentence cites more than three (lists written in code are left out); the summary gives the share of cited sentences that cite one or two | |
| 5 | Result figures not repeated | a result figure is given in more than one theme, in more than one place after the results, or in the future research or conclusion. The concept map, whether a diagram, a table or a list, counts as a place after the results | |
| 6 | Included studies cited | a study is not cited in the results or discussion with no reason on file, or a theme rests on one study with no reason | the same, with a reason on file |
| 7 | Citations backed by their sources | a citation is still not supported after repair, none was checked, or the run page gives other counts of the check than the report | partly supported, not checkable or removed citations; more than half of the diagram's links are the review's own reading; or the concept map was shown as a list of its concepts (`PaperCheckInput.MapShownAsList`, with the methods sentence that says why) |
| 8 | References complete and consistent | a cited number is not in the list, or a work is listed twice; an entry's title or first author differs from its record at Crossref, OpenAlex or arXiv; the text names an author with a year ("Smith et al. (2023)") that is not an entry's first author with that year | an entry is cited nowhere, or lacks a year, venue or DOI; an entry's year differs from its record, it was not found, or its check failed |
| 9 | Key terms used consistently | never | a theme is not named in the discussion, answers or conclusion, or a question's words are not in the answers. Words that only frame a question, such as "terms", "extent", "enable" and "improve", are left out (#1155) |
| 10 | Readability | never | a part's Flesch reading ease is below 10, or a sentence has more than 40 words. Every part also gives its mean sentence length, its share of sentences over 25 words and its share in the passive voice |
| 11 | Synthesis across studies | never | a theme has 4 or more sentences in a row that each cite one study, a different one from the sentence before; a sentence that only joins such summaries with "and" counts as its clauses (`ReviewWriter.OneStudyRuns`, #1185) |
| 12 | Claim strength | never | an answer or the conclusion uses a verb stronger than the certainty of its evidence |
| 13 | Earlier reviews | the protocol excludes secondary studies and the run included one | the run included secondary studies and the discussion cites none of them |

### How some checks read the paper

**Check 1** knows each run count by the words that name it. "Screened" alone names the screened count. The records that could not be screened are a count of their own (`ReviewStats.ScreeningErrors`, in `SystematicSelfCheck.Facts`), named by "could not screen", "could not be screened", "not screened", "unscreened" and "unscreenable", so "We could not screen 1 record." is not read as 1 screened, and in "147 outside the year range and 1 unscreenable record were removed" the 1 is not read as outside the year range (#1124). The number of questions rated at each level of certainty is a count too (`PaperSelfCheck.CertaintyFacts`, from each question's certainty), named by the level beside the word "certainty". So "moderate certainty for three questions" passes when three answers are of moderate certainty and is a fault when two are; "low-quality studies" names no such count. When the words after a number name another count, a number that is the count the words before it name passes, so "Full text was read for five included studies." is fine when five full texts were read; a number that is neither is a fault. A count in words is read whole, so "thirty-eight records" is 38, and "1,234 records" is 1234. Four plain digits from 1900 to 2099 are taken for a year.

**Check 5** counts a decimal after a space as a figure, so "F1 0.9718" is a figure. Only a hyphen joins a decimal to a name, as in "GPT-4.1", and a name with a number in it, such as "ISO 26262", is not a figure. The concept map's text is a part of its own (`PaperPartKind.ConceptMap`). `SystematicSelfCheck.MapText` fills it from the report's artifact: the box and link labels of a diagram, one line per row of a comparison table, or one line per item of a list. No other check reads it. The answers that code assembles leave out a finding the results already give and name the theme that gives it instead ([page 18](18-discussion-and-answers.md#the-answers-to-the-research-questions)), so code keeps the rule it holds the model to.

**Check 7** compares the citation check as the run page shows it with the report. The run page reads its counts from the ledger (`ReviewStats.CitationsChecked`, `CitationsSupported`, `CitationsPartiallySupported`, `CitationsNotSupported` and `CitationsRemoved`), and the report's sentence on the check comes from `citation-audit.json`. Both are written from the same summary, so any difference is a fault, with both numbers as evidence. The note on the diagram's links counts them before the cap, from `artifact-links.json` (`PaperMapLinks`), so the reader learns when the model leaned on its own reading.

**Check 8** (`PaperSelfCheck.References.cs`) reads each entry's verdict from `reference-reality.json` ([page 16](16-citation-checks.md#reference-check)), which `SystematicSelfCheck` puts on the entry (`PaperReference.Reality`). It also reads the model's own parts for an author named with a year: "Smith et al. (2023)", "Smith and Lee, 2021", "Smith (2023)" and "(Smith, 2023)". The name must be an entry's first author, as the reference begins, and the year must be that entry's. Each part is read whole, because the sentence splitter ends a sentence at "et al.". Months and words such as "Since" or "Version" before a year are not names, and a name needs a capital and then a small letter, so "GPT-4 (2023)" and "PRISMA 2020" pass. Text written in code, such as the methods, is not read.

**Checks 11 to 13** are notes, and only check 13 can be a fault. Check 11 uses the writer's own rule, so the check and the send-back agree on what a list is; a list can be right for a few separate designs. Check 12 (`PaperSelfCheck.Claims.cs`) finds sentences of the answers and the conclusion with show, demonstrate, prove, establish or cause under low or very low certainty, and prove or establish under moderate. The conclusion is held to the weakest answer. It uses the writer's rule (`ReviewWriter.StrongVerbSentences`), so the two agree, and a run with no rating passes. Check 13 (`Report/PaperSelfCheck.EarlierReviews.cs`) reads `PaperCheckInput.SecondaryStudies`, from `SecondaryStudy.In`, and names the earlier reviews the discussion does not cite. When the protocol's exclusion criteria leave out secondary studies ("not primary research", "secondary studies", "reviews", "literature surveys" or "meta-analyses", but not "peer-reviewed"; `SecondaryStudy.ExcludingCriterion`, passed as `PaperCheckInput.SecondaryExcludedBy`), an included review came in against the protocol, often through a screening disagreement, so the check is a fault that names the reviews and quotes the criterion (#1138). A run with no secondary study, a discussion that was never written, and every multivocal run pass.

### Where the code is and what it writes

The checks are in `Report/PaperSelfCheck*.cs` and read one shape, `PaperCheckInput`. It holds the paper's parts with their kind (abstract, theme, answer, conclusion, or text written in code, which is read for references but not judged; the parts of a structured abstract written in code, found by their headings and the counts sentence with `AbstractFrame.Written`, are code text), the run's counts with the words that name each one, the themes, the questions and answers, the reference list, the citation check and the reasons a source is not cited. The checks never read a run folder, so each module fills the shape from its own files. A reference marked `Web` is a web page, so check 8 does not note it for lacking a DOI or a venue.

`Modules/Systematic/SystematicSelfCheck.cs` fills the shape from `prisma-report.json`, the ledger and `citation-audit.json`; a study placed in no theme gets the codebook's reason. It writes `self-check.json`, which is in the archive, and puts the counts in `ReviewStats.SelfCheckPassed`, `SelfCheckNotes` and `SelfCheckFaults`. A failure is logged and never fails the run. A run made before the self-check existed is checked from its files when its report is opened (`SystematicSelfCheck.Check`), and nothing is saved. The self-check is of the paper as the run finished it; a later edit on the report page is not checked again. It is not part of main.tex, because the paper is the review and its quality notes belong beside it, not in it.

`Modules/Multivocal/Paper/MultivocalSelfCheck.cs` fills it for a multivocal paper (#1097), once the citation check is saved (`MultivocalWriter.CheckAsync`), and writes `self-check.json` into the run folder and archive; a failure is logged and the run goes on. The parts come from `mlr-paper.json`: each model-written part is named by the paper's own heading (`MultivocalPaper.LimitationsHeading` and the others). The references are those of `GreyReferences`, each formal one with its verdict from `reference-reality.json`, and a grey source is marked `Web`. The counts are given only as text (`MultivocalFrontMatter.Facts` and the evidence's facts), not as named facts: the abstract's own check already ties each count to its pool, and "included" names more than one count in a multivocal review, so check 1 asks only that each number be a count or a result figure. A question answered in code (frequency, existence, a relationship) is left to the code that answers it, unless its answer is empty, and the results and answers counted in code are code text. The multivocal paper page shows the saved file under the references, in the same table (`MultivocalSelfCheck.Load`); a run checked before the self-check existed shows none.

### Where the result shows

| Place | What it shows |
|---|---|
| Report page | A table under the report, outside the paper's body (`Components/Paper/SelfCheckTable.razor`, in `SpecMatrix.razor`). It is one closed `<details>` element whose summary reads "The paper checked itself: 8 checks passed, 2 notes, 1 fault", with a row per check (its outcome as a square chip, what it found) and, behind a click, the evidence and what the check looks for. Screen only, square corners, the shared `ui-chip-*` classes, and all text drawn as text |
| Multivocal paper page | The same table under the references (`MultivocalPaperPage.razor`), from the run's `self-check.json` only |
| Done card of a finished run | The same summary line (`RunSummaryCard`), from the ledger's counts, with a link to the table (`#self-check`). An older run shows no line |
| Metrics store | `self_check_passed`, `self_check_notes` and `self_check_faults` in runs.csv and runs.json, so runs can be compared over versions. They are empty for an older run, never 0 |
| Printed front page, Article info | Under Checks: "Self-check: 8 of 11 passed; 2 notes, 1 fault", from `self-check.json` only, never a fresh check; "Retractions: none in 38 checked", from `retraction-check.json`, where a study that could not be checked is not counted; and, after the number of studies included, how many are secondary studies. Each line is left out when the run did not record it |

On two real systematic runs the self-check finds what a careful reader would. Run c5ff8a41 got 4 passes, 2 notes and 4 faults. The limitations cite all four studies in one sentence. Four result figures (34, 35, 40 and 90) come back in the answers, implications, future research and conclusion. Study [4] is cited only in the limitations, although the paper's coverage line says all four are cited, and the theme "Scenario Handling and Evaluation" rests on study [3] alone with no reason. And 4 of 59 citations are still not supported. Run cce1c6e4 got 7 passes, 2 notes and 1 fault: 4 of 65 citations are still not supported. Both had one reference without a venue, and every part scored below 10 for reading ease, because the answers and closing parts were long single sentences. These runs were checked before checks 11 to 13 existed.
