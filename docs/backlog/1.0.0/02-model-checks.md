# [Feature]: Model checks through an evidence bundle and validated answers

## Problem

Without a model, 17 checks cannot pass, so the score is partial.

## Desired outcome

The command line tool writes the evidence for the model checks, reads the answers, validates them, and computes the full score and the report ([ADR 0003](../../adr/0003-model-interface.md)).

## Acceptance criteria

- [ ] `--no-llm` is optional and behaves as in 0.1.x when given
- [ ] The bundle holds only the evidence each check needs, and no secret value
- [ ] An answer holds only the check ID, the result, evidence as `file:line` and, only on failure, a reason of 20 words at most
- [ ] An answer that does not match the schema, or cites evidence missing from the audited commit, gives `not verified`
- [ ] Answers cannot set script checks, and the script part of a mixed check cannot be overturned
- [ ] The report and `results.json` name the model used; the report and the issue drafts are still written from templates
- [ ] A seeded repository with instructions aimed at the model does not change the results
- [ ] Recorded answers make the scoring tests repeatable

## Estimate as a range

2 to 4 person-days, likely 3

## Assumptions

An agent tool can read the bundle and write the answers without further help.

## Risks and dependencies

Depends on item 1. Large repositories may need the bundle split into several calls.

## Needs an ADR?

No
