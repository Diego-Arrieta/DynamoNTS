# DynamoNTS Architecture

DynamoNTS is a ZeroTouch library that exposes NetTopologySuite (NTS) and ProjNET capabilities to Autodesk Dynamo. It provides a GIS-oriented object model (geometries, fields, records, features, layers), topological analysis, coordinate reference system (CRS) handling, and vector format I/O, while keeping all native NTS/ProjNET types hidden behind Dynamo-friendly wrappers.

## 1. At a Glance

| Aspect | Value |
| --- | --- |
| Runtime | .NET Framework 4.8 (`net48`), x64 |
| Language | C# (`LangVersion=latest`, nullable enabled) |
| Dynamo integration | Dynamo ZeroTouch (`DynamoVisualProgramming.ZeroTouchLibrary`) |
| Geometry engine | NetTopologySuite 2.6.0 |
| Projection engine | ProjNET 2.1.0 |
| Vector formats | ESRI Shapefile, GeoJSON, KML, GPX, WKT, WKB |
| Tests | xUnit 2.5.3 on `net48` (285 tests) |
| Public API style | Classes with static factory methods (`By*`, `From*`, `Create*`) and instance actions |

## 2. Design Principles

1. **Wrap, do not leak.** Public signatures expose only DynamoNTS types, primitives, and, where explicitly intended, Autodesk DesignScript geometry. Raw NTS/ProjNET objects are `internal` and hidden from the library browser.
2. **Dynamo-first UX.** Classes are instantiable only through named factories and clearly named actions/queries, so nodes read well in the Dynamo graph.
3. **Immutable data model.** Schema, record, feature, and layer transformations return new instances. Inputs are cloned or defensively copied to avoid shared mutable state under Dynamo lacing.
4. **GIS semantics over rendering.** Geometry is topological (NTS), not visual. Conversion to DesignScript geometry is an explicit boundary operation.
5. **Tolerant at the edges.** Readers normalize heterogeneous input, infer schemas, and degrade gracefully; unsupported or invalid cases raise explicit exceptions.
6. **Culture-safe, deterministic values.** Numeric/date handling and comparisons use invariant culture internally.

## 3. Solution Layout

```
DynamoNTS/
├─ src/
│  ├─ DynamoNTS.csproj
│  ├─ Geometry/        NTS geometry wrappers and Dynamo<->NTS conversions
│  ├─ Data/            GIS tabular model: Field, Attribute, Schema, Record, Feature, Layer
│  ├─ Analysis/        Topological predicates
│  ├─ Projections/     CRS model and coordinate transformation
│  └─ IO/              Format readers/writers
├─ ui/
│  └─ DynamoNTS.Dropdowns/  Thin UI NodeModel assembly (DSDropDownBase dropdowns)
├─ package/
│  └─ pkg.json         Dynamo package manifest (staged to artifacts/DynamoNTS/)
├─ tests/
│  ├─ DynamoNTS.Tests.csproj
│  ├─ Geometry/        Enum parser tests (DesignScript conversions deferred to Phase 2)
│  ├─ Data/
│  ├─ Analysis/
│  ├─ IO/
│  ├─ Projections/
│  └─ Helpers/TestGeometries.cs
├─ docs/
├─ AGENTS.md
└─ README.md
```

## 4. Layered View

```
+---------------------------------------------------------------+
|                        Dynamo user graph                      |
+---------------------------------------------------------------+
|                         ZeroTouch API                         |
|  Geometry | Data (Schema/Record/Feature/Layer) | Analysis     |
|  Projections | IO                                             |
+---------------------------------------------------------------+
|                     DynamoNTS domain model                    |
|  NtsGeometry wrappers  <->  NtsSchema/NtsRecord/NtsFeature    |
|                    NtsLayer (schema + CRS + index)            |
+---------------------------------------------------------------+
|                 Third-party engines (internal)                |
|  NetTopologySuite | NetTopologySuite.IO.* | ProjNET           |
+---------------------------------------------------------------+
```

