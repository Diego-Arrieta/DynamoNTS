using Autodesk.DesignScript.Runtime;
using DynamoNTS.Data;
using DynamoNTS.Geometry;
using DynamoNTS.Projections;
using NetTopologySuite.Features;
using NetTopologySuite.IO;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NtsGeom = NetTopologySuite.Geometries.Geometry;

namespace DynamoNTS.IO
{
    /// <summary>
    /// Provides methods to import and export GeoJSON data for layers and isolated geometries.
    /// Complies with RFC 7946 and supports legacy embedded CRS definitions.
    /// </summary>
    public static class GeoJSON
    {
        #region Layer Level (FeatureCollection)

        /// <summary>
        /// Reads a GeoJSON file or JSON string containing a FeatureCollection and builds an NtsLayer.
        /// Parses embedded CRS definitions if present, infers schema across all features, and reprojects if a target CRS is provided.
        /// </summary>
        /// <param name="path">Path to the .geojson file or direct JSON string.</param>
        /// <param name="assumeCrs">Optional CRS assigned only when the GeoJSON has no recognized embedded CRS.</param>
        /// <param name="targetCrs">Optional target Coordinate Reference System to reproject the layer into.</param>
        /// <returns name="layer">The reconstructed NtsLayer.</returns>
        /// <returns name="report">Dictionary with featureCount, skippedCount, crsSource, fieldMap, warnings, and info.</returns>
        [MultiReturn("layer", "report")]
        public static Dictionary<string, object> Read(
            string path,
            [DefaultArgument("null")] NtsCoordinateSystem? assumeCrs = null,
            [DefaultArgument("null")] NtsCoordinateSystem? targetCrs = null)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("Input path or GeoJSON text cannot be null or empty.", nameof(path));

            var warnings = new List<string>();
            var info = new List<string>();
            var fieldMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            bool isFile = File.Exists(path);
            string jsonContent = isFile ? File.ReadAllText(path) : path;

            var featureCollection = ParseGeoJson<FeatureCollection>(jsonContent);

            if (featureCollection == null || featureCollection.Count == 0)
                throw new InvalidOperationException("No features could be parsed from the provided GeoJSON.");

            var embeddedCrs = ExtractEmbeddedCrs(jsonContent, warnings);
            NtsCoordinateSystem sourceCrs;
            string crsSource;

            if (embeddedCrs != null)
            {
                sourceCrs = embeddedCrs;
                crsSource = "embedded";
                if (assumeCrs != null)
                {
                    info.Add("[GeoJSON.Read] Embedded CRS found; assumeCrs was ignored.");
                }
            }
            else if (assumeCrs != null)
            {
                sourceCrs = assumeCrs;
                crsSource = "assumed";
                info.Add($"[GeoJSON.Read] No embedded CRS found; assigned assumeCrs '{assumeCrs.Name}'.");
            }
            else
            {
                sourceCrs = NtsCoordinateSystem.ByWgs84();
                crsSource = "none";
            }

            var features = new List<NtsFeature>();
            var fieldNames = new List<string>();
            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int skippedCount = 0;

            foreach (var f in featureCollection)
            {
                if (f.Geometry == null || f.Geometry.IsEmpty) { skippedCount++; continue; }

                var wrappedGeom = NtsGeometry.WrapGeometry(f.Geometry);
                if (wrappedGeom == null) { skippedCount++; continue; }

                var table = new AttributesTable();
                if (f.Attributes != null)
                {
                    foreach (var name in f.Attributes.GetNames())
                    {
                        var val = f.Attributes[name];
                        table.Add(name, val);

                        if (seenNames.Add(name))
                        {
                            fieldNames.Add(name);
                        }
                    }
                }

                var concreteFeature = new Feature(f.Geometry, table);
                var attrs = new NtsRecord(table, NtsSchema.Empty());
                features.Add(new NtsFeature(concreteFeature, wrappedGeom, attrs));
            }

            if (skippedCount > 0)
            {
                IoReportHelper.RecordWarning(
                    warnings,
                    $"[DynamoNTS] {skippedCount} of {featureCollection.Count} GeoJSON feature(s) had null or empty geometry and were skipped.");
            }

