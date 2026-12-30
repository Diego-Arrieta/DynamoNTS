# Spec 005 — IO Universal, Organización Visual y Vista Previa (V1.4)

Traza a: M12, M14, M16.
Depende de: spec 002 (parámetros `assumeCrs/targetCrs/overwrite/encoding` y salidas `Read/Write` con reporte) y specs 003/004 (los nodos nuevos de esas specs se clasifican aquí). Última de la serie: la reorganización se hace una sola vez, al final.
Idioma: español (documentación técnica y mensajes en inglés). Solo QUÉ y POR QUÉ.

## 1. Contexto y Objetivo

Hoy el usuario debe saber qué clase de formato invocar (`Shapefile.Read`, `GeoJSON.Read`, `KML.Read`, `GPX.Read`) y las categorías del browser son cinco planos (`DynamoGIS.Geometry/Data/Analysis/Projections/IO`) que no reflejan el flujo layer-first (un usuario generalista no busca en "Data" lo que quiere es "Layer"). Además los objetos no se dibujan: ver una capa exige `ToDynamo`/`ToGeometry` explícito (V1.0 documentó el flujo, no la visualización directa).

Objetivo:

1. **M12 — una sola puerta de archivo**: `NtsIO.Read(path, …)` y `NtsIO.Write(layer, path, …)` despachan por extensión a los lectores/escritores existentes. Sin formato nuevo, sin lógica nueva de parsing: solo despacho.
2. **M14 — organización visual sin romper nada**: re-categorizar en el browser (`Layer`, `Attributes`, `Geometry`, `Analysis`, `IO`, `Projections`) mediante `[NodeCategory]` y el XML de personalización. **Los namespaces C# NO cambian** (cambiar namespaces no aporta al usuario Dynamo, rompe trazabilidad y violaría "cambios pequeños y enfocados"): es reorganización de presentación, no de código.
3. **M16 — vista previa**: `NtsLayer` y `NtsGeometry` se dibujan solos en el preview del Watch/canvas implementando `IGraphicItem` con teselación simple de líneas.

## 2. Usuarios

El mismo generalista: "arrastro un .shp/.json/.kml y funciona", "veo la capa sin conectar nodos de conversión".

## 3. Historias de Usuario

| ID | Historia | Traza |
| --- | --- | --- |
| US-40 | Quiero un único nodo Read/Write que detecte el formato por la extensión del archivo. | M12 |
| US-41 | Quiero encontrar los nodos en categorías que cuenten el flujo (Layer primero, Attributes para avanzados). | M14 |
| US-42 | Quiero ver la geometría/capa en el preview sin nodos extra. | M16 |

## 4. Requisitos Funcionales (EARS)

### RF-1 (M12) — NtsIO universal

- **RF-1.1** EL SISTEMA DEBERÁ exponer `NtsIO.Read(path, assumeCrs = null, targetCrs = null) → [MultiReturn] layer, report` que despache por extensión de archivo (case-insensitive): `.shp` → `Shapefile.Read`, `.json/.geojson` → `GeoJSON.Read`, `.kml` → `KML.Read`, `.gpx` → `GPX.Read`, delegando sin transformar parámetros ni reporte.
- **RF-1.2** EL SISTEMA DEBERÁ exponer `NtsIO.Write(layer, path, overwrite = false, encoding = UTF8) → [MultiReturn] success, files, fieldMap, warnings` con el mismo despacho; `encoding` se ignora (con `información` en el reporte) para formatos no-Shapefile.
- **RF-1.3** SI la extensión no es soportada o está ausente, ENTONCES EL SISTEMA DEBERÁ lanzar excepción accionable que liste las extensiones válidas.
- **RF-1.4** EL SISTEMA NO DEBERÁ aceptar texto inline en `NtsIO.Read` (GeoJSON admite ruta-o-JSON propio: ese comportamiento queda SOLO en `GeoJSON.Read`; la puerta universal es por archivo).
- **RF-1.5** Los nodos por formato (`Shapefile.Read`, etc.) SE CONSERVAN intactos (son la puerta específica y avanzada; no se retiran: M12 añade la puerta simple, no reemplaza la específica). **[Decisión anti-rompimiento: mantener ambas; el riesgo de duplicación es nulo porque `NtsIO` no contiene lógica.]**
- **RF-1.6** `WKT/WKB/fragmentos GeoJSON` (texto/binario de geometría única) NO entran en la puerta universal.

### RF-2 (M14) — Organización visual

- **RF-2.1** EL SISTEMA DEBERÁ reclasificar el catálogo visible en estas categorías del browser: `DynamoGIS.Layer` (todo `NtsLayer` y `NtsIO`), `DynamoGIS.Geometry` (wrappers y el puente Dynamo↔NTS), `DynamoGIS.Attributes` (`NtsSchema/NtsRecord/NtsAttribute/NtsField`: zona avanzada, RF-1 de spec 002), `DynamoGIS.Analysis` (`Relations`, `NtsPreparedGeometry`, operaciones de lote de spec 003), `DynamoGIS.IO` (formatos específicos), `DynamoGIS.Projections` (`Reprojector` y `NtsCoordinateSystem`, ver RF-2.3).
- **RF-2.2** LA RECLASIFICACIÓN DEBE hacerse vía `[NodeCategory]` en los tipos y actualización de `DynamoGIS_DynamoCustomization.xml`, SIN mover clases de namespace ni renombrar nodos.
- **RF-2.3** `NtsCoordinateSystem` se clasifica en `DynamoGIS.Projections` (es un tipo de CRS, su aparición en parámetros de otras categorías no exige estar en todas).
- **RF-2.4** El icono de categoría (asset "V" de la matriz original) es MEJORA OPCIONAL: se incluye solo si existe arte aprobado; su ausencia NO bloquea ningún RF. **[ACLARAR: origen de los iconos y formato (16×16/24×24 PNG/DLL de recursos).]**
- **RF-2.5** La categoría "Network" mencionada en la matriz de mejora NO se crea: no hay nodos de red hasta una spec futura (no se crean categorías vacías).
- **RF-2.6** EL SISTEMA DEBERÁ documentar la reclasificación en `docs/NODES.md` (encabezados de sección por categoría) y en el README; los flujos E2E guardados de usuarios pueden reubicarse visualmente sin romperse (Dynamo resuelve ZeroTouch por tipo/miembro, no por categoría).

