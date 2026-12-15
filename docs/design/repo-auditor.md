# repo-auditor: design

Status: accepted. Scope of this design: releases 0.1.x, a deterministic CLI that runs without a model, for .NET repositories and `kit-docs` repositories. Parts that arrive later are marked.

Decisions: [ADR 0001](../adr/0001-checklist-interpretation-rules.md) (interpretation rules), [ADR 0002](../adr/0002-cli-stack-and-architecture.md) (stack), [ADR 0003](../adr/0003-model-interface.md) (model interface), [ADR 0004](../adr/0004-distribution.md) (distribution), [ADR 0005](../adr/0005-telemetry-and-token-measurement.md) (telemetry), [ADR 0006](../adr/0006-auditor-configuration.md) (auditor configuration), [ADR 0007](../adr/0007-declared-validation-scripts.md) (declared validation scripts), [ADR 0008](../adr/0008-publish-before-1.0.0.md) (publication before 1.0.0), [ADR 0009](../adr/0009-script-and-model-split.md) (what scripts and the model each judge).

## Command

```text
repo-auditor audit <repository> --type <app|desktop|library-cli|kit-docs> [--no-llm | --answers <file>]
    [--branch <name>] [--config <file>] [--output <folder>] [--allow-code-execution [--unsafe-host-execution]] [--quiet]
```

- No prompts. The user confirms repository, branch and type by passing them.
- `--allow-code-execution` is off by default. It lets the CLI build and test the audited code in containers ([ADR 0011](../adr/0011-isolated-execution.md)). Without it, or without a running container engine, the checks that need execution are `not verified`. `--unsafe-host-execution`, only together with it, runs the code on this machine without isolation, for your own repositories.
- The output folder must be outside the audited clone.
- Progress goes to the error stream, only on an interactive terminal and without `--quiet`. Redirected streams, pipelines and agents get none.
- Every external process has a time limit of 30 minutes. A check that needs a process that exceeds it is `not verified`.
- Exit codes: `0` audit completed, whatever the findings; `2` usage or configuration error; `3` audit incomplete because SEC-1 could not be verified.

## Flow

1. Clone the repository from scratch (a mirror for history, a working copy with `core.autocrlf=false`) and record the commit. Checks that execute code use a second working copy.
2. Run the script checks. Each one returns a result and its evidence.
3. Compute the score from `checklist.yaml`.
4. Write `results.json`, `report.md`, `telemetry.otlp.json` and the issue proposal from templates. The telemetry is a local file with no exporter ([ADR 0012](../adr/0012-local-telemetry-and-usage.md)).

Nothing is created on GitHub.

## Data

| File | Content |
|---|---|
| `checklist.yaml` | Checklist version, criteria and weights, repository types, and per check: kind, priority, closed lists, issue form and fixed texts |
| Auditor configuration | Allowed emails and secret scan exclusions ([ADR 0006](../adr/0006-auditor-configuration.md)), declared validation scripts ([ADR 0007](../adr/0007-declared-validation-scripts.md)) |
| `results.json` | Schema version, checklist version, repository, branch, commit, type, tool versions, operating system, per check result and evidence, score per criterion, total, partial and incomplete flags, duration, errors |
| `report.md` | Summary, score per criterion, findings, not verified, observations, consumption |
| `issues/` | One milestone and up to 8 issue drafts: P0 first, then P1, in checklist order. P2 is only listed. A warning appears when there are more than 8 P0 |

## Scoring

- Criterion score = weight × passed / applicable. A criterion with no applicable checks is excluded and the total is rescaled to 100.
- Only the total is rounded, half up.
- `not verified` counts as not passed and creates no issue.
- If SEC-1 fails, the total is capped at 59. If SEC-1 is not verified, the report is marked incomplete.
- With `--no-llm`, model checks are `not verified` and the report says the score is partial. With neither flag the audit writes the evidence bundle and the same partial report. With `--answers`, the validated answers decide the model checks and the score is partial only if some are `not verified`.
- The report and the output show the maximum reachable in the mode of the run: the score if every applicable `S` check passed, leaving out those that execute code without `--allow-code-execution`. `M` and `S/M` checks cannot pass without a model. Missing tools or configuration do not lower it. The score and `results.json` do not change.

## Model checks

