# [Feature]: Report and issue proposal from templates

## Problem

Results are not useful until a person can read them and turn them into work.

## Desired outcome

A run writes `report.md` and drafts of one milestone and up to 8 issues.

## Acceptance criteria

- [ ] The report has summary, score per criterion, findings, not verified, observations and consumption
- [ ] The report is marked partial with `--no-llm` and incomplete when SEC-1 is not verified
- [ ] Issue drafts follow the playbook forms, P0 first, and P2 is only listed
- [ ] Nothing is created on GitHub

## Estimate as a range

0.5 to 1 person-day

## Assumptions

Fixed texts per check are enough to fill the form fields.

## Risks and dependencies

Templates must be kept in step with the playbook forms.

## Needs an ADR?

No
