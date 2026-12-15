# ADR 0012: Local telemetry and how tokens reach it

- **Status:** Proposed
- **Date:** 2026-12-15
- **Deciders:** repository maintainer

## Context

[ADR 0005](0005-telemetry-and-token-measurement.md) decides to use OpenTelemetry with local storage and to take tokens from what the host tool exposes. It left two things open: whether the tokens of the host tool can be tied to one audit, and how a command-line tool that cannot see those tokens records them. Issue [#17](https://github.com/AlejBlasco/404-humans/issues/17) asks to close both.

Today `results.json` has the fields `tokens` and `model`, always zero or empty for tokens, and the report says that the tool does not measure them. The evals already read a `usage.json` per run, with a source and an attribution, and refuse what the model says about itself. Nothing is emitted for the run itself.

### Attribution, verified

Claude Code 2.1.347 was started with the metrics exporter on the console, and one short session was run.

- The metric `claude_code.token.usage` has one data point per kind of token. The attribute `type` is `input`, `output`, `cacheRead` or `cacheCreation`, and the attribute `model` names the model.
- **Every data point has `session.id`.** One audit in a new session is therefore attributed exactly. Sessions that share a collector are told apart by that attribute.
- The cost is a separate metric, `claude_code.cost.usage`, with the same `session.id`.
- `claude -p --output-format json` reports the same figures in its answer, with `session_id`, `usage` and `total_cost_usd`. It is the simplest source for a run started by a script, and the one the evals use.
- **The default attributes include personal data:** `user.email`, `user.id`, `user.account_uuid`, `user.account_id`, `organization.id` and `terminal.type`. A raw export of the host tool must never be stored as it is.
- Codex reports tokens in the event `turn.completed` of `codex exec --json`, with no session attribute in the figures.

## Constraints

- Local only by default. No network is used by the tool for telemetry.
- Never code, secrets, emails or file contents. This includes the personal attributes above.
- What a model says about its own consumption is never used.
- The CLI cannot see the tokens of the agent that calls it, and the tokens of the last steps are only known when the agent has finished.
- `results.json` is validated by a schema that stays at version 1. New fields must be optional.
- The package stays small. A new dependency needs a reason.

## Options considered

### Option A: the OpenTelemetry SDK inside the CLI, with an exporter

- **Pros:** standard objects, an exporter to a collector for free.
- **Cons:** a large dependency tree in a tool that has none for this. It makes network export one setting away, against the rule that nothing leaves the machine by default.

### Option B: a file in OTLP JSON that the CLI writes, and a separate command that adds the tokens

- **Pros:** no dependency. Nothing can be exported by the tool, so the default is safe by construction. The user who wants a collector reads the file with it. The tokens come in a step that knows them, after the agent has finished.
- **Cons:** two steps for a complete record. The format is written by hand and has to be tested against the OTLP JSON shape.

### Option C: the tokens in the run itself

- **Pros:** one step.
- **Cons:** the tool cannot see them when it writes the report, and the model would have to tell them: that is what ADR 0005 forbids.

### Option D: do nothing

- **Pros:** no work.
- **Cons:** versions cannot be compared, which is the problem of the issue.

## Decision

We will write the telemetry of each run as a local file in OTLP JSON, and add tokens afterwards with a separate command that reads the host tool's own measurement through an allow-list (Option B).

**The run.** After every audit the tool writes `telemetry.otlp.json` in the output folder, from data it already has:

| Metric | Attributes | Value |
|---|---|---|
| `repo_auditor.run.duration` | none | seconds |
| `repo_auditor.run.errors` | none | number of errors |
| `repo_auditor.run.score` | none | score of the run |
| `repo_auditor.check.result` | `check.id`, `check.result` | 1 for each check, so that the result per ID can be compared |

Resource attributes: `run.id`, `repo_auditor.version`, `checklist.version`, `repository.type`, `run.mode`, `model` when there is one, `code.execution` (`none`, `container` or `host`) and the operating system. The run id is also added to `results.json` as an optional field, so that both files can be joined. No repository name, path, URL or commit is written: the type and the checklist version are enough to compare versions.

**The tokens.** A new command, `repo-auditor usage <output folder> --source <file>`, adds them to a run that already exists. It accepts:

- the `usage.json` that the evals already use, which needs a source that is not the model's report and an attribution;
- the output of `claude -p --output-format json`;
- an OTLP metrics export of Claude Code, filtered by `--session <id>`.

It keeps only an allow-list: `type`, `model`, `session.id` for the filter, the value, and the cost. Every other attribute is dropped when it is read, never stored and never printed. It writes the metrics `repo_auditor.tokens` (attributes `token.type` and `model`) and `repo_auditor.cost` (marked as indicative) into `telemetry.otlp.json`, and sets `tokens` in `results.json` and the consumption of the report. It changes nothing else of the results.

**Rules:**

- With `--no-llm`, tokens are zero. When the host tool does not expose them, they are `not available`, not zero.
- An estimate from the size of the evidence is stored apart (`repo_auditor.tokens.estimated`) and never added to measured tokens.
- Money amounts say that they are indicative: under a subscription they are not an invoice.
- Export to a collector is not a feature of the tool. A user who wants it points their own collector at the file.

## Rationale

It meets every constraint of ADR 0005 and the new ones: the tool never reads the host's personal attributes, never stores them and has no way to send data out. The attribution is exact for one audit per session, as verified. Splitting the command accepts one more step in exchange for not asking the model what it consumed.

## Consequences

### Positive

- Versions can be compared by tokens per audit, with the output tokens apart.
- The telemetry file holds nothing that identifies a person, a repository or a file, and a test can prove it.

### Negative

- The complete record needs the second command. The skill has to call it after the audit, or the user does.
- Tokens are not comparable between tools that expose different data, and the report says so.
- The OTLP JSON writer is ours. It is small, and a test checks its shape.

## Risks

| Risk | Likelihood | Impact | Mitigation or early signal |
|---|---|---|---|
| A new attribute of the host tool carries personal data | Medium | High | The allow-list keeps only named attributes, so a new one is dropped by default. A test feeds an export with personal attributes and checks that none reaches a file or the output |
| Two audits share one session, so tokens are attributed to both | Medium | Medium: unreliable metric | The attribution is a required field. The skill starts one audit per session. A session that holds more than one run is refused |
| The format of the host tool changes | Medium | Low | The command reports what it could not read and writes nothing for tokens |
| Codex tokens cannot be tied to a session | Medium | Low | Its source says `one-audit-per-session` and the user is told that the figure is not comparable with Claude Code |
| Cost is read as an invoice | Medium | Low | It is marked indicative in the file and in the report |

## Principles applied

- [P3. Trade-offs are explicit](https://github.com/AlejBlasco/tech-lead-playbook/blob/master/docs/principles.md#p3-trade-offs-are-explicit): the limits of the token numbers are stated.

## Revisit triggers

- A host tool exposes tokens inside the process that the CLI can read: the second command is not needed.
- A user needs export to a collector without a file: reconsider Option A.
- The OTLP JSON shape changes in a way the tests catch.
