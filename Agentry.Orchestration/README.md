# Agentry.Orchestration

## Status and purpose

Sprint 1 design baseline finalized on 2026-12-01 at the user's request to
complete the sprint. This README is the decision record for Agentry's inner
orchestration layer. D1 and D2 record the earlier agreements; subsequent
decisions are the selected baseline, not a claim of separate user approval
of each detail.

The directory contains an evaluation-only .NET spike, not the production
implementation. Design completion does not mean live-agent acceptance,
production readiness or approval to start another sprint.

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

## Design baseline

These decisions apply to the first local, single-owner implementation. They
are deliberately narrower than a distributed agent platform. Implementation
can refine type names without changing the responsibility boundaries.

### Responsibilities and boundaries

Orchestration responsibilities:

- Accept a goal and an identified workflow definition.
- Coordinate steps and agent invocations, including hand-offs and results.
- Track run state and enforce agreed transitions, gates and execution limits.
- Expose progress and meaningful terminal outcomes.
- Coordinate cancellation, failure handling and recovery according to an
  explicit policy.

- A caller or planner selects a registered, versioned workflow and supplies
  its declared input. No source-specific event envelope is required.
- MAF owns graph execution and routing; Agentry owns admission, run identity,
  retained status, approvals and recovery decisions.
- The role adapter owns its agent invocation. The execution provider owns
  the workspace/sandbox lease and confirms release. Orchestration never
  reports successful cleanup merely because a cancellation was requested.
- The workflow returns artifacts and a business outcome. Merging code,
  publishing a report or sending a message belongs to a separately selected
  workflow or output adapter, not an implicit completion hook.

The initial control boundary is an in-process application API, not an HTTP
contract:

| Operation | Contract |
| --- | --- |
| Start run | Validate workflow/version, input and policy; durably accept a request and return a run ID |
| Get/list runs | Read durable status, outcome and artifact references without inspecting a live MAF handle |
| Read events | Read ordered, retained events after a per-run sequence number; callers can reconnect |
| Cancel run | Record cancellation intent, stop queued/active work and report the resulting state |
| Respond to gate | Authorize and durably record one decision for a matching pending request and artifact version |
| Resume run | Check ownership, deadline, definition compatibility and recovery safety before execution |

Submission carries a caller-generated request ID. Repeating the same ID and
payload returns the existing run; a different payload with that ID is
rejected. Durable acceptance, not a client connection, owns the run lifetime.
Cancellation of a disconnected caller does not silently cancel an accepted
run; that requires the cancel operation.

Transport endpoints, authentication mechanisms and UI widgets are host
adapters. They are not part of this layer's first API.

### Concepts and identity

| Concept | Meaning | Identity and ownership |
| --- | --- | --- |
| Workflow definition | Existing description of steps, roles and transitions | Stable ID, immutable version and digest covering definition/bindings; retained registration creates a fresh MAF graph |
| Run | One execution for declared input and policy | Generated run ID; owns state, input references, deadline and selected definition |
| Step | A graph node doing agent work, deterministic work or a nested workflow | Stable executor ID within the definition; distinct from execution count |
| Role | Instructions, runtime binding and allowed capabilities | Versioned role configuration bound outside business logic; no hard-coded developer/tester types in the core |
| Invocation | One attempt to execute a step | Run ID, step ID, attempt and unique invocation ID; owns cancellation and an ephemeral agent session |
| Artifact | Immutable result supplied to another step or caller | Artifact ID, producing invocation, kind, digest, size and private locator |
| Gate | Decision required before work can continue | Run ID, native request ID, definition version and subject/artifact digest; host authorizes the responding operator |

Correlate logs and traces with run, step and invocation IDs. Do not use
secrets, user content or mutable branch names as stable identities.

### Workflow execution

Use MAF's native sequence, conditional routing, fan-out/fan-in, loops and
sub-workflows. Keep independent work items in separate runs; do not make a
single giant graph whose superstep barriers couple every item.

The first business workflow is develop -> test -> validate. A development
result identifies an immutable change. Test evidence is bound to that
change's digest. The validator receives that same change and its test
evidence. Failure or rejection returns explicit feedback to develop while
the whole-cycle attempt budget remains. A changed artifact invalidates
earlier test evidence; exhausted rework ends with `NeedsAttention`.

