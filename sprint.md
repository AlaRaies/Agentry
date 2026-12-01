# Agentry - Sprints

## Purpose and current scope

Track the goals, items, expected outputs and progress of the orchestration
layer. The broader architecture stays in [plan.md](plan.md); agreed layer
responsibilities and open decisions are in
[docs/orchestration/README.md](docs/orchestration/README.md).

Refined on 2026-12-01 following the code-first API, dual agent-binding,
workflow-catalog and live execution-tracking discussion.

The user authorized starting Sprint 1 on 2026-12-01 after committing the
rules and planning changes. S1-03 is now in progress: settle the concrete
setup and public contracts before implementation. This does not approve
unresolved API, dependency, provider or host/UI choices. Sprints 2 and 3
remain proposed delivery slices, not implementation approval.

The user subsequently approved the first library workflow and the authoring/
native-execution subset it needs: declared outcome edges, a configurable
three-cycle limit and saved attempt data that starts a new run. The later
approved dogfooding setup adds default coding agents, a Copilot `fusion`
runtime and Aspire hosting. Broader catalog/observation/UI decisions remain
open; the host does not close those deliverables.

## Tracking rules

- Sprint statuses: Draft, Approved, In progress, Blocked, Completed.
- Item statuses: Pending, In progress, Blocked, Done.
- Get approval before starting a sprint. Proposed API examples are not
  finalized contracts or permission to add dependencies.
- Update item status, evidence, blockers and progress together. Counts are
  completed work items, not effort or delivery percentages.
- Respect item prerequisites; items without a prerequisite can progress
  independently within an approved sprint.
- Complete a sprint only after its outputs and acceptance are verified.
  Do not substitute framework experiments for delivered library behavior.
- Keep controlled regression, real-engine integration, live-agent acceptance
  and UI evidence separate. Live service usage remains explicitly opt-in.
- Keep later features in their sprint or the unscheduled backlog; discuss
  scope changes instead of silently expanding the active sprint.

## Sprint overview

| Sprint | Name | Status | Progress |
| --- | --- | --- | --- |
| 1 | Code-first orchestration and live execution foundations | In progress - authoring and approved dogfooding host | 2 of 12 items done; native workflow and local host verified, live/UI acceptance open |
| 2 | Concurrent execution and observation hardening | Draft | 0 of 6 items done |
| 3 | YAML authoring through the validated orchestration API | Draft | 0 of 6 items done |

Sprint 2 depends on validated Sprint 1 foundations. Sprint 3 is proposed after
Sprint 2 so YAML uses a stable, exercised contract; its scope must be reviewed
again against what the code-first implementation actually supports.

The previous Sprint 2 experimental real-agent draft is superseded. The
reference workflow's real-agent acceptance belongs to Sprint 1 below, not
to another console experiment. Storage, recovery and a Copilot-only runtime
from the earlier draft were not approved requirements. The subsequent
explicitly approved local Copilot runtime below is a bounded dogfooding
consumer, not approval of that older draft.

## Sprint 1 - Code-first orchestration and live execution foundations

**Status:** In progress - approved authoring/reference-workflow slice

### Goal

Deliver the first reusable Agentry.Orchestration library: author and register
workflows through an Agentry code API, use either agent-binding mode, execute
the default software-development workflow through MAF, and observe actual
workflow runs and active agents live.

### Scope

Included:

- Agree the physical library/test/host structure, minimal compatible
  dependencies, public contracts, ownership and live UI integration.
- Implement the public authoring subset needed by develop -> test ->
  validate, including result handoffs and bounded conditional rework.
- Accept an existing `AIAgent`, or build an agent from an `IChatClient`,
  instructions and tools. Both modes use the normal execution path.
- Register/discover multiple definitions, execute by identity, and inspect
  independent runs, step executions and agent invocations.
- Expose current state and live events with explicit initial limits,
  observation lifetime and snapshot/feed consistency.
- Validate the registered reference workflow through the real engine and
  the approved UI/observability integration.

The library is not a console executable. The approved separate runtime and
Aspire AppHost are consumers; live workflow/agent UI integration remains
undecided. Use src for production projects, tests for test projects, docs for
technical documentation and .github for Copilot instructions. The user
removed the old experiment; do not restore it as the library.

