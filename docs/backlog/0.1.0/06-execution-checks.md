# [Feature]: Checks that execute the audited code

## Problem

Build, format, tests and dependency checks need to run the repository's code.

## Desired outcome

COD-1, COD-2, TST-1, TST-4, SEC-3 and the build part of DOC-2 run only when the user allows it.

## Acceptance criteria

- [x] Without `--allow-code-execution` these checks are `not verified` and nothing is built
- [x] TST-4 compares three runs test by test
- [x] Tests that need an unavailable service give `not verified`
- [x] Fixtures seed a warning, a format change, a failing test, an unstable test and a vulnerable package

## Estimate as a range

1 to 1.5 person-days

## Assumptions

The .NET SDK required by the audited repository is installed.

## Risks and dependencies

Fixture builds make the test suite slow.

## Needs an ADR?

No
