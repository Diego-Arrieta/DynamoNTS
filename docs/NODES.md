# DynamoNTS Node Catalog

Complete inventory of every public, Dynamo-visible node exposed by the library at the **V1.2 state (specs 001 + 002 + 003 + 006)**. A node is any public class member that is not marked `[IsVisibleInDynamoLibrary(false)]`. Display categories are `DynamoNTS.Geometry`, `DynamoNTS.Data`, `DynamoNTS.Analysis`, `DynamoNTS.Projections`, `DynamoNTS.IO` (flat per-module mapping from `DynamoNTS_DynamoCustomization.xml`).

Conventions used in this catalog:

- Factories are static `By*` (creation from inputs) / `From*` (parsing text/binary); immutable modified copies use `With*`; conversions to Dynamo use `To*`; disk operations are `Read`/`Write`; actions/filters are plain verbs (`Union`, `Buffer`, `Explode`, `Where`, `SortBy`, `Reproject`, `Transform*`).
- CRS parameters follow one name per role: `crs`, `assumeCrs`, `sourceCrs`, `targetCrs`.
- `[D] value` marks a Dynamo-visible default (`[DefaultArgument]`).
- `?` on a return type means the node can output `null` (empty result or missing item); Dynamo graphs must tolerate it.
- "Throws" lists the exception types the user can actually see in the node error bubble.
- Three message levels: **Error** (exception stopping the node), **Warning** (data loss/alteration: canvas `LogWarningMessageEvents` + `report.warnings` / `warnings`), **Info** (non-destructive action such as ignored `assumeCrs` or automatic reprojection: `report.info` only, no canvas noise).

### V1.0 → V1.1 Renames (no compatibility aliases)

| Previous (V1.0) | Canonical (V1.1) | Notes |
| --- | --- | --- |
| `NtsGeometryConverter.ByGeometry` | `NtsGeometry.ByDynamoGeometry` | Also adds `NtsGeometry.ByDynamoGeometries`; `tolerance` → `curveTolerance`. |
| `NtsGeometry.ToGeometry` | `NtsGeometry.ToDynamo` | Identical flattening behavior; guards empty geometry. |
| `NtsLayer.SetSchema` | `NtsLayer.WithSchema` | Preserves `CrsSource`. |
| `NtsLayer.SetCoordinateSystem` | `NtsLayer.WithCoordinateSystem` | Identical behavior. |
| `NtsLayer.FilterByAttribute` | `NtsLayer.Where` | Expanded with `NtsFilterOperator` (default `Equal`). |
| `NtsFeature.BySchema` | `NtsFeature.ByGeometryAndSchema` | Full role name. |
| `NtsRecord.FromDictionary` | `NtsRecord.ByDictionary` | Reserves `From*` for text/binary parsing. |

---

## 1. Geometry (`DynamoNTS.Geometry`)

### NtsGeometry (abstract base — members inherited by all concrete wrappers)

