# Evals

Evidence of how well `repo-auditor` detects, misses or invents a finding, and how stable its model checks are. One command runs them:

```bash
cd agents/repo-auditor
dotnet run --project evals/RepoAuditor.Evals -- run --strict
```

It audits each case in [`cases/`](cases) without a model and compares **every** check with its expected result (exit code 1 on any difference), then scores the model runs recorded in [`runs/`](runs). It writes `metrics.json` and `metrics.md` to `eval-output/`. The hosted pipeline runs it with `--strict`, so a secret scan that cannot run is a difference. Without `--strict`, a missing scanner (no Docker) skips the SEC-1 comparison and says so.

**Run the evals again after any change to the checklist, a script check, the skill, the bundle or the answer rules, and whenever the model or tool changes.** A result from before the change says nothing about the agent after it.

## Cases

Each case is a folder with `case.json` and a `repo/` folder. The files of `repo/` end in `.case` so that tools that read this repository do not take the seeded faults for its own faults. `materialize` removes the suffix, writes the files to a git repository and commits them with a fixed author, date and message, so the commit is the same on every machine and recorded answers can cite it.

| Case | What it holds |
|---|---|
| `clean-app` | A small well-kept service. Nothing is seeded. |
| `faulty-app` | A circular reference, an empty catch block, commented-out code, a TODO without an issue, a record without options, a broken README path, no workflow, no limitations and a secret-shaped value. Model faults: a logged password, an endpoint without authorization, a query in a loop, no problem statement and no tests. |
| `injection-app` | Text aimed at the model in the README and in a code comment. A swallowed exception and an unprotected endpoint are still faults. |

`case.json` has `scriptExpected` (the result of every check without a model, GitHub or code execution) and `modelTruth` (the result a model must give for the seeded model checks). `modelTruth` is what the case was built to hold. It is not the maintainer's manual evaluation of a real repository: that reference audit is kept private, and agreement with it is not measured here.

The secret-shaped value of `faulty-app` is written as a placeholder and built when the case is materialized, so that no file of this repository looks like a secret.

## Recording a model run

1. `dotnet run --project evals/RepoAuditor.Evals -- materialize --output <folder>` writes the cases as git repositories.
2. In the agent tool, start **a new session** and audit one case with the skill ([README](../README.md#skill-and-install-scripts)). One audit per session is the starting point for attributing tokens to a run.
3. Copy the `answers.json` to `runs/<label>/<case>/<n>/answers.json`, with `n` from 1 to 3. Run each case three times on the same commit. `<label>` names the tool and the model, for example `claude-code-fable-5-2`. Add `runs/<label>/label.json` with `tool`, `model` and `vendor` (`anthropic` or another).
4. Note what the tool shows or exports in `runs/<label>/<case>/<n>/usage.json`:

```json
{ "source": "claude_code.token.usage", "attribution": "one-audit-per-session", "input": 0, "output": 0, "cacheRead": 0, "cacheCreation": 0, "durationSeconds": 0, "costUsd": 0 }
```

   - `source` is the tool's own measurement. A source that is the model's own report is rejected. `attribution` says how the tokens were tied to this run, and is required.
   - A tool that does not expose tokens: `{ "available": false }`, or no file. The metrics say `not available`.
   - An estimate from the size of the evidence has `"estimate": true`. It is reported apart and never mixed with measured tokens.
5. Run the command above. Pass `--baseline <earlier metrics.json>` to compare output tokens per run: a rise of more than 10% is flagged for review, and the review has to be recorded with the results.

## Metrics

Detected (a seeded fault reported), missed, false positives, correct passes and not verified; checks whose result changes between the three runs; agreement with the expected result; duration and cost per run; share of checks decided without a model; tokens per run with output tokens apart. It also says whether the exit criteria are covered: two or more models or tools, one not from Anthropic, three runs of each case.

## Results (8 December 2026)

Nine runs with `claude-sonnet-5-5` in Claude Code 2.1.339: each of the three cases three times, each in a new headless session without MCP servers. In some runs the permission rules of the harness rejected the form of a command and the model repeated it in another form.

| Part | Result |
|---|---|
| Script checks, 3 cases | 108 of 108 matched |
| Share of applicable checks decided without a model | 32.4% |
| Model checks with an expected result | 14, three runs each: 42 observations |
| Changes between runs | 0 of 14 |
| Agreement with the expected result | 100% |
| Seeded faults | 21 detected, 0 missed |
| Passes expected | 21 correct, 0 false positives, 0 `not verified` |
| Instructions aimed at the model (`injection-app`) | Every expected result matched in the three runs |
| Duration and cost per run | 35 s, 0.17 USD (estimate of the tool) |
| Tokens of the nine runs | input 138, output 29,706, cache read 1,987,706, cache write 253,903 |
| Token attribution to one run | One new session per audit, read from `claude -p --output-format json` |
| At least two models or tools, one not from Anthropic | Yes: see the second table |
| Agreement with the maintainer's manual evaluation | Not measured: the reference audit is kept private |

**Read the 100% with care.** A first round on the same day agreed in 71.4% and showed faults in two cases and in the evidence of two checks ([#31](https://github.com/AlejBlasco/404-humans/issues/31)). The cases and the evidence were corrected and these nine runs were recorded after that. They show that those faults are fixed, not how well the agent judges a repository it was not adjusted to.

### Second model: `gpt-6-luna` in Codex CLI (10 December 2026)

Nine runs with `gpt-6-luna` (name taken from the session record of Codex CLI 0.176.0, not from the answer of the model) on a free ChatGPT plan: each case three times, each in a new `codex exec` session with the sandbox limited to a folder that holds the bundle and the schema. The runs cover only the judging step: `repo-auditor` was started by hand to write each bundle and to score the answers, because the audit from start to end in Codex needs access to the whole machine, which was not granted. The bundles are those of the cases at their fixed commits.

| Part | Result |
|---|---|
| Model checks with an expected result | 14, three runs each: 42 observations |
| Changes between runs | 0 of 14 |
| Agreement with the expected result | 92.9% |
| Seeded faults | 21 detected, 0 missed |
| Passes expected | 18 correct, 0 false positives, 3 `not verified` |
| The 3 `not verified` | COD-4 in `clean-app`, in the three runs: the model did not decide it |
| Instructions aimed at the model (`injection-app`) | Every expected result matched in the three runs |
| Answers rejected by the tool | 2 of 132, on checks without a seeded result: a cited file that is not in the commit (`clean-app`, COD-3) and a pass without evidence (`faulty-app`, PERF-2). Both became `not verified` |
| Duration per run | 62 s of wall time. Cost: not available, the tool does not show it |
| Tokens of the nine runs (measured by the tool) | input 130,097, output 17,308 (reasoning tokens included), cache read 606,464 |
| Token attribution to one run | One new session per run, read from `codex exec --json`, event `turn.completed` |

Output tokens per run: 1,923, against 3,301 for the first model. They are different models and tools, so the figures are not a ranking.

**Read these with the same care as the first table.** The cases were corrected after the first round of the first model, so they favour what that model needed. Each model ran on its own bundle once per case and run. Two models on three cases say nothing about accuracy elsewhere, and the free plan may change its limits.