Namespace dependencies (arrows mean "depends on"):

```
Geometry  -> NTS (+ DesignScript geometry in conversion nodes)
Data      -> Geometry, NTS.Features
Analysis  -> Geometry, NTS
Projections -> Geometry, Data, ProjNET
IO        -> Data, Geometry, Projections, format libraries
```

`Data.NtsLayer` calls `Projections.Reprojector`, while `Projections.Reprojector` operates on `Data.NtsFeature`. This namespace-level cycle is contained within one assembly and is intentional: projection is a layer operation, and transform helpers are reused by IO. Keep it in mind when adding cross-module dependencies.

### 4.1 UI Assembly Boundary and Local Package Layout

UI dropdown nodes (`DSDropDownBase` from `CoreNodeModels.dll`) live in a separate project, `ui/DynamoNTS.Dropdowns`, with a strict one-way dependency:

```
DynamoNTS.Dropdowns (UI)  ->  DynamoNTS (core ZeroTouch)
```

The core assembly never references UI assemblies and remains fully testable outside Dynamo. `EnumerationDropDownBase<TEnum>` provides reusable enum dropdown behavior (declaration-order population, `SelectionState.Restore`, JSON deserialization constructor, and AST emission calling the core static parser). `NtsGeometryTypeDropDown` is the concrete node for `NtsGeometryType` (`NtsGeometryTypes.Parse`).

Building `DynamoNTS.Dropdowns` stages a local Dynamo package at `artifacts/DynamoNTS/`:

```
artifacts/DynamoNTS/
├─ pkg.json
├─ bin/
│  ├─ DynamoNTS.dll / .xml
│  ├─ DynamoNTS.Dropdowns.dll / .xml
│  └─ NetTopologySuite / ProjNET / Newtonsoft.Json / System.* runtime DLLs (no Dynamo host DLLs)
└─ extra/
   └─ DynamoNTS_DynamoCustomization.xml
```

## 5. Geometry Module

`DynamoNTS.Geometry` is the foundation of the model.

```
NtsGeometry (abstract)
├─ NtsPoint
├─ NtsLineString
├─ NtsPolygon
├─ NtsMultiPoint
├─ NtsMultiLineString
├─ NtsMultiPolygon
└─ NtsGeometryCollection
```

### 5.1 Wrapper Contract

- Each wrapper owns an `internal` `NtsGeometry.InternalGeometry` property holding the NTS `Geometry`.
- Constructors are `internal`; instances are created through public factories (`NtsPoint.ByCoordinates`, `NtsLineString.ByNtsPoints`, `NtsPolygon.ByRings`, `NtsMultiPolygon.ByPolygons`, etc.) or internally via `WrapGeometry`.
- Raw NTS types never appear in public signatures. Conversions to Dynamo geometry (`ToPoint`, `ToLineString`, `ToPolygon`, ...) are explicit action nodes.
- `GeometryType` returns the `NtsGeometryType` enum (`Point`, `LineString`, `Polygon`, `MultiPoint`, `MultiLineString`, `MultiPolygon`, `Mixed`, `None`).

### 5.2 Normalization Boundary

`NtsGeometry.WrapGeometry(NtsGeometry)` is the single conversion point from raw NTS output to wrapper types. It is used by overlay operations, reprojection, and all readers.

- Empty geometry maps to `null`.
- Homogeneous `GeometryCollection` content is flattened into the dominant dimension (`Polygon`, `LineString`, or `Point`, or their `Multi*` forms).
- Heterogeneous content becomes `NtsGeometryCollection`, preserving every component.
- Unknown NTS geometry types raise `NotSupportedException`.

This method is the extension seam for any new geometry wrapper.

### 5.2.1 Conversion Boundary With Dynamo (V1.0)

