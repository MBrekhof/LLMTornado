# Roslyn-driven code review — llmtornado

Generated via the `mcpRoslyn` MCP server against the current `master` checkout.
Solution-wide: **1 error, ~5,500 warnings**.

---

## 1. Compilation errors (1)

### CS0246 — missing `App` type
`src/LlmTornado.Docs/Program.cs:15` — `builder.RootComponents.Add<App>("#app")`.

`App` lives in `src/LlmTornado.Docs/App.razor` and the namespace lines up
(`LlmTornado.Docs`), so this is almost certainly a Roslyn workspace artefact:
MSBuild does not run the Razor source generator inside `mcpRoslyn`, so the
generated `App` partial is invisible. `dotnet build` should succeed — but worth
running once to confirm before sending anyone on a wild goose chase.

---

## 2. Actual logic bugs (highest signal)

### a. CS0472 — dead null-check on enum (real bug)
`src/LlmTornado/Responses/ResponseTool.cs:1321`

```csharp
case ResponseComputerUseTool comp:
    ...
    if (comp.Environment != null)        // <-- always true
    {
        writer.WritePropertyName("environment");
        serializer.Serialize(writer, comp.Environment);
    }
```

`ResponseComputerUseTool.Environment` is declared at line 288 as
`public ResponseComputerEnvironment Environment { get; set; } =
ResponseComputerEnvironment.Browser;` — an **enum**, never null.
The "omit-when-unset" intent fails: `environment` is *always* serialized,
which silently forces `browser` onto requests that the caller may have wanted
to leave defaulted. Compare to `ResponseShellTool.Environment` at line 961
which is correctly typed `ResponseShellEnvironment?`.

**Fix:** make `ResponseComputerEnvironment? Environment { get; set; }` and drop
the default, OR remove the bogus null check.

### b. CS0649 — `js` field never assigned, used anyway
`src/LlmTornado.Docs/Code/Intellisense/MonacoService.cs:31`

```csharp
private IJSRuntime js;            // never assigned
...
await js.InvokeVoidAsync("console.log", "=============WEBWORKER==========");
```

The accompanying `catch` even logs `"JS IS NULL"`, so somebody noticed and
moved on. The `IJSRuntime` is never DI-injected — this Monaco intellisense
debug logging is permanently dead.

### c. CS0219 — drift in Google chat-request builder
`src/LlmTornado/Chat/Vendors/Google/VendorGoogleChatRequest.cs`

- `:1003` `bool roleSolved = false;` — never assigned, never read.
- `:1306` `bool anyStrictTool = false;` — never assigned, never read.

Both look like the *flag* survived a refactor while the *logic that flipped
them* was deleted. Especially `anyStrictTool` inside `GetToolsAndToolChoice`:
the method sits in the middle of the strict-mode branch for Google tools, so
strict-tool detection appears to have been lost.

### d. CS0168 — silently-swallowed exceptions in hot paths

| Location | Snippet | Severity |
|---|---|---|
| `Vendor/Google/GoogleEndpointProvider.cs:359` | `catch (Exception e) { return default; }` after `JsonConvert.DeserializeObject<T>(jsonData)` — Google responses that fail to deserialize silently return null. | **High** |
| `Infra/StringValue.cs:261` | `catch { return default; }` around enum-attribute reflection | Medium |
| `Infra/StringValue.cs:306` | `catch (Exception e) { }` (empty) | Medium |
| `Infra/StringValue.cs:352` | `catch { return null; }` | Medium |
| `Skills/SkillsEndpoint.cs:83` | `try { … } catch { throw; } finally { content.Dispose(); }` — the catch is a no-op; collapse to `try/finally`. | Low (cosmetic) |
| `EndpointBase.cs:124` | `catch (Exception e) { ok = false; }` in `SetRequestsTimeout` — exception is swallowed; caller only gets a bool. At least the bool propagates. | Low |
| `EndpointBase.cs:636` | `catch (Exception e) { … throw; }` — rethrows but the DEBUG print logs `resultAsString` and not `e`. | Low |

### e. CS0169 / CS0414 — `ToolkitChat` looks half-finished
`src/LlmTornado.Toolkit/Memory/ToolkitChat.cs:40-67`

11 private fields declared and either never read or never assigned:
`tenantId`, `user`, `userId`, `conversationBotId`, `andromeda`,
`enableMultipleFunctionCalls`, `maxContextTokens`, `useEmbeddings`,
`priceMultiplier`, `vendorExtensions`, `initParts`.

Either an abandoned migration or a copy of a richer class with most of the
wiring removed. Worth either ripping the dead state out or restoring the code
that uses it.

### f. CS8425 — `[EnumeratorCancellation]` missing on async iterators

`Batch/BatchEndpoint.cs:131`, `Batch/Vendors/Google/VendorGoogleBatchHandler.cs:125`,
`Batch/Vendors/OpenAi/VendorOpenAiBatchHandler.cs:69`.

The parameter is named `cancellationToken` and is wired through, but lacks the
`[EnumeratorCancellation]` attribute. Callers using
`stream.WithCancellation(myToken)` will find their token silently ignored —
only the token passed at call time is honoured. Trivial fix: add the attribute
from `System.Runtime.CompilerServices`.

### g. CS0612 — obsolete Qdrant API
`src/LlmTornado.VectorDatabases.Qdrant/QdrantVectorDatabase.cs:336, 361`

Uses `VectorOutput.Data` which the Qdrant client has dropped. This is a
runtime-failure waiting on the next package bump.

