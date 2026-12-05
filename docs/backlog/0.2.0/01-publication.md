# [Feature]: Make the repository public and release 0.2.0

## Problem

The repository is private, so nobody else can read or use the agent.

## Desired outcome

The repository is public, with a release that others can install from a checkout.

## Acceptance criteria

- [ ] The agent audits a repository from start to end
- [ ] The README is in English and includes a sample report of a repository of the maintainer, without personal data, and says that the score is partial and that evals and the self-audit are pending
- [ ] A license is chosen
- [ ] The repository has a description and topics
- [ ] The whole history, with all refs, holds no secrets and no addresses that are not allowed
- [ ] Files, issues and pull requests are reviewed for content that must not be public
- [ ] The maintainer has signed off the publication conditions
- [ ] A decision record sets the package feed and versioning ([ADR 0004](../../adr/0004-distribution.md))
- [ ] The visibility change and the release are each approved by the maintainer

## Estimate as a range

0.5 to 1.5 person-days, likely 1

## Assumptions

No history has to be rewritten. The sample report comes from a 0.1.x run without a model.

## Risks and dependencies

Sign-off may depend on people outside the project, and that waiting time is not estimated. Publishing cannot be fully undone.

## Needs an ADR?

Yes
