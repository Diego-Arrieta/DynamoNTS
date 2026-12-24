# Spec 002 — Flujo Layer-first y Nomenclatura (V1.1)

Traza a: M01–M11, M13, M15, M17 (mejoras de flujo) y F15 (campos a nivel de capa).
Depende de: spec 001 (implementada). Base para: specs 003, 004, 005 (sus nodos siguen las convenciones aquí definidas).
Idioma: español (documentación técnica y mensajes al usuario permanecen en inglés, según la constitución). Este documento describe solo el QUÉ y el POR QUÉ; el cómo pertenece al plan.

## 1. Contexto y Objetivo

La V1.0 entregó el puente genérico de geometría, extents numéricos y avisos visibles (spec 001), pero el flujo cotidiano sigue exigiendo al usuario tocar `NtsSchema`, `NtsRecord`, `NtsAttribute` y `NtsField` para tareas simples: añadir una columna, ordenar, filtrar con operadores, o pasar atributos a una hoja de cálculo. Además persisten las fricciones documentadas en `docs/NODES.md` §7: filtro solo por igualdad, sin interoperabilidad con tablas, parámetros de IO inconsistentes entre formatos, y salidas `Read`/`Write` sin reporte.

Objetivo de la V1.1: **el usuario generalista completa cualquier flujo de capa manipulando solo `NtsLayer`** (más el puente de geometría y CRS), con una nomenclatura 100 % coherente (`By…` construir, `With…` copia modificada, `To…` hacia Dynamo, verbos para análisis/filtros) y entradas/salidas interoperables con las primitivas nativas de Dynamo y con sus nodos de Excel/CSV sin tocar nodos avanzados.

Regla de diseño para TODA esta spec: **no duplicar lógica existente**. Cada nodo nuevo DEBE ser una fachada de capa sobre código ya probado (`NtsField.InferField`, `NtsRecord.WithValue`, `NtsSchema.AddField/RemoveField`, `NtsLayer.ByFeatures`, `NtsLayer.GetColumnValues`, `NtsLayer.ToDictionaries`, el conversor V1.0 y los helpers de comparación/aviso actuales). Donde un nodo existente ya hace el trabajo con otro nombre, se renombra; no se crea un segundo nodo.

## 2. Usuarios

**Usuario principal:** generalista de Dynamo (sin formación GIS), el mismo de la spec 001. Razona en filas y columnas de tabla, no en esquemas/records/attributes.

**Usuario secundario:** usuario GIS intermedio que edita tablas; obtiene operaciones de columna directas sin construir esquemas a mano.

## 3. Historias de Usuario

| ID | Historia | Traza |
| --- | --- | --- |
| US-10 | Quiero crear una capa directamente desde geometrías de Dynamo y diccionarios, sin montar features manualmente. | M01, M02 |
| US-11 | Quiero sacar de una capa las geometrías y los diccionarios en un solo nodo para dibujar/exportar. | M03 |
| US-12 | Quiero cualquier geometría Dynamo (o lista de ellas) convertida sin elegir fábricas por tipo. | M04 |
| US-13 | Quiero añadir, cambiar, renombrar o quitar columnas y ordenar la capa por una columna, todo sobre la capa. | M07, F15 |
| US-14 | Quiero filtrar por atributo con operadores (>, contiene, entre, …), no solo igualdad. | M08 |
| US-15 | Quiero llevar los atributos de una capa a una tabla conectable a los nodos nativos de Excel/CSV de Dynamo, y volver a capa con puntos desde columnas X/Y. | M09 |
| US-16 | Quiero que al leer sepa qué llegó (conteos, CRS, renombres de campos, avisos) y que al escribir el nodo devuelva el reporte con los archivos generados. | M10, M11 |
| US-17 | Quiero que todos los formatos usen los mismos parámetros (`assumeCrs`, `targetCrs`, `overwrite`, `encoding`) con el mismo significado. | M13 |
| US-18 | Quiero que el tooltip y el Watch de cualquier objeto digan algo útil. | M17 |

