# Spec 003 — Operaciones Geométricas (V1.2)

Traza a: F01–F08.
Depende de: spec 002 (nomenclatura `By/With/To/verbos`, convención de nulls/avisos y orden de parámetros). Ejecutable en paralelo con 002 en lo que no toque nombres.
Idioma: español (documentación técnica y mensajes en inglés). Solo QUÉ y POR QUÉ.

## 1. Contexto y Objetivo

El catálogo V1.0 tiene overlays (`Intersection/Difference/Union/Buffer`), métricas y las nueve relaciones DE-9IM, pero el flujo "limpiar y analizar geometría" está incompleto: no hay validación explícita (`IsValid`/`MakeValid` solo existen como reparación interna silenciosa vía `GeometryFixer`), no hay simplify/hull/envolventes orientadas, y fricción 1 de NODES §7 lo confirma. NetTopologySuite 2.6 ya trae todas estas capacidades; la librería solo debe exponerlas con sus contratos actuales.

Objetivo: **todo análisis geométrico de geometría individual o lista de geometrías se completa con nodos de la librería**, aplicando la arquitectura existente en vez de duplicarla:

- Resultados geométricos pasan por `WrapGeometry` (flat de colecciones mixtas ya vigente).
- Operaciones que pueden fallar por topología usan la escalera de reparación `ExecuteOverlay`/`ExecuteBuffer`/`SafePredicate` ya existente (una sola implementación compartida; no se crean segundas variantes).
- Null = resultado vacío; excepción = entrada inválida; aviso = dato alterado (convención V1.0 intacta).

Anti-redundancia explícita: los wrappers individuales ya tienen `Area/Perimeter/Centroid/Length`; los generales DEBEN moverse/servirse desde `NtsGeometry` base solo si aportan valor (ver RF-3), y las relaciones nuevas se añaden a `Relations` existente (mismo patrón de firma `(a, b) → bool` + `SafePredicate`), no a una clase paralela.

## 2. Usuarios

Igual que spec 002: generalista que necesita "arreglar" geometrías importadas y derivar formas envolventes; secundario GIS que espera equivalentes de las herramientas de ArcGIS/QGIS (Simplify, Multipart to Singleparts inverso, Minimum Bounding Geometry).

## 3. Historias de Usuario

| ID | Historia | Traza |
| --- | --- | --- |
| US-20 | Quiero saber si una geometría es válida y por qué no, y arreglarla si se puede. | F01 |
| US-21 | Quiero simplificar líneas/áreas manteniendo forma, y densificar vértices. | F02 |
| US-22 | Quiero la envolvente mínima de una geometría: caja, círculo orientado u hull. | F03 |
| US-23 | Quiero invertir/normalizar una geometría y el punto/línea más cercanos entre dos. | F04 |
| US-24 | Quiero engrapar (snap), offsetear y partir (split) geometrías. | F05 |
| US-25 | Quiero las relaciones que faltan (equals, relate por patrón, dentro de distancia). | F06 |
| US-26 | Quiero unir/disolver/polygonizar/line-merge una LISTA de geometrías en un nodo. | F07 |
| US-27 | Quiero comparar muchas geometrías contra un mismo polígono rápido. | F08 |

## 4. Requisitos Funcionales (EARS)

### RF-1 (F01) — Validación

- **RF-1.1** EL SISTEMA DEBERÁ exponer en `NtsGeometry`: `IsValid() → bool` (directo al `Geometry.IsValid()` de NTS; sin reparación), `IsSimple() → bool`, y `ValidationMessage() → string?` (lista NTS `IsValidOp`; null cuando es válida).
- **RF-1.2** EL SISTEMA DEBERÁ exponer `MakeValid() → NtsGeometry?` usando `GeometryFixer` (la MISMA reparación que la escalera interna ya usa, ahora visible como nodo). Resultado ya válido → copia equivalente; no reparable → excepción con el mensaje de `ValidationMessage`. El plan debe confirmar que `IsValidOp` de NTS 2.6 expone el mensaje por tipo de error; si solo hay texto único, RF-1.1 usa ese.
- **RF-1.3** CUANDO la escalera de reparación interna de overlays/predicados repare una geometría, EL SISTEMA DEBERÁ seguir siendo silenciosa (no añade avisos nuevos); el aviso existe solo donde ya estaba (spec 001 RF-3). `MakeValid` explícito es el único camino que "confiesa" la reparación al usuario.

### RF-2 (F02) — Simplificación y densificación