### RF-3 (M16) — Vista previa gráfica

- **RF-3.1** EL SISTEMA DEBERÁ hacer que `NtsGeometry` implemente la interfaz `IGraphicItem` del host y se dibuje en el preview Watch/canvas como polilínea teselada a partir de sus coordenadas (líneas por segmento de anillo; puntos como marcador mínimo **[ACLARAR: símbolo de punto propuesto: cruceta de tamaño relativo al envelope]**).
- **RF-3.2** EL SISTEMA DEBERÁ aplicar RF-3.1 a `NtsLayer` dibujando todas sus geometrías (sin atributos, sin CRS: solo coordenadas; capas con CRS geográfico se dibujan "como están", la reproyección a vista NO es función de la librería).
- **RF-3.3** LA TESALACIÓN DEBE ser recta (sin curvas interpoladas): geometría = vértices NTS; ninguna dependencia nueva; coste O(vértices) por frame.
- **RF-3.4** SI el objeto es nulo/vacío, ENTONCES EL PREVIEW DEBE quedar vacío (sin excepción ni ruido).
- **RF-3.5** Los agujeros de polígono DEBEN dibujarse como anillos separados (ventaja sobre el `ToDynamo` V1.0 que los pierde: el preview no es canal de datos).

## 5. Requisitos No Funcionales

| ID | Requisito |
| --- | --- |
| RNF-1 | El preview no degrada el rendimiento del grafo (solo se materializa en visualizadores; sin costo en rutas de cálculo). |
| RNF-2 | `NtsIO` es fachada pura: cero lógica duplicada de formatos. |
| RNF-3 | La reclasificación no cambia firmas públicas (la trazabilidad de specs 002–004 se mantiene). |
| RNF-4 | Sin dependencias nuevas; `IGraphicItem` proviene de ensamblados Dynamo ya referenciados por ZeroTouch. **[ACLARAR en plan: confirmación de referencia/transitive del ensamblado de interfaces; si no está referenciado, es una "preguntar antes" de AGENTS.md por ser adición de referencia (no de paquete NuGet).]** |

## 6. Casos Límite

- `NtsIO.Read` de `.shp` sin `.prj` → mismo reporte/comportamiento que `Shapefile.Read` (incluye `crsSource: none`, información de `assumeCrs` ignorado si no aplica).
- Extensión `.JSON` mayúscula / doble extensión `file.geojson.bak` → se evalúa SOLO la última extensión (`.bak` → excepción con lista de válidas).
- Capa con 100k features en Watch → preview dibujado completo; la spec no fija techo de teselación (el viewport del host gestiona); decisión documentada.
- Geometrías mixtas en la capa → todas sus partes se dibujan.
- Usuarios con graphs antiguos: categorías nuevas no invalidan graphs existentes (riesgo: cero en carga, solo búsqueda visual).

## 7. Fuera de Alcance

- GeoPackage/TopoJSON/CSV como formatos propios (la matriz original no los lista en M12; quedarían para spec futura de formatos).
- Render de atributos (etiquetas, simbología por valor, graduated colors).
- Reproyección automática del preview.
- Mover código físico de carpetas/namespaces.

## 8. Criterios de Finalización

1. `NtsIO.Read/Write` probados contra los cuatro formatos (round-trip idéntico a los nodos específicos, verificado en las pruebas existentes + nuevos tests de despacho y de error por extensión inválida).
2. El catálogo completo visible aparece en las categorías de RF-2.1 en el browser real (verificación manual documentada; Dynamo host fuera de CI).
3. Preview verificado manualmente en Watch para: punto, línea, polígono con agujeros, multi-parte, capa mixta y capa vacía.
4. Suite de pruebas 0 fallos 0 warnings; NODES.md/README/XML/ARCHITECTURE.md actualizados.

## 9. Dudas Abiertas

- **[NECESITA ACLARACIÓN]** RF-2.4: origen/asset de los iconos (¿existe arte "V"?).
- **[NECESITA ACLARACIÓN]** RF-3.1: marcador de punto (¿cruceta, círculo teselado o el mínimo del host?).
- **[NECESITA ACLARACIÓN]** RF-1.5: tras un ciclo de uso, ¿los nodos de formato específico deberían ocultarse del browser (queda visible solo `NtsIO`)? Propuesta: mantenerlos visibles; son la puerta avanzada.
- **[NECESITA ACLARACIÓN]** RNF-4: confirmación de que `DynamoServices`/`DynamoVisualProgramming.Core` ya exponen `IGraphicItem` en los refs actuales (evitar añadir referencias sin aprobación).
