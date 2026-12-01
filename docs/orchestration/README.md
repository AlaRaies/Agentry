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
The workflow catalog, library-level active-step observation and live UI are not implemented.

The initial foundation did not add a host or model provider. The separately
approved coding-agent/runtime slice below adds those without restoring the
old experiment. The reusable observation contracts and live UI remain open;
actual live-agent execution and visualization are still Sprint 1 acceptance.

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

## Default coding agents and local runtime

The approved dogfooding setup adds:

```text
src\Agentry.Runtime\Agents\                MAF declarative agent definitions (YAML)
src\Agentry.Runtime\Providers\GitHubCopilot\  Copilot provider for those definitions
src\Agentry.Runtime\                      authenticated HTTP trigger and worker
src\Agentry.AppHost\                      Aspire host for the runtime
tests\Agentry.Runtime.Tests\              controlled API and workspace regressions
```

Agents are defined in MAF declarative YAML (`kind: Prompt`): `developer.yaml`,
`tester.yaml` and `validator.yaml` hold each agent's name, model, instructions
and the host functions it may use. The library ships no role prompts; it
binds any MAF `AIAgent` to a workflow step through `WorkflowAgent`.

`SoftwareDevelopmentExecutor` depends only on MAF abstractions. It asks an
`IAgentFactoryProvider` for a MAF `PromptAgentFactory` scoped to the run's
worktree and workspace functions, loads the three definitions with
`CreateFromYamlAsync`, wraps each agent with MAF's `OpenTelemetryAgent` and
runs `SoftwareDevelopmentWorkflow`. The model provider is chosen once, at DI
registration. A definition that declares a function the host does not
provide fails at creation instead of when the model first calls it.