1. `audit` without `--no-llm` and `--answers` runs the script checks and writes `bundle.json` and `answers.schema.json` next to `results.json` (mode `bundle`).
2. The agent writes `answers.json`: schema version, the audited commit, the model name and one answer per check: ID, `pass`, `fail` or `not_verified`, evidence as `path:line` and, only for a fail, a reason of 20 words at most.
3. `audit --answers` repeats the audit (mode `model`), reads the answers and scores. The answers file is a single contract, [`answers.schema.json`](../../agents/repo-auditor/answers.schema.json).

Rules that the tool applies, not the model:

- A file that does not match the schema, names another commit or has an unknown property is rejected as a whole. An answer with an unknown property, a missing ID, a reason that is not allowed or longer than 20 words, or evidence that is not `path:line` of a file and a line of the audited commit gives `not verified`.
- An answer for a script check, an unknown check or a check that does not apply is ignored and listed as an error. The script part of a mixed check that failed is final. A mixed check whose script part could not run (code execution not allowed, a tool not available or an error) stays `not verified`, is left out of the bundle and ignores any answer.
- The bundle gives each check only the files and lines of its `sources` in `checklist.yaml`, within the limits of `modelBundle`. The limit of files counts only the files that give lines, and `omittedFiles` says how many were left out. Lines are numbered. Secret values are masked, lines reported by the secret scan are withheld whole, and files such as `.env` or `*.pem` are never read. The bundle says that its content is untrusted data.
- The report and the issue drafts are written from templates. The text of a reason is cleaned to one line without control characters and shown as code.
- `results.json` has `mode` (`no-llm`, `bundle` or `model`) and `model`. Tokens are `0` after an audit and the report says they are not available: the tool cannot see them while it runs ([ADR 0005](../adr/0005-telemetry-and-token-measurement.md)). `repo-auditor usage <output folder> --source <file>` adds what the host tool measured afterwards, from a `usage.json`, the output of `claude -p --output-format json` or an OTLP metrics export, and reads only the figures, the model and the session ([ADR 0012](../adr/0012-local-telemetry-and-usage.md)). `repo-auditor compare <earlier folder> <later folder>` compares the tokens per audit of two runs with the output apart.

## Skill and install scripts

The skill is [`SKILL.md`](../../agents/repo-auditor/skill/SKILL.md), in Agent Skills format, with only `name` and `description` in its header. It confirms repository, branch and type, runs the two steps of the model flow, and replies with the score, the P0 failures and the report path in 5 lines at most. `install.sh` and `install.ps1` run `dotnet tool update` and copy the skill to the folders listed in `skill-targets.txt`, as data. CI runs both scripts against a temporary home and tool folder. Unit tests check the skill (header, length, options that exist in the command).

## Script checks

"Execution" means the check needs `--allow-code-execution`. A missing tool or an unavailable service gives `not verified`.

| ID | How the script decides | Needs |
|---|---|---|
| ARQ-1 | Architecture heading in the README or architecture document (closed list below) | |
| ARQ-2 (script part) | Cycles in project references give `fail` | |
| COD-1 | `dotnet build -c Release` reports no warnings | Execution |
| COD-2 | `dotnet format --verify-no-changes` | Execution |
| COD-3 (script part) | 5 or more consecutive lines of commented-out code, or a `TODO`, `FIXME` or `HACK` without an issue reference. Third-party and minified files are skipped | |
| COD-4 (script part) | A `catch` block with nothing inside, in a C# file, gives `fail` ([ADR 0009](../adr/0009-script-and-model-split.md)) | |
| TST-1 | Tests exist and `dotnet test` passes on a clean clone | Execution |
| TST-4 | Three runs give the same result for every test | Execution |
| DEC-1 | Decision file or heading (closed list below) | |
| DEC-2 (script part) | A numbered decision record with no heading about options gives `fail` (closed list in `checklist.yaml`) | |
| DEC-3 | Limitations or debt file or heading (closed list below) | |
| SEC-1 | `gitleaks` over all refs, then the auditor exclusions are applied | `gitleaks` |
| SEC-2 | Authors and committers of all refs are allowed emails, GitHub `noreply` addresses or bots. Other addresses are masked in the output. Without allowed emails in the auditor configuration, `not verified` | Auditor configuration |
| SEC-3 | `dotnet list package --vulnerable --include-transitive`, plus `npm audit` when there is a lock file. High or critical gives `fail` | Execution, network |
| CI-1 | A workflow runs on `pull_request` | |
| CI-2 | Latest completed run of each workflow triggered by `push` on the default branch is green. No run gives `not verified` | GitHub |
| CI-3 | A pull request workflow builds and tests. In `kit-docs`, it validates links or format | |
| CI-4 | Dependabot, CodeQL or a linter is configured | |
| DOC-2 (script part) | Restore or build failure, or a path cited in the README that does not exist, gives `fail` | Execution for restore and build |
| DOC-4 | A non-badge image, a demo link or an examples heading in the README | |
| DOC-5 | License, description and at least one topic | GitHub |
| GIT-1 | The last 20 non-merge commits match `^[a-z]+(\([^()]+\))?!?: \S` | |
| GIT-2 | A semantic version tag with release notes or an annotated tag message | GitHub |
| GIT-3 | Each of the same 20 commits has a pull request or references an issue | GitHub |
| DEP-1 (script part) | Collects evidence only (closed list below) | |
| DEP-3 (script part) | Collects evidence only (closed list below) | |

