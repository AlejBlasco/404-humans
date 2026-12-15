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
| [repo-auditor](agents/repo-auditor/README.md) | Audits a repository against a fixed checklist: scripts decide what they can and your agent tool judges the rest |

## Status

repo-auditor has script checks, model checks through an evidence bundle and validated answers, a skill and install scripts, evals and a self-audit. Without a model (`--no-llm`) the score is **partial**: the checks that need judgement are `not verified` and count as not passed.

- **Evals:** three synthetic repositories with seeded faults, run three times with two models, one of them not from Anthropic. Script checks match the expected results exactly. The model checks agreed with the expected result in 100% of the runs of one model and 92.9% of the other, on cases that were corrected after a first round. Agreement with a person's evaluation is not measured. See the [evals](agents/repo-auditor/evals/README.md).
- **Self-audit:** this repository scores **98 of 100** as `library-cli`, with no P0 failure and no check `not verified`, with both models. The same model family wrote much of the code and judged it in one of the two runs. See the [self-audit](docs/self-audit.md).
- This is version 2.0.0. Since [1.0.0](docs/milestones/1.0.0.md), `--allow-code-execution` runs the audited code in containers by default ([ADR 0011](docs/adr/0011-isolated-execution.md)), each run writes a local telemetry file, and the commands `usage` and `compare` record and compare the tokens ([ADR 0012](docs/adr/0012-local-telemetry-and-usage.md)).

## Sample report

[An audit of this repository](docs/sample-report.md) at commit `c4c4d26`, with a model and code execution: 98 of 100, one failure (GIT-3), no P0 failure.

## Quick start: repo-auditor

Requirements: .NET 10 SDK, `git`, `gitleaks` or a running Docker, and GitHub CLI signed in.

Install from a checkout of this repository:

```bash
cd agents/repo-auditor
dotnet pack src/RepoAuditor.Cli --configuration Release --output packages
dotnet tool install --global repo-auditor --version 2.0.0 --add-source packages
```

Audit a repository without a model (script checks only, partial score):

```bash
repo-auditor audit https://github.com/owner/name --type app --no-llm
```

To audit with a model, run `install.ps1` (Windows) or `install.sh` (Linux and macOS) from `agents/repo-auditor`. It installs the tool and its skill for your agent tool, and the skill runs the audit. See [model checks](agents/repo-auditor/README.md#model-checks) and [skill and install scripts](agents/repo-auditor/README.md#skill-and-install-scripts).

> **Warning:** `--allow-code-execution` runs the audited code in containers, which see a copy of the repository and nothing else of your machine: no files, no variables, no credentials, and no network except the package hosts for the restore. It needs a running container engine; without one, the checks that need execution are `not verified`. `--unsafe-host-execution` runs the code on your machine instead, without isolation: use it only on your own repositories. See [ADR 0011](docs/adr/0011-isolated-execution.md).

Options, configuration, what happens when a tool is missing and limitations are in the [agent README](agents/repo-auditor/README.md).

## Architecture

Each agent lives in its own folder under `agents/`, with its code, tests and README. Designs, decision records and milestones are under `docs/`.

In repo-auditor, the checklist is data and a single part of the code starts processes or reaches the network. See its [architecture](agents/repo-auditor/README.md#architecture) and [design](docs/design/repo-auditor.md).

## Decisions

Decisions are recorded as [ADRs](docs/adr/). To understand repo-auditor, start with its [stack and architecture](docs/adr/0002-cli-stack-and-architecture.md) and the [rules to interpret the checklist](docs/adr/0001-checklist-interpretation-rules.md).

## Limitations

repo-auditor gives a partial score without a model, covers only .NET and documentation repositories, and runs the audited code in containers when code execution is allowed (without isolation only with `--unsafe-host-execution`). Model checks depend on the model: a different model or a changed checklist or prompt needs the evals to be run again. The full list is in its [known limitations](docs/design/repo-auditor.md#known-limitations).

## License

[MIT](LICENSE).