| Node | Signature | Behavior |        
| --- | --- | --- |
| `GeometryType` | `→ NtsGeometryType` | OGC type of the instance; `None` fallback. `NtsGeometryCollection` always returns `Mixed`. |
| `HasZ` | `→ bool` | True if valid 3D coordinates exist (cached); false for empty geometry. |
| `CoordinateDimension` | `→ int` | `3` when `HasZ`, else `2`. |
| `Intersection` | `(other: NtsGeometry) → NtsGeometry?` | Topological intersection. Throws on null; result empty → `null`. `TopologyException` → GeometryFixer retry (invalid inputs, then both). |
| `Difference` | `(other: NtsGeometry) → NtsGeometry?` | `this − other`. Same null/throw/retry pattern. |
| `Union` | `(other: NtsGeometry) → NtsGeometry?` | Topological union. Same pattern; can return a Multi*/Mixed wrapper. |
| `Buffer` | `(distance: double) → NtsGeometry?` | Single-argument buffer (no cap/join/segments). Same retry pattern; empty result → `null`. |
| `Force2D` | `() → NtsGeometry?` | Clone with Z cleared (`NaN`). Source empty → `null`; already-2D → no-op clone. |
| `DistanceTo` | `(other: NtsGeometry) → double` | Minimum Euclidean distance. Throws on null. |
| `IsValid` / `IsSimple` | `() → bool` | Strict OGC validity/simplicity checks (no automatic repair). |
| `ValidationMessage` | `() → string?` | Detailed `IsValidOp` error text, or `null` when valid. |
| `MakeValid` | `() → NtsGeometry?` | Explicit `GeometryFixer` repair without mutating input; valid copy if already valid; throws if unrepairable. |
| `Simplify` / `SimplifyTopologyPreserving` | `(distanceTolerance: double) → NtsGeometry?` | Douglas-Peucker / topology-preserving simplification. Positive tolerance required; collapse to empty returns `null` + warning. |
| `Densify` | `(maxSegmentLength: double) → NtsGeometry?` | Inserts interpolated vertices on segments longer than `maxSegmentLength`. |
| `ConvexHull` / `EnvelopeRect` / `MinimumBoundingCircle` / `MinimumRotatedRectangle` | `() → NtsGeometry?` | Bounding envelopes (2-point `ConvexHull` yields `LineString`). |
| `Reverse` / `Normalize` | `() → NtsGeometry?` | Immutable reversed / canonical-order copies. |
| `ClosestPoint` / `ShortestLine` | `(other: NtsGeometry) → NtsPoint? / NtsGeometry?` | Nearest point on `this` / shortest segment (length equals `DistanceTo`). Empty input → `null`. |
| `Snap` / `SnapTo` | `(tolerance) / (other, tolerance) → NtsGeometry?` | Vertex/segment snapping with `GeometryFixer` retry ladder. |
| `OffsetCurve` | `(distance: double) → NtsGeometry?` | Signed parallel offset (+ left, − right) with repair ladder; empty result → `null` + warning. |
| `Split` | `(cutter: NtsGeometry) → List<NtsGeometry>` | Splits line/polygon by valid linear cutter. Non-intersecting cutter returns a copy of `this`. |
| `UnaryUnion` *(static)* | `(geometries: IEnumerable<NtsGeometry>) → NtsGeometry?` | GIS dissolve / unary union of a list. Skips null/empty with warning; uses repair ladder. |
| `LineMerge` / `NodeLines` *(static)* | `(geometries: IEnumerable<NtsGeometry>) → NtsGeometry?` | Merges contiguous lines / nodes all intersections. Skips null/empty with warning. |
| `Polygonize` *(static)* | `(geometries, includeHoles = [D] true) → NtsGeometry?` | Builds polygons from closed linework; warns with count of discarded dangles/cut edges/invalid rings. |
| `ByDynamoGeometry` | `(geometry: object?, keepZ: bool = [D] false, curveTolerance: double = [D] 0.01) → NtsGeometry?` | Single entry point for any Dynamo geometry: Point → NtsPoint, Polygon → NtsPolygon, PolyCurve/Curve → NtsLineString. Unsupported types or null → `null` + canvas warning naming received and accepted types. |
| `ByDynamoGeometries` | `(geometries: IList<object?>, keepZ: bool = [D] false, curveTolerance: double = [D] 0.01) → List<NtsGeometry?>` | Preserves list length, order, and `null` at non-convertible positions; warns per skipped item. |
| `ToDynamo` | `() → object?` | Converts back to Dynamo geometry: simple → single object (Point / PolyCurve / Polygon); Multi\* or mixed collection → flat list. Null if the geometry is empty. Warns when polygon holes are omitted. |
| `ToString` | `() → string` | One-line invariant summary with OGC wrapper, dimension (2D/3D), and dominant metric (coordinates, length, area, hole/part count). |

### NtsPoint

| Node | Signature | Behavior |
| --- | --- | --- |
| `ByPoint` | `(point: Dynamo Point, keepZ: bool = [D] false) → NtsPoint` | Throws on null. Z is kept only when `keepZ` is true. |
| `ByCoordinates` | `(x: double, y: double) → NtsPoint` | Strictly 2D. |
| `ByCoordinatesXYZ` | `(x: double, y: double, z: double) → NtsPoint` | 3D point; subject to the same flagging quirk. |
| `ToPoint` | `() → Dynamo Point` | NaN Z → 0. |
| `X` / `Y` | `→ double` | Coordinate accessors. |
| `Z` | `→ double` | Returns 0 when strictly 2D. |

### NtsLineString

