# Agentry Copilot instructions

This is the single source of repository coding rules. Read the
[layer plan](../docs/orchestration/README.md) and [active sprint](../sprint.md).
Implement approved scope only; ask before architecture, dependency or project
changes. Preserve user changes and do not restore deleted files without approval.

## Repository layout

- Production libraries/approved hosts: `src\<Project>\`; corresponding tests:
  `tests\<Project>.Tests\`. Group internals by cohesive feature/responsibility.
- Technical documentation: `docs\`; Copilot configuration: `.github\`.
  Keep `plan.md`, `sprint.md`, solution files and shared build settings at root.
- Follow [.editorconfig](../.editorconfig) and [.gitattributes](../.gitattributes);
  do not create extra projects or architectural layers to satisfy a diagram.

## C# and design

- Respect SOLID: Single Responsibility, Open/Closed, Liskov Substitution,
  Interface Segregation and Dependency Inversion. Use cohesive components,
  contract-preserving implementations and focused interfaces at real boundaries.
- Follow KISS, DRY and YAGNI. Prefer composition and framework capabilities;
  introduce design patterns only for a demonstrated need, not speculative reuse.
- Keep methods focused at one abstraction level. Use guard clauses, low nesting
  and clear names; avoid clever LINQ, compound conditions and trivial forwarding
  helpers. Comments explain non-obvious intent, not the code itself.
- Use PascalCase for types/members, I-prefixed interfaces, camelCase for
  parameters/locals, _camelCase for private fields and Async for async methods.
  Match type/file names; align namespaces with folders; use var when obvious.
- Keep Agentry a hosting/transport-independent library. Hide native MAF graph
  wiring; support supplied agents or IChatClient/instructions/tools construction.
  Preserve agent-owned decisions; separate definitions, tools and configuration.
- Keep public contracts minimal; document ownership, outcomes and cancellation.
  Enable nullable types; do not hide nullability defects with ! or fake defaults.
  Validate configuration before side effects; registration/constructors do no I/O.
- Use async I/O and propagate CancellationToken. No .Result, .Wait() or Task.Run
  around I/O. Bound deadlines, concurrency, retries, payloads and buffers;
  follow-up work respects the remaining budget.
- Dispose only owned resources, using async disposal when needed. Isolate mutable
  run/session state; never assume supplied agents are concurrency-safe.
- Distinguish business rejection, dependency failure, timeout and cancellation.
  Catch only at meaningful boundaries; preserve causes and never swallow errors.
  Cancellation requests/viewer disconnects do not prove an external agent stopped.

## Security

- Treat workflow files, prompts, model output and tool arguments as untrusted.
  Validate schemas, sizes and registered capability references before execution;
  never activate arbitrary types or execute code embedded in definitions.
- Enforce least privilege and authorization in code, not prompts. Restrict tool,
  file and network access to allowed workspaces/destinations; prevent traversal
  and link escapes. A tool allowlist is not an OS sandbox.
- Use parameterized SQL, argument-based process invocation, safe serializers and
  context-appropriate output encoding. Never concatenate untrusted SQL/shell input.
- Keep credentials in host-managed secret configuration, not code or workflows.
  Use structured logs with correlation IDs; omit secrets, raw prompts, generated
  content and artifacts by default. Do not expose internal exceptions to callers.

## Tests and completion

- Use MSTest. Classes/files: `<SUT>Tests` / `<SUT>Tests.cs`. Methods:
  `<MethodUnderTest>_Should<ExpectedBehavior>_When<Condition>`.
  Separate **Arrange**, **Act**, **Assert** into three clear blocks.
- Test observable contracts and meaningful failure paths, one scenario per test.
  Keep tests deterministic/independent; use signals and bounded waits, not sleeps.
  Live/paid tests are opt-in; controlled outputs are never live-agent acceptance.
- Run relevant build, tests and dotnet format checks; use SDK analyzers first.
  Review SOLID, complexity, security and ownership, not just passing tests.
  Get approval for analyzer packages/thresholds; fix warnings, not blanket suppressions.
- Keep changes surgical, documentation current and sprint evidence honest.
  Use readable Agentry/sprint commit subjects.
  Use Agentry.slnx for build/test/format checks; an empty test project is not
  regression coverage. Report verified behavior, limitations and blocked checks.
