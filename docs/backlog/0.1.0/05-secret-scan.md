# [Feature]: Secret scan with auditor exclusions

## Problem

A repository can hide results from its own secret scan.

## Desired outcome

SEC-1 scans all refs and applies only the exclusions of the auditor configuration.

## Acceptance criteria

- [x] A seeded fake secret is reported even when the repository excludes it with an ignore file, a configuration file or an inline comment
- [x] An exclusion without a reason is rejected
- [x] Applied exclusions are listed under observations
- [x] No output contains the secret value

## Estimate as a range

0.5 to 1 person-day

## Assumptions

`gitleaks` can be run so that it ignores repository settings; to be verified first.

## Risks and dependencies

If it cannot, the scan has to run on a copy without those files.

## Needs an ADR?

No
