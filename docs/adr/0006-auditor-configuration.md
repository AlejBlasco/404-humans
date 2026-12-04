# ADR 0006: Auditor configuration and secret scan exclusions

- **Status:** Proposed
- **Date:** 2026-12-04
- **Deciders:** repository maintainer

## Context

[ADR 0001](0001-checklist-interpretation-rules.md) says that only the auditor configuration can exclude a secret scan result. The first manual audit showed that exclusions are needed for false positives, and that decisions and limitations are often documented as sections inside `docs/` rather than in dedicated files.

## Constraints

- The audited repository cannot change how it is judged.
- Every exclusion must be visible in the report.
- The configuration holds personal data (allowed emails).

## Options considered

### Option A: one exclusion per finding, with a reason

- **Pros:** nothing else is silenced; each exception can be reviewed.
- **Cons:** the same value in several commits needs several entries.

### Option B: exclusions by path or pattern

- **Pros:** fewer entries.
- **Cons:** can silently cover a real secret added later.

## Decision

We will exclude secret scan results one by one, by fingerprint (commit, file, rule and line), each with a mandatory reason, and only after verifying that the result is a false positive. A real secret is never excluded: SEC-1 keeps failing and the secret must be rotated.

```yaml
allowedEmails:
  - owner@example.com
secretScan:
  exclusions:
    - repository: owner/name
      fingerprint: "<commit>:<file>:<rule>:<line>"
      reason: "Why this is not a secret and how it was checked"
```

The configuration is a file outside the audited repository, passed with `--config`, and is not committed here. The report lists every exclusion applied, with its reason, under observations.

For DEC-1 and DEC-3, decision and limitation headings inside `docs/` are accepted, as listed in the [design](../design/repo-auditor.md#closed-lists).

## Rationale

An exception that names one finding cannot grow on its own. Accepting headings matches how repositories document decisions without lowering the requirement that something is written.

## Consequences

### Positive

- The report shows exactly what was ignored and why.

### Negative

- Rewritten history changes fingerprints and the exclusions must be redone.
- A heading is enough to pass DEC-1 and DEC-3, whatever the text under it says.

## Risks

| Risk | Likelihood | Impact | Mitigation or early signal |
|---|---|---|---|
| A real secret is excluded by mistake | Low | High | The reason must say how it was checked; exclusions appear in every report |

## Principles applied

- [P3. Trade-offs are explicit](https://github.com/AlejBlasco/tech-lead-playbook/blob/master/docs/principles.md#p3-trade-offs-are-explicit): exceptions are written down with their reason.

## Revisit triggers

- One repository needs more than 20 exclusions.
