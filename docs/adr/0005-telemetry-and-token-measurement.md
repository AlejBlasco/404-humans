# ADR 0005: Telemetry and token measurement

- **Status:** Proposed
- **Date:** 2026-12-04
- **Deciders:** repository maintainer

## Context

We want to compare versions of the agent: results, duration, errors, tokens and cost. Telemetry of an audit tool could easily capture code or secrets. Implementation is planned for 1.0.0.

## Constraints

- OpenTelemetry, local only by default; external export optional and off.
- Never code, secrets, emails or file contents.
- What a model says about its own consumption is never used.
- The CLI cannot see the tokens of the agent that calls it.

## Options considered

### Option A: OpenTelemetry with a local default

- **Pros:** standard format; some agent tools already emit it.
- **Cons:** needs a collector to gather the host tool's metrics.

### Option B: our own log file only

- **Pros:** nothing to run.
- **Cons:** cannot join the host tool's token metrics.

### Option C: a hosted telemetry service

- **Pros:** dashboards for free.
- **Cons:** sends data outside by default.

## Decision

We will use OpenTelemetry with local storage by default.

- Per run: identifier, versions, repository type, result per ID, duration, errors, model, tokens and cost.
- Token source: in Claude Code, its metric `claude_code.token.usage` through a local collector; in other tools, what they expose, otherwise `not available`; with direct API calls, if ever added, the usage in each response; with `--no-llm`, zero.
- Estimates based on evidence size are labelled as estimates and stored apart.
- In 0.1.0, `results.json` records versions, duration and errors, and reports zero tokens. No telemetry is emitted.

## Rationale

Option A meets the constraints and is the only one that can use the host tool's own measurements.

## Consequences

### Positive

- Nothing leaves the machine unless the user turns export on.

### Negative

- Token numbers are not comparable between tools that expose different data.
- Money amounts are indicative: under a subscription they are not an invoice.

## Risks

| Risk | Likelihood | Impact | Mitigation or early signal |
|---|---|---|---|
| Host tool tokens cannot be attributed to one run (not verified yet) | Medium | Medium: unreliable token metric | Verify first; start with one audit per new session |
| The host tool's telemetry captures content | Low | High | Review its settings and a sample export before relying on it |

## Principles applied

- [P3. Trade-offs are explicit](https://github.com/AlejBlasco/tech-lead-playbook/blob/master/docs/principles.md#p3-trade-offs-are-explicit): the limits of the token numbers are stated.

## Revisit triggers

- Work on 1.0.0 starts: verify token attribution before building on it.
