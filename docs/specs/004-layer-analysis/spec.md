# Spec 004 — Análisis y Consultas de Capa (V1.3)

Traza a: F11–F14, F16, M18.
Depende de: spec 002 (nomenclatura, `Where`, columna/orden) y spec 003 (`UnaryUnion` para Merge/Dissolve, relaciones ampliadas para SpatialJoin, `IsValid`/`MakeValid` para Inspect).
Idioma: español (documentación técnica y mensajes en inglés). Solo QUÉ y POR QUÉ.

## 1. Contexto y Objetivo

`NtsLayer` ya tiene índice `STRtree` perezoso, `QueryIntersects` con escalera de reparación, `GetColumnValues` y `ToDictionaries`, pero le falta el análisis que un usuario espera de un motor GIS: consultar por cercanía/envolvente (solo intersección exacta hoy), cruzar dos capas (clip/join), agrupar/resumir y perfilar columnas.

Objetivo: **consultas y análisis capa-contra-capa y estadística de columnas, construidos sobre el índice y las primitivas existentes**, sin duplicar lógica:

- `QueryIntersects` es la base: las consultas nuevas reutilizan el mismo `STRtree` y la misma escalera `SafePredicate`.
- `Where`/nodos de columna de spec 002 son la base de GroupBy/Summarize (no se reimplementa comparación ni resolución de claves: se usa `ResolveKey` case-insensitive vigente).
- El reporte `SpatialSummary` (12 claves) es el antecedente de `Inspect/Profile`: se amplía el concepto, no se multiplica.

## 2. Usuarios

Generalista: "¿qué puntos caen dentro de esta zona?", "agrúpame por categoría y dame conteos", "une estas dos capas". Secundario GIS: equivalentes funcionales de Clip, Spatial Join, Summary Statistics y Field Inspector de ArcGIS/QGIS.

## 3. Historias de Usuario

| ID | Historia | Traza |
| --- | --- | --- |
| US-30 | Quiero recortar una capa por el área de otra y conservar los atributos de la que corta (o fusionar ambos). | F11 |
| US-31 | Quiero unir atributos de otra capa por relación espacial o por campo común (como un VLOOKUP espacial/tabular). | F12 |
| US-32 | Quiero el feature más cercano a un punto, los features a distancia ≤ d, y los que tocan una caja. | F13 |
| US-33 | Quiero agrupar por columna, resumir (conteo/suma/media/mín/máx) y fusionar capas. | F14 |
| US-34 | Quiero inspeccionar una capa de un vistazo: conteos, nulos, únicos, rangos y geometrías inválidas. | M18 |
| US-35 | Quiero estadísticas rápidas por columna sin montar nodos de lista. | F16 |

## 4. Requisitos Funcionales (EARS)

### RF-1 (F13) — Consultas espaciales ampliadas

Base de reutilización: el `STRtree` y `QueryIntersects` existentes (NtsLayers.cs). No se construye un segundo índice.

- **RF-1.1** EL SISTEMA DEBERÁ exponer `NtsLayer.QueryWithinDistance(geometry, distance) → List<NtsFeature>`: candidatos por envelope expandido con `distance` desde el mismo índice, verificación exacta con `DistanceTo ≤ distance` bajo la escalera `SafePredicate`.
- **RF-1.2** EL SISTEMA DEBERÁ exponer `NtsLayer.QueryByEnvelope(minX, minY, maxX, maxY) → List<NtsFeature>`: consulta pura de índice (intersección de envelopes, sin test exacto), misma salida features.
- **RF-1.3** EL SISTEMA DEBERÁ exponer `NtsLayer.NearestFeature(geometry) → NtsFeature?` con búsqueda iterativa de radio por el índice (expandir hasta encontrar; tope de intentos documentado; geometría de entrada vacía o capa vacía → null + aviso).
- **RF-1.4** Las tres consultas DEBEN respetar la convención de error vigente: sin coincidencias → lista vacía (null en el caso `NearestFeature` sin aviso si la capa tiene features, aviso si está vacía).
- **RF-1.5** `QueryIntersects` mantiene nombre y comportamiento (ya es un verbo de consulta correcto).

### RF-2 (F11) — Operaciones entre capas con atributos

