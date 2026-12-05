# ADR 0008: Publish the repository before 1.0.0

- **Status:** Accepted
- **Date:** 2026-12-05
- **Deciders:** repository maintainer

## Context

The draft of milestone 1.0.0 held eight items, estimated at 11 to 23.5 person-days, with publication last, after the evals and the self-audit. Until then nobody else can read or use the agent.

## Constraints

- One person.
- Publishing cannot be fully undone.
- Tokens of model runs must be comparable between versions even before telemetry exists.

## Options considered

### Option A: one milestone, publication last

- **Pros:** the repository is published with evals and a passed self-audit.
- **Cons:** publication waits for all the other work.

### Option B: publish in 0.2.0, then a smaller 1.0.0

- **Pros:** the repository is public early; 1.0.0 is smaller.
- **Cons:** it is published without evals or a passed self-audit; isolation and telemetry have no date.

## Decision

We will split the draft:

- **0.2.0:** publish the repository, with a license, a description and topics, a README with a sample report and a review of the history.
- **1.0.0:** script and model split, model checks, skill and install scripts, evals and metrics, and the self-audit.
- **Later, without a milestone:** isolated execution and telemetry.

The evals record the tokens of each model run although there is no telemetry.

Passing the evals and the self-audit are no longer conditions for publication. All the other publication conditions stay mandatory.

## Rationale

Publication needs none of the model work. The token rules of [ADR 0005](0005-telemetry-and-token-measurement.md) can be applied to eval runs by hand: use what the tool exposes, otherwise `not available`, and never what the model says about itself.

## Consequences

### Positive

- 1.0.0 goes from 11 to 23.5 person-days to 7 to 15, and 0.2.0 takes 0.5 to 1.5.

### Negative

- The public repository starts with a partial score and no evidence of reliability.
- In 1.0.0, code that is not trusted cannot be audited in full.
- Tokens are noted by hand, and runs outside the evals leave no record of them.
- This changes the timing set in [ADR 0002](0002-cli-stack-and-architecture.md) (isolation) and [ADR 0005](0005-telemetry-and-token-measurement.md) (telemetry). Their other decisions stand.

## Risks

| Risk | Likelihood | Impact | Mitigation or early signal |
|---|---|---|---|
| Others run `--allow-code-execution` on code they do not trust | Medium | High: arbitrary code runs | Off by default; warning and limitation in the README |
| Tokens cannot be attributed to one eval run | Medium | Medium: unreliable token metric | Verify first; one audit per new session |

## Principles applied

- [P3. Trade-offs are explicit](https://github.com/AlejBlasco/tech-lead-playbook/blob/master/docs/principles.md#p3-trade-offs-are-explicit): what is published without, and what is deferred, is written down.

## Revisit triggers

- Someone other than the maintainer needs to audit code they do not trust: plan isolated execution.
- Versions have to be compared on runs outside the evals: plan telemetry.
