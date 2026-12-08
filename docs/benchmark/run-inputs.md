# What to type for each benchmark run

This page gives, for each review in this folder, what to enter on the start page of TraceableAI, so that a run asks the same question as the published review. Each run's archive is then compared with the review by `tools/Benchmark/compare.py`. The same inputs are kept as data in `run-inputs.json`, which `tools/Benchmark/run_benchmarks.py` sends to the API to start the four runs, at most three at a time; change both together. Started by hand, too, keep to three at once: the site runs three reviews together, and a fourth waits for a slot before its search and again before its evidence, which counts in its length (#1331).

## Settings that are the same for every run

Choose the systematic review. Select every source: arXiv, Scopus / ScienceDirect, IEEE Xplore, OpenAlex, Semantic Scholar and Crossref (Scopus and IEEE need their keys on the server). Set records per source to the highest number allowed, which is 50. Keep "Screen every record twice" on, and leave "Let me check the screening decisions" off, so that the run is the tool's own work. Leave the arXiv categories empty.

Two limits shape what a run can find, and the comparison should be read with them in mind. A run sees at most 50 records per source, about 300 in all, while these reviews screened between 574 and 1,833 records. And none of the reviews searched exactly the sources TraceableAI does: Web of Science, ACM, Wiley and SpringerLink are not among them. So a study the run never found is not always a fault of the tool; the comparison report says, for each missed study, whether the search, the removal before screening or the screening lost it.

## Tasarsu et al. (2027): AI-based automated algorithm discovery

The review asks eight questions; a run takes at most four, so they are grouped below, with the original questions each covers in brackets.

| Field | What to type |
|---|---|
| Search query | AI-based automated algorithm discovery with reinforcement learning, large language models or evolutionary search |
| Review objective | To map how AI methods are used to discover, generate or design new algorithms and heuristics: in which problem domains, with which techniques, and how the discovered algorithms are evaluated and verified. |
| Research questions | 1. Which problem domains does AI-based algorithm discovery address, and which AI techniques does it use? (RQ1, RQ2) 2. How are these techniques realised, in model architectures, search mechanisms, prompting and feedback strategies? (RQ3, RQ4) 3. Which benchmarks, metrics and validation or verification methods are used to evaluate AI-discovered algorithms? (RQ5, RQ6, RQ7) 4. What are the main challenges and future directions? (RQ8) |
| Include studies that… | propose or apply an AI method (reinforcement learning, large language models, evolutionary computation or a hybrid) to discover, generate or synthesise new algorithms, heuristics or programs; are full papers in English; and report experimental results. |
| Exclude studies that… | only tune or select within an existing algorithm, design a model architecture or a hyperparameter configuration rather than an algorithm, only benchmark existing methods, are not primary research, or do not explain the AI component. |
| Years | 2022 to 2026 |
| Peer-reviewed only | On (the review kept journal articles only) |
| Citation chaining | On (the review snowballed backward and forward) |

## Razaq et al. (2026): LLMs and knowledge graphs for fault diagnosis

| Field | What to type |
|---|---|
| Search query | large language models and knowledge graphs for fault diagnosis in industry |
| Review objective | To find out how the integration of large language models and knowledge graphs can improve fault diagnosis in the manufacturing industry. |
| Research questions | 1. How can the integration of LLMs and KGs enhance fault diagnosis processes in the manufacturing industry? 2. What are the challenges in existing fault diagnosis, and how can they be mitigated? 3. How can data from diverse sources be integrated and managed using LLMs and KGs for fault diagnosis? 4. Which models and configurations of LLMs and KGs give the most accurate and efficient results for fault diagnosis? |
| Include studies that… | apply a knowledge graph, an ontology or a large language model to fault diagnosis, with a case study on industrial machinery, and measure or evaluate the outcome. |
| Exclude studies that… | are not about fault diagnosis of industrial equipment, or do not measure or evaluate their outcome. |
| Years | 2015 to 2025 (the review took conference papers from 2020 only; the start page has one range, so read conference papers from before 2020 in the run as outside the review's criteria) |
| Peer-reviewed only | Off (the review included conference papers) |
| Citation chaining | Off |

## El-Attar et al. (2026): AI-driven SIEM and SOAR in security operations centres

| Field | What to type |
|---|---|
| Search query | artificial intelligence in SIEM and SOAR for security operations centers |
| Review objective | To find out how AI is integrated into SIEM and SOAR platforms in security operations centres, how such systems are built and evaluated, and what holds back their adoption. |
| Research questions | 1. How are AI techniques integrated into SIEM and SOAR platforms to improve threat detection and automate security operations in SOCs? 2. What architectures, models and frameworks enable AI-enhanced SIEM–SOAR systems, and how are they evaluated in terms of detection accuracy, false positive rate and response time? 3. What technical, operational and research challenges hinder AI adoption in SOCs, and what future research directions are proposed? |
| Include studies that… | focus on SIEM, SOAR or a security operations centre with an explicit AI or machine learning component, and report measurable outcomes or a documented evaluation. |
| Exclude studies that… | are books, book chapters, grey literature or preprints without peer review, or purely conceptual or opinion pieces. |
| Years | 2015 to 2026 |
| Peer-reviewed only | On |
| Citation chaining | Off |

## Kozak and Bonev (2026): battery electric tractors (control)

| Field | What to type |
|---|---|
| Search query | economic feasibility and farmers' adoption of battery electric tractors |
| Review objective | To assess under which conditions battery electric tractors are economically competitive with diesel tractors, and what influences farmers' willingness to adopt them. |
| Research questions | 1. Under what conditions are battery electric tractors economically competitive with conventional tractors? 2. What economic and non-economic factors influence farmers' willingness to adopt battery electric tractors? |
| Include studies that… | give an empirical economic assessment of battery electric tractors in agriculture with a documented method (such as cost analysis or total cost of ownership), or study farmers' attitudes, perceptions or willingness to adopt them. |
| Exclude studies that… | are about non-agricultural uses, or have no economic or adoption analysis. |
| Years | 2018 to 2025 |
| Peer-reviewed only | Off (the review included three grey literature reports) |
| Citation chaining | Off |
