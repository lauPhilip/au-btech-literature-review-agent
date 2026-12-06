# 12. Thematic synthesis: codes and themes

After extraction, each included study has findings, and each finding has a quote that code found in the study's text. The thematic synthesis turns those findings into the Results of the paper. It gives each study a few short codes, groups the codes into themes, and writes one cited subsection per theme. It follows Thomas and Harden (2008), the usual method for synthesising findings in systematic reviews. A single call that writes the whole synthesis cannot use seventy papers, so the writing is spread over one call per theme, and every included study has a place or a reason on file for having none.

This page covers the coding, the themes, the checks on each theme's text and the concept map. It continues [page 4](04-evidence-and-report.md). The discussion, the answers to the research questions and the closing sections are on [page 18](18-discussion-and-answers.md).

## The steps

```mermaid
flowchart LR
    F["Verified findings<br/>of each study"] --> C["Coding<br/>1 to 4 codes a study"]
    C --> L["Second look<br/>at studies left out"]
    L --> B["Codebook<br/>themes from codes"]
    B --> W["One subsection<br/>per theme"]
    B -.-> K["Second coding<br/>for kappa"]
    W --> R["Repeats between<br/>themes revised"]
    R --> D["Discussion and answers<br/>(page 18)"]
```

The code is in `Synthesis/`. `ThematicSynthesis.cs` holds the coding, its guards and the text written from data. `ThematicSynthesis.SecondLook.cs` holds the second look, `ThematicSynthesis.Codebook.cs` the codebook and the second coding, `ThematicSynthesis.Cache.cs` the reuse of earlier answers, and `ThematicCodebook.cs` what the codebook records. The theme subsections are written by `ReviewWriter.WriteThemeAsync`, which every kind of review shares, in the `ReviewWriter.*.cs` files. `PrismaReviewEngine.Thematic.cs` runs the systematic review's writing, peer review and repair.

| Setting | Default | What it does |
|---|---|---|
| `Synthesis:CodingBatchSize` | 6 | How many studies are coded in one call |
| `Synthesis:MaxThemes` | 8 | The most themes the codebook may make (at least 2) |
| `Synthesis:DualCoding` | true | Whether a second, independent coding is run for a kappa |

## Coding the studies

The coding (`CodeStudiesAsync`, stage `thematic-coding`, temperature 0) takes the studies a few at a time. The model sees each study's key findings whose quotes `StudyExtractor` found in the paper, numbered `F{ref}.{i}`. It gives each study one to four short codes, and each code names the findings it comes from. A finding id that belongs to another study gets the answer rejected and asked again. A study without verified findings is coded from its abstract, and its code must quote the abstract word for word; `QuoteOccursIn` checks the quote. Each code records its anchor ("verified finding", "verified quote" or "unanchored"), so a reader can see which codes rest on checked evidence. A study with nothing that bears on the objective is recorded with the model's reason.

The prompt gives the reviewer's eligibility criteria. When the run has research questions, it lists them under the objective (`ReviewWriter.AimBlock`) and shows each finding's question (`F3.1 [RQ1]`). It asks for codes that bear on the objective or on any question; a code that bears on a question bears on the objective and is never left out. Each code names its questions in `"questions"`, and an unknown question sends the answer back. The questions are kept with the code (`Codes[].Questions` in `thematic-codebook.json`) and shown to the codebook beside it (`C4 [study 3] (RQ1)`), so the themes can be organised by question. Without research questions, no code has questions, and the prompt is pinned by `Golden/coding-prompt-no-questions.txt`.

**A second look at studies left out.** A study included at screening can still be coded as off topic, and the paper then lists an included study it calls off topic. So, when the run has research questions, every study the coding left out with a reason is coded once more, a batch at a time (`ThematicSynthesis.SecondLook.cs`). The prompt is the same with one more rule (`SecondLookRule`): the study was included at screening, each finding is to be read again against each question, and a study left out again needs a reason that names the closest question and why it does not bear on it. A code given on this second look is marked `SecondLook` in `thematic-codebook.json`. A study left out again stays in `Uncoded`, also marked `SecondLook`, with a reason that begins "Included at screening, but on a second coding with the research questions in view it bore on none of them". The overview of the synthesis says so ("1 was not placed in a theme because a second coding found it to bear on no research question, though it was included at screening"), so the count of included studies is not read as the studies the synthesis used. A study whose coding call failed is not sent back, and when the second call fails, the first reason stands. The second prompt has its own cache entry, so cached first answers still count. Without research questions there is no second look.

