# Agentry.Orchestration

## Status and purpose

Design in progress under [Sprint 1](../sprint.md#sprint-1---orchestration-layer-design).
This directory is the design home for Agentry's inner orchestration layer.
It is not yet a .NET project, a package or a commitment to a project layout.

The sprint will define what this layer does, its architecture, execution
model and dependencies. This README records the decisions as they are agreed;
it must not present proposals as approved architecture.

See [the broader plan](../plan.md) for the other layers.

## Confirmed scope

- Focus first on orchestration and workflow execution.
- Keep orchestration independent of input connectors. A workflow can be
  started directly while backlog polling, queues and webhooks are deferred.
- Keep the core independent of Aspire hosting and concrete sandbox providers.
- Support use cases beyond software development; developer, tester and
  reviewer are example roles, not hard-coded framework components.
- Preserve agent-owned decisions: coordination constrains execution but does
  not replace an agent's reasoning and tool selection.
- Produce a design before production implementation. A bounded execution
  spike is included to test assumptions, not to establish a production API.
- Assume a workflow already exists when execution is requested. Whether it
  was written manually, generated or created in a designer is a separate,
  later concern.
- A planner may select and trigger an existing workflow. Generating workflow
  definitions is not required of the planner in the current scope.

Input streaming, output integrations, a visual designer and sandbox
implementation are outside this sprint. Their boundaries may be discussed
where they affect orchestration.

## Design areas

The following sections frame the discussion. They are not finalized APIs,
component names or implementation requirements.

### Responsibilities and boundaries

Proposed orchestration responsibilities:

- Accept a goal and an identified workflow definition.
- Coordinate steps and agent invocations, including hand-offs and results.
- Track run state and enforce agreed transitions, gates and execution limits.
- Expose progress and meaningful terminal outcomes.
- Coordinate cancellation, failure handling and recovery according to an
  explicit policy.

Boundary questions:

- How does a caller or planner identify the existing workflow to trigger and
  supply its inputs? The creation of that workflow is outside this scope.
- Which responsibilities belong to an existing workflow engine, and which
  belong to Agentry?
- What does orchestration request from execution infrastructure, and which
  component owns starting and terminating an agent invocation?
- How is a produced result handed to an integration workflow or output
  adapter without embedding merge or delivery policy in the core?

### Working terminology

| Concept | Proposed meaning | Question to resolve |
| --- | --- | --- |
| Workflow definition | Existing description of coordinated work, roles and transitions, independent of how it was authored | What executable representation does the selected engine require? |
| Run | One execution of an identified definition for a goal | What state and definition version must be retained? |
| Step | A unit of work coordinated by the workflow | Agent invocation, deterministic operation, nested workflow, or some combination? |
| Role | Instructions and capabilities associated with a kind of agent work | How is a role bound to an agent runtime and policy? |
| Invocation | One execution attempt delegated to an agent runtime | Session lifetime and relationship to retries? |
| Artifact | A result passed between steps or returned by a run | References, ownership, validation and access rules? |
| Gate | An explicit decision required before execution continues | Who can decide, and how is the decision correlated and recorded? |

Agree on the model before introducing interfaces or a serialized schema.

### Workflow execution

Discuss sequence, conditional transitions, parallel branches, joining
results and bounded feedback loops. Distinguish parallel steps within a run
from multiple independent runs.

For each supported behavior, establish:

- Which component decides the next transition.
- What input and context an agent receives and what outcome it returns.
- Who owns mutable state and workspace access when work overlaps.
- How limits apply to runs, steps and invocations.
- How progress, waiting for approval, failure and completion become visible.

Do not assume that independent agents need a shared conversation or that
every coordination decision needs a planner agent.

### Authoring versus execution

The agreed boundary is that a workflow exists before a run starts. Its
authoring method must not dictate the run lifecycle.

A possible design to evaluate, not a selected architecture:

```text
Manual code / designer / generator
                 |
                 v
        Existing workflow definition
                 |
        Validate and prepare for execution
                 |
                 v
       Workflow engine starts a run
                 ^
                 |
       Caller or planner triggers it
```

Starting with a hand-written workflow need not prevent dynamic authoring
later. For example, an engine could build the same executable graph from
hand-written builder calls today and from validated structured data later.
Alternatively, it might already support loading definitions directly.
Evaluate that capability when selecting the engine; do not build a custom
workflow language merely to anticipate a future designer.

Distinguish three capabilities:

- **Authoring:** how a definition is created.
- **Runtime loading:** accepting a new definition without rebuilding the host.
- **In-flight modification:** changing the graph of a run already executing.

Supporting the first two does not imply supporting the third. Runtime loading
is a future compatibility consideration; in-flight modification is not an
agreed requirement.

Roslyn source generators run during compilation. Runtime C# compilation is a
different mechanism, with code execution, dependency and isolation concerns.
Neither is required merely to create workflows dynamically. An AI authoring
agent could instead propose structured definitions, subject to validation
and authorization before execution; instructions alone are not a security
boundary.

Still to decide: whether to retain a definition snapshot or an immutable
version reference for each run, so edits do not silently change its meaning
or invalidate recovery.

### Architecture and dependencies

No engine, persistence technology, definition format or agent runtime has
been selected.

Candidate evaluation should start from the execution needs above. MAF
Workflows and durable execution engines are investigation candidates from
the broader plan, not selected dependencies. Verify current capabilities
and limitations before making decisions.

Compare:

- Agent integration and preservation of agent-owned tool decisions.
- Graph expressiveness, state ownership and concurrency behavior.
- Human approvals, cancellation and observability.
- Persistence, replay and restart behavior, including interrupted calls.
- Local operation, hosting independence and operational complexity.
- Supported APIs, licensing and dependency maintenance.

Choose Agentry-specific code only for responsibilities not adequately
provided by a selected dependency. Record sources or evaluation evidence for
capability claims when making a selection.

### State, failures and recovery

The design must distinguish invalid definitions, agent rejection or failed
validation, dependency failure, timeout and caller cancellation.

Questions to resolve:

- What is retained, and what is merely telemetry? An event stream alone
  does not establish a correct recovery model.
- Where are safe retry and resume boundaries?
- What happens if an agent or tool performs an external action, but the
  process stops before its result is recorded?
- Which actions require idempotency, reconciliation or human intervention?
- Does cancellation stop active invocations, queued work and child work,
  and how is resource cleanup confirmed?
- How do approvals and their identity survive restarts?

Do not promise exactly-once execution or transparent recovery until the
chosen execution model supports the claim.

### Validation strategy

Define acceptance scenarios after agreeing on execution semantics. Candidate
scenarios include an agent hand-off, independent concurrent runs, a failed
step, a bounded feedback loop, cancellation, approval and restart recovery.
Specify expected outcomes rather than only testing that an engine starts.

Use controlled dependencies for deterministic checks. Any live acceptance
must use real agent services, be explicitly opt-in and be reported separately
from controlled tests.

## Decision record

### D1 - Execute existing workflows independently of their authoring method

**Status:** Agreed

**Question:** Must the initial orchestration layer create workflows?

**Decision:** No. Assume the workflow already exists. The planner's role in
this scope is to trigger a workflow, not generate its implementation.
Manual creation, generation and designer-based authoring are deferred.

**Rationale:** Understand workflow execution without coupling it to how
workflows are created.

**Alternatives deferred:** Planner-generated definitions, designer tooling
and generated C#.

**Consequences:** Engine evaluation should consider a path from hand-written
workflows to future dynamic authoring, but no definition format, code
generation mechanism or live graph mutation is selected by this decision.

### Remaining decisions

Architecture and technology decisions have not been made yet.

For each decision, record its status (Proposed, Agreed or Superseded), the
question, selected approach, rationale, alternatives and consequences.
Include evidence where relevant and update the affected design sections.

### D2 - Evaluate a hand-built MAF workflow before adding dynamic authoring

**Status:** Agreed

**Decision:** First construct a develop -> test -> validate workflow in code.
Test failures and validation rejections return actionable feedback to develop,
with a limit that ends the run explicitly. Use this experiment to assess MAF,
not to commit to it as the production engine.

**Rationale:** Observe real execution behavior before designing configuration,
generation or abstractions around it.

**Evidence sought:** Typed result hand-offs, bounded rework, step events,
graph export, independent concurrent runs and checkpoint/restart limitations.
Controlled checks do not count as live agent acceptance.

**Alternatives deferred:** YAML loading, generated C#, a designer and a custom
scheduler. Future configuration could construct a graph before execution
without changing the run lifecycle.

## Completion

Sprint 1 is complete when this README contains an agreed, coherent design
covering responsibilities, interactions, execution semantics, dependencies,
failure handling and validation. Unresolved questions that block
implementation cannot be counted as completed design.
