# Agentry.Orchestration

## Status and purpose

This is the plan for Agentry's reusable orchestration library, refined from
the agreed discussion on 2026-12-01. It describes the direction, not delivered
behavior. Sprint 1 remains open; implementation and validation are tracked in
[sprint.md](../../sprint.md).

The library brings together workflow authoring, agent configuration,
registration, execution integration and live execution tracking. Start with
manually authored workflows using Agentry's public code API. YAML authoring
belongs in this same library later, after the code-first path is validated.

The earlier console experiment was removed by the user. It is historical
engine evidence only; see [Historical experiment evidence](#historical-experiment-evidence).
Do not restore it as the library implementation.

## Agreed direction

| Area | Agreed direction |
| --- | --- |
| Packaging | One orchestration class library; internal responsibilities do not imply a project per component |
| Workflow authoring | Consumers configure workflows through Agentry, without constructing MAF graphs or executors |
| Execution backend | Assemble and execute native Microsoft Agent Framework (MAF) workflows internally; do not build a competing graph engine |
| Agent configuration | Accept an existing MAF `AIAgent`, or construct an agent from an `IChatClient`, instructions and tools |
| Workflow catalog | Register multiple definitions and make them discoverable to callers, future planners and event integrations |
| Execution tracking | Identify workflow runs, their active steps and agent invocations, including opaque external agents |
| Visibility | Expose current execution state and live changes; verify actual execution in a UI, not just exported topology |
| Reference workflow | Register software development through the same public path as any other workflow |
| Later authoring | YAML/config construction and potentially a visual designer use the same orchestration capabilities |
| Hosting | A separate runtime host configures and runs the library; this is not necessarily a separate deployed service |

These are responsibility decisions, not approval of the illustrative method
names, package versions, concrete project inventory, host, UI, database or broker.
Those choices must be settled before the affected implementation begins.
The repository root layout is agreed: production projects under src, test
projects under tests, documentation under docs and Copilot instructions under
.github. See [Copilot instructions](../../.github/copilot-instructions.md)
for coding, security and test conventions.

## Responsibilities inside the library

### 1. Workflow authoring

Provide a cohesive code API for declaring steps, agent bindings, connections,
inputs, outputs and the conditional rework needed by the reference workflow.
Keep business-specific roles out of the generic authoring implementation.

Translate that configuration into native MAF workflow objects internally.
Reuse native execution, routing and instrumentation rather than implementing
those features again. The authoring API should simplify the supported
capabilities, not mirror every MAF type behind another interface.

First implement the subset needed by the hand-built reference workflow.
Parallel branches, other graph patterns and additional authoring features
can be added against concrete examples; do not claim they are all supported
because the underlying engine supports them.

YAML loading will later validate a supported configuration vocabulary and
use the same construction path. It must not become a second graph engine or
a separate implementation of workflow rules.

Authoring a definition, loading a definition into a running host and changing
an already-running graph are different capabilities. Code-first registration
does not promise hot reload or in-flight graph modification.

### 2. Agent configuration and capabilities

Support both agent construction modes in the same workflow:

| Mode | Caller supplies | Agentry does |
| --- | --- | --- |
| Existing agent | A configured MAF `AIAgent`, directly or through an agreed factory/lifetime mechanism | Connect it to a workflow step without silently replacing its configuration |
| Constructed agent | A `Microsoft.Extensions.AI.IChatClient`, instructions and tools | Construct the MAF agent and connect it to the step |

`IChatClient` provides model inference. It is not a complete agent runtime:
one agent invocation can involve several model requests and tool calls.
Use MAF's supported agent/tool execution capabilities internally.

An agent backend such as native Copilot integration need not expose an
`IChatClient`; its MAF agent can use the existing-agent path. Arbitrary SDK
objects require an appropriate adapter, not an unchecked universal cast.

The workflow API hides MAF graph construction. Accepting `AIAgent` at the
optional existing-agent boundary does not require workflow consumers to use
MAF's `WorkflowBuilder` or executor APIs.

Agents own their reasoning and tool selection. Tools are capabilities made
available to an agent, not a hidden fixed business pipeline. Provider/model
support for those capabilities must be validated rather than assumed.

Host configuration owns credentials and provider connections. Define client,
agent and session ownership explicitly before implementation. Do not dispose
caller-owned objects or implicitly share mutable conversations between runs.
A supplied agent is not assumed to be safe for concurrent invocation.
Factories or separate sessions may be needed according to its contract.

### 3. Workflow registration and discovery

Maintain a catalog of definitions, not a list that mixes definitions and
executions. Each registration needs an identity, descriptive metadata and a
declared input contract sufficient for a caller to select and invoke it.

Registering a workflow does not start it. The catalog can later be consumed
by a planner or event-trigger integration, but implementing those selectors
and connectors is outside the initial layer work.

Validate registrations and unresolved capabilities before dispatching work.
Agree identity/versioning and duplicate-registration behavior with the
public API; do not silently replace the definition behind an active run.

### 4. Execution integration and tracking

Expose a reusable execution entry point for a registered workflow and its
input. Delegate graph execution to MAF, while providing Agentry's catalog,
correlation and execution-inspection capabilities.

Keep these concepts distinct:

| Concept | Meaning |
| --- | --- |
| Definition | A registered workflow that can be selected and executed |
| Run | One execution of that workflow for a particular input |
| Step | A node in the workflow definition |
| Step execution | One occurrence of a step during a run, including rework or retries |
| Agent invocation | One call to an agent within a step execution; not each individual LLM request |

One definition can have multiple concurrent runs. A step can execute more than
once, and an agent can appear in more than one step. Correlate run, step
execution and agent invocation identities so those cases are not conflated.

Track starts, active work, completion, failures, cancellation requests and
confirmed outcomes from actual execution boundaries and engine events.
Agree the exact public state model during Sprint 1; do not build a second
graph interpreter to predict what MAF is doing.

**Opaque external agents still have an observable invocation lifecycle.**
When Agentry starts an agent call, it knows that invocation is in progress.
It remains active until the call settles or its termination is confirmed.
No token stream, internal tool trace or provider reasoning is required to
show that agent working on that step.

"Running" describes an in-progress invocation, not proof that the remote
model is generating tokens at that instant. Detailed internal activity is
optional additional visibility when the backend exposes it.

A cancellation request is not proof of termination. Do not mark an
uncooperative external agent stopped merely because a caller stopped waiting.
Surface uncertainty explicitly and preserve it in inspection results.

Differentiate invalid configuration/input, workflow business rejection,
dependency failure, timeout and cancellation. A missing result or an agent
claim must not silently become successful workflow completion.

Initial concurrency, execution budgets and buffered observations must be
bounded. Exact policies and values require agreement; no distributed
scheduler, durable acceptance or crash recovery is implied by live tracking.

### 5. Current-state inspection and live observation

Expose both:

- Queries for registered workflows, known runs and their current step/agent
  invocation states.
- A live execution-event feed correlated to those same identities.

A viewer first loads current state and then follows changes. Agree how it
avoids gaps/duplicates between those operations, how long observations are
available and what a slow or reconnecting observer sees. Do not promise
durable replay before a retention/persistence design is approved.

Observation and execution have separate lifetimes: closing a viewer must not
silently cancel a run. Explicit cancellation goes through execution control.
Do not let a slow observer require unbounded buffering.

Combine the workflow topology with actual execution state to show what is
running, completed, waiting or failed. Static Mermaid/DOT export alone does
not meet the live-visibility requirement.

OpenTelemetry logs, traces and metrics support diagnosis. They are not a
substitute for the catalog/current-state view, and tracking does not imply
that a durable event store or production fleet-management UI already exists.

Keep raw inputs, prompts, model output and artifacts out of default telemetry.
Use identities, state, operation, timing and safe failure categories.

## Host and engine boundary

```text
Caller / future planner / future event integration
                        |
                        v
Runtime host
  provider connections, startup/shutdown, transport and UI integration
                        |
                        v
Agentry.Orchestration library
  authoring + agents + catalog + execution control + live inspection
                        |
                        v
MAF
  native graph execution, agent invocation and supported events
                        |
                        v
Configured agents / IChatClient-backed agents / allowed tools
```

These are responsibilities inside a hosted application, not mandatory
separate services or projects. The host can invoke the library directly;
the layer does not require an HTTP API, queue, Aspire or a console executable.

Workspace provisioning, sandbox enforcement and output delivery remain
separate boundaries. Providing a shell tool or tool allowlist is not OS
isolation. Do not implement those layers implicitly inside workflow wiring.

## Illustrative public API

This is a discussion example, not existing methods or a finalized API:

```csharp
services.AddAIWorkflow("software-development", workflow =>
{
    var develop = workflow.AgentStep("develop", developerAgent);

    var test = workflow.AgentStep("test", agent => agent
        .UseChatClient(testClient)
        .WithInstructions("Test the proposed change against the requirements.")
        .WithTools(runTests));

    var validate = workflow.AgentStep("validate", reviewerAgent);

    workflow.StartWith(develop)
        .Then(test)
        .Then(validate);
});
```

`developerAgent` and `reviewerAgent` are caller-supplied `AIAgent` bindings;
`testClient` is an `IChatClient`. Their creation, ownership and permissions
are separate from graph wiring.

The example shows the two binding modes and a straight-through route only.
The reference workflow must also express explicit result handoffs and
bounded conditional rework through the public Agentry API. It must not need
a native MAF graph factory supplied by its consumer.

Exact method names, result typing, capability references, factory lifetimes
and execution/query/event contracts are Sprint 1 design work. Do not treat
this sample as a complete DSL specification.

## Reference workflow and first acceptance

The registered software-development workflow is the first consumer:

```text
develop -> test -> validate -> result
   ^        |        |
   +--------+--------+  explicit feedback while the agreed budget remains
```

Keep its roles, prompts, tools, result contracts and rework policy separate
from reusable authoring/execution code. Hand off identifiable results and
relevant evidence; a changed development result must not reuse stale test
evidence as if it covered that change.

Sprint 1 must demonstrate:

- Registration and execution entirely through the public Agentry path,
  exercising both agent-binding modes.
- A catalog supporting multiple definitions; a small non-development test
  workflow confirms the core is not tied to developer/tester/reviewer roles.
- Multiple executions of the reference workflow with independent state.
- Inspection and a live UI showing each run's active steps and agents,
  including a supplied agent with no internal telemetry.
- Explicit failures, bounded rework and cancellation behavior, with no
  successful result fabricated from missing or failed execution.

Use the approved host/UI/observability stack. If it cannot show the required
run/agent state, report that gap and agree a minimal integration rather than
silently replacing it with a new dashboard or dropping visual acceptance.

Controlled agents can test tracking and engine integration deterministically.
Keep those results separate from opt-in real-service acceptance. A live
development task needs actual artifacts and independent test evidence in
an explicitly approved disposable workspace; synthetic outputs do not qualify.

First-sprint concurrency is a correctness demonstration, not evidence of
large-scale capacity. Later load acceptance must name and measure a workload.

## Open implementation decisions

Settle these at the relevant sprint boundary, without reopening agreed
responsibilities or treating historical package choices as approval:

- Concrete library/test/host projects within the agreed root layout, target
  framework and compatible package versions. The old experiment was removed;
  its deletion is not an outstanding decision.
- Minimal public authoring API, typed handoffs, definition identity and
  duplicate registration behavior.
- Agent factories, client/session ownership, permissions and explicit live
  provider selection.
- Execution/query/event contracts, state transitions, configured limits,
  observation retention and snapshot-to-stream consistency.
- Runnable host and UI/telemetry integration that can prove live visibility.
- Later: persistence, recovery, multi-host ownership, YAML vocabulary and
  designer/config loading behavior.

SQLite, a broker, a particular transport, fresh sessions for every call and
a fixed Copilot-only runtime are not approved requirements.

## Historical experiment evidence

The previous plan and completion claim are superseded by this document and
the refined sprint backlog. The user removed the experiment from the working
tree. Commit `43b408e` retains historical evidence; it is not implementation
authority and its source must not be restored without approval.

The removed solution, console harness, controlled workflow and tests
demonstrated engine behavior, not the public library described above.

Historical verification on 2026-12-01: 19 controlled tests passed against
MAF Workflows 1.28.0 targeting .NET 10; warnings-as-errors build and formatting
checks passed. This planning update has not rerun or expanded those checks.

The experiment exercised routing/rework, result handoffs, independent runs,
cancellation, executor events, topology export, activity spans, cross-process
checkpoint resumption and pending-request correlation.

It did not deliver the reusable authoring API, catalog, live run/agent
inventory, real-agent acceptance, runtime UI, production metadata store or
sandbox. Its synthetic artifact references are not real development outputs.

MAF checkpoint evidence is bounded: compatible topology/executor identities
were needed, and checkpoints were taken at superstep boundaries. The test
does not prove durable scheduling, recovery of an interrupted model/tool
call or exactly-once external actions.

The former test/format commands no longer apply to the current working tree.
No replacement project or runnable implementation command is defined yet.

## References

- [Project plan](../../plan.md)
- [Sprint backlog and acceptance](../../sprint.md)
- [Coding and security rules](../../.github/copilot-instructions.md)
- [MAF workflow execution](https://learn.microsoft.com/en-us/agent-framework/concepts/workflows/builder-and-execution)
- [MAF workflow events](https://learn.microsoft.com/en-us/agent-framework/concepts/workflows/events)
- [MAF model providers and IChatClient](https://learn.microsoft.com/en-us/agent-framework/integrations/by-component/model-providers/)
- [MAF Copilot agent integration](https://learn.microsoft.com/en-us/agent-framework/integrations/by-component/agent-services/github-copilot)
- [MAF workflow observability](https://learn.microsoft.com/en-us/agent-framework/workflows/observability)