## The codebook

The codebook (`BuildCodebookAsync`, stage `thematic-codebook`) groups the codes into descriptive themes, about one theme for every three to six studies. Which studies belong to a theme is worked out in code from its codes, never taken from the model. The answer is rejected until every coded study is in a theme or has its codes left out with a reason (`StudiesWithoutTheme`), so no study disappears between coding and writing. Every study the codebook sees met the eligibility criteria, so the prompt gives the criteria and says a study is never left out for being outside its topic, population, setting or intervention. Without criteria that rule is left out.

| Rule on the codebook | How code holds it |
|---|---|
| A theme rests on codes from at least two studies | A one-study theme is sent back unless its `singleStudyReason` says why that study alone answers a part of the objective no other study touches (`SingleStudyThemeProblem`). The reason is kept with the theme. With fewer than two coded studies no reason is asked for |
| With one coded study, its codes are exactly one theme | `ThemeRange` gives one to one, and the prompt says so |
| Two themes whose codes all come from the same one study are one theme | `SameStudyThemesProblem` sends the answer back, in a run of any size |
| With research questions (RQ1 to RQ4), every theme names the questions it answers (`"questions":["RQ1"]`), and a question no code bears on is listed under `"unanswered"` with a reason | `QuestionProblem` sends back an unknown question, a theme with none, or a question in neither place. Code then puts the themes in question order. Both are kept (`Themes[].Questions`, `Unanswered`); without questions neither field is written |

**Second coding** (`SecondCodingAsync`, on with `Synthesis:DualCoding`). A second, independent prompt sees only the theme names and descriptions and each study's codes, and assigns the studies to themes. Its agreement with the first assignment is Cohen's kappa over every study × theme decision (`CompareCodings`, the same maths as dual screening). It is reported with every disagreement and does not change the themes. The methods text and the note under the evidence map give the raw agreement, PABAK and n beside kappa. They say the two codings are two prompts of the same model, so the figures measure robustness to the prompt, not inter-rater reliability. The Thomas and Harden sentence says only descriptive themes were developed (see [page 3](03-search-and-screening.md)).

## Reusing the coding and the codebook

Extraction is cached, but coding and codebook calls can still vary, and then the themes and every section written from them differ. So each coding answer (one per batch) and the codebook answer are kept in the review cache (`ThematicSynthesis.Cache.cs`), under the kinds `thematic-coding` and `thematic-codebook`. The key is the stage, its prompt version (`CodingPromptVersion`, now `thematic-coding-v1`; `CodebookPromptVersion`, now `thematic-codebook-v2`), the stage's model and the whole prompt, which holds the verified findings or abstracts, the objective, the questions and the criteria. A rerun with the same inputs to the same model asks nothing and gets the same codes and themes. Raise the version constant whenever the coding or codebook prompt changes.

Only an answer that passed its validator is stored, and a stored one must pass the same validator again before it is used. The quote of a code taken from an abstract is looked up again, so its anchor is what the text says today. A reused code is marked `FromCache`. `Reuse` in `thematic-codebook.json` counts the coding answers, how many were reused and whether the codebook was (written only when the cache is on), and the synthesis methods text adds a sentence such as "Of the coding answers, 2 of 2 were reused from an earlier identical answer, and so was the codebook".

The second coding is not cached, so its kappa can still vary a little. The theme subsections, the discussion and the closing sections are not cached either. Each depends on many inputs (the evidence blocks and excerpts, the reference list, the fill pass, the peer review and the guards between them), so a key that captured them all would rarely hit, and a missed input would reuse text written for other evidence. With the same themes, the writing at least starts from the same plan.

## Writing a theme

