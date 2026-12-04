# ADR 0004: Distribution of repo-auditor

- **Status:** Proposed
- **Date:** 2026-12-04
- **Deciders:** repository maintainer

## Context

Users need the CLI and, from 1.0.0, a skill that tells their agent how to use it. The repository is private until the agent meets its publication conditions.

## Constraints

- No marketplaces or vendor-specific commands.
- `dotnet tool install` plus an install script (`install.ps1` and `install.sh`) that copies the skill to each tool's folder.

## Options considered

### Option A: `dotnet tool` package and install scripts

- **Pros:** standard for .NET users; no vendor dependency.
- **Cons:** needs the .NET SDK; skill folders differ per tool.

### Option B: self-contained binaries

- **Pros:** no SDK needed to run the tool itself.
- **Cons:** one build per platform; checks on .NET repositories need the SDK anyway.

### Option C: vendor plugin or marketplace

- **Pros:** one click in that tool.
- **Cons:** excluded by the constraints.

## Decision

We will ship a `dotnet tool` package. In 0.1.0 it is packed and installed from a local folder. The skill and the install scripts arrive in 1.0.0, and no package is published to a public feed before the repository is public.

## Rationale

Anyone auditing a .NET repository already has the SDK, and local packing is enough while there is one user.

## Consequences

### Positive

- No publishing credentials in 0.1.0.

### Negative

- Other users cannot install 0.1.0 without cloning the repository.

## Risks

| Risk | Likelihood | Impact | Mitigation or early signal |
|---|---|---|---|
| A tool changes where it reads skills from | Medium | Low: the skill is not found | Paths are data in the install scripts |

## Principles applied

- [P1. Simplicity over complexity](https://github.com/AlejBlasco/tech-lead-playbook/blob/master/docs/principles.md#p1-simplicity-over-complexity): publishing waits until someone needs it.

## Revisit triggers

- The repository becomes public: decide the package feed and versioning.
