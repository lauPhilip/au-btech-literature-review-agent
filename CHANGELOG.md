# Changelog

All notable changes to TraceableAI are listed here, newest first. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/spec/v2.0.0.html). While the version starts with 0, the method and the output may still change between minor versions.

Each version's section becomes the notes of its GitHub release, so write it like a game's patch notes, for someone deciding which version to use or cite. Versions after 0.6.0, and [Unreleased], follow the shape below; the release check stops the release when they break it. Versions up to 0.6.0 stay in the older Keep a Changelog form (**Added**, **Changed** and **Fixed**, with exactly one emoji) and are never rewritten. Changes that are merged but not yet released go under [Unreleased]. How to publish a version is in [CONTRIBUTING.md](CONTRIBUTING.md#publishing-a-version).

A section starts with a signed dev note: a blockquote that begins `> **Dev note:**`, two to four casual sentences on what the patch is about and why, and the signature `> — The TraceableAI team`. Then comes `### 🌟 Patch highlights`, one short paragraph with the headline changes for someone running a review and whether a new run can differ from the last version. After it come the areas that have changes, one `###` section each, in the order of the table. Inside an area, a `####` heading names a stage or a feature, such as Screening or Themes. Under it a short "why" quote (`>`) says why it changed, and one bullet follows for each change. A change with a before and after is written as `- **Label**: old ⇒ new`, with one arrow and exact values; a change without a clean before and after is a plain bullet. The last section, `#### Running it yourself

> You could build the app from the Dockerfile, but no ready image was published.

- **Docker image**: none ⇒ one on the GitHub container registry with each release, tagged with its version
- The setup page in the wiki shows how to pull it and pass your Mistral key when you start it.

### 🐛 Bug fixes`, is a list in which every item starts with "Fixed a bug where".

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

Version 0.7.0 is in [docs/changelog-0.7.md](docs/changelog-0.7.md), version 0.6.0 is in [docs/changelog-0.6.md](docs/changelog-0.6.md), and versions 0.5.0 and earlier are in [docs/changelog-archive.md](docs/changelog-archive.md), so that this file stays under 300 lines.

## [Unreleased]

## [0.8.0] - 2026-12-02

> **Dev note:** This patch is about papers a journal would take seriously and an API other sites can trust. The themes now compare their studies, strong verbs need strong evidence, and the paper reports its AI use and its search the way the guidelines ask. Other tools can now plan, start and check a review through the API and MCP.
> — The TraceableAI team

### 🌟 Patch highlights

Themes that walk through their studies one by one are sent back to compare them, and a claim stronger than its evidence is sent back to be toned down. The statement on AI use now follows RAISE, and the search is reported with PRISMA-S, both with tables in the appendix. The self-check has two new checks, so it has twelve. The Decision log now downloads the run's full ledger as JSON, an arXiv search can be kept to the subject categories you name, and citations are written in one form, such as "[2, 9, 11]". Through the API and MCP you can now check a review before it starts, and read each study's evidence and each citation's verdict. A new run can differ from 0.7.0: themes, the closing parts and the statement on AI use can read differently, and a multivocal summary can be worded a little differently.

### 🔬 Systematic review

#### Language model

> Mistral's EU address costs 10% more on every call, so it is a choice for the server, not the default.

- A server can now send its model calls to Mistral's EU address with Llm:MistralBaseUrl, so your text is processed in the EU. It costs 10% more.

#### Screening

> Two prompts on one model share its blind spots, so the two screenings could agree more than two real screeners would.

- A server can now give the second screening its own model with Llm:SecondScreenerModel. The protocol, the methods, the limitations, the statement on AI use and llm-calls.json then name both models, and the agreement is called agreement between two models. Left empty, nothing changes.

#### Statement on AI use

> Cochrane, Campbell, JBI and CEE now expect AI use in a review to be reported step by step (RAISE, 2025).

- **Statement on AI use**: one line on the model ⇒ each step with its model, days and calls, what a person did or did not check, how each step was checked, and its known limits
- main.tex has a new table of RAISE's points against where the paper reports them.
- **Search reporting**: PRISMA 2020 only ⇒ also PRISMA-S, with a table of the records per source and a 16-item checklist. The PRISMA 2020 checklist still ends the paper.

#### Themes

> A theme that says "one study found ... another found ... a third reported ..." is a summary, not a synthesis.

- **A theme that walks through its studies**: kept as written ⇒ sent back once to lead with the finding across the studies, then the studies that support, qualify or contradict it
- A theme that still lists after the send-back is kept, and its writing notes say so. The multivocal review's themes get the same rule.
- **Self-check**: ten checks ⇒ eleven. The new note, "Synthesis across studies", counts the themes that only list.
- **Strong verbs under low certainty**: allowed ⇒ an answer or conclusion rated low certainty that says "shows" or "proves" is sent back once
- A sentence that cites only surveys, interviews or case studies and says "leads to" or "improves" is sent back once, to say "was associated with" instead.
- **Self-check**: eleven checks ⇒ twelve. The new note, "Claim strength", counts sentences in the answers and the conclusion whose verb is stronger than their certainty.

#### Discussion

> One failed discussion threw away three finished theme sections, so the paper had no results by theme and no conclusion.

- **Failed discussion**: the themes dropped for a one-pass overview ⇒ the themes kept, and the paper says the discussion is missing
- The discussion gets one more try, so a sentence with too many references is still fixed after two other send-backs. The multivocal discussion gets it too.
- The conclusion, limitations and answers are still written from the themes.
- **Too many references in a discussion sentence**: the whole discussion and conclusion lost ⇒ the sentence split at its clauses, and the sections kept
- A send-back now names every sentence with too many references, not only the first. The closing no longer cites the studies left out of the themes.

#### Rationale and answers

> Run 34d1af9a's rationale began "They use ...", with nothing before it, and its answers built in code read as a list of loose fragments.

- **Rationale opening**: "They use ..." ⇒ the subject named in full. A rationale that opens on "They" or "These" is sent back.
- **A rationale that lists studies**: caught from four cited sentences ⇒ caught from three
- **Answers built in code**: loose fragments ⇒ a first line that says they are not a synthesis, then "Study [3] reports: ..."
- **Certainty summary**: "Of the two answers ..., two are of moderate certainty." ⇒ "Both answers ... are of moderate certainty."

#### Citations in the text

> The paper printed "[9][2][11]", opened a sentence with a bare "[9]", and wrote "No evaluated platform may combine ..." for what one study found.

- **Markers side by side**: "[9][2][11]" ⇒ "[2, 9, 11]", on the page and in main.tex
- A sentence that starts with a marker now names it: "Study [9] describes". A marker stuck to a word gets a space.
- Two more bare markers are named: "[1, 2].[1] proposes" and "evidence, [1] suggests" now read "Study [1] proposes" and "evidence, Study [1] suggests".
- **Hedge rule**: "No platform may combine ..." ⇒ "None of the evaluated platforms combined ...". What a study found in its own sample is stated plainly.

#### Wording

> Run 866a897b put "Architectural and Agent-Level Safety Mechanisms" in running text, opened sentences with "12 studies yielded 36 codes", and cited a study for "abstract-only reports".

- **Theme names**: "Architectural and Agent-Level Safety Mechanisms" in a sentence ⇒ "architectural and agent-level safety mechanisms". The keywords line is lowered as a whole too, and acronyms such as RTW-A stay.
- **Numbers that open a sentence**: "12 studies yielded 36 codes" ⇒ "Of the 16 included studies, 12 yielded 36 codes". The same holds for the abstract and each theme.
- **Empty sentences**: "X is reported [1], and Y is reported [2]." is sent back to the model.
- **Reading basis**: a cited sentence in the rationale or the discussion that says "abstract-only" or "full text" is sent back. The methods text says what the review read.
- The overview of the synthesis in a systematic paper is worded a little differently.

#### References

> Reference [9] had its whole citation in the venue, and a book chapter named its book series where its book should be.

- **A venue that holds a whole citation**: the authors, title, date and place again ⇒ only the proceedings, with the pages
- **A book chapter**: "*Advances in computational intelligence and robotics book series*, 161–182." ⇒ "In *Accelerating logistics through generative AI, ...* (pp. 161–182). IGI Global Scientific Publishing."
- A chapter names the book's editors when its record has them, and BibTeX gets the book, editors and publisher.
- The self-check no longer says an arXiv preprint has no venue.

### 🧭 Multivocal review (preview)

#### Second screening

> The multivocal review screened twice with one model, so its kappa measured how stable that model was, not how far two screeners agreed.

- A server's Llm:SecondScreenerModel now also gives the multivocal review's second screening its own model. The protocol, the method, the data appendix and the statement on AI use then name both models and say the kappa is agreement between two models. Left empty, nothing changes.

#### Summary for practitioners

> The summary said "as 65 sources describe" next to a practice that those 65 sources did not describe.

- **Counts in the summary**: a count of sources in an item ⇒ no count; the results give the counts
- An item that gives a count is sent back to the model with the count quoted.

#### Tensions between sources

> A tension "between the state of the art and the state of the practice" cited two sources that did not disagree.

- **Sources of a tension**: the first pair the code found ⇒ the two quotes the model named, checked in code
- A tension with no checked pair cites no source, has no pool label, and says so.

### 📄 Report page

#### Paper body

> The paper opened with "The paper checked itself: ...", and a list under the concept map repeated the diagram right below it.

- **Self-check box**: at the top of the paper ⇒ under the report; Article info still gives its one line
- **Cited boxes of the diagram**: a list under the figure ⇒ a table in the appendix, with a one-line pointer under the figure

#### Journal style

> The article front looked like a journal, but the text under it looked like a web page: large sans text, boxed figures and coloured chips.

- **Body text**: 17 px sans at 1.7 ⇒ the abstract's serif at 16 px and 1.55, as wide as the sheet
- **Headings**: Poppins ⇒ the title's serif in navy, with a thin rule under each chapter
- **Figures**: a box with the caption on top ⇒ no box, with the caption under the figure
- **Tables**: the evidence map and the run's table get numbered captions above them, such as "Table 4.1".
- **Citation numbers**: a filled chip ⇒ a plain number in its verdict's colour. It still opens what the check found.
- **Paragraphs on the page**: line breaks inside one block ⇒ one block per paragraph, so a page break falls between lines of a paragraph, not mid-gap.

#### Decision log

> The button said "Decision log" but gave only the screening, so the reasons for every later step were in the archive alone.

- **Decision log**: screened records as RIS ⇒ the run's whole ledger as JSON (ledger.json)
- The printed paper links to the same file. A multivocal paper still gives its screened sources as RIS.

### 🔍 Search and sources

#### arXiv subject categories

> A search of all of arXiv brought in papers from other fields, and each one cost a screening call.

- **arXiv search**: every field of arXiv ⇒ only the subject categories you name, such as cs.SE or cs.AI, in the new arXiv categories field under Advanced options, or as arxivCategories in the API or the MCP tool
- The protocol, the methods text and the note under the search strategy table name the categories. A code that is not an arXiv category is refused. The field shows only while arXiv is ticked, and your draft and "New review with these settings" keep it.

### 🌐 Site

#### API and MCP

> An assistant that calls TraceableAI should be able to check a claim, not only read the report.

- **New API calls**: none ⇒ `/evidence` (each study's values with their quotes) and `/citations` (each cited sentence with its verdict and quote)
- **New MCP tools**: five ⇒ seven, with `get_review_evidence` and `explain_sentence`, which takes one sentence of the report and gives its citations
- Every MCP tool now has an output schema and gives structured results, so an assistant can rely on the field names.
- **Check before you start**: none ⇒ `POST /reviews/plan` and the MCP tool `plan_literature_review` show the protocol, strings, databases and keys a start would use, with nothing started

#### Running more than one instance

> A load balancer needs to know when an instance can take traffic, and every instance must count limits alike.

- **Health for a load balancer**: `/health` only ⇒ also `/health/live` and `/health/ready`, which turns 503 as soon as the app starts to stop
- A server can now share its key ring through a folder or PostgreSQL, and its limit counters through `Limits:HmacSecret`. Left unset, nothing changes.
- A server can set `Host:ShutdownTimeoutMinutes` so a restart waits for running reviews instead of stopping them after 30 seconds.
- **Client address in the API's limiter**: held as the plain address ⇒ counted by an HMAC

#### Developer wiki

> The wiki lived only in GitHub's Wiki tab, which search engines and AI tools rank poorly.

- **Where the wiki lives**: GitHub's Wiki tab only ⇒ the site's own address too, at /docs, with its diagrams drawn
- Each page links to its source file, and the sitemap and llms.txt list the pages. The Wiki tab still gets a copy.
- The table of where to make a change is now also a data file that tools can read. A check on each pull request keeps it in step with the guide and the test map.
- We ran a one-time mutation test on the citation check. It found gaps in the tests. The worst ones now have tests, and so do the smaller ones. The docs folder has the full result.

#### Guides

> Every page on the site described a feature. None answered what a researcher searches for before they know the tool.

- **Guides**: none ⇒ two, "How to verify AI citations" and "Ten questions to ask any AI review tool"
- The first works with any tool or none, and ends with the checks on one example report. The second links each question to where this tool does it.
- **Our own numbers**: per run on the metrics page only ⇒ also a page with the share of each verdict over every review, per quarter and by model
- A new page says what a traceable literature review is, and the checks such a review must pass.

#### Example reports

> Shared reports were hard to find from outside the site, and a shared link showed only a general line about the tool.

- **Filters**: type and search only ⇒ also the year a report finished and the TraceableAI version it was made with
- **Shared link preview**: a general line about the tool ⇒ the kind of review and its first research question
- The gallery and each shared report are now in the sitemap, so search engines can find them.
- **Page title of a shared report**: the report's title ⇒ the research question it answers
- Above the report, the page now shows how many records were found, screened and included, the verdict bar, and each theme in one line.

#### Accessibility

> The automatic accessibility check looked at the site's pages, but not at a finished report.

- **Report pages checked**: none ⇒ a systematic and a multivocal report, light and dark, with folded parts and a citation card open
- All of them pass with no faults found. A check with a screen reader by a person is still to come.

### 🐛 Bug fixes

- Fixed a bug where the API's answer to too many calls could be kept by a cache.
- Fixed a bug where an API cancel that sent the edit key header twice, both times blank, could be told the key was wrong instead of missing.
- Fixed a bug where a deleted run's download, a mistyped address or another error showed a blank page in the browser. Every error now has its own page that says what happened and where to go next.
- Fixed a bug where hidden characters could stay in text sent to the model: a zero-width joiner next to a plain letter, or a tag character that formed again once the characters around it were removed.
- Fixed a bug where a paper or topic holding U+FFFE or half of a character pair made the quote check, the quote locator or the gallery fingerprint fail.
- Fixed a bug where a form field holding U+FFFE caused a server error, and where cleaning a reviewer's text twice could change it the second time.
- Fixed a bug where a heading stood alone on a page and its text started on the next one. A paragraph now breaks between two lines when it cannot move whole.
- Fixed a bug where a long paragraph ran over the page footer and out of the page.
- Fixed a bug where a tall concept map ran across the edge of a page. It is now scaled to fit one page.
- Fixed a bug where citations in Table A.1 broke after every letter on a wide screen. They now break between words.
- Fixed a bug where the abstract or conclusion was sent back for a plain "requires" or "must", such as "a study notes that its protocol requires sign-off". Only a claim in the review's own voice is sent back now.
- Fixed a bug where the self-check did not count a figure repeated in a comparison table or a list, only in a diagram.
- Fixed a bug where links in the concept map of main.tex ran through other boxes. Linked boxes now sit side by side, and a long link goes around the boxes.
- Fixed a bug where main.tex left blank space between two figures in the results.
- Fixed a bug where the tab of a multivocal run page did not say when the run had finished while the page was open.
- Fixed a bug where the citation repair could drop a citation after a word such as "in" or "between" at the end of a sentence, so "The gap is widest in [1]." became "The gap is widest in." Such a citation now stays, and the audit logs the drop as not applied.
- Fixed a bug where a citation range written backwards, such as "[5–3]", stopped main.tex from being written.
- Fixed a bug where a web address in main.tex could lose its link or take another one, when a word was written onto it or it held brackets. A "^" in an address is now written safely too.
- Fixed a bug where superscript digits side by side, such as "10⁴⁵", stopped main.tex from compiling.
- Fixed a bug where the character U+FFFE in a source stopped main.tex from being written.
- Fixed a bug where the self-check read "thirty-eight records" as 8 and reported a fault that was not there. Counts in words such as "forty-six" and "one hundred and five" are now read whole.
- Fixed a bug where a number with a thousands separator, such as "1,234 records", did not match the run's count of 1234. The self-check called it a fault, and a writing step could send a right abstract back.
- Fixed a bug where a call to the MCP address with no content type, an unknown charset or wrong parameters made the server answer with an error 500. It now answers 415 or 400 with a plain problem answer.
- Fixed a bug where the API answered a wrong method, an unknown address or a body that was not JSON with an empty body. Every such error now has a problem answer like the others.
- Fixed a bug where the protocol preview on the multivocal planning page left out the seed step that the stored protocol describes.
- Fixed a bug where a source's answer could put a link that is not a web address, such as "javascript:", into a paper's record. Only http and https links are kept.
- Fixed a bug where one field of the wrong type in an answer from OpenAlex, Crossref, Semantic Scholar, IEEE Xplore or Scopus lost every record of that answer. The field is now read as missing.
- Fixed a bug where an arXiv answer with a document type declaration was read with its entities. Such an answer is now refused.
- Fixed a bug where a model answer holding half of an emoji or another broken character stopped the whole step instead of being sent back.
- Fixed a bug where a systematic review of "primary sources" was not marked as a secondary study when its method quote named no review design.
- Fixed a bug where Table A.1's summary of a study gave a figure that disagreed with the extraction from the full text. Such a sentence is now left out, and the change is on file.
- Fixed a bug where a sentence about the review's own reading across studies, such as "The remaining gap is ..." or "Together they indicate ...", carried one study's citation and read as that study's finding.
- Fixed a bug where the discussion could name a theme the review does not have.
- Fixed a bug where a pointer to an earlier theme was padded into a long clause, and a term from a paper was copied without saying what it means.
- Fixed a bug where a dashed link in the concept map, the review's own reading, still printed a citation or the note "(review reading)".
- Fixed a bug where a concept-map link repeated a result figure the discussion had already used. Link labels now carry no figures.
- Fixed a bug where one sentence that restated what the review read, such as "Full text was read for 9 of these", made the whole closing fail, so the paper lost its conclusion, limitations, implications and future research. Such a sentence is now dropped in code and noted.
- Fixed a bug where the self-check counted three missing closing parts when the paper was missing four. A paper without a conclusion is now a fault.
- Fixed a bug where the methods counted citations lost in a rewrite as dropped or removed, so the numbers did not match citation-audit.json. Drops and removals are now counted from its lists, and the rest are named as left out by a rewrite.
- Fixed a bug where a private-use character in a source's text printed a dagger and the footnote "The automated check could not confirm this citation."
- Fixed a bug where the sentences on the certainty of the answers were printed twice, with the certainty table and again in the Conclusion.

[Unreleased]: https://github.com/lauPhilip/au-btech-literature-review-agent/compare/v0.8.0...HEAD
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
