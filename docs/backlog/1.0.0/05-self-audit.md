# [Feature]: Pass the self-audit

## Problem

The repository does not yet meet the bar it applies to others. A baseline on commit `c70ea5c` (2026-12-05), without a model, code execution, auditor configuration or `gitleaks` on the path, scored 29 of 100, with a maximum of 36 in that mode. It reported DOC-5 (no license, no topics) and GIT-3 as failures.

## Desired outcome

An audit of this repository as `library-cli` has no P0 failure and scores 80 or more.

## Acceptance criteria

- [ ] The run uses a model, `--allow-code-execution` and an auditor configuration with the allowed addresses
- [ ] No P0 check fails or is `not verified`
- [ ] The score is 80 or more
- [ ] Changes go through a pull request or reference an issue
- [ ] Every remaining failure has an issue or a written limitation
- [ ] The checklist and the rules are not changed to raise the score

## Estimate as a range

1 to 2.5 person-days, likely 1.5

## Assumptions

Model checks find only faults that can be fixed within this range.

## Risks and dependencies

Depends on items 2 and 3, and on the license, description and topics set in [0.2.0](../0.2.0/01-publication.md). GIT-3 passes only when the last 20 non-merge commits comply; 80 does not require it.

## Needs an ADR?

No
