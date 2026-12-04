# [Feature]: Checks on repository files

## Problem

Presence and format checks are done by hand today.

## Desired outcome

ARQ-1, ARQ-2, COD-3, DEC-1, DEC-3, CI-1, CI-3, CI-4, DOC-2 paths, DOC-4, DEP-1 and DEP-3 are decided or collect evidence by script.

## Acceptance criteria

- [x] Each check reports evidence as file and line or path
- [x] Each check has a passing fixture and a seeded fault; DEP-1 and DEP-3 have a fixture with and without signals
- [x] Mixed checks only return `fail` or `not verified`

## Estimate as a range

1 to 1.5 person-days

## Assumptions

The closed lists in the design are enough for the first repositories.

## Risks and dependencies

Detecting commented-out code can raise false positives.

## Needs an ADR?

No