Each theme is written from its own studies only (stages `theme-sections`, `coverage-fill` and `theme-repeats`). The themes are written in parallel and put together in codebook order. A study's block in the prompt holds its codes, its verified findings with their quotes, and one or two excerpts chosen for the theme. The block lists only the findings that put the study in this theme (`EvidenceTheme.FindingIds`); a study the theme gives no findings for lists all of them. The systematic review takes these from the findings its codes rest on (`SystematicEvidence.Build`). The prompt asks for about one paragraph per four studies, from one to eight.

How many studies a theme must cite depends on its size. A theme of up to five studies (`ReviewWriter.CiteEveryUpTo`) must cite every one. Code compares the cited numbers with the theme's studies, and if some are missing, one fill pass gives the model their evidence and asks it to work them in. A larger theme is told to synthesise instead (`ReviewWriter.WhichSourcesRule`): state each claim once, with the studies that report it most directly, and leave a study uncited when it adds nothing new. It gets no fill pass, and its uncited studies are listed in the coverage with that reason. The fill pass goes through the same revision guard as every revision, so it can add citations but never lose one. `ThemeCoverage` records, per theme, which studies were cited after writing, after the fill pass and in the final text.

The prompt carries more than the evidence. When the module gives facts about the theme's studies (`EvidenceTheme.Facts`), the prompt and the fill pass carry them on their own line. The systematic review gives them (`SystematicEvidence.ThemeFacts`): which studies were read in full text and which from the abstract only, and their MMAT categories, each with its studies. The multivocal review gives none. When some of the theme's sources are themselves reviews (`ReviewWriter.SecondaryFindings.cs`), the prompt lists them; a theme without a review gets the prompt without that list. Each theme also carries the text of the questions it answers (`EvidenceTheme.Question`, "THIS THEME ANSWERS: RQ1: …"), from the codebook in the systematic review and from the question the theme was built for in the multivocal review. The prompt gets, wrapped as data, the codes that put its studies into earlier themes (`EarlierThemesEvidence`, at most 30 lines, or the findings when the module gives them). It is told to refer to those findings briefly by the earlier theme's name, as a short clause or sentence of its own, instead of restating them, and to drop the pointer when it adds nothing. A theme that holds more than half of the themed studies, and at least four, is asked to compare how the studies approach the question instead of listing each result (`IsBroadTheme`). The prompt lists the other themes in lower case and asks for the same in running text, and asks that a term taken from a study is explained in a few words or left out.

A theme may say a study bears on it only indirectly, or leave the study out and list it under `"leftOut"` with a reason. Code checks each entry: a study of the theme, not cited in the text, named once, with a reason of at least three words. It is kept in `ThemeCoverage.LeftOut`, and the fill pass does not put it back. A study that ends up cited nowhere gets that reason as its not-cited reason (`ThemeCoverage.LeftOutReason`). The prompt also asks the writer to compare each study's codes with the theme's description and to leave out, with that reason, a study that fits only by a word; that is a prompt rule with no check in code.

**Lean evidence.** A module can ask for lean blocks (`WritingProfile.LeanEvidence`, off by default). A lean block leaves out the codes line when every code is the value of a listed finding, and carries one excerpt instead of one or two whole chunks: the stretch of whole sentences, at most 700 characters (`ReviewEvidence.LeanExcerptCharacters`), that shares the most words with the theme. The multivocal review turns it on, because its sources carry findings for every question of the map. The systematic review leaves it off (`LeanEvidenceTests`). The reference list, the fill pass and the citation check are the same either way, and the check still reads the whole kept text.

## Rules every writing prompt shares

The writing prompts share a set of rules, kept as constants on `ReviewWriter` so that each step states them in the same words. The theme writer and its fill pass carry all of the rules below that name them; [page 18](18-discussion-and-answers.md) says which the discussion and the closing call carry.