            if (features.Count == 0)
                throw new InvalidOperationException("No valid geometries could be parsed from the GeoJSON features.");

            var inferredFields = new List<NtsField>();
            foreach (var name in fieldNames)
            {
                var values = features.Select(feat => feat.GetValue(name));
                inferredFields.Add(NtsField.InferField(name, values));
            }

            var schema = inferredFields.Count > 0
                ? NtsSchema.ByFields(inferredFields)
                : NtsSchema.Empty();

            string layerName = isFile
                ? Path.GetFileNameWithoutExtension(path)
                : "GeoJsonLayer";

            var nativeLayer = NtsLayer.ByFeatures(features, layerName, sourceCrs, schema);
            nativeLayer.CrsSource = crsSource;

            if (targetCrs != null)
            {
                if (!sourceCrs.IsEquivalentTo(targetCrs))
                {
                    var reprojected = nativeLayer.Reproject(targetCrs);
                    reprojected.CrsSource = "reprojected";
                    info.Add($"[GeoJSON.Read] Reprojected layer '{layerName}' to '{targetCrs.Name}'.");
                    return IoReportHelper.BuildReadResult(reprojected, skippedCount, fieldMap, warnings, info);
                }

                var overridden = nativeLayer.WithCoordinateSystem(targetCrs);
                overridden.CrsSource = "override";
                return IoReportHelper.BuildReadResult(overridden, skippedCount, fieldMap, warnings, info);
            }

            return IoReportHelper.BuildReadResult(nativeLayer, skippedCount, fieldMap, warnings, info);
        }

        /// <summary>
        /// Writes an NtsLayer to disk in GeoJSON FeatureCollection format (RFC 7946).
        /// Reconstructs attributes strictly from the layer schema, enforcing canonical casing, field ordering, and typed values.
        /// Automatically reprojects geometries to WGS84 (EPSG:4326) if the layer uses a different CRS.
        /// </summary>
        /// <param name="layer">The NtsLayer to export.</param>
        /// <param name="path">Target destination path (.geojson).</param>
        /// <param name="overwrite">If false and destination file exists, throws an exception. Defaults to false.</param>
        /// <returns name="success">True if export succeeded (failures throw).</returns>
        /// <returns name="files">List of files created on disk.</returns>
        /// <returns name="fieldMap">Empty map (GeoJSON preserves full field names).</returns>
        /// <returns name="warnings">List of warnings raised during export.</returns>
        [MultiReturn("success", "files", "fieldMap", "warnings")]
        public static Dictionary<string, object> Write(
            NtsLayer layer,
            string path,
            [DefaultArgument("false")] bool overwrite = false)
        {
            if (layer == null) throw new ArgumentNullException(nameof(layer));
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("File path cannot be null or empty.", nameof(path));

            if (layer.Count == 0)
                throw new InvalidOperationException("Cannot write an empty layer to GeoJSON.");

            if (layer.CoordinateSystem == null)
            {
                throw new InvalidOperationException(
                    $"Cannot export layer '{layer.Name}' to GeoJSON because it has no Coordinate Reference System (CRS) defined. " +
                    "RFC 7946 requires WGS84 (EPSG:4326). Assign a CRS to the layer before exporting.");
            }

            IoReportHelper.EnsureCanOverwrite(new[] { path }, overwrite);

            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var warnings = new List<string>();
            NtsLayer exportLayer = layer;
            if (!layer.CoordinateSystem.IsEquivalentTo(NtsCoordinateSystem.ByWgs84()))
            {
                exportLayer = layer.Reproject(NtsCoordinateSystem.ByWgs84());
            }

            var cleanCollection = new FeatureCollection();
            var schemaFields = exportLayer.Schema.Fields;
            int skippedFeatures = 0;

            foreach (var feature in exportLayer.Features)
            {
                if (feature?.Geometry == null) { skippedFeatures++; continue; }

                var table = new AttributesTable();
                foreach (var field in schemaFields)
                {
                    object? val = feature.GetValue(field.Name);
                    object? coerced = NtsAttribute.CoerceValue(val, field);
                    table.Add(field.Name, coerced);
                }

                cleanCollection.Add(new Feature(feature.Geometry.InternalGeometry, table));
            }

            if (skippedFeatures > 0)
            {
                IoReportHelper.RecordWarning(
                    warnings,
                    $"[DynamoNTS] {skippedFeatures} feature(s) of layer '{layer.Name}' had no geometry and were not written.");
            }

            var writer = new GeoJsonWriter();
            if (exportLayer.Is3D) writer.Dimension = 3;
            string json = writer.Write(cleanCollection);

            File.WriteAllText(path, json);
            return IoReportHelper.BuildWriteResult(new List<string> { path }, new Dictionary<string, string>(), warnings);
        }

