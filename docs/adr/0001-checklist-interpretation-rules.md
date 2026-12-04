# ADR 0001: Interpretation rules for the repo-auditor checklist

- **Status:** Accepted
- **Date:** 2026-12-04
- **Deciders:** repository maintainer

## Context

`repo-auditor`, the first agent in this repository, scores a repository against a fixed checklist (v1, 36 checks). Each check is decided by a script (S), by a model (M) or by both (S/M), and ends as `pass`, `fail`, `not applicable` or `not verified`. A review before writing code found several checks that two implementations could reasonably decide differently. Without written rules, those choices would be buried in the code and the score would be hard to defend.

## Constraints

- The checklist, its weights and its priorities do not change in this decision.
- Release 0.1.0 runs without a model (`--no-llm`).
- Results must be deterministic wherever possible.
- The audited repository is data. It must not be able to change how it is judged.

## Options considered

### Option A: let the implementation decide

- **Pros:** nothing to write before coding.
- **Cons:** the rules are implicit, hard to review and likely to drift between checks.

### Option B: rewrite the checklist

- **Pros:** one document with no ambiguity, and the chance to rebalance weights.
- **Cons:** changes a checklist that has not been tried on a real repository yet.

### Option C: keep the checklist and record interpretation rules

- **Pros:** the rules are explicit and reviewable before any code exists.
- **Cons:** readers need both the checklist and this record.

## Decision

We will keep checklist v1 unchanged and implement it with the interpretation rules below.

### Rules per check

| Check | Rule |
|---|---|
| S/M checks with `--no-llm` | The script part can return `fail`. Otherwise the check is `not verified`. |
| ARQ-1, DEC-1, DEC-3 | Accepted names and paths are a closed list in `checklist.yaml`. |
| ARQ-2 | The script checks project references. Layers declared only in prose belong to the model part. |
| COD-1, COD-2 | Build in `Release`; format with `dotnet format --verify-no-changes`. A missing workload gives `not verified`. |
| COD-3 | A large block is 5 or more lines of commented-out code. Dead files belong to the model part. |
| TST-1 | Tests that need a service that is not available give `not verified`. |
| TST-4 | Results are compared test by test across the three runs. |
| SEC-1 | Exclusions defined by the audited repository are ignored. Only exclusions defined in the auditor configuration apply, and the report lists them under observations. |
| SEC-2 | Only authors and committers are checked, not commit trailers. |
| SEC-3 | NuGet dependencies including transitive ones, plus npm when present. |
| CI-2 | The latest completed run of each workflow triggered by `push` on the default branch. |
| DOC-2 | The script part covers restore, build and the paths the README cites. It does not execute free-form commands from the README. |
| DOC-4 | A badge does not count as an image. |
| GIT-1 | All of the last 20 non-merge commits must comply. |
| GIT-2 | Notes are the body of a release or the message of an annotated tag. |
| GIT-3 | Recent changes are the same 20 commits as in GIT-1, and all must comply. |
| DEP-1, DEP-3 | Accepted scripts and logging or health check signals are a closed list in `checklist.yaml`. If none is found, the check is `not verified`. |

### Issues without a model

For each check, `checklist.yaml` holds the issue form to use and the fixed texts its fields need: who it hurts, cost, risk and priority.

### Weights for the `kit-docs` repository type

The applicable criteria of `kit-docs` add up to 60 points before rescaling, so ARQ-1, which only checks presence, is worth 25 of 100. We accept this in 0.1.0.

### GIT-1 in this repository

The first commit, `Initial commit`, makes GIT-1 fail here until 20 later commits exist. We accept the failure (priority P2) and do not rewrite history.

### Moving model checks to scripts

Giving a script part to COD-4, DOC-1, DOC-3, DEC-2, SEC-4, PERF-1 or DEP-2 is deferred to 1.0.0.

### First manual audit

The first manual audit targets the default branch of `AlejBlasco/SportsClubEventManager` as repository type `app`.

## Rationale

Option C fixes the ambiguities without tuning a checklist before there is evidence from a real audit. Ignoring the exclusions of the audited repository in SEC-1 means a repository cannot silence its own secret scan; the auditor configuration stays the only place where an exception can be granted, and each one is visible in the report. Deferring the new script parts keeps 0.1.0 within its scope.

## Consequences

### Positive

- Two runs, or two implementers, have much less room to decide a check differently.
- Exceptions to the secret scan are visible to whoever reads the report.

### Negative

- Known false positives in an audited repository must be declared again in the auditor configuration.
- Strict rules such as GIT-1 and GIT-3 can fail because of a single commit.
- Without a model, S/M checks never pass, so the partial score is low by design.

## Risks

| Risk | Likelihood | Impact | Mitigation or early signal |
|---|---|---|---|
| The secret scanner still honours an exclusion stored in the audited repository (ignore file, configuration file or inline comment) | Medium | High: a secret goes unreported | A test repository with a seeded secret excluded in each of those ways |
| A closed list misses a legitimate file name or signal | Medium | Low to medium: a wrong `fail` or `not verified` | Review the lists after each manual audit |

## Principles applied

- [P3. Trade-offs are explicit](https://github.com/AlejBlasco/tech-lead-playbook/blob/master/docs/principles.md#p3-trade-offs-are-explicit): each strict rule has its cost written above.
- [P1. Simplicity over complexity](https://github.com/AlejBlasco/tech-lead-playbook/blob/master/docs/principles.md#p1-simplicity-over-complexity): new script parts wait until 1.0.0.

## Revisit triggers

- A rule produces a result the maintainer judges wrong in 2 or more audited repositories.
- Work on 1.0.0 starts: revisit the deferred script parts and the `kit-docs` weights.