The reference workflow is not allowed to pass a native MAF graph factory
through an apparent Agentry wrapper. It must exercise the public authoring,
agent-binding, registration and execution capabilities.

Excluded: YAML loading, a visual designer, planner implementation, event/input
connectors, output/merge automation, sandbox provisioning, distributed
scheduling and automatic crash recovery. Existing-agent integration does not
require all providers to expose their internal tools/tokens.

### Expected outputs

- A reusable library with approved dependencies and cohesive internal
  responsibilities; no project/interface per conceptual box.
- An Agentry code-authoring API, both agent-binding modes and a catalog for
  more than one workflow definition.
- A default development workflow with explicit results/evidence, feedback
  and bounded rework, registered as an ordinary consumer.
- Run/step/invocation identities, accurate active/terminal states, explicit
  cancellation and bounded observation behavior.
- Actual live UI visibility for independent runs and their active agents,
  backed by current state and execution events, plus diagnostic telemetry.
- Focused regression tests, real-engine integration and explicitly opt-in
  real-service acceptance with truthful evidence.
- Updated layer usage/limitations documentation and
  [Copilot instructions](.github/copilot-instructions.md) coding/security rules.

### Work items

| ID | Item | Expected result | Status | Prerequisites / evidence |
| --- | --- | --- | --- | --- |
| S1-01 | Record the agreed layer responsibilities | Code-first abstraction, dual agent bindings, catalog, tracking and deferred authoring are distinguished from implementation choices | Done | Refined layer README and project plan; exact APIs/host remain open |
| S1-02 | Record contributor rules | SOLID, Clean C#, security, justified patterns, standard repository layout, SUT test naming and AAA are explicit | Done | .github/copilot-instructions.md, .editorconfig and .gitattributes; nullable/SDK/style analysis and warnings-as-errors verified on the foundation build; architecture/security still require review and behavior tests |
| S1-03 | Agree the implementation contracts and setup | Public authoring/execution/query/event contracts, concrete projects, compatible dependencies, agent ownership and host/UI are approved | In progress | First-workflow contracts and subsequent default agents/native Copilot fusion runtime/Aspire setup approved; catalog, reusable observation and live UI contracts remain open |
| S1-04 | Implement code-first workflow authoring | Agentry constructs the needed native MAF graph internally; handoffs and conditional rework are expressible without caller MAF graph wiring | In progress | Approved subset implemented: AIWorkflowBuilder validates/freezes outcome routes; AIWorkflow compiles and executes a native MAF graph; no catalog/UI acceptance claimed |
| S1-05 | Implement both agent-binding modes | Supplied agents and IChatClient-configured agents participate in steps with explicit client/session ownership and cancellation | In progress | Both WorkflowAgent constructors exercised through MAF with controlled chat responses; tools remain agent-selected; default session handling delegated to backend; shared binding serializes calls; broader factory policies remain open |
| S1-06 | Implement the workflow catalog | Multiple definitions can be registered, listed and selected; registration has no execution side effects | Pending | Core-only catalog dogfooding task authorized: ordinal IDs, duplicate rejection and explicit unknown IDs; first submission failed before agent execution, producing no catalog changes. DI/input metadata decisions remain open |
| S1-07 | Implement execution tracking and observation | Runs, repeated step executions and agent invocations have correlated state queries/live events, including opaque supplied agents | Pending | Host-only bounded run queue/snapshots now exist; reusable run/step/invocation tracking and snapshot/feed contracts remain unimplemented; requires S1-04, S1-05 and S1-06 |
| S1-08 | Register the default development workflow | Develop/test/validate and bounded rework use the public API, real result contracts and the normal registration/execution path | In progress | Library definition implemented through the public builder; Dev/Test/Validate and all rework branches, exhaustion and saved-attempt retry verified; catalog registration and live role/tool/task acceptance still pending |
| S1-09 | Integrate live execution visualization | Approved host/UI shows multiple actual runs and their active agents, with correlated diagnostic telemetry | Pending | Requires S1-07 and S1-08, using host/UI approved in S1-03; report capability gaps rather than substitute static graphs |
| S1-10 | Verify reusable behavior through the real engine | Focused tests cover bindings, catalog, routing/handoffs, state, opaque agents, concurrency, failures and cancellation through Agentry | In progress | 72 cases pass: 30 library cases and 42 host cases, including bundled runtime/telemetry selection, failure logging with the original exception, final-message result parsing, truthful test checks on unrestored worktrees, child-process telemetry isolation, artifacts-only handoffs, declarative agent definitions bound to host functions (unknown functions and missing models rejected) and the validator review report gate. Actual client startup reports authenticated; catalog/active-state/live-provider/UI checks remain pending |
| S1-11 | Perform opt-in real-agent acceptance | An approved disposable development task produces real artifacts and independent test evidence; its active agents/runs are visible live | Pending | Runs dc96b26d and 2d1e912f reached real agent execution but failed: MAX_PATH in a nested clone, then result parsing of concatenated agent narration (seen via Aspire logs after fixing swallowed exceptions); run 70f81022 completed but its test evidence was false (`test --no-restore` exits 0 unrestored), now fixed; run 62a9d202 completed with real 68/68 test evidence, independently re-verified; review found it correct but not mergeable (wrong exception ParamName, no API docs) and no review artifact, so role exit criteria, repository conventions, artifacts-only handoffs for tester/validator, fresh sessions per step, a host-gated review report and tool-call logs were added; rerun 30394f9f completed with a requirement-mapped review report and documented, thread-safe AIWorkflowCatalog (82/82 re-verified) but used 95/100 tool calls, leaving no budget for rework; agents were then moved to MAF declarative YAML with a provider-neutral executor (Copilot registered as one MAF PromptAgentFactory provider); run bab9036c on that design completed in 3.7 minutes with invoke_agent spans per role, a requirement-mapped review report and 83/83 tests independently re-verified; live UI visibility not claimed |
| S1-12 | Review and close the foundations | Scoped build/tests/format checks, documented evidence, usable examples and limitations satisfy the sprint acceptance | Pending | Requires S1-10 and S1-11; do not close while live execution/UI acceptance is blocked |

