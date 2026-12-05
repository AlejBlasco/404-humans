# [Feature]: Repeatable evals and metrics

## Problem

There is no evidence of how often the agent detects, misses or invents a finding, or of how stable its model checks are.

## Desired outcome

One command runs the evals and produces metrics that can be compared between versions, models and tools.

## Acceptance criteria

- [ ] Synthetic repositories with seeded faults and expected results cover the script and model checks
- [ ] Script checks match the expected results exactly, and this runs in the hosted pipeline
- [ ] Model checks run three times on the same commit, and with at least two models or tools, one of them not from Anthropic
- [ ] Metrics: detected, missed and false positives; checks that change between runs; agreement with the maintainer's manual evaluation; duration and cost per run; share of checks decided without a model; tokens per run, with output tokens apart
- [ ] Each model run of the evals records its tokens by model (input, output, cache read, cache creation and total), with no telemetry needed; `not available` when the tool does not expose them
- [ ] How tokens are attributed to one run is verified first and written down; the starting point is one audit per new session
- [ ] What a model says about its own use is never recorded; estimates from evidence size are labelled and stored apart
- [ ] A rise in output tokens between versions is reviewed and recorded
- [ ] The documentation says that a change of checklist, prompt or model requires running the evals again
- [ ] Results of the first full run are documented, including what could not be run

## Estimate as a range

2 to 4 person-days, likely 3

## Assumptions

Model runs are started by hand from the agent tool and their answers are recorded. The manual evaluation of the reference audit is reused. Tokens are noted by hand from what each tool shows or exports.

## Risks and dependencies

Depends on item 3. Tokens of the host tool may not be attributable to one run. Model runs cost money and time. Poor results can send checks back to items 1 and 2. The estimate was made when telemetry came first and has not been raised.

## Needs an ADR?

No
