# Spec 006 — Dropdown de NtsGeometryType (V1.5)

Traza a: mejora UX post-matriz solicitada por el usuario (no pertenece al inventario M/F de las specs 002–005).
Depende de: ninguna spec pendiente a nivel de código. Nivel de presentación: la categoría del nodo se alinea con la reclasificación de la spec 005 (M14) si ya estuviera implementada; en caso contrario usa la categoría actual `DynamoGIS.Geometry`. Ejecutable en cualquier momento.
Idioma: español (documentación técnica y mensajes en inglés). Solo QUÉ y POR QUÉ; el cómo pertenece al plan.

## 1. Contexto y Objetivo

`NtsGeometryType` es el enum que identifica el tipo OGC de geometrías y capas (`None, Point, LineString, Polygon, MultiPoint, MultiLineString, MultiPolygon, Mixed`). Hoy Dynamo lo expone de dos formas: como dropdown en el puerto de nodos que lo reciben (p. ej. `NtsLayer.FilterByGeometryType`) y, además, como **ocho nodos sueltos** autogenerados en el browser bajo `NtsGeometryType`. La segunda forma es ruido: el usuario generalista ve ocho nodos más en la librería para elegir un valor, cuando la expectativa de un enum es una sola lista desplegable.

Objetivo: **un único nodo dropdown de Dynamo que produzca valores `NtsGeometryType`**, reemplazando los ocho nodos sueltos en el browser, sobre una base genérica reutilizable para futuros enums (`NtsFieldType`, el operador de `Where` de la spec 002), sin duplicar lógica.

Restricción de diseño (constitución, "core separado del host y la UI"): los nodos dropdown de Dynamo (`DSDropDownBase`, ensamblado `CoreNodeModels`) **no pueden convivir en el mismo DLL que los nodos ZeroTouch**; viven en un ensamblado UI delgado aparte que referencia la librería, nunca al revés. El core (DynamoGIS.dll) permanece agnóstico de la UI. Adicionalmente, los nodos UI solo se cargan **vía paquete** Dynamo (la función "Import Library" no los registra): esta spec define también el empaquetado mínimo exigido por la constitución (`pkg.json`, layout `bin/` + `extra/`), que el repo aún no materializa.

## 2. Usuarios

**Usuario principal:** generalista de Dynamo que quiere elegir un tipo de geometría (p. ej. para `FilterByGeometryType`) desde una lista desplegable en un solo nodo, sin descubrir ocho nodos redundantes.

**Usuario secundario:** desarrollador de la librería: la base genérica debe permitir añadir un dropdown para cualquier enum futuro con una sola clase concreta.

## 3. Historias de Usuario

| ID | Historia | Traza |
| --- | --- | --- |
| US-50 | Quiero un nodo "Geometry Type" con una lista desplegable de los tipos y que devuelva el valor elegido, listo para conectar a cualquier nodo que acepte un tipo de geometría. | RF-2, RF-3 |
| US-51 | Quiero que el browser no muestre ocho nodos sueltos por cada valor del enum. | RF-4 |
| US-52 | Quiero que la librería se pueda instalar como paquete que incluya tanto los nodos ZeroTouch como el dropdown. | RF-1 |

## 4. Requisitos Funcionales (EARS)

### RF-1 — Ensamblado UI separado y empaquetado

- **RF-1.1** EL SISTEMA DEBERÁ crear un ensamblado nuevo (`DynamoGIS.Dropdowns`, `net48`) que referencie la librería ZeroTouch existente y las referencias de Dynamo necesarias para `DSDropDownBase` (`DynamoVisualProgramming.Core` y transitivas), alineadas a la versión del host objetivo 2.6.1.8786. Ninguna referencia de Dynamo se distribuye en el paquete (`Private=false`).
- **RF-1.2** EL DEPENDENT NO DEBERÁ INVERTIR la dirección: DynamoGIS.dll (core/ZeroTouch) NO referencia al ensamblado UI; el dropdown llama al core, no al revés (constitución: ZeroTouch/core agnósticos de UI).
- **RF-1.3** EL SISTEMA DEBERÁ definirse como paquete Dynamo con `pkg.json` (nombre `DynamoGIS`, versión, motor `Dynamo Core 2.6` o equivalente), `bin/` con ambos DLLs y dependencias NuGet propias (NTS/ProjNET), y `extra/` con el `DynamoGIS_DynamoCustomization.xml` actualizado.
- **RF-1.4** SI el usuario intenta usar el dropdown cargando la librería por "Import Library", ENTONCES EL SISTEMA DOCUMENTARÁ en README/NODES.md que los nodos UI requieren instalación como paquete; no es error de código.

