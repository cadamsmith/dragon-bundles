# 0001: the net48 public API uses classic `this` extension methods

## Context

0.4.0 declared the net48 helpers inside a C# 14 `extension(HtmlHelper helper)` block as **static** members:

```csharp
extension(HtmlHelper helper)
{
    public static IHtmlString StyleBundle(string name) => ...;
}
```

A static member of an extension block extends the *type*, not its instances. It can be called as
`HtmlHelper.StyleBundle("site")` but not as `Html.StyleBundle("site")`, which fails with CS0176 ("cannot be accessed
with an instance reference"). The README's documented usage, `@Html.StyleBundle("site")`, therefore never compiled
(#78).

Two facts about classic ASP.NET make this worse than an ordinary API slip:

- **Views are compiled at runtime**, by the CodeDom compiler the app's `Web.config` names. Without a Roslyn CodeDom
  provider that is the C# 5 compiler shipped with .NET Framework; with one, it is whatever version the provider
  package bundles. Either way it is older than C# 14 and knows nothing of extension blocks.
- **Older compilers only see classic extension methods.** An *instance* member of an extension block is emitted as a
  static method with `[Extension]` and the receiver as its first parameter, so older compilers can call it. A *static*
  member is emitted as a plain static method with no receiver, so `Html.StyleBundle(...)` cannot bind to it in any
  compiler.

The unit tests only exercised the internal tag formatters, never the public helpers, so nothing caught it.

## Decision

- Every public method in `src/DragonBundles/SystemWeb/` is a classic `public static T Method(this TReceiver x, ...)`
  extension method. No C# 14 `extension` blocks in the net48 sources.
- `tests/DragonBundles.Tests/SystemWeb/PublicApiShapeTests.cs` pins this: it calls each helper through an instance
  (so the test project does not compile if the shape regresses) and checks via reflection that every public method
  carries `[Extension]` on the expected receiver.
- CI precompiles the views of `samples/Mvc5Site` with `aspnet_compiler` on Windows, using the .NET Framework C# 5
  compiler (no Roslyn provider), the strictest compiler a legacy app can use. See [testing.md](../testing.md).

The ASP.NET Core sources may keep using modern C#: consumers compile against them with a current compiler.

## Consequences

- The net48 surface reads slightly older-fashioned than the Core one. That is the point: it is consumed by older tools.
- A new public net48 method must be a classic extension method or a plain static method meant to be called on the
  type; `PublicApiShapeTests.EveryPublicMethodIsAClassicExtensionMethod` fails otherwise, and should be updated
  deliberately if a non-extension public method is ever wanted.
- Fixed in 0.4.1.

## Date

2026-11-30
