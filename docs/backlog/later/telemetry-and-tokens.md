# [Feature]: Telemetry and token measurement

Not planned in a milestone ([ADR 0008](../../adr/0008-publish-before-1.0.0.md)). Token recording for evals is part of [1.0.0](../1.0.0/04-evals-and-metrics.md).

## Problem

Versions of the agent cannot be compared: nothing records what a run cost or how it behaved over time.

## Desired outcome

Each run leaves local telemetry with its results and consumption, as in [ADR 0005](../../adr/0005-telemetry-and-token-measurement.md).

## Acceptance criteria

- [ ] Attribution of `claude_code.token.usage` to one run is verified first, and the result is written down
- [ ] OpenTelemetry, stored locally; external export is optional and off by default
- [ ] Per run: identifier, versions, repository type, result per ID, duration, errors, model, tokens and cost
- [ ] Tokens per run and model: input, output, cache read, cache creation and total; `not available` when the tool does not expose them; zero with `--no-llm`
- [ ] What a model says about its own use is never recorded; estimates from evidence size are labelled and stored apart
- [ ] The report shows consumption, and money amounts are marked as indicative
- [ ] A test shows that telemetry holds no code, secrets, emails or file contents, and a sample export of the host tool is reviewed for the same
- [ ] Tokens per audit, with output tokens apart, can be compared between versions

## Estimate as a range

1.5 to 3 person-days, likely 2

## Assumptions

A local collector can receive the metrics of the host tool.

## Risks and dependencies

If attribution fails, the fallback is one audit per new session. A full run depends on the [skill](../1.0.0/03-skill-and-installers.md).

## Needs an ADR?

Not sure
