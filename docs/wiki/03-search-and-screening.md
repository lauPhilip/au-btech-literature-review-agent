# 3. Search and screening

A review is only as good as the studies it finds and keeps. This page explains how TraceableAI searches the databases, removes duplicates, and decides for every record whether it meets the criteria. Each record is screened twice, by two different prompts, and every decision is saved with its reasons. The section on [agreement](#what-the-agreement-figures-mean) says what the kappa figures in a paper mean, and what they do not. Researchers can read the opening paragraph of each section; the rest is for engineers. The multivocal review's screening has [its own page](20-multivocal-screening.md).

The code is in three folders. `Search/` holds the search (`PrismaReviewEngine.Search.cs`), the duplicate, year and cap checks (`PrismaReviewEngine.Admit.cs`), the search strings (`PrismaReviewEngine.SearchStrings.cs`) and citation chaining (`PrismaReviewEngine.Chaining.cs`). `Sources/` has one class per database. `Screening/` runs the screening (`PrismaReviewEngine.Screening.cs`), holds the prompt (`PrismaReviewEngine.ScreeningPrompt.cs`) and the human review (`PrismaReviewEngine.ScreeningReview.cs`).

## From question to candidates

The run asks the model for other ways to phrase the question, then searches every chosen database with the question and those phrasings. Every record that comes back is a duplicate, outside the years, over the per-database cap, or a candidate for screening. Each removal is kept with its reason, so the PRISMA flow diagram adds up.

Copies of one work from different databases (the same identifier, DOI or normalised title) are one slot, and the copy kept is the best one, not the first to arrive (issue #1188). A copy inside the years beats one outside them, so a work is never lost because one database dates it by its issue and another by its online year. Among copies inside the years, one with a real abstract beats one without, where an empty abstract or the placeholder "Document Classification: ..." that Scopus used to give counts as none, then a published version beats a preprint (an arXiv number, or arXiv, Research Square, SSRN or another preprint server as the venue), and then the earliest year wins. A preprint and its published version often differ by a word in the title, so a record with no exact copy is also matched to an earlier record of the same study (`NearDuplicate.SameStudy`, #1139): both titles have at least four words and share at least 80 % of them, the years are at most one apart, and the records share the first author's family name or at least two family names, since a source can garble the first name. Such a record is found through the authors' family names, not by comparing every pair. When a later copy takes the place of an earlier one in the first search, the earlier copy goes to the ledger as a duplicate of it, and duplicates already recorded are pointed at the copy that stayed, so every removal names the copy on file. Citation chaining and seed chaining do not swap a copy, since the earlier one has been screened by then.

```mermaid
flowchart LR
    Q["Query, objective,<br/>inclusion criterion"] --> P["GenerateSearchPerspectivesAsync<br/>(model, temperature 0.2)"]
    P --> SS["1 + up to 3 search strings"]
    SS --> F1["FetchPassAsync: arXiv"]
    SS --> F2["FetchPassAsync: OpenAlex"]
    SS --> F3["FetchPassAsync: ..."]
    F1 & F2 & F3 --> RAW["SourceResponses/<br/>raw responses + SHA-256"]
    F1 & F2 & F3 --> AD["Admit (in source order)"]
    AD -->|duplicate| RM["RemovedBeforeScreening<br/>with reason"]
    AD -->|outside year range| RM
    AD -->|over per-source cap| RM
    AD -->|kept| C["candidates"]
    AD -->|"cap not filled:<br/>next string"| SS
    C --> SC["ScreenCandidatesAsync"]
```

### Search strings

`GenerateSearchPerspectivesAsync` asks the model for up to three other phrasings: a terminology variant, a narrower sub-topic and a methodology framing, after STORM's multi-perspective questioning. If the call fails, the run goes on with the query alone. The strings are added to `protocol.md` as a dated amendment, with the search query, which comes first, marked "(the search query)" so a reader does not take it for a string the model proposed (#1288). It is written before the search, so it lists them as planned, not as run.

The reviewer can see and edit the strings first. "Preview search strings" on the form calls `PreviewSearchStringsAsync`, the same model call with the run's key; a page gets five previews. The reviewer may change, remove or add strings, at most four besides the query, sent as `ReviewRequest.SearchStrings`. `ReviewInputGuard` cleans them like every field: normalised, at most 200 characters each, instruction-like phrases flagged, repeats of the query dropped. A run with `SearchStrings` set asks the model nothing. It searches the query and then those strings, sets `ReviewState.SearchStringsReviewed`, and the protocol amendment and the methods text (PRISMA item 7) say the reviewer approved them. An empty list means the query alone.

An optional field left empty, the review objective or the exclusion criterion, is written as "none given" in `protocol.md`, so a reader can tell it was not lost (#1266).

`ProtocolHash` is the first 16 characters of the SHA-256 of `protocol.md` as first written (`ProtocolSha256`). The title page of `main.tex` ("Protocol fingerprint (SHA-256)"), the report page and the methods text show this one value, so a reader can check it. Only when `protocol.md` could not be written is it a hash of the query, criteria, strings, sources and cap.

### Querying the databases

The strings run in rounds (`SearchAndScreenAsync`, `FetchPassAsync`). Each round sends one string to every database that has not filled its cap (`MaxResultsPerSource`), all at once. Each is asked for its share of what it still needs: the cap less what it has kept, divided by the strings left, rounded up, at least 1 (`SearchLimits.Round`). A short round, for example one whose records fall outside the years, is made up later. A round's answers are admitted in source order before the next round, so a database stops taking strings once candidates fill its cap. Duplicates and records outside the years do not use up the cap. The methods say how far each additional string ran (`MethodsSectionWriter`, #1204). When every one ran everywhere, they are not quoted a second time after the list: "All 3 additional search strings were run against all 6 sources". Otherwise the sentence opens "Of the additional search strings, ...". A source whose every search for a string failed is not counted as run: the methods say "The search for "graph algorithms" failed at one of the 6 sources it was sent to" (`SearchStringYield.Failed`, #1164).

A run with a year range gives it to every database as a filter (`SearchYears`, issue #1114), so an answer holds few records the year check would remove. The table shows each database's filter. The check in `Admit` still runs on every record, and its count stays in the flow diagram. A search log entry has `YearsSent` set when its database got the years, and the note under the search strategy table says which databases did. The years are part of the search cache's key (`SearchScope`).

| Database | Year filter in the request |
|---|---|
| arXiv | `submittedDate:[from0101 TO to1231]`, joined to the string with AND; this is the day of the first version |
| OpenAlex | `filter=publication_year:from-to` |
| Semantic Scholar | `year=from-to` |
| Crossref | `from-pub-date:from,until-pub-date:to` in `filter` |
| IEEE Xplore | `start_year=from&end_year=to` |
| Scopus | `date=from-(to+1)`: Scopus filters on the issue date, which for an article in press can be a year later than the year it is cited by. The answer is sorted by relevance, so the extra year does not fill it |

Citation chaining and the multivocal review's formal search send no year filter.

After the last string, each database still below its cap gets one top-up pass (`SearchLimits.TopUp`): its strings again in order, each with a larger limit, until the cap is full. `IAcademicSource` has no offset, so the limit is the earlier one plus what is still needed. A string a database refused is not asked again. Records it already returned for the same string are kept out before `Admit`, so they are not counted as identified, written to the ledger again or reported as duplicates. Each top-up search is its own row of the search log, counting only new records, so the log still adds up to the records identified.

Every response is looked up in the `ReviewCache` first. The key is the source, the string, the cap and the source's search scope, under the version `"search-v1"`; answers are kept for `Cache:SearchResponseHours` (24). A response that is used is saved as received in `SourceResponses/`, with its SHA-256 in the `PlatformSearchLog`. A database that fails is logged as "Faulted" with a sanitised message, and the run goes on without it. Search logs and candidates are written to the ledger by source, then by string.

### Admitting records

`Admit` processes each round source by source, in a fixed order, and puts every identified record into exactly one bucket. Each removal goes to `RemovedBeforeScreening` with its reason, which lets the Review Output page show "Duplicates: show".

| Bucket | Rule |
|---|---|
| Duplicate | Same source id, DOI or normalised title as a record seen earlier, or the same study under a title that differs by a word (`NearDuplicate`) |
| Outside the year range | The year is outside the range; a record with no year is kept |
| Over the per-source cap | The database has already filled its cap with candidates |
| Candidate | Everything else; it goes on to screening |

The cap is checked last, so it counts only records that go on to screening. A database can show more records identified than its cap, and the methods text says so.

### Saturation

`SearchSaturation.Compute` goes through the strings in the order they ran and counts, for each, the records no earlier string had found (by identifier, DOI or normalised title). The result is `ReviewState.SearchStringYields`; a top-up counts with the string's first search. `SearchSaturation.Hint` gives the dashboard funnel one sentence. When the last string adds at most a tenth of what it retrieved, the search is close to saturation; otherwise another phrasing or citation chaining may still find studies. A last string that retrieved one record, new, is never called saturated: the search is too small to tell (`SearchSaturation.TooSmall`), and the methods say the same. The hint is about phrasings, not about databases that were not searched.

The methods text (`MethodsSectionWriter.SearchStrategy`) is written from `SearchStringYields`. It names which extra strings ran against every database, which against only some because the others had filled their cap, and which did not run, then how many new records each added. With one database a string "was run against the one source". A string that never ran is shown with a dash and named.

## The sources

Every database implements `IAcademicSource` (`IAcademicSource.cs`): a `SourceName`, `FetchPapersAsync(query, maxResults)` returning `List<AcademicPaper>`, a `SearchScope` for any limit of its own, and `LastRawResponses`, the raw bodies of its last call. `SourceCatalog.cs` lists the databases the dashboard offers and the key each needs.

| Class | Key | Notes |
|---|---|---|
| `ArxivSource` | no | Atom XML API. All arXiv requests in the app go one at a time through a static gate, 3 s apart, with `OpenSourceHttp`'s retries, because arXiv answers bursts with 503. The DOI is the published version's (`<arxiv:doi>`) when given, otherwise `10.48550/arXiv.<id>` |
| `OpenAlexSource` | expected | Also `ICitationGraph`, for citation chaining. Abstracts are rebuilt from the inverted index. Sends `OpenSources:OpenAlexApiKey` as an `Authorization` header; without one most requests are refused once the small keyless budget is used |
| `SemanticScholarSource` | optional | One request at a time through a static gate, 1 s apart with a key and 3 s without |
| `CrossrefSource` | no | JATS XML abstracts stripped to text |
| `ElsevierSource` | yes | Scopus and ScienceDirect (below) |
| `IeeeXploreSource` | yes | IEEE Xplore API |

Elsevier's STANDARD search view names only the first author, as "Liu J.". The author list then ends with `ApaCitationBuilder.EtAl`, so the reference reads "Liu, J., et al."; Scopus does not give the number of authors, so a single-author paper is marked the same way. The COMPLETE view's `author` list is used whole when an answer has it. The year is that of `prism:coverDate`, unless that date lies after the day of the search (an article in press). Then it is the year in the Elsevier DOI ("10.1016/j.ress.2026.113770"), or "in press" with no year.

Three rules shape every Scopus request (`ElsevierSource.QueryUrl`). The answer is sorted by relevance (`sort=relevancy`): on its own Scopus sorts newest first, and a capped answer then held only the latest year (issue #1121). The words of the string are joined with AND, except words the string coordinates with "and" or "or", which become one OR block (`ScopusQuery`, issue #1203): "SIEM and SOAR" is sent as `(SIEM OR SOAR)` and "SIEM, SOAR and SOC" as one block of three, so a paper need not name every tool in the string. A pair is a block only when both words are acronyms, or each stands alone between small words ("in", "for", "of" and the like), commas or the ends of the string. In "large language models and knowledge graphs" the two words belong to longer terms that the string asks for together, so every word stays joined with AND. The words "and", "or" and "not" themselves are never sent, in any case, because Scopus reads them as operators and refuses `a AND and AND b` (issue #1122); the note under the search strategy table says so. A request asks for at most 25 records (`ElsevierSource.PageSize`), the most the API gives at this service level, and the rest comes page by page with `start` (issue #1123). Each page is its own raw answer, so one search can save several files. A page that is refused fails the whole search, which the search log shows as "Faulted". The sort and the OR blocks are part of the source's `SearchScope`, so a cached answer fetched newest first, or with every word joined by AND, is not reused.

**Scopus abstracts.** The STANDARD view has no abstract (`dc:description`), so a Scopus record has an empty abstract. It used to carry the document type ("Document Classification: Article") in its place, which the screening and the citation check then read as text (issues #1170, #1197, #1198); that is never written now, and `PlaceholderAbstract` (`Sources/`) treats the old placeholder text, and "No abstract metadata available", as no abstract wherever a search cache or an older run still holds it. The Abstract Retrieval API and the COMPLETE view are not used: the first takes one request for each record, and both depend on the key's entitlements, which the run cannot know before it asks. Instead, before screening, `AbstractCopies` (`Search/AbstractFill.cs`) gives a record with no abstract the abstract of another source's copy with the same DOI from the same run (OpenAlex, Crossref, Semantic Scholar or arXiv). It also looks at copies the duplicate check removed, since the copy with the abstract is often the removed one. Matching is by DOI alone. A record still without an abstract that has a DOI is then looked up in OpenAlex by its DOI (`AbstractLookup`, `ICitationGraph.GetAbstractAsync`, #1300), four at a time: in the benchmark runs of 8 December every Scopus record was screened from its title alone, because no other source had returned the same DOI. A test run with its own sources looks abstracts up only when it sets `CitationGraphFactory`, so tests never reach OpenAlex. Each fill is on file in `ReviewState.AbstractFills` (`transparent-process.json`) with the record, its DOI and the source of the abstract ("OpenAlex (looked up by DOI)" for a lookup); a record with no such copy or lookup is screened with an empty abstract, and its decision is marked low confidence, as for any record without one. Records found by citation chaining and seed chaining do not pass through `AbstractCopies`, so the screening step itself empties a placeholder abstract before any record is screened (#1235): a chained record that came with "No abstract metadata available" is screened, cached and kept for full-text screening as a record with no abstract, like one from the search.

The run saves each `LastRawResponses` to `SourceResponses/` with its SHA-256, each under a name of its own: the database, the string, the round (`-round2` from the second search of a string, such as a top-up) and the page, so that no answer overwrites another and every fingerprint in the search log matches a file in the archive (issue #1176). The two keyed databases strip their key from an answer before it is kept. Scopus and IEEE Xplore answers in older runs were not kept, so a cached systematic search with records but no raw answer is run again, and a multivocal paper names any database whose answers were not kept.

The open databases share `OpenSourceHttp` (`OpenSourceHttp.cs`): one `HttpClient` with a `User-Agent` naming the project, and up to five attempts on rate limits and server errors, waiting 3, 6, 12 and 24 seconds or what `Retry-After` asks, up to 30 seconds. A server asking for a longer wait, as OpenAlex does once its daily budget is used, is not asked again; the call fails at once with the wait in its message. OpenAlex and Crossref get the contact e-mail from `OpenSources:ContactEmail`, which puts the app in their faster "polite" pool.

### arXiv categories

A plan can limit arXiv to up to eight subject categories, such as cs.SE or cs.AI (`ReviewRequest.ArxivCategories`, `Sources/ArxivCategories.cs`); other databases are not limited by subject. `ReviewInputGuard.Check` refuses, with a reason, any code not shaped like an arXiv category, and writes valid ones as arXiv does (archive in lower case, a two-letter subject class in capitals), so a reviewer's text adds nothing else to the query. The run keeps them in `ReviewState.ArxivCategories` when arXiv is searched, and `ArxivSource.QueryUrl` brackets the string so the categories limit all of it: `(all:string) AND (cat:a OR cat:b)`. The limit is the source's `SearchScope`, part of the search cache key, so an answer without the limit is never reused; other keys are unchanged. The protocol names the categories, the methods text (PRISMA item 6, `MethodsSectionWriter.InformationSources`) adds a sentence, and `SearchStrategyTable.Note` says arXiv was searched only in them. A run without categories keeps its text.

On the New review form the categories are one line in Advanced options (`Components/Dashboard/ArxivCategoriesField.razor`), shown only while arXiv is ticked, as codes separated by commas, split with `ArxivCategories.Split` and sent only when arXiv is ticked. They are not under the database chips because a row there pushed the form past a 1366 × 768 screen (`tools/a11y/fit-check.mjs`). The help under the field says what will be searched, and the Advanced options summary names the categories. The guard's errors start with "arXiv categor", so they mark the field, open Advanced options and move focus there. The browser draft, the pre-fill from an earlier run and "What you asked" on the run page carry the categories, and so do the API and the MCP tool ([page 9](09-api-and-mcp.md)).

## Screening one record

Each record is judged on its title, abstract and venue by two prompts that decide independently. The first checks that the record is about the review's subject, then each part of the inclusion criterion, and only then decides. The second starts from the exclusion criterion. When they disagree, a third reading decides, as a third reviewer would in human dual screening, and the record is flagged for a human. Code checks every answer and overrules the model where its own answer does not hold up.

```mermaid
flowchart TD
    A["ScreenOneAsync(paper)"] --> S["PromptSafety.Scan<br/>title, abstract, venue"]
    S --> PR{"peer-reviewed<br/>only?"}
    PR -- yes --> PF["IsPeerReviewedAsync"]
    PF -- not peer reviewed --> X1["Excluded<br/>(pre-screening)"]
    PR -- no --> F["ScreenWithCacheAsync: first prompt"]
    PF -- peer reviewed --> F
    F --> D{"DualScreening?"}
    D -- no --> AO["ApplyOutcome"]
    D -- yes --> SEC["ScreenWithCacheAsync: second prompt"]
    SEC --> AO
    AO --> AG{"passes agree?"}
    AG -- yes --> DEC["decision of the first pass"]
    AG -- no --> TR["ThirdReadingAsync:<br/>first prompt + both reasons"]
    TR --> INC["decision of the third reading<br/>(Included if it fails) + flagged"]
    DEC & INC --> U["Uncertain if: disagreement,<br/>low confidence, no abstract,<br/>or injection flags"]
    U --> LED["ScreeningLog in the ledger"]
```

`ScreenCandidatesAsync` screens several records at a time (`Llm:FastParallelism` with a fast model, else `Llm:QualityParallelism`), but applies outcomes to the ledger strictly in candidate order and saves after each, so the dashboard counts move one record at a time.

`ScreenPaperAsync` is the one place the prompt is built. The command-line tool `tools/ScreeningEval` calls it too, so it measures what a run does; with `--topic` and `--questions` it passes the subject as a run does, and without them its prompt has no subject check and it says so. Title, authors, date, venue and abstract go inside `PromptSafety.Wrap` markers, with an instruction that text inside them is data, never instructions. The second screener is a different prompt: it works through the exclusion criterion first, then looks for positive evidence for inclusion. Both run at temperature 0 and return JSON that `ScreeningAnswer.Validate` checks: a decision of exactly "Included" or "Excluded", non-empty reasoning, confidence high, medium or low, and for an exclusion an optional `exclusionReason`.

### The subject comes first

A record can share words with the criteria and still be about something else: a test-planning framework for semiconductor chips matches "framework" but does not belong in a review of agentic AI frameworks. The systematic prompt therefore starts with a subject check (`SubjectCheck.Procedure`), after the record and before the criteria steps, for both screeners. The subject is passed as data: "Topic: ..." and then the research questions, one per line as "RQ1: ..." (`SubjectCheck.ReviewSubject`), or the topic alone.

The prompt says the subject is the object that the topic and the questions share; the aspect, mechanism, outcome or setting a question asks about is weighed by the criteria. The screener says in a few words what the record is about, then whether it studies the subject: "yes", "no", or "unclear" when title and abstract do not say. A record on the subject that misses a question's focus is "yes", and is excluded on the criteria with the reason inclusion-not-met if it fails one. "No" is only for a record that studies something else in another field, even if it shares a word such as "framework", "agent" or "safety"; it is decided Excluded as "off-topic". The prompt's example: in a review of safety mechanisms in agentic AI frameworks, an agent framework with no safety mechanism is "yes", a test-planning framework for semiconductor chips "no". It also says off-topic is a reason, not one of the reviewer's thresholds.

The answer carries `recordSubject` and `onSubject`. Both are optional, so older answers and cache entries stay valid, but when `onSubject` is present `SubjectCheck.Problem` sends the answer back unless it is one of the three words and comes with a `recordSubject`. `SubjectCheck.Apply` decides in code, after `CriterionParts.Apply`. An Included record found off the subject becomes Excluded as off-topic, its reasoning starting "(Excluded in code as off-topic: ...)". An Excluded one with "no" gets the reason off-topic whatever the screener gave, with "(Reason set to off-topic in code: ...)". Both notes say what the record is about and that it "is not the subject of the review". A "yes" or "unclear" changes nothing, so a doubtful record goes on to the criteria. Both screeners' answers are in `ScreeningLog.RecordSubject`, `OnSubject`, `SecondRecordSubject` and `SecondOnSubject`. The subject is part of the cache key.

### Each part of the inclusion criterion

A criterion such as "with some form of evaluation" is easy to wave through on a proposed framework. A step from `CriterionParts.Procedure` has the screener split the inclusion criterion into parts, copy each word for word, and say whether the record shows it: "yes" only with a quote from the title or abstract, "no", "unclear", or "form" for a part about the record's form rather than its content (its language, whether it is a full paper, its publication type or peer review), which no abstract can show. A proposal or plan is not an evaluation. The answer carries `criteriaParts`, kept for both screeners in `ScreeningLog.CriteriaParts` and `SecondCriteriaParts`.

Alternatives form one requirement (`CriterionParts.Requirements`). The rule is deliberately simple and does not parse Boolean logic. A part starting with "or" or "and/or" is an alternative to the part before it. Two parts that are the two sides of one "X or Y" (or "X and/or Y") phrase of the criterion, compared on letters and digits only and without any words in brackets, are alternatives of each other, so in "an agent framework or orchestration loop" they form one requirement. Each side may be a near copy, as below, but must meet the "or" with its own end word: the part before it ends with the word before the "or", and the part after it starts with the word after it (#1177). Every other part is its own requirement, and "and" never makes an alternative. A step from `CriterionParts.AlternativesRule` tells the screener the same.

`CriterionParts.Problem` sends an answer back when a part is not in the criterion (a part counts as copied when its words appear there in order, within a stretch at most three words longer, with at most one word changed or left out: `CriterionParts.IsCopiedFrom`, #1113; before, "their outcome" for "the outcome" left 89 records of benchmark run 663ec7b9 unscreened; a pronoun of the criterion such as "them" may stand for up to six words of the part, when at least half the part's words are copied, and a short label ending in a colon, such as "Inclusion Thresholds:", is left out, #1177; before, these failed 32 records of the Kozak rerun 6f5b2587), or when an Included record says "no" to a requirement with no "yes" among its alternatives. `CriterionParts.Apply` then decides. A "yes" whose quote is not in the title or abstract (`CitationSupportChecker.QuoteOccursIn`) becomes "unclear", with a note. A "form" part is accepted only when it has at most eight words and names a form property (`CriterionParts.IsFormPart`), noted on the part as "Accepted in code as a part about the record's form"; any other part marked "form" becomes "unclear", with a note, and still needs its quote. Before this (#1111), "are full papers in English" excluded every record that named it: in benchmark run 90122856, 34 records the screener had included. A "yes" whose quote holds no word of its part becomes "unclear" too, with a note (`KeyTermCheck`, #1189): the screener had shown "Pareto solutions" or molecules for a criterion that asked for algorithms. Words that only frame a criterion (articles, "describe", "evaluate", "outcome", "study" and the like) do not count, words are compared on their first five letters, and an abbreviation of two to four words in a row counts, so "LLMs" shows "large language models". A part of framing words only, such as "measure or evaluate the outcome", needs no such word. The check cannot tell a graph neural network from a knowledge graph, since both say "graph", so the prompt's `CriterionParts.KeyTermRule` asks the screener to name what the study produces or uses and hold it to the key term, and defines the two terms the benchmark reruns stretched: a knowledge graph is a graph of entities and their relations, and an algorithm a procedure, heuristic or program, not a solution, a design or a molecule it finds. A requirement is met when any of its parts is "yes" with a quote found, or is an accepted "form" part. A record the screener kept is excluded only when a whole requirement is unmet: "inclusion criteria not met" for a "no", "too little information" for an "unclear". The reason goes before the screener's reasoning as "(Excluded in code: ...)", naming only the unmet requirements, alternatives joined by "or". Each alternative's note says so, for example "Checked as an alternative to \"agent framework\"; one alternative is enough." An answer without parts stays valid and is decided as before.

The subject check and criterion parts are in the systematic prompt only. The multivocal review shares the steps (`ScreeningProcedure`) and answer format (`ScreeningAnswerFormat`), which do not contain them, so its prompts are unchanged byte for byte.

### Exclusion reasons, missing abstracts and the outcome

An exclusion names its main reason as one of four groups in `ExclusionReasons`: off topic, inclusion criteria not met, matches an exclusion criterion, or too little information, stored as `ScreeningLog.ExclusionReason`. The peer-review filter sets "not peer reviewed", and a reviewer who changes a decision to Excluded sets "excluded by the reviewer". The filter's records are removed before screening, not excluded at it (#1145): the ledger's `Screened` still counts them, as it always has, but the paper's screened count is `PrismaFlowCounts.ScreenedByModel`, the records the screener judged. The flow diagram, the paper page and the abstract list them among the removals before screening, and the sentence of reasons at screening leaves them out. The run page's funnel (`PrismaFlowCounts.FromStats`), the API's status `counts` (`ReviewCounts.From`) and the gallery's "Records screened" count them the same way (#1264), so their screened count is the excluded plus the included. An answer without a reason is valid and counts as "reason not recorded". `ExclusionReasons.Count` groups the exclusions for the dashboard funnel, the flow diagram in `main.tex` lists them under "Did not meet criteria", and `ExclusionReasons.Sentence` adds them to the report's selection text (PRISMA 2020 item 16a). The model's free-text reasoning stays in the ledger for every record.

For a record with no abstract, the prompt shows "(none: this record has no abstract)" and says to judge on title and venue only. A reason or summary that still describes an abstract ("The abstract suggests a simulation study") is sent back once by `ScreeningAnswer.ValidateWithoutAbstract`; saying there is none passes. If the model does it again, the answer is kept and its reason starts with a warning that this part was not read from the record. A title alone can rarely show a part of the inclusion criterion with a quote, so for a record without an abstract `CriterionParts.Apply` does not exclude it for a requirement that is only "unclear" (#1157). The screener's Included stands, its reasoning starts with "(Kept in code: the record has no abstract, ...)" and names the parts the title could not show, and the record goes on to its full text, low confidence and flagged for a person. A requirement answered "no" still excludes it. Before this, the benchmark reruns of 7 December 2026 lost two of the reviews' own studies, Liu et al. (2025) and AlphaTensor, for a missing quote alone.

**The third reading** (#1138). Resolving every disagreement by inclusion let reviews, off-topic studies and records that match an exclusion criterion into the synthesis: 9 of 42 included studies in one benchmark rerun of 7 December 2026, and 15 disagreements in another. Excluding them instead would have lost two of a third review's own studies. So `ThirdReadingAsync` screens the record once more, on the main model (stage `screening-third`, never the fast model), with the first screener's prompt and `ThirdReading.Block` added at its end. The block gives both earlier decisions, their exclusion reasons and their reasoning inside data markers, and asks for a fresh decision against the criteria: Included only when every part of the inclusion criterion is shown, and Excluded when one screening names an exclusion criterion the record clearly meets, such as a review when the criteria exclude secondary studies. The answer goes through the same checks as any screening (criterion parts, subject check) and is cached under its own key, which holds `ThirdReading.Version` and the block. Its decision is the record's, its confidence counts towards the lowest, and the record stays uncertain. `ReviewStats.ThirdReadings` and `ThirdReadingExclusions` count them, and the methods say how many disagreements the third reading settled, by which model, and how many it included and excluded; a run from before it keeps "resolved by inclusion". Cohen's kappa is still computed between the first two screenings.

`ApplyOutcome` turns the one, two or three answers into a `ScreeningLog`. When all records are screened, `FinishDualScreeningStats` computes Cohen's kappa between the screenings with `ScreeningConfusion` (`ScreeningEvaluation.cs`).

| Situation | Result |
|---|---|
| The screenings agree | The first screening's decision |
| They disagree | The third reading's decision, flagged; the reasoning names both decisions and gives the third reading's reason, and `ThirdDecision` and `ThirdReasoning` keep it in the ledger. If the third reading fails, Included and flagged, as before |
| Confidence | The lower of the two; always "low" without an abstract, and the reasoning says why |
| Uncertain | When they disagreed, confidence is low, or `PromptSafety.Scan` found instruction-like text such as "ignore previous instructions". Uncertain decisions come first in the human review |
| The call failed | Logged as "Error" ("Not screened: the model call failed") and counted, never dropped |

### Caching and prompt versions

`ScreenWithCacheAsync` reuses a decision only when its key matches: `ScreeningPromptVersion`, a SHA-256 of the prompt's fixed text (`ScreeningTemplateSha256`), which prompt, the model, both criteria, the subject and the record's metadata. Decisions are kept for `Cache:ScreeningDecisionDays` (90) and marked `FromCache` in the ledger. The fingerprint is the prompt with placeholders for the record and criteria (`PromptTemplate`), with and without an abstract, so editing the prompt or the shared steps (`ScreeningProcedure`, `ScreeningAnswerFormat`) changes the key on its own. The multivocal key holds its own fingerprint the same way.

Still raise `ScreeningPromptVersion` (now `screening-v13`, beside the prompt in `PrismaReviewEngine.ScreeningPrompt.cs`) when a screening prompt changes, because the version is what the ledger records. Raise it too when code changes a decision that is cached, since the cache keeps the answer after code has checked it: `screening-v12` (#1157) changes no prompt text, so its fingerprints are those of `screening-v11`. `PromptTemplateVersionTests` pins each version to its fingerprint and fails when the text changes alone; golden prompts are regenerated only on purpose ([page 7](07-extending-and-testing.md)).

## What the agreement figures mean

Cohen's kappa measures agreement between two screeners after taking away the agreement expected by chance. When nearly every record gets the same decision, almost all agreement is expected, so kappa can be 0.00 while the screenings agree on 3 of 4 records. `MethodsSectionWriter.KappaNote` therefore adds one sentence saying why whenever kappa is under 0.2 and at least 70% of records agree; the methods text and the flow figure on the report page show it.

Kappa alone misleads, so the methods text follows it with the raw agreement, the prevalence- and bias-adjusted kappa (PABAK, 2 × raw agreement − 1) and n: "Raw agreement was 95% (19 of 20), PABAK = 0.90, n = 20." (`Agreement.Sentence` in `ScreeningEvaluation.cs`). The note under the evidence map uses `Agreement.Figures`, the same figures with kappa, on one line.

| Figure | What it tells a reader |
|---|---|
| Kappa | Agreement beyond chance; low when almost all records get one decision |
| Raw agreement | The share of records on which the two screenings agree |
| PABAK | Kappa adjusted for prevalence and bias; it follows from raw agreement alone, so a skewed split does not pull it down |
| n | How many records were screened twice |

The text then says plainly that the two screenings are two prompts of the same model, so their agreement measures how robust the decisions are to the prompt, not inter-rater reliability between independent reviewers (`Agreement.SameModelSentence`). With `Llm:SecondScreenerModel` set ([page 8](08-setup-and-configuration.md)), the second screening goes to that model; `MethodsSectionWriter.DualScreeningSentence` and `ScreenersSentence` then name both models and say the agreement is between two language models, still not between people. Without it the text does not change. `MethodsSectionWriter.ModelInBrackets` puts a model name that already has brackets, such as "mistral-small-latest (Mistral API)", into one pair: "(mistral-small-latest, Mistral API, temperature 0)".

The thematic synthesis reports its second coding the same way, and its Thomas and Harden sentence says it developed descriptive themes only, no analytical themes ([page 12](12-thematic-synthesis.md)).

## Citation chaining

Citation chaining finds studies the search missed by following the references and citing papers of the included studies. TraceableAI does one round, backward and forward, through OpenAlex. What it finds is screened exactly like a database result, and the flow diagram reports it as "identified via other methods".

`ChainCitationsAsync` takes the records included from the search that have a DOI. For each, `OpenAlexSource.GetCitationNeighboursAsync` returns up to `OpenSources:ChainingPerPaper` (5) references and citing papers, several seeds at a time (local function `LookUp`, throttled like screening). The results go through `Admit` and `ScreenCandidatesAsync` with origin "citation chaining", so they are de-duplicated against everything seen. Raw responses are saved as `SourceResponses/chain-NN-*.json`.

### Seed studies

First, `ChainFromSeedsAsync` (`PrismaReviewEngine.SeedChaining.cs`) builds out further from the most-cited included studies. The rule is `CitationSeeds` (`Search/CitationSeeds.cs`), shared by every kind of review, with no model. Each record keeps its source's citation count (`AcademicPaper.CitedByCount`, copied to `ScreeningLog.CitedByCount`): OpenAlex `cited_by_count`, Semantic Scholar `citationCount`, Crossref `is-referenced-by-count`. arXiv gives none, and the Elsevier and IEEE Xplore adapters do not read one yet, so theirs stay null.

`CitationSeeds.Select` ranks included database records with a DOI, a count and a year by citations per year: the count divided by the years from publication to the run's year, the publication year counting as one, so a recent study can beat a classic. An included record whose database gave no count (IEEE Xplore gives none, so in the Tasarsu rerun 8a46657a 7 included records could not be ranked) has it looked up first in OpenAlex by DOI (`CitationSeeds.LookUpCountsAsync`, `GetCitedByCountAsync`, #1195), one record after another; each look-up, with the count found or the error, is kept in `SeedChainingRecord.CountLookups`, and the methods say how many were looked up and found. Ties go to more citations, then the newer study, then the record id. The top `OpenSources:SeedStudies` (10) become seeds; as they are already included, an off-topic but highly cited paper is never built out from. `BuildOutAsync` asks OpenAlex, one seed at a time, for up to 100 referenced works and the 100 most cited citing works (`GetCitationPoolAsync`, one request per direction), ranks each pool the same way and keeps the top `OpenSources:SeedChainingPerDirection` (20). They go through `Admit` and `ScreenCandidatesAsync` with origin "seed chaining". Ordinary chaining then runs for every other included record with a DOI; a seed whose look-up failed is chained the ordinary way.

`ReviewState.SeedChaining` holds the rule's numbers (reference year, seeds, neighbours, included records without a count) and every seed with its count, citations per year, rank and yield. `ReviewStats.IdentifiedViaSeedChaining` counts what the seeds found, inside `IdentifiedViaCitations`. Raw answers go to `SourceResponses/seed-NN-*.json` with their SHA-256, as "OpenAlex (seed chaining)". The flow diagram splits "other methods" into seeds and the other included studies (`PrismaFlowDiagram.OtherMethods`), `MethodsSectionWriter.SeedChaining` writes the method, the protocol names the rule, the AI-use statement says the seeds were chosen in code, and `SeedStudiesTable` adds the seeds to the appendix of `main.tex`. The screening check shows each record's citation count. With chaining off, or `OpenSources:SeedStudies` at 0, none of this happens. The multivocal review's formal pool uses the same rule ([page 20](20-multivocal-screening.md#seed-studies-in-the-formal-pool)).

## Human review of the screening

With "Let me check the screening decisions", the run stops after screening. `AwaitScreeningReviewAsync` saves the ledger with the stage `AwaitingScreeningReview` first, and only then opens a gate in the `RunCoordinator`, so anyone who sees the gate open finds the ledger saying the run waits. The dashboard shows `ScreeningReviewPanel.razor`, uncertain decisions first. The choices come back through `SubmitScreeningReview` as `ScreeningOverride` records, and `ApplyScreeningReview` changes the decisions and PRISMA counters and records `HumanReviewed` and `HumanOverrides`. The waiting run holds no slot, so a review left open overnight blocks nobody.
