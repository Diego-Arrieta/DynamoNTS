# Spec 001 — Workflows MVP (V1.0)

Primera funcionalidad desarrollada bajo Spec-Driven Development.
Estado de implementación: **implementada en su totalidad** (RF-1 a RF-9).
Idioma: español (documentación técnica y mensajes al usuario final permanecen en inglés, según la constitución).
Este documento describe solo el QUÉ y el POR QUÉ. El cómo (estructura interna, asignación de archivos, estrategia de pruebas) pertenece al plan.

## 1. Contexto y Objetivo

DynamoNTS expone hoy ~150 nodos funcionales (catálogo en `docs/NODES.md`) que cubren geometría topológica, modelo tabular GIS, relaciones espaciales, sistemas de referencia de coordenadas (CRS) y seis formatos vectoriales. El catálogo está completo y probado, pero la experiencia de uso revela fricciones: no existe una puerta de entrada/salida única para geometría Dynamo, los extents numéricos exigen varios nodos intermedios, y varias pérdidas de datos ocurren en silencio.

El objetivo de la V1.0 es que **dos flujos de trabajo de punta a punta** sean fluidos, previsibles y autoexplicativos para un usuario Dynamo sin formación GIS:

- **Flujo A — Interoperabilidad:** importar un archivo vectorial → reproyectar → filtrar → exportar a otro formato.
- **Flujo B — Análisis geométrico:** geometría Dynamo → operaciones topológicas (unión, búfer, intersección, relaciones) → resultado visible de nuevo en Dynamo.

Para lograrlo, la V1.0 incorpora tres mejoras priorizadas (conversor genérico bidireccional, extents numéricos, avisos visibles de pérdida de datos), corrige el defecto conocido de elevación 3D, y normaliza la nomenclatura pública aprovechando que no existen usuarios estables antes de 1.0.

## 2. Usuarios

**Usuario principal:** generalista de Dynamo (p. ej., arquitecto o ingeniero de estructuras) sin experiencia GIS previa. No conoce términos como DE-9IM, EPSG, WKT o "polyline"; razona en "punto, línea, área, forma". Sus decisiones deben tomarse con el mínimo de conocimiento técnico posible y cada nodo debe ser autoexplicativo desde su nombre, su descripción emergente y sus avisos.

**Usuario secundario (no priorizado):** usuario con conocimientos GIS que ya usa la librería; no debe perder capacidades ni ver más ruido del necesario.

## 3. Historias de Usuario

| ID | Historia | Por qué |
| --- | --- | --- |
| US-01 | Como usuario generalista, quiero importar un archivo vectorial y conocer de un vistazo qué llegó (cantidad de elementos, CRS, extents), para confiar en el resto del flujo sin saber GIS. | La incertidumbre sobre los datos importados bloquea al principiante. |
| US-02 | Quiero un único nodo que convierta cualquier geometría de Dynamo a geometría topológica, sin elegir el conversor específico ni conocer tipos internos. | Hoy debe conocer 4+ fábricas y preconvertir curvas manualmente. |
| US-03 | Quiero convertir cualquier resultado (incluidos unions multi-parte o mixtos) de vuelta a geometría Dynamo visible, sin explotar listas ni probar nodos. | Un resultado no visualizable interrumpe el flujo B. |
| US-04 | Quiero los límites de una capa como cuatro números (mínimos y máximos) en un solo nodo. | Hoy requiere cadenas de búsqueda en diccionarios. |
| US-05 | Quiero que el canvas me avise cada vez que la librería descarte o modifique mis datos (agujeros, elevaciones, nombres, elementos). | La pérdida silenciosa destruye la confianza y produce errores costosos aguas abajo. |
| US-06 | Quiero que un punto creado con elevación sea reconocido como 3D y que la elevación sobreviva la ida y vuelta por GeoJSON. | El comportamiento actual contradice la expectativa más básica sobre 3D. |
| US-07 | Quiero que lo mismo siempre se llame igual: un nombre por concepto de CRS, prefijos predecibles. | La búsqueda en el library browser no encuentra los nodos hoy. |
| US-08 | Quiero que ningún fallo rompa el grafo de forma incomprensible: o null con aviso, o warning, o error claro que indique qué hacer. | Es la regla de la constitución y la expectativa del usuario generalista. |