The core does not know what a git commit or test command means. Those are
contracts and tools in the software-development workflow. Deterministic
guards enforce the declared result schema and artifact identity; an agent
still decides its tool use and how to accomplish its goal.

Each run gets fresh executor instances. Each agent invocation gets a fresh
session with explicit input, artifact references and relevant feedback.
Cross-invocation conversation memory is not required for correctness.
Provider session IDs may be retained privately for diagnosis, but are not
recovery authority. Do not attach to a user's interactive CLI session.

Live role execution first uses MAF's GitHub Copilot provider and its SDK-owned
tool loop. Bind tools, instructions and permissions outside graph routing.
Malformed or missing structured results fail the invocation; do not parse
free-form prose into an implicit approval or silently invent evidence.

Admission is local to one host. Require validated configuration for maximum
active runs, aggregate active invocations, queued runs, rework attempts,
invocation timeout and an absolute run deadline. Do not hard-code the
spike's values into the framework. A queued run is durable before dispatch;
excess queue capacity rejects new submissions explicitly.

Acquire invocation capacity before starting a provider call, with deadline
and cancellation propagation. Nested workflows use that same admission
boundary; they cannot bypass it by starting provider calls directly.
Request/cost limits use provider-reported usage and supported controls;
an in-flight call is not a guaranteed hard billing cap. A waiting gate
releases active execution capacity and must reacquire it before resuming.
The absolute deadline still applies while waiting for approval. Shared mutable workspaces are prohibited
unless a workflow explicitly serializes access.

### Authoring versus execution

The agreed boundary is that a workflow exists before a run starts. Its
authoring method must not dictate the run lifecycle.

The selected separation:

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

Retain an immutable definition reference and its digest, resolved role/policy
versions and the MAF runtime version for each run. Keep the corresponding
trusted registration/definition available for the run's retention period.
Resume rebuilds the same topology with the same executor IDs. Missing or
changed definitions fail compatibility checks; changing a definition creates
a new version and never mutates an active run.

The initial registry contains trusted C# graph factories, each creating a
fresh MAF `Workflow`. Later YAML/config authoring can use a restricted mapping
to registered executors and those same builder APIs. There is no custom
workflow language, arbitrary runtime C# execution or in-flight graph editing
in the initial implementation.

### Architecture and dependencies

Select .NET 10 and MAF Workflows for the first implementation. Keep the
library free of Aspire, transport endpoints and source connectors. Reuse MAF
types inside graph construction/execution rather than wrapping every API in
a second workflow framework.

| Dependency | Selected baseline | Validation |
| --- | --- | --- |
| Workflow execution | `Microsoft.Agents.AI.Workflows` 1.28.0 | Controlled execution spike |
| Agent runtime | `Microsoft.Agents.AI.GitHub.Copilot` 1.28.0 and its compatible Copilot SDK | Provider documentation and package availability checked; live integration remains an implementation acceptance gate |
| Run metadata | `Microsoft.Data.Sqlite` 10.0.15 | Package availability checked; metadata adapter is not implemented in the spike |
| Workflow checkpoints | MAF JSON file store, isolated per run | Cross-process rehydration tested |
| Observability | MAF OpenTelemetry instrumentation and .NET diagnostics/logging | Activity listener tested; an external backend is not required by the core |
| Regression checks | xUnit and .NET test SDK listed in the spike | Executed locally |

Only the spike's actual dependencies are installed. Add provider and metadata
packages when their adapters are implemented and pin their resolved package
graph then; no untested transitive SDK version is claimed here.

#### Responsibility split

```text
Caller / planner
  identifies an existing workflow and supplies the goal
                      |
                      v
Agentry run management
  run identity, admission limits, policy, control and retained status
                      |
                      v
MAF workflow execution
  graph transitions, executor invocation, message routing,
  workflow events and checkpoint boundaries
                      |
                      v
Role execution
  agent session, role instructions, permitted tools and artifact access
                      |
                      v
Execution infrastructure
  workspace, sandbox, dependencies and resource lifecycle
```