## 4. Requisitos Funcionales (EARS)

### RF-1 (M01) — Capa primero

- **RF-1.1** EL SISTEMA DEBERÁ permitir completar los flujos de esta spec (crear capa, convertir, filtrar, columnas, ordenar, tabla, IO) usando únicamente `NtsLayer`, el puente de geometría (RF-2) y `NtsCoordinateSystem`, sin instanciar `NtsSchema`, `NtsRecord`, `NtsAttribute` ni `NtsField`.
- **RF-1.2** EL SISTEMA DEBERÁ conservar los nodos avanzados (`NtsSchema`, `NtsRecord`, `NtsAttribute`, `NtsField`) con su comportamiento actual; su reubicación de categoría visual pertenece a la spec 005 (M14).

### RF-2 (M04, M06) — Puente genérico de geometría consolidado

Reutiliza íntegramente la lógica del puente V1.0 (`NtsGeometryConverter.ByGeometry` y `NtsGeometry.ToGeometry`, behavior RF-1/RF-2 de la spec 001). No se implementa conversión nueva; se consolida y renombra.

- **RF-2.1** EL SISTEMA DEBERÁ exponer la conversión Dynamo→topológica como factoría `NtsGeometry.ByDynamoGeometry(geometry, keepZ = false, curveTolerance = 0.01)` que acepte `object` y despache por tipo interno con las mismas reglas que el conversor V1.0 (punto, polígono, PolyCurve, curva; tipo no soportado o null → `null` + aviso que nombra el tipo recibido y lista los aceptados).
- **RF-2.2** EL SISTEMA DEBERÁ exponer `NtsGeometry.ByDynamoGeometries(geometries)` que aplique RF-2.1 a cada ítem de una lista y devuelva la lista en el mismo orden, conservando `null` en las posiciones no convertibles (sin compactar), con aviso por ítem descartado.
- **RF-2.3** EL SISTEMA DEBERÁ renombrar `NtsGeometry.ToGeometry()` a `NtsGeometry.ToDynamo()` conservando exactamente el comportamiento V1.0 (simple → un objeto; multi/mixto → lista plana; agujeros → exterior + aviso; vacío/null → null).
- **RF-2.4** EL SISTEMA DEBERÁ renombrar el parámetro `tolerance` a `curveTolerance` en todos los nodos que discretizan curvas (`ByDynamoGeometry`, `ByPolyCurve`, `ByPolyCurves`).
- **RF-2.5** CUANDO la consolidación se complete, EL SISTEMA DEBERÁ retirar `NtsGeometryConverter` como puerta pública (una sola puerta por concepto).

### RF-3 (M02) — NtsLayer.ByDynamo

- **RF-3.1** EL SISTEMA DEBERÁ exponer `NtsLayer.ByDynamo(geometries, dictionaries = null, name = "Layer", crs = null)`: recibe geometrías Dynamo (`object`, despachando por RF-2.1) y una lista opcional de diccionarios alineada por índice, y produce una capa con esquema inferido de los diccionarios (reutilizando `NtsField.InferField` y la construcción de `NtsLayer.ByFeatures`).
- **RF-3.2** SI `dictionaries` es null, ENTONCES EL SISTEMA DEBERÁ crear la columna `FID` incremental (comportamiento idéntico a `ByGeometries`).
- **RF-3.3** CUANDO las listas tengan longitudes distintas, EL SISTEMA DEBERÁ usar la más corta para los emparejamientos y avisar con el recuento de elementos sobrantes ignorados.
- **RF-3.4** SI una geometría de la lista no es convertible o es null, ENTONCES EL SISTEMA DEBERÁ descartar el par (geometría y sus atributos) y avisar con el conteo (mismo patrón que el aviso de `ByFeatures` en V1.0).
- **RF-3.5** EL SISTEMA NO DEBERÁ exigir que el usuario construya `NtsFeature`, `NtsRecord` ni `NtsSchema` para usar este nodo.

### RF-4 (M03) — NtsLayer.ToDynamo