## 4. Requisitos Funcionales (criterios en notación EARS)

### RF-1 — Conversor genérico Dynamo → geometría topológica

- **RF-1.1** EL SISTEMA DEBERÁ exponer un único nodo de creación que acepte cualquier geometría Dynamo soportada (punto, línea/curva, área/polígono) y produzca la geometría topológica correspondiente, sin que el usuario seleccione el conversor específico por tipo.
- **RF-1.2** CUANDO la entrada sea una curva (recta, polinómica, arco, NURBS), EL SISTEMA DEBERÁ discretizarla con el mismo criterio de tolerancia que ya emplea la conversión de PolyCurve existente.
- **RF-1.3** SI la entrada es un tipo no soportado (sólido, malla, superficie de revolución, null) O no produce una geometría válida, ENTONCES EL SISTEMA DEBERÁ devolver null en la salida Y mostrar un aviso en el nodo que nombre el tipo recibido y liste los tipos aceptados.
- **RF-1.4** EL SISTEMA DEBERÁ aceptar exactamente una geometría por ejecución del nodo; las listas se resuelven mediante el lacing nativo del host.
- **RF-1.5** MIENTRAS el usuario no active la conservación de elevación (parámetro booleano con valor por defecto "no conservar"), EL SISTEMA DEBERÁ descartar Z al convertir; CUANDO el usuario lo active, EL SISTEMA DEBERÁ conservarla.

### RF-2 — Conversor genérico geometría topológica → Dynamo

- **RF-2.1** EL SISTEMA DEBERÁ exponer un único nodo de conversión que acepte cualquier geometría topológica, incluidas multi-parte y colecciones mixtas.
- **RF-2.2** CUANDO la geometría sea simple (un solo punto, línea o área), EL SISTEMA DEBERÁ devolver un único objeto de geometría Dynamo.
- **RF-2.3** CUANDO la geometría tenga múltiples partes o dimensiones heterogéneas, EL SISTEMA DEBERÁ devolver una lista plana de geometrías Dynamo, sin exigir un nodo de explosión previo.
- **RF-2.4** CUANDO un área con anillos interiores se convierta a geometría Dynamo, EL SISTEMA DEBERÁ devolver el contorno exterior Y mostrar un aviso indicando cuántos agujeros no pudieron representarse y qué alternativa existe para acceder a ellos.
- **RF-2.5** SI la geometría de entrada está vacía o es null, ENTONCES EL SISTEMA DEBERÁ devolver null.

### RF-3 — Visibilidad de toda pérdida o alteración de datos

- **RF-3.1** EL SISTEMA DEBERÁ mostrar un aviso en el nodo siempre que descarte, altere o ignore datos del usuario. Casos cubiertos: anillos interiores omitidos en conversiones y exportaciones; elevaciones Z descartadas al exportar a un formato 2D; nombres o valores truncados por límites de formato; archivo de CRS ilegible durante importación; elementos con geometría vacía descartados en fábricas y capas; ítems null saltados en listas de entrada; elementos no exportables ignorados en escrituras KML/GPX; sobrescritura de CRS solicitada sobre datos cuyo CRS de origen se desconoce (se rotula sin transformar).
- **RF-3.2** CADA aviso DEBERÁ indicar qué se perdió o alteró, cuánto (conteo cuando sea posible) y qué acción puede tomar el usuario.
- **RF-3.3** EL SISTEMA NO DEBERÁ perder ni alterar datos de usuario sin producir aviso visible en el canvas.

### RF-4 — Extents numéricos

- **RF-4.1** EL SISTEMA DEBERÁ exponer un nodo que devuelva los límites de una capa como exactamente cuatro salidas separadas: MinX, MinY, MaxX, MaxY.
- **RF-4.2** SI la capa no contiene geometrías válidas, ENTONCES EL SISTEMA DEBERÁ devolver null en las cuatro salidas Y mostrar un aviso.

### RF-5 — Integridad de la elevación (corrección del defecto 3D)

- **RF-5.1** CUANDO un punto se cree con coordenada Z explícita, EL SISTEMA DEBERÁ reconocerlo como tridimensional (indicador de 3D verdadero).
- **RF-5.2** EL SISTEMA DEBERÁ preservar la elevación en el ciclo de ida y vuelta de geometrías 3D a través de los formatos de texto e intercambiación binaria y en GeoJSON.
- **RF-5.3** CUANDO se importe contenido GeoJSON con posiciones tridimensionales, EL SISTEMA DEBERÁ producir geometrías con la elevación intacta, no nula ni cero.

