# MEMORY.md — DynamoNTS
Project memory across sessions. Max ~50 lines: summarize or remove what is no longer useful.

## Current State
- Released v1.0.0: Core ZeroTouch integration between Dynamo, NetTopologySuite, and ProjNET is functional and published on GitHub.
- Architecture documented in `docs/ARCHITECTURE.md`; full node catalog in `docs/NODES.md` (English, V1.0 state).
- SDD active: specs **001** (V1.0), **002** (V1.1, RF-7.3 omitted), **003-geometry-operations** (V1.2, RF-1–RF-8), and **006** (V1.5, pending manual host verification) are implemented. Next wave (docs only): `004-layer-analysis` (V1.3), `005-io-universal-ux` (V1.4).
- Implemented in V1.2 (Spec 003): validation (`IsValid`/`IsSimple`/`ValidationMessage`/`MakeValid`), `Simplify`/`SimplifyTopologyPreserving`/`Densify`, envelopes (`ConvexHull`/`EnvelopeRect`/`MinimumBoundingCircle`/`MinimumRotatedRectangle`), `Reverse`/`Normalize` (via `.Normalized()`)/`ClosestPoint`/`ShortestLine`, `Snap`/`SnapTo`/`OffsetCurve`/`Split`, batch statics (`UnaryUnion`, `LineMerge`, `NodeLines`, `Polygonize`), extended `Relations` (`Equals`, `EqualsExact`, `IsWithinDistance`, `Relate`), and `NtsPreparedGeometry`.
- Tests: 350 passing, 0 failures in `DynamoNTS.Tests` (`[Collection("WarningCapture")]` serializes global warning event tests).
- Phase 2 (Dynamo to NTS geometry conversion tests) deferred: the test project must not instantiate `Autodesk.DesignScript.Geometry` types, so the new converter has no unit coverage yet.

## Decisions (and Why)
- Spec 003 decisions: `Snap`/`SnapTo`/`OffsetCurve` use `GeometryFixer` retry ladder; `Dissolve` omitted in favor of `UnaryUnion`; `Polygonize` uses `extractOnlyPolygonal: true` and strips holes when `includeHoles = false`; `Split` requires valid linear cutter and uses `Polygonizer` + `InteriorPoint` `Covers` check for polygons; `NtsPreparedGeometry` falls back silently to `Relations.*`.
- Spec 002 decisions: `WithColumnFromFunction` omitted (Dynamo 2.6 ZeroTouch cannot accept `Function`/`FunctionObject`); Shapefile DBF renames reported only in `fieldMap`; `Contains`/`StartsWith` coerce non-text via `CultureInfo.InvariantCulture`; `NtsGeometry.ToString()` recomputes metrics cleanly; `WarningCapture` uses xUnit `[Collection("WarningCapture")]` (`DisableParallelization = true`) to prevent static event leakage across parallel test classes.
- Spec 006 UI: `DynamoVisualProgramming.WpfUILibrary` 2.6.1.8786 (not `.Core`) provides `CoreNodeModels.dll` (`DSDropDownBase`); referenced with `<ExcludeAssets>runtime</ExcludeAssets>` so no Dynamo DLLs ship in `artifacts/DynamoNTS/bin/`. `EnumerationDropDownBase<TEnum>` uses a generic parameter so `typeof(TEnum)` is valid when `DSDropDownBase`'s base constructor runs `PopulateItemsCore`. `NtsGeometryTypes.Parse` checks `Enum.IsDefined` to reject numeric/flags strings. Core `DynamoNTS.csproj` keeps runtime assets so `WarningCapture` works in tests; `StageDynamoPackage` strips Dynamo DLLs when staging.
- Spec wave 002–005: user approved 4 thematic specs; renames in 002 are breaking (no compat aliases), M09 uses native Dynamo table structures (no NuGet), specs forbid duplicate logic (new nodes must facade existing primitives: `InferField`, `ResolveKey`, `SafePredicate`, STRtree, `ToDictionaries`, V1.0 converter). M14 is browser-category reorg only (NO namespace moves). M07/F15 live in spec 002 (cohesive column work); `CalculateField` absorbed into `WithColumn`, F16 absorbed into `ProfileColumn` (anti-redundancy).
- Canvas warnings use `DynamoServices.LogWarningMessageEvents.OnLogWarningMessage` (DynamoServices.dll, already referenced transitively): no new dependency. Trace is kept alongside (user decision: coexist).
- `NtsGeometry.SafePredicate` (Geometry module) is the single GeometryFixer retry ladder, shared by `Relations` and `NtsLayer.QueryIntersects`: fix the root cause once.
- Renames were applied without compatibility aliases because there are no stable v0.x users (user decision).
- Error convention kept as-is and documented: empty result gives null, no matches gives empty list, invalid input gives exception; `Write*` keeps its always-true bool.
- `NtsLayer.CreateEmpty` keeps its `Create*` name on purpose (template, not a `By*` factory of inputs).
- Phase 1 covers pure logic only: Data, Analysis (Relations), IO (WKT/WKB/GeoJSON), Projections. No `InternalsVisibleTo`; tests target the public API only.
- `TestGeometries` builders in `tests/Helpers/TestGeometries.cs` are the shared fixture source; `tests/Helpers/WarningCapture.cs` captures canvas warnings for assertions.

