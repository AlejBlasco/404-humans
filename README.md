# 404-humans

Deterministic-first, vendor-agnostic AI agents. Office staff not found: a human still approves the PRs.

## Problem

Repetitive engineering work, such as reviewing a repository, takes hours by hand, and handing it all to a model gives answers that change from run to run and tie you to one vendor.

## Solution

Agents that let scripts decide everything a script can decide, and keep the model for the rest. They propose; a person approves.

## Stack

.NET 10 and C#, with xUnit for tests and GitHub Actions for continuous integration.

## Agents

| Agent | What it does |
|---|---|
| [repo-auditor](agents/repo-auditor/README.md) | Audits a repository against a fixed checklist. Release 0.1.2 runs without a model, so its score is partial |

## Quick start: repo-auditor

Requirements: .NET 10 SDK, `git`, `gitleaks` or a running Docker, and GitHub CLI signed in.

Install from a checkout of this repository:

```bash
cd agents/repo-auditor
dotnet pack src/RepoAuditor.Cli --configuration Release --output packages
dotnet tool install --global repo-auditor --version 0.1.2 --add-source packages
```

Audit a repository:

```bash
repo-auditor audit https://github.com/owner/name --type app --no-llm
```

Options, configuration, what happens when a tool is missing and limitations are in the [agent README](agents/repo-auditor/README.md).

## Architecture

Each agent lives in its own folder under `agents/`, with its code, tests and README. Designs, decision records and milestones are under `docs/`.

In repo-auditor, the checklist is data and a single part of the code starts processes or reaches the network. See its [architecture](agents/repo-auditor/README.md#architecture) and [design](docs/design/repo-auditor.md).

## Decisions

Decisions are recorded as [ADRs](docs/adr/). To understand repo-auditor, start with its [stack and architecture](docs/adr/0002-cli-stack-and-architecture.md) and the [rules to interpret the checklist](docs/adr/0001-checklist-interpretation-rules.md).

## Limitations

repo-auditor gives a partial score without a model, covers only .NET and documentation repositories, and runs the audited code without isolation when code execution is allowed. The full list is in its [known limitations](docs/design/repo-auditor.md#known-limitations).
