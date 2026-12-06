# Components/Layout

The frame that every page shares, and small parts that many pages use. A component here is in the namespace `AuBtechReviewAgent.Components.Layout`, which `Components/_Imports.razor` and `Modules/_Imports.razor` both bring in.

## Frames and templates

| File | What it is |
|---|---|
| `AppLayout.razor` | The frame of every app page: the fixed header, the content area and the footer |
| `LandingLayout.razor` | The frame of the home page: the header without the places, and the landing footer |
| `EmbedLayout.razor` | The frame of the review widget that other sites put in a frame: no header and no footer |
| `DocPage.razor` | The template of the trust pages (About, Model card, Privacy, Glossary, Verify) with a side list of sections |
| `GuideBody.razor` | The sections of a guide or concept page from `Web/Guides.cs` |
| `SiteHeader.razor` | The top bar, with the "Skip to content" link |
| `SiteFooter.razor` | The footer, with the links to the trust pages |

## Shared parts

| File | What it is |
|---|---|
| `SeoHead.razor` | The page title and what search engines and link previews read |
| `AiGeneratedMeta.razor` | The machine-readable marks that a report page is AI-generated (EU AI Act Art. 50(2)) |
| `TabTitleSync.cs` | Keeps the browser tab's title in step with a page that changes it while open |
| `BrandMark.razor` | The TraceableAI mark |
| `ThemeToggle.razor` | The button that switches between the light and the dark theme |
| `Term.razor` | A word with its plain-language explanation from `Web/Glossary.cs` |
| `CodeBlock.razor` | A block of code with a Copy button, for the API documentation |
| `Honeypot.razor` | A hidden field on the forms that start a review, which only bots fill in |
| `ReconnectModal.razor` | The banner shown when the live connection to the server drops, with its script `ReconnectModal.razor.js` |

The shared styles these parts use are the `ui-*` classes in `Styles/tailwind.input.css`. The design rules are in `AGENTS.md` (Conventions) and on [wiki page 6](../../../docs/wiki/06-web-app-and-operations.md).