- `NtsGeometryConverter.ByGeometry` is the single entry point from Dynamo geometry (Point, Polygon, PolyCurve, Curve) into the topological model; unsupported types return `null` and raise a visible node warning.
- `NtsGeometry.ToGeometry` is the single exit point back to Dynamo geometry: simple geometries return one object, multi-part or heterogeneous results return a flat list.
- Curve discretization lives in `NtsLineString` (`AppendCurveCoordinates`) and is shared by the PolyCurve and single-curve paths, so both honour the same tolerance.

### 5.3 Overlay Robustness

`Intersection`, `Difference`, `Union`, and `Buffer` catch NTS `TopologyException` and retry with `GeometryFixer`. The retry strategy first fixes only invalid operands, then fixes both. This keeps Dynamo graphs running on imperfect real-world data without silently discarding failures.

### 5.4 Elevation (Z)

- `HasZ` is computed once via an `ICoordinateSequenceFilter` and cached; it is invalidated when `InternalGeometry` is replaced.
- `CoordinateDimension` is `3` when `HasZ`, otherwise `2`.
- `Force2D()` clones the geometry and writes `NaN` into Z through a filter.
- Create nodes use an explicit `keepZ` flag where elevation is optional. Defaults are generally 2D.
- GeoJSON elevation (V1.0): the NTS GeoJSON reader drops Z unless the serializer dimension is 3. `GeoJSON.ParseGeoJson` uses a dedicated `GeoJsonReader` instance constructed with dimension 3 instead of mutating the shared static `GeoJsonSerializer.Dimension`. The writer sets `Dimension = 3` only when the geometry or layer is 3D. Public accessors such as `NtsPoint.Z` still map `NaN` to `0` for planar points.

## 6. Data Module

The tabular model mirrors a GIS table and is independent from file formats.

```
NtsSchema 1---* NtsField
    |
    | governs
    v
NtsRecord 1---* NtsAttribute (Field + Value)
    |
    | used by
    v
NtsFeature = NtsGeometry + NtsRecord
    ^
    | aggregated by
NtsLayer = Name + Schema + CRS + Features + lazy STRtree index
```

### 6.1 Types

| Type | Responsibility |
| --- | --- |
| `NtsField` | Column definition: name, `NtsFieldType` (`String`, `Integer`, `Double`, `Boolean`, `Date`), length. Provides `ByNameAndType` and `InferField`. |
| `NtsAttribute` | Atomic cell: a field plus a coerced value. Provides `ByField`, `ByNameAndValue`, and internal `CoerceValue`/`InferType`. |
| `NtsSchema` | Ordered, immutable set of unique field names. `AddField`/`RemoveField` return new schemas. |
| `NtsRecord` | One attribute row backed by an NTS `AttributesTable` and governed by a schema. `WithAttribute`/`WithValue` return new records. |
| `NtsFeature` | Geometry plus record, backed by an NTS `IFeature`. Factory methods cover schema templates, records, attribute lists, and dictionaries. |
| `NtsLayer` | Collection of features with a shared schema, optional CRS, detected geometry type, lazy 3D flag, and lazy R-tree spatial index. |

### 6.2 Layer Behavior

- Construction normalizes features against the layer schema: missing fields become `null`, values are coerced, and duplicates are ignored.
- `ByFeatures` infers the schema unless an override is provided; `ByGeometries` creates a `FID` column; `CreateEmpty` creates a schema-only layer.
- Every transformation returns a new layer: `FilterByGeometryType`, `FilterByAttribute`, `Force2D`, `SetSchema`, `SetCoordinateSystem`, `Reproject`, `AddFeatures`.
- `Features` returns a defensive copy. Records are cloned whenever a feature is carried into a new layer or reprojected.
- `GeometryType` is `Mixed` when both linear and areal (or point) components coexist; `IsHomogeneous` excludes `Mixed` and `None`.
- `QueryIntersects` uses a lazily built `STRtree` for envelope filtering, then exact `Intersects` for candidates.
- `SpatialSummary` always returns the same 12 keys, including extents and CRS metadata.

### 6.3 Key Resolution