- **RF-4.1** EL SISTEMA DEBERÁ exponer `NtsLayer.ToDynamo()` con dos salidas (`[MultiReturn]`): `geometries` (lista plana de geometrías Dynamo resultantes de aplicar `ToDynamo()` por feature, respetando RF-2.3) y `dictionaries` (reutilizando exactamente `ToDictionaries()`).
- **RF-4.2** SI la capa está vacía, ENTONCES EL SISTEMA DEBERÁ devolver dos listas vacías y mostrar un aviso.
- **RF-4.3** CUANDO la capa contenga geometrías multi-parte, EL SISTEMA DEBERÁ concatenar todas sus partes en la lista plana de `geometries` conservando el orden de las features; la lista puede tener más elementos que `dictionaries` (una fila por feature) y eso NO es error ni se advierte (documentado en el tooltip del nodo).

### RF-5 (M05, M06) — Renombrados de nomenclatura (cambio en seco, sin alias)

Convención canónica ampliada: `By…` construye desde entradas; `With…` devuelve copia modificada de sí mismo; `To…` convierte hacia Dynamo u otro tipo; verbos puros para análisis/acción (`Where`, `SortBy`, `Reproject`). Renombrados exigidos, sin conservar nombres antiguos (decisión de proyecto: no hay usuarios v0.x estables):

| Nombre actual | Nombre canónico | Notas |
| --- | --- | --- |
| `NtsLayer.SetSchema` | `NtsLayer.WithSchema` | Comportamiento idéntico. |
| `NtsLayer.SetCoordinateSystem` | `NtsLayer.WithCoordinateSystem` | Comportamiento idéntico; el mensaje de error de `Reproject` que lo menciona se actualiza. |
| `NtsFeature.BySchema` | `NtsFeature.ByGeometryAndSchema` | Avanza la convención "nombre completo del rol". |
| `NtsRecord.FromDictionary` | `NtsRecord.ByDictionary` | `From*` queda reservado a parseo de texto/binario (WKT/WKB), no a objetos. |
| `NtsLayer.FilterByAttribute` | `NtsLayer.Where` | Ampliado por RF-6; la igualdad sigue siendo el operador por defecto. |
| `NtsGeometryConverter.ByGeometry` | `NtsGeometry.ByDynamoGeometry` | RF-2. |
| `NtsGeometry.ToGeometry` | `NtsGeometry.ToDynamo` | RF-2.3. |

- **RF-5.1** DONDE un nodo se renombre, EL SISTEMA DEBERÁ conservar exactamente su comportamiento y sus valores por defecto: la normalización es de nombres y parámetros, no de funcionalidad.
- **RF-5.2** EL SISTEMA DEBERÁ actualizar en la misma entrega: XML de tooltips, `docs/NODES.md`, mensajes de excepción que citen nombres de nodo, y usos internos (IO, reproyección, pruebas).
- **RF-5.3** `NtsLayer.CreateEmpty` NO se renombra (excepción documentada en V1.0: plantilla, no fábrica de entradas). `FilterByGeometryType` conserva nombre y comportamiento (no es filtro por atributo).

### RF-6 (M08) — Filtro por atributo con operadores