| Rule | What it asks |
|---|---|
| `ClaimPerCitationRule` | One claim per citation. The marker comes right after the claim it backs ("X [4]"), or after the study named by its kind ("a case study [4] identifies X"), never as a sentence's subject (`MarkerSubjectRule`). Sources are grouped only when each states the whole claim. A comparison is never given to a source that does not make it, nor a number, count, qualifier, scope or causal link the source does not state. A study is named by its marker or cited after the claim, never both in one clause |
| `CitationLoadRule` | At most three references in one sentence, counting all its markers, and ideally one or two (`MaxReferencesPerSentence`, in `ReviewWriter.CitationLoad.cs`). When more sources report the same thing, cite the one to three whose evidence is most direct, and say how many others agree only when the facts count them |
| `OwnReadingRule` | A sentence that reads across studies (a remaining gap, what studies show together, a claim about a theme) is the review's own reading and carries no citation |
| `ReadingBasisRule` | What a study was read from is the review's reading, not the study's method. Never say how many studies were read in full; the limitations say that once, in code |
| `AcrossStudiesRule` | Each paragraph leads with the finding across the studies, then gives the studies that support, qualify or contradict it, and names a reason for a disagreement only when the evidence shows one |
| `VerifiedFigureRule` | A result comes with the figures its verified finding gives. A comparative such as "high" or "lower" needs the figure; without one, say what was measured. Never write a sentence that only says who reported what |
| `RedThreadRule` and `SayItOnceRule` | Say each finding once. Do not stretch a study or a finding to fit a theme |
| `StockPhraseRule` (in `WordingRule`) | Never "delve", "underscore", "pivotal", "tapestry", "testament", "intricate", "showcase" or "evolving landscape", never a trailing ", highlighting the importance of ...", and never "not only ... but also" |
| `SecondaryFindingRule` | A finding of a review is reported as what that review found across the studies it covers |

`Golden/systematic-writing-prompts.txt` pins the systematic review's writing prompts word for word; regenerate it only for a deliberate change. The theme prompt is not cached, so it has no version to raise. The language edit has its own list of banned words for the abstract, the rationale and the objectives ([page 4](04-evidence-and-report.md)), but the theme subsections and the discussion never pass through it, which is why they carry `StockPhraseRule`.

The theme prompt's third requirement also says to read an acronym in the cited study's own field, as its findings write it out, and never to join two studies in one claim on an acronym they use for different things. Judging a claim that joins two citations against each source is not built.

## Checks on a theme's text

Code checks each theme as it comes back. A hard problem sends the answer back on the usual retry path and can fail the call; a soft problem sends it back within a shared budget and never costs the text (see the next section). Every send-back and every text kept with a problem is noted in the theme's `WritingNotes` in the coverage.

| Check | What it catches | Kind |
|---|---|---|
| `CitationLoadProblem` | A sentence that cites four or more references; every such sentence is named | Hard |
| `OneSentenceThemeProblem` (`ReviewWriter.ThemeShape.cs`) | A theme of three or more sources (`OneSentenceThemeFrom`) that is one sentence. A theme of two may be one sentence that compares them | Soft, first in the budget |
| `ListingProblem` | A large theme whose cited sentences (at least six) are more than 60 % one-source summaries in a row | Soft, at most two send-backs |
| `OneStudyRuns` (`SendBackOnce`) | A run of four or more sentences that each cite one study, a different one from the sentence before. An uncited sentence or one with two or more studies ends a run. This also catches a short theme told one study at a time | Soft |
| `OwnReadingCitedProblem` (`ReviewWriter.OwnReading.cs`) | A sentence of the review's own reading with exactly one citation; two or more are left to the support check | Soft |
| `SecondaryFindingProblem` | A sentence that cites only reviews and has no review word ("review", "meta-analysis", "survey", "pooled", "across 25 studies", "primary studies"). A sentence that also cites a primary study is not judged | Soft |
| `UnquantifiedFindingProblem` (`ReviewWriter.Readings.cs`) | A vague size ("measurable gains") or a comparative on a measure ("lower latency") with no figure, for a study whose verified quote has a percentage or fold change. Each citation is judged on the part of the sentence it is attached to, and a study whose figure the text already gave passes | Soft |
| `EmptyReportedByProblem` and the "is reported" check (`ReviewWriter.Wording.cs`) | A sentence whose only verb is "is reported" or "is described", or that only says "reported by [5]" | Soft |
| `RepeatedNeighbourProblem` (`ReviewWriter.ThemeChecks.cs`) | A sentence that cites exactly the studies of the sentence before it in the same paragraph, adds no number, and tells the same finding again (`RetoldSources`) or repeats six words in a row | Soft |
| Wording (`ReviewWriter.Wording.cs`) | A sentence that opens on a numeral, or another theme named with the capitals of its heading | Soft |
| `DesignClaimProblem` (`ReviewWriter.ClaimDesign.cs`) | A causal verb (leads to, improves, reduces, causes, results in) in a sentence that cites only cross-sectional, qualitative, descriptive or case-study designs (`StudyDesign`). It should say "was associated with" or "participants reported" | Soft, once |
| `StockPhraseProblem` (`ReviewWriter.StockPhrases.cs`) | The stock phrases of the shared rule | Soft, last in the budget |

