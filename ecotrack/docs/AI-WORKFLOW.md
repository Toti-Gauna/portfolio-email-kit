# Working with AI coding agents

This project was built with **Claude Code** (an AI coding agent) with a person in charge. The rules below are how agent output becomes trusted code. They are also the rules for the AI feature inside the product.

## 1. Building with an agent

1. **A human owns the design.** Stack, tenancy model, roles and the "AI never has the last word" rule were decided first and written down in `CLAUDE.md`, so the agent works inside them.
2. **Small, reviewable steps.** One feature at a time: domain → API → tests → UI.
3. **Tests are the contract.** A change is not accepted until `dotnet test` and `ng test` pass. Behaviour that must never break (tenant isolation, authorization per role, import rules, report validation) has its own tests.
4. **Read the diff.** Agent code is reviewed like a teammate's pull request: correctness, security, naming, unneeded abstractions.
5. **Run the real thing.** Besides tests, the app is run end to end in a browser (sign in, create, submit, approve, generate a report) and bugs found that way are fixed.
6. **No secrets in prompts or commits.** Keys live in environment variables.
7. **Say what was not verified.** The README lists what was not tested (Entra, SQL Server, Azure).

Real examples of agent mistakes caught by this process while building: a test that read audit rows through a tenant-filtered context and found none; a type error from a loosely typed helper; a login page using a polling hack instead of a signal effect.

## 2. AI inside the product (report drafting)

Risks: invented numbers, invented sources, instructions hidden in data, and reports that look authoritative.

| Risk | Control |
|---|---|
| Hallucinated facts | Each finding must list the manifest numbers it relies on. `ReportValidator` drops any finding that cites a manifest not in the supplied set. If the model's whole answer is invalid, the system falls back to the rule-based writer. |
| Too little data | Under `Reports:MinRecords` manifests no report is written; the screen says why. |
| Prompt injection | Manifest data is wrapped in `<data>` tags and the instructions say it is data, not commands. Even if the model is fooled, the validator only accepts findings that cite real records. |
| Over-trust | Reports start as **Draft**. Only an Admin can approve. The UI shows who wrote it (`template` or the model name). |
| Cost and abuse | Report generation is rate limited and the number of records sent is capped. |
| Privacy | Only the tenant's own records are sent. Nothing is sent when no API key is configured. |

Swapping the writer is one interface (`IReportAssistant`), so the same guardrails apply to any model.

## 3. Evaluating it

The tests include a deliberately hallucinating assistant to prove the fallback works. To evaluate a live model, generate reports over the demo data and check, per finding: is every cited number real, does the text match those records, and was anything important left out. Record the results with the date and model name before relying on it.