- **RF-6.1** EL SISTEMA DEBERÁ exponer `NtsLayer.Where(fieldName, op = Equal, value = null) → NtsLayer` sobre una capa, con un enum visible en dropdown `op`: `Equal, NotEqual, GreaterThan, GreaterOrEqual, LessThan, LessOrEqual, In, Contains, StartsWith, IsNull, Between`.
- **RF-6.2** EL SISTEMA DEBERÁ reutilizar para `Equal/NotEqual` el comparador tipado vigente (tolerancia numérica, cultura invariante, cadenas case-insensitive); `GreaterThan… LessOrEqual` DEBEN comparar numéricamente o por fecha cuando ambos lados lo permitan, y por texto invariante en cualquier otro caso.
- **RF-6.3** CUANDO `op = In`, EL SISTEMA DEBERÁ exigir `value` lista y cumplir la condición si el valor de la celda es igual a cualquiera de sus elementos. CUANDO `op = Between`, EL SISTEMA DEBERÁ exigir una lista de exactamente 2 valores comparables [mín, máx] inclusivos. CUANDO `op = Contains/StartsWith`, EL SISTEMA DEBERÁ evaluar subcadena (case-insensitive) y `value` DEBE ser texto. `IsNull` NO usa `value`.
- **RF-6.4** SI `fieldName` no existe en el esquema, EL SISTEMA DEBERÁ lanzar excepción accionable que liste las columnas disponibles. SI la combinación tipo/operador no es comparable (p. ej. `GreaterThan` sobre texto mixto con null), EL SISTEMA DEBERÁ tratar el null como "no coincide" (nunca error) y documentarlo.
- **RF-6.5** EL SISTEMA DEBERÁ nombrar la capa resultado `{Name}_Where` y devolver lista vacía cuando nada coincide (convención de error V1.0 sin cambios).
- **RF-6.6** EL SISTEMA DEBERÁ retirar `FilterByAttribute` (RF-5): `Where(nombre, Equal, value)` reproduce exactamente su comportamiento, incluida la coerción del valor al tipo del campo.

### RF-7 (M07, F15) — Nodos por columna en la capa

Todos los nodos operan sobre la capa y reutilizan las primitivas de esquema/registro (`NtsSchema.AddField/RemoveField`, `NtsRecord.WithValueByName`, `InferField`); NO se exponen nodos duplicados a nivel record/feature para estos flujos, y NO se crea un nodo `CalculateField` separado: queda absorbido por `WithColumn`/`WithColumnFromFunction` (decisión anti-redundancia; se documenta en NODES.md).

- **RF-7.1** EL SISTEMA DEBERÁ exponer `NtsLayer.AddField(fieldName, type, length = 50) → NtsLayer` que añade la columna vacía (valores null) al esquema de todos los features, reutilizando el tipo `NtsFieldType`.
- **RF-7.2** EL SISTEMA DEBERÁ exponer `NtsLayer.WithColumn(fieldName, values) → NtsLayer` que crea o reemplaza la columna con una lista de valores alineada por índice; el tipo se re-infiere con `InferField` (reglas de promoción V1.0 intactas). Si `values` es más corta, las restantes celdas quedan null con aviso; si es más larga, sobrantes ignorados con aviso.
- **RF-7.3** EL SISTEMA DEBERÁ exponer `NtsLayer.WithColumnFromFunction(fieldName, function) → NtsLayer` que invoca una función de Dynamo por cada fila recibiendo el diccionario de atributos de la fila como entrada y asignando el resultado a la columna; una excepción o null devuelto por la función marca la celda como null con aviso conteniendo el conteo de fallos. **[NECESITA ACLARACIÓN en el plan]: soporte de parámetro `Function` en ZeroTouch en la versión del host Dynamo actual; si no existe, el RF se materializa solo con `WithColumn` y este RF se documenta como no soportado.**
- **RF-7.4** EL SISTEMA DEBERÁ exponer `NtsLayer.RenameColumn(oldName, newName) → NtsLayer` conservando posición, tipo y valores; lanza excepción si `oldName` no existe o si `newName` colisiona (case-insensitive) con otra columna.
- **RF-7.5** EL SISTEMA DEBERÁ exponer `NtsLayer.RemoveColumns(fieldNames) → NtsLayer` con lista de columnas; nombres desconocidos se ignoran con aviso (mismo criterio que `NtsSchema.RemoveField`). Quedar sin columnas es válido (la capa pasa a ser geometrías puras).
- **RF-7.6** EL SISTEMA DEBERÁ exponer `NtsLayer.SortBy(fieldName, ascending = true) → NtsLayer` con ordenamiento estable de features por la columna; valores null siempre al final; la comparación sigue las reglas de RF-6.2.

### RF-8 (M09) — ToTable / ByTable con estructuras nativas del host

Sin dependencias nuevas ni escritura a disco en este RF: la interoperabilidad con Excel/CSV se logra conectando la salida a los nodos nativos del host (`Data Export`, `File` CSV).

