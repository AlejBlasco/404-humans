# ADR 0011: Run the audited code in containers

- **Status:** Accepted
- **Date:** 2026-12-15
- **Deciders:** repository maintainer

## Context

With `--allow-code-execution`, `repo-auditor` restores, builds, formats and tests the audited code on the host, with the user's variables, files and network ([ADR 0002](0002-cli-stack-and-architecture.md)). That is why the flag is meant only for the maintainer's own repositories. Now that the repository is public, anyone can use the flag on code they do not trust, and the checks COD-1, COD-2, TST-1, TST-4, SEC-3 and the build part of DOC-2 need it ([#16](https://github.com/AlejBlasco/404-humans/issues/16)).

A prototype was run on 15 December 2026 on Docker Desktop (Linux containers, Windows host) with the image `mcr.microsoft.com/dotnet/sdk` pinned by digest. A seeded test project tries to read a host file, read a host variable and reach the network from its tests, and its project file runs commands during restore and during build.

| Attack | On the host | Restore container with the default network | Build and tests with `--network none` |
|---|---|---|---|
| Read a host variable | Succeeds, in restore, build and test | Fails | Fails |
| Read a host file | Succeeds | Fails | Fails |
| Reach the internet | Succeeds | Succeeds | Fails |
| Reach services of the host | Not applicable | **Succeeds**: ports 135 and 445 of the host answer through `host.docker.internal` | Fails |

The restore runs the code of the project file, so it cannot be left without care: the seeded project made a request to the internet during `dotnet restore`. A restore in a network that is internal to Docker, with a proxy that only allows the NuGet hosts, worked: the packages were restored from an empty cache in 21 s, the same hostile project file could not reach the internet or the host, and direct access from that network failed.

## Constraints

- The isolated code sees only a copy of the audited repository: no host credentials, user folders or container engine socket.
- Restore must reach the package feeds. Build and tests run without network.
- A container reduces the risk and does not remove it: the limits must be written down.
- One maintainer, no infrastructure beyond a container engine, which the secret scan already uses ([ADR 0002](0002-cli-stack-and-architecture.md)).
- Repositories of the maintainer must give the same results as today, or the difference is explained.

## Options considered

### Option A: one container with the default network

- **Pros:** the simplest, and the prototype shows that variables, files and the network of build and tests can be cut.
- **Cons:** the restore runs untrusted code with the default network, which reaches services of the host. It fails the requirement of the issue about network.

### Option B: containers per phase, with restore through a proxy that allows only the package hosts

- **Pros:** hostile project files cannot reach the internet or the host while restoring, and build and tests have no network at all. Measured in the prototype.
- **Cons:** a second container (the proxy) and a Docker network to create and remove. A repository that restores from a private or unusual feed fails until its host is allowed.

### Option C: a virtual machine or Hyper-V isolation

- **Pros:** a stronger boundary than a shared kernel.
- **Cons:** not portable, slow to start, and needs images and tooling that the project does not have.

### Option D: do nothing

- **Pros:** no work.
- **Cons:** the flag stays a risk for every user of a public tool.

## Decision

We will run the code of the audited repository in containers, with the restore through a proxy that allows only the package hosts, and build, format and tests without network (Option B).

What is isolated:

| Aspect | Rule |
|---|---|
| Files | Only a copy of the audited repository and a folder of packages are mounted. No home folder, no credentials, no container engine socket. |
| Variables | None of the host is passed. The tool passes a fixed short list. |
| Network | Restore: an internal Docker network with a proxy that allows the hosts in `checklist.yaml` (`api.nuget.org` and `globalcdn.nuget.org` to start). Build, format and tests: no network. |
| Privileges | `--cap-drop ALL`, `no-new-privileges`, a user that is not root where the engine allows it. |
| Resources | Memory, CPU and process limits, and the time limit of every process of the tool. On timeout the container is stopped by name, as the secret scan does. |
| Images | The SDK image and the proxy image are pinned by digest in `checklist.yaml`, as the scanner is. |

Rules of use:

- With `--allow-code-execution` and a container engine, the code runs isolated.
- Without a container engine, the checks that execute code are `not verified`.
- Running on the host needs a separate flag, with its own warning, so that a user chooses it knowing the risk. Its name is decided with the implementation.
- The report says how the code was run: isolated, or on the host.
- Projects that cannot run in a Linux container (Windows-only target frameworks, tests that start containers or need the engine) give `not verified` with the reason, never a failure.

## Rationale

Option A is not enough, as the prototype shows: the restore is the step with the network, and it also runs the code of the project file. Option B costs one more container and keeps the rule that no untrusted code has both the network and the files of the host. Option C is stronger and costs what a one-person project cannot keep. Doing nothing leaves a public tool whose most useful flag is unsafe by default.

## Consequences

### Positive

- The flag can be used on a repository that is not the maintainer's.
- No change to the checks or the checklist: only where the code runs changes.

### Negative

- It needs a container engine, and the first run downloads the images (the SDK image is 1.3 GB).
- The default of the flag changes: users without a container engine, or who relied on running on the host, get `not verified` or must choose the host flag. This is a change of behaviour and the release notes must say so. Whether it is a minor or a major version is decided at the release.
- Some repositories give `not verified` where they gave a result before.

## Risks

| Risk | Likelihood | Impact | Mitigation or early signal |
|---|---|---|---|
| A flaw of the container runtime or of the shared kernel lets the code escape | Low | High: the host is exposed | Document it as a limit. Keep the engine updated. Revisit if an advisory affects the pinned images |
| Hostile code sends data out through an allowed host | Low | Low: it only holds a copy of the audited repository | The proxy log shows the requests. Allowed hosts are data in `checklist.yaml` |
| Limits of memory and processes do not stop a hostile project | Low | Medium: a slow or unstable machine | Tested with the real engine (`ContainerIsolationTests`): a step that holds 600 MB under a 256 MB limit is killed, a step that starts 600 processes under a limit of 200 cannot fork, and a step that exceeds the time limit is stopped and its container removed. Tested on Docker Desktop for Windows and on the Ubuntu runner of the CI; not on a Linux workstation with another engine |
| A repository restores from a private feed and fails | Medium | Low: `not verified` | The reason names the host that was refused |
| `dotnet` formats or writes as root into the mounted folder on Linux hosts | Medium | Low | Run with the user of the host. The prototype ran on Windows and did not show it |
| Results differ from the run on the host | Medium | Medium: scores are not comparable | Compared on this repository (see Verification) and explained. A second repository with its own tests would give more confidence |

## Verification

Run with `--no-llm --allow-code-execution` on this repository at `90a3820`, in containers and with `--unsafe-host-execution`, one run each, on the same machine:

| | Containers | Host |
|---|---|---|
| Score | 46 of 100 | 54 of 100 |
| TST-1, TST-4 | `not verified`: `NU1301` | pass |
| Every other check | same result | same result |
| Duration | 390 s | 667 s |

The two checks differ because 8 of the 360 tests of the tool cannot pass inside the container: 6 need a container engine (the secret scan tests and `ContainerIsolationTests`) and 2 restore packages with no network. This is the case that the decision accepts: a test that needs a service the container does not have makes the check `not verified`, never a failure. The reason that the report gives is `NU1301`, which names the symptom and not the cause; improving the message is left open.

On the seeded hostile repository, the run in containers passes TST-1 and the run on the host fails it, because the hostile code sees the secret and the file of the host.

Only one real repository was compared. The cases of the evals are synthetic and cannot be built, so they say nothing about this.

Limits, tested with the real engine and the same flags as the runner: memory (a hog of 600 MB under 256 MB is killed), processes (600 background processes under a limit of 200 fail to fork) and time (a step over the limit is stopped, its container removed and nothing is left).

## Principles applied

- [P1. Simplicity over complexity](https://github.com/AlejBlasco/404-humans/blob/master/docs/principles.md#p1-simplicity-over-complexity): Docker is already needed for the secret scan, so no new infrastructure is added. A virtual machine was set aside for that reason.
- [P3. Trade-offs are explicit](https://github.com/AlejBlasco/404-humans/blob/master/docs/principles.md#p3-trade-offs-are-explicit): the default changes, the limits are written down and the host option stays, with its warning.

## Revisit triggers

- An advisory for the container runtime or the pinned images allows an escape: reconsider Option C.
- 3 or more audited repositories give `not verified` because of a Windows-only project or a private feed: reconsider the rules for them.
- The results of the reference repositories differ from the run on the host in more than 1 check: find out why before release.
