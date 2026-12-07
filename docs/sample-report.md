# Repository audit

## Summary

- Repository: `https://github.com/AlejBlasco/404-humans`
- Branch and commit: `master` at `44abe114a8494b0b38e9285738f69c977cbd4177`
- Type: library-cli
- **Score: 29/100, partial:** no model was used, so model checks count as not passed. The maximum reachable in this mode (no model, no code execution) is 36/100.
- **Incomplete:** SEC-1 (secret scan) could not be verified.
- Passed: 10
- Failed: 2
- Not applicable: 6
- Not verified: 18
- P0 failures: 0

## Score per criterion

| Criterion | Weight | Passed / applicable | Score |
|---|---|---|---|
| ARQ Architecture and design | 15 | 1 / 3 | 5 |
| COD Code quality | 15 | 0 / 4 | 0 |
| TST Testing | 15 | 0 / 4 | 0 |
| DEC Maturity and decisions | 10 | 2 / 3 | 6.67 |
| SEC Security | 10 | 1 / 4 | 2.5 |
| CI CI/CD | 10 | 4 / 4 | 10 |
| DOC Documentation | 10 | 0 / 4 | 0 |
| PERF Performance and scalability | 5 | 0 / 1 | 0 |
| GIT History and collaboration | 5 | 2 / 3 | 3.33 |

## Findings

### DOC-5 (P1): The repository has a license, a description and topics

- `github.com/AlejBlasco/404-humans`: `no license`
- `github.com/AlejBlasco/404-humans`: `no topics`

### GIT-3 (P2): Recent changes go through pull requests or linked issues

- `commit c70ea5c`: `no pull request and no issue reference`
- `commit 414052e`: `no pull request and no issue reference`
- `commit 28b1d60`: `no pull request and no issue reference`
- `commit fa2f568`: `no pull request and no issue reference`
- `commit c0ddac9`: `no pull request and no issue reference`
- `commit 98981b9`: `no pull request and no issue reference`
- `commit 3661b12`: `no pull request and no issue reference`
- `commit 40e5fc3`: `no pull request and no issue reference`
- `commit 5deb26e`: `no pull request and no issue reference`
- `commit 62dac83`: `no pull request and no issue reference`
- `commit 7e2f8fb`: `no pull request and no issue reference`
- `commit 55bc7ec`: `no pull request and no issue reference`
- `commit 9cfd90b`: `no pull request and no issue reference`
- `commit 5896123`: `no pull request and no issue reference`
- `commit 632485d`: `no pull request and no issue reference`
- `commit 6203bcd`: `no pull request and no issue reference`

## Not verified

These checks count as not passed and create no issue.

| Check | Priority | Reason |
|---|---|---|
| ARQ-2 | P1 | `No cycles among 2 projects. Declared layers need a model.` |
| ARQ-3 | P1 | `Needs a model.` |
| COD-1 | P1 | `Needs --allow-code-execution, which builds and runs the audited code.` |
| COD-2 | P1 | `Needs --allow-code-execution, which builds and runs the audited code.` |
| COD-3 | P2 | `No commented-out blocks or unlinked markers found. Dead files need a model.` |
| COD-4 | P1 | `Needs a model.` |
| TST-1 | P0 | `Needs --allow-code-execution, which builds and runs the audited code.` |
| TST-2 | P1 | `Needs a model.` |
| TST-3 | P1 | `Needs a model.` |
| TST-4 | P1 | `Needs --allow-code-execution, which builds and runs the audited code.` |
| DEC-2 | P1 | `Needs a model.` |
| SEC-1 | P0 | `Neither gitleaks nor a running Docker is available.` |
| SEC-3 | P0 | `Needs --allow-code-execution, which builds and runs the audited code.` |
| SEC-4 | P0 | `Needs a model.` |
| DOC-1 | P1 | `Needs a model.` |
| DOC-2 | P0 | `Cited paths exist. Needs --allow-code-execution, which builds and runs the audited code.` |
| DOC-3 | P1 | `Needs a model.` |
| PERF-1 | P1 | `Needs a model.` |

## Observations

- `GitHub data refers to AlejBlasco/404-humans.`

## Consumption

- Duration: 20.4 seconds
- Model tokens: 0
- Checklist version: 1
- Operating system: `Microsoft Windows 10.0.26300`
- docker: `Docker version 29.9.3, build 5457199`
- dotnet: `10.0.400`
- gh: `gh version 2.95.0 (2026-06-17)`
- git: `git version 2.43.0.windows.1`
- gitleaks: `not available`
- npm: `not available`