Field lookup is case-insensitive and schema-first (`ResolveKey`). This keeps Dynamo dictionaries and file attributes usable even when casing or display names differ from canonical schema names.

## 7. Analysis Module

`DynamoNTS.Analysis.Relations` exposes the DE-9IM boolean predicates as static nodes:

`Intersects`, `Contains`, `Within`, `Covers`, `CoveredBy`, `Touches`, `Crosses`, `Overlaps`, `Disjoint`.

- All predicates validate non-null inputs.
- Empty geometries short-circuit to `false`, except `Disjoint`, which returns `true`.
- Predicates are wrapped in a resilient executor that retries with `GeometryFixer` after a `TopologyException`.
- The homogeneous `(NtsGeometry, NtsGeometry) -> bool` signature makes the API predictable in Dynamo and easy to test reflectively.

## 8. Projections Module

### 8.1 `NtsCoordinateSystem`

Wraps a ProjNET `CoordinateSystem` and an EPSG code.

Resolution paths:

| Factory | Purpose |
| --- | --- |
| `ByEPSG(int)` | Built-in catalog: WGS84, Web Mercator, WGS84 UTM, SIRGAS 2000 and UTM zones, PSAD56 and UTM zones, Peru96, Cape. Throws for unknown codes. |
| `ByWKT(string)` | Parses OGC WKT and extracts the EPSG authority when present. |
| `ByPrjFile(path)` | Reads an ESRI `.prj` file and delegates to `ByWKT`. |
| `WGS84_UTM(zone, isNorth)` | Convenience wrapper for EPSG 326xx/327xx. |
| `WGS84`, `WebMercator` | Cached static instances. |

`IsEquivalentTo` compares EPSG codes first, then ProjNET parameters, and finally WKT text.

### 8.2 `Reprojector`

- `TransformGeometry`, `TransformFeature`, `TransformPoint`, `TransformPoint3D` are the public nodes.
- Equivalent CRS pairs short-circuit without math transformation, optionally updating `SRID`.
- A single `CoordinateTransformationFilter` (an NTS `ICoordinateSequenceFilter`) performs batch coordinate transformation and reuses its buffer. Layers precompile this filter once in `NtsLayer.Reproject`.
- Geometries are copied before mutation; features keep their records via cloning.
- Z is preserved, and is transformed when the math transform has a 3D source dimension.

## 9. IO Module

All readers converge on `NtsLayer`, infer or map schema fields, and accept an optional target CRS for immediate reprojection. All writers emit from `NtsLayer`.

| Format | Class | Read | Write | Notes |
| --- | --- | --- | --- | --- |
| ESRI Shapefile | `Shapefile` | `Read(shpPath, crsOverride)` | `Write(layer, shpPath)` | Uses `.shp/.dbf/.prj/.cpg`; requires homogeneous geometry; 2D only; preserves native CRS when parseable. |
| GeoJSON | `GeoJSON` | `ReadLayer(pathOrJson, crsOverride)`, `FromGeometry(json)` | `WriteLayer(layer, path)`, `ToGeometry(geometry)` | RFC 7946 plus legacy embedded CRS; reads files or raw JSON text. |
| KML | `KML` | `Read(filePath, targetCrs)` | `Write(layer, filePath)` | WGS84-native; parses Placemarks, typed schemas, SimpleData, nested geometry. |
| GPX | `GPX` | `Read(filePath, targetCrs)` | `Write(layer, filePath)` | WGS84-native; waypoints, routes, tracks; preserves per-vertex timestamps. |
| WKT | `WKT` | `FromText(wkt)` | `ToText(geometry)` | Pure geometry, no attributes. |
| WKB | `WKB` | `FromHex`, `FromBytes` | `ToHex`, `ToBytes` | Pure geometry, binary interchange. |

Common IO conventions:

