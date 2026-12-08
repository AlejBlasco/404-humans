# Self-audit of repo-auditor

The target of [1.0.0](milestones/1.0.0.md) is a self-audit of type `library-cli`, with a model and code execution, with no P0 failure, no P0 check `not verified` and a score of 80 or more. **It is not met yet**, and this page says why. The checklist and its rules were not changed to raise the score.

## Run of 7 December 2026

Commit `a5e1626` on the branch of the self-audit item, before it was rebased, type `library-cli`, `--allow-code-execution`, an auditor configuration with the allowed addresses, on Windows with a running Docker.

The model was `claude-sonnet-5-5`, which wrote the answers from the evidence bundle by hand, in a session that had already worked on this repository. It was not a run through the skill in a new session, so it does not verify the skill, and its model results are not an independent judgement.

**Score: 75 of 100, partial.** No P0 failure and no rejected answer. Passed 23, failed 2, not verified 5, not applicable 6.

## What fails

| Check | Priority | Cause | Needs |
|---|---|---|---|
| DOC-5 | P1 | No topics | Nothing else: the topics were set after this run |
| GIT-3 | P2 | Some of the last 20 commits have no pull request and reference no issue | New commits that comply. 80 does not require it |

## What is not verified

| Check | Priority | Cause |
|---|---|---|
| SEC-4 | P0 | The bundle gave it no file |
| COD-3 | P2 | The bundle gave it no file |
| ARQ-3 | P1 | The bundle gave it only the README |
| COD-4 | P1 | The limit of files left out 5 files |
| PERF-1 | P1 | The limit of files left out 38 files |

All five are recorded in [#25](https://github.com/AlejBlasco/404-humans/issues/25). While SEC-4 receives no evidence, the target cannot be met.

## Run of 6 December 2026

Commit `d0771fc`, without a model, on Windows without `gitleaks` and without a running Docker: 43 of 100, partial and incomplete, of a maximum of 54 in that mode. TST-1 failed and SEC-1 was `not verified` for lack of a secret scanner, and DOC-5 failed because there was no license and no topics.

## Fixed in this item

COD-4, whose script part is new, reported an empty `catch` block that was inside a string with escaped quotes, in a test of this repository. It was a false positive of the check, and the check now ignores escaped quotes.

## Next run

Once #25 is resolved: audit with the skill, in a new session and with `--allow-code-execution`, then open an issue or write a limitation for every failure that remains.