### Acceptance

- A consumer registers the default workflow without using MAF graph or
  executor APIs. The optional existing-agent path may accept MAF `AIAgent`.
- Both construction modes execute through the Agentry path. Controlled
  integration can cover both deterministically; document which backend
  actually received live-service acceptance.
- The catalog holds multiple definitions. A small non-development workflow
  in integration tests verifies the core has no hard-coded software roles.
- At least two reference-workflow runs overlap without mixing their input,
  results, conversations or invocation state. Stay within agreed limits;
  this proves correctness, not large-scale capacity.
- Queries and the UI identify the active agent while an opaque supplied
  agent invocation is in progress, without requiring internal telemetry.
- Handoffs, rejection/rework, exhaustion, dependency failure and cancellation
  are distinguishable. A cancellation request alone never proves that an
  external invocation ended.
- Viewer attachment uses the agreed snapshot/feed contract, and closing a
  viewer does not cancel or alter execution.
- A live reference task uses real artifacts and independent acceptance
  checks, not synthetic references or an agent's success claim alone.
  Retain sensitive evidence privately and publish only a safe summary.
- Actual run/step/agent changes appear in the approved UI. Topology export,
  console logs or a span-listener test alone are insufficient.

### Progress

- Completed: 2 of 12 items. The approved authoring/reference-workflow slice
  is implemented; the broader acceptance of these items remains open.
- Current evidence: 58 regressions pass; full build has zero warnings/errors
  and formatting passes. Default role presets and a native Copilot-backed
  runtime are implemented. Actual Aspire startup/readiness and HTTPS
  health/auth/disabled-trigger checks passed; the validation AppHost stopped.
  One authorized S1-06 submission at pinned runner `b236925` failed before
  SDK startup/model inference because Empty mode lacked an explicit private
  data directory. The constructor failure was reproduced; the initial private
  directory fix did not provide the signed-in credentials. No agent edits or successful task result;
  the owned AppHost stopped.
- One authorized retry failed on a protocol mismatch. Startup-only probes
  showed SDK 1.0.14 inherited `COPILOT_CLI_PATH` and started the newer installed
  CLI; its bundled runtime successfully handshakes. The previous claim that
  the bundled runtime was mismatched was incorrect. SDK 1.0.34 now explicitly
  starts its bundled runtime and filters inherited content-capturing telemetry;
  startup handshake passed without inference, but authentication reported false.