- **RF-2.1** EL SISTEMA DEBERÁ exponer `NtsLayer.Clip(clipperLayer) → NtsLayer`: cada feature de esta capa se intersecta con la UNIÓN de los polígonos de la capa cortante (`UnaryUnion` de spec 003, una sola vez, cacheable por ejecución del nodo); features sin intersección se descartan contando en el aviso; los atributos resultantes son los de la capa cortada.
- **RF-2.2** EL SISTEMA DEBERÁ exponer `NtsLayer.Intersect(other) / .Difference(other) / .Union(other) → NtsLayer` a nivel capa con la misma regla de atributos: `Intersect` y `Difference` conservan los atributos del lado receptor; `Union` combina esquemas (unión de campos; campos ausentes a null; colisión de nombres: el valor del receptor gana con `información` en el aviso de conteo).
- **RF-2.3** TODAS las operaciones entre capas DEBEN reutilizar la escalera GeometryFixer por feature (misma resiliencia que los overlays de geometría), descartar features con geometría null con aviso de conteo y nombrar la capa resultado `{Name}_{Op}`.
- **RF-2.4** EL SISTEMA NO DEBERÁ exponer estas operaciones como geom-por-geom (eso ya existe en la spec 003): solo la variante capa-contra-capa es nueva.
- **RF-2.5** SI las capas tienen CRS definidos distintos, ENTONCES EL SISTEMA DEBERÁ lanzar excepción accionable que sugiera `Reproject` antes de operar. CRS ausente en una capa → operación con aviso `información` (asume el mismo sistema).

### RF-3 (F12) — Joins

- **RF-3.1** EL SISTEMA DEBERÁ exponer `NtsLayer.SpatialJoin(other, relation = Intersects, joinType = Left, keep = "All") → NtsLayer`: por cada feature de esta capa, busca coincidentes en `other` con el predicado de `Relations` elegido (reutilizado, no reimplementado); los atributos de la coincidencia se anteponen con prefijo `{Join}_` (colisión case-insensitive → sufijo + aviso). `joinType`: `Left` (conserva no coincidentes con campos null) o `Inner` (los descarta). `keep`: `All | First | Largest | Smallest` cuando hay varias coincidencias (First = orden de `other`; Largest/Smallest por área/longitud/0 según tipo).
- **RF-3.2** EL SISTEMA DEBERÁ exponer `NtsLayer.JoinTable(fieldName, table, remoteKeyField, joinType = Left) → NtsLayer` donde `table` es la salida de `ToTable` (headers+rows, spec 002) o lista de diccionarios: match por igualdad tipada (mismo comparador de `Where`), duplicados remotos → todas las filas coincidentes (semántica SQL) con aviso de multiplicación.
- **RF-3.3** EL SISTEMA NO DEBERÁ exigir CRS en `JoinTable` (operación puramente tabular).

### RF-4 (F14) — GroupBy, Summarize y Merge

- **RF-4.1** EL SISTEMA DEBERÁ exponer `NtsLayer.GroupBy(groupField, summarizeField = null, statistic = Count) → NtsLayer` (tabla agrupada sin geometría): una fila por valor único (null agrupa como valor propio; claves normalizadas case-insensitive vía `ResolveKey`); columnas resultado `{groupField}` y `{summarizeField}_{statistic}` (o `Count`). `statistic` enum: `Count, Sum, Mean, Min, Max` (solo numéricos salvo `Count`/`Min`/`Max` que aceptan fecha; tipo incompatible → excepción accionable con el tipo real de la columna).
- **RF-4.2** La capa resultado de `GroupBy` DEBE ser válida para `ByTable`/exportación posterior (esquema inferido con `InferField` sobre los valores resumen).
- **RF-4.3** EL SISTEMA DEBERÁ exponer `NtsLayer.Merge(otherLayers, geometryUnion = false) → NtsLayer`: concatena features con esquema combinado (caso de `AddFeatures` extendido a n capas; **no duplicar**: `Merge` envuelve `AddFeatures` iterado); con `geometryUnion = true` además fusiona las geometrías vía `UnaryUnion` (los atributos se pierden: solo válido como plantilla); **[decisión de anti-redundancia: `false` por defecto]**.
- **RF-4.4** EL SISTEMA NO DEBERÁ exponer un nodo `Summarize` independiente: `GroupBy` sin `groupField` (resumen total en una fila) cubre el caso con cero redundancia. `ProfileColumn` (RF-5) cubre las estadísticas de una sola columna.

### RF-5 (M18) — Inspect / Profile

- **RF-5.1** EL SISTEMA DEBERÁ exponer `NtsLayer.Inspect() → Dictionary<string, object>` que amplía el concepto de `SpatialSummary` (conservado intacto, sin renombrar en esta spec): añade por columna `{FieldCount, FieldNames, InvalidGeometryCount, EmptyGeometryCount, DuplicateGeometryCount, CrsSource, Is3D, GeometryType}` y un bloque `Columns` con una entrada por columna.
- **RF-5.2** `NtsLayer.ProfileColumn(fieldName) → Dictionary<string, object>` DEBE devolver por columna: `Type, Length (si String), NullCount, UniqueCount, Min, Max, Mean (si numérica), Histogram (top N = 10 valores únicos más frecuentes como pares valor→conteo)`.
- **RF-5.3** El conteo de geometrías inválidas DEBE usar `IsValid()` de spec 003 (sin reparación), y `DuplicateGeometryCount` por comparación WKB (reutilizando `WKB.ToHex` interno) — determinista e invariante.
- **RF-5.4** `Inspect`/`ProfileColumn` NUNCA fallan por datos sucios: capas vacías devuelven los mismos keys con conteos 0/null (convención "claves fijas" de `SpatialSummary` vigente).

