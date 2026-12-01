# Agentry.Orchestration

## Status and purpose

This is the plan for Agentry's reusable orchestration library, refined from
the agreed discussion on 2026-12-01. Implemented behavior is distinguished
from remaining direction below. Sprint 1 remains open; progress is tracked in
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

## Sprint 1 foundation setup

**Status: setup approved, scaffolded and build-verified.** The
user selected MSTest instead of the proposed xUnit. S1-03 remains open for
the public contracts, ownership and host/UI decisions.

The initial solution contains only:

```text
src\Agentry.Orchestration\                 class library
tests\Agentry.Orchestration.Tests\         MSTest project
```

Both target .NET 10. The library references MAF Workflows 1.28.0; the test
project uses the installed SDK template's MSTest 4.2.3 package and references
the library. `Agentry.slnx` groups production and tests under src/tests.
`Directory.Build.props` enables nullable types, SDK analyzers, build-time
style checks and warnings as errors. Formatting follows EditorConfig.

The empty template class and passing-without-assertions test were removed.
The library now includes the minimal handoff contract, code-first outcome
edges, native MAF execution and the software-development workflow. Focused
MSTest coverage uses controlled model responses through the real engine.
The workflow catalog, active-run observation and live UI are not implemented.

No old experiment, console sample, model-provider package, database, broker
or UI project is restored or added. The approved authoring/reference-workflow
slice does not approve run-inspection contracts. Select the runnable host
and live UI integration separately; actual execution and visualization remain
mandatory Sprint 1 acceptance.

After `dotnet restore .\Agentry.slnx`, the verified commands from the
repository root are:

```powershell
dotnet build .\Agentry.slnx --no-restore
dotnet test .\Agentry.slnx --no-build --no-restore
dotnet format .\Agentry.slnx --verify-no-changes --no-restore
```

Foundation verification:

| Check | Result |
| --- | --- |
| Restore | Library and MSTest dependencies restored successfully |
| Build | Both net10.0 projects build with zero warnings and zero errors |
| Effective build settings | Nullable, SDK analyzers, build-time style and warnings-as-errors are enabled; the test project evaluates as IsTestProject=true |
| MSTest | 28 cases pass: handoff validation/extensions, declared routes, both bindings, native execution, bounded rework, saved-attempt retry, overlap, tools, ownership, failure and cancellation |
| Formatting | dotnet format --verify-no-changes passes |

These tests demonstrate native-engine integration with controlled chat
responses, not live model quality, real development artifacts or UI acceptance.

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

## Implemented code-first API and host usage

The definition lives in the library; any host can supply its bindings and
execute it. These calls are implemented, unlike the earlier illustrative
AddAIWorkflow/Then API. A DI registration/catalog API is still pending.

```csharp
using System.Text.Json;
using Agentry.Orchestration;
using Agentry.Orchestration.Workflows;

using var developer = new WorkflowAgent(developerAgent);
using var tester = new WorkflowAgent(
    testClient,
    "Independently test the latest development artifact against the task.",
    tools: testTools);
using var validator = new WorkflowAgent(reviewerAgent);

var workflow = SoftwareDevelopmentWorkflow.Create(
    developer, tester, validator, maxIterations: 3);
var attempt = await workflow.ExecuteAsync(
    new WorkflowInput("Implement the requested change."), cancellationToken);

// The host chooses private persistence, permissions and retention.
var savedAttemptJson = JsonSerializer.Serialize(attempt);

// Later, with the agents/providers configured again:
var saved = JsonSerializer.Deserialize<WorkflowAttempt>(savedAttemptJson)
    ?? throw new InvalidOperationException("No saved attempt was provided.");
var retry = await workflow.ExecuteAsync(saved.CreateRetryInput(), cancellationToken);
```

developerAgent/reviewerAgent are host-supplied AIAgent instances; testClient
is a host-supplied IChatClient and testTools is its allowed AITool list.
The host owns provider configuration, role instructions, credentials,
permissions, workspace access and the lifetime of those borrowed resources.

The default response mapping requires a JSON StepResult with outcome
"Completed" or "NeedsRework"; it does not enable provider-specific structured
output modes. WorkflowAgent also accepts an explicit AgentResponse-to-StepResult
mapper for other response formats or extended result records. Invalid/missing
results fail the run rather than becoming successful handoffs.
Typed extension properties are included when passing a result to the next
agent. When saving extended results, the host must configure matching,
allowlisted JSON polymorphism on serialization and deserialization; default
System.Text.Json persistence carries the common StepResult fields only.

Agentry passes no stored session to RunAsync and leaves default session
handling to MAF/the configured backend. It never restores an old agent
session during a retry. Share one WorkflowAgent binding wherever the same
agent is reused: its calls are serialized rather than assuming thread safety.
Different bindings may execute concurrently; do not wrap the same unsafe
agent in multiple independent bindings. Dispose bindings only after their
runs settle. Neither borrowed clients nor supplied agents are disposed.

