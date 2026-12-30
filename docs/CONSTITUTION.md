# CONSTITUTION.md — DynamoGIS

Non-negotiable principles. Every spec, plan, and task must comply.

    Simplicity and minimal dependencies: .NET / C# as the foundation (ZeroTouch). Zero undeclared external dependencies; prioritize native runtime libraries and standard Autodesk/Dynamo APIs. Prevent assembly binding and DLL conflicts (DLL Hell).

    The spec rules: No node, method, or overload is exposed unless defined in the active spec. If input/output behavior, null handling, or list rank expectations are undefined, work stops and clarification is requested.

    Core separated from host and UI: The computational and geometric core must remain agnostic of Dynamo's UI and, whenever possible, decoupled from active host documents (Revit/Civil 3D). The ZeroTouch layer is merely a thin adapter. The entire core must be testable outside CAD/BIM host environments.

    Predictable Dynamo data flow: First-class support for lacing and list levels. Unhandled exceptions that break graph execution are prohibited; failures must fail gracefully via controlled nulls, informative node warnings (LogWarning), or clear error states.

    Tests as gates: Every task completes with all tests passing (xUnit/NUnit for isolated core logic, plus integration test harnesses where applicable). Moving forward with failing tests is strictly prohibited.

    Immutability and transaction safety: Geometry and data processing operations must not mutate inputs unexpectedly. Any operation modifying the host document must strictly adhere to the host application's transaction lifecycle and document state rules.

    Transparent and local deployment: Deterministic package manifest (pkg.json), predictable folder layout (bin, extra, dyf), and zero runtime network dependencies.

    Language: Code, API contracts, namespaces, classes, methods, and node parameter names in English (matching Dynamo/Autodesk conventions); technical specs, user-facing error messages, and documentation in English (or Spanish as specified by project scope)