# 21. The report style every review shares

TraceableAI writes more than one kind of review: the systematic review, the multivocal review, and soon the rapid brief and the living review. Each follows its own guideline, so each has its own sections. They should still look like issues of one journal, so a reader who knows one report can read any other. This page explains how the shared style is kept and where the code applies it. The style itself, with every colour, font and size, is in the [design folder](../../design/README.md), and the choice is [decision 0028](../decisions/0028-shared-report-style.md).

## One source for the style

The style is written down once, in `design/README.md` for people and `design/tokens.json` for tools. Three places apply it. The site reads the theme variables in `Styles/tailwind.input.css`, through the `ui-*` classes and `wwwroot/css/report-paper.css` for the report on screen. Printing uses `wwwroot/css/journal-print.css`. main.tex takes its fonts, colours and layout from `Report/PaperLatex.Preamble.cs`, which both kinds of paper share through `PaperLatex.Build` ([page 15](15-paper-and-latex.md)).

A change to a colour, a font or a part is made in the design folder and in these files in the same pull request. Because the systematic review's golden main.tex pins the preamble line by line, such a change also regenerates `Golden/systematic-main.tex` and `Golden/multivocal-main.tex`, once and on purpose.

## What is shared, and what each review decides

A report is built from shared parts. The front page (`ArticleFront`) is the same for every review: only its kind line and its guideline change. Citation markers and cards, tables with their caption above, figures with their caption below, the declarations, the APA 7 reference list and the appendix with the statements on AI use are drawn by the same code in every report. The rapid brief adds one more shared part, a method box that says how the overview was made and lists its shortcuts. Its main.tex is built by `Report/PaperLatex.Brief.cs` ([page 15](15-paper-and-latex.md#the-rapid-reviews-brief)); the box's fill and hairline are the Soft and Line tokens.

| | Systematic | Multivocal | Rapid brief |
|---|---|---|---|
| Guideline | PRISMA 2020 | Garousi et al. (2019) | [Rapid review plan](../roadmap/rapid-review.md) |
| Sections | PRISMA's | Garousi's, with G-numbers | Scope, method box, findings, evidence table, gaps |
| Length | Full paper, two columns | Full paper, two columns | Two to four pages, one column |

Each review decides its section names and order, its length and its columns. Everything else, from the type to the table rules, comes from the shared style.

The systematic paper writes each heading and caption once, in `Report/ReportHeadings.cs`. main.tex, the report page, the self-check and the reporting checklists (PRISMA 2020, PRISMA-S, SWiM, RAISE and AMSTAR 2) all take the text from there. A checklist points to a part by its heading, so a heading that changes in one place changes in every pointer too. The LaTeX labels are made from the heading's words in lower case, so a change of case keeps every label and every link into the paper.

## The output page

Every review's output page is one shell, `Components/Paper/ReportShell.razor` (issue #1421). It holds a toolbar with "Back to the run" and the page's own actions, a contents list from `ReportOutline`, the report as A4 sheets, and a citation panel with the verdict bar and the Download card. A review gives it only its outline, its sections and what goes under the sheets, such as the self-check. The systematic report (`SpecMatrix.razor`, [page 6](06-web-app-and-operations.md#the-review-output-page)) and the multivocal paper (`MultivocalPaperPage.razor`) both use it, and the rapid brief will start on it.

Moving the systematic report onto the shell changed nothing for its readers: the markup is the same, only where it is written has moved. The multivocal paper changed more. Its front page now shows on screen, as the systematic one does, with the abstract and the Article info, which gives the citations checked. The paper is drawn as A4 sheets instead of one long card. Its sans header with the run line and the verdict bar is gone; the verdict bar is in the citation panel. Its downloads moved from the toolbar and the More menu into the Download card, which now also offers Print, the archive to share and the protocol. The self-check sits under the sheets, and the way back reads "Back to the run". Its data appendix is now inside the paper too (#1445): Tables A.1 to A.3 follow the references on the sheets and in main.tex, as the systematic report's appendix tables do. The separate data appendix page (`/mlr-report`) and its Markdown file stay, for the archive.

## Where the reports still differ

When the style was agreed on 9 December 2026, the code still differed from it in a few places. Each is an issue, and this table is updated as they close. main.tex already sets its text in Charter, its title and headings in navy, its flow diagram in square boxes and its count charts in navy tints (#1419, PR 1425). The systematic report's headings and captions are in sentence case, on the page and in main.tex, as the multivocal paper's already were (#1420). Only the case changed: the words, the PRISMA item numbers, the section numbers and every label and anchor are the same as before. The column heads of Table A.1, the included studies, followed: "Paper name", "Executive summary" and "Inclusion rationale" (#1449). They too live in `ReportHeadings` (`IncludedColumns`), so the page and main.tex share one list. On screen the heads are drawn in capitals, so only main.tex looks different. The model prompts keep their own wording.

| Difference | Issue |
|---|---|
| The multivocal paper's own headings, declarations and G14 section | #1411 |
