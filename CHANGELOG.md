# Changelog

## [Unreleased]

### Added
- **Cross-project handler discovery** — `[Handler]`/`[CommandHandler]`/`[QueryHandler]`, `[NotificationHandler]`, and `[StreamHandler]` classes declared in a *referenced project/assembly* are now discovered automatically, matching MediatR's `RegisterServicesFromAssemblies(...)`. This closes the biggest remaining adoption gap versus MediatR: a `Contracts`/`Handlers` project can be referenced by a separate `Api`/composition-root project that calls `AddAutoDispatch()`, with zero extra configuration — no reflection, no runtime assembly scanning, purely compile-time via Roslyn referenced-assembly metadata
- Implemented by scanning `compilation.SourceModule.ReferencedAssemblySymbols` for types carrying an AutoDispatch attribute (matched by name, so it works even though each project emits its own local copy of the attribute types), cheaply gated behind an existence check so assemblies that never reference AutoDispatch.Generator are skipped with a single lookup
- Scoped to leaf handler attributes only; pipeline decorators (`[Behavior]`, `[StreamBehavior]`, `[ExceptionHandler]`, `[ExceptionAction]`, `[PreProcessor]`, `[PostProcessor]`, `[NotificationBehavior]`) still require the same project as `AddAutoDispatch()`
- README: new "Cross-project handler discovery" section
- 4 new tests covering cross-assembly discovery of `[Handler]`, `[NotificationHandler]`, and `[StreamHandler]`, plus DI registration; 164/164 passing solution-wide

## [1.21.0] - 2026-09-17

### Added
- **Result pattern with automatic exception capture** — a built-in `Result`/`Result<T>` type (with `Error`, `IsSuccess`/`IsFailure`, `Value`, `Fail(...)`, and an implicit `T -> Result<T>` conversion) generated into every consuming project, matching patterns like FluentResults/ErrorOr but with zero package reference required
- Return `Task<Result>`/`Task<Result<T>>` from a `Handle`/`HandleAsync` method to opt in: AutoDispatch automatically wraps the dispatch method in a `try`/`catch` and converts *any* unhandled exception — from the handler, any `[Behavior]`/`[PreProcessor]`/`[PostProcessor]`, or even the automatic FluentValidation pre-processor's `ValidationException` — into `Result.Fail(ex.Message)`/`Result<T>.Fail(ex.Message)` instead of letting it propagate; no manual `try`/`catch` required at the call site
- A more specific `[ExceptionHandler]` for a given exception type still takes priority — the automatic catch-all is always the least-derived, last catch clause, so a handler that returns `Handled(...)` short-circuits before the automatic Result conversion runs
- Entirely opt-in per handler based on its declared return type; handlers that don't return `Result`/`Result<T>` see zero codegen change
- README: new "Result pattern" section with usage and conventions
- 3 new runtime tests covering exception-to-failure conversion, the success path, and that a registered `[ExceptionHandler]` still wins over the automatic conversion; 160/160 passing solution-wide (Debug + Release)

## [1.20.0] - 2026-09-16

### Added
- **OpenAPI metadata for generated minimal API endpoints** — every route generated from an `[Endpoint]`-attributed command/query (see 1.19.0) is now automatically annotated so it shows up correctly in Swagger UI / `Microsoft.AspNetCore.OpenApi` with zero extra code:
  - `.WithName(...)` — derived from the request type name with its `Command`/`Query` suffix stripped (e.g. `CreateOrderCommand` → `CreateOrder`)
  - `.WithSummary(...)` — forwarded from the handler's `Handle`/`HandleAsync` XML doc `<summary>`, if present
  - `.WithTags(...)` — the route's first path segment (e.g. `/orders/{id}` → `"orders"`)
  - `.Produces<T>(...)` / `.Produces(...)` — the handler's actual result type and status code (`200 OK` with a body, or `204 No Content` for `Task`/`void` handlers)