- A further user-requested retry invoked the actual workflow executor against
  disposable snapshot `de5c77c`, with a 300-second deadline. It reached the
  developer step, then model resolution failed because the session had no
  authentication information or custom provider. No code edits or check
  reports resulted. Startup-only comparisons traced credential discovery to
  Empty mode disabling the system keychain and the per-run home not finding the
  existing login. The approved local setup now uses CLI-compatible mode and
  the host's default Copilot home. The actual Agentry client reports
  authenticated in a startup-only check; live agent acceptance remains pending.
- Blockers: Catalog/observation contracts, live UI integration and the live
  acceptance task/setup remain open. Parallel DevUI and SignalR/graph
  research is documented in the layer README; runtime checks remain required.
- Scope change: Code-based authoring now belongs to Agentry's public API;
  callers do not build MAF graphs. Catalog and run/agent visibility are
  first-class deliverables. YAML stays later within the same library.

### Outcome

Open. The removed experiment's 19 historical controlled tests are engine
evidence, not acceptance of these deliverables. They are not runnable in the
current tree. The new library executes the reference workflow through MAF;
its regression cases are controlled evidence, not live-agent
acceptance. Catalog registration, active-run tracking and UI remain unfinished.

### Next slice proposal - workflow catalog and registration

**Status:** Core-only S1-06 task authorized for one bounded dogfooding attempt.
The attempt failed at SDK construction before any agent ran; no catalog code
was produced. The broader DI/host registration portion of S1-08 remains proposed.

The approved prerequisite setup is implemented: library-owned default
develop/test/validate definitions, configurable `fusion` models, an authenticated
HTTP trigger/status host and Aspire hosting. Execution is off by default.
Each actual run will use a clean, pinned source commit and its own shared
branch/worktree; agents choose their tools and no automatic commit/merge runs.
The current host has one active worker and run-level polling only. It is not
an OS sandbox, workflow catalog, event feed or live agent viewer. See the
layer README for limits, setup and private evidence handling.

The runner setup was committed as `b236925`. The user authorized a small
current-sprint task with limited usage. Exactly one real HTTP run was submitted
with a five-minute deadline and no automatic reruns. Its isolated branch is
`agentry/b2509ffdc5544aaebe9c2ecea1dd9f48`; it has no agent changes. The missing
SDK data-directory fix is verified without model calls, but a corrected live
run remains unverified. Dev/Test/Validate were not replaced with assistant
subagents or manually implemented catalog code. Live acceptance/UI work remains
tracked separately rather than inferred from controlled regressions.

**Goal:** A host registers multiple Agentry workflow definitions, lists the
available definitions/topology and selects one by identity for normal execution.

Proposed scope:

- Reuse AIWorkflow.Id and the existing immutable definitions. Propose
  case-sensitive ordinal identities, reject duplicates and report unknown
  identities explicitly; no silent replacement or versioning scheme.
- Add a small in-memory catalog with read-only discovery and lookup.
  Registration must not invoke agents, access artifact links or start runs.
- Provide the host registration seam in the agreed AddAIWorkflow direction.
  Review DI lifetime/dependency requirements before implementation; do not
  introduce a host project, agent factories or new ownership rules implicitly.
- Register SoftwareDevelopmentWorkflow through this path rather than
  adding a special development-only catalog or execution route.

Acceptance: register the development definition and a non-development
definition, list/select both, reject duplicates, handle missing identities,
prove registration has no execution side effects, and execute a selected
definition through the existing native MAF path. Preserve the existing
regressions and run build/format checks.

Not included: planner/event selection, YAML, persistence, runtime run inventory
or a UI. After this slice, agree S1-07's run/step/invocation identities,
state queries, bounded event feed and snapshot/reconnect behavior. Then wire
the approved host/live viewer in S1-09; SignalR remains a researched candidate,
not an already selected dependency.

## Sprint 2 - Concurrent execution and observation hardening

**Status:** Draft

### Goal

Make the validated layer reliable under an agreed concurrent workload and
observer/control races. Extend the live visibility already delivered in
Sprint 1; do not postpone the first working execution view to this sprint.