A few rules hold for every check above. Words inside a quote are a source's own and never count. A negated verb ("does not prove"), a verb about the paper itself ("the table shows") and the noun "the causes of" do not count as claims. "Underscore" counts only as a verb, and the stock-phrase lists leave out words a review uses in their plain sense, such as "key", "robust" and "crucial". A sentence of a review that fairly reads across the studies it reviewed ("across the studies it reviewed [4]") can be sent back by `OwnReadingCitedProblem`; since the check is soft, it is kept after the budget. The self-check of a finished systematic paper has a check called "Synthesis across studies" (`PaperSelfCheck.Synthesis.cs`) that uses `OneStudyRuns` too; it is a note, never a fault ([page 15](15-paper-and-latex.md#the-self-check-of-a-finished-paper)). The multivocal review shares `WriteThemeAsync`, so it gets every check, worded for sources. It gives no study designs, so the design rule never fires for it. The same design check runs on the discussion, and a check of claim strength by certainty runs on the answers and the conclusion ([page 18](18-discussion-and-answers.md)). The Vale rules in `styles/TraceableAI/` count the stock phrases and six more signs of model-written text on the finished paper ([page 7](07-extending-and-testing.md)).

## Repeats between themes

The themes are written at the same time, so one theme cannot see what another says. Once all are written, code finds the sentences that repeat what an earlier theme already said (`RepeatedClaims`). A sentence is a repeat when it has the same source and most of the words of an earlier one, or gives the same result figure with its unit ("34 %", "34 percent", "2-fold") for a study an earlier theme cites for it. It is also a repeat when it tells a finding again in other words (`ReviewWriter.Retelling.cs`). For that, code takes the words each citation is attached to (after a marker that opens its clause, otherwise before it, back to the clause break), and compares them with what an earlier theme said of the same source; at least three shared words, and 60 % of its own, make a repeat. A sentence that retells the findings of two or more sources from earlier in its own subsection is a summing up.

All of these go to one revision (`RevisitRepeatsAsync`, stage `theme-repeats`), which asks for a short pointer to the earlier theme instead and deletes a summing up. A revision that drops a citation, cites outside the theme or leaves as many repeats is rejected. After the revision, a sentence that still has at least 80 % of its content words (at least six) in a sentence of an earlier theme is left out in code when it cites nothing the earlier sentence does not (`DropNearVerbatimRepeats`, in `ReviewWriter.VerbatimRepeats.cs`). One that cites a source of its own is kept, and a theme made only of such sentences is kept whole. Each decision is a note in the theme's `WritingNotes`.

## Soft checks and their budget

Most checks on written text, in the themes and in the sections on [page 18](18-discussion-and-answers.md), are soft. `ReviewWriter.WithSoftGuards` gives all the soft checks of one call a single budget of two send-backs (`FigureSendBacks`), used in a fixed order. When the budget is spent, the text is kept and the problem is noted. `WithFigureGuard` is the same guard for the figure checks.

The last try is special. `LlmJson.GetAsync` tells the validator when it checks the last try (`TryValidator`), and `WithSoftGuards` never sends an answer back then. A soft problem on the last try is kept with the note "kept on its last try", and handled in code as after a spent budget; an over-cited sentence, for example, is split or kept. A hard problem on the last try still fails the call. This holds for every call with soft checks: the theme subsections, the discussion, the closing call and the front matter.

## What runs at the same time

Steps that do not read each other's output run at the same time. This shortens the writing by a few minutes with a reasoning model. The results are used in the same order as before, so nothing in the report changes.