### RF-2 — Base genérica de dropdown de enum + nodo concreto

- **RF-2.1** EL SISTEMA DEBERÁ exponer en el ensamblado UI una única base `EnumerationDropDownBase : DSDropDownBase` que: poblate los ítems desde `Enum.GetNames` en **orden de declaración**; devuelva `SelectionState.Restore` en repoblado; incluya constructor sin argumentos (nuevo desde browser) y **constructor `[JsonConstructor]`** con `(inPorts, outPorts)` (requisito de serialización Dynamo 2.x); y emita en `BuildOutputAst` la llamada a la función parse de RF-3 con el nombre del ítem seleccionado.
- **RF-2.2** EL SISTEMA DEBERÁ materializar exactamente UNA clase concreta en esta entrega: `NtsGeometryTypeDropDown`, con `[NodeName("Geometry Type")]`, `[NodeDescription]` en inglés, `[NodeCategory]` (`DynamoGIS.Geometry`; o la categoría equivalente definida por spec 005 cuando esté implementada) y `[IsDesignScriptCompatible]`. Su salida es `NtsGeometryType`.
- **RF-2.3** EL SISTEMA NO DEBERÁ crear todavía dropdowns para `NtsFieldType` ni otros enums: la base queda lista para reutilización; un nuevo enum exige una nueva subclase de tres atributos (sin lógica), nunca una segunda base.
- **RF-2.4** La preselección del nodo recién creado DEBE ser `None` (índice 0 del orden de declaración), y la selección elegida por el usuario DEBE persistir al guardar y reabrir el grafo.

### RF-3 — Función de parse tipada, testeable sin host

- **RF-3.1** EL SISTEMA DEBERÁ exponer en el core (DynamoGIS.dll) una función estática oculta `[IsVisibleInDynamoLibrary(false)]` en una nueva clase estática (p. ej. `NtsGeometryTypeParser.Parse(string name) → NtsGeometryType`) basada en `Enum.Parse` con `ignoreCase = false`, usada por `BuildOutputAst` de RF-2.
- **RF-3.2** SI el nombre recibido no es un miembro del enum (p. ej. un grafo de una versión futura que renombre un miembro), ENTONCES LA FUNCIÓN DEBERÁ lanzar excepción con el patrón de entrada inválida vigente (convención RF-7 de spec 001) que liste los valores válidos.
- **RF-3.3** EL VALOR devuelto por el dropdown DEBE ser el enum tipado del ensamblado DynamoGIS (no un string), conectable directamente a `NtsLayer.FilterByGeometryType` y a cualquier parámetro `NtsGeometryType` futuro (incluido `op` de `Where` en spec 002 si se materializa antes; y la salida `GeometryType` conserva el mismo tipo, sin cambio).

### RF-4 — Ocultar los nodos enum sueltos del browser

- **RF-4.1** EL SISTEMA DEBERÁ retirar del browser de librerías los ocho nodos autogenerados de `NtsGeometryType`, aplicando `[IsVisibleInDynamoLibrary(false)]` al propio enum. **[VALIDAR en plan: si el atributo no surte efecto sobre tipos enum en el host 2.6, la alternativa es no ocultar (ver Dudas Abiertas); el dropdown custom se expone igualmente.]**
- **RF-4.2** EL DROPDOWN NATIVO en el puerto de parámetros `NtsGeometryType` (comportamiento core de Dynamo sobre puertos enum, p. ej. `FilterByGeometryType`) NO DEBE verse afectado por RF-4.1: sigue disponible como vía rápida.
- **RF-4.3** EL SISTEMA NO DEBERÁ cambiar nombres, firmas ni comportamiento de ningún nodo que consuma o produzca el enum (conservación del contrato, regla RF-6.3 de spec 001).

## 5. Requisitos No Funcionales