| Node | Signature | Behavior |
| --- | --- | --- |
| `ByNtsPoints` | `(points: IEnumerable<NtsPoint>) → NtsLineString` | Preserves 3D if any point has Z. Throws: null list; fewer than 2 (distinct-after-cleaning) points. |
| `ByPolyCurve` | `(polyCurve: PolyCurve, keepZ: bool = [D] false, curveTolerance: double = [D] 0.01) → NtsLineString` | Discretizes arcs by sagitta tolerance (NaN/≤0 silently reset to 0.01; max 1000 segments per arc). Throws if fewer than 2 distinct vertices. |
| `ToPolyCurve` | `() → PolyCurve` | NaN Z → 0. |
| `Length` | `→ double` | Total length. |
| `IsClosed` | `→ bool` | Start equals end. |
| `StartPoint` / `EndPoint` | `→ NtsPoint` | Endpoints. |

No vertex-list accessor exists (no `GetVertices` / `Coordinates`).

### NtsPolygon

| Node | Signature | Behavior |
| --- | --- | --- |
| `ByPolygon` | `(polygon: Dynamo Polygon, keepZ: bool = [D] false) → NtsPolygon` | Exterior boundary only; ring auto-closed. Throws on null. |
| `ByRings` | `(exteriorRing: NtsLineString, interiorRings: IList<NtsLineString>? = [D] null) → NtsPolygon` | Null/empty holes silently skipped. Throws if exterior has fewer than 3 distinct coords (4 after closing). |
| `ByPolyCurves` | `(exteriorCurve: PolyCurve, interiorCurves: IList<PolyCurve>? = [D] null, keepZ: bool = [D] false, curveTolerance: double = [D] 0.01) → NtsPolygon` | Delegates to `ByPolyCurve` + `ByRings` with `curveTolerance`. |
| `ToPolygon` | `() → Dynamo Polygon` | **Silently drops holes** (Dynamo Polygon cannot carry them). |
| `ToPolyCurves` | `() → List<PolyCurve>` | All rings; index 0 = exterior, rest = holes. |
| `Area` | `→ double` | Exterior minus holes. |
| `Perimeter` / `ExteriorPerimeter` | `→ double` | Total / exterior-only. |
| `Centroid` | `→ NtsPoint` | May fall outside the shape. |
| `PointOnSurface` | `→ NtsPoint` | Guaranteed interior. |
| `ExteriorRing` | `→ NtsLineString` | Outer boundary. |
| `Holes` | `→ List<NtsLineString>` | Interior rings. |
| `HoleCount` / `HasHoles` | `→ int` / `→ bool` | Hole metrics. |

### NtsMultiPoint / NtsMultiLineString / NtsMultiPolygon

| Node | Signature | Behavior |
| --- | --- | --- |
| `ByPoints` / `ByLineStrings` / `ByPolygons` | `(items: IEnumerable<...>) → NtsMultiX` | Throws on null list or zero valid items; null/empty entries are **silently skipped**. |
| `ToPoints` / `ToPolyCurves` / `ToPolygons` | `() → List<Dynamo ...>` | `ToPolygons` drops holes (inherits `ToPolygon` behavior). |
| `Explode` | `() → List<Nts...>` | Parts as NTS wrappers. |
| `Count` | `→ int` | Number of parts. |
| `Length` (MLS) / `Area`, `Perimeter`, `Centroid` (MPoly) | metrics | Combined totals. |

### NtsGeometryCollection

| Node | Signature | Behavior |
| --- | --- | --- |
| `ByGeometries` | `(geometries: IEnumerable<NtsGeometry>) → NtsGeometryCollection` | Null/empty entries silently skipped; **zero valid items yields an empty collection, not an error**. |
| `Geometries` | `→ List<NtsGeometry>` | Contents. |
| `Count` | `→ int` | Size. |
| `Explode` | `() → List<NtsGeometry>` | Parts. |
| `GeometryType` | `→ NtsGeometryType` | Always `Mixed`. |

There is **no `To*` conversion back to Dynamo geometry** for this class.

### NtsGeometryType (enum + dropdown node)

`None`, `Point`, `LineString`, `Polygon`, `MultiPoint`, `MultiLineString`, `MultiPolygon`, `Mixed`.

- Exposed in the library browser as a single **`"Geometry Type"`** dropdown node (`DynamoNTS.Dropdowns.NtsGeometryTypeDropDown`, output port `geometryType`, default selection `None`, category `DynamoNTS.Geometry`).
- The enum itself is marked `[IsVisibleInDynamoLibrary(false)]` to hide the 8 loose auto-generated enum nodes from the browser while keeping native port dropdowns (e.g. on `NtsLayer.FilterByGeometryType`) available.
- Backed by the hidden static helper `NtsGeometryTypes.Parse(string name)` (`[IsVisibleInDynamoLibrary(false)]`, case-sensitive, throws `ArgumentException` listing valid members on invalid or numeric input).
- **Packaging note:** UI dropdown nodes (`DSDropDownBase`) require installing DynamoNTS as a Dynamo package (`pkg.json` + `bin/` + `extra/`); loading only the DLL via *Import Library* will not register `"Geometry Type"`.

