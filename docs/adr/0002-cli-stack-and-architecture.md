# ADR 0002: Stack and architecture of the repo-auditor CLI

- **Status:** Accepted
- **Date:** 2026-12-04
- **Deciders:** repository maintainer

## Context

The deterministic core of `repo-auditor` must run without any model and produce the same result for the same commit and tool versions. It has to run `git`, `gh`, `dotnet` and a secret scanner, and turn their output into a score and a report.

## Constraints

- The core is a .NET command line tool that can ship as a `dotnet tool`.
- The checklist is data, versioned in `checklist.yaml`.
- Release 0.1.0 is built by one person.
- Building or testing a repository runs its code.

## Options considered

### Option A: one console project and one test project on .NET 10

- **Pros:** little ceremony; folders keep the parts apart; nothing to version between assemblies.
- **Cons:** boundaries rely on discipline and tests, not on the compiler.

### Option B: separate core, tool adapter and CLI projects

- **Pros:** the compiler enforces the boundaries.
- **Cons:** more structure than one consumer justifies.

### Option C: scripts in Python or shell

- **Pros:** quick to write.
- **Cons:** does not meet the `dotnet tool` constraint.

## Decision

We will build a single .NET 10 console project with an xUnit test project, as described in the [design](../design/repo-auditor.md).

- External programs and the network are reached only through the `Tools/` folder, which tests replace.
- `gitleaks` is taken from `PATH`, or run from a container image pinned by digest. Tool versions are recorded in the results.
- Code of the audited repository runs only with `--allow-code-execution`, which is off by default and meant only for the maintainer's own repositories. Without it, the checks that need it are `not verified`. Isolated execution is deferred to 1.0.0.

## Rationale

Option A is the simplest design that meets the constraints. The one boundary that matters for testing and safety, process and network access, is kept explicit. Requiring a flag to execute code makes the risk a choice of the user until isolation exists.

## Consequences

### Positive

- Checks are testable without real tools or network.
- A run without the flag never builds or tests the audited code.

### Negative

- A run without the flag leaves several checks `not verified` and scores lower.
- Users must install `gitleaks` or Docker.

## Risks

| Risk | Likelihood | Impact | Mitigation or early signal |
|---|---|---|---|
| The flag is used on a repository that is not trusted | Low | High: arbitrary code runs | The help text and report state it; isolation in 1.0.0 |
| Tool output formats change | Medium | Medium: wrong or missing results | Prefer structured output; recorded fixtures per tool version |

## Principles applied

- [P1. Simplicity over complexity](https://github.com/AlejBlasco/tech-lead-playbook/blob/master/docs/principles.md#p1-simplicity-over-complexity): one project until a second consumer exists.
- [P6. Design for change where change is expensive](https://github.com/AlejBlasco/tech-lead-playbook/blob/master/docs/principles.md#p6-design-for-change-where-change-is-expensive): effort goes into the external tool boundary and the result schema.

## Revisit triggers

- A second program needs the scoring or the checks as a library.
- The first audit of a repository the maintainer does not own is requested.