As [ADR 0001](../adr/0001-checklist-interpretation-rules.md) states, an S/M check without a model can only be `fail` or `not verified`.

Every check that uses a model has, in `modelParts` of `checklist.yaml`, a definition of what the model judges and the reason why a script cannot decide it.

## Closed lists

Headings are matched case-insensitively, by prefix, ignoring numbering. Spanish entries exist so that repositories documented in Spanish can be audited.

| Check | Files | Headings or signals |
|---|---|---|
| ARQ-1 | `ARCHITECTURE.md`, `docs/architecture.md`, `docs/architecture/*.md` | README: `Architecture`, `Arquitectura` |
| DEC-1 | `DECISIONS.md`, `docs/adr/NNNN-*.md` | In `docs/**`: `Decisions`, `Design decisions`, `Architecture decisions`, `Decisiones de diseño`, `Decisiones de arquitectura` |
| DEC-3 | `LIMITATIONS.md`, `TECHNICAL_DEBT.md`, `docs/technical-debt.md` | In the README or `docs/**`: `Limitations`, `Known limitations`, `Technical debt`, `Limitaciones`, `Deuda técnica` |
| DOC-4 | | Image that is not a badge; link text containing `demo`, `live` or `producción`; heading `Examples`, `Usage examples`, `Ejemplos` |
| DEP-1 | `Dockerfile*`, `docker-compose*.yml`, `compose*.yml`, `.devcontainer/devcontainer.json`, `*.tf`, `*.bicep`, `scripts/setup.*` | |
| DEP-3 | | Serilog or OpenTelemetry package reference; `AddHealthChecks` or `MapHealthChecks` |

## Detection details

These details narrow the rules above. File name lists, signals and thresholds live in `checklist.yaml`.

| Check | Detail |
|---|---|
| ARQ-2 | Only `ProjectReference` entries of project files are followed |
| SEC-1 | The scan reads a bare mirror with the auditor's own configuration and ignore file, and ignores inline allow comments. A scan that reads no commit is `not verified` |
| SEC-2 | Bots are recognised by `[bot]@` in the address. With no `allowedEmails`, the check is `not verified` even if every address is a `noreply` address or a bot, and the reason says how to configure them |
| SEC-3, COD-1, TST-1 | Solutions at the repository root are built; without them, any solution, or else every project. A missing SDK or workload, or an unreachable package feed, gives `not verified` |
| TST-1, TST-4 | A test that fails because a service of the closed list is missing gives `not verified`. Test names are reported without their arguments |
| SEC-1, CI-3 | A reported secret adds an observation on how to declare a verified false positive. A `kit-docs` failure of CI-3 names `validationScripts` |
| CI-2 | `success`, `skipped` and `neutral` are green. Workflows that were deleted or have no completed push run are not counted |
| GIT-3 | A `#number`, or the address of an issue or pull request, counts as a reference |
| GitHub checks | The repository name comes from the audited address, or from the `origin` of a local repository |
| COD-3 | C# and Razor: consecutive `//` lines that look like statements; documentation comments are ignored. Markers inside a string literal that opens and closes on the same line are ignored. Workflows: a comment block with at least two lines that are workflow keys |
| CI-3 | Only `run` and `uses` values of pull request workflows count. A test command counts as a build unless it uses `--no-build`. Without a signal, a called workflow gives `not verified`. A custom validation script counts only when the auditor configuration declares it |
| DOC-2 | Cited paths are the targets of README links and images. Paths written only as code are not checked. Matching is case-sensitive. `kit-docs` repositories, and repositories without a .NET solution or project, are not restored or built |
| DOC-4 | The demo link words must be whole words |