*(Note: `NtsGeometryConverter` was removed in V1.1; use `NtsGeometry.ByDynamoGeometry` / `ByDynamoGeometries`.)*

---

## 2. Data (`DynamoNTS.Data`)

### NtsField

| Node | Signature | Behavior |
| --- | --- | --- |
| `ByNameAndType` | `(name: string, type: NtsFieldType, length: int = [D] 50) → NtsField` | Throws on blank name; length silently clamped to 1–254. |
| `InferField` | `(name: string, values: IEnumerable<object?>) → NtsField` | Promotions: Int+Double→Double; out-of-range int64→Double; bool/date mixed with numerics→String; all-null→String(50). |
| `Name` / `Type` / `Length` | `→ string` / `NtsFieldType` / `int` | Column metadata. |

### NtsAttribute

| Node | Signature | Behavior |
| --- | --- | --- |
| `ByField` | `(field: NtsField, value: object?) → NtsAttribute` | Invariant-culture coercion; throws `InvalidCastException` on failed coercion; null/DBNull → null value. |
| `ByNameAndValue` | `(fieldName: string, value: object?) → NtsAttribute` | Type inferred from value. |
| `Field` / `Name` / `Type` / `Value` | accessors | Cell contents (`Value` is `object?`). |

### NtsSchema

| Node | Signature | Behavior |
| --- | --- | --- |
| `ByFields` | `(fields: IList<NtsField>) → NtsSchema` | No XML doc. Null/empty → `Empty()`; null entries skipped; **duplicate name (case-insensitive) throws**. |
| `Empty` | `() → NtsSchema` | No XML doc. |
| `AddField` | `(field: NtsField) → NtsSchema` | No XML doc. New schema (immutable); throws on null/duplicate. |
| `RemoveField` | `(fieldName: string) → NtsSchema` | No XML doc. Throws on blank; **unknown name silently no-ops**. |
| `FieldByName` | `(fieldName: string) → NtsField?` | No XML doc. Case-insensitive; null if missing. |
| `FieldNames` / `FieldCount` / `Fields` | accessors | Defensive copies. |

### NtsRecord

| Node | Signature | Behavior |
| --- | --- | --- |
| `ByAttributes` | `(attributes: IList<NtsAttribute>, schema: NtsSchema? = [D] null) → NtsRecord` | Null entries skipped; schema fields not covered back-filled with null. |
| `ByDictionary` | `(dictionary: IDictionary<string, object?>) → NtsRecord` | Renamed from `FromDictionary` in V1.1. Types inferred per value; empty → `Empty()`. |
| `FromSchema` | `(schema: NtsSchema) → NtsRecord` | All values null. Throws on null. |
| `Empty` | `() → NtsRecord` | |
| `GetAttribute` / `GetAttributeByName` | `(field: object / string) → NtsAttribute?` | Null if missing; case-insensitive. |
| `GetValue` / `GetValueByName` | `(field: object / string) → object?` | Null if missing/DBNull. |
| `WithAttribute` | `(attribute: NtsAttribute) → NtsRecord` | New record; extends schema if new column. |
| `WithValue` / `WithValueByName` | `(field: object/string, value: object?) → NtsRecord` | Coercion may throw `InvalidCastException`. |
| `ToDictionary` | `() → Dictionary<string, object?>` | Case-insensitive comparer. |
| `Schema` / `Keys` / `Count` / `Fields` / `Values` | accessors | Row contents. |

The `object`-typed lookups (`GetAttribute`, `GetValue`, `WithValue`) duplicate the string-only variants, doubling near-identical nodes on Record and Feature.

### NtsFeature