- Since `.WithName`/`.WithSummary`/`.WithTags`/`.Produces` all ship in the same `Microsoft.AspNetCore.Routing` assembly as `IEndpointRouteBuilder`, no additional package reference or gating is needed beyond the existing `[Endpoint]` + ASP.NET Core routing check
- README: "Minimal API endpoint generation" section updated with the new generated metadata; "XML doc comments" section now notes that `<GenerateDocumentationFile>true</GenerateDocumentationFile>` is required for doc comments to be forwarded at all (a compiler-level requirement, not new behavior)
- New unit test (`HandlerWithXmlDocSummary_GeneratesWithSummary`) plus manual verification against `samples/AutoDispatch.MinimalApiSample` with a real `<summary>` doc comment; 157/157 passing solution-wide (Debug + Release)

## [1.19.0] - 2026-09-16

### Added
- **Minimal API endpoint generation** — mark a command or query type `[Endpoint("POST", "/orders")]` and AutoDispatch generates a `MapAutoDispatchEndpoints(this IEndpointRouteBuilder app)` extension method wiring it straight to an ASP.NET Core minimal API route, dispatched through the generated `IDispatcher` — no hand-written `MapPost`/`MapGet` lambda required
- `POST`/`PUT`/`PATCH` bind the request from the body (`[FromBody]`); `GET`/`HEAD`/`DELETE` bind it from the route/query string (`[AsParameters]`), matching standard ASP.NET Core minimal API conventions; async handlers with a result return `200 OK`, handlers with no result return `204 No Content`
- New `AD031` (error: duplicate method+route) and `AD032` (warning: `[Endpoint]` on a type nothing dispatches) diagnostics
- Entirely opt-in and zero-cost when unused: nothing is generated unless the compilation both uses `[Endpoint]` *and* references `Microsoft.AspNetCore.Routing`
- New `samples/AutoDispatch.MinimalApiSample` — a complete, runnable ASP.NET Core project demonstrating the feature end-to-end (verified locally: `dotnet run` + live POST/GET/DELETE requests all succeed)
- README: new "Minimal API endpoint generation" section, diagnostics table rows, feature bullet
- 7 new tests covering: no-op when `[Endpoint]` unused, no-op when ASP.NET Core routing isn't referenced, generated source shape for body-bound and route-bound requests, duplicate-route diagnostic, unmatched-handler diagnostic, and void-handler `204 No Content` response; 156/156 passing solution-wide (Debug + Release)

## [1.18.0] - 2026-09-16

### Added
- **Native AOT sample** — new `samples/AutoDispatch.AotSample` console project demonstrating that AutoDispatch-based apps publish cleanly with Native AOT (`PublishAot=true`) with zero trim/AOT analyzer warnings, since the generator never emits reflection, `Assembly.GetTypes()` scanning, or dynamic proxies
- New "Native AOT" README section and badge linking to the sample

### Fixed
- **`TracingDispatcher` compile error for sync `void` command handlers** — the always-generated `TracingDispatcher` decorator (emitted regardless of whether `EnableTracing` is ever turned on) produced `return _inner.Send(command);` for commands whose `Handle` method returns `void`, which is a `CS0127` compile error. Any project with at least one sync, non-value-returning command handler failed to build. Found via the new Native AOT sample; fixed by emitting a plain statement (no `return`) when the dispatch method's interface return type is `void`
- Added a regression test (`TracingDispatcher_SyncVoidCommand_CompilesWithoutReturningVoidValue`) covering this case at the compiled-assembly level

## [1.17.0] - 2026-09-16

### Added
- **Automatic FluentValidation integration** — referencing FluentValidation is now enough on its own: every `IValidator<T>`/`AbstractValidator<T>` found anywhere in the compilation is auto-registered in DI as `IValidator<T>`, and a single generated open-generic pre-processor (`AutoDispatchValidationPreProcessor<TCommand>`) runs first in every async command's pipeline, resolving and running every matching validator and throwing FluentValidation's own `ValidationException` on the first failure — no `[PreProcessor]`, no manual DI registration, no `AddValidatorsFromAssembly` needed
- Commands with no matching validator pay only a single empty-enumerable iteration; projects that don't reference FluentValidation get exactly the same generated output as before this feature existed
- **Pipeline visualization (Mermaid diagrams)** — every generated dispatch pipeline (commands, queries, notifications, including any attached behaviors/processors/exception middleware) is now also rendered as a Mermaid flowchart and exposed via a generated `AutoDispatchPipelineDiagrams` static class (`ByRequestType` dictionary plus an `All` combined diagram), ready to paste into `https://mermaid.live`, ADRs, or PR descriptions — purely descriptive, zero runtime behavior
- README: new "Automatic FluentValidation integration" and "Pipeline visualization (Mermaid diagrams)" sections, two new feature bullets in "Why AutoDispatch?"
- 10 new tests (5 for pipeline diagrams: no-handlers/single-command/behavior/notification-fan-out/`All` combined; 5 for FluentValidation: no-reference no-op, generated pre-processor source, dispatcher wiring, DI auto-registration, sync-handler exclusion); 148/148 passing solution-wide (Debug + Release)

