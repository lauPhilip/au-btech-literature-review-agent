# design

This folder holds TraceableAI's report style: the one look that every report shares, whatever kind of review wrote it. The systematic review set the style, and the multivocal review, the rapid brief and the later living review follow it. They differ in what they say and in the order of their sections, not in how they look. Lau agreed the style on 9 December 2026 ([decision 0028](../docs/decisions/0028-shared-report-style.md)). The canvas it was drawn on is [TraceableAI report style](https://claude.ai/artifact/6yizmdEijMo6ecF2Ju8U12).

The colours, fonts, sizes and rules are kept as data in [tokens.json](tokens.json), so a tool or an agent can read them. The site applies them through the theme variables in `Styles/tailwind.input.css`, the `ui-*` classes and `wwwroot/css/report-paper.css`; main.tex applies them in `Report/PaperLatex.Preamble.cs`. When a value changes, change it here and in those files in the same pull request. How the parts are built is on [wiki page 21](../docs/wiki/21-report-style.md).

## Six rules

Every report has one front page. It carries the masthead with the wordmark, the kind of review and its guideline, the note that an AI system wrote it, the title, the byline, the article info and the abstract. Only the kind line and the guideline change from one review to another.

Text to read is serif and text to use is sans. Report prose, the title and the section headings are set in Charter on the page and in XCharter in main.tex, or Bitstream Charter where XCharter is not installed. Labels, tables, chips and buttons are set in Inter, and the wordmark and buttons in Poppins, or AU Passata where it is installed.

Navy is the only brand colour. Any other colour means a citation verdict, and is always shown with a word or an icon. Count charts, such as studies by year, use navy and its tints.

Everything is square except buttons (decision 0003). Rules are 1 px hairlines, and the only 2 px rule is the one under the masthead.

A report keeps journal conventions. A table has its caption above it, three rules and no vertical lines. A figure has no frame and its caption below it.

The words are plain English. Headings are in sentence case (issue #1420), sentences are short, and the method, the counts and the references are written in code.

## Colours

| Token | Light | Use |
|---|---|---|
| Navy | #13294B | Headings, wordmark, links, count charts |
| Ink | #0E1626 | Body text, the masthead rule, table rules in print |
| Muted | #4A5568 | Labels, the run line, notes |
| Line | #E3E8F0 | Hairlines under headings and around sheets |
| Soft | #F6F8FB | Table heads, the method box |
| Panel | #E9EFF7 | The desk the sheets lie on |
| Disclosure | #B45309 on #FFF7E6 | The note that an AI system wrote the report |

The five citation verdicts each have a text colour, a fill, a border and a chart colour. Supported is #147A4B, partly supported #B45309, not supported #B42318, abstract only #1D6FA8 and unverifiable #5B6472. The dark theme values are in `Styles/tailwind.input.css`, and every text colour reaches 4.5:1 on its fill.

## Type

| Role | Page | main.tex |
|---|---|---|
| Title | Serif, 26–36 px, regular, navy | `\LARGE`, bold |
| Section heading | Serif, 22 px, navy, hairline below | `\section` |
| Subsection | Serif, 17 px, bold, navy | `\subsection` |
| Body | Serif, 16 px, line height 1.55–1.6, about 66 letters a line | 10 pt, two columns for a full paper |
| Labels, tables, captions' labels | Inter, 13–15 px | Sans, `\small` |
| Kind line | Inter, 12 px, capitals, tracked 0.14 em, muted | Sans, `\scriptsize`, bold, grey |
| Hashes, run ids | Monospace, 12 px | `\ttfamily` |

## Parts every report shares

| Part | On the page | In main.tex |
|---|---|---|
| Front page | `Components/Paper/ArticleFront.razor` | The title block written by `PaperLatex.Build` |
| Citation marker and card | `CitedProse`, `CitationCheckPanel`, `CitationAttentionBar` | Numbered citations, sorted and ranged |
| Table | A `<caption>` above, three rules | booktabs, caption above |
| Figure | `ui-figure` and `ui-caption`, caption below | `figure`, caption below |
| Method box | A soft box that says how the review was made; the rapid brief lists its shortcuts in it. Built first for the rapid brief | The same box |
| Declarations, references, appendix | The same order and wording in every report | APA 7, the AI statements in the appendix |

## The review output page

Every review's output page should be one shell (issue #1421): a toolbar with "Back to the run", "Edit the text" for the owner and a More menu; a sticky contents list on the left from 1024 px; the report as A4 sheets on the desk; and a citation panel with the verdict bar, the filters, "Next flagged citation" and the Download card on the right from 1500 px. Below 1500 px an attention bar steps through the flagged citations, and below 768 px the report is one continuous sheet. The page reads the finished run's files each time it loads. Each review gives the shell only its outline and its sections. The shell is `Components/Paper/ReportShell.razor`, and the systematic report (`SpecMatrix.razor`) and the multivocal paper (`MultivocalPaperPage.razor`) both use it.

## How each review uses the style

| | Systematic | Multivocal | Rapid brief |
|---|---|---|---|
| Guideline on the masthead | PRISMA 2020 | Garousi et al. (2019) | Set in step R5 of [the rapid review plan](../docs/roadmap/rapid-review.md) |
| Length | About 15–25 pages, two columns | The same | Two to four pages, one column |
| Abstract | Structured, PRISMA headings | Structured | A five-sentence summary |
| Sections | Introduction, methods, included studies, results and synthesis, discussion, conclusion | Introduction, methodology by Garousi's steps (G1–G13), data and the flow of sources, results by research question, discussion, benefits of this review (G14), conclusion | Scope, how this overview was made, at most three findings, evidence table, gaps, limitations |
| Shared at the end | Declarations, references, appendix | The same | Short declarations, references |

A living review will be the systematic paper with one more shared part: a version strip under the masthead that says which update this is and what changed since the last one.