| Node | Signature | Behavior |
| --- | --- | --- |
| `ByGeometryAndSchema` | `(geometry: NtsGeometry, schema: NtsSchema) → NtsFeature` | Template feature, values null. Renamed from `BySchema` in V1.1. |
| `ByRecord` | `(geometry: NtsGeometry, record: NtsRecord) → NtsFeature` | Record cloned; null record tolerated → empty. |
| `ByAttributes` | `(geometry: NtsGeometry, attributes: IList<NtsAttribute>) → NtsFeature` | Null list → empty. |
| `ByDictionary` | `(geometry: NtsGeometry, properties: IDictionary<string, object?>) → NtsFeature` | Null → empty record. |
| `GetAttribute` / `GetAttributeByName` / `GetValue` / `GetValueByName` | `→ NtsAttribute? / object?` | Same semantics as Record. |
| `WithAttribute` / `WithValue` / `WithValueByName` | `→ NtsFeature` | Immutable update. |
| `Geometry` / `Record` / `Schema` | accessors | Contents. |

### NtsFilterOperator (enum)

`Equal`, `NotEqual`, `GreaterThan`, `GreaterOrEqual`, `LessThan`, `LessOrEqual`, `In`, `Contains`, `StartsWith`, `IsNull`, `Between`.

### NtsLayer

| Node | Signature | Behavior |
| --- | --- | --- |
| `ByFeatures` | `(features: IList<NtsFeature>, name: string = [D] "Layer", crs: NtsCoordinateSystem? = [D] null, schemaOverride: NtsSchema? = [D] null) → NtsLayer` | Throws on null/empty list; features without geometry are skipped **with a warning**; all attributes re-coerced into the canonical schema (may throw). |
| `ByGeometries` | `(geometries: IList<NtsGeometry>, name: string = [D] "Layer", crs = [D] null) → NtsLayer` | Adds 1-based `FID` Integer column; null geometries skipped. |
| `ByDynamo` | `(geometries: IList<object?>, dictionaries = [D] null, name: string = [D] "Layer", crs = [D] null, keepZ = [D] false, curveTolerance = [D] 0.01) → NtsLayer` | Layer-first entry point from Dynamo geometries and optional aligned attribute dictionaries (`FID` when null). Mismatched lengths use shorter count + warning; invalid geometries skip the pair + warning. |
| `ByTable` | `(headers: IList<string>, rows: IEnumerable<IEnumerable<object?>>, name = [D] "Table", crs = [D] null, xColumn = [D] "X", yColumn = [D] "Y", zColumn = [D] null) → NtsLayer` | Point layer from native table data. Missing X/Y/Z column throws listing headers. Null/non-numeric Z falls back to 2D + warning; invalid X/Y skips row + warning; short/long rows pad/trim + warning. |
| `CreateEmpty` | `(name: string, schema: NtsSchema, crs = [D] null) → NtsLayer` | Schema-only layer. Kept as `Create*` on purpose: it is a template, not a `By*` factory of inputs. |
| `QueryIntersects` | `(searchGeometry: NtsGeometry) → List<NtsFeature>` | STRtree envelope pass + exact test with the GeometryFixer repair ladder (same resilience as `Relations`); null/empty search → empty list. |
| `FilterByGeometryType` | `(targetType: NtsGeometryType) → NtsLayer` | `{Name}_{type}`; result may be empty. |
| `Where` | `(fieldName: string, op: NtsFilterOperator = [D] Equal, value: object? = [D] null) → NtsLayer` | Replaces `FilterByAttribute` (V1.1). Supports all 11 operators; invariant culture, 1e-9 numeric tolerance, non-text coercion for `Contains`/`StartsWith`, nulls never match except `IsNull`. Missing column throws listing available columns. Result named `{Name}_Where`. |
| `AddField` | `(fieldName: string, type: NtsFieldType, length: int = [D] 50) → NtsLayer` | Appends a null-filled column without mutating the source layer. |
| `WithColumn` | `(fieldName: string, values: IList<object?>) → NtsLayer` | Creates or replaces a column aligned by index using `InferField`. Shorter/longer lists pad with null / ignore extras + warning. *(Note: `WithColumnFromFunction` is not supported in Dynamo 2.6 ZeroTouch; evaluate outside and pass the list to `WithColumn`.)* |
| `RenameColumn` | `(oldName: string, newName: string) → NtsLayer` | Preserves position, type, length, and values. Throws on missing column or case-insensitive collision. |
| `RemoveColumns` | `(fieldNames: IList<string>) → NtsLayer` | Drops specified columns; unknown names ignored with warning; empty schema is valid. |
| `SortBy` | `(fieldName: string, ascending: bool = [D] true) → NtsLayer` | Stable invariant sort; nulls always placed last. |
| `GetColumnValues` | `(fieldName: string) → List<object?>` | Flat column access. Throws on blank. |
| `ToDictionaries` | `() → List<Dictionary<string, object?>>` | Records as native dictionaries. |
| `ToDynamo` | `() → [MultiReturn] geometries, dictionaries` | Flattens multi-part geometries in feature order (`geometries` may exceed `dictionaries`). Empty layer returns empty lists + warning. |
| `ToTable` | `() → [MultiReturn] headers, rows` | Native headers + row lists for Excel/CSV nodes (preserves raw `DateTime`). |
| `Force2D` | `() → NtsLayer` | `{Name}_2D`; features that cannot be flattened are dropped **with a warning**. |
| `WithSchema` | `(newSchema: NtsSchema) → NtsLayer` | Renamed from `SetSchema` (V1.1). Keeps matching columns, drops omitted, nulls new; preserves `CrsSource`. |
| `WithCoordinateSystem` | `(crs: NtsCoordinateSystem) → NtsLayer` | Renamed from `SetCoordinateSystem` (V1.1). Tags CRS without moving coordinates. |
| `Reproject` | `(targetCrs: NtsCoordinateSystem) → NtsLayer` | Pre-compiles the batch filter; throws `InvalidOperationException` if layer CRS undefined; equivalent CRS → tagged copy. |
| `AddFeatures` | `(features: IList<NtsFeature>) → NtsLayer` | Null/empty → returns same layer; non-conforming columns dropped. |
| `Extents` | `() → NtsGeometry?` | Envelope polygon; **null if no valid geometries**. |
| `ExtentsNumbers` | `() → double?[]` (multi-return `MinX`, `MinY`, `MaxX`, `MaxY`) | Numeric bounds in one node; all four outputs are null **plus a warning** when the layer has no valid geometries. |
| `SpatialSummary` | `() → Dictionary<string, object>` | Fixed 12 keys (Name, FeatureCount, GeometryType, IsHomogeneous, Dimension, EPSG, CRS, FieldCount, XMin, YMin, XMax, YMax); numeric bounds require dictionary lookups. |
| `Name` / `Schema` / `Features` / `Geometries` / `Records` / `Count` | accessors | Defensive copies. |
| `CoordinateSystem` | `→ NtsCoordinateSystem?` | Null if undefined. |
| `GeometryType` / `IsHomogeneous` / `Is3D` / `CoordinateDimension` | type metrics | Point+MultiPoint collapse to the multi type. |
| `CrsSource` | `→ string` | `prj` / `embedded` / `assumed` / `override` / `reprojected` / `unreadable` / `none`. |

