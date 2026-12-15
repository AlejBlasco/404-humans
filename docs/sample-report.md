> **Sample report.** The output of `repo-auditor` on this repository at commit `c4c4d26`, as `library-cli`, with `--allow-code-execution`. The model checks were judged by `gpt-6-luna` in Codex CLI, started from the skill. The tool wrote the file below and it is not edited. How the run went, with its limits, is in the [self-audit](self-audit.md). Tokens show as not available because the tool does not measure them: the session record of Codex gives them.

# Repository audit

## Summary

- Repository: `https://github.com/AlejBlasco/404-humans`
- Branch and commit: `master` at `c4c4d2606a085eafb8c97ccc88791bf81a1e4bba`
- Type: library-cli
- Model: `GPT-6 (Codex)`. Its answers were validated by the tool and it could not change script checks.
- **Score: 98/100.**
- Passed: 29
- Failed: 1
- Not applicable: 6
- Not verified: 0
- P0 failures: 0

## Score per criterion

| Criterion | Weight | Passed / applicable | Score |
|---|---|---|---|
| ARQ Architecture and design | 15 | 3 / 3 | 15 |
| COD Code quality | 15 | 4 / 4 | 15 |
| TST Testing | 15 | 4 / 4 | 15 |
| DEC Maturity and decisions | 10 | 3 / 3 | 10 |
| SEC Security | 10 | 4 / 4 | 10 |
| CI CI/CD | 10 | 4 / 4 | 10 |
| DOC Documentation | 10 | 4 / 4 | 10 |
| PERF Performance and scalability | 5 | 1 / 1 | 5 |
| GIT History and collaboration | 5 | 2 / 3 | 3.33 |

## Findings

### GIT-3 (P2): Recent changes go through pull requests or linked issues

- `commit c70ea5c`: `no pull request and no issue reference`

## Not verified

These checks count as not passed and create no issue.

| Check | Priority | Reason |
|---|---|---|

## Observations

- `GitHub data refers to AlejBlasco/404-humans.`
- The audited code was built and run on this machine without isolation.

## Consumption

- Duration: 677.4 seconds
- Model tokens: not available. The tool does not measure them.
- Checklist version: 1
- Operating system: `Microsoft Windows 10.0.26300`
- docker: `Docker version 29.9.3, build 5457199`
- dotnet: `10.0.400`
- gh: `gh version 2.95.0 (2026-06-17)`
- git: `git version 2.43.0.windows.1`
- gitleaks: `not available`
- npm: `not available`