## Learnings and Pitfalls to Avoid
- GeoJSON elevation (RF-5): the NTS GeoJSON reader drops Z unless `GeoJsonSerializer.Dimension` is 3. That setting is static, so `GeoJSON.ParseGeoJson` saves and restores it. The writer needs `Dimension = 3` to emit Z, and rejects other values. Its default is 2, so only set 3 when the geometry or layer is 3D.
- `GeometryFactory.CreatePoint(CoordinateZ)` already yields a 3D sequence in NTS 2.6. Earlier notes blaming point creation were wrong; the loss happened in GeoJSON read/write.
- DesignScript `Polygon` derives from `Curve`: order the type checks in `NtsGeometryConverter.ByGeometry` (Point, then Polygon, then PolyCurve, then Curve) or the compiler rejects the later cases as unreachable.
- `DynamoServices.LogWarningMessageEvents.LogWarningMessage` delegate signature is `(LogWarningMessageEventArgs)`, not `(sender, args)`.
- `NtsField.InferField` Length for booleans comes from `bool.ToString()`, giving max("True"=4, "False"=5) = 5; Length depends on culture-style numeric/date formatting (tests are culture-safe).
- `SpatialSummary()` returns exactly 12 keys; `Relations.Disjoint` returns true for empty geometry (all other predicates false).
- Test output culture is `es-ES`; keep number/date assertions culture-safe.
- Iterate test fixes through full `dotnet test` runs; truncated CI output can hide the complete error list.
- Pre-existing nullable warnings remain in `NtsGeometry.cs` (WrapGeometry calls), `NtsRecord.cs`, `KML.cs`, `Shapefile.cs`, plus one transitive `MSB3277` warning (`System.Windows.Interactivity` 4.0 vs 4.5) from `DynamoVisualProgramming.WpfUILibrary` 2.6.1.8786 / `Prism` 4.1.0.
- `StageDynamoPackage` must carry `Condition="'$(TargetFramework)' != ''"` because `DynamoNTS.Dropdowns.csproj` uses plural `<TargetFrameworks>net48</TargetFrameworks>`.
- GeoJSON parse fix: NTS `GeoJsonSerializer.Dimension` rejects 3→2, so never mutate the shared static setting; `GeoJSON.ParseGeoJson` uses `new GeoJsonReader(GeometryFactory.Default, null, dimension: 3)` per call. Regression tests in `GeoJsonTests` assert malformed JSON throws `JsonException` and dimension is unchanged.

## Next Steps
- Manual Dynamo host verification for Spec 006: package 1.0.0 installed in Civil 3D 2026 (`%APPDATA%\Autodesk\C3D 2026\Dynamo\3.7\packages\DynamoNTS`); verify `"Geometry Type"` node, hidden loose enum nodes, port dropdowns, save/reload persistence, and wiring into `FilterByGeometryType`.
- Phase 2 (deferred): tests for Dynamo to NTS conversions (requires an abstraction seam; tests may not instantiate DesignScript types).
- Next specs: resolve §9 open questions and implement `004-layer-analysis`, then `005-io-universal-ux` last.
- Manual test assets live in `samples/manual-test/` (`README.md`, `gis/`, `dynamo/`, `output/`); graph 05 covers the fixed `GeoJSON.Read` path.
- Clean up pre-existing nullable warnings in `NtsGeometry.cs`, `NtsRecord.cs`, `KML.cs`, `Shapefile.cs` (separate change).