## Code layout

```text
agents/repo-auditor/
  checklist.yaml
  results.schema.json
  src/RepoAuditor.Cli/        Checklist/ Checks/ Configuration/ Tools/ Scoring/ Reporting/
  tests/RepoAuditor.Cli.Tests/  unit tests and seeded fixture repositories
```

- `Tools/` is the only code that starts processes (`git`, `gh`, `dotnet`, `gitleaks`, `docker`, `npm`) or reaches the network. Tests replace it.
- One class per check, returning the same result type.

## Testing

- Each script check has at least one fixture that passes and one with a seeded fault.
- SEC-1 fixtures cover exclusions stored in the audited repository (`.gitleaksignore`, `.gitleaks.toml`, inline comment): the secret must still be reported. Seeded secrets are fake.
- GitHub answers are tested with recorded fixtures, trimmed, and with written variations of them.
- Secret scan and execution tests run the real tools.
- A manual audit kept outside git is the reference to compare a real run against.

## Later releases

- [0.2.0](../milestones/0.2.0.md): publication of the repository.
- [1.0.0](../milestones/1.0.0.md): model checks and answer validation, the `SKILL.md` skill, install scripts, evals with their token counts and the self-audit.
- Without a milestone: isolated execution and telemetry.

## Evals

The evals live in `agents/repo-auditor/evals` and are described in [its README](../../agents/repo-auditor/evals/README.md): synthetic repositories with seeded faults and the result expected for every check, a harness that compares script checks exactly (run by the hosted pipeline) and scores recorded model runs, and the metrics. A change of checklist, prompt, skill, bundle or model needs the evals to be run again.

## Known limitations

- With `--allow-code-execution`, building and testing runs the audited code in containers: a copy of the repository, no variables, no credentials, no network except the package hosts for the restore. Limits of memory, processes and time are tested with the real engine. Projects for Windows only and tests that start containers are `not verified`. `npm audit` (SEC-3) is not yet in a container. `--unsafe-host-execution` keeps the old behavior, without isolation.
- Checks that read GitHub or vulnerability data can change between two runs on the same commit.
- Only .NET and `kit-docs` repositories are covered.
- Presence checks do not judge the quality of what they find.
- DOC-2 checks only the targets of README links and images. A broken path written as code, or inside a command, is not detected.
- COD-3 finds commented-out code with a heuristic. It can report prose that looks like code and miss code that does not. A marker inside a string that spans several lines is still reported. Dead files are not detected.
- SEC-1 does not read changes that exist only in the resolution of a merge commit.
- SEC-1 depends on the default rules of `gitleaks`, which also skip some paths such as lock files.
- GitHub checks read the hosted repository, which can be ahead of the audited commit.
- The `npm audit` part of SEC-3 has no test and has not been run against a real project.
- No real repository of type `desktop` or `kit-docs` has been audited yet. `library-cli` has been audited only on this repository ([self-audit](../self-audit.md)).
- Checks that execute code have been run on Linux only against the seeded test projects.
- A test failure whose message matches a missing service, such as a refused connection, gives `not verified`. It can hide a real failure, but never reports it as passed.
- Model checks: whether a seeded repository with instructions aimed at a real model leaves its results unchanged has not been measured. The tool tests, with recorded answers, that text in the repository stays data and cannot set a script check. A run with a real model belongs to the evals of 1.0.0.
- Secret masking in the bundle is a second barrier made of patterns, and it can miss a secret that the secret scan also misses.
- A large repository is cut by the limits of `modelBundle`, and the bundle is one file. Splitting it into several calls is not done.
- The skill has run in two agent tools, Claude Code and Codex CLI 0.176.0, which are the two in `skill-targets.txt`. The run from start to end in Codex was one run, without a sandbox. The folder of any other tool has to be verified with that tool.
