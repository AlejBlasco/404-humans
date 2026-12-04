# [Feature]: Checks on history and GitHub metadata

## Problem

Commit emails, commit messages, runs and releases are checked by hand.

## Desired outcome

SEC-2, GIT-1, GIT-2, GIT-3, CI-2 and DOC-5 are decided by script.

## Acceptance criteria

- [x] Emails that are not allowed are masked in every output
- [x] GitHub answers are tested with recorded fixtures
- [x] Without GitHub access the affected checks are `not verified`

## Estimate as a range

0.5 to 1 person-day

## Assumptions

`gh` is installed and authenticated.

## Risks and dependencies

GitHub data changes over time.

## Needs an ADR?

No
