# DynamoGIS
GIS for Dynamo — NetTopologySuite (NTS) and ProjNET spatial analysis library for Autodesk Dynamo (formerly DynamoNTS).

## Build & Package Installation

```pwsh
dotnet build DynamoGIS.slnx
dotnet test tests/DynamoGIS.Tests.csproj
```

Building the solution automatically stages a ready-to-install local Dynamo package at `artifacts/DynamoGIS/` containing:

- `pkg.json` — Dynamo package manifest (`DynamoGIS` + `DynamoGIS.Dropdowns`)
- `bin/` — compiled libraries and non-Dynamo runtime dependencies (no Dynamo host DLLs), plus `DynamoGIS_DynamoCustomization.xml` (Dynamo loads the customization XML from the assembly folder)
- `extra/DynamoGIS_DynamoCustomization.xml` — library category mapping (kept in `extra/` for package-manager compatibility)

To install locally, copy `artifacts/DynamoGIS/` into your Dynamo `packages/` folder (for example `%APPDATA%\Dynamo\Dynamo Core\<version>\packages\`).

> **Note:** UI dropdown nodes (such as **Geometry Type**) require installing DynamoGIS as a Dynamo package. Loading `DynamoGIS.dll` via *Import Library* loads only ZeroTouch nodes and will not register custom UI dropdowns.