These are responsibilities, not a project or interface per box.
The experiment uses a direct caller and controlled role callbacks. It does
not implement a general run manager or sandbox provider.

The execution policy is:

- Give each run its own graph/executor instances and role execution state.
  Share immutable definitions where supported, not mutable agent sessions.
- Pass explicit results and artifact references rather than implicitly
  sharing every role's conversation. The recipient still needs authorized
  access to the referenced artifact.
- Let the workflow own transitions. Agents choose their tools and return
  results; they do not choose whether infrastructure failures count as success.
- Distinguish business outcomes (accepted, needs attention) from execution
  failures and cancellation. The prototype exposes the latter through
  workflow events and CLI exit codes, not a durable status catalog.
- Separate business rework from infrastructure retries. The experiment
  bounds whole development cycles and does not retry dependency exceptions.
- Treat run admission control, durable run discovery and approval
  authorization as host responsibilities; do not assume workflow events
  alone implement them.

Organize production code by these responsibilities within the existing
orchestration directory when implementation is approved. Introduce adapter
contracts at the run-store and execution-environment boundaries; do not add
a generic distributed scheduler, plugin system or an interface per class.

### State, failures and recovery

#### Run lifecycle

| State | Meaning and allowed next steps |
| --- | --- |
| Queued | Durably accepted; dispatch to Running, or cancel/expire before dispatch |
| Running | Executing; may wait for approval, finish, fail or enter Cancelling on cancellation/deadline |
| WaitingForApproval | No privileged action has been authorized; a valid response queues resumption, or the run cancels/expires |
| Cancelling | Cancellation/deadline intent is durable and propagated; release owned resources before Cancelled/TimedOut, or enter Interrupted if uncertain |
| Interrupted | The host lost ownership or the effect of an invocation/cleanup is uncertain; reconcile before any resumption |
| Succeeded | Terminal; the workflow returned a validated accepted result |
| NeedsAttention | Terminal business outcome; rework exhausted or a decision requires a new run |
| Failed | Terminal execution/contract/dependency error, distinct from failed business validation |
| Cancelled | Terminal; cancellation and owned-resource release have been confirmed |
| TimedOut | Terminal; deadline expired and owned-resource release has been confirmed |

The host derives these states from explicit evidence, not MAF `Idle` alone
or the first output event. Missing output is not success. Human rejection
follows the definition's explicit route; the sample approval graph returns
a rejected result rather than running an external action.

#### Persistence and recovery

Use one local host as the sole writer and owner of runs. A SQLite metadata
store holds runs, command deduplication, invocation records, gate decisions,
artifact references and ordered semantic events. Keep large/sensitive input
and artifact contents in a private state directory, referenced by metadata.
MAF JSON checkpoints live in separate per-run directories.

SQLite transactions update a run transition and its semantic event together.
Check the expected run revision when applying commands and late engine
events. A terminal run cannot be revived by a delayed approval or completion;
response/cancellation races resolve through the same serialized transition
boundary.
Use bounded lock waits, parameterized commands and small transactions, with
no network/model call inside a transaction. Microsoft.Data.Sqlite does not
offer true asynchronous I/O: use its short synchronous operations honestly,
not async-looking calls or `Task.Run`. File/network operations elsewhere
remain asynchronous. Local WAL storage is not a shared-network database.

The stores do not form one atomic transaction. Recovery must account for it:

1. Persist an invocation's identity and intent before starting external work.
2. Persist completed output/artifact references before returning a role result.
3. Record an explicit committed checkpoint reference and the invocation
   progress it covers after that checkpoint is available.
4. On restart, mark previously owned active work Interrupted. Rebuild only
   the pinned definition and validate the checkpoint, artifact digests,
   pending gate and deadline.
5. Resume automatically only when reconciliation proves that no in-flight or
   uncovered external effect would be repeated. Otherwise require an operator
   decision. Do not blindly resume the newest file or replay an agent call.

The implementation must correlate checkpoint contents to covered invocation
IDs, not assume all current database rows were included in that checkpoint.
An orphan checkpoint can be adopted only after validation; a missing or
corrupt referenced checkpoint blocks resumption and is reported explicitly.
Durable operator decisions are themselves auditable commands, not edits to
checkpoint JSON.