---

## 3. Analysis (`DynamoNTS.Analysis`)

### Relations (static)

DE-9IM boolean predicates:
- Binary `(a: NtsGeometry, b: NtsGeometry) → bool`: `Intersects`, `Contains`, `Within`, `Covers`, `CoveredBy`, `Touches`, `Crosses`, `Overlaps`, `Disjoint`, `Equals`.
- Extended: `EqualsExact(a, b, tolerance = [D] 0.0)`, `IsWithinDistance(a, b, distance)`, `Relate(a, b, pattern)` (9-char DE-9IM pattern in `012TF*`).

- Throw on null inputs (and invalid tolerance/distance/pattern); either geometry empty → `false`, **except `Disjoint` → `true`**.
- `TopologyException` → GeometryFixer retry ladder (fix invalid operands → fix both → propagate).

### NtsPreparedGeometry

- `ByGeometry(geometry: NtsGeometry) → NtsPreparedGeometry`: pre-indexed wrapper for fast repeated queries against many candidates.
- Instance predicates matching `Relations`: `Intersects`, `Contains`, `Within`, `Covers`, `CoveredBy`, `Touches`, `Crosses`, `Overlaps`, `Disjoint`.
- Falls back silently to `Relations.*` if preparation or prepared evaluation fails for an unsupported/invalid geometry.

---

## 4. Projections (`DynamoNTS.Projections`)

### NtsCoordinateSystem

