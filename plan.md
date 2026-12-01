# Agentry - Plan

## Status

Overview of the broader architecture. This document names the layers,
responsibilities and longer-term questions. Options remain **candidates**
unless explicitly agreed. The refined orchestration direction and remaining
implementation decisions are in
[docs/orchestration/README.md](docs/orchestration/README.md).

The current focus is **Agentry.Orchestration**, one reusable library for
workflow authoring, agent configuration, a workflow catalog and live
execution tracking, backed internally by Microsoft Agent Framework (MAF).
Start with an Agentry code API and the default software-development
workflow; YAML construction belongs in the same library later.

Sprint 1 remains open. Its revised backlog retains real engine execution and
live workflow/agent visualization as acceptance requirements. The proposed
sequence and progress are in [sprint.md](sprint.md). The user authorized
starting Sprint 1; S1-03 is reviewing the concrete setup and contracts.
The initial .NET 10 library/test setup is approved with MAF Workflows 1.28.0
and MSTest. This does not implicitly approve public API contracts, host/UI,
storage or provider choices.

The subsequently approved first-workflow slice is implemented: Dev -> Test ->
Validate through Agentry's builder and native MAF, declared rework edges,
three development cycles by default and serializable attempt data for a new
run later. The separately approved dogfooding setup now adds default coding
role presets, a native Copilot-backed HTTP runtime and an Aspire AppHost.
Each run uses one pinned branch/worktree, with execution explicitly opt-in.
Controlled tests and actual host startup/auth checks pass; no live model run,
catalog or active-agent UI acceptance is claimed. See the layer README for
configuration, trigger instructions and the trusted-local/no-OS-sandbox limit.
The first authorized, bounded S1-06 catalog submission failed before model
inference because restricted Copilot mode required an explicit private state
directory. That startup configuration is now regression-tested; no live retry
completed the catalog. A second attempt failed because the SDK inherited the
interactive CLI path and started an incompatible runtime. SDK 1.0.34 now
selects its bundled runtime explicitly and passes a startup-only handshake.
The actual host client now reports authenticated with the existing local account
in a startup-only check; live execution remains unverified. No successful catalog implementation
or live-agent acceptance is claimed.

The repository layout is agreed: production projects under src, tests under
tests, technical documentation under docs and Copilot instructions under
.github. [Copilot instructions](.github/copilot-instructions.md) define
SOLID, Clean C#, security and test conventions.
Concrete projects and dependencies still require approval.

Input connectors remain deferred. The sections below describe the broader
architecture, not permission to implement all layers.

## Idea

Agentry is a local **agent factory**: a framework that turns a stream of
incoming work into results produced by teams of agents, running in parallel,
in isolated environments, with verification and human approval where it
matters.

```text
Input streams  ──▶  Orchestration  ──▶  Execution  ──▶  Outputs
(backlog, queue,    (plan, route,       (sandboxed      (branch, PR,
 webhook, folder)    run workflows)      agent runs)     report, message)
```

Today this loop can be run by hand with Copilot or Claude, but it does not
scale. There is one agent and one session, and the human still decomposes the
work, hands it off, verifies it and integrates it. Agentry automates that loop.

Building software is the first use case, not the only one. The same shape
fits other work: triaging support tickets, producing documents or research
reports, migrating data, or reviewing incoming changes.

## First use case: a local software factory

A flood of items (features, bugs, tasks) arrives for one project. Each item
gets its own pipeline of developer, tester and reviewer agents. Many items run
in parallel on the local machine, each in its own workspace and sandbox. An
integration step merges the finished items into the project.

```text
items ──▶ intake ──▶ ┌ item 1: dev ─▶ test ─▶ review ┐
                     ├ item 2: dev ─▶ test ─▶ review ├──▶ integration ──▶ project
                     └ item N: ...                    ┘
```

This scenario is the proof that the layers work together. Use-case-specific
parts (roles, steps, merge policy) live in its definition, not in the core.

## Principles

- **Layered and replaceable.** Layers talk only through contracts. Any layer's
  implementation can change without changing the others.
- **Event-driven.** Work starts from events and progress is published as
  events. Nothing depends on a human driving one session.