### Scope

Requires accepted Sprint 1 foundations and separate sprint approval.
Strengthen aggregate run/invocation limits, lifecycle handling, slow/live
observers, reconnect behavior and operational inspection.

Define the test workload, resource budgets and success thresholds before
claiming scale. Reconnect guarantees apply within the explicitly supported
observation lifetime; host-restart recovery is not implied.

Excluded: multi-host scheduling, a durable database/broker by default,
automatic replay of interrupted tools, new input connectors and YAML.
Human approval, pause/resume and durable recovery remain separately scoped
capabilities rather than implicit meanings of "execution control."

### Expected outputs

- Verified aggregate execution limits and explicit behavior at capacity.
- Safe agent/session reuse or factory behavior under concurrent execution.
- Consistent current-state/live observation under reconnect and slow clients.
- Accurate cancellation/failure outcomes despite late completion events.
- A useful concurrent-run/agent view and measured operating limits.

### Work items

| ID | Item | Expected result | Status | Prerequisites / evidence |
| --- | --- | --- | --- | --- |
| S2-01 | Agree the concurrency and observation workload | Run/invocation counts, durations, observers, limits, retention and capacity behavior have measurable acceptance thresholds | Pending | Requires accepted Sprint 1 and Sprint 2 approval; do not invent performance targets |
| S2-02 | Harden bounded execution and agent lifetimes | Aggregate limits hold; admission at capacity is explicit; supplied/shared agents and constructed sessions follow their concurrency contracts | Pending | Requires S2-01 |
| S2-03 | Harden state and cancellation races | Late events, deadlines and cancellation cannot produce contradictory terminal states or hide active external calls | Pending | Requires S2-01; retain explicit uncertainty when termination is unconfirmed |
| S2-04 | Harden observer consistency and reconnect | Snapshot/feed transitions, ordering, retention gaps and slow consumers have tested behavior without unbounded buffers or lost execution ownership | Pending | Requires S2-01; no durable replay claim without a separately approved store |
| S2-05 | Extend operational visualization | The view distinguishes runs, active invocations, repeated steps, durations and failures under the agreed workload | Pending | Requires S2-02 through S2-04; use the approved integration instead of starting a second UI |
| S2-06 | Measure, verify and document limits | Workload/race checks, build/tests/format checks and UI evidence pass; supported scale and limitations are reported honestly | Pending | Requires S2-02 through S2-05; live load needs explicit service authorization |

### Acceptance

- The agreed workload stays within configured active-work and buffering
  bounds; reaching capacity does not silently drop work.
- Concurrent runs do not share mutable conversation or result state
  accidentally, including when a caller supplies reusable agent objects.
- Reconnecting observers can identify current running agents and detect
  any unsupported history gap under the documented retention contract.
- Cancellation/deadline/completion races leave consistent state without
  claiming an opaque backend stopped before confirmation.
- UI counts and active agents match the execution/query/event evidence.
- Document measurements and the environment. Two overlapping runs from
  Sprint 1 are not evidence of arbitrary-scale readiness.

### Progress

- Completed: 0 of 6 items.
- Current focus: Draft only.
- Blockers: Sprint 1 acceptance, workload agreement and sprint approval.
- Scope changes: Replaces the old experimental Sprint 2 draft; no database,
  scheduler or provider is selected.

### Outcome

Pending. Success establishes a measured concurrent runtime slice, not a
distributed or crash-resilient production platform.

## Sprint 3 - YAML authoring through the validated orchestration API

**Status:** Draft

### Goal

Allow a workflow file to configure the same capabilities as the supported
code-first API, inside Agentry.Orchestration, without exposing native MAF
graph wiring or creating a second execution model.

### Scope

Requires accepted earlier foundations, a review of the actually supported
authoring features and separate sprint approval.

Agree a limited YAML vocabulary covering the reference workflow: workflow
identity/input, steps, agent/capability references, connections, result
handoffs and conditional rework. Host configuration supplies registered
clients, agents and tools; the file does not create arbitrary runtime objects
or contain credentials.

File loading validates and constructs a definition; execution remains an
explicit separate operation through the existing catalog/runtime path.
Provider-backed agent construction can be configured through registered
client references, instructions and tools, subject to the agreed schema.

