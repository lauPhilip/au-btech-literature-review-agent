# Benchmark: published reviews to compare TraceableAI against

This folder holds the first set for issue #1018. Each file describes one peer-reviewed systematic review: its questions, its eligibility criteria, its search, its PRISMA flow counts and the list of studies it included. A run of TraceableAI on the same questions, criteria and years can then be compared with the published review. The first measure is recall: how many of the review's included studies the run also includes, and for each one it missed, whether the search never found it or the screening left it out.

The data is facts and bibliographic entries only. All four reviews are open access under CC BY 4.0, so their research questions are given in their authors' words and their reference entries as printed, with the review named in each file. No other text from the reviews is kept here.

## The set

| File | Review | Field | Included | Sources searched |
|---|---|---|---|---|
| `tasarsu-2027-algorithm-discovery.json` | Tasarsu, Tokmak & Catal (2027), *Applied Soft Computing* 206, 116823 | AI, algorithm design | 33 | Six databases and snowballing |
| `razaq-2026-llm-knowledge-graph-fault-diagnosis.json` | Razaq, Chen, Machado & Moreira (2026), *Applied Soft Computing* 194, 114908 | LLMs, industrial AI | 37 | Scopus, Web of Science |
| `elattar-2026-siem-soar.json` | El-Attar, Attar & El-Hajj (2026), *Array* 32, 101367 | AI in security operations | 50 | Five databases |
| `kozak-2026-battery-electric-tractors.json` | Kozak & Bonev (2026), *Applied Energy* 415, 127913 | Agricultural economics (control) | 16 | Scopus, Web of Science, Google Scholar |

The first three are close to the topics TraceableAI is run on. The fourth is a control from outside computing, small, with three grey literature sources among its studies. All four were published in 2026 or later, so the model is less likely to have read them, though this cannot be ruled out for a review whose studies are older.

What to type on the start page for each review is in [run-inputs.md](run-inputs.md).

## How the set was chosen

Lau exported 41 systematic reviews from ScienceDirect on 5 December 2026. Eight were shortlisted (see the comment on #1018): published in 2026 or later, with about 15 to 60 included studies, a stated method and a topic near the tool's use. Seven of the eight were in the download. Each was then read for a complete list of its included studies, because without that list there is nothing to measure recall against.

Three of the seven had no complete list in the article and were left out. Mahfouz et al. (2026, *Array* 32, 101182) analyses 59 studies but has only 56 references, so not all of its studies can be named, and its data is available only on request. Nasir et al. (2026, *Int. J. Critical Infrastructure Protection* 54, 100874) analyses 34 studies among 38 references and does not say which 34. Teixeira et al. (2026, *Results in Engineering* 29, 108919) lists its 26 studies in supplementary material that was not part of the download; it can be added once that file is at hand. The eighth, González-Infante et al. (2026, *JMIR* 28, doi:10.2196/79187), is not on ScienceDirect's download.

## How each list was read

Each file's `notes` field says where its list came from. For Tasarsu et al. it is the review's table of 33 primary studies, checked title by title against the reference entries. For El-Attar et al. it is the quality table of all 50 included studies. For Razaq et al. there is no single table: the 37 are the 36 studies of the venue table in its appendix together with one more that its industry table cites as a selected study. For Kozak and Bonev it is the nine studies of the economic table and the seven of the survey table. In every file the number of studies equals the number the review reports.

The reference entries were taken from the PDF text, so a few may keep a line-break artefact. DOIs are not stored as a separate field, because the PDF text breaks them across lines and a wrong DOI is worse than none; where an entry prints a DOI it is inside `reference`. The comparison script (the next step of #1018) should match a run's studies by normalised title, and look DOIs up from the title where it needs them.

## Adding a review

A review fits the set when it states its questions, criteria, sources and years, reports its PRISMA counts, and names every included study in the article. Add one JSON file in the same shape, with one study per line so the file stays under 300 lines, and add a row to the table above.