### RF-6 — Nomenclatura canónica

- **RF-6.1** EL SISTEMA DEBERÁ usar un único nombre por concepto de CRS según su rol: `crs` (único), `sourceCrs` y `targetCrs` (pares origen-destino), reemplazando las variantes actuales.
- **RF-6.2** EL SISTEMA DEBERÁ seguir en todos los nodos, existentes y nuevos, las convenciones de prefijo: `By*` (creación a partir de entradas), `From*` (análisis/lectura de texto o datos), `To*` (conversión a otro tipo), `Read`/`Write` (operaciones con archivos). Las excepciones actuales (`Create*` como fábrica de features, nombres en mayúsculas con guion bajo para un CRS UTM, propiedades estáticas como fábrica) DEBERÁN eliminarse en V1.0.
- **RF-6.3** DONDE un nodo existente se renombre, EL SISTEMA DEBERÁ conservar exactamente su comportamiento: la normalización es de nombres y parámetros, no de funcionalidad.
- **RF-6.4** EL SISTEMA DEBERÁ exponer la nomenclatura canónica tanto en los nombres visibles como en las descripciones emergentes de los nodos.

### RF-7 — Convención de errores formalizada (sin cambio de comportamiento)

- **RF-7.1** EL SISTEMA DEBERÁ mantener y documentar la convención tripartita: resultado geométrico vacío → null; consulta sin coincidencias → lista vacía; entrada inválida o restricción de formato incumplida → excepción con mensaje accionable que indique la corrección.
- **RF-7.2** EL SISTEMA DEBERÁ conservar la salida booleana de éxito en los nodos de escritura (verdadera cuando la escritura ocurrió; el fallo se señala por excepción).
- **RF-7.3** EL SISTEMA DEBERÁ dejar constancia de esta convención en el catálogo de nodos y en las descripciones de los nodos que devuelven null.

### RF-8 — Autosuficiencia de los flujos E2E

- **RF-8.1** EL SISTEMA DEBERÁ permitir completar el Flujo A (importar → reproyectar → filtrar → extents → exportar) usando únicamente sus propios nodos y primitivas del host, sin paquetes de terceros.
- **RF-8.2** EL SISTEMA DEBERÁ permitir completar el Flujo B (geometría Dynamo → unión/búfer/intersección/relaciones → visualización en Dynamo) con el mismo criterio de autosuficiencia, gracias a los nodos RF-1/RF-2.
- **RF-8.3** CUANDO cualquiera de los dos flujos encuentre datos imperfectos (geometrías inválidas), EL SISTEMA DEBERÁ aplicar la auto-reparación topológica ya vigente en operaciones y relaciones, de modo que el grafo no falle por geometría sucia.

### RF-9 — Nodos autoexplicativos

- **RF-9.1** TODO nodo público de la librería (nuevo, renombrado o existente) DEBERÁ mostrar una descripción breve en inglés desde el browser de nodos.
- **RF-9.2** DONDE un nodo pueda devolver null, su descripción DEBERÁ indicar cuándo ocurre ("null si…"), para que el usuario generalista no lo descubra ejecutando.

## 5. Requisitos No Funcionales

| ID | Requisito |
| --- | --- |
| RNF-1 | Sin objetivo numérico de rendimiento: el V1.0 no deberá degradar tiempos respecto del estado actual para los mismos datos; las consultas espaciales por capa seguirán usando su índice interno. |
| RNF-2 | Cero dependencias de red en tiempo de ejecución: formatos, CRS y resoluciones se sirven localmente; despliegue determinista. |
| RNF-3 | Determinismo cultural: valores numéricos y fechas no dependen de la configuración regional del usuario. |
| RNF-4 | Inmutabilidad: ninguna operación muta las entradas del usuario; los resultados son siempre objetos nuevos. |
| RNF-5 | Compatibilidad: la V1.0 no fija versiones específicas del host; soporta la plataforma sobre la que se compila hoy. |
| RNF-6 | Comportamiento verificable fuera del entorno CAD/BIM: toda la lógica de los nuevos requisitos podrá comprobarse sin documento de host abierto. |
| RNF-7 | Mensajes de error y aviso al usuario en inglés, concisos y accionables (el spec permanece en español por decisión de proyecto). |

