# Agentry contributor rules

## Scope and approval

- Implement only the approved sprint scope. Ask before changing architecture,
  selecting dependencies or adding projects outside that scope.
- Distinguish proposals, approved decisions, implemented behavior and verified
  behavior. Do not turn a proposal into a decision by writing it into a README.
- Do not mark a sprint complete because a demonstration works. Verify the
  actual deliverables and acceptance criteria.
- Do not delete, replace or promote experimental code without agreeing on
  what should be retained.

## Architecture and extensibility

- Keep reusable orchestration in a class library. Put process startup and
  host-specific configuration in a separate, approved host.
- Keep workflow registration and execution independent of particular business
  workflows. A software-development workflow is a consumer/reference workflow,
  not the core's hard-coded execution model.
- Expose Agentry workflow-authoring APIs; consumers must not need native MAF
  graph factories or executor wiring. Reuse MAF internally instead of building
  another graph engine.
- Support existing-agent and IChatClient-plus-instructions/tools bindings.
  Keep ownership explicit; do not overwrite caller-supplied agent configuration.
- Distinguish registered workflows, runs, step executions and agent invocations.
  Track opaque external invocations even when their internals emit no telemetry.
- Keep current-state inspection and live observation consistent with actual
  execution. A viewer disconnect or cancellation request is not proof that
  execution has stopped.
- Separate workflow definitions, agent definitions, tools, provider
  configuration, dependency registration and transport endpoints.
- Preserve agent-owned decisions and tool selection. Infrastructure adapters
  must not become hidden, fixed business pipelines.
- Reuse supported framework capabilities before building custom equivalents.
- Add interfaces and adapters at real boundaries. Do not introduce an interface,
  factory, base class, project or abstraction for every class.
- Prefer composition and focused dependency injection. Avoid speculative
  extension points and generic frameworks without a demonstrated need.

## Readable C#

- Use intention-revealing names and consistent terminology.
- Give each component one cohesive responsibility.
- Keep functions small, focused and understandable at one level of abstraction.
  Split mixed responsibilities; do not scatter logic into trivial helpers.
- Keep cyclomatic complexity low through simple control flow, guard clauses
  and early returns. Avoid deep nesting and large compound conditions.
- Prefer explicit steps or named predicates to clever LINQ or dense expressions.
- Apply SOLID where it solves real coupling and ownership problems, not as a
  reason to add layers or boilerplate.
- Encapsulate mutable state and protect invariants through narrow contracts.
- Comment non-obvious intent and constraints, not what the code plainly does.
- Do not impose arbitrary method-length or complexity thresholds without an
  approved tooling decision.

## Execution and failures

- Use asynchronous I/O where supported and propagate cancellation.
- Do not use `.Result`, `.Wait()` or `Task.Run` around asynchronous I/O.
- Bound concurrency, retries, deadlines and buffered work where required.
  Follow-up work must respect the remaining execution budget.
- Parallelize only independent work; make ownership of mutable state explicit.
- Distinguish invalid input, business rejection, dependency failure, timeout
  and cancellation. Never convert infrastructure failure into acceptance.
- Preserve useful diagnostic causes internally without exposing secrets or
  implementation details to callers.

## Testing and observability

- Name test classes `<SUT>Tests` and methods
  `<SUT>_Should<ExpectedBehavior>_When<Condition>`.
- Use clearly separated Arrange, Act and Assert sections.
- Test observable behavior and contracts, not private implementation details,
  constants or framework behavior alone.
- Add focused tests for behavior introduced or corrected by the change.
- Unit tests may control dependencies. Integration acceptance must exercise
  the real execution engine and approved workflow registration path.
- Verify actual workflow execution in the approved UI/observability stack.
  A static graph or console output alone is not evidence of live visualization.
- Keep paid/live agent evaluations explicitly opt-in. Never present controlled
  responses as real agent acceptance.
- Use structured logs with correlation IDs, operation, status and duration.
  Keep raw prompts, generated content, artifacts and secrets out of default
  telemetry. Keep sensitive acceptance evidence private and out of Git.
- Run relevant tests, build and existing formatting checks. Clearly report
  unavailable services, unverified behavior and known limitations.

## Delivery

- Keep changes surgical; do not perform unrelated rewrites.
- Preserve user changes and do not rewrite Git history without approval.
- Update sprint progress with evidence and blockers as work happens.
- Use readable commit subjects identifying Agentry and the agreed phase or
  sprint, followed by the concrete change. Include the required coauthor
  trailer when committing.