        #endregion

        #region Geometry Level (Isolated Geometry Text)

        /// <summary>
        /// Creates an NtsGeometry directly from an isolated GeoJSON geometry text fragment.
        /// </summary>
        /// <param name="jsonText">GeoJSON geometry text (e.g., {"type":"Point","coordinates":[0,0]}).</param>
        /// <returns name="geometry">The imported NtsGeometry, or null if the parsed geometry is empty.</returns>
        public static NtsGeometry? FromGeometry(string jsonText)
        {
            if (string.IsNullOrWhiteSpace(jsonText))
                throw new ArgumentException("GeoJSON string cannot be null or empty.", nameof(jsonText));

            var ntsGeom = ParseGeoJson<NtsGeom>(jsonText);

            return NtsGeometry.WrapGeometry(ntsGeom);
        }

        /// <summary>
        /// Converts an NtsGeometry into its isolated GeoJSON string representation.
        /// </summary>
        /// <param name="geometry">The topological geometry to serialize.</param>
        /// <returns name="jsonText">The GeoJSON text representation.</returns>
        public static string ToGeometry(NtsGeometry geometry)
        {
            if (geometry == null) throw new ArgumentNullException(nameof(geometry));

            var writer = new GeoJsonWriter();
            if (geometry.HasZ) writer.Dimension = 3;
            return writer.Write(geometry.InternalGeometry);
        }

        #endregion

        #region Internal Helpers

        /// <summary>
        /// Parses GeoJSON with elevation enabled. The NTS reader drops Z unless the serializer dimension is 3,
        /// and the static setting is restored afterwards so other GeoJSON consumers are not affected.
        /// </summary>
        private static T ParseGeoJson<T>(string json) where T : class
        {
            int previous = GeoJsonSerializer.Dimension;
            GeoJsonSerializer.Dimension = 3;
            try
            {
                var serializer = GeoJsonSerializer.Create();
                using var jsonReader = new JsonTextReader(new StringReader(json));
                return serializer.Deserialize<T>(jsonReader)
                    ?? throw new InvalidOperationException("The GeoJSON text did not contain a geometry or FeatureCollection.");
            }
            finally
            {
                GeoJsonSerializer.Dimension = previous;
            }
        }

        private static NtsCoordinateSystem? ExtractEmbeddedCrs(string json, List<string> warnings)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;

            int crsIndex = json.IndexOf("\"crs\"", StringComparison.OrdinalIgnoreCase);
            if (crsIndex < 0) return null;

            int length = Math.Min(350, json.Length - crsIndex);
            string crsSnippet = json.Substring(crsIndex, length);

            if (crsSnippet.IndexOf("CRS84", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return NtsCoordinateSystem.ByWgs84();
            }

            var match = Regex.Match(
                crsSnippet,
                @"(?:EPSG::?|""code""\s*:\s*|AUTHORITY\[\s*""EPSG""\s*,\s*""?)(?<epsg>\d+)",
                RegexOptions.IgnoreCase);

            if (match.Success && int.TryParse(match.Groups["epsg"].Value, out int epsg) && epsg > 0)
            {
                try
                {
                    return NtsCoordinateSystem.ByEPSG(epsg);
                }
                catch
                {
                    IoReportHelper.RecordWarning(
                        warnings,
                        $"[DynamoNTS] The embedded CRS (EPSG:{epsg}) is not in the built-in catalog and was ignored. " +
                        "The layer was read as WGS84 (EPSG:4326).");
                    return null;
                }
            }

            return null;
        }

        #endregion
    }
}