- **Agents own their work.** Orchestration decides what runs, in what order,
  and within which limits. Agents decide how to do their task and which tools
  to use. Orchestration does not script their reasoning.
- **Bounded by default.** Every run has explicit limits: files, network,
  tools, secrets, time and budget.
- **Observable.** Every item can be followed live and reviewed afterwards.
- **Hosting-independent core.** The core runs in a console app, a test or any
  host. Aspire is one way to run it, not a dependency of the core.

## Layers

```text
┌──────────────────────────────────────────────────────────────────┐
│ 1. Intake          sources ─▶ normalize ─▶ work items            │
├──────────────────────────────────────────────────────────────────┤
│ 2. Orchestration   item handling / planning ─▶ workflow runs     │
├──────────────────────────────────────────────────────────────────┤
│ 3. Execution       sandbox + workspace + agent runtime per run   │
├──────────────────────────────────────────────────────────────────┤
│ 4. Outputs         integration and sinks                         │
└──────────────────────────────────────────────────────────────────┘
  Cross-cutting: run events, observability, control, viewer/designer
```

### 1. Intake: input streams

Deferred. No source connector, broker or delivery model is needed for the
initial orchestration work.

Similar to inputs in the ELK stack: many kinds of source, one normalized
stream of work.

Responsibilities:

- Connect to sources by **pulling** (polling a backlog) or being **pushed**
  to (subscribing to a queue, receiving webhooks).
- Normalize each source's payload into a **work item**.
- Deduplicate, acknowledge and make processing idempotent.
- Apply backpressure when orchestration is at capacity, without losing
  items.
- Filter and route: which items are accepted, and which definition handles
  them.
- Treat content as untrusted input. Item text can carry prompt injection.

Candidate sources: local folder, GitHub or Azure DevOps backlog, Jira,
RabbitMQ, Kafka, Azure Service Bus, webhooks, schedules, manual commands from
a console or Discord.

Open questions:

- Delivery guarantees: at-least-once with idempotent handling, or something
  stronger?
- How an update to an item already in progress is handled (edited issue, new
  comment).
- Who is allowed to submit work, and how trust is attached to an item.

### 2. Orchestration

The current implementation focus is one reusable library, not a console
experiment or a new graph execution engine. It encapsulates workflow
construction and runtime integration while keeping provider connections,
process hosting and transport/UI adapters outside the core.

"Execution engine" here means MAF's workflow/agent execution capabilities.
The execution infrastructure in layer 3 means workspace and sandbox
provisioning. They are different responsibilities; neither requires a
separate deployed application merely because it has a name.

#### 2a. Workflow authoring and agent configuration

- A public Agentry code API declares workflow steps, connections, result
  handoffs and conditional rework without exposing native MAF graph wiring.
- MAF constructs and executes the native graph internally; Agentry does not
  duplicate its scheduler, routing or tool loop.
- A step accepts an existing `AIAgent`, or Agentry builds one from an
  `IChatClient`, instructions and tools. Both modes can coexist in a workflow.
- Agent/client/session ownership must be explicit, with no accidental
  conversation sharing or assumed concurrency safety.
- The default develop -> test -> validate workflow is a consumer of the same
  public path, not a special execution model in the core.
- YAML/config authoring later feeds this construction path inside the same
  library. A visual designer or AI generator may follow; neither is needed
  to validate the initial code-first API.

The exact fluent methods, type contracts and supported graph vocabulary
remain design work. Start with features needed by the reference workflow,
not every graph pattern the underlying framework can express.

#### 2b. Catalog and workflow selection

Register multiple definitions and expose their identities, descriptions and
input contracts for discovery. Registration does not start execution.

A direct caller selects a workflow first. Future planners and event
integrations consume the same catalog and execution entry point. Triage,
prioritization, decomposition and source-specific routing are deferred;
they must not be hidden inside registration.

Definition identity, duplicate registration and future versioning need
explicit rules. An active run must remain associated with the definition
that actually started it.

#### 2c. Run and agent tracking

Maintain the distinction between a registered definition, one workflow run,
a step execution and an agent invocation. Several runs can share a
definition, and loops can execute the same step repeatedly.

