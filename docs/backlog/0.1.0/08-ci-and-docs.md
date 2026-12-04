# [Feature]: Continuous integration and usage documentation

## Problem

Nothing proves the checks keep working, and nobody else could run the tool.

## Desired outcome

Pull requests build and test the tool, and the README explains how to use it.

## Acceptance criteria

- [ ] A workflow with read-only permissions and pinned actions builds, tests and checks links
- [ ] The README has problem, solution, stack, architecture, usage and limitations in English
- [ ] The package can be packed and installed from a local folder

## Estimate as a range

0.5 to 1 person-day

## Assumptions

Tests do not need secrets in CI.

## Risks and dependencies

A license has to be chosen before publication, not before 0.1.0.

## Needs an ADR?

No