For custom definitions, use AIWorkflowBuilder.AgentStep, StartWith, Connect
and EndWith. Each step must have exactly one declared route for each
StepOutcome, and every node must be reachable. Build freezes the topology
without calling agents. The core contains no developer/tester/reviewer rules.

### Agreed minimal step-handoff direction

The user selected a small shared typed result on 2026-12-01, rather than
unstructured text alone or requiring a different result model for every
simple step. The initial field shape is:

| Field | Responsibility |
| --- | --- |
| Message | The step's output for the next step; sufficient for a text-only handoff |
| Artifact reference(s) | Links to produced evidence or outputs, rather than embedding artifact contents |
| Status/outcome | The completed step's result used by declared routing conditions |
| Comment | Optional explanatory feedback, such as a reason for requesting rework |

Keep the common contract small and independent of software-development
roles. More complex workflows can extend it with typed data when needed;
do not introduce an arbitrary property bag or speculative fields.

The reported outcome is distinct from authoritative execution state.
Running, exceptions and confirmed cancellation come from actual invocation
boundaries; an agent saying it succeeded is not proof of those states or
of independently verified acceptance.

An agent response must be mapped and validated into this contract.
Do not assume every supplied AIAgent supports JSON-schema responses or
silently change its configuration. Artifact references are data, not
permission for the library to read files or fetch URLs.

#### Implemented contract

StepResult is an extensible record in the Agentry.Orchestration namespace.
Its common fields are get-only; it takes a snapshot of supplied artifact
links and exposes them through a read-only collection. Workflow-specific
records can derive from it to add typed properties.

```csharp
var result = new StepResult(
    message: "Change prepared for testing.",
    outcome: StepOutcome.Completed,
    artifactLinks: new[] { @"changes\patch.diff" },
    comment: "Independent test execution is still required.");
```

StepOutcome currently contains Completed and NeedsRework. Callers must
explicitly provide a defined outcome; there is no implicit successful
default. Message cannot be null, but may be empty for an artifact-only
handoff. Artifact links are optional and must be nonblank when supplied;
Comment is optional. References are kept unchanged without URI/path
resolution, existence checks or I/O.

The same contract now passes through the native engine. Active runtime-state
queries/events and live visualization remain separate, unfinished work.

### Remaining catalog work

A multiple-definition catalog and AddAIWorkflow registration are not yet
implemented. Duplicate workflow identities/versioning still need agreement.
The existing builder rejects duplicate step identities, ambiguous outcome
routes, foreign handles, disconnected nodes and missing routes before any
agent dispatch. AIWorkflow exposes read-only topology, not MAF graph handles.

## Reference workflow and first acceptance

SoftwareDevelopmentWorkflow is implemented as an ordinary consumer of the
public builder. Catalog registration remains pending:

```text
develop -> test -> validate -> result
   ^        |        |
   +--------+--------+  explicit feedback while the agreed budget remains
```

Keep its roles, prompts, tools, result contracts and rework policy separate
from reusable authoring/execution code. Hand off identifiable results and
relevant evidence; a changed development result must not reuse stale test
evidence as if it covered that change.

Completed routes Dev -> Test -> Validate -> end. NeedsRework routes from
any of the three steps back to Dev with the immediate predecessor's feedback.
Every reworked change must therefore pass Test and Validate again.

MaxIterations defaults to three visits per step. Since every rework edge in
this definition returns to Dev, it permits at most three development cycles,
including the initial attempt. All custom graph cycles are bounded too,
even if they do not visit the start node. Exhaustion stops new dispatches
and returns WorkflowAttemptStatus.Exhausted, never Completed.

WorkflowAttempt preserves task input, ordered step results, feedback and
artifact references for host-managed serialization. CreateRetryInput starts
at Dev with a new attempt ID and reset counters, carrying the saved task,
latest feedback and accumulated references. It does not resume a failed
step, persist agent sessions, roll back files or verify that linked artifacts
still exist. The host must authorize the retry and ensure its workspace and
referenced files remain appropriate. Treat saved attempts as sensitive,
untrusted input; never publish them or include them in default logs.

Unexpected dependency/output failures propagate with their diagnostic cause;
they are not routed as ordinary NeedsRework. Caller cancellation propagates
downstream and is not reported as a successful attempt. It is not proof that
an uncooperative remote agent has stopped. No default wall-clock deadline or
input/output byte limits have been selected; hosts must provide appropriate
deadlines and provider limits until the broader execution-budget contract
is agreed. Host code must also bound run admission; per-binding serialization
is not a bounded concurrent-run scheduler.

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

- Additional runnable host/UI projects and their dependencies. The .NET 10
  library/MSTest setup is approved; the removed experiment stays removed.
- Catalog/DI registration, definition versioning and duplicate registration
  behavior; the first outcome-based authoring subset is implemented.
- Richer agent factories/session policies, permissions and explicit live
  provider selection; the initial binding behavior is documented above.
- Execution/query/event contracts, state transitions, configured limits,
  observation retention and snapshot-to-stream consistency.
- Runnable host and UI/telemetry integration that can prove live visibility.
- Later: persistence, recovery, multi-host ownership, YAML vocabulary and
  designer/config loading behavior.