- **RF-8.1** EL SISTEMA DEBERÁ exponer `NtsLayer.ToTable()` con dos salidas (`[MultiReturn]`): `headers` (lista de nombres de columna, orden del esquema) y `rows` (lista de listas con los valores en el mismo orden), construidas a partir de `ToDictionaries()` vigente sin lógica nueva de conversión de valores.
- **RF-8.2** EL SISTEMA DEBERÁ exponer `NtsLayer.ByTable(headers, rows, name = "Table", crs = null, xColumn = "X", yColumn = "Y", zColumn = null) → NtsLayer` que construye la tabla con esquema inferido (`InferField`) y **un punto por fila** a partir de las columnas de coordenadas indicadas, reutilizando `NtsPoint.ByCoordinates`/`ByCoordinatesXYZ` según `zColumn`.
- **RF-8.3** SI las columnas `xColumn`/`yColumn` no existen en `headers`, EL SISTEMA DEBERÁ lanzar excepción accionable que liste las columnas disponibles. SI una fila tiene coordenada no numérica o null, EL SISTEMA DEBERÁ descartarla y avisar con el conteo.
- **RF-8.4** CUANDO `rows` y `headers` no coincidan en tamaño, EL SISTEMA DEBERÁ rellenar filas cortas con null y descartar sobrantes, en ambos casos con aviso.

### RF-9 (M10, M11) — Puertos múltiples y reporte en Read/Write

- **RF-9.1** TODO nodo `Read` de `Shapefile`, `GeoJSON`, `KML` y `GPX` DEBERÁ cambiar su salida a `[MultiReturn]` `layer, report` (cambio en seco, sin alias). `report` es un diccionario con claves fijas: `featureCount`, `skippedCount`, `crsSource` (valores actuales `prj/embedded/override/assumed/unreadable/none`), `fieldMap` (origen→canónico cuando el formato renombra o trunca) y `warnings` (lista de strings).
- **RF-9.2** TODO nodo `Write` DEBERÁ cambiar su salida bool a `[MultiReturn]` `success, files, fieldMap, warnings`: `success` conserva la semántica actual (fallo = excepción; `true` si escribió), `files` lista las rutas realmente creadas (incluidos `.dbf/.prj/.cpg` del Shapefile), `fieldMap` los renombres aplicados por límites de formato (truncados DBF y sufijos de colisión) y `warnings` el detalle textual de cada pérdida o alteración.
- **RF-9.3** EL SISTEMA DEBERÁ clasificar todo mensaje de la librería en tres niveles: **error** (excepción que rompe el nodo), **aviso** (dato perdido/alterado: canvas `LogWarningMessageEvents` + entrada en `warnings` del reporte), **información** (dato aplicado no destructivo, p. ej. campo renombrado al importar, reproyección automática a WGS84 en KML/GPX/GeoJSON: solo en el reporte, sin ruido en canvas). La clasificación actual de cada sitio de aviso V1.0 (lista en spec 001 RF-3.1) DEBE revisarse nodo por nodo y documentarse en NODES.md.
- **RF-9.4** DONDE un nodo de IO no tenga reporte (lecturas de texto `WKT`/`WKB` y fragmentos GeoJSON), EL SISTEMA NO DEBERÁ añadirlo: siguen devolviendo geometría o null+aviso.
- **RF-9.5** EL SISTEMA DEBERÁ seguir emitiendo los avisos de canvas V1.0 además del reporte (coexistencia ya decidida; el reporte no los reemplaza).

### RF-10 (M13) — Parámetros consistentes en todos los formatos

Convención única por rol para los nodos `Read`/`Write` de los cuatro formatos de capa:

