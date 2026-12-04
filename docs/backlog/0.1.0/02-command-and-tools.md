# [Feature]: Command, auditor configuration and tool boundary

## Problem

There is nothing to run, and checks need git, GitHub, .NET and a scanner without being tied to them in tests.

## Desired outcome

One command clones a repository, records the commit and runs the registered checks.

## Acceptance criteria

- [x] `audit` accepts the options in the design and never prompts
- [x] Processes and network calls go through `Tools/` and tests replace them
- [x] A missing tool gives `not verified` with the reason
- [x] An invalid configuration, or an output folder inside the audited clone, exits with code 2

## Estimate as a range

0.5 to 1 person-day

## Assumptions

`git` is always available.

## Risks and dependencies

Depends on item 1.

## Needs an ADR?

No