SQLite, a broker, a particular transport, durable agent-session recovery and
a fixed Copilot-only runtime are not approved requirements. Saved attempt
data starts a new execution; it is not durable engine checkpoint recovery.

### Parallel host/UI research - provisional, not a selection

One research agent inspected official docs, NuGet metadata and upstream MAF
source without running a UI or changing services. Its bounded findings:

- .NET DevUI exists, and Agentry can internally register native Workflow
  objects for it without exposing MAF graph wiring to consumers. The
  DevUI/Hosting integrations inspected are preview packages, unlike stable
  Workflows 1.28.0; upstream main may differ from their actual binaries.
- Upstream Hosting `WorkflowCatalog` enumerates definitions.
  `HostedWorkflowState` exposes per-session run/resume and event streaming;
  the inspected type did not expose a cross-run active-agent inventory.
  Reuse remains worth checking before introducing custom equivalents.
- Aspire/OTEL is a diagnostic candidate. Its infrastructure resource graph
  must not be presented as workflow execution. Live overlapping-run/agent
  visibility in either integration is not runtime-verified.

Before selecting the host, verify the versioned API and whether .NET DevUI
can observe Agentry-started overlapping runs, active steps and agent
invocations. A thin viewer over Agentry state/events is a fallback proposal
only if existing integrations cannot meet the requirement. No UI package,
host, transport or new store abstraction is selected by this research.

Sources: [DevUI documentation](https://learn.microsoft.com/en-us/agent-framework/integrations/by-component/ui/devui/),
[Hosting source](https://github.com/microsoft/agent-framework/tree/main/dotnet/src/Microsoft.Agents.AI.Hosting),
[DevUI source](https://github.com/microsoft/agent-framework/tree/main/dotnet/src/Microsoft.Agents.AI.DevUI)
and [workflow observability](https://learn.microsoft.com/en-us/agent-framework/workflows/observability).

### SignalR and graph visualization research - proposal only

The same research agent checked ASP.NET Core SignalR for the user's live
updates/graph requirement. This was source/documentation research only;
no host, hub, browser client or renderer was installed or run.

| Responsibility | Candidate |
| --- | --- |
| Live transport | ASP.NET Core SignalR in a separate host; the server is available through the ASP.NET Core shared framework, with a separate browser client |
| Workflow state | Agentry snapshot/query and correlated execution events; neither SignalR nor the renderer owns execution |
| Graph drawing | A browser renderer: Cytoscape.js for interactive node/edge updates, or Mermaid for a simpler regenerated topology/state view |

A strongly typed hub can make server-to-client message contracts clearer.
The host can publish through IHubContext without coupling the core library
to SignalR. Browser libraries can be pinned/vendored without mandating
React or a JavaScript build toolchain; packaging/licensing choices still
require review.

Required behavior regardless of transport:

- Load topology and a current run snapshot, then follow ordered updates.
  Correlate definition/run/step-execution/agent-invocation identities so
  overlapping runs and rework do not overwrite each other's visual state.
- Detect missing history and resynchronize from a snapshot. Automatic or
  bounded stateful reconnect is not durable replay or restart recovery.
- Authorize run subscriptions server-side; a SignalR group name or caller
  supplied run ID grants no permission. Restore subscriptions after a new
  connection as needed.
- Bound buffering and isolate slow viewers from execution. Verify actual
  backpressure/disconnect behavior rather than inferring it from a setting.
- Render opaque agents as active from invocation-boundary state even when
  their internal tokens/tools are unavailable. Viewer disconnect never
  implicitly cancels the agent.

SignalR is a feasible transport candidate, not a graph renderer or an engine.
The exact host/client versions, graph library/layout, reconnect and
slow-client behavior remain runtime checks and approval decisions. SSE can
also use normal ASP.NET Core authorization; transport selection must not
be justified by an assumed SSE authorization limitation.

Sources: [ASP.NET Core SignalR documentation](https://learn.microsoft.com/en-us/aspnet/core/signalr/),
[Cytoscape.js package](https://www.npmjs.com/package/cytoscape)
and [Mermaid package](https://www.npmjs.com/package/mermaid).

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

The former experiment commands no longer apply. The foundation solution's
commands above do not reproduce that experiment or its 19 historical tests.

## References

- [Project plan](../../plan.md)
- [Sprint backlog and acceptance](../../sprint.md)
- [Coding and security rules](../../.github/copilot-instructions.md)
- [MAF workflow execution](https://learn.microsoft.com/en-us/agent-framework/concepts/workflows/builder-and-execution)
- [MAF workflow events](https://learn.microsoft.com/en-us/agent-framework/concepts/workflows/events)
- [MAF model providers and IChatClient](https://learn.microsoft.com/en-us/agent-framework/integrations/by-component/model-providers/)
- [MAF Copilot agent integration](https://learn.microsoft.com/en-us/agent-framework/integrations/by-component/agent-services/github-copilot)
- [MAF workflow observability](https://learn.microsoft.com/en-us/agent-framework/workflows/observability)
