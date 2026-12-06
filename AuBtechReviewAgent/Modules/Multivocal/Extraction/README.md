# Modules/Multivocal/Extraction

The systematic map and the extraction of every source against it. The map is proposed by the model, edited by the reviewer and fixed before the extraction; every value the extraction keeps has a quote found in the kept page.

| File | What it does |
|---|---|
| `MultivocalMapper.cs` | Builds the systematic map, with `.Rules.cs` |
| `MultivocalMapFile.cs` | The shape of the map file, with every saved version |
| `MultivocalExtractor.cs` | Extracts every source against the fixed map, with `.Prompt.cs` |
| `MultivocalExtractionFile.cs` | The shape of the extraction file |
| `FormalExtractionText.cs` | What the model is given of a formal source's full text |
| `OpenNameMerger.cs`, `ToolNameRules.cs` | One countable name per thing in the open attributes |

The map and extraction files are described on [wiki page 19](../../../../docs/wiki/19-multivocal-run-folder.md).
