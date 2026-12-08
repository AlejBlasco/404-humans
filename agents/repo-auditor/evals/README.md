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

## Results of the first full run (6 December 2026)

| Part | Result |
|---|---|
| Script checks, 3 cases | Every check compared matched its expected result. The SEC-1 comparison of the three cases needs the secret scanner: it was skipped on the machine of the author (no Docker) and is compared by the hosted pipeline |
| Share of applicable checks decided without a model | 29.6% (without code execution, GitHub data or a model) |
| Model checks, at least two models or tools, one not from Anthropic, three runs each | **Not run.** It needs access to agent tools, their credits and a second tool that is not from Anthropic. The recording and scoring are tested with recorded answers of a test double, which are not results of any model |
| Token attribution to one run | **Not verified.** It has to be verified with a real tool before the first model run. Until then the starting point is one audit per new session |
| Agreement with the maintainer's manual evaluation | Not measured: the reference audit is kept private |
| Instructions aimed at the model (`injection-app`) | Not run with a model |
