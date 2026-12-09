# Modules/Multivocal/Plan

The planning of a multivocal or grey literature review, in the order of the guidelines of Garousi et al. (2019). The planning form in `Pages/` fills a plan, the code here checks it, and a complete plan starts a run.

| File | What it does |
|---|---|
| `MultivocalPlan.cs` | The planning answers, in the order of the guidelines |
| `MultivocalGuidelines.cs` | The fixed parts of the guidelines that the planning form asks about |
| `MultivocalPlanGuard.cs` | Looks for text in the plan that reads like instructions to the model |
| `MultivocalCriteriaCheck.cs` | Warns when the selection criteria look too broad |
| `MultivocalProtocol.cs` | Writes the protocol from the plan, in code |
| `MultivocalPlanner.cs` | Starts a run from a complete plan and keeps `multivocal-plan.json` |
| `MultivocalQuickRun.cs` | The caps of a quick development run, and the words that say a run was one |

The plan's file is described on [wiki page 19](../../../../docs/wiki/19-multivocal-run-folder.md).