There are no automatic agent/tool retries initially. A declared idempotent
infrastructure operation may get bounded retries in a later policy. An
uncertain tool outcome needs reconciliation, not another attempt disguised
as business rework. This design offers checkpoint-based recovery, not
exactly-once external actions.

#### Approval and permission boundaries

Use MAF `RequestPort`/`RequestInfoEvent` for workflow-level approval. Publish
a gate only once its pending request can be recovered. The host stores its
request ID, run/definition, subject digest, required operator and expiry.
An authenticated local owner submits a decision through the control boundary.
The host supplies trusted actor context; a field in a request cannot grant
its own authority.
Record that decision transactionally before delivery to MAF.

On restart, match the re-emitted native request to the durable gate. A
previously recorded decision may be redelivered only to that same pending
request. Duplicate identical commands return the recorded outcome; conflicting
or stale decisions are rejected. A changed artifact invalidates its approval.
Engine correlation is verified by the spike; host authorization, expiry and
idempotent delivery are implementation acceptance requirements.

Copilot tool permissions are a separate boundary. Its SDK owns the tool loop
and native permission hooks; workflow approval does not automatically approve
SDK shell/file/MCP actions. Start with deny-by-default role permissions and
preapproved capabilities. Reject unplanned permission requests; do not keep
an SDK callback pending and claim it is a durable MAF gate. Supporting
interactive mid-tool approval is deferred.

Cancellation and timeouts propagate to active invocations and execution
leases with a separate bounded cleanup budget. If cleanup is not confirmed,
record Interrupted with cleanup pending, never a successful cancellation or
timeout. Cleanup is not extra workflow time and cannot start another agent
call. Shutdown stops admission and either drains within its budget or
records interrupted work; it does not kill a user's unrelated CLI processes.

### Artifacts, access and visibility

Use immutable artifact references: a git commit or content-addressed snapshot,
not a moving branch or mutable workspace path. Validate kind, digest, size
and producer before a downstream hand-off. A run's execution lease maps
references to authorized local access; a locator alone grants no permission.

An agent workspace is mutable working state, not the artifact itself. Each
run owns a separate workspace lease; testers/validators consume a snapshot
and get only the temporary write access their tools need. The execution
provider enforces isolation and network policy. A plain process with a tool
allowlist is explicitly not a sandbox and cannot accept untrusted work.
Do not silently fall back to it if an isolation requirement cannot be met.

Retain artifacts while a run, gate or checkpoint references them. A
host-configured bounded retention policy removes only unreferenced artifacts
of terminal runs, never caller repositories. Secrets are injected through
execution configuration, not artifact payloads or run events.

Retain semantic events with per-run sequence numbers for reconnection and
status projections. Traces are diagnostic, not recovery authority. Keep
payload capture off by default; logs contain IDs, operation, status, duration
and safe failure categories rather than raw prompts, generated text or
artifact contents. Graph export plus executor events supports a future live
view, but no workflow dashboard is delivered in this sprint.

### Validation strategy

The controlled suite below is Sprint 1 evidence. The following are acceptance
gates for the subsequent production implementation, not unfinished design
questions or work performed by this spike:

| Area | Required acceptance evidence |
| --- | --- |
| Commands and status | Durable idempotent submission, ordered event reconnection and legal state transitions |
| Real agents | Explicitly opt-in Copilot dev-test-validate run on a disposable real repository; actual tools and test evidence, not controlled responses |
| Artifacts | Digest-bound hand-offs reject missing, stale, oversized or unauthorized results |
| Limits | Aggregate invocation/run limits, queue rejection, deadlines and lease cleanup hold under concurrent work |
| Approvals | Unauthorized/stale/conflicting decisions fail; a committed decision survives a crash before delivery without executing an action twice |
| Recovery | Process termination before/after each persistence boundary; orphan/missing checkpoints and uncertain external actions cannot silently rerun |
| Compatibility | Definition, role, policy or executor identity changes cannot silently resume old work |
| Privacy | Events/traces omit raw content by default; retained state is private and retention does not delete live references |