| Parámetro | Rol | Default visible |
| --- | --- | --- |
| `path` | ruta del archivo (o texto, solo GeoJSON) | obligatorio |
| `assumeCrs` | CRS que se asigna al dato cuando el archivo NO trae CRS legible; si el archivo trae CRS nativo, se IGNORA con `información` en el reporte | null |
| `targetCrs` | CRS al que se reproyecta después de leer (comportamiento actual de `targetCrs`) | null |
| `overwrite` | si es false y el archivo (o conjunto de archivos sidecar) ya existe → excepción accionable; si es true → reemplaza | false |
| `encoding` | solo aplica al `.cpg` del Shapefile (enum `UTF8` por defecto, `ASCII`, `ISO88591`); los demás formatos son UTF-8 por norma de formato y el parámetro NO aparece en ellos | UTF8 |

- **RF-10.1** EL SISTEMA DEBERÁ aplicar estos nombres y defaults en los cuatro nodos `Read` y los cuatro `Write` existentes (Shapefile, GeoJSON, KML, GPX) sin introducir formatos nuevos. `crsOverride`/`crs` de lectura desaparecen en favor de `assumeCrs`+`targetCrs` con los significados de arriba.
- **RF-10.2** SI `overwrite = false` y el destino existe, ENTONCES EL SISTEMA DEBERÁ lanzar excepción que nombre el archivo existente e indique el parámetro a cambiar (no devuelve `success=false`).
- **RF-10.3** EL SISTEMA NO DEBERÁ modificar `WKT`/`WKB`/fragmentos GeoJSON (sin archivo ni CRS en juego).

### RF-11 (M15) — Orden de parámetros y defaults

- **RF-11.1** TODO nodo tocado por esta spec DEBERÁ seguir el orden: objeto principal (capa/geometría/valores) primero, luego identificadores (nombre, campo), luego opcionales con `[DefaultArgument]` al final. Los nodos existentes que ya cumplen (p. ej. `ByFeatures`) NO se reordenan.
- **RF-11.2** EL SISTEMA DEBERÁ exponer como default visible (`[DefaultArgument]`) todo parámetro opcional de nodo de capa o IO nuevo o renombrado, sin defaults solo-C# (fricción 5 de NODES §7 eliminada donde esta spec toca).

### RF-12 (M17) — ToString informativo

- **RF-12.1** `NtsLayer.ToString()` conserva el resumen actual (ya informativo en V1.1: nombre, conteo, tipo, dim, campos, CRS) y `NtsFeature`/`NtsRecord`/`NtsField`/`NtsSchema` conservan el suyo sin cambios.
- **RF-12.2** EL SISTEMA DEBERÁ añadir `ToString()` a los wrappers de geometría con un resumen de una línea: tipo OGC, dimensión (2D/3D) y la métrica dominante (área, longitud o coordenadas para punto). Capa y geometrías DEBEN mostrarse legibles en el tooltip del nodo y en el Watch.

## 5. Requisitos No Funcionales

| ID | Requisito |
| --- | --- |
| RNF-1 | Sin degradación de tiempos respecto de V1.0 con los mismos datos; `Where`/`SortBy` escalan igual que los filtros actuales (lineal en features). |
| RNF-2 | Cero dependencias NuGet nuevas (M09 resuelto con estructuras del host). |
| RNF-3 | Determinismo cultural: comparaciones de `Where`, orden de `SortBy` y valores de `ToTable` invariantes. |
| RNF-4 | Inmutabilidad: todo `With…`/`Where`/`SortBy`/`AddField` devuelve objetos nuevos; entradas nunca mutadas. |
| RNF-5 | Toda la lógica verificable sin host abierto (Data/IO puros); el puente Dynamo (RF-2/RF-3/RF-4) queda fuera de cobertura unitaria hasta la Phase 2, igual que V1.0. |

## 6. Casos Límite

