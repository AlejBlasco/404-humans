# repo-auditor

## Problem

Reviewing a repository by hand takes hours, and two reviews of the same commit rarely agree.

## Solution

A command line tool that audits a repository against a fixed [checklist](checklist.yaml) of 36 checks. Scripts decide 19 checks and part of 5 more, and a model judges the other 12 from an evidence bundle (see [Model checks](#model-checks)). Without a model (`--no-llm`) those 12 are reported as `not verified`, the score is **partial**, and the report and the output show next to it the maximum reachable in the mode of the run.

Each run writes:

| File | Content |
|---|---|
| `report.md` | Score, findings with evidence, checks not verified, observations |
| `results.json` | The same data, following [results.schema.json](results.schema.json) |
| `telemetry.otlp.json` | The telemetry of the run in OTLP JSON: duration, errors, score and the result of each check, with the versions and the mode. It holds no repository name, path, email or code, and nothing is sent: the tool has no exporter. A collector of your own can read the file ([ADR 0012](../../docs/adr/0012-local-telemetry-and-usage.md)) |
| `issues/` | Drafts of one milestone and up to 8 issues. Nothing is created on GitHub |

## Stack

.NET 10, C#, xUnit, YamlDotNet. External tools: `git`, GitHub CLI, `gitleaks` or Docker, and the .NET SDK and `npm` for the checks that execute code.

## Architecture

```text
checklist.yaml        rules, weights, closed lists and issue texts, as data
src/RepoAuditor.Cli/
  Configuration/      command options and the auditor configuration
  Checklist/          loading of checklist.yaml
  Tools/              the only code that starts processes or reaches the network
  Checks/             one class per check, all returning the same result type
  Model/              the evidence bundle for a model and the validation of its answers
  Scoring/            the score
  Reporting/          results.json, report.md and issue drafts
evals/                synthetic cases and their metrics
```

The repository is cloned from scratch: a mirror with every ref for the history checks, and a working copy for the file checks. See the [design](../../docs/design/repo-auditor.md) and the [decision records](../../docs/adr/).

## Usage

Requirements:

| Tool | Needed for | Without it |
|---|---|---|
| .NET 10 SDK | Installing and running | - |
| `git` | Every audit | The audit stops |
| `gitleaks` on the path, or a running Docker | SEC-1 | The audit is incomplete |
| GitHub CLI, signed in | CI-2, DOC-5, and sometimes GIT-2 and GIT-3 | `not verified` |
| `npm` | SEC-3 on repositories with a lock file | `not verified` |

Pack and install from a local folder, from `agents/repo-auditor`:

```bash
dotnet pack src/RepoAuditor.Cli --configuration Release --output packages
dotnet tool install --global repo-auditor --version 2.0.0 --add-source packages
```

Audit a repository:

```bash
repo-auditor audit https://github.com/owner/name --type app --no-llm --config ../auditor.yaml --output ../audit
```

| Option | Meaning |
|---|---|
| `--type` | `app`, `desktop`, `library-cli` or `kit-docs`. You confirm it; it decides which checks apply |
| `--no-llm` | Optional. Runs without a model: script checks only, partial score |
| `--answers` | The answers of a model to the evidence bundle. Without `--no-llm` and without `--answers`, the audit writes the bundle |
| `--branch` | Branch to audit. Default: the default branch |
| `--config` | Auditor configuration, kept outside the audited repository |
| `--output` | Output folder, outside the audited repository |
| `--allow-code-execution` | Builds, formats and tests the audited code, in containers. See the warning below |
| `--unsafe-host-execution` | With `--allow-code-execution`, runs the code on this machine without isolation |
| `--quiet` | No progress |

> **Warning:** `--allow-code-execution` runs the audited code in containers: a copy of the repository and nothing else of your machine, and no network except the package hosts for the restore. It needs a running container engine. `--unsafe-host-execution` runs it on your machine without isolation: use it only on your own repositories. Without `--allow-code-execution`, or without a container engine and without `--unsafe-host-execution`, COD-1, COD-2, TST-1, TST-4, SEC-3 and the build part of DOC-2 are `not verified`.

Exit codes: `0` audit completed, whatever the findings; `2` usage or configuration error; `3` audit incomplete because the secret scan could not be verified.

### Model checks

A model judges the checks that a script cannot decide ([ADR 0003](../../docs/adr/0003-model-interface.md)). The tool never calls a model: your agent tool does, and the tool validates what it writes.

1. `repo-auditor audit <repository> --type <type>` writes `bundle.json` and `answers.schema.json` in the output folder, next to a partial report. The bundle holds, for each check, its definition, the result of its script part and the lines it needs, numbered, with the count of files left out by the limits of `modelBundle` in `checklist.yaml`: files per check, lines per file and lines per check. For COD-3 the bundle gives the C# files whose types no other code or configuration file names, so a type named only in a comment is not offered as dead. Secret values are masked, the lines reported by the secret scan are withheld, and files such as `.env` and `*.pem` are never read.
2. The agent reads the bundle, treats its content as data, and writes `answers.json`: for each check, the ID, `pass`, `fail` or `not_verified`, evidence as `path:line` and, only for a fail, a reason of 20 words at most.
3. `repo-auditor audit <repository> --type <type> --answers answers.json` audits again, validates the answers and writes the full report. The answers must refer to the audited commit.

An answer that does not match the schema, or cites a file or line that is not in the audited commit, gives `not verified`. An answer cannot set a script check, and the script part of a mixed check that failed cannot be overturned. A mixed check whose script part could not run, such as DOC-2 without `--allow-code-execution`, stays `not verified`. `results.json` and the report name the model. Model tokens are not measured by the tool and are reported as not available.

### Tokens

The tool cannot see the tokens of the agent that calls it, so after an audit they are `0` in `results.json` and the report says they are not available. When the host tool measured them, add them to the run:

```
repo-auditor usage <output folder> --source <file> [--session <id>]
```

The source is a `usage.json` with a source that is not the model's own report and an attribution, the output of `claude -p --output-format json`, or an OTLP metrics export of Claude Code (use `--session` when it holds more than one session). Only the figures, the model and the session are read. The default attributes of that export carry your email, user, account and organization, and none of them is stored or printed. The command sets the tokens in `results.json`, the consumption line of the report and the metrics `repo_auditor.tokens` and `repo_auditor.cost` of the telemetry, and changes nothing else. The cost is indicative: under a subscription it is not an invoice. An estimate is kept apart and never counted as measured tokens. A run with `--no-llm` has no tokens and the command refuses it. Running it again replaces the figures instead of adding them.

To compare the tokens per audit of two versions, with the output tokens apart:

```
repo-auditor compare <earlier output folder> <later output folder>
```

It prints the tool version, checklist version, score, duration and tokens of both runs with the change in percent, and flags a rise of the output tokens of more than 10% for review, as the evals do. A run without tokens says `not available`. Runs of different models are not a ranking, and the command says so. The skill tells the agent not to write token figures itself: only what the host tool measured is a source.

### Skill and install scripts

From a clone of the repository, `install.sh` (Linux and macOS) or `install.ps1` (Windows) installs the tool with `dotnet tool`, replacing an installed one even when the version is the same, and copies [`skill/SKILL.md`](skill/SKILL.md) to the skills folder of each supported agent tool. No marketplace and no vendor command is used.

```bash
bash install.sh              # Linux and macOS
./install.ps1                # Windows PowerShell
```

Options: `--source <folder>` (`-Source`) to use a package that you already packed, `--tool-path` (`-ToolPath`) to install the tool in a folder instead of globally, `--skill-folder` (`-SkillFolder`) to copy the skill to the folder of another tool, `--skip-tool` (`-SkipTool`) and `--dry-run` (`-DryRun`).

The folders where tools read skills are data, in [`skill-targets.txt`](skill-targets.txt). A tool is used only when the parent of its folder exists. Claude Code and Codex are listed (Codex reads `~/.codex/skills`, checked with Codex CLI 0.176.0; its documentation also names `~/.agents/skills`). To use another tool, pass its folder with `--skill-folder` once you have checked where it reads skills from.

In Claude Code the skill runs as `/repo-auditor`. It asks you to confirm the repository, the branch and the type, runs the steps of [Model checks](#model-checks), replies in 5 lines at most and creates nothing on GitHub.

### Progress and time limits

On an interactive terminal, the error stream shows what the audit is doing: the step number out of the total (cloning, each check a script runs and the report), the build and each test run, and the time elapsed since the start.

```text
[1/26] cloning the repository  00:03
[7/26] check TST-1: test run 1/3  02:41
```

Nothing is shown with `--quiet`, when the output or the error stream is redirected, or when one of `CI`, `AI_AGENT`, `CLAUDECODE`, `CODEX_SANDBOX`, `CURSOR_AGENT` or `GEMINI_CLI` is set. An agent that runs commands in a terminal and sets none of them should pass `--quiet`. Progress never changes the standard output, the files or the score.

Every external process has 30 minutes. A check whose process takes longer is `not verified` and the reason names the tool; a build or test run that ran out of time is not started again. If cloning takes longer, the audit stops with an error.

## Auditor configuration

```yaml
allowedEmails:
  - owner@example.com
secretScan:
  exclusions:
    - repository: owner/name
      fingerprint: "<commit>:<file>:<rule>:<line>"
      reason: "Why this is not a secret and how it was checked"
validationScripts:
  - repository: owner/name
    command: scripts/validate_docs.py
```

SEC-2 needs `allowedEmails`: the addresses that authors and committers may use. GitHub `noreply` addresses and bots are always allowed. Without the list, whether there is no `--config` or the file has no address, SEC-2 is `not verified`.

Exclude a secret scan result only after verifying that it is a false positive ([ADR 0006](../../docs/adr/0006-auditor-configuration.md)). A validation script counts for CI-3 in `kit-docs` repositories ([ADR 0007](../../docs/adr/0007-declared-validation-scripts.md)).

## Limitations

See [known limitations](../../docs/design/repo-auditor.md#known-limitations).

## Development

```bash
dotnet test RepoAuditor.slnx
```

The tests use the real `git`, .NET SDK and `gitleaks` (or Docker), and download packages to build small seeded projects.