| Node | Signature | Behavior |
| --- | --- | --- |
| `ByEPSG` | `(epsgCode: int) → NtsCoordinateSystem` | Closed catalog (~13 entries): 4326, 3857/900913, WGS84 UTM 32601–60/32701–60, SIRGAS2000 4674 + 31717–19/31977–79, PSAD56 4248 + 24877–79, Peru96 5373, Cape 4222. Anything else throws `NotSupportedException`. **No node lists supported codes.** |
| `ByWKT` | `(wktString: string) → NtsCoordinateSystem` | Auto-extracts EPSG authority; EPSG=0 when absent. Throws on blank. |
| `ByPrjFile` | `(prjFilePath: string) → NtsCoordinateSystem` | Throws `FileNotFoundException` / `ArgumentException`. |
| `ByWgs84Utm` | `(zone: int, isNorth: bool) → NtsCoordinateSystem` | Renamed from `WGS84_UTM` in V1.0. Zone outside 1–60 throws. |
| `ByWgs84` / `ByWebMercator` | `() → NtsCoordinateSystem` | Standard WGS84 (4326) and Web Mercator (3857). Renamed from the `WGS84` / `WebMercator` static properties in V1.0. |
| `EPSG` | `→ int` | 0 if undefined. |
| `Name` | `→ string` | Fallback "Unknown CRS". |
| `IsEquivalentTo` | `(other: NtsCoordinateSystem?) → bool` | EPSG → ProjNET params → WKT text; null → false. |

### Reprojector (static)

| Node | Signature | Behavior |
| --- | --- | --- |
| `TransformGeometry` | `(geometry: NtsGeometry, sourceCrs: NtsCoordinateSystem, targetCrs: NtsCoordinateSystem) → NtsGeometry?` | Single-item only (no list overload; each call rebuilds the math transform — perf trap on large lists). Equivalent CRS → copy + SRID stamp; empty result → null. |
| `TransformFeature` | `(feature: NtsFeature, sourceCrs, targetCrs) → NtsFeature` | Record cloned; internal reprojection failure throws. |
| `TransformPoint` | `(x: double, y: double, sourceCrs, targetCrs) → double[]` | Returns `[X, Y]` array (user must index; no multi-output). |
| `TransformPoint3D` | `(x: double, y: double, z: double, sourceCrs, targetCrs) → double[]` | Returns `[X, Y, Z]`; z passed through when transform is 2D. |

Layer-scale reprojection lives on `NtsLayer.Reproject` (the only batch-efficient path). Three verb families cover one concept: `Reproject` / `Transform*` / `Set*`.

---

## 5. IO (`DynamoNTS.IO`)

### NtsTextEncoding (enum)

`UTF8` (default), `ASCII`, `ISO88591` — applies to `Shapefile.Write` `.dbf`/`.cpg` output.

All layer-level `Read` nodes return `[MultiReturn("layer", "report")]` where `report` contains fixed keys: `featureCount`, `skippedCount`, `crsSource`, `fieldMap`, `warnings`, `info`.
All layer-level `Write` nodes return `[MultiReturn("success", "files", "fieldMap", "warnings")]` and throw `IOException` when `overwrite = false` and destination file(s) exist.

