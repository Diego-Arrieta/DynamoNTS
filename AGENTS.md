# AGENTS.md — DynamoNTS
An open-source ZeroTouch library for Autodesk Dynamo that integrates NetTopologySuite and ProjNET for advanced spatial analysis, coordinate transformations, and GIS data interoperability.

## Stack and structure
- .NET Framework 4.8 (`net48`)
- `src/`: Core library source code, ZeroTouch wrapper nodes, and GIS transformation logic.
- `test/`: xUnit test project targeting `net48`, containing unit tests for pure NetTopologySuite algorithms and coordinate conversions.
- `docs/`: User-facing documentation, architecture diagrams, and web assets

## Conventions
- Write all code, identifiers, XML documentation, test cases, and commits in **English**.
- **Namespace Aliasing:** Avoid ambiguous global imports that collide with Dynamo or .NET primitive types

## Memory
- **Start by reading `MEMORY.md`:** Review it at the beginning of each session to understand the current project state and previous decisions.
- **Update it upon completion:** When finishing a task, update `MEMORY.md` with the current state, key architectural decisions (including the rationale), and pitfalls to avoid.
- **Keep it concise (~50 lines max):** Summarize or remove details that are no longer relevant to keep it lean.
- **Promote permanent rules:** If a guideline becomes a permanent rule, suggest moving it into `AGENTS.md` instead of keeping it in memory.
- **Never store sensitive data:** Do not record secrets, API keys, tokens, credentials, or personal data.

## Workflows
- Do only what is requested: do not add extra features on your own.
- Small, focused changes: do not rewrite what already works.
- When finished, summarize what you changed and any decisions that need review.

## Boundaries
- ✅ **Always:**
  - Follow the existing architectural patterns and explicit naming conventions.
  - Implement focused, isolated changes without modifying unaffected logic.
  - Keep nullable annotations enabled and verified (`#nullable enable`).
- ⚠ **Ask First:**
  - Adding new files to the solution (classes, interfaces, or configurations).
  - Introducing any new third-party NuGet package or modifying existing dependency versions.
  - Changing public node signatures or altering data structures.
- 🚫 **Never:**
  - Create new files or install packages without explicit permission.
  - Instantiate `Autodesk.DesignScript.Geometry.*` types inside test projects.
  - Rewrite existing and working code unless explicitly requested.

## Verification
- `dotnet test tests/DynamoNTS.Tests.csproj` — must pass with 0 failures and 0 warnings (281 tests as of Phase 1).
- Test output culture is `es-ES`; keep number/date assertions culture-safe.