Use controlled dependencies for deterministic checks. Live acceptance must
use real services, be explicitly opt-in and be reported separately. Failure
of a live test must not be hidden behind a simulated successful result.

## Execution spike

### Scope and dependencies

The hand-built graph is in `Spike\DevTestValidateWorkflow.cs`, with controlled
role implementations in `Spike\ControlledRoles.cs`:

```text
develop -> test -> validate -> finish
   ^        |        |
   +--------+--------+  rework while attempts remain
```

After a rejected result exhausts the budget, `finish` returns
`NeedsAttention`, not acceptance. An infrastructure exception fails execution.
Three total development attempts is a sample setting, not a framework-wide
policy.

| Dependency | Evaluation choice | Reason |
| --- | --- | --- |
| Target framework | .NET 10 | Uses an installed runtime and the matching MAF package asset |
| Workflow engine | `Microsoft.Agents.AI.Workflows` 1.28.0 | Previously investigated candidate; real graph execution, events and checkpoints |
| Role implementations | Controlled asynchronous callbacks | Isolate engine semantics without model variability or paid service calls |
| Checkpoint storage | MAF `FileSystemJsonCheckpointStore` | Verify disk persistence and resumption in another process; not the production run store |
| Tests | xUnit 2.9.3, test SDK 17.14.1, VS runner 3.1.4 | Conventional .NET regression checks |

No Copilot provider, broker, database, Aspire dependency, custom workflow
language or Roslyn package is added. Callbacks are a narrow experiment seam,
not the final agent-runtime contract.

### Verified evidence

Validated on 2026-12-01 with SDK 11.0.100 targeting .NET 10:

| Capability | Observed result |
| --- | --- |
| Conditional routing and loops | Test failure and validation rejection both return to develop |
| Typed hand-offs | Artifact references, passing test evidence and rejection feedback reach the correct role |
| Bounded rework | Test and validation exhaustion both return `NeedsAttention`, including a one-attempt budget |
| Failure separation | A dependency exception produces failure events and no accepted result |
| Independent runs | Two runs overlap inside development and keep their own artifact references |
| Cancellation | Explicit run cancellation reaches the active controlled role and produces no accepted result |
| Execution visibility | Executor start/completion events are observed; Mermaid graph export succeeds |
| Telemetry | Role executor spans are observed through an activity listener; the goal is absent from captured span attributes |
| Disk recovery | A process stops after the development checkpoint; a second process resumes testing and validation without repeating development |
| Approval gating | Downstream execution waits for a typed response; both acceptance and rejection are represented |
| Approval recovery | A second process receives the same pending request ID and can approve or reject without repeating preparation |
| Definition guard | The sample host rejects a mismatched saved definition revision before an executor starts |

All **19 controlled tests pass**. The build passes with warnings treated as
errors, and `dotnet format --verify-no-changes` passes. CLI checks also
confirm exit 0 for acceptance, 3 for exhausted rework and 1 for dependency
failure.

These are real MAF engine executions with synthetic role outputs. They are
**not live multi-agent acceptance**: no code is developed, no project tests
are run by an agent, and `controlled://` references do not identify real
artifacts.

### Limits and unverified behavior

- MAF synchronizes parallel executors at superstep boundaries. The verified
  concurrency case uses separate runs, not independently advancing branches
  inside one graph. Global admission control is not implemented.
- Recovery requires the same topology and executor identities. The sample
  manifest pins a controlled scenario/revision and MAF version, not a
  cryptographic production definition/binding digest.
- The recovery experiment is a controlled stop at a committed boundary,
  not a power-loss test. It does not prove atomic external actions or
  recovery of an interrupted model/tool call.
- The file store is used process-exclusively, with a session lock. Its JSON
  serializer explicitly supports the custom message types. This does not
  establish a general multi-process storage design. Only load trusted state
  directories; checkpoints are not untrusted workflow inputs.
- Graph export describes structure; it is not a live workflow dashboard.
  The activity listener verifies instrumentation, not an external telemetry
  backend or durable event retention.
