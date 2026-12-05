# [Feature]: Skill and install scripts

## Problem

Agent tools do not know how to run an audit, and installing needs manual steps.

## Desired outcome

One install script adds the tool and its skill, and an audit can be started from the agent tool.

## Acceptance criteria

- [ ] A short `SKILL.md` in Agent Skills format tells the host agent how to run the audit and answer the model checks
- [ ] Repository, branch and type are confirmed before auditing
- [ ] The skill replies with the score, the number of P0 failures and the report path, in 5 lines at most, without repeating the report
- [ ] The skill asks for no preamble, summary or copied code, and sets an output limit per call where the tool allows it
- [ ] Nothing is created on GitHub without approval
- [ ] `install.ps1` and `install.sh` run `dotnet tool install` and copy the skill to the folder of each supported tool; folder paths are data
- [ ] No marketplace or vendor-specific command is needed
- [ ] Verified in Claude Code, as `/repo-auditor`, and in one tool that is not from Anthropic

## Estimate as a range

1 to 2 person-days, likely 1.5

## Assumptions

Both tools read skills in Agent Skills format. To be verified first.

## Risks and dependencies

Depends on item 2 and on access to the second tool. A tool can change where it reads skills from.

## Needs an ADR?

No
