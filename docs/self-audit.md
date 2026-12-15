# Self-audit of repo-auditor

The target of [1.0.0](milestones/1.0.0.md) is a self-audit of type `library-cli`, with a model and code execution, with no P0 failure, no P0 check `not verified` and a score of 80 or more. **The run of 10 December meets it.** The checklist and its rules were not changed to raise the score.

## Run of 8 December 2026

Commit `d01991f` on `master`, type `library-cli`, `--allow-code-execution`, an auditor configuration with the allowed addresses, on Windows with a running Docker. It was run through the skill in a new session of Claude Code, with `claude-sonnet-5-5`. The model is of the same family as the one that wrote much of the code.

**Score: 84 of 100, partial.** No P0 failure and no rejected answer. Passed 25, failed 3, not verified 2, not applicable 6. The score target is met. **The target is not**, because SEC-4, which is P0, is `not verified`.

| Check | Priority | Result | Cause | Follow-up |
|---|---|---|---|---|
| SEC-4 | P0 | not verified | The model could not decide | [#28](https://github.com/AlejBlasco/404-humans/issues/28) |
| DOC-3 | P1 | not verified | It received only the root README | It now receives the README of each component, whole |
| ARQ-3 | P1 | fail | The evals started processes outside `Tools/`, and the layout in the README left out folders | [#24](https://github.com/AlejBlasco/404-humans/issues/24), fixed in [#27](https://github.com/AlejBlasco/404-humans/pull/27), and the layout was completed |
| COD-4 | P1 | fail | A scanner container that could not be removed was not reported | The reason of the check now names it |
| GIT-3 | P2 | fail | Some of the last 20 commits have no pull request and reference no issue | Limitation: it passes once newer commits push them out of the window |

These fixes have not been audited again.

### Tokens

From `/cost` in the session, which ran only the audit. The tool does not measure them.

| Model | Input | Output | Cache read | Cache write |
|---|---|---|---|---|
| `claude-sonnet-5-5` | 18 | 10.3k | 580.5k | 169.7k |
| `claude-haiku-5-5` | 1.3k | 285 | 0 | 0 |

Estimated cost 0.84 USD, 1 min 14 s of model time, 21 min 38 s in total. The bundle was 311 KB.

## Run of 10 December 2026

Commit `7a25a6a` (the branch of the SEC-4 fix, before its merge), type `library-cli`, `--allow-code-execution`, an auditor configuration with the allowed addresses, on Windows with a running Docker. Two audits of the same branch: the evidence bundle, then the scoring of the answers. The tool was built from that branch, because the checklist is embedded in it. It was run through the skill in a session of Claude Code, with `claude-sonnet-5-5`, the same model family as the one that wrote much of the code.

**Score: 98 of 100, not partial.** No P0 failure and no check `not verified`. Passed 29, failed 1, not applicable 6. The target is met.

| Check | Priority | Result | Cause | Follow-up |
|---|---|---|---|---|
| GIT-3 | P2 | fail | Some of the last 20 commits have no pull request and reference no issue | Limitation: it passes once newer commits push them out of the window |

What changed since the run of 8 December:

- **SEC-4 passes.** A first run on `647f1fc` left it `not verified`: the lines of SEC-4 showed that the logs hold no sensitive data (`Application.cs:65` cleans the message) but not the defaults of the command. SEC-4 now also receives the files named `*Options*.cs` and `*Settings*.cs`, up to 80 lines each, so it sees that code execution is off by default (`AuditOptions.cs:34` and `:50`).
- That first run scored 96 of 100, partial, with SEC-4 as the only P0 not verified and GIT-3 failing.
- DOC-3 and COD-4, which failed or were not verified on 8 December, pass.

Limits of this result:

- The same model family judged the model checks and wrote much of the code. Agreement with the maintainer's manual evaluation is not measured.
- The answers of the second run reuse the judgement of the first run for the other checks. Their cited lines are the same in both commits, and the bundle of every other check did not change.
- For TST-3 the model saw negative tests for the checks, the answers, the score, the command and the secret scan, but only a cut part of the tests of the install scripts. For ARQ-2 it relied on project references and on namespaces that match folders.
- Tokens were not recorded in this run.

## Earlier runs

- 7 December, commit `a5e1626`, with answers written by hand: 75 of 100, with five checks `not verified` for lack of evidence ([#25](https://github.com/AlejBlasco/404-humans/issues/25)).
- 6 December, commit `d0771fc`, without a model, `gitleaks` or Docker: 43 of 100, of a maximum of 54 in that mode.

## Run on `master` after the fix

Commit `9703df6`, with the tool installed from that commit, `--allow-code-execution` and a running Docker, with `claude-sonnet-5-5`. **Score: 98 of 100, not partial.** No P0 failure and no check `not verified`: SEC-4 passes, and GIT-3 is the only failure. [#28](https://github.com/AlejBlasco/404-humans/issues/28) is closed. The bundle of every check was compared with the one of the 10 December run and the answers were kept, with the commit changed; the cited lines are the same.

## Run on `master` with a second model (10 December 2026)

Commit `c4c4d26`, `--allow-code-execution`, a running Docker, and the model checks judged by `gpt-6-luna` in Codex CLI 0.176.0 on a free ChatGPT plan, a model that is not from Anthropic. **Score: 98 of 100, not partial.** No P0 failure and no check `not verified`; the 12 model checks pass and GIT-3 is the only failure. The result is the same as with `claude-sonnet-5-5`.

How it ran: `repo-auditor` was started by hand to write the bundle and to score the answers. Codex only did the judging step, in a new session with its sandbox limited to a folder that held `bundle.json` and `answers.schema.json`. The skill is installed in Codex and is found there (`~/.codex/skills`).

The judging step used 465,941 input tokens (413,440 cached) and 5,019 output tokens (2,465 for reasoning), in 132 s, as reported by `codex exec --json`. Cost is not shown by the tool.

## Run from start to end in Codex (15 December 2026)

Commit `c4c4d26` on `master`, `--allow-code-execution`, a running Docker, the same auditor configuration, in a new session of Codex CLI 0.176.0 with `gpt-6-luna` and no sandbox, on a free ChatGPT plan. The skill ran the whole audit by itself: it started `repo-auditor`, wrote the answers and scored them. **Score: 98 of 100, not partial.** No P0 failure and no check `not verified`; the 12 model checks pass and GIT-3 is the only failure. The result is the same as with `claude-sonnet-5-5` and as in the step-by-step run above.

A first attempt in a session with the default sandbox could not reach GitHub, produced no bundle and no score, and was repeated without the sandbox. That attempt used 81,244 tokens and is not counted below.

Tokens of the session, from the session record of Codex (`~/.codex/sessions`): input 3,722,118 (3,636,555 cached), output 13,013 (4,855 for reasoning). The tool reports `0` for its own token fields, because it does not measure them. The audit tool took 677 s for its two runs, and the session lasted about 27 min. Cost is not shown by the tool.

Limits of this run:

- `gitleaks` and `npm` were not on the path; the secret scan ran in Docker.
- The model name in `results.json` (`GPT-6 (Codex)`) is what the model wrote. The name `gpt-6-luna` comes from the session record.
- It ran without a sandbox, with the approvals bypassed, on a repository of the maintainer.
- One run, not three, and the answers were not compared with a person's judgement.

Both models passing all 12 checks says the evidence is enough for both. It does not say that both judge well: the weakest judgements of the first run (TST-3, ARQ-2) were not checked by a person.

## Next run

After a change of the checklist, a script check, the bundle or the answer rules, or of the model, in a new session as above.