Excluded: arbitrary C# compilation, arbitrary expression/code execution,
automatic LLM generation, a visual designer, hot reload and changing the
graph of an already-running instance.

### Expected outputs

- An approved, documented YAML contract for an explicit feature subset.
- File loading, validation and capability binding in the same library.
- Construction through the already validated Agentry authoring path.
- A YAML form of the reference workflow with equivalent execution and live
  visibility to its code-defined counterpart.
- Focused negative tests and actionable configuration errors.

### Work items

| ID | Item | Expected result | Status | Prerequisites / evidence |
| --- | --- | --- | --- | --- |
| S3-01 | Agree the YAML contract and dependency | Supported fields, schema compatibility, references, limits, examples and parser choice are reviewed before implementation | Pending | Requires earlier sprint acceptance and Sprint 3 approval; no parser dependency is preselected |
| S3-02 | Implement file validation and binding | Malformed/unsupported definitions, unresolved clients/agents/tools and invalid links produce useful errors before agent execution | Pending | Requires S3-01; parsing/loading does not start workflows or tools |
| S3-03 | Map YAML to the existing authoring path | Valid files construct/register workflows using the same capabilities and rules as code-defined registrations | Pending | Requires S3-02; do not introduce a separate graph executor |
| S3-04 | Express the development workflow in YAML | Both agent-binding modes are represented through configured bindings; handoffs, feedback and bounded rework preserve the code workflow's behavior | Pending | Requires S3-03 |
| S3-05 | Verify parity, validation and visibility | Focused tests compare observable outcomes, supported routing and run/agent tracking; invalid files cannot trigger side effects | Pending | Requires S3-03 and S3-04; label controlled versus opt-in live evidence |
| S3-06 | Document usage and close the slice | Examples, supported subset and limitations are clear; relevant build/tests/format checks and UI acceptance pass | Pending | Requires S3-05 |

### Acceptance

- A host can register a file-defined workflow without calling MAF graph APIs.
- Valid code and YAML definitions use the same execution/tracking path and
  produce equivalent observable results for the agreed reference cases.
- Existing-agent references and provider/instructions/tools construction
  remain available without embedding secrets or serialized live clients.
- Unsupported patterns and malformed/unresolved configuration fail clearly
  before dispatch, rather than silently changing the workflow.
- YAML-defined runs and their active agents appear in the same live view.
- Document limitations instead of implying support for all MAF patterns,
  arbitrary runtime code or in-flight graph modification.

### Progress

- Completed: 0 of 6 items.
- Current focus: Draft only; no format/parser selected.
- Blockers: Earlier acceptance, supported-vocabulary agreement and approval.
- Scope changes: YAML is a later capability of the existing library, not a
  prerequisite for the manually authored workflow.

### Outcome

Pending. Success adds another authoring input, not another runtime or a
general-purpose workflow language.

## Unscheduled capabilities

These are discussion topics, not additional approved sprints:

- Visual workflow authoring and AI-generated definitions through the same
  supported construction/validation path.
- Planner-based selection from the catalog and event-trigger/input adapters.
- Persistence, durable event replay, compatible restart recovery and
  reconciliation of uncertain external actions.
- Human approval gates and any additional operational controls.
- Distributed ownership, measured larger-scale scheduling and deployment.
- Workspace/sandbox providers and output/integration/merge workflows.

## Sprint template

Copy this structure only after agreeing a new delivery slice:

### Sprint <number> - <name>

**Status:** Draft

#### Goal

The coherent outcome this sprint should achieve and why it matters.

#### Scope

Included/excluded work, actual prerequisites and decisions needing approval.

#### Expected outputs

Deliverables with observable acceptance criteria, not implementation claims.

#### Work items

| ID | Item | Expected result | Status | Prerequisites / evidence |
| --- | --- | --- | --- | --- |
| S<number>-01 | <work item> | <verifiable result> | Pending | <prerequisite or none> |

#### Acceptance

Concrete behavior and evidence required before declaring the sprint complete.

#### Progress

- Completed: 0 of <total> items; an item count, not an effort estimate.
- Current focus: Not started.
- Blockers: Record required decisions and dependencies.
- Scope changes: None.

#### Outcome

Pending until deliverables and acceptance are verified.