| Node | Signature | Behavior |
| --- | --- | --- |
| `WKT.FromText` | `(wktString: string) → NtsGeometry?` | Parses 2D/3D, ISO `POINT Z` and legacy. Blank throws; empty geometry → null; NTS parse errors propagate. |
| `WKT.ToText` | `(geometry: NtsGeometry) → string` | Preserves Z when present. |
| `WKB.FromHex` | `(hexString: string) → NtsGeometry?` | Accepts `0x`/`\x` prefixes and `SRID=…;` headers; bad input throws `ArgumentException`/`FormatException`; null if empty. |
| `WKB.FromBytes` | `(bytes: byte[]) → NtsGeometry?` | |
| `WKB.ToHex` / `WKB.ToBytes` | `(geometry) → string / byte[]` | Uppercase hex / little-endian; EWKB SRID included when > 0. |
| `GeoJSON.Read` | `(path: string, assumeCrs = [D] null, targetCrs = [D] null) → [MultiReturn] layer, report` | Accepts file path or inline JSON. Elevation (Z) is preserved. Unknown embedded EPSG → warning; no embedded CRS uses `assumeCrs` (`crsSource='assumed'`, info) or WGS84 (`crsSource='none'`). |
| `GeoJSON.Write` | `(layer: NtsLayer, path: string, overwrite = [D] false) → [MultiReturn] success, files, fieldMap, warnings` | Writes Z when 3D; auto-reprojects to WGS84; throws if CRS undefined or destination exists with `overwrite=false`. |
| `GeoJSON.FromGeometry` / `ToGeometry` | `(jsonText) → NtsGeometry?` / `(geometry) → string` | Bare-geometry fragments only (preserves Z). |
| `Shapefile.Read` | `(path: string, assumeCrs = [D] null, targetCrs = [D] null) → [MultiReturn] layer, report` | Empty shapefile → empty layer with DBF schema; unreadable `.prj` → warning (`unreadable`) or `assumeCrs` (`assumed`); `targetCrs` with unknown source CRS relabels + warning. |
| `Shapefile.Write` | `(layer: NtsLayer, path: string, overwrite = [D] false, encoding = [D] UTF8) → [MultiReturn] success, files, fieldMap, warnings` | Checks sidecars (`.shp/.shx/.dbf/.prj/.cpg`); deletes stale `.prj` when overwriting with CRS-less layer; `fieldMap` lists DBF renames; `files` lists created files; warns on 3D drop, truncations, skipped features. |
| `KML.Read` | `(path: string, assumeCrs = [D] null, targetCrs = [D] null) → [MultiReturn] layer, report` | Always WGS84 (`embedded`); `assumeCrs` recorded in `report.info` (no canvas warning); skipped placemarks warned and counted. |
| `KML.Write` | `(layer, path, overwrite = [D] false) → [MultiReturn] success, files, fieldMap, warnings` | Validates overwrite; no-CRS out-of-bounds throws; warns on dropped features. |
| `GPX.Read` | `(path, assumeCrs = [D] null, targetCrs = [D] null) → [MultiReturn] layer, report` | Always WGS84 (`embedded`); `assumeCrs` recorded in `report.info` (no canvas warning); skipped routes/segments warned and counted. |
| `GPX.Write` | `(layer, path, overwrite = [D] false) → [MultiReturn] success, files, fieldMap, warnings` | Validates overwrite; warns on dropped polygon holes and unsupported geometry types. |

IO verb families are unified: disk formats use `Read`/`Write` (Shapefile, GeoJSON, KML, GPX); text/binary fragments use `From*`/`To*` (WKT, WKB, GeoJSON geometry fragments). CRS parameters use one name per role: `crs`, `sourceCrs`, `targetCrs`. Geometry-only writers produce strings; putting them on disk requires external `File System` nodes. No node writes a single geometry to a file.

---

## 6. Cross-cutting behavior (current contract)

| Situation | Behavior |
| --- | --- |
| Invalid argument (null, blank, duplicate names, format constraints) | Exception (`ArgumentNullException`, `ArgumentException`, `InvalidOperationException`, `NotSupportedException`, `FileNotFoundException`, `InvalidCastException`, `FormatException`, `ArgumentOutOfRangeException`). |
| Empty geometric result of a query/operation | `null` output (`Intersection`/`Difference`/`Union`/`Buffer`/`Force2D`/`Extents`/parsers). |
| Spatial/attribute query with no matches | Empty list. |
| Topology failure | GeometryFixer retry ladder in overlays, `Relations` and `NtsLayer.QueryIntersects`; third failure propagates. |
| Data loss or alteration of user data | **Node warning on the canvas** (plus trace where it already existed): dropped holes, dropped Z, truncated values/renamed fields, unreadable `.prj`, unknown embedded EPSG, relabelled coordinates, skipped null/empty items, features or placemarks not written. |
| `Write*` success output | `bool`, always `true` (every failure throws instead). |
| Culture | Invariant internally; es-ES output culture tolerated by tests. |

## 7. Known frictions (post V1.2 backlog)

1. `Buffer` accepts only a distance (no cap/join/segments); no explicit vertex-list accessor yet.
2. Spatial queries are intersects-only; no spatial join or group/summarize (Spec 004).
3. The EPSG catalog is closed and not discoverable from a node.
4. `NtsPoint.Z` maps NaN→0 for planar points (by design; GeoJSON elevation itself is preserved since RF-5).
5. `NtsLayer.CreateEmpty` and `Reprojector.Transform*` keep non-`By*` names on purpose (template and action verbs).
6. Dynamo-side geometry conversions (`ByDynamoGeometry`, `ByDynamo`, `ToDynamo`) cannot be unit-tested yet (test project must not instantiate DesignScript types; Phase 2 deferred).
7. `WithColumnFromFunction` (Spec 002 RF-7.3) is omitted: Dynamo 2.6 ZeroTouch does not expose `Function`/`FunctionObject` parameters to external C# libraries.
