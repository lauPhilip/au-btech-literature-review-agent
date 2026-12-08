<p align="center"> <img width="192" height="192" alt="favicon" src="https://github.com/user-attachments/assets/99e247aa-e0c3-4a03-8dd4-defab1c0ed17" /></p>

# TraceableAI

**Literature reviews written by AI, where every citation can be checked.**


Ask a language model to review the literature and you get fluent text with citations that are often wrong, mismatched or invented. TraceableAI runs a full PRISMA 2020 systematic review instead, and for every cited sentence it shows you the passage in the paper that supports it, or tells you plainly that it could not find one.

Built at the Department of Business Development and Technology (BTECH), Aarhus University, and presented at OSSYM 2026, the 8th International Open Search Symposium.

[![DOI](https://zenodo.org/badge/DOI/10.5281/zenodo.24379094.svg)](https://doi.org/10.5281/zenodo.24379094)
[![CI/CD](https://github.com/lauPhilip/au-btech-literature-review-agent/actions/workflows/ci.yml/badge.svg)](https://github.com/lauPhilip/au-btech-literature-review-agent/actions/workflows/ci.yml)
[![OpenSSF Scorecard](https://api.scorecard.dev/projects/github.com/lauPhilip/au-btech-literature-review-agent/badge)](https://scorecard.dev/viewer/?uri=github.com/lauPhilip/au-btech-literature-review-agent)
[![OpenSSF Best Practices](https://www.bestpractices.dev/projects/17395/badge)](https://www.bestpractices.dev/projects/17395)
[![.NET](https://img.shields.io/badge/.NET-10.0-blue.svg)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
[![Reporting](https://img.shields.io/badge/Reporting-PRISMA%202020-green.svg)](https://prisma-statement.org/)
[![License](https://img.shields.io/badge/License-Apache%202.0-yellowgreen.svg)](LICENSE)
[![OSSYM](https://img.shields.io/badge/OSSYM-2026-003B5C.svg)](https://opensearchfoundation.org/)

## What it does

You type a research question and the rules for which studies count. TraceableAI writes the review protocol before it searches anything. It then searches open scholarly databases, and Scopus and IEEE Xplore when keys for them are set. Two prompts screen every record independently, and when they disagree a third reading decides and the record is flagged for you, as a third reviewer would in human dual screening. TraceableAI then reads the open-access full texts, extracts and appraises each study, groups the findings into themes, and writes a PRISMA 2020 report. Last, it checks its own citations, and checks that every reference is real against Crossref and OpenAlex.

```mermaid
flowchart LR
    Q[Your question<br/>and criteria] --> P[Protocol]
    P --> S[Search<br/>arXiv, OpenAlex,<br/>Semantic Scholar, ...]
    S --> SC[Screening<br/>twice, independently,<br/>a third reading on disagreement]
    SC --> E[Full text, extraction<br/>and quality appraisal]
    E --> T[Thematic synthesis<br/>one section per theme]
    T --> A[Artifact<br/>diagram, table or list]
    A --> C[Citation check<br/>and repair]
    C --> R[PRISMA report<br/>+ verifiable archive]
```

In the report, every citation number can be clicked. It shows what the check found (supported, partly supported or not supported), the quote from the paper, and where in the paper it is. A sentence that claims more than its paper is rewritten to fit the quote and checked again. A citation the paper does not back at all is removed. Every change is on file, and what is still only partly supported stays orange, so you know where to look. You can also ask for an artifact built from the findings, such as a concept map, a flowchart, a comparison table or a list of recommendations; its citations are checked like the text.

TraceableAI has one module for each kind of review. The systematic review, which follows PRISMA 2020, is the one on the live site. A multivocal review, which also reads grey literature such as reports and blog posts (Garousi et al., 2019), is being built and stays hidden on the site until it is ready. Rapid and living reviews are planned. The [review modules roadmap](docs/roadmap/review-modules.md) sets out how the modules share their steps.

TraceableAI is a co-pilot for a human reviewer, not a replacement. Its checks make errors findable, not impossible. **[Start here](docs/wiki/00-start-here.md)** explains, for every kind of reader, what a run produces, what you can trust in a paper it wrote, and what you should still check. The setup page is precise about [what the checks do and do not catch](docs/wiki/08-setup-and-configuration.md#what-the-checks-do-and-do-not-catch).

## See it in action

Each clip is six seconds long, recorded from the app's own sample pages by the [Demo GIFs workflow](.github/workflows/demo-gifs.yml).

| | |
|---|---|
| ![The landing page example: three citations are checked one by one and marked supported, partly supported and not supported.](docs/img/demo/citation-check.gif)<br>**Citations checked** | ![New review: a question is typed in, then the worked example fills the form, with the criteria beside it.](docs/img/demo/new-review.gif)<br>**Starting a review** |
| ![A running review: its seven steps with the one in progress, and then the finished run with its results.](docs/img/demo/running.gif)<br>**A review running** | ![The report: a citation is opened to show its verdict and the quote from the paper, then the next flagged citation.](docs/img/demo/report.gif)<br>**The report** |
| ![Metrics: one bar of citation verdicts per review, then the tables of shares and counts per run.](docs/img/demo/metrics.gif)<br>**Metrics** | ![The glossary is searched for "kappa", and then the site switches to its dark theme.](docs/img/demo/glossary-and-dark.gif)<br>**Glossary and dark theme** |

## How it compares

![TraceableAI and other literature-review tools placed by autonomy (how much of the review the tool does by itself) and traceability (audit trail, citations checked against the paper, PRISMA flow). TraceableAI is alone in the high-autonomy, high-traceability corner.](docs/img/tools-2x2.svg)

Tools that keep a careful record, such as ASReview and Rayyan, leave the screening to you. Deep-research assistants do the work for you, but give an answer you cannot easily check. TraceableAI aims to do the work and keep the receipts.

*The positions are the authors' qualitative assessment of each tool's documented features as of October 2026, not a measured benchmark. Tools change quickly; corrections are welcome as an issue.*

## Try it

The quickest way is the live site, [au-btech-literature-review-agent.dk](https://au-btech-literature-review-agent.dk). Press **Start a review**, write your question, set the criteria (or press **Try an example**), and press **Start review**. A review of a few dozen papers takes a few minutes. [Start here](docs/wiki/00-start-here.md#running-a-review-on-the-site) walks through the steps.

To run it on your own machine, you need the [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) and a [Mistral](https://mistral.ai/) API key, or a local model through Ollama.

```
git clone https://github.com/lauPhilip/au-btech-literature-review-agent.git
cd au-btech-literature-review-agent/AuBtechReviewAgent
dotnet user-secrets set "MISTRAL_API_KEY" "your-key-here"
dotnet user-secrets set "OpenSources:ContactEmail" "you@example.org"
dotnet watch
```

Open the address shown in the terminal. Keys go into .NET user secrets, so they never end up in git. Every release also publishes a ready-made Docker image, `ghcr.io/lauphilip/traceableai`, so you can run the tool without building it. A local model, Docker and every setting are described in [Setup and configuration](docs/wiki/08-setup-and-configuration.md). To build and test while you change the code:

```bash
dotnet build
dotnet test                                   # all tests are offline and use a scripted fake model
tools/test-scope.sh --run                     # only the tests your branch's changes can affect
```

The [tools folder](tools/README.md) holds what sits around the app: the checks CI runs, a screening evaluation against human decisions, and the benchmark scripts that compare a run with a published systematic review. Maintainers can start the benchmark runs through the API with the developer token, which lets a run use the server's own keys. The token is never sent in a URL or kept in the repository, and a Claude cloud session can use it without seeing it. [The API page](docs/wiki/09-api-and-mcp.md#starting-a-review-and-following-it) explains how.

## Learn more

The [wiki](docs/wiki/README.md), also on the site at [/docs](https://au-btech-literature-review-agent.dk/docs), explains how everything works, with diagrams.

| If you want to know about | Read |
|---|---|
| The steps of a review | [The review pipeline](docs/wiki/02-review-pipeline.md) |
| How studies are found and chosen | [Search and screening](docs/wiki/03-search-and-screening.md) |
| How the findings are grouped into themes | [Thematic synthesis](docs/wiki/12-thematic-synthesis.md) |
| How the report is written and its citations checked | [Evidence and report](docs/wiki/04-evidence-and-report.md) and [Citation checks](docs/wiki/16-citation-checks.md) |
| The paper a run writes, and its LaTeX source | [The paper and LaTeX](docs/wiki/15-paper-and-latex.md) |
| What is saved and downloadable | [The ledger and the archive](docs/wiki/05-ledger-and-archive.md) |
| Using the site | [The web app](docs/wiki/06-web-app-and-operations.md) |
| Running the site | [Operations and deployment](docs/wiki/17-operations-and-deployment.md) and [Limits and abuse](docs/wiki/10-limits-and-abuse.md) |
| The EU AI Act, personal data and accessibility | [Compliance](docs/wiki/11-compliance.md) |
| The multivocal review being built | [Its run folder](docs/wiki/19-multivocal-run-folder.md) and [its screening](docs/wiki/20-multivocal-screening.md) |
| Changing the code safely | [Extending and testing](docs/wiki/07-extending-and-testing.md) |
| Using it from another tool | [The API and the MCP server](docs/wiki/09-api-and-mcp.md) |

Other tools can start a review and read its report through the API or the MCP server, with their own Mistral key. The OpenAPI description is served at `/openapi/v1.json` wherever the API is switched on, and the site's page at `/docs/api` shows how to use both, step by step.

## Citing TraceableAI

If you use TraceableAI in your research, please cite the OSSYM 2026 paper and the software version you used. GitHub's "Cite this repository" button gives both (from [`CITATION.cff`](CITATION.cff)).

```bibtex
@inproceedings{lau2026traceableai,
  author    = {Lau, Philip S. P. {\O}. O. and Nidhi},
  title     = {{TraceableAI}: An Open-Source Agentic Framework for {PRISMA}-Compliant Literature Synthesis},
  booktitle = {Proceedings of the 8th International Open Search Symposium (OSSYM 2026)},
  year      = {2026}
}
```

## Contributing

Contributions are welcome: bug reports, ideas, documentation or code. See [CONTRIBUTING.md](CONTRIBUTING.md) and the [Code of Conduct](CODE_OF_CONDUCT.md). If you are not sure where to start, open an issue and ask.

## License

Apache License 2.0; see [LICENSE](LICENSE) and [NOTICE](NOTICE). The SCImago journal ranking data in `AuBtechReviewAgent/ScimagoData` is not covered by it: SCImago allows non-commercial use when the source is cited.
