# [Feature]: Run the audited code in isolation

Not planned in a milestone ([ADR 0008](../../adr/0008-publish-before-1.0.0.md)).

## Problem

With `--allow-code-execution`, building and testing runs the audited code on the host without isolation, so only the maintainer's own repositories can be audited in full ([ADR 0002](../../adr/0002-cli-stack-and-architecture.md)).

## Desired outcome

COD-1, COD-2, TST-1, TST-4, SEC-3 and the build part of DOC-2 can run on a repository that is not trusted without giving its code access to the host.

## Acceptance criteria

- [ ] A decision record compares the options and states what is isolated: files, environment variables, credentials, network and resources
- [ ] The isolated code sees only a copy of the audited repository; no host credentials, user folders or container engine socket
- [ ] Restore can reach the package feeds; build and tests run without network
- [ ] A seeded repository that tries to read a host file, read a host variable and reach the network fails at all three
- [ ] Time, memory and process limits apply, and nothing is left running afterwards
- [ ] If isolation is not available, the checks are `not verified`; running without it needs a separate explicit choice
- [ ] The report says how the code was run
- [ ] On the reference repositories, results match the run without isolation or the differences are explained

## Estimate as a range

2 to 4 person-days, likely 3

## Assumptions

A Linux container, with an image pinned by digest, is enough for the .NET repositories to be audited. To be verified first.

## Risks and dependencies

Needs a container engine. Tests that start containers, and Windows-only projects, would become `not verified`. A container reduces the risk and does not remove it: the limits must be written down.

## Needs an ADR?

Yes