- Live agent sessions, real workspace access, artifact persistence and
  permissions, host approval authorization/expiry and cleanup after a crash
  remain untested.
- Runtime YAML loading and graph generation are not implemented. Future
  authoring can be evaluated against the same builder entry point.

### Reproduce

Run these commands from the Agentry repository root:

```powershell
dotnet test .\Agentry.Orchestration\Agentry.Orchestration.Spike.slnx -warnaserror
dotnet format .\Agentry.Orchestration\Agentry.Orchestration.Spike.slnx --verify-no-changes --no-restore
dotnet run --project .\Agentry.Orchestration\Spike -- graph

$state = Join-Path $env:TEMP ("agentry-spike-" + [Guid]::NewGuid().ToString("N"))
dotnet run --project .\Agentry.Orchestration\Spike -- checkpoint accepted $state
dotnet run --project .\Agentry.Orchestration\Spike -- resume accepted $state
```

The last two commands execute in different processes. Each fresh run needs
a new state directory. Available scenarios are `accepted`, `test-rework`,
`validation-rework`, `exhausted`, `validation-exhausted` and
`dependency-failure`, `approval` and `approval-rejected`. The last two use a
small separate graph to verify MAF's native request mechanism, not a real
privileged action. Repeat the checkpoint/resume commands with `approval`
to observe the request re-emitted in another process. Use
`run <scenario> <new-state-directory>` instead of `checkpoint` for
uninterrupted execution. The CLI has a 30-second budget.

### Reference material

