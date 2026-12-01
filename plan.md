# Agentry - Plan

## Status

Overview of the broader architecture. This document names the layers,
responsibilities and longer-term questions. Options remain **candidates**
unless selected in a layer's decision record. The Sprint 1 orchestration
baseline and bounded execution evidence are in
[Agentry.Orchestration/README.md](Agentry.Orchestration/README.md).
Production implementation requires a separately approved sprint.

The current focus is **orchestration and workflow execution**. Sprint 1
completed that layer's design baseline and a controlled MAF spike; it did
not implement the production layer. Input connectors remain deferred.
The sections below describe the broader architecture, not an approved
implementation scope.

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

Decides what happens to each item and drives it to completion.

This is the first area to explore. Start with an explicitly submitted goal
and a workflow to execute; the submission mechanism can remain minimal and
does not need to be an intake framework.

#### 2a. Item handling and planning

- Triage: accept, reject, ask for clarification, or prioritize.
- Decompose large items into tasks, or group small ones.
- Track dependencies between items and tasks.
- Admission control: how many items run at once, given limits on cost,
  requests, CPU, memory and disk.
- Choose which workflow definition applies to an item.

Open question: is planning a fixed rule set, an agent (a planner role), or
both, with rules as guardrails around an agent?

#### 2b. Workflow definition

The template every item of a kind runs. This is what the designer edits.

- Steps, roles, inputs and expected artifacts.
- Transitions: sequence, parallel branches, conditions, loops (for example
  "test failed, back to develop").
- Gates: human or rule-based approvals.
- Limits: maximum loops, timeouts, escalation.
- A way to identify the definition used by a run. A code API, a declarative
  format and a designer are options to evaluate, not prerequisites.

Open questions:

- Fixed graphs per definition, or graphs that agents extend at runtime (a
  planner adding tasks)?
- How far to reuse an existing format or engine, or define our own.

#### 2c. Run engine

- Execute workflow runs: state, retries, timeouts and cancellation.
- Durability: survive a restart and resume runs without redoing finished
  steps.
- Enforce gates and budgets.
- Publish run events.

Questions for the first orchestration discussion:

- What is a workflow definition, a run, a step and an agent invocation, and
  which component owns each lifecycle?
- How do agents exchange context and artifacts without sharing uncontrolled
  mutable state?
- How do independent runs execute concurrently within explicit limits?
- How are failed steps, rejected results, cancellation and human approvals
  represented?
- What can safely resume after a restart, and what happens to an interrupted
  agent call or an external action whose outcome is unknown?
- Which responsibilities can an existing workflow engine provide, and what
  must Agentry add?

Candidates: MAF Workflows (typed graphs, checkpoints, human-in-the-loop,
OpenTelemetry), MAF orchestration patterns, a custom engine, or a durable
execution engine (Temporal, Dapr Workflows, Durable Task).

Known MAF Workflows limits to weigh:

- The graph is fixed when the workflow is built.
- Checkpoints happen only between supersteps.
- The in-process runner is not a durable scheduler. Local disk checkpoints
  support explicit resumption in another process with a compatible graph,
  as verified in the orchestration spike.
- Declarative workflows only support Foundry/Responses-API agents.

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

- **Run events:** an append-only record of everything that happens to an
  item. It feeds viewers, notifications and audit; recovery also needs
  compatible checkpoints, invocation records and external-effect reconciliation.
  Candidate stores: SQLite, PostgreSQL, an event store, a broker.
- **Observability:** OpenTelemetry traces per item and per step, with logs and
  metrics. The Aspire dashboard or another OTLP backend can show them.
- **Control plane:** pause intake, drain, resume, cancel, and answer gates.
- **Viewer and designer:** start with a console viewer that follows run
  events, then a designer for inputs, workflows, outputs and policies.
  Discord can stay a remote control and notification channel.
- **Security:** trust levels for inputs, least privilege per role, and
  auditable actions.

## Contracts between layers

These are candidate boundaries, not finalized API contracts. Refine only the
ones needed for orchestration and workflow execution first; source envelopes,
delivery guarantees and output connectors can wait.

| Contract | Between | Carries |
| --- | --- | --- |
| Work item | Intake → Orchestration | Identity, source, type, content, trust level, metadata |
| Workflow definition | Designer → Orchestration | Steps, roles, transitions, gates, limits |
| Run event | Orchestration → everything | What happened, to which item, run and step, and when |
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

Agentry's value is the combination: intake, per-item multi-agent workflows,
parallelism with isolation, and integration. It should reuse these tools where
they fit.

## Approach

1. **Orchestration discussion:** explore workflow definitions, agent
   coordination, execution state and concurrent runs. Separate the workflow
   engine's responsibilities from agent decisions and execution infrastructure.
2. **Focused evaluation:** compare candidate engines against those needs.
   Record tradeoffs before choosing technologies, storage or a definition
   format.
3. **Execution proof:** after approval, exercise a small multi-agent workflow
   through a minimal direct entry point. Validate hand-offs, observable
   results, bounded concurrency and meaningful failure paths. Define the
   exact scenario and recovery expectations together before implementation.
4. **Expand from evidence:** deepen execution infrastructure, planning and
   controls as needed. Connect external inputs and outputs later, once the
   workflow execution boundary is understood.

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
