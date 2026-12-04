# ADR 0003: Interface between the CLI and a model

- **Status:** Proposed
- **Date:** 2026-12-04
- **Deciders:** repository maintainer

## Context

Some checks need judgement. The model must be replaceable, must not be able to change script results, and its output tokens cost money. Implementation is planned for 1.0.0, but the 0.1.0 result format has to leave room for it.

## Constraints

- No dependency on one vendor.
- Inside an agent tool, the model of that tool is used, without a separate API key.
- The CLI validates, scores and writes the report.
- Secrets are never sent to a model.

## Options considered

### Option A: exchange of files with a fixed schema

- **Pros:** works with any agent that can read and write files; easy to record and replay in evals.
- **Cons:** the host agent drives the steps; the CLI cannot see its token use.

### Option B: the CLI calls model APIs

- **Pros:** full control of prompts, limits and usage data.
- **Cons:** needs API keys and one adapter per provider.

### Option C: the CLI as an MCP server

- **Pros:** typed calls inside tools that support the protocol.
- **Cons:** a server to run and configure; does not help tools without support.

## Decision

We will exchange files: the CLI writes an evidence bundle for the model checks, the agent writes answers as JSON, and the CLI validates them and scores.

- An answer holds only the check ID, the result, evidence as `file:line` and, only on failure, a reason of 20 words at most.
- An answer that does not match the schema, or cites evidence that does not exist in the audited commit, gives `not verified`.
- Answers cannot set script checks.

## Rationale

Option A is the only one that needs neither keys nor provider code, and it keeps the model's role narrow and checkable.

## Consequences

### Positive

- The CLI is fully usable without a model.
- Recorded answers make scoring tests repeatable.

### Negative

- Output limits per call depend on what the host tool offers.
- Token use must be measured outside the CLI ([ADR 0005](0005-telemetry-and-token-measurement.md)).

## Risks

| Risk | Likelihood | Impact | Mitigation or early signal |
|---|---|---|---|
| Text in the audited repository steers the model | Medium | Medium: wrong model results | Treat content as data; validate evidence; seeded cases in evals |

## Principles applied

- [P6. Design for change where change is expensive](https://github.com/AlejBlasco/tech-lead-playbook/blob/master/docs/principles.md#p6-design-for-change-where-change-is-expensive): the schema is the contract; the model behind it can change.

## Revisit triggers

- Two of the supported agent tools cannot follow the file exchange reliably in evals.
- Automated audits without an agent tool are needed.