Track actual starts, active steps/agents and meaningful outcomes from engine
events and invocation boundaries. An external agent with opaque internals
still has a known in-progress invocation while Agentry awaits its call.
Internal token/tool telemetry is additional detail, not a prerequisite for
showing that invocation as running.

Expose current-state queries and live correlated events. The UI needs both
to display multiple runs and their active agents, not merely a static graph
or disconnected traces. Viewer disconnects must not cancel execution.

Propagate cancellation and bounded execution limits. A cancellation request
is not confirmation that an external agent stopped. Keep business rejection,
dependency failure, timeout and cancellation distinct.

#### 2d. Runtime host, visibility and future hardening

A separate host starts the application, configures providers and owns
transport/UI integration. The library remains usable from tests and other
hosts without depending on Aspire or a particular dashboard.

Choose and verify the host and live UI integration before implementing them.
Sprint 1 retains actual workflow/agent execution visualization; a custom
designer is a separate, later capability.

Persistence, restart recovery, multi-host ownership and high-scale operation
are not consequences of exposing a live run inventory. They need explicit
requirements and validation. The earlier MAF experiment verified compatible
cross-process checkpoint resumption, not durable scheduling or safe replay
of an interrupted agent/tool call. See the layer README for the bounded
historical evidence.

### 3. Execution infrastructure: sandboxed runs

Gives each workflow run, or each step, an environment to work in.

Responsibilities:

- **Workspace:** the files a run sees (a branch or worktree, a clean clone, a
  read-only view, a document folder).
- **Isolation:** the process or machine boundary around the agent.
- **Network policy:** default deny, with allowed destinations.
- **Tools:** allowed tools and MCP servers per role.
- **Secrets:** which credentials a role receives, injected at start.
- **Quotas:** CPU, memory, time and request budgets.
- **Runtime dependencies:** services the work needs, such as an isolated
  database or a copy of the target app for tests.
- **Lifecycle:** lease, start, observe, collect artifacts, tear down.

Candidate isolation levels:

| Level | Candidates | Isolation |
| --- | --- | --- |
| Process | Local process with a tool policy | None. Development only |
| Container | Docker or Podman, mounted workspace, egress proxy | Medium |
| Micro-VM | Hyperlight (MAF), Firecracker, Hyper-V, Windows Sandbox | Strong |
| Remote | E2B, Daytona, Codespaces, dev containers | Provider-dependent |

Candidate agent runtimes: Copilot CLI sessions (ACP or SDK), MAF agents
(including `Microsoft.Agents.AI.GitHub.Copilot`), other CLIs (Claude Code,
Codex) and other model providers.

Aspire is a candidate for this layer and for hosting Agentry's own services.
Its resource model is fixed when the AppHost starts, so per-run sandboxes
must be created at runtime. That could mean using Aspire as a host, adding an
Aspire extension, or contributing upstream. It needs a dedicated
investigation of the Aspire source.

Open questions:

- Is isolation applied per run or per step? Does a tester share the
  developer's sandbox?
- How network egress is enforced on Windows with Docker Desktop.
- Workspace mount performance on Windows.

### 4. Outputs: integration and sinks

The mirror of intake: deliver results.

- **Integration:** combine parallel results into the target. For code, this
  means merging branches, resolving conflicts, re-validating, or sending the
  item back. Candidates: an integrator agent behind a serialized merge queue,
  a rule-based merge queue, or opening pull requests and letting the target's
  own process merge.
- **Sinks:** pull requests, branches, reports, messages (Discord, email),
  issue updates, files.
- Outputs that change shared state go through a gate unless the policy
  explicitly allows them.

### Cross-cutting

- **Run events and current state:** correlated workflow-run, step-execution
  and agent-invocation observations feed live viewers. Agree snapshot/feed
  consistency, buffering and retention explicitly. Durable audit/recovery
  would additionally require persistence and external-effect reconciliation;
  no store or broker is selected.
- **Observability:** OpenTelemetry traces per item and per step, with logs and
  metrics. The Aspire dashboard or another OTLP backend can show them.