### h. CS0618 — obsolete Gemini models still in the supported list
`src/LlmTornado/Infra/ToolFactory.cs:28-29` lists `Gemini15Pro*` /
`Gemini15ProLatest` / `Gemini2Flash001` / `Gemini2FlashLatest` in
`ModelsSupportingStrictFunctions`. Google has marked these obsolete (1.5 family
EOL'd Sept-2025, 2.0 Flash family EOL by early 2026). Same models leak into the
public surface of `Chat/Models/Google/ChatModelGoogle.cs:125, 126, 148`.

---

## 3. Warning summary (all severities)

| Code | Count | Meaning |
|------|------:|---------|
| CS1591 | 2018 | Missing XML doc comment (publicly visible) |
| CS8618 | 1900 | Non-nullable field/property uninitialized |
| CS8604 | 369 | Possible null reference argument |
| CS8602 | 247 | Possible null dereference |
| CS1573 | 160 | Param has no `<param>` tag |
| CS0618 | 115 | Obsolete API used |
| CS8603 | 114 | Possible null reference return |
| CS8601 | 97 | Possible null reference assignment |
| CS1574 | 96 | XML cref unresolved |
| CS8600 | 94 | Converting null to non-nullable |
| CS1570 | 80 | Malformed XML in doc comment |
| CS1572 | 60 | XML `<param>` for non-existent param |
| CS8765 | 56 | Nullability mismatch with overridden member |
| CS0108 | 56 | Hides inherited member without `new` |
| CS0219 | 54 | Variable assigned, never used |
| CS8625 | 44 | Cannot convert null literal to non-nullable |
| CS0168 | 39 | Variable declared but never used (mostly `catch (Exception e)`) |
| CS0436 | 32 | Type conflicts with imported type |
| CS8714 | 22 | Type cannot be used as type parameter due to nullability |
| CS8425 | 20 | `[EnumeratorCancellation]` missing |
| CS0419 | 12 | Ambiguous cref |
| CS8629 | 11 | Nullable value type may be null |
| CS0169 | 11 | Field never used |
| CS0105 | 10 | Duplicate using directive |
| CS0414 | 6 | Field assigned, never used |
| CS0472 | 4 | **Always-true/false comparison** |
| CS1580 | 4 | Invalid cref param type |
| CS8767 | 4 | Nullability mismatch with implemented member |
| CS0612 | 4 | Obsolete (no message) |
| CS0649 | 3 | **Field never assigned** |
| CS8619 | 3 | Nullability mismatch |
| CS8620 | 2 | Argument nullability mismatch |
| CS3021 | 2 | Unneeded `CLSCompliant` |
| CS8622 | 1 | Delegate parameter nullability mismatch |

Project hotspots (by total warning count):

1. `LlmTornado` — 4,790
2. `LlmTornado.Demo` — 293
3. `LlmTornado.Agents.Samples` — 181
4. `LlmTornado.Agents` — 128
5. `LlmTornado.Docs` — 119

---

## 4. Style / hygiene clusters (low priority but easy wins)

- **XML-doc warnings (~2,400)** — CS1591/CS1573/CS1574/CS1570/CS1572/CS1580/CS0419.
  Either commit to documenting the public surface or drop
  `<GenerateDocumentationFile>true</GenerateDocumentationFile>` to silence the
  category. The current state hides the *useful* doc warnings (cref typos
  pointing at types that have been renamed) under thousands of "missing".
- **Nullable surface (~2,900 CS86xx)** — the codebase has `<Nullable>enable</Nullable>`
  on many projects but doesn't carry through. The CS8618 cluster on DTOs
  (`PartialModels.cs`, `VendorGoogleChatResult.cs`, `Tool.cs`) is mostly
  Newtonsoft.Json deserialization targets — those can be silenced *correctly*
  with `[JsonRequired]` or `required` rather than `= null!;`.
- **CS0436 (32)** — type collisions across the polyfills in
  `Code/Legacy.cs` / `Code/LegacyFrozen.cs`. The `#if !MODERN` guard works for
  `net8/net10`, but for `net462 / netstandard2.0` builds a transitive package
  is shadowing the polyfills. Easy fix: add `#if !MODERN` to the offending
  using-aliases or namespace them under `LlmTornado.Polyfill`.
- **CS0105 duplicate usings (10)** — e.g. `LlmTornado.Common` listed twice in
  `EndpointBase.cs`, `LlmTornado.Audio.Models` listed twice in `AudioEndpoint.cs`.
  Trivial cleanup.

---

## 5. Recommended order of attack

1. Fix `ResponseTool.cs:1321` (CS0472) — semantic bug on the wire.
2. Fix `GoogleEndpointProvider.cs:359` swallow — silent deserialization failures.
3. Add `[EnumeratorCancellation]` to the three batch streams (CS8425).
4. Investigate `roleSolved` / `anyStrictTool` in `VendorGoogleChatRequest.cs`
   — likely lost behaviour, not just dead code.
5. Either wire or delete the `js` field in `MonacoService.cs` (CS0649).
6. Drop / restore the abandoned state in `ToolkitChat.cs` (CS0169/CS0414 cluster).
7. Refresh obsolete Gemini entries in `ToolFactory.cs` and
   `ChatModelGoogle.cs`.
8. Knock CS0105 / CS0436 out — they're free.
9. Decide on the XML-doc policy before touching the CS1591/CS1573 mountain.