- **RF-2.1** EL SISTEMA DEBERÁ exponer `NtsGeometry.Simplify(distanceTolerance) → NtsGeometry?` (Douglas–Peucker de NTS) y `SimplifyTopologyPreserving(distanceTolerance) → NtsGeometry?` (`TopologyPreservingSimplifier`), con tolerancias ≤ 0 rechazadas por excepción de entrada inválida.
- **RF-2.2** EL SISTEMA DEBERÁ exponer `NtsGeometry.Densify(maxSegmentLength) → NtsGeometry?` usando `NetTopologySuite.Densify.Densifier` (verificado en NTS 2.6): inserta vértices interpolados en segmentos más largos que la distancia dada.
- **RF-2.3** SI la simplificación colapsa la geometría a vacía, ENTONCES EL SISTEMA DEBERÁ devolver null con aviso que sugiera reducir la tolerancia.

### RF-3 (F03) — Envolventes

- **RF-3.1** EL SISTEMA DEBERÁ exponer en la base `NtsGeometry`: `ConvexHull() → NtsGeometry?`, `EnvelopeRect() → NtsGeometry?` (polígono rectangular del envelope; **no** se añade `Envelope` como propiedad para no chocar con el `EnvelopeInternal` interno ni con `Extents` de capa), `MinimumBoundingCircle() → NtsGeometry?` (círculo teselado como polígono; centro y radio derivables con `Centroid`/métricas existentes: sin salidas extra), y `MinimumRotatedRectangle() → NtsGeometry?` (OrientedEnvelope/MBR vía `MinimumDiameter` de NTS 2.6, verificado).
- **RF-3.2** EL SISTEMA NO DEBERÁ duplicar `Extents()` de capa: para una geometría individual, `EnvelopeRect()` cubre el caso.

### RF-4 (F04) — Transformaciones suaves y cercanías

- **RF-4.1** EL SISTEMA DEBERÁ exponer `Reverse() → NtsGeometry?` (inversión de coordenadas) y `Normalize() → NtsGeometry?` (anillo horario/orientación canónica), ambas copia modificada sin mutar la entrada.
- **RF-4.2** EL SISTEMA DEBERÁ exponer `ClosestPoint(other) → NtsPoint` y `ShortestLine(other) → NtsGeometry?` (uno o varios segmentos mínimos; lista vacía/null si no aplicable). Debe reutilizar `DistanceTo` vigente para validar consistencia (la longitud de `ShortestLine` = `DistanceTo`).

### RF-5 (F05) — Snap, Offset y Split

- **RF-5.1** EL SISTEMA DEBERÁ exponer `NtsGeometry.Snap(tolerance) → NtsGeometry?` (auto-engrapado de vértices propios vía `GeometrySnapper` de NTS) y `SnapTo(other, tolerance) → NtsGeometry?`.
- **RF-5.2** EL SISTEMA DEBERÁ exponer `OffsetCurve(distance) → NtsGeometry?` (`Buffer` actual NO es offset: `OffsetCurve` de NTS sobre líneas; distancia negativa = lado derecho; resultado vacío → null + aviso).
- **RF-5.3** EL SISTEMA DEBERÁ exponer `Split(cutter) → List<NtsGeometry>` que corta la geometría por otra (línea sobre área/línea); sin coincidencia → lista con la geometría original (no vacía); áreas cutter no válidas → excepción.

### RF-6 (F06) — Relaciones faltantes

- **RF-6.1** EL SISTEMA DEBERÁ añadir a `Relations` (clase existente, mismo patrón de firma y `SafePredicate`): `Equals(a, b)` (exactitud topológica OGC), `EqualsExact(a, b, tolerance = 0.0)`, `IsWithinDistance(a, b, distance)` y `Relate(a, b, pattern)` (patrón DE-9IM string validado; patrón inválido → excepción accionable). `Within/Covers/CoveredBy` ya existen en V1.0 y NO se duplican.
- **RF-6.2** Las semánticas de geometría vacía de los nuevos predicados DEBEN seguir la convención actual (`false`, excepto `Disjoint → true`) y quedar documentadas en tooltip.

### RF-7 (F07) — Operaciones de lote (lista de geometrías → geometría)

Las operaciones de lote se exponen como statics visibles del propio `NtsGeometry` (una sola clase de geometría; sin clase nueva ni categoría nueva):