- A path that exists is read from disk; GeoJSON additionally accepts inline JSON.
- `crsOverride`/`targetCrs` triggers reprojection after import.
- Schema inference walks all features, using `NtsField.InferField` per column.
- Non-fatal issues (unreadable `.prj`, 3D data written to 2D Shapefile) are reported through `System.Diagnostics.Trace.TraceWarning` instead of aborting the graph.
- Shapefile export rejects mixed layers and directs users to `FilterByGeometryType`.
- Format-specific constraints are enforced on write (homogeneous geometry, non-empty layers, string byte lengths).

## 10. Primary Data Flows

### 10.1 Import, transform, analyze, export

```
Shapefile.Read(path, targetCrs)
  -> NTS reader yields geometries + AttributesTable
  -> NtsGeometry.WrapGeometry per feature
  -> NtsField.InferField / schema mapping per column
  -> NtsLayer (schema, features, CRS, lazy STRtree)
  -> optional Reprojector.TransformFeature per feature
  -> Relations.* or NtsGeometry.Intersection/Buffer
  -> layer.FilterByGeometryType(...) if exporting to Shapefile
  -> Shapefile.Write / GeoJSON.WriteLayer / KML.Write / GPX.Write
```

### 10.2 Pure geometry pipeline

```
Dynamo Point/PolyCurve/Polygon
  -> NtsPoint/NtsLineString/NtsPolygon factories (explicit keepZ)
  -> NtsGeometry overlay/query nodes
  -> ToPoint/ToLineString/ToPolygon or WKT/WKB/GeoJSON geometry serialization
```

### 10.3 Attribute workflow

```
NtsField definitions -> NtsSchema
  -> NtsRecord.FromSchema / ByAttributes / FromDictionary
  -> NtsFeature.Create / ByRecord / ByDictionary
  -> NtsLayer.ByFeatures (schema inference or override)
  -> WithAttribute / WithValue (returns new feature/record)
```

## 11. ZeroTouch Exposure Conventions

- Public classes and public members become nodes; `[IsVisibleInDynamoLibrary(false)]` hides implementation details, internal state, and helpers that must remain callable from C#.
- Constructors are `internal`; users start from static factories. Naming is canonical (V1.0): `By*` creates from inputs, `From*` parses, `To*` converts, `Read`/`Write` touch disk, and plain verbs denote actions (`Union`, `Buffer`, `Explode`, `Transform*`). CRS parameters follow one name per role: `crs`, `sourceCrs`, `targetCrs`.
- `[DefaultArgument("...")]` supplies Dynamo-visible defaults for optional parameters.
- Public APIs avoid `ref`, `out`, generics, and raw engine types; collections are `IList<T>`, `List<T>`, arrays, or dictionaries.
- Multi-output nodes use `[MultiReturn]` (for example the numeric extents of a layer: MinX, MinY, MaxX, MaxY).
- Namespaces are aliased at the top of files (`NtsGeometries`, `DynGeometry`, `ProjCS`, etc.) to prevent collisions between NTS, ProjNET, and Autodesk types.

## 12. Error Handling Strategy

| Situation | Behavior |
| --- | --- |
| Invalid argument | `ArgumentNullException` / `ArgumentException` with parameter name. |
| Unknown EPSG | `NotSupportedException` listing supported catalog scope. |
| Unsupported NTS geometry | `NotSupportedException` from `WrapGeometry`. |
| Empty geometry/result | Returns `null` (wrappers) or empty lists; `Disjoint` is `true`. |
| Topology failure | `GeometryFixer` retry in overlays, predicates and layer spatial queries. |
| Format constraint violation | `InvalidOperationException` with actionable guidance. |
| Recoverable IO metadata issue | `System.Diagnostics.Trace.TraceWarning` plus a visible node warning. |
| Data loss or alteration of user data | Visible node warning (`DynamoServices.LogWarningMessageEvents`) stating what was lost, how much, and the alternative available. |

## 13. Testing Architecture

