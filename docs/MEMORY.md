# MEMORY.md — DynamoNTS
Project memory across sessions. Max ~50 lines: summarize or remove what is no longer useful.

## Current State
- Active development (v0.x): Core ZeroTouch integration between Dynamo, NetTopologySuite, and ProjNET is functional.
- Phase 1 test suite complete: `tests/DynamoNTS.Tests.csproj` (xUnit 2.5.3, net48, coverlet), 281 tests passing, 0 warnings.
- Phase 2 (Dynamo↔NTS geometry conversion tests) deferred: 6 nodes depend on `Autodesk.DesignScript.Geometry` (`NtsPoint`, `NtsLineString`, `NtsPolygon`, `NtsMultiPoint`, `NtsMultiLineString`, `NtsMultiPolygon`).

## Decisions (and Why)
- Phase 1 covers pure logic only: Data, Analysis (Relations), IO (WKT/WKB/GeoJSON), Projections. No `InternalsVisibleTo`; tests target public API only.
- Reflection helper in `tests/Analysis/RelationsTests.cs` invokes `Relations` predicates by name (signature is homogeneous); unwraps `TargetInvocationException` to rethrow inner exception.
- `TestGeometries` builders in `tests/Helpers/TestGeometries.cs` are the shared fixture source (Point, Line, Square, SquareWithHole, Multi*, Feature, Layer).
- WKT round-trip tests compare via `WKB.ToHex` to sidestep free-text formatting differences.
- `dotnet test tests/DynamoNTS.Tests.csproj` must pass with 0 failures / 0 warnings (also in AGENTS.md Verification).

## Learnings and Pitfalls to Avoid
- NTS 2.0 quirk: `GeometryFactory.Default.CreatePoint(CoordinateZ)` keeps Z value but the coordinate sequence is not flagged 3D (`HasZ=false`). Consequences: `GeoJsonWriter` drops Z ([x,y] only); reading `[x,y,z]` GeoJSON yields Z=NaN (public `NtsPoint.Z` → 0). Tests encode this observed contract; flagged as candidate issue, not fixed in src.
- `NtsField.InferField` Length for booleans comes from `bool.ToString()` → max("True"=4, "False"=5) = 5; Length depends on culture-style numeric/date formatting (tests are culture-safe).
- `NtsRecord.ByAttributes` fills missing schema fields with null entries; null entries in input lists are skipped (use `null!` typed lists to avoid CS8620 warnings).
- `SpatialSummary()` returns exactly 12 keys; `Relations.Disjoint` returns true for empty geometry (all other predicates false).
- Test output culture is `es-ES`; keep number/date assertions culture-safe.
- Iterate test fixes through full `dotnet test` runs; truncated CI output can hide the complete error list.

## Next Steps
- Phase 2 (deferred): tests for Dynamo↔NTS conversions in Geometry module (requires Dynamo assemblies or abstraction seam).
- Candidate issue for review: 3D handling of `NtsPoint.ByCoordinatesXYZ` (Z present but not flagged 3D; see NTS quirk above) — ask before touching src.
