# Agentry - Sprints

## Purpose

This file tracks sprint goals, work items, expected outputs and progress.
The broader architecture, candidates and open questions stay in [plan.md](plan.md).

Sprint 1 is completed as a design sprint with a bounded execution spike.
The orchestration baseline is documented; production implementation and
live-agent acceptance require a separately approved sprint. Input connectors
remain deferred.

## Tracking

- Each sprint has a number, a descriptive name and an agreed scope.
- Sprint statuses: Draft, Approved, In progress, Blocked, Completed.
- Item statuses: Pending, In progress, Blocked, Done.
- Update item statuses and the sprint progress summary as work happens.
  Record blockers and the next action needed to resolve them.
- Mark an item Done only when its expected result is verified. Record the
  evidence, such as a document, test result or demonstrated behavior.
- Complete a sprint when its goal and expected outputs are verified and no
  scoped items remain open. Record any agreed scope changes explicitly.
- Get approval before starting a sprint. A draft is not implementation approval.

## Sprint overview

| Sprint | Name | Status | Progress |
| --- | --- | --- | --- |
| 1 | Orchestration layer design | Completed | 7 of 7 items done |

## Sprint 1 - Orchestration layer design

**Status:** Completed (2026-12-01)

### Goal

Agree on what Agentry's inner orchestration layer does, how it is designed,
and which technologies and dependencies it uses before implementing it.

### Scope

Included: responsibilities and boundaries, workflow execution semantics,
agent coordination, architecture, dependency evaluation, failure handling,
and the validation strategy for a later implementation. Use a hand-built
MAF develop -> test -> validate workflow to test the design assumptions.

Excluded: production implementation, input connectors, a designer UI, production
sandbox providers and output integrations. Define the execution boundary
where necessary, without implementing the infrastructure behind it.

### Expected outputs

The deliverable is [Agentry.Orchestration/README.md](Agentry.Orchestration/README.md).
It must explain:

- The layer's purpose, responsibilities and non-goals.
- Its concepts, components and interactions.
- How workflows and agents execute, including concurrency and lifecycle.
- How failures, cancellation, approvals and recovery are handled.
- The selected technologies and dependencies, alternatives considered,
  reasons for each choice and their limitations.
- How a subsequent implementation will be validated.

The README is the decision record for this layer. Proposals and unanswered
questions must remain visibly separate from agreed decisions. Sprint
completion requires agreement on the design and dependencies, not merely
creating the directory or writing a list of candidates.

The spike supplies evidence, not a production engine: exercise typed
hand-offs, test failure and validation rejection, bounded rework, execution
events, independent concurrent runs and checkpoint/restart behavior.
Keep controlled checks distinct from opt-in live agent acceptance. YAML
loading and code generation are deferred until the hand-built path is understood.

### Work items

| ID | Item | Expected result | Status | Evidence or blocker |
| --- | --- | --- | --- | --- |
| S1-01 | Establish the design scope and decision record | Sprint scope and README location are recorded | Done | This sprint and the README's scope section |
| S1-02 | Define responsibilities and concepts | Selected boundaries, terminology and ownership | Done | README concepts, control boundary and decisions D1, D4, D5 and D8 |
| S1-03 | Design workflow and agent execution | Selected hand-offs, context ownership, concurrency and gates | Done | README execution/session policy and approval boundary; controlled hand-offs, concurrent runs and gating verified |
| S1-04 | Evaluate MAF workflow execution | Working spike and documented tradeoffs inform the engine decision | Done | 19 controlled tests, CLI scenarios, graph export and cross-process checkpoint recovery; D3 selects MAF |
| S1-05 | Design state and failure handling | Selected retries, cancellation, durability and recovery semantics | Done | Lifecycle, separate metadata/checkpoint stores and conservative reconciliation specified; D6-D9 |
| S1-06 | Consolidate architecture and validation | Component interactions, dependency direction and acceptance scenarios documented | Done | README responsibility split, selected dependencies, evidence and implementation acceptance matrix |
| S1-07 | Review and finalize the design baseline | Decisions selected, deliverables checked, material questions resolved or explicitly deferred | Done | Baseline finalized under the request to complete this sprint; tests, warning-free build, formatting and document checks verified |

### Progress

- Completed: 7 of 7 items.
- Current focus: Sprint closed. No subsequent implementation sprint started.
- Blockers: None for the design deliverable. Live provider integration,
  operational persistence, artifact enforcement and sandbox behavior remain
  implementation acceptance gates, not verified production capabilities.
- Scope changes: Include a bounded MAF execution spike to inform the design;
  focus the engine evaluation on MAF first. No production implementation or
  YAML loader.

### Outcome

Delivered the orchestration design baseline in
[Agentry.Orchestration/README.md](Agentry.Orchestration/README.md):
MAF execution with thin Agentry run management, Copilot-backed role
invocations with explicit context, immutable artifact identity, versioned
definitions, SQLite operational metadata and private MAF checkpoints,
durable workflow gates, and conservative interruption/recovery semantics.

The bounded spike verifies 19 controlled cases, including approval/rejection
and pending-request resumption in another process. Build with warnings as
errors and formatting checks pass. This does not claim live Copilot,
SQLite adapter or sandbox acceptance; the README defines the required
future implementation checks. YAML loading, input connectors, a designer
and distributed execution remain explicitly deferred.

## Sprint template

Copy this structure for each sprint; placeholders are not scheduled work.

### Sprint <number> - <name>

**Status:** Draft

#### Goal

The outcome this sprint should achieve and why it matters.

#### Scope

What is included, what is excluded, and any prerequisites.

#### Expected outputs

List the deliverables and the observable acceptance criteria for each.
These can be design decisions, evaluation findings, working behavior or
documentation; not every sprint needs implementation.

#### Work items

| ID | Item | Expected result | Status | Evidence or blocker |
| --- | --- | --- | --- | --- |
| S<number>-01 | <work item> | <verifiable result> | Pending | Not started |

#### Progress

- Completed: 0 of <total> items. This is an item count, not an effort estimate.
- Current focus: Not started.
- Blockers: None recorded.
- Scope changes: None.

#### Outcome

Record what was delivered, how the expected outputs were verified and any
remaining limitations. Leave this pending until the sprint is assessed.
