# [Feature]: Checklist as data, results and scoring

## Problem

Rules, weights and priorities exist only in prose, so two runs cannot be guaranteed to score the same.

## Desired outcome

`checklist.yaml` drives the checks and the score is computed by code.

## Acceptance criteria

- [x] `checklist.yaml` holds the 36 checks, weights, repository types, closed lists and issue texts
- [x] Scoring tests cover rescaling, rounding, the SEC-1 cap and the incomplete mark
- [x] `results.json` follows a versioned schema

## Estimate as a range

0.5 to 1 person-day

## Assumptions

The checklist stays at version 1 during 0.1.0.

## Risks and dependencies

None known.

## Needs an ADR?

No