## 6. Casos Límite

- Entrada Dynamo no soportada (sólido, malla) en el conversor genérico → null + aviso, sin romper el grafo (RF-1.3).
- Lacing sobre lista mixta (geometrías soportadas y no soportadas): cada ítem produce su salida o null + aviso; el resto del grafo continúa.
- Curva que discretiza en menos de dos vértices distintos → excepción clara heredada de la conversión existente (entrada inválida, no pérdida de datos).
- Área sin agujeros: no debe emitir ningún aviso (evitar falsos positivos).
- Multi-parte de una sola pieza → lista de un elemento (coherencia de RF-2.3).
- Capa vacía → Extents numéricos devuelve null×4 + aviso (RF-4.2); las exportaciones siguen lanzando excepción por restricción de formato (RF-7.1).
- Capa sin CRS definido → extents numéricos funciona igual (unidades de la capa); la exportación a formatos que exigen WGS84 mantiene su excepción actual.
- Z con valor no numérico en geometría → se materializa como 0 al convertir a Dynamo (comportamiento actual, se documenta).
- CRS de origen desconocido con CRS de destino pedido en importación → se rotulan las coordenadas sin transformar y ahora AVISA (antes silencioso, RF-3.1).
- Geometrías inválidas (auto-intersectadas) en uniones/búferes/relaciones → auto-reparación vigente se mantiene (RF-8.3).
- Nombres de atributos que colisionan tras sanitizar para exportación → sufijo + aviso (RF-3.1).

## 7. Fuera de Alcance (V1.0)

Reproyección por lotes de listas fuera de una capa; Dissolve/unión de una lista; Simplify; ConvexHull; SymmetricDifference; IsValid/MakeValid explícitos; acceso a vértices; Buffer con estilos/segmentos; filtros por atributo con operadores (>, <, contiene, lista); consultas espaciales adicionales (within, distancia) y spatial join capa-capa; nodo que enumere los códigos EPSG soportados ni catálogo ampliado; formatos nuevos (GeoPackage, CSV, KMZ, TopoJSON); datos ráster; escritura dentro de documentos del host (Revit/Civil 3D); soporte de versiones del host sobre .NET moderno. Estos elementos son candidatos a specs posteriores (002+).

## 8. Criterios de Finalización

1. La suite de pruebas del proyecto pasa con 0 fallos y 0 advertencias, incluida cobertura nueva de: conversor genérico en ambas direcciones, Extents numéricos, avisos de pérdida de datos de RF-3, e integridad 3D de RF-5.
2. El catálogo de nodos (`docs/NODES.md`) refleja el estado post-V1.0: nombres canónicos, nuevos nodos, convención de errores y casos de aviso.
3. Todo nodo público tiene descripción emergente en inglés (RF-9).
4. La memoria del proyecto y el documento de arquitectura registran las decisiones de esta MVP.
5. Cada criterio EARS de RF-1…RF-9 cuenta con al menos un escenario de verificación que lo demuestra.

## 9. Dudas Abiertas

- **[NECESITA ACLARACIÓN]** Tabla exacta de renombrados nodo por nodo (RF-6) y si, durante la transición v0.x→1.0, se conservan alias de compatibilidad para los nombres antiguos o se cambian en seco.
- **[NECESITA ACLARACIÓN]** Los extents numéricos ¿aplican solo a capas o también a una geometría individual (su envolvente)?
- **[NECESITA ACLARACIÓN]** El aviso visible en canvas ¿reemplaza el canal de trazas internas actual o coexisten ambos?
- **[NECESITA ACLARACIÓN]** La corrección 3D (RF-5) rompe pruebas existentes que codificaban el contrato antiguo: ¿se adopta sin más el nuevo contrato ("escribir Z siempre que la geometría sea 3D")?
- **[NECESITA ACLARACIÓN]** ¿La consulta espacial por capa existente debe recibir la auto-reparación de geometrías inválidas para ser coherente con las relaciones (RF-8.3), o se mantiene su comportamiento estricto en V1.0?
- **[NECESITA ACLARACIÓN]** En el conversor genérico de curvas, ¿la tolerancia de discretización se expone como parámetro del nodo o queda fija en el valor por defecto actual?