- **Control plane:** pause intake, drain, resume, cancel, and answer gates.
- **Viewer and designer:** prove live execution visibility through the
  approved UI/observability integration first. A visual authoring tool is
  later work; a console viewer or a new dashboard is not preselected.
  Discord remains a possible remote-control/notification integration.
- **Security:** trust levels for inputs, least privilege per role, and
  auditable actions.

## Contracts between layers

These are candidate boundaries, not finalized API contracts. Refine only the
ones needed for orchestration and workflow execution first; source envelopes,
delivery guarantees and output connectors can wait.

| Contract | Between | Carries |
| --- | --- | --- |
| Work item | Intake → Orchestration | Identity, source, type, content, trust level, metadata |
| Workflow definition | Agentry authoring → internal engine integration | Steps, agent/capability bindings, transitions, inputs and results; YAML uses this path later |
| Run state / event | Orchestration → host, viewer and future integrations | Current or changed state correlated to a definition, run, step execution and agent invocation |
| Execution request / sandbox lease | Orchestration → Execution | Role, workspace, policy, budget, and the returned handle |
| Artifact | Execution → Orchestration and Outputs | Type, location, provenance |
| Output | Orchestration → Outputs | Artifacts to deliver, target, required approvals |

## Prior art to learn from

| Tool | Covers | Gap for Agentry |
| --- | --- | --- |
| GitHub Agentic Workflows | Event → agent → safe outputs, sandbox, firewall | Runs in GitHub Actions; one agent per job |
| GitHub Squad | Copilot-based teams of roles, memory, governance | Chat-driven around one request; no item queue or per-agent sandbox |
| Vibe Kanban, Claude Squad | Parallel local agents with worktrees | Manual board; one agent per task; no gates or intake |
| container-use, E2B, Daytona | Isolated environments per agent | Environments only, no orchestration |
| MAF Workflows | Typed agent graphs, checkpoints, human-in-the-loop | Per-workflow engine, not an intake-to-output factory |
| Temporal, Dapr Workflows | Durable execution | General purpose; agents and sandboxes not included |

Agentry's broader value is that combination, reusing existing tools where
they fit. The immediate layer adds simpler workflow authoring, two agent
binding modes, a discoverable catalog and live visibility across runs and
agents; it does not claim that existing ecosystems have no observability.

## Approach

1. **Settle the implementation slice:** agree the minimal public API,
   structure/dependencies, agent ownership and runnable host/UI path.
2. **Prove code-first orchestration:** implement the reusable API, dual agent
   bindings, catalog, execution tracking and registered development workflow.
   Validate actual engine execution and live run/agent visibility together.
3. **Harden concurrent execution and observation:** measure a bounded
   workload, verify control/state races and reconnect behavior, and document
   actual limits rather than claiming scale from two overlapping runs.
4. **Extend authoring from evidence:** add an agreed YAML vocabulary that
   uses the validated code-first construction path. Defer visual/AI authoring,
   durable recovery and other layers until their scope is agreed.

Sprint goals, work items, expected outputs and progress are tracked separately
in [sprint.md](sprint.md). This plan keeps the broader architecture and direction;
each sprint needs approval before implementation.

## Commit messages

Use plain-language subjects that identify the project, the current phase or
sprint when one exists, and the concrete change:

```text
Agentry | Planning: Focus the plan on workflow execution
Agentry | Phase <number> - <name>: <concrete change>
Agentry | Sprint <number> - <name>: <concrete change>
```

Only use phase or sprint labels that have actually been agreed. Do not invent
numbers for planning changes or require both labels in every subject.
Avoid vague subjects such as "updates" or "fix stuff". When useful, add a
short body explaining why the change was needed and how it was validated.

## Risks and open questions

- Scope: Agentry could become a general workflow engine. It must stay focused
  on agent work and reuse engines where possible.
- Agent results that are hard to verify. Gates and reviewers must not become
  a rubber stamp.
- Copilot subscription terms, premium-request usage and rate limits with many
  parallel agents.
- Conflicts and review load when parallel items touch the same things.
- Prompt injection and trust for event-triggered work.
- Running real isolation locally on Windows.

## Out of scope for now

Cloud or multi-tenant deployment, automatic changes to shared state without a
gate or explicit policy, and replacing the agents' own reasoning loops.