- Lacing sobre lista mixta en `ByDynamo`: ítems nulos/no soportados producen par descartado + aviso; el grafo continúa.
- Diccionarios con claves en distinto orden o casing distinto por ítem: el esquema se resuelve case-insensitive (convención `ResolveKey` vigente); dos claves que colisionan al normalizar → excepción de entrada inválida.
- `Where(GreaterThan)` sobre columna con nulls: null nunca coincide (excepto `IsNull`).
- `Between` con [máx, mín] (orden invertido): excepción de entrada inválida que indica el orden esperado.
- `SortBy` sobre columna texto con culture-sensitive: orden invariante garantizado, independiente de `es-ES`.
- `ToTable` de capa con columna Date: valores salen como `DateTime` sin formatear (el destino Excel/CSV decide formato).
- `ByTable` con `zColumn` señalada pero valores null: la fila se crea 2D con aviso de conteo (no se descarta).
- `Write` con `overwrite=true` sobre Shapefile existente: reemplaza shp/dbf/prj/cpg completos.
- `Read` KML/GPX con `assumeCrs` no nulo: se asume WGS84 nativo (el formato lo impone); se registra `información` de que el parámetro fue ignorado.
- Capa con 0 features válidas tras `ByDynamo`: excepción de entrada (lista resultante vacía), igual que `ByFeatures` en V1.0.
- Capa sin CRS exportada a Shapefile con `overwrite=true`: comportamiento actual conservado (sin CRS en sidecar).

## 7. Fuera de Alcance (V1.1)

- Operaciones geométricas de análisis (validación, simplify, hulls, snap/offset/split, lote, prepared): spec 003.
- Operaciones capa-contra-capa (clip/overlay, spatial join, group/summarize, estadísticas, profile): spec 004.
- `NtsIO.Read/Write` universal por extensión, reorganización visual de categorías e iconos, vista previa gráfica: spec 005 (M12, M14, M16).
- Nodos propios de Excel/CSV en disco o con paquetes de terceros (decisión de usuario: estructuras nativas del host).
- Alias de compatibilidad de los renombrados (decisión: cambio en seco).
- Nuevos CRS o nuevos formatos.

## 8. Criterios de Finalización

1. Suite de pruebas pasa con 0 fallos y 0 advertencias; cobertura nueva mínima: `ByDynamo`/`ToDynamo` (lados Data), `Where` (todos los operadores × casos null), nodos de columna (RF-7), `ToTable`/`ByTable` (RF-8), reportes de `Read`/`Write` (RF-9) y parámetros uniformes (RF-10) sobre los formatos testeables sin host (Shapefile con sidecars en temp, GeoJSON, y los avisos/información clasificados).
2. `docs/NODES.md` refleja el catálogo post-V1.1: nombres canónicos, tabla de renombrados, tres niveles de mensaje, convención de parámetros de IO y salida multi-puerto.
3. XML de tooltips actualizado para cada nodo nuevo/renombrado, con cláusula "null si…" donde aplique (RF-9 de la spec 001 vigente).
4. Los flujos US-10…US-18 se verifican con un grafo E2E documentado (importar → filtrar con operador → añadir columna → tabla) usando solo nodos de capa.
5. Cada RF EARS tiene al menos un escenario de prueba que lo demuestra.

## 9. Dudas Abiertas

- **[NECESITA ACLARACIÓN]** RF-7.3 `WithColumnFromFunction`: soporte real de parámetros `Function`/`FunctionObject` en ZeroTouch de la versión del host Dynamo objetivo. Si no se soporta, se elimina el RF y se documenta `WithColumn` como único camino (la función se evalúa fuera y se pasa como lista).
- **[NECESITA ACLARACIÓN]** RF-9.2: los renombres de campo del Shapefile (truncado DBF) ¿deben exponerse también como columna extra `originales` en la capa leída, o solo en `report.fieldMap`? Propuesta de la spec: solo en el reporte (menos ruido).
- **[NECESITA ACLARACIÓN]** RF-6.2: `Contains/StartsWith` sobre columnas no textuales (enteros): ¿coerción a texto invariante o excepción? Propuesta: coerción a texto con `información` en el aviso de la capa filtrada. *(Este RF introduce el caso; hoy no existe.)*
- **[NECESITA ACLARACIÓN]** RF-12.2: métrica de geometría en `ToString` — ¿recalculo en cada llamada (simple, O(n)) o cache? Propuesta: recalculo simple; los wrappers ya cachean HasZ y las geometrías de Watch son pequeñas.
