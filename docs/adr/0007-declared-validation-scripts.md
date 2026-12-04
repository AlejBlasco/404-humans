# ADR 0007: Documentation validation scripts declared in the auditor configuration

- **Status:** Accepted
- **Date:** 2026-12-04
- **Deciders:** repository maintainer

## Context

CI-3 asks a documentation repository (`kit-docs`) to validate links or format in its pull request workflow. The script recognises a closed list of known tools. A repository that validates with a script of its own would fail, although it does what the check asks.

## Constraints

- The audited repository cannot change how it is judged ([ADR 0001](0001-checklist-interpretation-rules.md)).
- The checklist, its weights and its priorities do not change.

## Options considered

### Option A: declare the script in the auditor configuration

- **Pros:** the auditor decides; each use is visible in the report.
- **Cons:** the auditor has to read the script before declaring it, and keep the entry up to date.

### Option B: a marker or file in the audited repository

- **Pros:** no work for the auditor.
- **Cons:** any repository could declare that an empty script validates.

## Decision

We will accept a validation script for CI-3 only when the auditor configuration declares it for that repository.

```yaml
validationScripts:
  - repository: owner/name
    command: scripts/check_kit.py
```

- It applies to `kit-docs` repositories only.
- CI-3 passes when a `run` or `uses` value of a pull request workflow contains the declared command.
- The report lists every declared script that was counted, under observations.

## Rationale

Option A keeps the rule that exceptions are granted by whoever audits, as secret scan exclusions already are ([ADR 0006](0006-auditor-configuration.md)).

## Consequences

### Positive

- Repositories with their own validation can pass CI-3.

### Negative

- The tool does not check what the declared script does.

## Risks

| Risk | Likelihood | Impact | Mitigation or early signal |
|---|---|---|---|
| A declared script stops validating anything | Medium | Low: CI-3 passes wrongly | The declaration appears in every report |

## Principles applied

- [P3. Trade-offs are explicit](https://github.com/AlejBlasco/tech-lead-playbook/blob/master/docs/principles.md#p3-trade-offs-are-explicit): the exception is written down and shown.

## Revisit triggers

- The same script is declared for 3 or more repositories: consider adding its tool to the closed list.