| Runs at the same time as | Because |
|---|---|
| The thematic synthesis, and the outline and first draft (`report-draft`) | The synthesis reads neither. The draft is only its fallback, so it is written only when the fallback or a failed front matter asks for it. The synthesis is awaited where its result is used and when the report fails, so it never outlives the run (`ThematicOrFallbackAsync`) |
| The second coding, and the theme subsections | The subsections use the first coding; the second is only reported |
| The closing sections, and the artifact | Both read the finished sections and discussion, and neither reads the other. The front matter and its copy-edit wait for the closing sections, whose answers and conclusion they are given |
| The copy-edits of the abstract, rationale and objectives | Three separate calls |

## What is saved

The codebook, the coverage, the second coding, the writing notes and the list of studies not cited (with the reason) are saved as `thematic-codebook.json` and as `ReviewState.ThematicSynthesis`. The Review Output page and `main.tex` show them as an evidence map of themes × studies. The overview of the synthesis is written in code and never opens a sentence on a number ("Of the 16 included studies, 12 yielded 36 codes"). The keywords come from the theme names, lowered as a whole, so "Agent-Level" becomes "agent-level" while "RTW-A" and "GPT-4" keep their capitals (`ArticleKeywords.KeepsCapitals`).

`main.tex` reports the synthesis to SWiM (Campbell et al., 2020). A methods subsection names its nine items, and an appendix table maps each to where the paper reports it. The tool derives no common metric and investigates no heterogeneity, and the text says so (see [page 4](04-evidence-and-report.md)). The Review Output page shows the same subsection as 2.7 Synthesis Reporting to SWiM, after 2.6 Synthesis Methods, so the citation check moves to 2.8. The API's report puts it in the Methodology section's text after the synthesis methods. All three read the run the same way (`SwimFacts.ForReport`, from the codebook and the report), so they print the same text. A report without synthesis methods has no SWiM text anywhere.

## The concept map after its links are checked

The concept map is the figure of the synthesis; how it is built is on [page 4](04-evidence-and-report.md). Two things happen to it after the citation check, both in code.

First, the repaired boxes are checked again. The citation repair treats a cited box like a sentence, and `ReviewArtifact.SetText` writes the repaired text back into the box. `SetText` therefore runs `ArtifactBuilder.ConceptBoxProblem` on each repaired concept-map box. A box whose repair is no longer a short concept is left out and listed in `DroppedBoxes` with the reason ("after the citation repair, ..."). A box the repair did not change is not checked again, so a box the builder kept because a map is never emptied stays. Before the texts are put back, `PinFields` gives every box the field it has then (`artifact-n3`), so the boxes after a removed one keep their own verdicts on the paper page. Older runs without the field use the position.

Second, the map must show relations (`Synthesis/ArtifactMap.cs`, called from `FinishArtifactAsync` after the links are checked and capped). The model writes the caption before the check, so its sentences about links, relations, arrows or connections are left out (`TidyCaption`). The note under the figure says how the links were drawn, from the verdicts (`ArtifactLinks.DashedNote`): dashed links are the review's own reading, or each link is stated by an included study. Every box must cite a study: the prompt's `ConceptBoxRule` says every box ends with the [n] of its study, `ConceptBoxProblem` sends back a box without one, and on the last try such a box is left out like any box that is not a short concept.

When fewer than half of the boxes keep a link (`ShowAsListIfUnlinked`), a map is the wrong figure, and the boxes become a bullet list. `Kind` is then bullets, `ShownAsList` holds the reason, each bullet keeps its box's field in `BulletFields`, the title's "concept map" becomes "Concepts", and a caption written in code says why. The nodes and links stay on file, so the methods text still reports the link check and adds a sentence such as "The concept map is shown as a list of its 16 concepts, because only 4 of its 16 boxes kept a link, and a map whose boxes mostly stand alone shows no relations." For a map with no supported link, the link sentence reads "none is supported, so all are the review's own reading, of which 3 are drawn dashed". Flowcharts, tables and lists are not affected. The tests are in `Synthesis/ArtifactMapTests.cs`.