### RF-6 (F16) — Estadísticas de columna — **[P3: puede recortarse si RF-5 cubre]**

- **RF-6.1** EL SISTEMA NO DEBERÁ crear nodos `Min/Max/Mean/Unique/Histogram` adicionales si `ProfileColumn` (RF-5.2) los cubre con el mismo coste de grafo (un nodo vs cinco). Propuesta de spec: **absorber F16 en `ProfileColumn`**; exponer nodos individuales solo si el feedback del usuario generalista lo pide. *(Traza F16 con decisión explícita anti-redundancia.)*

## 5. Requisitos No Funcionales

| ID | Requisito |
| --- | --- |
| RNF-1 | Las consultas de RF-1 usan el índice existente; ninguna operación de esta spec construye índices nuevos por llamada (la unión de la capa cortante en `Clip` y la preparación de `SpatialJoin` se calculan una sola vez por ejecución de nodo). |
| RNF-2 | Cero dependencias nuevas. |
| RNF-3 | Determinismo: orden de joins estable (orden de entrada), invariantes culturales en agrupamientos y resúmenes. |
| RNF-4 | Inmutabilidad: toda operación devuelve capas nuevas; `other` nunca se muta. |
| RNF-5 | Toda esta spec es lógica pura sobre `NtsLayer` → cobertura unitaria completa exigible (sin host). |

## 6. Casos Límite

- Capas con CRS equivalente pero distinto EPSG (`IsEquivalentTo` → true) → operación permitida sin aviso.
- `Clip` donde la unión cortante no toca nada → todos los features descartados; resultado = capa vacía + aviso de conteo (no excepción).
- `SpatialJoin` Left sin coincidencias → campos remotos null, fila conservada.
- `GroupBy` sobre columna de 0 valores únicos (una categoría) → 1 fila, no excepción.
- `Merge` de capas con `FID` ambas → colisión resuelta como en RF-2.2 con sufijo numérico + aviso.
- `ProfileColumn` sobre columna Date mixta con strings → tipo del esquema manda; no comparable → `Min/Max` null, resto válido.
- `NearestFeature` con múltiples empates → el primero en orden de features (determinista).
- Lacing sobre 2 capas de distinto tamaño: `Clip/Join` operan por capa, no por feature (recordar en tooltip que el lacing del host no se usa aquí).

## 7. Fuera de Alcance

- Overlay simétrico entre capas (`SymmetricDifference`): no solicitado (F11 solo lista Clip/Intersect/Union/Difference).
- Atributos calculados durante clip (partición de valores proporcionales a área): fuera.
- Estadísticas espaciales (autocorrelación, densidad KDE): fuera.
- Escritura de join/tablas a disco (spec 002 RF-8 cubre estructuras; IO universal en spec 005).
- Geoprocessing por lote multi-capa (dict de capas): fuera.

## 8. Criterios de Finalización

1. Pruebas: cada RF con capa vacía/sin CRS/CRS equivalentes/colisiones de nombre/nulos; joins verificados contra tabla esperada (lista de diccionarios).
2. Suite completa 0 fallos 0 warnings.
3. `docs/NODES.md` + XML: nuevos nodos en categoría `NtsLayer`, tabla de relaciones `GroupBy/JoinTable/Profile` con sus defaults visibles.
4. Flujo E2E documentado: Shapefile.Read → QueryWithinDistance → SpatialJoin → GroupBy → ToTable (todo capa-only, verificando US-15 de la spec 002 también con estos nodos).

## 9. Dudas Abiertas

- **[NECESITA ACLARACIÓN]** RF-4.3 `Merge(geometryUnion=true)`: ¿qué atributo sobrevive al colapsar dos features? (Propuesta: solo con `false` en V1.3; `true` queda recortado.)
- **[NECESITA ACLARACIÓN]** RF-4.4: ¿`Summarize` se retira absorbido por `GroupBy` con `groupField=null` o `ProfileColumn` basta? (Propuesta: retirar nodo independiente.)
- **[NECESITA ACLARACIÓN]** RF-3.1 `keep="Largest/Smallest"`: ¿necesario en V1.3 o se lanza con `First` únicamente? (Propuesta: recortar a `All|First`.)
- **[NECESITA ACLARACIÓN]** RF-5.1 `Inspect` ¿reemplaza a `SpatialSummary` o coexisten? (Propuesta: coexistir una versión y deprecación visual en spec 005.)