| ID | Requisito |
| --- | --- |
| RNF-1 | Cero duplicación: la lógica de poblar/serializar/emitir vive solo en `EnumerationDropDownBase`; el nodo concreto Aporta solo atributos y el tipo. |
| RNF-2 | Cero dependencias de red y cero DLLs de Dynamo distribuidos; despliegue determinista de paquete. |
| RNF-3 | El parse de RF-3 debe ser verificable con el proyecto de pruebas actual sin host Dynamo abierto (no se instancian tipos de Dynamo en tests; el ensamblado UI no entra a cobertura unitaria, igual que el puente DesignScript de Phase 2). |
| RNF-4 | Sin degradación: el ensamblado UI es delgado; el core no carga ninguna dependencia UI. |

## 6. Casos Límite

- Grafo guardado con los nodos enum sueltos (versión V1.0–V1.4) reabierto tras RF-4.1: los nodos autogenerados desaparecen del browser; los existentes en grafo se resuelven por tipo/miembro mientras el enum siga existiendo en el ensamblado (solo se oculta la vista de librería; comportamiento de carga a validar en plan con grafo de prueba).
- Grafo con el dropdown reabierto sin el paquete instalado → comportamiento estándar del host ("nodo no encontrado"), fuera de control de la librería.
- Selección con `None`: `FilterByGeometryType(None)` no coincide con ninguna geometría (los features nunca devuelven `None`), resultado = capa vacía con el nombre resultante `{Name}_None`; el nodo no es error (misma convención que hoy).
- Enum ampliado en versiones futuras: RF-2.1 refleja los nuevos valores sin tocar la subclase; RF-3.2 protege los grafos antiguos con excepción accionable si un nombre desaparece.
- Dos DLLs en `bin/`: resolución por versión de `DynamoGIS.dll` coherente (mismo paquete, mismas dependencias NTS/ProjNET).

## 7. Fuera de Alcance

- Dropdowns para otros enums (`NtsFieldType`, `NtsFilterOperator`): se añaden cuando cada spec los pida, reutilizando la base.
- Selector multi-valor o búsqueda de tipos por texto.
- Iconos del nodo (especulación con M14 de spec 005; no bloquea esta spec).
- Cambios a `FilterByGeometryType` o a la semántica del enum.
- Publicación en el PackageManager de Dynamo: esta spec solo define el paquete local reproducible.

## 8. Criterios de Finalización

1. Suite existente 0 fallos 0 warnings + pruebas unitarias nuevas de RF-3 (cada miembro, case-sensitivity, nombre inválido → excepción con lista).
2. Verificación manual documentada en el host 2.6.1: (a) nodo "Geometry Type" visible bajo su categoría y buscable; (b) los 8 nodos sueltos ya no aparecen si RF-4.1 se valida y aplica; (c) la selección persiste save/reload del grafo; (d) la salida conecta a `FilterByGeometryType` y filtra correctamente; (e) el grafo antiguo con nodos enum (o su versión con el puerto dropdown) sigue ejecutándose.
3. El paquete se construye y carga con `pkg.json` + `bin/` + `extra/` sin DLLs de Dynamo incluidos.
4. `docs/NODES.md` (sección Geometry), `docs/ARCHITECTURE.md` (layout de solución y límites de ensamblado) y README actualizados; `docs/MEMORY.md` al cierre.

## 9. Dudas Abiertas

- **[NECESITA ACLARACIÓN/VALIDACIÓN]** RF-4.1: confirmar que `[IsVisibleInDynamoLibrary(false)]` sobre el enum elimina sus ocho nodos autogenerados del browser en Dynamo 2.6.1 sin romper la carga de grafos que ya usan esos nodos ni el dropdown de puerto. Prueba de validación en el plan con un grafo mínimo.
- **[NECESITA ACLARACIÓN]** Versión exacta del paquete NuGet `DynamoVisualProgramming.Core` compatible con 2.6.1.8786 (mismo número de versión o build superior sin conflicto de binding) y qué ensamblados concretos proveen `DSDropDownBase` en esa versión (Core vs CoreNodeModels.dll).
- **[NECESITA ACLARACIÓN]** Nombre visible final del nodo: "Geometry Type" (propuesta) vs "NtsGeometryType" (coherencia con el tipo). Se decide junto con la taxonomía de spec 005 si ambas conviven en el plan.
- **[NECESITA ACLARACIÓN]** Ubicación de la función parse: ¿clase nueva `NtsGeometryTypeParser` en `DynamoGIS.Geometry` (propuesta, oculta del browser) o miembro estático oculto en el propio `NtsGeometry`? Un enum no puede portar métodos; la primera opción es la mínima.