- **RF-7.1** `UnaryUnion(geometries) → NtsGeometry?` (la unificación de una lista; hoy `Union` es solo binario).
- **RF-7.2** `LineMerge(geometries) → NtsGeometry?` y `NodeLines(geometries) → NtsGeometry?` (nodos añadidos en intersecciones).
- **RF-7.3** `Polygonize(geometries, includeHoles = true) → NtsGeometry?` con `Polygonizer` de NTS; líneas no poligonizables se descartan con aviso de conteo.
- **RF-7.4** `Dissolve(geometries) → NtsGeometry?`: alias semántico de UnaryUnion expuesto como `Dissolve` **[decisión anti-redundancia: NO exponer ambos; exponer solo `UnaryUnion` con tooltip "dissolve (GIS)" salvo aclaración]**.
- **RF-7.5** Las operaciones de lote que fallen por topología DEBEN reutilizar la escalera `ExecuteOverlay` adaptada (fix-then-retry); geometría null en la entrada se ignora con aviso de conteo (ya es convención en fábricas V1.0).

### RF-8 (F08) — PreparedGeometry para consultas repetidas

- **RF-8.1** EL SISTEMA DEBERÁ exponer `NtsPreparedGeometry.ByGeometry(geometry)` (envoltorio de `PreparedGeometryFactory`) con predicados `Intersects/Covers/Contains/…` de firma idéntica a `Relations` pero `(prepared, other) → bool`, usando `SafePredicate` con fallback a no-prepared si NTS lanza por tipo no soportado de preparación.
- **RF-8.2** EL SISTEMA DEBERÁ reutilizar los mismos nombres de predicado que `Relations` (misma semántica, misma convención null/empty); la única diferencia es el receptor.
- **RF-8.3** La clase DEBE vivir en `Analysis`; su categoría visual queda sujeta a la reubicación que defina la spec 005 (sin ella, el RF sigue siendo lógica NTS pura). *(Sin clases internas expuestas al usuario.)*

## 5. Requisitos No Funcionales

| ID | Requisito |
| --- | --- |
| RNF-1 | Costes: `Simplify`/`UnaryUnion`/`Polygonize` escalan lineal-cuadrático según NTS sin objetivo numérico propio; ninguna operación nueva introduce bucles adicionales sobre los de NTS. |
| RNF-2 | Cero dependencias nuevas: todo lo requerido existe en NetTopologySuite 2.6 (verificar en el plan cada API; lo que no exista en 2.6 se recorta del RF, no se implementa a mano). |
| RNF-3 | Inmutabilidad y cultura: sin mutación de entradas; determinismo sin configuración regional. |
| RNF-4 | Verificable sin host (toda esta spec es geometría pura → sí tiene cobertura unitaria completa, salvo RF-2 de spec 002). |

## 6. Casos Límite

- `MakeValid` sobre geometría ya válida → copia, sin aviso.
- `Simplify` con tolerancia mayor que la feature → null + aviso (no "resultado degenerado silencioso").
- `ConvexHull` de 2 puntos → línea (no área): `WrapGeometry` lo produce; documentar.
- `Split` con cutter fuera de la geometría → lista con el original.
- `Relate` con patrón malformed (longitud ≠ 9, chars inválidos) → excepción con el patrón esperado.
- Lote con lista vacía o todos null → excepción de entrada inválida (misma convención que `ByGeometries`).
- `PreparedGeometry` sobre una geometría no soportada por la preparación de NTS → fallback al predicado normal sin aviso; documentado en el tooltip.

## 7. Fuera de Alcance

- Operaciones capa-contra-capa con atributos (clip/overlay/erase): spec 004.
- `SymmetricDifference`: se añade solo si RF-1 de spec 004 lo necesita en capa; geometría pura no lo pide.
- Estilos de `Buffer` (cap/join/segmentos): fricción conocida postergada; **[ACLARAR si entra en esta spec: propuesta = NO, seguir con buffer simple]**.
- Triangulación, Voronoi, red (Network): fuera (la categoría Network de M14 queda vacía hasta una spec futura).
- Acceso a vértices como coordenadas planas (solo con `Explode`/`Holes` actuales más `Coordinates` **[si entra: RF extra en el plan, no aquí]**).

## 8. Criterios de Finalización

1. Suite de pruebas 0 fallos 0 warnings, con casos nuevos: cada RF con geometría válida/inválida/vacía/mixta, comparaciones por WKB (convención de tests vigente).
2. `docs/NODES.md` y XML actualizados (convención RF-9 de spec 001).
3. Cada operación documenta su comportamiento de reparación (cuándo usa GeometryFixer y cuándo es estricta).

## 9. Dudas Abiertas

- **[NECESITA ACLARACIÓN]** RF-5.1/5.2: ¿`Snap`/`OffsetCurve` requieren que la geometría sea válida de antemano o se les aplica la escalera? (Propuesta: escalera, coherencia con overlays.)
