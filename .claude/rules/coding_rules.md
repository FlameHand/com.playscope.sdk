# SDK coding rules

C# rules of this package. Any violation must be treated as an error.

## Repository

- **`.meta` files are committed**, one for every new file: `native_plugins.md`.

## General Principles

- Write maximum performance and memory-safe C# code optimized for Unity runtime.
- Code must always follow SOLID, DRY, KISS, YAGNI principles.
- Code must compile warning-free and pass static analysis (Rider inspections severity: error).
- All potentially fallible operations must be validated, logged, and safely handled.

## Formatting

- **Brace style:** Allman — opening braces on the next line; each `{` on a new line.
- **If blocks:** Always use braces `{}` — never one-liners.
- **Indentation:** Four spaces per indent level. Tabs are not allowed.
- **One statement per line.**
- **Line length:** ≤120 characters.
- Put each `using` statement on its own line. No redundant usings. System namespaces first, then Unity, then project namespaces.

## Naming

- **Classes / Structs / Enums / Interfaces:** PascalCase.
- **Interfaces:** Prefix with `I`.
- **Methods / Properties:** PascalCase.
- **Private fields:** `_camelCase` with underscore prefix.
- **Local variables / parameters:** camelCase.
- **Constants:** ALL_CAPS_WITH_UNDERSCORES (e.g. `private const int MAX_SIZE = 100;`).
- **Async methods:** must end with `Async`.

## Types and Modifiers

- Mark classes as `sealed` when they are not intended for inheritance.
- Mark classes with `[UsedImplicitly]` when they are used by injection.
- Mark structs as `readonly` when possible.
- Prefer `readonly` fields where feasible.
- **No nullable reference type annotations (`string?`, `SomeClass?`, `object?`).** The
  project does not enable `#nullable` context, so `?` on a reference type only
  produces CS8632 (`The annotation for nullable reference types should only
  be used in code within a '#nullable' annotations context`) — it isn't
  enforced and isn't worth the warning noise. Nullable value types
  (`DateTime?`, `int?`, `double?`, `decimal?`) are unaffected by this rule —
  those are `Nullable<T>`, a different feature, legal and warning-free with
  or without `#nullable`, and still the right way to express "no value" for
  a struct.

## Operators and Constructors

- **new operator:** Use `var firstExample = new ExampleClass();` — do not use `ExampleClass instance2 = new();` or `ExampleClass secondExample = new ExampleClass();`.

## LINQ and Allocations

- Try to avoid LINQ as much as possible.
- Avoid LINQ, GC allocations, `foreach` over structs, boxing.
- Prefer `List<T>.For` over `foreach`.
- Use object pooling where applicable.

## Async Rules

- Runtime code uses UniTask, never `Task`; the one exception is the bounded write at quit. Editor and `Samples~/` code may use `Task`.
- After each `await` check for cancellation:

```csharp
await SomeOperationAsync(token);
if (token.IsCancellationRequested)
{
    return;
}
```

- Always handle exceptions in async code and log them through `PlayScopeLog`.
- CancellationToken must always be passed through async call chains.

## Error Handling & Logging

- Rule: “Who uses the data validates it.” All code must be written in a safe way; all variables must be checked before using.
- Every nullable input must be validated before use.
- Log through the static `PlayScopeLog`, never through `Debug.Log`: it applies the level filter and keeps the SDK from
  capturing its own lines.
- Never swallow exceptions — log them with context.
- Include all relevant runtime data in the log message (class, method, variable values).
- **Log all important operations** — initialization start/success/fail, server calls, state changes, purchases, errors. Logs must tell the full story when reading without the code.
- **CancellationToken — log only at the top level.** When a token is cancelled, log it once at the highest call site. Do not log cancellation in every method down the chain — it creates spam without value.

```csharp
// TOP LEVEL — log cancellation once
var result = await _manager.DoSomethingAsync(token);
if (token.IsCancellationRequested)
{
    PlayScopeLog.Warning("DoSomething cancelled.");
    return;
}

// DEEPER LEVELS — silent return, no log
if (token.IsCancellationRequested)
{
    return;
}
```

Example:

```csharp
PlayScopeLog.Error($"SessionFiles: failed to write the lifecycle state. path={path}");
```

## Enums & Constants

- **New** enums must start with `Unknown = 0` and give every member an explicit integer value.
  The five enums already shipped in the SDK (`LogLevel`, `OperationType`,
  `OperationCompletionStatus`, `RecordType`, `LifecycleTransition`) predate this rule and start at
  their first real value. Leave their order and values alone: `LogLevel` is saved as a number in each game's
  settings asset, and the others go out as text.
- Constants are in ALL_CAPS (e.g. `private const int MAX_CONNECTIONS = 64;`).

## Serialization & Data

- JSON is written by hand with `StringBuilder` (see `Runtime/Internal/`).
  Newtonsoft is deliberately not a package dependency — don't add it.
- Never use Unity’s JsonUtility.

## Patterns

- Prefer TryGet instead of throwing exceptions for control flow.
- Always cache results of heavy computations.

## Error Handling — No Exceptions

No exception may reach the game. Return `null` or `false` on error — log the reason and let the
caller decide. An internal parser may throw where the same class catches it.

```csharp
// WRONG
throw new InvalidOperationException("Something failed");

// CORRECT
PlayScopeLog.Error($"Something failed. reason={reason}");
return null;
```

## Testing & Safety

- All public APIs must be unit-testable.
- No static mutable state.
- No hardcoded references to singletons.
