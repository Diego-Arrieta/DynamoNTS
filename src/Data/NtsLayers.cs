using Autodesk.DesignScript.Runtime;
using DynamoGIS.Data;
using DynamoGIS.Geometry;
using DynamoGIS.Projections;
using DynamoServices;
using NetTopologySuite.Features;
using NetTopologySuite.Index.Strtree;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DynamoGIS.Data
{
    /// <summary>
    /// Represents an in-memory GIS vector layer containing a unified schema, spatial reference, indexation, and features.
    /// </summary>
    public class NtsLayer
    {
        [IsVisibleInDynamoLibrary(false)]
        internal FeatureCollection InternalCollection { get; }

        [IsVisibleInDynamoLibrary(false)]
        private readonly Lazy<STRtree<NtsFeature>> _spatialIndex;

        [IsVisibleInDynamoLibrary(false)]
        private readonly IReadOnlyList<NtsFeature> _features;

        [IsVisibleInDynamoLibrary(false)]
        private readonly Lazy<bool> _is3D;

        /// <summary>
        /// Acceso interno directo de solo lectura para métodos internos de DynamoGIS.
        /// </summary>
        [IsVisibleInDynamoLibrary(false)]
        internal IReadOnlyList<NtsFeature> InternalFeatures => _features;

        /// <summary>
        /// Gets the layer identifier name.
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// Gets or sets the origin source of the layer's Coordinate Reference System.
        /// Possible values include: "prj", "override", "unreadable", or "none".
        /// </summary>
        public string CrsSource { get; internal set; } = "none";

        /// <summary>
        /// Gets the formal attribute schema shared across all features in this layer.
        /// </summary>
        public NtsSchema Schema { get; }

        /// <summary>
        /// Gets the Coordinate Reference System (CRS) of the layer, or null if undefined.
        /// </summary>
        public NtsCoordinateSystem? CoordinateSystem { get; }

        /// <summary>
        /// Gets the formal OGC geometry type of the layer, or 'Mixed' if it contains heterogeneous geometries.
        /// </summary>
        public NtsGeometryType GeometryType { get; }

        /// <summary>
        /// Indicates whether every feature in the layer shares the same geometry type.
        /// </summary>
        public bool IsHomogeneous => GeometryType != NtsGeometryType.Mixed && GeometryType != NtsGeometryType.None;

        /// <summary>
        /// Indicates whether any feature in the layer carries elevation (Z) coordinates.
        /// </summary>
        public bool Is3D => _is3D.Value;

        /// <summary>
        /// Gets the coordinate dimension of the layer: 3 when elevation exists, otherwise 2.
        /// </summary>
        public int CoordinateDimension => Is3D ? 3 : 2;

        /// <summary>
        /// Gets a defensive copy of the spatial features contained in this layer.
        /// </summary>
        public List<NtsFeature> Features => new List<NtsFeature>(_features);

        /// <summary>
        /// Gets all topological geometries extracted from the features in this layer.
        /// </summary>
        public List<NtsGeometry> Geometries
        {
            get
            {
                return Features
                    .Where(f => f?.Geometry != null)
                    .Select(f => f.Geometry)
                    .ToList();
            }
        }

        /// <summary>
        /// Gets all alphanumeric attribute records extracted from the features in this layer.
        /// </summary>
        public List<NtsRecord> Records
        {
            get
            {
                return Features
                    .Where(f => f?.Record != null)
                    .Select(f => f.Record)
                    .ToList();
            }
        }

        /// <summary>
        /// Gets the total number of features in the layer.
        /// </summary>
        public int Count => Features.Count;

        [IsVisibleInDynamoLibrary(false)]
        internal NtsLayer(
            string name,
            NtsSchema schema,
            IEnumerable<NtsFeature> features,
            NtsCoordinateSystem? crs = null,
            string crsSource = "none")
        {
            Name = string.IsNullOrWhiteSpace(name) ? "Layer" : name;
            Schema = schema ?? NtsSchema.Empty();
            CoordinateSystem = crs;
            CrsSource = crsSource;

            _features = features?.Where(f => f != null).ToList() ?? new List<NtsFeature>();

            InternalCollection = new FeatureCollection();
            foreach (var feature in _features)
            {
                InternalCollection.Add(feature.InternalFeature);
            }

            GeometryType = DetectGeometryType(_features);

            _is3D = new Lazy<bool>(() => _features.Any(f => f?.Geometry != null && f.Geometry.HasZ));

            _spatialIndex = new Lazy<STRtree<NtsFeature>>(() => BuildSpatialIndex(_features));
        }

        #region Create Nodes

        /// <summary>
        /// Creates an NtsLayer from a collection of features. Attribute schema is inferred automatically unless an override is provided.
        /// </summary>
        /// <param name="features">Collection of NtsFeature entities.</param>
        /// <param name="name">Layer identifier name.</param>
        /// <param name="crs">Optional Coordinate Reference System (defaults to null / undefined).</param>
        /// <param name="schemaOverride">Optional formal schema to enforce and normalize feature attributes.</param>
        /// <returns name="layer">The constructed NtsLayer.</returns>
        public static NtsLayer ByFeatures(
            IList<NtsFeature> features,
            [DefaultArgument("\"Layer\"")] string name = "Layer",
            [DefaultArgument("null")] NtsCoordinateSystem? crs = null,
            [DefaultArgument("null")] NtsSchema? schemaOverride = null)
        {
            if (features == null || features.Count == 0)
                throw new ArgumentException("The feature collection cannot be null or empty.", nameof(features));

            NtsSchema schema = schemaOverride ?? ResolveSchemaFromFeatures(features);

            var normalizedFeatures = new List<NtsFeature>();
            int skipped = 0;
            foreach (var feat in features)
            {
                if (feat?.Geometry == null) { skipped++; continue; }

                var cleanTable = new AttributesTable();
                foreach (var field in schema.Fields)
                {
                    string canonicalKey = feat.ResolveKey(field.Name);
                    object? rawVal = feat.GetValue(canonicalKey);
                    cleanTable.Add(field.Name, NtsAttribute.CoerceValue(rawVal, field));
                }

                var normalizedRecord = new NtsRecord(cleanTable, schema);
                var normalizedFeature = new NtsFeature(
                    new Feature(feat.Geometry.InternalGeometry, cleanTable),
                    feat.Geometry,
                    normalizedRecord);

                normalizedFeatures.Add(normalizedFeature);
            }

            if (skipped > 0)
            {
                LogWarningMessageEvents.OnLogWarningMessage(
                    $"[DynamoGIS] {skipped} of {features.Count} feature(s) had no geometry and were skipped.");
            }

            return new NtsLayer(name, schema, normalizedFeatures, crs);
        }

        /// <summary>
        /// Creates an NtsLayer directly from pure geometries with a default incremental FID column.
        /// </summary>
        /// <param name="geometries">Collection of topological geometries.</param>
        /// <param name="name">Layer identifier name.</param>
        /// <param name="crs">Optional Coordinate Reference System (defaults to null / undefined).</param>
        /// <returns name="layer">The constructed NtsLayer.</returns>
        public static NtsLayer ByGeometries(
            IList<NtsGeometry> geometries,
            [DefaultArgument("\"Layer\"")] string name = "Layer",
            [DefaultArgument("null")] NtsCoordinateSystem? crs = null)
        {
            if (geometries == null || geometries.Count == 0)
                throw new ArgumentException("The geometry collection cannot be null or empty.", nameof(geometries));

            var fidField = NtsField.ByNameAndType("FID", NtsFieldType.Integer);
            var schema = NtsSchema.ByFields(new[] { fidField });
            var featureList = new List<NtsFeature>();

            for (int i = 0; i < geometries.Count; i++)
            {
                var geom = geometries[i];
                if (geom == null) continue;

                var feat = NtsFeature.ByGeometryAndSchema(geom, schema).WithValue(fidField, i + 1);
                featureList.Add(feat);
            }

            return new NtsLayer(name, schema, featureList, crs);
        }

        /// <summary>
        /// Creates an NtsLayer directly from Dynamo geometries and an optional aligned list of attribute dictionaries.
        /// Eliminates the need to construct NtsFeature, NtsRecord or NtsSchema manually.
        /// </summary>
        /// <param name="geometries">List of Dynamo geometries (Point, Curve, PolyCurve, Polygon).</param>
        /// <param name="dictionaries">Optional aligned list of attribute dictionaries. When null, creates a 1-based FID column.</param>
        /// <param name="name">Layer identifier name.</param>
        /// <param name="crs">Optional Coordinate Reference System.</param>
        /// <param name="keepZ">If true, preserves elevation (Z). Defaults to false (2D).</param>
        /// <param name="curveTolerance">Maximum allowable sagitta when tessellating curves. Defaults to 0.01.</param>
        /// <returns name="layer">The constructed NtsLayer.</returns>
        public static NtsLayer ByDynamo(
            IList<object?> geometries,
            [DefaultArgument("null")] IEnumerable<IDictionary<string, object?>>? dictionaries = null,
            [DefaultArgument("\"Layer\"")] string name = "Layer",
            [DefaultArgument("null")] NtsCoordinateSystem? crs = null,
            [DefaultArgument("false")] bool keepZ = false,
            [DefaultArgument("0.01")] double curveTolerance = 0.01)
        {
            if (geometries == null || geometries.Count == 0)
                throw new ArgumentException("The geometry collection cannot be null or empty.", nameof(geometries));

            if (dictionaries == null)
            {
                var validGeoms = new List<NtsGeometry>();
                int skipped = 0;

                foreach (var raw in geometries)
                {
                    var converted = NtsGeometry.TryConvertDynamoGeometry(raw, keepZ, curveTolerance);
                    if (converted == null) { skipped++; continue; }
                    validGeoms.Add(converted);
                }

                if (skipped > 0)
                {
                    LogWarningMessageEvents.OnLogWarningMessage(
                        $"[DynamoGIS] {skipped} of {geometries.Count} geometry item(s) were null or unsupported and were skipped.");
                }

                if (validGeoms.Count == 0)
                    throw new ArgumentException("No valid supported geometries were found in the input list.", nameof(geometries));

                return ByGeometries(validGeoms, name, crs);
            }

            var dictList = dictionaries.ToList();
            int pairCount = Math.Min(geometries.Count, dictList.Count);
            if (geometries.Count != dictList.Count)
            {
                int extras = Math.Abs(geometries.Count - dictList.Count);
                LogWarningMessageEvents.OnLogWarningMessage(
                    $"[DynamoGIS] geometries ({geometries.Count}) and dictionaries ({dictList.Count}) have different lengths. " +
                    $"{extras} extra item(s) were ignored.");
            }

            var features = new List<NtsFeature>();
            int skippedPairs = 0;

            for (int i = 0; i < pairCount; i++)
            {
                var converted = NtsGeometry.TryConvertDynamoGeometry(geometries[i], keepZ, curveTolerance);
                if (converted == null) { skippedPairs++; continue; }

                var props = dictList[i] ?? new Dictionary<string, object?>();
                features.Add(NtsFeature.ByDictionary(converted, props));
            }

            if (skippedPairs > 0)
            {
                LogWarningMessageEvents.OnLogWarningMessage(
                    $"[DynamoGIS] {skippedPairs} of {pairCount} feature pair(s) had null or unsupported geometry and were skipped.");
            }

            if (features.Count == 0)
                throw new ArgumentException("No valid feature pairs remained after converting Dynamo geometries.", nameof(geometries));

            return ByFeatures(features, name, crs);
        }

        /// <summary>
        /// Initializes an empty formal GIS layer with an assigned schema and optional Coordinate Reference System.
        /// </summary>
        /// <param name="name">Layer identifier name.</param>
        /// <param name="schema">The formal layer schema.</param>
        /// <param name="crs">Optional Coordinate Reference System (defaults to null / undefined).</param>
        /// <returns name="layer">An empty NtsLayer instance.</returns>
        public static NtsLayer CreateEmpty(
            string name,
            NtsSchema schema,
            [DefaultArgument("null")] NtsCoordinateSystem? crs = null)
        {
            if (schema == null) throw new ArgumentNullException(nameof(schema));
            return new NtsLayer(name, schema, Enumerable.Empty<NtsFeature>(), crs);
        }

        #endregion

        #region Spatial Indexation & Fast Queries

        /// <summary>
        /// Performs an ultra-fast bounding-box spatial query using an in-memory R-Tree index (STRtree),
        /// then evaluates exact topological intersection against candidate features.
        /// Invalid geometries are repaired with GeometryFixer instead of breaking the graph.
        /// </summary>
        /// <param name="searchGeometry">The query geometry.</param>
        /// <returns name="matchingFeatures">List of features intersecting the search geometry.</returns>
        public List<NtsFeature> QueryIntersects(NtsGeometry searchGeometry)
        {
            if (searchGeometry == null || searchGeometry.InternalGeometry.IsEmpty)
                return new List<NtsFeature>();

            var searchEnvelope = searchGeometry.InternalGeometry.EnvelopeInternal;
            var candidates = _spatialIndex.Value.Query(searchEnvelope);

            var matches = new List<NtsFeature>();
            foreach (var candidate in candidates)
            {
                bool intersects = NtsGeometry.SafePredicate(
                    candidate.Geometry.InternalGeometry,
                    searchGeometry.InternalGeometry,
                    (g1, g2) => g1.Intersects(g2));

                if (intersects)
                {
                    matches.Add(candidate);
                }
            }

            return matches;
        }

        #endregion

        #region Geometry Filtering & Conversions

        /// <summary>
        /// Extracts a new layer containing only features matching the requested geometry type.
        /// Useful for decomposing mixed layers into homogeneous layers before exporting.
        /// </summary>
        /// <param name="targetType">The geometry type to filter by.</param>
        /// <returns name="layer">A new NtsLayer with filtered features.</returns>
        public NtsLayer FilterByGeometryType(NtsGeometryType targetType)
        {
            var matched = Features
                .Where(f => f?.Geometry != null && f.Geometry.GeometryType == targetType)
                .Select(f => f.Clone()) // Clona cada feature resultante
                .ToList();

            return new NtsLayer($"{Name}_{targetType}", Schema, matched, CoordinateSystem);
        }

        /// <summary>
        /// Produces a copy of the layer where all feature geometries are forced to 2D (clearing Z coordinates).
        /// Features whose geometry cannot be flattened are dropped and reported with a warning.
        /// </summary>
        /// <returns name="layer">A new 2D NtsLayer instance.</returns>
        public NtsLayer Force2D()
        {
            var flatFeatures = new List<NtsFeature>();
            int dropped = 0;

            foreach (var feat in Features)
            {
                if (feat?.Geometry == null) { dropped++; continue; }

                var flatGeom = feat.Geometry.Force2D();
                if (flatGeom == null) { dropped++; continue; }

                // Se clona el record para no compartir la tabla con la capa 3D original
                var clonedRecord = feat.Record.Clone();
                var concreteFeature = new Feature(flatGeom.InternalGeometry, clonedRecord.InternalTable);
                flatFeatures.Add(new NtsFeature(concreteFeature, flatGeom, clonedRecord));
            }

            if (dropped > 0)
            {
                LogWarningMessageEvents.OnLogWarningMessage(
                    $"[DynamoGIS] {dropped} feature(s) of layer '{Name}' had no geometry and were dropped by the 2D conversion.");
            }

            return new NtsLayer($"{Name}_2D", Schema, flatFeatures, CoordinateSystem);
        }

        #endregion

        #region Schema Migration Nodes

        /// <summary>
        /// Restructures the layer table according to a new schema. Preserves matching columns, drops omitted ones, and sets new ones to null.
        /// </summary>
        /// <param name="newSchema">The target schema to enforce.</param>
        /// <returns name="layer">A new NtsLayer with migrated attributes.</returns>
        public NtsLayer WithSchema(NtsSchema newSchema)
        {
            if (newSchema == null) throw new ArgumentNullException(nameof(newSchema));

            var migratedFeatures = new List<NtsFeature>();
            foreach (var feat in Features)
            {
                var table = new AttributesTable();
                foreach (var field in newSchema.Fields)
                {
                    string canonicalKey = feat.ResolveKey(field.Name);
                    object? existingVal = feat.GetValue(canonicalKey);
                    table.Add(field.Name, NtsAttribute.CoerceValue(existingVal, field));
                }

                var record = new NtsRecord(table, newSchema);
                migratedFeatures.Add(new NtsFeature(
                    new Feature(feat.Geometry.InternalGeometry, table),
                    feat.Geometry,
                    record));
            }

            return new NtsLayer(Name, newSchema, migratedFeatures, CoordinateSystem, CrsSource);
        }

        /// <summary>
        /// Appends a new empty column (all null values) to the layer schema and features.
        /// </summary>
        /// <param name="fieldName">Name of the new column.</param>
        /// <param name="type">Column data type.</param>
        /// <param name="length">Maximum character length for string columns (default: 50, clamped to 1-254).</param>
        /// <returns name="layer">A new NtsLayer containing the added column.</returns>
        public NtsLayer AddField(
            string fieldName,
            NtsFieldType type,
            [DefaultArgument("50")] int length = 50)
        {
            var field = NtsField.ByNameAndType(fieldName, type, length);
            return WithSchema(Schema.AddField(field));
        }

        /// <summary>
        /// Creates or replaces a column with values aligned by feature index, inferring the column type automatically.
        /// Shorter value lists pad remaining rows with null (with warning); longer lists ignore extra values (with warning).
        /// </summary>
        /// <param name="fieldName">Name of the column to add or replace.</param>
        /// <param name="values">Values aligned by feature index.</param>
        /// <returns name="layer">A new NtsLayer with the updated column.</returns>
        public NtsLayer WithColumn(string fieldName, IList<object?> values)
        {
            if (string.IsNullOrWhiteSpace(fieldName))
                throw new ArgumentException("Field name cannot be null or empty.", nameof(fieldName));
            if (values == null)
                throw new ArgumentNullException(nameof(values));

            string trimmedName = fieldName.Trim();
            int count = _features.Count;

            var aligned = new List<object?>(count);
            for (int i = 0; i < count; i++)
            {
                aligned.Add(i < values.Count ? values[i] : null);
            }

            if (values.Count < count)
            {
                LogWarningMessageEvents.OnLogWarningMessage(
                    $"[DynamoGIS] Column '{trimmedName}' received {values.Count} value(s) for {count} feature(s). " +
                    $"{count - values.Count} remaining cell(s) were set to null.");
            }
            else if (values.Count > count)
            {
                LogWarningMessageEvents.OnLogWarningMessage(
                    $"[DynamoGIS] Column '{trimmedName}' received {values.Count} value(s) for {count} feature(s). " +
                    $"{values.Count - count} extra value(s) were ignored.");
            }

            var inferredField = NtsField.InferField(trimmedName, aligned);
            var existingFields = Schema.Fields;
            int existingIndex = existingFields.FindIndex(f =>
                string.Equals(f.Name, inferredField.Name, StringComparison.OrdinalIgnoreCase));

            string canonicalName = existingIndex >= 0 ? existingFields[existingIndex].Name : inferredField.Name;
            var finalField = NtsField.ByNameAndType(canonicalName, inferredField.Type, inferredField.Length);

            var updatedFields = new List<NtsField>(existingFields);
            if (existingIndex >= 0)
                updatedFields[existingIndex] = finalField;
            else
                updatedFields.Add(finalField);

            var newSchema = NtsSchema.ByFields(updatedFields);
            var updatedFeatures = new List<NtsFeature>(count);

            for (int i = 0; i < count; i++)
            {
                var feat = _features[i];
                var table = new AttributesTable();
                foreach (var field in newSchema.Fields)
                {
                    if (string.Equals(field.Name, canonicalName, StringComparison.OrdinalIgnoreCase))
                    {
                        table.Add(field.Name, NtsAttribute.CoerceValue(aligned[i], finalField));
                    }
                    else
                    {
                        string key = feat.ResolveKey(field.Name);
                        table.Add(field.Name, NtsAttribute.CoerceValue(feat.GetValue(key), field));
                    }
                }

                var record = new NtsRecord(table, newSchema);
                updatedFeatures.Add(new NtsFeature(
                    new Feature(feat.Geometry.InternalGeometry, table),
                    feat.Geometry,
                    record));
            }

            return new NtsLayer(Name, newSchema, updatedFeatures, CoordinateSystem, CrsSource);
        }

        /// <summary>
        /// Renames an existing column while preserving its position, data type, length, and values.
        /// </summary>
        /// <param name="oldName">Existing column name (case-insensitive).</param>
        /// <param name="newName">New column name.</param>
        /// <returns name="layer">A new NtsLayer with the renamed column.</returns>
        public NtsLayer RenameColumn(string oldName, string newName)
        {
            if (string.IsNullOrWhiteSpace(oldName))
                throw new ArgumentException("Old column name cannot be null or empty.", nameof(oldName));
            if (string.IsNullOrWhiteSpace(newName))
                throw new ArgumentException("New column name cannot be null or empty.", nameof(newName));

            string trimmedNew = newName.Trim();
            var fields = Schema.Fields;
            int oldIndex = fields.FindIndex(f => string.Equals(f.Name, oldName, StringComparison.OrdinalIgnoreCase));

            if (oldIndex < 0)
            {
                throw new ArgumentException(
                    $"Column '{oldName}' does not exist in layer '{Name}'. Available columns: {FormatAvailableColumns()}.",
                    nameof(oldName));
            }

            int collisionIndex = fields.FindIndex(f => string.Equals(f.Name, trimmedNew, StringComparison.OrdinalIgnoreCase));
            if (collisionIndex >= 0 && collisionIndex != oldIndex)
            {
                throw new ArgumentException(
                    $"Cannot rename column '{fields[oldIndex].Name}' to '{trimmedNew}' because a column with that name already exists.",
                    nameof(newName));
            }

            string oldCanonical = fields[oldIndex].Name;
            var updatedFields = new List<NtsField>(fields);
            updatedFields[oldIndex] = NtsField.ByNameAndType(trimmedNew, fields[oldIndex].Type, fields[oldIndex].Length);

            var newSchema = NtsSchema.ByFields(updatedFields);
            var updatedFeatures = new List<NtsFeature>(_features.Count);

            foreach (var feat in _features)
            {
                var table = new AttributesTable();
                foreach (var field in newSchema.Fields)
                {
                    string lookupName = string.Equals(field.Name, trimmedNew, StringComparison.Ordinal)
                        ? oldCanonical
                        : field.Name;
                    table.Add(field.Name, feat.GetValue(lookupName));
                }

                var record = new NtsRecord(table, newSchema);
                updatedFeatures.Add(new NtsFeature(
                    new Feature(feat.Geometry.InternalGeometry, table),
                    feat.Geometry,
                    record));
            }

            return new NtsLayer(Name, newSchema, updatedFeatures, CoordinateSystem, CrsSource);
        }

        /// <summary>
        /// Removes one or more columns from the layer schema and features.
        /// Unknown column names are ignored with a warning.
        /// </summary>
        /// <param name="fieldNames">List of column names to remove.</param>
        /// <returns name="layer">A new NtsLayer without the removed columns.</returns>
        public NtsLayer RemoveColumns(IList<string> fieldNames)
        {
            if (fieldNames == null) throw new ArgumentNullException(nameof(fieldNames));

            var newSchema = Schema;
            var unknown = new List<string>();

            foreach (var rawName in fieldNames)
            {
                if (string.IsNullOrWhiteSpace(rawName))
                {
                    unknown.Add(rawName ?? "<null>");
                    continue;
                }

                if (newSchema.FieldByName(rawName) == null)
                {
                    unknown.Add(rawName);
                    continue;
                }

                newSchema = newSchema.RemoveField(rawName);
            }

            if (unknown.Count > 0)
            {
                LogWarningMessageEvents.OnLogWarningMessage(
                    $"[DynamoGIS] {unknown.Count} column(s) were not found in layer '{Name}' and were ignored: {string.Join(", ", unknown)}.");
            }

            return WithSchema(newSchema);
        }

        /// <summary>
        /// Returns a new layer with features stably sorted by the specified column.
        /// Null values are always placed last, regardless of sort direction.
        /// </summary>
        /// <param name="fieldName">Column name to sort by.</param>
        /// <param name="ascending">True for ascending order; false for descending order.</param>
        /// <returns name="layer">A new NtsLayer with sorted features.</returns>
        public NtsLayer SortBy(
            string fieldName,
            [DefaultArgument("true")] bool ascending = true)
        {
            var field = RequireField(fieldName);

            var indexed = _features
                .Select((feat, idx) => (Feature: feat, Index: idx, Value: feat.GetValue(field.Name)))
                .ToList();

            indexed.Sort((a, b) =>
            {
                bool aNull = a.Value == null || a.Value is DBNull;
                bool bNull = b.Value == null || b.Value is DBNull;

                if (aNull && bNull) return a.Index.CompareTo(b.Index);
                if (aNull) return 1;
                if (bNull) return -1;

                int cmp = CompareValues(a.Value!, b.Value!);
                if (cmp == 0 && a.Value is string sa && b.Value is string sb)
                {
                    cmp = string.Compare(sa, sb, StringComparison.Ordinal);
                }

                if (cmp == 0) return a.Index.CompareTo(b.Index);
                return ascending ? cmp : -cmp;
            });

            var sorted = indexed.Select(x => x.Feature.Clone()).ToList();
            return new NtsLayer(Name, Schema, sorted, CoordinateSystem, CrsSource);
        }

        #endregion

        #region Coordinate System Nodes

        /// <summary>
        /// Assigns or updates the Coordinate Reference System metadata without altering geometric coordinates.
        /// </summary>
        /// <param name="crs">The Coordinate Reference System to assign.</param>
        /// <returns name="layer">A new NtsLayer reference with the assigned CRS.</returns>
        public NtsLayer WithCoordinateSystem(NtsCoordinateSystem crs)
        {
            if (crs == null) throw new ArgumentNullException(nameof(crs));

            var clonedFeatures = Features.Select(f => f.Clone()).ToList();
            return new NtsLayer(Name, Schema, clonedFeatures, crs);
        }

        /// <summary>
        /// Reprojects all geometries in the layer to a target Coordinate Reference System. Requires the layer to have a defined CRS.
        /// Pre-compiles the transformation once for the entire layer to optimize batch execution.
        /// </summary>
        /// <param name="targetCrs">The target Coordinate Reference System.</param>
        /// <returns name="reprojectedLayer">A new NtsLayer with reprojected geometries.</returns>
        public NtsLayer Reproject(NtsCoordinateSystem targetCrs)
        {
            if (CoordinateSystem == null)
            {
                throw new InvalidOperationException("Cannot reproject a layer with an undefined Coordinate Reference System. Assign a CRS first using WithCoordinateSystem.");
            }

            if (targetCrs == null) throw new ArgumentNullException(nameof(targetCrs));

            if (CoordinateSystem.IsEquivalentTo(targetCrs))
            {
                var clonedFeatures = Features.Select(f => f.Clone()).ToList();
                return new NtsLayer(Name, Schema, clonedFeatures, targetCrs, "reprojected");
            }

            // Instancia la transformación matemática y el filtro con buffer reutilizable una única vez para la capa
            var filter = Reprojector.CreateFilter(CoordinateSystem, targetCrs);
            int targetSrid = targetCrs.EPSG;

            var reprojectedFeatures = new List<NtsFeature>(Count);
            foreach (var feature in Features)
            {
                if (feature?.Geometry == null) continue;
                reprojectedFeatures.Add(Reprojector.TransformFeature(feature, filter, targetSrid));
            }

            return new NtsLayer(Name, Schema, reprojectedFeatures, targetCrs, "reprojected");
        }
        #endregion

        #region Action & Query Nodes

        /// <summary>
        /// Returns a new NtsLayer containing the existing features plus the provided collection.
        /// </summary>
        /// <param name="features">Features to append.</param>
        /// <returns name="layer">A new NtsLayer with appended features.</returns>
        public NtsLayer AddFeatures(IList<NtsFeature> features)
        {
            if (features == null || features.Count == 0) return this;

            var combined = new List<NtsFeature>(this.Features);
            combined.AddRange(features);

            return ByFeatures(combined, this.Name, this.CoordinateSystem, this.Schema);
        }

        /// <summary>
        /// Filters layer features by evaluating an operator against the specified attribute column.
        /// Uses invariant culture, typed comparisons, and 1e-9 numeric equality tolerance.
        /// </summary>
        /// <param name="fieldName">Column name to evaluate.</param>
        /// <param name="op">Comparison operator (defaults to Equal).</param>
        /// <param name="value">Target value (or 2-element [min, max] list for Between; list for In; unused for IsNull).</param>
        /// <returns name="layer">A new NtsLayer named '{Name}_Where' containing matching features (may be empty).</returns>
        public NtsLayer Where(
            string fieldName,
            [DefaultArgument("DynamoGIS.Data.NtsFilterOperator.Equal")] NtsFilterOperator op = NtsFilterOperator.Equal,
            [DefaultArgument("null")] object? value = null)
        {
            var field = RequireField(fieldName);
            var predicate = BuildFilterPredicate(field, op, value);

            var matched = _features
                .Where(f => predicate(f.GetValue(field.Name)))
                .Select(f => f.Clone())
                .ToList();

            return new NtsLayer($"{Name}_Where", Schema, matched, CoordinateSystem, CrsSource);
        }

        /// <summary>
        /// Computes the bounding envelope polygon covering all geometries in the layer.
        /// </summary>
        /// <returns name="envelope">An NtsGeometry representing the layer boundary extents, or null if the layer has no valid geometries.</returns>
        public NtsGeometry? Extents()
        {
            var validGeoms = Features
                .Where(f => f.Geometry?.InternalGeometry != null && !f.Geometry.InternalGeometry.IsEmpty)
                .Select(f => f.Geometry.InternalGeometry)
                .ToList();

            if (validGeoms.Count == 0) return null;

            var env = new NetTopologySuite.Geometries.Envelope();
            foreach (var geom in validGeoms)
            {
                env.ExpandToInclude(geom.EnvelopeInternal);
            }

            var factory = NetTopologySuite.Geometries.GeometryFactory.Default;
            var poly = factory.ToGeometry(env);

            return NtsGeometry.WrapGeometry(poly);
        }

        /// <summary>
        /// Computes the bounding extents of the layer as four separate numeric outputs.
        /// </summary>
        /// <returns name="MinX">Minimum X coordinate of the layer extents, or null if the layer has no valid geometries.</returns>
        /// <returns name="MinY">Minimum Y coordinate of the layer extents, or null if the layer has no valid geometries.</returns>
        /// <returns name="MaxX">Maximum X coordinate of the layer extents, or null if the layer has no valid geometries.</returns>
        /// <returns name="MaxY">Maximum Y coordinate of the layer extents, or null if the layer has no valid geometries.</returns>
        [MultiReturn("MinX", "MinY", "MaxX", "MaxY")]
        public double?[] ExtentsNumbers()
        {
            var env = Extents()?.InternalGeometry?.EnvelopeInternal;

            if (env == null || env.IsNull)
            {
                LogWarningMessageEvents.OnLogWarningMessage(
                    $"[DynamoGIS] Layer '{Name}' has no valid geometries, so its extents are undefined.");
                return new double?[] { null, null, null, null };
            }

            return new double?[] { env.MinX, env.MinY, env.MaxX, env.MaxY };
        }

        /// <summary>
        /// Provides a structured spatial summary dictionary of the layer, ideal for inspection in Dynamo.
        /// </summary>
        /// <returns name="summary">Dictionary of layer metadata attributes.</returns>
        public Dictionary<string, object> SpatialSummary()
        {
            var env = Extents()?.InternalGeometry?.EnvelopeInternal;

            return new Dictionary<string, object>
            {
                { "Name", Name },
                { "FeatureCount", Count },
                { "GeometryType", GeometryType.ToString() },
                { "IsHomogeneous", IsHomogeneous },
                { "Dimension", Is3D ? "3D (XYZ)" : "2D (XY)" },
                { "EPSG", CoordinateSystem?.EPSG ?? 0 },
                { "CRS", CoordinateSystem?.Name ?? "Undefined" },
                { "FieldCount", Schema.FieldCount },
                { "XMin", env?.MinX ?? 0.0 },
                { "YMin", env?.MinY ?? 0.0 },
                { "XMax", env?.MaxX ?? 0.0 },
                { "YMax", env?.MaxY ?? 0.0 }
            };
        }

        /// <summary>
        /// Extracts all values of a specified attribute column as a flat list directly from the layer.
        /// Eliminates the need for complex lacing or List.Map operations in Dynamo.
        /// </summary>
        /// <param name="fieldName">The target column/field name.</param>
        /// <returns name="values">Flat list of attribute values for that column.</returns>
        public List<object?> GetColumnValues(string fieldName)
        {
            if (string.IsNullOrWhiteSpace(fieldName))
                throw new ArgumentException("Field name cannot be null or empty.", nameof(fieldName));

            return Features
                .Select(f => f?.GetValue(fieldName))
                .ToList();
        }

        /// <summary>
        /// Converts all attribute records in the layer into a list of native Dynamo dictionaries.
        /// Ideal for seamless interoperability with Data-Shapes, CivilConnection, Excel, or CSV export nodes.
        /// </summary>
        /// <returns name="dictionaries">List of dictionaries representing each feature's attributes.</returns>
        public List<Dictionary<string, object?>> ToDictionaries()
        {
            return Features
                .Select(f => f?.Record?.ToDictionary() ?? new Dictionary<string, object?>())
                .ToList();
        }

        /// <summary>
        /// Exports the layer to native Dynamo geometries and aligned attribute dictionaries in a single node.
        /// Multi-part geometries are flattened into the geometries list in feature order, so geometries may contain
        /// more elements than dictionaries (one dictionary per feature).
        /// </summary>
        /// <returns name="geometries">Flat list of Dynamo geometries.</returns>
        /// <returns name="dictionaries">List of attribute dictionaries (one per feature).</returns>
        [MultiReturn("geometries", "dictionaries")]
        public Dictionary<string, object> ToDynamo()
        {
            if (_features.Count == 0)
            {
                LogWarningMessageEvents.OnLogWarningMessage(
                    $"[DynamoGIS] Layer '{Name}' is empty; ToDynamo returned empty lists.");
                return new Dictionary<string, object>
                {
                    { "geometries", new List<object>() },
                    { "dictionaries", new List<Dictionary<string, object?>>() }
                };
            }

            var flatGeoms = new List<object>();
            foreach (var feat in _features)
            {
                if (feat?.Geometry == null) continue;
                var converted = feat.Geometry.ToDynamo();
                if (converted is IList list)
                {
                    foreach (var item in list)
                    {
                        if (item != null) flatGeoms.Add(item);
                    }
                }
                else if (converted != null)
                {
                    flatGeoms.Add(converted);
                }
            }

            return new Dictionary<string, object>
            {
                { "geometries", flatGeoms },
                { "dictionaries", ToDictionaries() }
            };
        }

        /// <summary>
        /// Exports layer attributes as native table structures (headers and row lists) ready for Excel/CSV nodes.
        /// </summary>
        /// <returns name="headers">Ordered list of column names.</returns>
        /// <returns name="rows">List of rows aligned to headers (raw typed values, including DateTime).</returns>
        [MultiReturn("headers", "rows")]
        public Dictionary<string, object> ToTable()
        {
            var headers = Schema.FieldNames;
            var dicts = ToDictionaries();
            var rows = new List<List<object?>>(dicts.Count);

            foreach (var dict in dicts)
            {
                var row = new List<object?>(headers.Count);
                foreach (var header in headers)
                {
                    row.Add(dict.TryGetValue(header, out var val) ? val : null);
                }
                rows.Add(row);
            }

            return new Dictionary<string, object>
            {
                { "headers", headers },
                { "rows", rows }
            };
        }

        /// <summary>
        /// Builds a point layer from tabular headers and rows using the specified coordinate columns.
        /// </summary>
        /// <param name="headers">Ordered list of unique column names.</param>
        /// <param name="rows">Rows of values aligned to headers.</param>
        /// <param name="name">Layer identifier name.</param>
        /// <param name="crs">Optional Coordinate Reference System.</param>
        /// <param name="xColumn">Column name holding X coordinates.</param>
        /// <param name="yColumn">Column name holding Y coordinates.</param>
        /// <param name="zColumn">Optional column name holding Z elevation coordinates.</param>
        /// <returns name="layer">The constructed point NtsLayer.</returns>
        public static NtsLayer ByTable(
            IList<string> headers,
            IEnumerable<IEnumerable<object?>> rows,
            [DefaultArgument("\"Table\"")] string name = "Table",
            [DefaultArgument("null")] NtsCoordinateSystem? crs = null,
            [DefaultArgument("\"X\"")] string xColumn = "X",
            [DefaultArgument("\"Y\"")] string yColumn = "Y",
            [DefaultArgument("null")] string? zColumn = null)
        {
            if (headers == null || headers.Count == 0)
                throw new ArgumentException("Headers cannot be null or empty.", nameof(headers));
            if (rows == null)
                throw new ArgumentNullException(nameof(rows));

            var cleanHeaders = new List<string>(headers.Count);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var h in headers)
            {
                if (string.IsNullOrWhiteSpace(h))
                    throw new ArgumentException("Header names cannot be null or blank.", nameof(headers));
                string trimmed = h.Trim();
                if (!seen.Add(trimmed))
                    throw new ArgumentException($"Duplicate header name detected: '{trimmed}'.", nameof(headers));
                cleanHeaders.Add(trimmed);
            }

            string available = string.Join(", ", cleanHeaders);
            int xIdx = cleanHeaders.FindIndex(h => string.Equals(h, xColumn, StringComparison.OrdinalIgnoreCase));
            if (xIdx < 0)
                throw new ArgumentException($"X coordinate column '{xColumn}' not found. Available columns: {available}.", nameof(xColumn));

            int yIdx = cleanHeaders.FindIndex(h => string.Equals(h, yColumn, StringComparison.OrdinalIgnoreCase));
            if (yIdx < 0)
                throw new ArgumentException($"Y coordinate column '{yColumn}' not found. Available columns: {available}.", nameof(yColumn));

            int zIdx = -1;
            if (!string.IsNullOrWhiteSpace(zColumn))
            {
                zIdx = cleanHeaders.FindIndex(h => string.Equals(h, zColumn, StringComparison.OrdinalIgnoreCase));
                if (zIdx < 0)
                    throw new ArgumentException($"Z coordinate column '{zColumn}' not found. Available columns: {available}.", nameof(zColumn));
            }

            var features = new List<NtsFeature>();
            int shortRows = 0;
            int longRows = 0;
            int skippedRows = 0;
            int zFallbackRows = 0;

            foreach (var rawRow in rows)
            {
                if (rawRow == null) { skippedRows++; continue; }
                var cells = rawRow.ToList();

                if (cells.Count < cleanHeaders.Count)
                {
                    shortRows++;
                    while (cells.Count < cleanHeaders.Count) cells.Add(null);
                }
                else if (cells.Count > cleanHeaders.Count)
                {
                    longRows++;
                    cells = cells.GetRange(0, cleanHeaders.Count);
                }

                if (!TryParseFiniteDouble(cells[xIdx], out double x) ||
                    !TryParseFiniteDouble(cells[yIdx], out double y))
                {
                    skippedRows++;
                    continue;
                }

                NtsPoint point;
                if (zIdx >= 0)
                {
                    if (TryParseFiniteDouble(cells[zIdx], out double z))
                    {
                        point = NtsPoint.ByCoordinatesXYZ(x, y, z);
                    }
                    else
                    {
                        zFallbackRows++;
                        point = NtsPoint.ByCoordinates(x, y);
                    }
                }
                else
                {
                    point = NtsPoint.ByCoordinates(x, y);
                }

                var dict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < cleanHeaders.Count; i++)
                {
                    dict[cleanHeaders[i]] = cells[i] is DBNull ? null : cells[i];
                }

                features.Add(NtsFeature.ByDictionary(point, dict));
            }

            if (shortRows > 0)
            {
                LogWarningMessageEvents.OnLogWarningMessage(
                    $"[DynamoGIS] {shortRows} row(s) had fewer values than headers and were padded with null.");
            }
            if (longRows > 0)
            {
                LogWarningMessageEvents.OnLogWarningMessage(
                    $"[DynamoGIS] {longRows} row(s) had more values than headers and extra cells were ignored.");
            }
            if (skippedRows > 0)
            {
                LogWarningMessageEvents.OnLogWarningMessage(
                    $"[DynamoGIS] {skippedRows} row(s) had invalid or missing X/Y coordinates and were skipped.");
            }
            if (zFallbackRows > 0)
            {
                LogWarningMessageEvents.OnLogWarningMessage(
                    $"[DynamoGIS] {zFallbackRows} row(s) had null or non-numeric '{zColumn}' values and were created as 2D points.");
            }

            if (features.Count == 0)
                throw new ArgumentException("No valid point features could be constructed from the table rows.", nameof(rows));

            return ByFeatures(features, name, crs);
        }

        #endregion

        #region Helpers

        private static NtsGeometryType DetectGeometryType(IEnumerable<NtsFeature> features)
        {
            bool hasPoint = false, hasMultiPoint = false;
            bool hasLine = false, hasMultiLine = false;
            bool hasPoly = false, hasMultiPoly = false;

            foreach (var f in features)
            {
                if (f?.Geometry == null || f.Geometry.InternalGeometry.IsEmpty) continue;

                switch (f.Geometry.GeometryType)
                {
                    case NtsGeometryType.Point:
                        hasPoint = true;
                        break;
                    case NtsGeometryType.MultiPoint:
                        hasMultiPoint = true;
                        break;
                    case NtsGeometryType.LineString:
                        hasLine = true;
                        break;
                    case NtsGeometryType.MultiLineString:
                        hasMultiLine = true;
                        break;
                    case NtsGeometryType.Polygon:
                        hasPoly = true;
                        break;
                    case NtsGeometryType.MultiPolygon:
                        hasMultiPoly = true;
                        break;
                    default:
                        return NtsGeometryType.Mixed;
                }

                int dimensions = (hasPoint || hasMultiPoint ? 1 : 0)
                                 + (hasLine || hasMultiLine ? 1 : 0)
                                 + (hasPoly || hasMultiPoly ? 1 : 0);

                if (dimensions > 1)
                {
                    return NtsGeometryType.Mixed;
                }
            }

            if (hasPoly || hasMultiPoly)
                return hasMultiPoly ? NtsGeometryType.MultiPolygon : NtsGeometryType.Polygon;

            if (hasLine || hasMultiLine)
                return hasMultiLine ? NtsGeometryType.MultiLineString : NtsGeometryType.LineString;

            if (hasPoint || hasMultiPoint)
                return hasMultiPoint ? NtsGeometryType.MultiPoint : NtsGeometryType.Point;

            return NtsGeometryType.None;
        }

        private static STRtree<NtsFeature> BuildSpatialIndex(IEnumerable<NtsFeature> features)
        {
            var tree = new STRtree<NtsFeature>();

            foreach (var feat in features)
            {
                if (feat?.Geometry?.InternalGeometry != null && !feat.Geometry.InternalGeometry.IsEmpty)
                {
                    tree.Insert(feat.Geometry.InternalGeometry.EnvelopeInternal, feat);
                }
            }

            tree.Build();
            return tree;
        }

        private static NtsSchema ResolveSchemaFromFeatures(IList<NtsFeature> features)
        {
            if (features == null || features.Count == 0)
                return NtsSchema.Empty();

            var fieldNames = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var f in features)
            {
                if (f?.Record == null) continue;
                foreach (var field in f.Record.Fields)
                {
                    if (seen.Add(field.Name))
                    {
                        fieldNames.Add(field.Name);
                    }
                }
            }

            if (fieldNames.Count == 0)
                return NtsSchema.Empty();

            var inferredFields = new List<NtsField>();
            foreach (var name in fieldNames)
            {
                var colValues = features.Select(f => f?.GetValue(name));
                inferredFields.Add(NtsField.InferField(name, colValues));
            }

            return NtsSchema.ByFields(inferredFields);
        }

        #endregion

        #region Value Comparison Helpers

        private NtsField RequireField(string fieldName)
        {
            if (string.IsNullOrWhiteSpace(fieldName))
                throw new ArgumentException("Field name cannot be null or empty.", nameof(fieldName));

            var field = Schema.FieldByName(fieldName);
            if (field == null)
            {
                throw new ArgumentException(
                    $"Column '{fieldName}' does not exist in layer '{Name}'. Available columns: {FormatAvailableColumns()}.",
                    nameof(fieldName));
            }

            return field;
        }

        private string FormatAvailableColumns()
        {
            return Schema.FieldCount > 0 ? string.Join(", ", Schema.FieldNames) : "(none)";
        }

        private static object? CoerceFilterValue(object? rawValue, NtsField field)
        {
            if (rawValue == null || rawValue is DBNull) return null;
            try
            {
                return NtsAttribute.CoerceValue(rawValue, field);
            }
            catch
            {
                return rawValue;
            }
        }

        private static Func<object?, bool> BuildFilterPredicate(NtsField field, NtsFilterOperator op, object? value)
        {
            switch (op)
            {
                case NtsFilterOperator.Equal:
                {
                    var target = CoerceFilterValue(value, field);
                    return cell => AreValuesEqual(cell, target);
                }
                case NtsFilterOperator.NotEqual:
                {
                    var target = CoerceFilterValue(value, field);
                    return cell => !AreValuesEqual(cell, target);
                }
                case NtsFilterOperator.GreaterThan:
                {
                    var target = CoerceFilterValue(value, field);
                    return cell => cell != null && target != null && CompareValues(cell, target) > 0;
                }
                case NtsFilterOperator.GreaterOrEqual:
                {
                    var target = CoerceFilterValue(value, field);
                    return cell => cell != null && target != null && CompareValues(cell, target) >= 0;
                }
                case NtsFilterOperator.LessThan:
                {
                    var target = CoerceFilterValue(value, field);
                    return cell => cell != null && target != null && CompareValues(cell, target) < 0;
                }
                case NtsFilterOperator.LessOrEqual:
                {
                    var target = CoerceFilterValue(value, field);
                    return cell => cell != null && target != null && CompareValues(cell, target) <= 0;
                }
                case NtsFilterOperator.In:
                {
                    if (value is string || value is not IEnumerable enumerable)
                        throw new ArgumentException("Operator 'In' requires a list of values.", nameof(value));

                    var targets = new List<object?>();
                    foreach (var item in enumerable)
                    {
                        targets.Add(CoerceFilterValue(item, field));
                    }

                    return cell => targets.Any(t => AreValuesEqual(cell, t));
                }
                case NtsFilterOperator.Between:
                {
                    if (value is string || value is not IEnumerable enumerable)
                        throw new ArgumentException("Operator 'Between' requires a 2-element list [min, max].", nameof(value));

                    var bounds = new List<object?>();
                    foreach (var item in enumerable) bounds.Add(item);

                    if (bounds.Count != 2 || bounds[0] == null || bounds[1] == null)
                        throw new ArgumentException("Operator 'Between' requires a list of exactly 2 non-null values [min, max].", nameof(value));

                    var min = CoerceFilterValue(bounds[0], field)!;
                    var max = CoerceFilterValue(bounds[1], field)!;
                    if (CompareValues(min, max) > 0)
                        throw new ArgumentException("Operator 'Between' expects [min, max] in ascending order.", nameof(value));

                    return cell => cell != null && !(cell is DBNull)
                        && CompareValues(cell, min) >= 0
                        && CompareValues(cell, max) <= 0;
                }
                case NtsFilterOperator.Contains:
                {
                    if (value is not string pattern)
                        throw new ArgumentException("Operator 'Contains' requires a text pattern.", nameof(value));

                    return cell =>
                    {
                        if (cell == null || cell is DBNull) return false;
                        string text = Convert.ToString(cell, CultureInfo.InvariantCulture) ?? string.Empty;
                        return text.IndexOf(pattern, StringComparison.OrdinalIgnoreCase) >= 0;
                    };
                }
                case NtsFilterOperator.StartsWith:
                {
                    if (value is not string prefix)
                        throw new ArgumentException("Operator 'StartsWith' requires a text prefix.", nameof(value));

                    return cell =>
                    {
                        if (cell == null || cell is DBNull) return false;
                        string text = Convert.ToString(cell, CultureInfo.InvariantCulture) ?? string.Empty;
                        return text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
                    };
                }
                case NtsFilterOperator.IsNull:
                    return cell => cell == null || cell is DBNull;
                default:
                    throw new ArgumentOutOfRangeException(nameof(op), op, "Unsupported filter operator.");
            }
        }

        private static bool TryParseFiniteDouble(object? value, out double result)
        {
            result = double.NaN;
            if (value == null || value is DBNull || value is bool) return false;

            if (IsNumeric(value))
            {
                try
                {
                    result = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                    return !double.IsNaN(result) && !double.IsInfinity(result);
                }
                catch
                {
                    return false;
                }
            }

            if (value is string s &&
                double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) &&
                !double.IsNaN(parsed) && !double.IsInfinity(parsed))
            {
                result = parsed;
                return true;
            }

            return false;
        }

        private static int CompareValues(object a, object b)
        {
            if (IsNumeric(a) && IsNumeric(b))
            {
                try
                {
                    double numA = Convert.ToDouble(a, CultureInfo.InvariantCulture);
                    double numB = Convert.ToDouble(b, CultureInfo.InvariantCulture);
                    if (Math.Abs(numA - numB) < 1e-9) return 0;
                    return numA.CompareTo(numB);
                }
                catch
                {
                    // Fallback to invariant text comparison on overflow.
                }
            }

            if (a is DateTime dtA && b is DateTime dtB)
            {
                return dtA.CompareTo(dtB);
            }

            if (a is bool boolA && b is bool boolB)
            {
                return boolA.CompareTo(boolB);
            }

            string sa = Convert.ToString(a, CultureInfo.InvariantCulture) ?? string.Empty;
            string sb = Convert.ToString(b, CultureInfo.InvariantCulture) ?? string.Empty;

            return string.Compare(sa, sb, StringComparison.OrdinalIgnoreCase);
        }

        private static bool AreValuesEqual(object? a, object? b)
        {
            if (a is DBNull) a = null;
            if (b is DBNull) b = null;
            if (a == null && b == null) return true;
            if (a == null || b == null) return false;

            return CompareValues(a, b) == 0;
        }

        private static bool IsNumeric(object value)
        {
            return value is byte or sbyte
                or short or ushort
                or int or uint
                or long or ulong
                or float or double or decimal;
        }

        #endregion

        /// <inheritdoc />
        public override string ToString()
        {
            string crsText = CoordinateSystem != null ? (CoordinateSystem.EPSG != 0 ? $"EPSG:{CoordinateSystem.EPSG}" : CoordinateSystem.Name) : "Undefined";
            string dimText = Is3D ? "3D" : "2D";
            return $"NtsLayer(Name='{Name}', Features={Count}, Type={GeometryType}, Dim={dimText}, Fields={Schema.FieldCount}, CRS={crsText})";
        }
    }
}