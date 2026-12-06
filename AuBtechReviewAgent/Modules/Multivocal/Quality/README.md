# Modules/Multivocal/Quality

The quality check of the included sources, with the checklist of the guidelines. The files that choose what the model is given of a long page are here too, since the quality check is the first step to use them; the extraction in `Extraction/` uses them as well.

| File | What it does |
|---|---|
| `GreyQualityChecklist.cs` | Table 7 of the guidelines: 20 items in eight criteria |
| `MultivocalQualityAssessor.cs` | Scores the included grey sources, with `.Fetch.cs`, `.Answers.cs` and `.Formal.cs` |
| `MultivocalQualityFile.cs` | The shape of the quality file |
| `GreyPageText.cs` | What the model is given of a long grey page: selected passages, not the first 40,000 characters |
| `PassageSelection.cs` | Cuts a long kept text into passages and chooses the most relevant ones, for the grey page and the formal full text alike |

The quality file is described on [wiki page 19](../../../../docs/wiki/19-multivocal-run-folder.md).