### Fixed
- Cleaned up build-time analyzer warnings from the AD100/AD101 `MediatRMigrationAnalyzer` introduced in 1.16.0: added `AnalyzerReleases.Shipped.md`/`Unshipped.md` release-tracking files, and suppressed the expected/accepted `RS1038`/`RS1036` warnings (the code fix provider legitimately needs `Microsoft.CodeAnalysis.Editing`'s `DocumentEditor`, which only runs inside an IDE/build-time workspace host, never a bare command-line compilation)

## [1.16.0] - 2026-09-16

### Added
- **Automatic MediatR migration hints (AD100/AD101)** — a new analyzer, shipped alongside the existing generator diagnostics, detects classes still implementing MediatR's `IRequestHandler<,>`, `IRequestHandler<>`, or `INotificationHandler<>` and reports an `Info`-severity suggestion with a one-click **"Convert to AutoDispatch [Handler]"** / **"Convert to AutoDispatch [NotificationHandler]"** code fix
- The fix adds the `[Handler]`/`[NotificationHandler]` attribute, removes the MediatR interface from the class's base list, and renames MediatR's `Handle` method to AutoDispatch's `HandleAsync` convention — combined with "Fix all occurrences in Solution", an entire MediatR codebase's handlers can be converted in a couple of clicks
- The analyzer looks up MediatR's interfaces by fully-qualified metadata name and does zero additional per-symbol work in any compilation that doesn't reference MediatR at all, so it costs nothing for projects that have already migrated (or never used MediatR)
- README: new "Automatic MediatR migration hints" section, AD100/AD101 diagnostics table rows, feature bullet, and a cross-reference from "Migrating from MediatR"
- 6 new tests (AD100/AD101 fire on MediatR-style request/notification handlers; no diagnostic when already migrated or when MediatR isn't referenced; both code fixes verified end-to-end); 138/138 passing solution-wide

## [1.15.0] - 2026-09-17

### Added
- **Notification pipeline behaviors** — mark a public, open generic class with one type parameter (`TNotification`) implementing `INotificationPipelineBehavior<TNotification>` as `[NotificationBehavior(Order=N)]` to wrap the *entire* `PublishAsync` fan-out for every notification type (all subscribed handlers, whether sequential or `[ParallelPublish]`) in a `Func<Task>`-based pipeline
- Unlike `[Behavior]`, which wraps a single command's handler call, a notification behavior wraps every handler subscribed to a notification type at once — there is no MediatR equivalent for this (MediatR's `IPipelineBehavior<,>` only wraps `Send`, not `Publish`)
- Useful for logging/metrics around a whole publish, retry-the-entire-fan-out logic, or short-circuiting a publish entirely
- Multiple notification behaviors compose in `Order` (ties broken by declaration order), matching `[Behavior]`'s ordering rules; a behavior can call `next()` zero, one, or multiple times, or not at all (short-circuit)
- New diagnostics: **AD028** (must be a public, non-abstract, open generic class with exactly one type parameter), **AD029** (must implement `INotificationPipelineBehavior<TNotification>`), **AD030** (must declare a valid `HandleAsync(TNotification, Func<Task>, CancellationToken)`)
- Zero codegen change to `PublishAsync` when no `[NotificationBehavior]` is registered
- README: new "Notification pipeline behaviors" section, feature bullet, and AD028-AD030 diagnostics table rows
- 9 new tests (attribute/interface source generation; wraps-and-registers; AD028/AD029/AD030 structural diagnostics; runtime tests for sequential wrapping, declaration-order composition, short-circuiting, and wrapping `[ParallelPublish]` fan-out); 132/132 passing solution-wide

## [1.14.1] - 2026-09-16

### Fixed
- **NuGet package documentation** — `PackageReleaseNotes` (shown on the NuGet.org package page) had gone stale after the 1.13.0/1.13.1/1.14.0 releases; it still stopped at 1.12.0. Added the missing 1.13.0 (constrained behaviors), 1.13.1 (AD027 diagnostic), and 1.14.0 (OpenTelemetry tracing) entries so the published package listing matches the README/CHANGELOG history.
- No code changes; version bump only to allow republishing corrected package metadata (NuGet package versions are immutable once published).

## [1.14.0] - 2026-09-15

### Added
- **Built-in OpenTelemetry-compatible tracing** — opt in with `AddAutoDispatch(o => o.EnableTracing = true)` to resolve `IDispatcher` as a generated `TracingDispatcher` decorator that wraps every `SendAsync`/`PublishAsync`/`StreamAsync` call in a `System.Diagnostics.Activity` from a new `"AutoDispatch"` `ActivitySource` (exposed as `AutoDispatch.AutoDispatchTelemetry.ActivitySourceName`), with no dependency on the OpenTelemetry SDK itself
- Each activity is tagged with the short command/notification/query type name, and records `ActivityStatusCode.Error` plus an `error.type` tag (without suppressing the exception) if the call throws; streaming activities stay open for the full enumeration and record an error if any `MoveNextAsync()` call throws
- Tracing is pay-for-play: `EnableTracing` defaults to `false` (plain `Dispatcher` registered, no decorator at all), and even when enabled, `StartActivity` returns `null` with no listener subscribed, making every `activity?.` call a no-op
- `AddAutoDispatch()` now accepts an optional `Action<AutoDispatchOptions>` configuration delegate; existing no-argument call sites keep working unchanged
- README: new "Tracing (OpenTelemetry-compatible)" section and a feature bullet
- 3 new tests (generated source contains `AutoDispatchTelemetry`/`TracingDispatcher`/options wiring; runtime test asserting `TracingDispatcher` preserves results and tags a successful activity; runtime test asserting an error status is recorded and the original exception still propagates when a handler throws); 123/123 passing solution-wide

## [1.13.1] - 2026-09-15

### Added
- **AD027 (Warning)**: a constrained `[Behavior]`/`[PreProcessor]`/`[PostProcessor]`/`[StreamBehavior]`'s named-type constraint (e.g. `where TCommand : IAudited`) doesn't match any command/query registered in the compilation, so it will never actually run — usually a typo'd or overly-narrow constraint. Reported at the behavior/processor's declaration.
- README: new AD027 row in the diagnostics table, cross-referenced from the "Constrained (scoped) behaviors" section
- 2 new tests (constraint matching nothing → warning fires and the command's dispatch stays unwrapped; constraint matching at least one command → no warning); 120/120 passing solution-wide

## [1.13.0] - 2026-09-15

### Added
- **Constrained (scoped) behaviors/processors** — a `[Behavior]`, `[PreProcessor]`, `[PostProcessor]`, or `[StreamBehavior]`'s open generic type parameter may now declare a named-type constraint (e.g. `where TCommand : IAudited`), and AutoDispatch only weaves that behavior/processor into commands (or streaming queries) whose type actually satisfies the constraint — matching how MediatR users scope a registered `IPipelineBehavior<,>` to a subset of requests via a generic constraint
- Previously, `[Behavior]`/`[PreProcessor]`/`[PostProcessor]`/`[StreamBehavior]` applied unconditionally to every command in the compilation; a constrained one would in fact still be closed over every command type by the generator, which meant a constraint mismatch could fail to compile with a confusing generic-constraint error instead of the constraint being honored. Constraints are now resolved and checked per command/query, so unrelated commands fall back to their normal (possibly simple expression-bodied) dispatch untouched
- Constraint checking supports simple named interface/base-class constraints (the common case — marker interfaces like `IAudited`); generic constraint types (e.g. `IMarker<T>`) aren't resolved yet and are treated as always-satisfied (fail open) rather than silently dropping a behavior
- No new diagnostics or attribute changes — this is a pure codegen refinement of the existing `[Behavior]`/`[PreProcessor]`/`[PostProcessor]`/`[StreamBehavior]` attributes
- README: new "Constrained (scoped) behaviors" subsection
- 2 new tests (codegen proving a constrained behavior is only woven into the matching command's `SendAsync`, and a runtime test proving it only executes for that command); 118/118 passing solution-wide

## [1.12.0] - 2026-09-15

### Added
- **Request pre/post-processors** — matching MediatR's `IRequestPreProcessor<TRequest>` and `IRequestPostProcessor<TRequest, TResponse>`. Mark a public, open generic class with one type parameter (`TCommand`) implementing `IPreProcessor<TCommand>` as `[PreProcessor(Order = N)]` to run unconditionally right before a handler executes, or a class with two type parameters (`TCommand`, `TResult`) implementing `IPostProcessor<TCommand, TResult>` as `[PostProcessor(Order = N)]` to run right after, given the handler's response — without needing to write a full `[Behavior]` that calls a `next()` delegate
- Pre/post-processors sit as the innermost step of the generated pipeline, running directly around the handler call and inside any custom `[Behavior]`s (verified: `behavior-before -> pre -> handler -> post -> behavior-after`)
- For void-async handlers, post-processors receive `Unit.Value` as the response, matching the same convention used elsewhere in the pipeline
- AD021 (Error): `[PreProcessor]` type is not a public, non-abstract open generic class with exactly one type parameter
- AD022 (Error): `[PreProcessor]` type does not implement `IPreProcessor<TCommand>`
- AD023 (Error): `[PreProcessor]` type does not expose a valid public `ProcessAsync` method
- AD024 (Error): `[PostProcessor]` type is not a public, non-abstract open generic class with exactly two type parameters
- AD025 (Error): `[PostProcessor]` type does not implement `IPostProcessor<TCommand, TResult>`
- AD026 (Error): `[PostProcessor]` type does not expose a valid public `ProcessAsync` method
- `AddAutoDispatch()` now also registers `[PreProcessor]`/`[PostProcessor]` open-generic types
- README: new "Request pre/post-processors" subsection, updated diagnostics table (AD021-026) and feature bullets
- 12 new tests (codegen for both processor kinds, DI registration, runtime ordering with and without custom behaviors, and all six diagnostics); 116/116 passing solution-wide

## [1.11.0] - 2026-09-16

### Added
- **Exception actions** — matching MediatR's `IRequestExceptionAction<TRequest, TException>`. Declare a public, open generic class with exactly one type parameter (`TCommand`) implementing `IExceptionAction<TCommand, TException>` for one fixed, concrete exception type, mark it `[ExceptionAction(Order = N)]`, and AutoDispatch calls `ExecuteAsync` as a side-effect-only observer whenever that exception type is thrown — it can never suppress the exception or supply a fallback response, unlike `[ExceptionHandler]`
- Actions and handlers for the same exception type share the same generated `catch` block; all matching actions run first (in `Order`), then matching handlers run, mirroring MediatR's pipeline ordering where exception actions always fire before exception handlers get a chance to short-circuit
- Actions run even when no `[ExceptionHandler]` is registered at all for the exception type — the exception is rethrown afterward via `throw;`, preserving the original stack trace
- Most-derived-exception-type-first catch ordering is now computed across both actions and handlers together, so mixing the two for overlapping exception hierarchies still produces valid, correctly-ordered C#
- AD018 (Error): `[ExceptionAction]` type is not a public, non-abstract open generic class with exactly one type parameter
- AD019 (Error): `[ExceptionAction]` type does not implement `IExceptionAction<TCommand, TException>` for one fixed exception type
- AD020 (Error): `[ExceptionAction]` type does not expose a valid public `ExecuteAsync` method
- `AddAutoDispatch()` now also registers `[ExceptionAction]` open-generic types
- README: new "Exception actions" subsection, updated diagnostics table (AD018-020), and feature bullets
- 8 new tests (codegen, DI registration, runtime always-runs/does-not-suppress behavior, and all three diagnostics); 104/104 passing solution-wide

## [1.10.0] - 2026-09-16

### Added
- **Exception handling middleware** — matching MediatR's `IRequestExceptionHandler<TRequest, TResponse, TException>`. Declare a public, open generic class with exactly two type parameters (`TCommand`, `TResult`) implementing `IExceptionHandler<TCommand, TResult, TException>` for one fixed, concrete exception type, mark it `[ExceptionHandler(Order = N)]`, and AutoDispatch wraps every async command/query dispatch method (with or without `[Behavior]`s) in a generated `try`/`catch` for that exception type, calling your handler to either supply a fallback response (`ExceptionHandlerResult<TResult>.Handled(response)`) or let the exception keep propagating (`.Unhandled()`)
- Catch clauses are always generated most-derived-exception-type first (computed from the real inheritance depth of the declared exception type), then by `Order`, then by declaration order — guarantees generated code compiles even when handlers target both a base and derived exception type, and mirrors how a human would order hand-written catch blocks
- With no `[ExceptionHandler]`s registered, dispatch codegen is completely unchanged (no `try`/`catch`, no added `async` overhead) — fully backward compatible
- AD015 (Error): `[ExceptionHandler]` type is not a public, non-abstract open generic class with exactly two type parameters
- AD016 (Error): `[ExceptionHandler]` type does not implement `IExceptionHandler<TCommand, TResult, TException>` for one fixed exception type
- AD017 (Error): `[ExceptionHandler]` type does not expose a valid public `HandleAsync` method
- `AddAutoDispatch()` now also registers `[ExceptionHandler]` open-generic types, same as `[Behavior]`
- README: new "Exception handling" section, updated diagnostics table (AD015-017), comparison table, and feature bullets
- 11 new tests (codegen for both the `Task<TResult>` and void-async shapes, most-derived-first catch ordering, DI registration, runtime handled/unhandled/void-async behavior, and all three diagnostics); 96/96 passing solution-wide

## [1.9.0] - 2026-09-16

### Added
- **Configurable notification publish strategy** — matching MediatR's `INotificationPublisher` options. Mark a notification type `[ParallelPublish]` to fan `PublishAsync` out to all of its handlers concurrently via `Task.WhenAll` instead of the sequential default (matching MediatR's `TaskWhenAllPublisher`); every handler runs even if another one throws, including handlers that throw synchronously (converted to a faulted task via the new internal `PublishTaskHelpers.SafeInvoke` so a sync throw can't skip the remaining handlers)
- Notifications without `[ParallelPublish]` are unaffected — codegen is unchanged, still the deterministic sequential `await`-one-at-a-time order from 1.6.0
- README: new "Parallel publish" subsection under Notifications, updated feature bullets and comparison table
- 6 new tests (codegen for both strategies, DI-free attribute discovery, runtime concurrency, and the synchronous-throw safety guarantee); 85/85 passing solution-wide

## [1.8.0] - 2026-09-16

### Added
- **Stream pipeline behaviors** — closes the "no pipeline-behavior support for streams" gap noted in 1.7.0, matching MediatR's `IStreamPipelineBehavior<TRequest, TResponse>`. Declare a public, open generic class with exactly two type parameters implementing `IStreamPipelineBehavior<TQuery, TResult>` and mark it `[StreamBehavior(Order = N)]` — AutoDispatch wraps every generated `StreamAsync` call with it, in `Order` order, using a lazy chain of `Func<IAsyncEnumerable<TResult>>` (no Task-wrapping, matching the handler's own laziness)
- AD012 (Error): `[StreamBehavior]` type is not a public, non-abstract open generic class with exactly two type parameters
- AD013 (Error): `[StreamBehavior]` type does not implement `IStreamPipelineBehavior<TQuery, TResult>`
- AD014 (Error): `[StreamBehavior]` type does not expose a valid public `HandleAsync` method
- `AddAutoDispatch()` now also registers `[StreamBehavior]` open-generic types, same as `[Behavior]`
- README: new "Stream pipeline behaviors" section, updated diagnostics table (AD012-014), updated comparison table and feature bullets
- 10 new tests (codegen, DI registration, runtime ordering/forwarding, diagnostics); 80/80 passing solution-wide

## [1.7.0] - 2026-09-16

### Added
- **Streaming queries** — the second-biggest gap versus MediatR is closed. Mark a class `[StreamHandler]` with an `IAsyncEnumerable<TResult> HandleAsync(TQuery query, CancellationToken ct = default)` method, and AutoDispatch generates a `StreamAsync(TQuery, CancellationToken) : IAsyncEnumerable<TResult>` method on `IDispatcher` that delegates directly to the handler — no buffering, no wrapping enumerator
- Like `[Handler]` commands (and unlike notifications), exactly one `[StreamHandler]` may exist per query type
- `AddAutoDispatch()` now also registers `[StreamHandler]` classes with their configured `HandlerLifetime` (defaults to `Scoped`, same as commands and notifications)
- AD009 (Warning): `[StreamHandler]` on a class with no valid `HandleAsync(TQuery, CancellationToken) : IAsyncEnumerable<TResult>` method
- AD010 (Error): more than one `[StreamHandler]` registered for the same query type
- AD011 (Warning): stream `HandleAsync` is missing a `CancellationToken` parameter
- **IDE code fixes for streams** — `AddCancellationTokenCodeFixProvider` now also fixes AD011, and a new `AddStreamHandleAsyncStubCodeFixProvider` fixes AD009 by adding an `IAsyncEnumerable<object>`-returning `HandleAsync` stub
- **`autodispatch-stream` item template** — `AutoDispatch.Templates` (bumped to 1.2.0) now scaffolds a query record + `[StreamHandler]` class via `dotnet new autodispatch-stream -n GetOrders`, matching the existing `autodispatch-handler`/`autodispatch-notification` templates
- **Streaming benchmark** — `AutoDispatch.Benchmarks` now also compares `StreamAsync`/`CreateStream` fully enumerating a 10-item stream: AutoDispatch is ~2.5x faster than MediatR and allocates ~3.7x less (144 B vs 536 B). README and benchmark results updated with real numbers

## [1.6.1] - 2026-09-15

### Added
- **Publish benchmark** — `AutoDispatch.Benchmarks` now also compares `PublishAsync`/`Publish` fanning a notification out to two no-op handlers: AutoDispatch is ~3.5x faster than MediatR and allocates ~19x less (24 B vs 464 B) for the same two-handler fan-out. README and benchmark results updated with real numbers.
- **`autodispatch-notification` item template** — `AutoDispatch.Templates` (bumped to 1.1.0) now scaffolds a notification record + `[NotificationHandler]` class via `dotnet new autodispatch-notification -n OrderCreated`, matching the existing `autodispatch-handler` template for commands
- **IDE code fixes for notifications** — `AutoDispatch.CodeFixes` now also fixes AD007 (adds a `HandleAsync` stub to a `[NotificationHandler]` class with none) and AD008 (adds the missing `CancellationToken ct = default` parameter), matching the existing AD001/AD003 quick fixes for commands

## [1.6.0] - 2026-09-15

### Added
- **Notifications / publish-subscribe** — the biggest gap versus MediatR is closed. Mark a class `[NotificationHandler]` with a `Task HandleAsync(TNotification notification, CancellationToken ct = default)` method, and AutoDispatch generates a `PublishAsync(TNotification, CancellationToken)` method on `IDispatcher` that fans a single publish call out to **every** registered handler for that notification type
- Unlike `[Handler]` commands (which require exactly one handler per command type), any number of `[NotificationHandler]` classes may subscribe to the same notification type — all of them run, in deterministic (handler-type-name) order, matching MediatR's default `ForeachAwaitPublisher` semantics
- `AddAutoDispatch()` now also registers `[NotificationHandler]` classes with their configured `HandlerLifetime` (defaults to `Scoped`, same as commands)
- AD007 (Warning): `[NotificationHandler]` on a class with no valid `HandleAsync(TNotification, CancellationToken)` method
- AD008 (Warning): notification `HandleAsync` is missing a `CancellationToken` parameter

## [1.5.0] - 2026-07-28

### Added
- **XML doc-comment forwarding** — `///` doc comments on `Handle`/`HandleAsync` methods are now emitted above the corresponding generated `IDispatcher` member, so callers get real IntelliSense instead of undocumented generated code
- **Pipeline order comments** — generated async dispatch methods with behaviors now include a `// Pipeline: A -> B -> Handler -> B -> A` comment showing execution order for readability
- **IDE code fixes** — `AutoDispatch.CodeFixes` (shipped inside the same NuGet package) adds quick fixes for AD001 (adds a `HandleAsync` stub method) and AD003 (adds the missing `CancellationToken ct = default` parameter)
- **AutoDispatch.Testing** — new companion package with `FakeServiceProvider` (a minimal `IServiceProvider` test double) and `PipelineTestHarness` (compose/short-circuit `[Behavior]` chains in tests) for unit testing handlers and behaviors without a full DI container
- **AutoDispatch.Templates** — new `dotnet new` item template package; `dotnet new install AutoDispatch.Templates` then `dotnet new autodispatch-handler -n CreateOrder` scaffolds a command + `[Handler]` pair

## [1.4.0] - 2026-07-10

### Added
- **Validated pipeline behaviors** — `[Behavior]` classes are now checked at build time before the dispatcher is emitted
- AD004 (Error): `[Behavior]` type must be a public, non-abstract open generic class with exactly two type parameters
- AD005 (Error): `[Behavior]` type must implement `IPipelineBehavior<TCommand, TResult>`
- AD006 (Error): `[Behavior]` type must expose a public `HandleAsync(TCommand, Func<Task<TResult>>, CancellationToken)` method

### Changed
- Behaviors with the same `Order` now execute in declaration order
- Invalid behaviors are skipped from code generation so they do not break otherwise valid dispatch pipelines

## [1.3.0] - 2026-06-26

### Added
- **Pipeline behaviors** — mark a class `[Behavior(Order = N)]` to wrap all async dispatch calls in a compile-time-generated pipeline chain
- `IPipelineBehavior<TCommand, TResult>` interface emitted into the generated attributes file
- `Unit` struct for void-async (`Task`) handlers; behaviors receive `Func<Task<Unit>>` as `next`
- Open-generic behaviors (`class MyBehavior<TCmd, TResult>`) registered via `AddScoped(typeof(MyBehavior<,>))` inside `AddAutoDispatch()`
- Multiple behaviors ordered ascending by `Order`; lower `Order` = outermost (runs first)
- Sync handlers (`T Send(...)`, `void Send(...)`) are not wrapped — pipeline applies to async only

## [1.2.0] - 2026-06-25

### Added
- `[CommandHandler]` — semantic alias for `[Handler]`, use on command handlers to express intent
- `[QueryHandler]` — semantic alias for `[Handler]`, use on query handlers to express intent
- Both aliases support the `Lifetime` property (`Scoped`/`Singleton`/`Transient`)
- All three attributes (`[Handler]`, `[CommandHandler]`, `[QueryHandler]`) are interchangeable

## [1.1.0] - 2026-06-25

### Added
- `HandlerLifetime` enum: `Scoped` (default), `Singleton`, `Transient`
- `[Handler(Lifetime = HandlerLifetime.Singleton)]` controls the DI registration lifetime per handler
- `AddAutoDispatch()` now emits `AddSingleton<T>()` or `AddTransient<T>()` accordingly

## [1.0.0] - 2026-06-25

### Added
- `[Handler]` attribute — marks a class as a dispatch handler
- `Handle(TCommand)` → generates `IDispatcher.Send(TCommand)` (sync)
- `HandleAsync(TCommand, CancellationToken)` → generates `IDispatcher.SendAsync(TCommand, CancellationToken)` (async)
- `void Handle` supported → `IDispatcher.Send` returns void
- `Task HandleAsync` supported → `IDispatcher.SendAsync` returns Task
- `AddAutoDispatch()` extension method registers all handlers + `IDispatcher`
- AD001 (Warning): `[Handler]` class has no Handle/HandleAsync methods
- AD002 (Error): Two handlers registered for the same command type
- AD003 (Warning): `HandleAsync` missing CancellationToken parameter