- [MAF workflow execution and supersteps](https://learn.microsoft.com/en-us/agent-framework/concepts/workflows/builder-and-execution)
- [Executor events](https://learn.microsoft.com/en-us/agent-framework/concepts/workflows/events)
- [Checkpointing and compatible rehydration](https://learn.microsoft.com/en-us/agent-framework/workflows/checkpoints)
- [Graph visualization](https://learn.microsoft.com/en-us/agent-framework/workflows/visualization)
- [Workflow observability](https://learn.microsoft.com/en-us/agent-framework/workflows/observability)
- [Human input and checkpointed requests](https://learn.microsoft.com/en-us/agent-framework/workflows/human-in-the-loop)
- [Copilot sessions, permissions and native tool approval](https://learn.microsoft.com/en-us/agent-framework/integrations/by-component/agent-services/github-copilot)
- [Copilot provider 1.28.0 package and SDK dependency](https://www.nuget.org/packages/Microsoft.Agents.AI.GitHub.Copilot/1.28.0)
- [SQLite provider 10.0.15](https://www.nuget.org/packages/Microsoft.Data.Sqlite/10.0.15)
- [SQLite asynchronous I/O limitations](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/async)

Documentation can evolve independently of packages. The evidence above
applies specifically to the tested 1.28.0 package, not every documented
capability or agent provider.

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

### D3 - Use MAF as the execution engine with thin Agentry run management

**Status:** Selected baseline

**Decision:** Reuse MAF's graph execution, message routing, event
streaming and checkpoint APIs. Add only the run management and execution
adapters needed by Agentry, rather than building another graph engine.

**Rationale:** The controlled spike supports the core execution path. It
does not yet validate the intended live agent runtime or complete recovery.

**Alternatives:** A custom graph engine would duplicate capabilities already
exercised here. A durable engine such as Temporal or Durable Task should be
evaluated if recovery requirements exceed what MAF plus a local host can
safely provide; no comparative execution test has been performed.

**Consequences:** Use the pinned engine for the first implementation and
retain the superstep/checkpoint limitations. Live provider integration and
failure-injection gates must pass before any unattended use; a failed gate
can require revisiting this decision.

### D4 - Keep control commands transport-independent

**Status:** Selected baseline

**Decision:** Implement the in-process command/query boundary described above.
Expose run IDs and application outcomes, not live `StreamingRun` handles.
Keep hosts and transports outside orchestration.

**Rationale and alternatives:** A thin application boundary supports a console
now and a designer later without choosing HTTP, SSE or a broker prematurely.
A separate project/interface for every responsibility is unnecessary.

### D5 - Use fresh Copilot-backed role invocations with explicit hand-offs

**Status:** Selected baseline

**Decision:** Start with the MAF Copilot provider, fresh invocation sessions,
typed results and artifact references. SDK-owned tools retain their native
permission enforcement. Never attach to a user's interactive session.

**Rationale and alternatives:** Explicit context avoids recovery depending on
hidden mutable conversation state. Long-lived per-role sessions and other
providers remain extensions, not prerequisites.

**Consequences:** The provider/package path is documented, not live-tested.
Invalid output is an execution error. Native interactive tool approval is
not represented as a durable workflow gate.

### D6 - Separate operational metadata from MAF checkpoints

**Status:** Selected baseline

**Decision:** One local writer, SQLite metadata and private per-run MAF JSON
checkpoints. Preserve an invocation ledger and use conservative reconciliation
across the non-atomic boundary between stores.

**Rationale and alternatives:** SQLite provides transactional run/gate/event
updates without another service. A file-only journal would require custom
transaction and query logic; a server database is unnecessary for one owner.

**Consequences:** The metadata adapter is future implementation, not delivered
by the spike. A distributed engine/store can be reconsidered if single-host
ownership or explicit interruption handling is insufficient.

### D7 - Pin definitions and treat uncertainty as interruption

**Status:** Selected baseline

**Decision:** Retain immutable definition/binding identity and stable executor
IDs. Resume only from a validated compatible checkpoint after reconciling
external effects. No automatic replay of ambiguous agent/tool actions.

**Rationale and alternatives:** Re-running the newest workflow or trusting
the newest checkpoint file can duplicate external changes.

**Consequences:** Some restarts need operator intervention. Exactly-once
external actions and in-flight graph modification are not promised.

### D8 - Bind artifacts and approvals to immutable subjects

**Status:** Selected baseline

**Decision:** Artifact digests identify the tested/reviewed result. Durable
gates bind operator decisions to the native request and exact subject.
Apply expiry, authorization and command idempotency before delivering a
response. References do not grant filesystem permission.

**Rationale and alternatives:** Mutable branches, plain path strings and
uncorrelated approval messages cannot safely identify what was approved.

**Consequences:** The execution provider must enforce access. Host gate
delivery and artifact validation require implementation tests beyond the
verified MAF request persistence.

### D9 - Bound concurrency, deadlines and cleanup in one local owner

**Status:** Selected baseline

**Decision:** Require explicit admission/queue and invocation limits, rework
budgets, deadlines and a cleanup budget. Persist cancellation intent and
confirm owned resource release before a clean terminal state.

**Rationale and alternatives:** Unbounded parallelism is unsafe; distributed
scheduling and automatic dependency retries are unnecessary for the initial
local use case.

**Consequences:** A provider that cannot meet a required isolation, permission
or cancellation contract cannot silently degrade it. Unconfirmed cleanup
leaves Interrupted work for reconciliation.

### D10 - Separate design evidence from implementation acceptance

**Status:** Selected baseline

**Decision:** Close this design sprint using the documented architecture and
controlled MAF evidence. Require the validation gates above in a separately
approved implementation sprint; do not treat synthetic output as live
acceptance.

**Rationale and alternatives:** Building production storage, a dashboard,
containers or a complete live software factory would exceed this sprint.

**Consequences:** Deferred work is explicit and not hidden behind a claim of
production readiness.

## Explicitly deferred

Input connectors; YAML/config authoring; designer/live management UI;
multi-host ownership; container/network implementation; interactive
mid-tool permission approval; cross-run conversation memory; automatic
integration/merge; and exactly-once external side effects.

No material orchestration design question is left as an unnamed prerequisite.
API type spelling, SQL migration layout and UI transport are implementation
details within the decisions above, not new architecture requirements.

## Completion

The Sprint 1 design deliverable is complete: responsibilities, concepts,
interactions, dependencies, execution semantics, failure/recovery behavior,
approval and artifact boundaries, evidence and implementation acceptance
gates are recorded here. The bounded spike supports the chosen MAF baseline.

This is a completed design sprint, not a completed orchestration product.
The production run manager, SQLite adapter, live role adapter and sandbox
provider are not implemented. Future work requires its own approved sprint.
