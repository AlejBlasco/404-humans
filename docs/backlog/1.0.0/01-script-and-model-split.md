# [Feature]: Decide what scripts and the model each judge

## Problem

12 checks need a model and 5 are mixed. Some of them may be decidable by a script, and each one given to the model costs tokens and can change between runs. Writing the decision was deferred to 1.0.0 ([ADR 0001](../../adr/0001-checklist-interpretation-rules.md)).

## Desired outcome

Every model check has a written definition and a reason why a script cannot decide it, and the new script parts that are worth building work without a model.

## Acceptance criteria

- [ ] A decision record covers COD-4, DOC-1, DOC-3, DEC-2, SEC-4, PERF-1 and DEP-2: script part or not, and why
- [ ] Each of the 17 checks that use a model has its definition and its reason as data or in the design
- [ ] The `kit-docs` weights are reviewed and the result is recorded
- [ ] Each new script part has a passing fixture and a seeded fault
- [ ] Criteria, weights and priorities of the checklist do not change

## Estimate as a range

1 to 2.5 person-days, likely 1.5

## Assumptions

Only a few of the seven checks get a script part.

## Risks and dependencies

A heuristic that is wrong often is worse than asking the model. First item: the evidence bundle depends on it.

## Needs an ADR?

Yes
