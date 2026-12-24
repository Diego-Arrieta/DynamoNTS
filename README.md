# DynamoNTS
NetTopologySuite (NTS) and ProjNET spatial analysis library for Autodesk Dynamo.

## Build & Package Installation

```pwsh
dotnet build DynamoNTS.slnx
dotnet test tests/DynamoNTS.Tests.csproj
```

Building the solution automatically stages a ready-to-install local Dynamo package at `artifacts/DynamoNTS/` containing:

- `pkg.json` — Dynamo package manifest (`DynamoNTS` + `DynamoNTS.Dropdowns`)
- `bin/` — compiled libraries and non-Dynamo runtime dependencies (no Dynamo host DLLs)
- `extra/DynamoNTS_DynamoCustomization.xml` — library category mapping

To install locally, copy `artifacts/DynamoNTS/` into your Dynamo `packages/` folder (for example `%APPDATA%\Dynamo\Dynamo Core\<version>\packages\`).

> **Note:** UI dropdown nodes (such as **Geometry Type**) require installing DynamoNTS as a Dynamo package. Loading `DynamoNTS.dll` via *Import Library* loads only ZeroTouch nodes and will not register custom UI dropdowns.