- Project: `tests/DynamoNTS.Tests.csproj` (xUnit, `net48`, coverlet).
- Scope: pure logic in `Data`, `Analysis`, `IO` (WKT/WKB/GeoJSON), and `Projections`. No test instantiates `Autodesk.DesignScript.Geometry` types, so the Dynamo-side conversions stay untested until Phase 2.
- `tests/Helpers/TestGeometries.cs` is the shared fixture factory (points, lines, polygons with holes, multi-geometries, features, layers).
- `Relations` tests invoke predicates by name through reflection because the signature is homogeneous; `TargetInvocationException` is unwrapped to surface the real failure.
- WKT round-trip assertions compare through `WKB.ToHex` to avoid free-text formatting differences.
- Tests target the public API only; there is no `InternalsVisibleTo`.
- Test culture is `es-ES`. Assertions must remain culture-safe.
- Verification command: `dotnet test tests/DynamoNTS.Tests.csproj` must pass with 0 failures and 0 warnings.

Phase 2 (deferred) covers Dynamo<->NTS conversions for the six geometry wrappers that depend on DesignScript geometry.

## 14. Extension Recipes

### Add a new geometry wrapper

1. Add a case to `NtsGeometryType` if the OGC type is new.
2. Create `NtsXxx : NtsGeometry` with an `internal` constructor and public factories.
3. Add a branch to `NtsGeometry.WrapGeometry` and, if collections are involved, `FlattenGeometryCollection`.
4. Add conversion nodes to/from DesignScript geometry only at the API boundary.
5. Add fixtures and tests; keep internal NTS objects out of public signatures.

### Add a new IO format

1. Add a static class under `src/IO`.
2. Read into NTS geometries/features, wrap each via `NtsGeometry.WrapGeometry`, infer fields with `NtsField.InferField`, and build an `NtsLayer`.
3. If the format has a native CRS, resolve it through `NtsCoordinateSystem`; if a target CRS is supplied, reproject with `Reprojector`.
4. Write from `NtsLayer`, enforcing the format's geometry and schema constraints.
5. Expose file-path overloads consistently and report recoverable issues with `Trace.TraceWarning`.

### Add a CRS

Extend the `ByEPSG` catalog with a ProjNET definition (prefer WKT for clarity) or rely on `ByWKT`/`ByPrjFile` for arbitrary definitions. Keep `EPSG`, `Name`, and authority metadata consistent so `IsEquivalentTo` works.

## 15. Known Constraints and Pitfalls

- **NTS 2.0+ 3D flagging:** creating a point from `CoordinateZ` may leave the sequence flagged 2D. Treat `HasZ` as the source of truth and test Z behavior explicitly.
- **Shapefile limits:** homogeneous geometry only, 2D only, DBF field types and string lengths constrained. Split mixed layers and drop Z before export.
- **GeoJSON and CRS:** RFC 7946 assumes WGS84; legacy embedded CRS is supported on read but writers follow current behavior in `GeoJSON`.
- **Culture:** internal comparisons use invariant culture, but field inference for booleans and dates depends on `ToString`; assertions and format tests must stay culture-safe.
- **Null semantics:** `ByAttributes` fills missing schema fields with `null`; null items in input lists are skipped.
- **Layer immutability:** never mutate a layer or record in place; use the `With*`, `Set*`, `Filter*`, and `Reproject` methods.
- **Index staleness:** the `STRtree` is built lazily from the layer's feature snapshot; new layers get new indexes.
- **Dynamo lacing:** clone records and defensively copy collections so repeated executions do not share attribute tables.

## 16. Current Status and Roadmap

- Core ZeroTouch integration is functional (v1.0): geometry wrappers, tabular model, predicates, CRS handling, and six IO formats, with generic Dynamo<->topological conversion, numeric extents, and visible data-loss warnings.
- Test suite: 285 tests, 0 failures.
- Phase 2 is deferred pending a seam or test strategy for DesignScript geometry.
- Z handling in GeoJSON resolved in V1.0 (RF-5). Phase 2 remains deferred.
