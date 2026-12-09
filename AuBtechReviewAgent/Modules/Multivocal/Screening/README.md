# Modules/Multivocal/Screening

The screening of the found sources against the plan's criteria. The screening steps and the answer format are shared with the systematic review's screening in `Screening/`, so both pools are screened with the same care.

| File | What it does |
|---|---|
| `MultivocalScreener.cs` | Screens the sources with the plan's criteria, with `.Source.cs` and `.Seeds.cs` |
| `MultivocalSecondScreening.Counts.cs` | Counts the second screenings and computes kappa; which sources are screened twice is `Screening/TargetedSecondScreening.cs` |
| `MultivocalPilotCheck.cs` | Warns when the first sources of a pool are included too often |
| `MultivocalScreeningFile.cs` | The shape of the screening file |
| `MultivocalScreeningText.cs` | What the method, the paper and the run view say about the screening, in code |

The screening is described on [wiki page 20](../../../../docs/wiki/20-multivocal-screening.md).
