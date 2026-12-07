# ADR 0009: What scripts and the model each judge

- **Status:** Accepted
- **Date:** 2026-12-06
- **Deciders:** repository maintainer

## Context

Of the 36 checks of checklist v1, 12 need a model and 5 are mixed ([ADR 0001](0001-checklist-interpretation-rules.md)). Every check given to the model costs tokens and can change between runs, so a check that a script can decide should not go to the model. ADR 0001 deferred the decision for COD-4, DOC-1, DOC-3, DEC-2, SEC-4, PERF-1 and DEP-2 to 1.0.0. This record makes it, and records the review of the `kit-docs` weights that ADR 0001 also deferred.

## Constraints

- Criteria, weights and priorities of the checklist do not change.
- A script part can only return `fail` or `not verified`. A pass of a model check comes from the model ([ADR 0003](0003-model-interface.md)).
- A heuristic that is wrong often is worse than asking the model: a wrong `fail` creates a wrong issue.
- Each new script part needs a fixture that stays `not verified` and a seeded fault that fails.

## Options considered

### Option A: leave the 7 checks to the model

- **Pros:** no new code, no new false positives.
- **Cons:** the model spends tokens on faults that a script finds exactly, and finds them differently on each run.

### Option B: give a script part to every one of the 7 checks

- **Pros:** the model sees less.
- **Cons:** for most of them the only signals are weak (language detection, key names, patterns of performance), so wrong `fail` results are likely.

### Option C: give a script part only to the checks with a closed, exact signal

- **Pros:** each script part is as exact as the existing ones, and the rest stay with a written reason.
- **Cons:** the model keeps five of the seven checks, and the token cost stays.

## Decision

We will take option C: COD-4 and DEC-2 get a script part, and DOC-1, DOC-3, SEC-4, PERF-1 and DEP-2 stay with the model.

| Check | Script part | Reason for the rest |
|---|---|---|
| COD-4 | A `catch` block with nothing inside, in C# files, gives `fail`. A match after `//` or inside a string on the same line is ignored | Whether a non-empty block handles the error depends on what the code does |
| DEC-2 | A numbered decision record (`docs/adr/NNNN-*.md`) with no heading that starts with `Options considered`, `Alternatives considered`, `Alternatives`, `Opciones consideradas` or `Alternativas` gives `fail`. Without numbered records the check is `not verified`, as DEC-1 already reports their absence | A heading does not show a real comparison |
| DOC-1 | None | The language of a text cannot be detected reliably by a script, and an explanation is judgement |
| DOC-3 | None | What configuration is required follows from the code, and matching keys to prose is fragile |
| SEC-4 | None | Patterns of keys, values and log calls give too many false results. The secret scan (SEC-1) already covers committed secrets |
| PERF-1 | None | No closed list of signals for an evident performance problem |
| DEP-2 | None | Environment files are one signal among others, and the use of each setting is in the code |

`checklist.yaml` holds, in `modelParts`, a definition and a reason for each of the 17 checks that use a model. The loader rejects a checklist where a check that uses a model has none, or a script check has one.

COD-4 and DEC-2 change from kind `M` to `S/M`. The checklist then has 19 `S`, 7 `S/M` and 10 `M` checks.

### Weights of `kit-docs`

Reviewed, not changed. The applicable criteria add up to 60 points before rescaling, and ARQ-1, which only checks presence, is worth 25 of 100 ([ADR 0001](0001-checklist-interpretation-rules.md)). Changing a weight is out of scope for this item. A proposal to rebalance them is open for decision, separate from this record.

## Rationale

COD-4 and DEC-2 have an exact signal that a script finds on every run, and both can only fail on evidence that a reviewer can open. The other five have no such signal, so a script part would trade a few tokens for wrong issues. The written reason keeps that choice reviewable.

## Consequences

### Positive

- A fault that a script finds is found on every run and costs no tokens.
- Each check that stays with the model has a definition, which the evidence bundle and the evals can use.

### Negative

- DEC-2 fails a repository whose records use another heading for their options, until the closed list covers it.
- COD-4 does not see a `catch` that only holds a comment, or one whose only statement does nothing.
- Five checks keep costing tokens.

## Risks

| Risk | Likelihood | Impact | Mitigation or early signal |
|---|---|---|---|
| The closed list of headings of DEC-2 misses a legitimate heading | Medium | Low: a wrong `fail` on one record | Review the list after each audit of a real repository |
| COD-4 reports a block that is intended to be empty | Low | Low: one wrong finding | Evidence names the file and the line, so it can be dismissed |

## Principles applied

- [P1. Simplicity over complexity](https://github.com/AlejBlasco/tech-lead-playbook/blob/master/docs/principles.md#p1-simplicity-over-complexity): only two script parts, where the signal is exact.
- [P3. Trade-offs are explicit](https://github.com/AlejBlasco/tech-lead-playbook/blob/master/docs/principles.md#p3-trade-offs-are-explicit): each check that stays with the model has its reason written.

## Revisit triggers

- A script part of this record gives a wrong `fail` in 2 or more audited repositories.
- The evals of 1.0.0 show that the model decides one of the five checks without a script part with the same result in all runs, which suggests a closed signal exists.
