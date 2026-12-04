<!--
How to use: copy this file to .github/pull_request_template.md in your repository and GitHub will pre-fill every new pull request with it.
Small project (one or two developers)? Delete the "Definition of done" and "High / Critical only" sections and keep the rest.
Each comment under a heading says why the field exists. Delete the comments in your copy if you like.
Source and background: https://github.com/AlejBlasco/tech-lead-playbook/blob/master/docs/definition-of-done.md
-->

## What changed

<!-- Why: a reviewer needs to know what they are looking at before reading the diff. One or two sentences about behaviour, not a list of files. -->

## Why

<!-- Why: code without a reason cannot be reviewed against anything. Link the ticket, the incident or the ADR behind the change. -->

## How it was tested

<!-- Why: it separates "I ran it and saw it work" from "it compiles". Say what you ran and which automated tests cover the risky parts. "Not tested" is a valid answer if you say why. -->

## Risk level

<!-- Why: risk decides how much review and testing this change needs, so the reviewer does not have to guess. Pick one. Examples for each level: https://github.com/AlejBlasco/tech-lead-playbook/blob/master/docs/definition-of-done.md#adapting-it-to-risk -->

- [ ] Low
- [ ] Normal
- [ ] High
- [ ] Critical

## Definition of done

<!-- Why: a checklist in front of the author at the moment of merging catches what a wiki page does not. This is the default list from https://github.com/AlejBlasco/tech-lead-playbook/blob/master/docs/definition-of-done.md. Small projects: delete this whole section. -->

- [ ] It does what the ticket asked, and I have seen it work (run it, not just compile it).
- [ ] Tests cover the risky parts of the change (money, state transitions, personal data, failure paths).
- [ ] The build is green: compilation, analysers, tests.
- [ ] A peer has reviewed it and every **blocking** comment is resolved.
- [ ] Nothing sensitive leaks: no personal data or secrets in logs, URLs, exceptions or test data.
- [ ] Failure is visible: errors are logged with enough context to diagnose, and no path fails silently.
- [ ] It can be released and, if needed, undone: migrations run forwards on a copy of production data, and there is a rollback or a feature flag for anything not trivially reversible.
- [ ] Docs follow the code: this description says what and why, an ADR exists for any hard-to-reverse decision, and user-facing or operational changes are noted for support.

## High / Critical only

<!-- Why: extra care for the changes that can hurt most, without adding noise to the rest. Keep this section only if the risk level above is High or Critical. Delete it otherwise. -->

- [ ] Tests for failure paths and idempotency.
- [ ] A second reviewer.
- [ ] Rollback plan: <!-- a link or a few lines -->
- [ ] Manual check against the provider's sandbox (if the change touches payments or another external service).
- [ ] Load check (if on a hot path).
- [ ] **Critical only:** design discussed before coding, deploy outside peak hours, someone watching monitoring for the first hours.

## Notes for the reviewer

<!-- Why: tells the reviewer where to look first and what you are unsure about, so the review goes where it is most useful. Optional: delete if empty. -->
