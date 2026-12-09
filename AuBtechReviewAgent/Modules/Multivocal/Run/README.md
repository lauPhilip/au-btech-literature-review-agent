# Modules/Multivocal/Run

The run of a planned review on the server. `MultivocalRunner.cs` takes the run from step to step; each step reads the files of the steps before it and writes its own file to the run folder.

| File | What it does |
|---|---|
| `MultivocalRunner.cs` | Runs the steps one after another, with `.Queue.cs`, `.Cancel.cs`, `.Key.cs`, `.References.cs` and `.Replay.cs` (answers from `replay-answers.json.gz`) |
| `MultivocalProgress.cs` | The steps as the progress panel shows them |
| `MultivocalLiveActivity.cs` | The live line of a running review |
| `MultivocalRunLog.cs` | The call log and the metrics |

The run folder is described on [wiki page 19](../../../../docs/wiki/19-multivocal-run-folder.md).
