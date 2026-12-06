# 13. Accessibility

Everyone who uses TraceableAI should be able to plan a review, follow it and read the paper, whether they use a mouse, a keyboard only, a screen reader or a phone. The web app aims at WCAG 2.2 level AA. This page says what that means in the code, how CI checks it on every change, and how long text is set so that it is comfortable to read. The checks you run by hand are on the [testing page](07-extending-and-testing.md#checking-accessibility-locally). The accessibility statement for visitors is on the [compliance page](11-compliance.md#accessibility).

## What the app does

The table lists each thing the app does for accessibility, and where to find it in the code.

| What | Where |
|---|---|
| A "Skip to content" link is the first thing on every page. It jumps to an element with `id="main"`, which every page has | `SiteHeader.razor`, and the `data-skip-to` handler in `wwwroot/js/review-output.js` (a plain `#main` link would go to the home page because of `<base href="/">`) |
| Everything that can take focus shows a visible focus ring | `:focus-visible` in `Styles/tailwind.input.css` |
| Every form field has a label. Its help line is linked with `aria-describedby`. Required fields say so. A field the input check rejects gets `aria-invalid` and receives focus | `FieldHelp.razor` (`Invalid`), `FocusFirstInvalidField` in `Home.razor` |
| "Start review" is never silently disabled. The reason is shown above it. Pressing the button, or the reason, goes to the field that needs attention, opening the criteria panel first when the field is there | `StartBlocker`, `BlockerTarget`, `GoToProblem` in `Home.razor` |
| Screen readers hear when a step changes and when a run ends, not every percent | The `role="status"` element and `Announcement()` in `Home.razor` |
| The API key window is a real modal dialog. Escape closes it, Tab stays inside it, and focus returns to the button that opened it | `HomeKeyDialog.razor`, `Home.Keys.cs`, `trapFocus` and `releaseFocus` in `review-output.js` |
| Opening a citation on Review Output moves focus to its verdict. Escape or Close returns to the citation number, which says its verdict in words | `SpecMatrix.razor`, `Components/Paper/CitedProse.razor` |
| Terms have plain-language explanations on hover and on keyboard focus, closed with Escape. One list feeds them and the `/glossary` page | `Glossary.cs`, `Components/Layout/Term.razor` |
| Text contrast is at least 4.5:1 (no `text-gray-400` for text). Links inside text are underlined. Click targets are at least 24 × 24 px. Verdicts are never shown by colour alone | The components and the `ui-*` classes |
| Animations stop when the system asks for reduced motion | `Styles/tailwind.input.css` |

## How CI checks it

The CI job **Accessibility** starts the app and runs axe-core on the public pages (`tools/a11y/axe-check.mjs`). A serious or critical problem fails the build. The pages named in `A11Y_DARK_PAGES` are checked a second time in the dark theme. The review widget at `/embed/review` ([page 9](09-api-and-mcp.md#the-review-widget-for-other-sites)) is one of the checked pages.

Four pages are checked at once (`A11Y_WORKERS`), each in its own browser context. The log still lists the pages in their usual order, whatever order they finish in. So the pages, the rules and the failures reported are the same as if they were checked one by one. On CI the axe-core step takes about 44 seconds.

**Motion.** Every page is opened asking for less motion (`prefers-reduced-motion: reduce`), and checked only once its moving parts are at rest. axe reads colours as they are drawn, so text caught half-way through a fade could fail colour contrast at random. With less motion asked for, the landing page's citation example (`CitationLoop`) stops on its first verdict, fully drawn. Any animation or transition that still runs to an end is run to it. One that repeats for ever is paused where it is. So axe and the screenshots see the same frame, and no page or rule is left out. The example's other states (a citation being checked, Partly supported, Not supported) are not seen by axe this way. `CitationLoopContrastTests` checks each of them at its final colours in both themes, from the tokens in `Styles/tailwind.input.css`.

**Screenshots.** The job photographs every checked page at three sizes and uploads the pictures as the workflow artifact `a11y-screenshots`. So a pull request that changes markup can be looked at without running the app. A page that scrolls is also photographed whole at 1440 px, as `<page>-<theme>-1440-full.png`. For that picture the app frame is released, as print mode releases it, by the class `ui-frame`. So the Metrics tables, the report's later sections and the lower parts of the trust pages can be reviewed too.

| Screenshot | Size |
|---|---|
| Phone | 390 × 844 px |
| Laptop | 1440 × 900 px |
| Desktop | 1920 × 1080 px |
| Whole page, for a page that scrolls | 1440 px wide |

**Layout.** The same job checks the layout of every page it opens (`checkLayout` in `axe-check.mjs`). At 320, 768 and 1280 px wide, neither the window nor the content area may scroll sideways. The window may not be taller than the screen, so the header and footer cannot move. Where the content area has room to scroll, the skip link followed by Page Down must scroll it, so a keyboard user can reach all of it. A page may still be laying out after a change of width. So the check looks every 250 ms for up to 2.5 s, and reports only a fault that is still there at the end.

**The widget's frame.** `tools/a11y/embed-check.mjs` runs beside the other checks. It frames the sample page `samples/embed/index.html` from a listed and an unlisted local port, and checks that Chromium shows the form to the first and refuses the second.

Automated checks find only part of the problems. Keyboard and screen-reader checks by hand are still needed after larger changes to the UI.

## Reading comfort

Long text is set for reading. The rule has four numbers.

| Rule | Value |
|---|---|
| Body text | At least 16 px |
| Line height | 1.6 times the font size |
| Letters on a line | About 66, and within 50 to 75 where the screen is wide enough |
| Space between two paragraphs | 1.5 lines |

One shared class holds all four: `ui-read` in `Styles/tailwind.input.css`. It sets 16 px at 1.6. It gives each paragraph, list item and quote a measure of `--read-measure` (58ch by default). It puts 2.4em between two paragraphs on screen. The `ch` unit is the width of a 0, which is wider than the average letter, so 58ch gives about 66 letters in Inter. The report's serif has a narrower 0 for its letters, so `.journal` sets 62ch in `wwwroot/css/report-paper.css`.

The class is on the pages people read from start to end. These are the trust pages, guides and comparisons (`DocPage.razor`), the developer wiki (`Wiki.razor`), the report on Review Output and in the gallery (`SpecMatrix.razor`), and the multivocal report and paper pages. Tables, figures, cards, the citation panel and the report's front page keep their own sizes, spacing and full width. So do the dashboard, the forms, the PRISMA funnel and the Metrics tables, where the text is dense on purpose.

Measured at 1440 px, the median line holds 65 letters on the guides and 66 on the report, and the report's longest line holds 82. On a 390 px phone a line holds about 40 letters, as the screen allows.

On paper (`wwwroot/css/journal-print.css`) the body is 11 pt at 1.5, with headings at 12 and 11 pt. Tables, captions and references stay at 8.5 pt. The printed column keeps the full A4 width, as a one-column journal does, so a printed line holds more letters than one on screen.