The registered provider is GitHub Copilot. `CopilotPromptAgentFactory` maps a
declarative definition to the native MAF `GitHubCopilotAgent` (Copilot has no
`IChatClient`, so MAF's `ChatClientPromptAgentFactory` does not apply):
`model.id` becomes the session model, instructions are appended to the system
message and declared functions become the session's only tools. Each agent
owns its Copilot client and stops its runtime when disposed.
`CopilotHostPolicy` holds the client environment and session permission policy.
Every definition uses the user-selected `fusion` alias; change `model.id` to
use another model. GitHub authentication comes from the logged-in
user running the host or a supported host-supplied Copilot token. The client
uses CLI-compatible mode and the host's default Copilot home and keychain;
this is for a trusted local, single-account host, not a multi-user service. A fresh,
owned Copilot stdio runtime starts only for
an admitted coding run, not at application startup. It does not attach to
the assistant's current CLI session. The runtime references Copilot SDK
1.0.34 explicitly and launches its bundled 1.0.112 executable by path,
ignoring inherited `COPILOT_CLI_PATH`; the interactive CLI is not replaced.
The pinned SDK's permission-decision
types are experimental; acknowledgement is scoped to the provider and its
permission tests.

### Start safely

From the repository root in PowerShell, create an access key without putting
its value in source or command history:

```powershell
$apphost = '.\src\Agentry.AppHost\Agentry.AppHost.csproj'
$key = [Convert]::ToHexString(
    [System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
${env:Parameters__agentry-api-key} = $key
$env:Runtime__EnableExecution = 'false'
aspire start --apphost $apphost --non-interactive
aspire wait agentry-runtime --apphost $apphost --non-interactive
aspire describe --apphost $apphost --format Json --non-interactive
```

Use the runtime's actual HTTPS URL from `describe`, not a guessed port.
Keep `$key` private. If no parameter override is supplied, Aspire generates
and persists a secret `agentry-api-key` parameter. Aspire 17 uses its
environment-specific secret store, not the legacy .NET user-secrets path;
CLI secret-management behavior depends on the CLI version.

Starting this setup does not invoke a model. Execution defaults to disabled;
an authenticated POST returns 503 until explicitly enabled. To authorize a
real task later, first commit the runner setup and target changes, authenticate
Copilot for the host process, review the workspace/tool boundary below, and
restart with `Runtime__EnableExecution=true`. The SDK runtime uses the host
account's stored login, not the current interactive conversation.

The AppHost forwards these optional `Runtime__*` settings: `EnableExecution`,
`QueueCapacity`,
`RetainedRuns`, `RunTimeoutSeconds` and `ToolTimeoutSeconds`. Set them before
starting it. Repository/data paths are selected by the AppHost; direct runtime
hosting must configure `Runtime:RepositoryPath`, `Runtime:DataPath` and an
API key of at least 32 characters through host configuration.

### Trigger and inspect an authorized run

After explicitly enabling execution:

```powershell
$apiUrl = '<HTTPS runtime URL returned by aspire describe>'
$headers = @{ 'X-Agentry-Key' = $key }
$body = @{ task = '<small approved development task>' } | ConvertTo-Json
$run = Invoke-RestMethod "$apiUrl/workflows/software-development/runs" `
    -Method Post -Headers $headers -ContentType 'application/json' -Body $body
Invoke-RestMethod "$apiUrl/runs/$($run.runId)" -Headers $headers
```

POST returns 202 and a run ID/location, not a finished task. GET reports
Queued, Running, Completed, NeedsRework, Exhausted, Failed, Cancelled or
TimedOut. Invalid input returns 400, invalid/missing keys 401, unknown runs
404 and capacity exhaustion 429. `/health` is intentionally unauthenticated.
The public failure code omits internal exception messages; diagnostic causes
remain private in the bounded in-memory entry. Request/viewer disconnects do
not own the background run's cancellation token.

This first host has one active worker, four queued slots and 20 retained
in-memory snapshots by default. It uses a 900-second run deadline,
120-second per-command deadline, 100 workspace-tool calls per run and the
workflow's existing three-cycle limit. Shutdown cancels pending work without
starting it. Timeout/cancellation states follow the executor settling; they
are not a universal proof that arbitrary external descendants or remote
services stopped. There is no user cancellation endpoint or durable queue.

### Workspace and evidence policy

Each run requires a clean source checkout and creates one
`agentry/<run-id>` branch/worktree at its pinned HEAD. All three role agents
share that worktree; they do not switch branches or modify the runner's
original source checkout through the supplied file tools. Keep the runner
build outside the worktree it edits.

Only explicit host tools are available. SDK repository configuration discovery,
skills, plugins and SDK session persistence are disabled; each definition
instead tells its agent to read the worktree's `.github/copilot-instructions.md`
through the workspace read tool. Built-in shell/
filesystem/network permission requests, undeclared tools and requests requiring
managed approval are rejected. Tool calls check the assigned branch. Files
must remain inside the worktree; traversal, reparse points, Git metadata,
build output and common secret paths are excluded. Reads are bounded to
32 KiB and directory enumeration is bounded. The developer declares
`workspace_write_file`; the tester declares `workspace_write_test_file`, which
writes only under `tests`; the validator declares no write tool, only
`workspace_write_review_report`, which writes to the run evidence directory.

The check tool accepts only fixed restore/build/test/format commands targeting
`Agentry.slnx`; it accepts no shell text or extra arguments. Bounded real
stdout/stderr, exit codes and private report references are returned to agents.
`workspace_read_check_report` lets subsequent roles read the actual result
behind a report reference from this run, rather than trusting another agent's
summary. Agents still decide which checks and tools their task needs.

The default private data root is `.agentry`, excluded from Git. Worktrees are
under `worktrees\<run-id>`; reports and the returned `attempt.json` are under
`runs\<run-id>`. The owned Copilot client uses the host's Copilot home rather
than a private per-run SDK data directory to access the signed-in account.
Agent artifact references are not automatically fetched.
Failed runs retain whatever workspace/reports were already created; a
successful executor return is required to save its attempt. There is no
automatic commit, push, merge, workspace deletion or disk-retention cleanup.
The operator must inspect and prune these private artifacts/worktrees.
Restarting the host loses its in-memory run inventory; saved attempts support
a fresh retry, not automatic checkpoint recovery.

**This is trusted-local development tooling, not an OS sandbox.** A .NET
restore/build/test can execute repository code with the host account's
permissions, read its files and access the network. A compromised repository
or agent is not isolated by the tool allowlist. Do not expose this service
publicly or use it for untrusted workloads. The runtime access key and inherited Copilot runtime override are removed
from the owned Copilot child-process environment. Inherited `OTEL_*` and
`COPILOT_OTEL_*` settings are also removed to avoid automatically exporting
agent content; this does not override organization-managed policies.
This filtering is not a
substitute for a future sandbox and credential/network isolation policy.

### Verified setup and remaining acceptance

The complete solution builds with zero warnings/errors and passes formatting.
There are 58 passing regressions: 29 library tests through controlled clients/
native MAF and 29 runtime tests covering transport/auth, admission, lifecycle,
permission decisions, SDK client construction, runtime/telemetry overrides
and actual Git workspace-tool boundaries.

Aspire startup/readiness was verified with the installed CLI 13.6.5 and
generated Aspire 17.0.0 packages. Against the actual HTTPS runtime:
health returned 200, an unauthenticated trigger 401, an authenticated disabled
trigger 503 and unknown-run lookup 404. The validation AppHost was stopped.

The first authorized dogfooding submission targeted the core-only subset of
S1-06 at pinned runner commit `b236925`, with a 300-second run deadline,
60-second command deadlines and no automatic reruns. The host became healthy,
accepted the request and created an isolated worktree. Run
`b2509ffd-c554-4aae-be9c-2ecea1dd9f48` then failed at SDK construction before
client startup, model inference, file edits or check reports: Empty mode
required an explicit `BaseDirectory`. A regression reproduced that exact
constructor exception; the initial fix supplied a private data directory
per run but did not make the signed-in credentials available.
The owned AppHost was stopped. The corrected configuration has not been
successfully live-accepted; this is failed acceptance plus a controlled fix,
not a successful coding workflow.

An authorized retry failed with a protocol mismatch. A later startup-only
comparison established the cause: `COPILOT_CLI_PATH` from the interactive
session directed SDK 1.0.14 to the newer installed CLI, not to its compatible
bundled runtime. The previous diagnosis blaming the bundled runtime was
incorrect. The SDK was updated to 1.0.34 and runtime selection was pinned;
the real bundled runtime handshake now succeeds despite that override, without
a model request. The authentication status of this host was false.
At the user's request, a subsequent single bounded retry invoked the actual
workflow executor directly against a clean disposable snapshot. It reached
the first developer step, but model resolution failed because the session
had no authentication information or custom provider. No agent edits or
check reports were produced. The exact exception is retained privately.
Startup-only comparisons found that Empty mode disables system keychain access
and that the private Copilot home did not find the existing login. With user
approval, Agentry now uses CLI-compatible mode and the default Copilot home.
The actual Agentry client now reports authenticated on this host in a
startup-only check, without a model request. Inherited content-capturing SDK
telemetry is filtered. This is not a successful coding workflow.

Run `dc96b26d` (direct host, nested disposable clone) reached real agent
execution: the developer created catalog and test files, and checks ran. Builds
inside its worktree failed with `MSB3030` because the nested path exceeded
Windows `MAX_PATH` (260 characters); the same files built and passed 64 tests
through a short junction. The workflow failure itself was undiagnosable because
`RunCoordinator` logged only the exception type name. That was a defect in our
code: failures are now logged with the exception object and recorded on the
`workflow.run` span, timeouts/cancellation are logged, and workflow failures
name the failing step while preserving the inner exception.

Run `2d1e912f`, the first run through the Aspire AppHost, then exposed the real
cause in Aspire structured logs: the `develop` step result failed JSON parsing
at `'I'`. `AgentResponse.Text` concatenates every message, including progress
narration that tool-using agents send before their final JSON. Result mapping
now parses only the final text message and reports message counts/lengths,
not agent content, when it is invalid.

Run `70f81022` then completed Dev → Test → Validate with `Completed`
outcomes, but independent verification found 3 of the agent's 4 new catalog
tests failing (its helper built an invalid workflow). The three test reports
said `ExitCode: 0` with empty output: on a never-restored worktree,
`dotnet test Agentry.slnx --no-restore` exits 0 without running anything, and
the agents never ran `restore`. The `build` and `test` checks now restore
implicitly, and a regression test proves an unrestored failing test is
reported as failed.

Run `62a9d202` (Aspire AppHost) then completed Dev → Test → Validate with
truthful evidence: each test report ran 68 tests (35 orchestration, 33
runtime), all passing, and independent re-verification of the worktree
reproduced 68/68 plus clean formatting. The developer produced
`WorkflowCatalog` (ordinal registration order, ordinal lookup, duplicate
rejection, `KeyNotFoundException` for unknown IDs) with five focused tests.
That run also showed child test hosts inheriting the runtime's `OTEL_*`
settings and exporting their logs as `agentry-runtime`; `ProcessRunner` now
removes `OTEL_*` variables from child processes. The catalog changes remain
uncommitted in the run worktree pending review; live UI visibility is still
pending.

Reviewing `62a9d202` showed the code was correct but not mergeable (the
exception named the wrong parameter, and the test asserted the same wrong
name; public API documentation was missing) and that the run left no
reviewable artifact. Causes and changes:

- Role instructions were generic. Each role now has explicit exit criteria:
  the developer maps requirements to code and tests and runs restore, build,
  test and format after its last edit; the tester derives tests from the task
  independently and confirms the test report executed them; the validator must
  read the diff and changed files, map every requirement to evidence and list
  severity-rated findings.
- Repository conventions were never loaded because configuration discovery is
  disabled. At the time, the runtime appended `.github/copilot-instructions.md`
  to every role's instructions; the declarative definitions now tell each agent
  to read it through the workspace read tool instead.
- The tester and validator received the predecessor's "Completed" claims. They
  now use `HandoffView.ArtifactsOnly`; the developer keeps the full view so it
  receives rework feedback.
- The validator now writes its review through `workspace_write_review_report`,
  which saves `<id>-review.md` in the run evidence with a host-generated header
  (base commit, `git diff --stat`, working tree status). A validator approval
  that does not reference a report written during the same invocation fails
  the run as invalid agent output.
- Workspace function calls are logged with function, branch, duration and
  failure, and checks with their exit code and report reference; arguments and
  contents are never logged. Agent invocations are traced by MAF's
  `OpenTelemetryAgent`.

All three roles still use the same configured model; model selection is
deferred.

Run `30394f9f` (commit `871c54b`) exercised these changes. Repository
conventions were loaded; the developer ran restore, build, test and format
twice; the tester added tests and reran the checks; the validator read the diff,
eight files and the check reports, then wrote a review report with a
requirement-to-evidence table and no findings. The resulting
`AIWorkflowCatalog` has XML documentation, accurate argument exceptions, a lock
and eleven convention-named tests; independent re-verification reproduced
82/82 tests (44 orchestration, 38 runtime) and clean formatting. The run used
95 of its 100 workspace-tool calls (developer 49, tester 27, validator 19), so
a rework iteration would exhaust the run budget. The review header's
`git diff --stat` omits untracked files; the status section lists them.

The host provides run-level polling and safe run metadata logs/OTLP spans,
not the reusable workflow catalog, active-step/invocation inventory, live
event feed or agent graph. Aspire's resource graph is not workflow/agent
visualization. Those Sprint 1 deliverables and real-agent acceptance remain
open. The authorized first task is the small core catalog slice. DI/runtime
registration remains a separate contract decision; catalog implementation and
successful live execution are still pending.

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

Agentry creates a fresh session with `CreateSessionAsync` for every step
invocation and passes it to RunAsync, so no step inherits another step's
conversation. It never restores an old agent session during a retry.
`HandoffView.ArtifactsOnly` withholds the predecessor's message, outcome and
comment and passes only artifact references; use it for independent checking
steps so they judge evidence rather than claims. The default `Full` view
passes the whole predecessor result, which a reworking step needs for
feedback. Share one WorkflowAgent binding wherever the same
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
