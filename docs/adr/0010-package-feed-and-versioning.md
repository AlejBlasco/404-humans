# ADR 0010: Package feed and versioning

- **Status:** Accepted
- **Date:** 2026-12-06
- **Deciders:** repository maintainer

## Context

[ADR 0004](0004-distribution.md) ships `repo-auditor` as a `dotnet tool` package, packed and installed from a local folder, and says to decide the package feed and versioning when the repository becomes public. [Milestone 0.2.0](../milestones/0.2.0.md) makes it public. Releases `v0.1.0` to `v0.1.2` already use semantic version tags.

## Constraints

- No marketplaces or vendor-specific commands ([ADR 0004](0004-distribution.md)).
- One maintainer.
- The agent has no evals yet, so its reliability is not measured.

## Options considered

### Option A: no feed, install from a clone

- **Pros:** nothing to publish, no publishing credentials, works today.
- **Cons:** a user needs the repository and one extra command to pack it.

### Option B: publish to nuget.org

- **Pros:** one command to install, the usual place for .NET tools.
- **Cons:** an account and a key to keep, a package name to hold, and a published version cannot be deleted, only unlisted.

### Option C: GitHub Packages

- **Pros:** next to the code.
- **Cons:** its NuGet feed asks for authentication even for public packages.

## Decision

We will publish no package to a feed for now, and version releases with semantic versioning.

- A release is a tag `vMAJOR.MINOR.PATCH` on `master` with release notes, and the same version in `RepoAuditor.Cli.csproj`.
- Users install from a clone of the tag, as the README describes.
- Before `1.0.0`, a minor version can change the command line or the format of `results.json`. The release notes say so.
- `checklist.yaml` and `results.json` keep their own version numbers, which change only when their content or format changes incompatibly.

## Rationale

Nobody has asked to install without the repository, and a public package would spread a tool whose reliability is not measured yet. Option B stays open and costs little to add later.

## Consequences

### Positive

- No secret to manage for publishing.
- A release can be corrected by a new tag, with nothing left behind in a feed.

### Negative

- Installing takes a clone and two commands.

## Risks

| Risk | Likelihood | Impact | Mitigation or early signal |
|---|---|---|---|
| Someone else publishes a package named `repo-auditor` | Low | Medium: users install the wrong tool | Install instructions always pass the local source. Check the name before choosing a feed |

## Principles applied

- [P1. Simplicity over complexity](https://github.com/AlejBlasco/tech-lead-playbook/blob/master/docs/principles.md#p1-simplicity-over-complexity): publishing waits until someone needs it.

## Revisit triggers

- `1.0.0` is released with its evals.
- Someone outside the project asks to install without cloning.
