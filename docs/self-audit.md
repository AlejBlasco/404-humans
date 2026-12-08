# Self-audit of repo-auditor

The target of [1.0.0](milestones/1.0.0.md) is a self-audit of type `library-cli`, with a model and code execution, with no P0 failure, no P0 check `not verified` and a score of 80 or more. **It is not met yet**, and this page says why. The checklist and its rules were not changed to raise the score.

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

## Earlier runs

- 7 December, commit `a5e1626`, with answers written by hand: 75 of 100, with five checks `not verified` for lack of evidence ([#25](https://github.com/AlejBlasco/404-humans/issues/25)).
- 6 December, commit `d0771fc`, without a model, `gitleaks` or Docker: 43 of 100, of a maximum of 54 in that mode.

## Next run

Once [#28](https://github.com/AlejBlasco/404-humans/issues/28) is resolved, in a new session as above.
