using Autodesk.DesignScript.Runtime;
using DynamoNTS.Data;
using DynamoNTS.Geometry;
using DynamoNTS.Projections;
using DynamoServices;
using NetTopologySuite.Features;
using NetTopologySuite.IO.Esri;
using NetTopologySuite.IO.Esri.Dbf;
using NetTopologySuite.IO.Esri.Dbf.Fields;
using NetTopologySuite.IO.Esri.Shapefiles.Writers;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace DynamoNTS.IO
{
    /// <summary>
    /// Provides methods to read and write ESRI Shapefile datasets (.shp, .dbf, .prj, .cpg)
    /// using the modern NetTopologySuite.IO.Esri engine.
    /// </summary>
    public static class Shapefile
    {

        #region Action Nodes

        /// <summary>
        /// Reads an ESRI Shapefile from disk, preserving its native CRS or reprojecting geometries if a target CRS is provided.
        /// Handles empty shapefiles gracefully by returning an empty NtsLayer with the schema extracted from DBF.
        /// Logs a diagnostic warning if the .prj projection file exists but cannot be parsed.
        /// </summary>
        /// <param name="path">Full path to the .shp file.</param>
        /// <param name="assumeCrs">Optional CRS assigned only when the file has no readable CRS (ignored with info if a native CRS exists).</param>
        /// <param name="targetCrs">Optional target Coordinate Reference System. If provided, layer geometries are reprojected.</param>
        /// <returns name="layer">The loaded (and optionally reprojected) NtsLayer instance.</returns>
        /// <returns name="report">Dictionary with featureCount, skippedCount, crsSource, fieldMap, warnings, and info.</returns>
        [MultiReturn("layer", "report")]
        public static Dictionary<string, object> Read(
            string path,
            [DefaultArgument("null")] NtsCoordinateSystem? assumeCrs = null,
            [DefaultArgument("null")] NtsCoordinateSystem? targetCrs = null)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("Shapefile path cannot be null or empty.", nameof(path));

            if (!File.Exists(path))
                throw new FileNotFoundException($"Shapefile not found: '{path}'");

            var warnings = new List<string>();
            var info = new List<string>();
            var fieldMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            NtsCoordinateSystem? sourceCrs = null;
            string crsSource = "none";
            string prjPath = Path.ChangeExtension(path, ".prj");

            if (File.Exists(prjPath))
            {
                try
                {
                    sourceCrs = NtsCoordinateSystem.ByPrjFile(prjPath);
                    crsSource = "prj";
                    if (assumeCrs != null)
                    {
                        info.Add($"[Shapefile.Read] Native CRS found in '{Path.GetFileName(prjPath)}'; assumeCrs was ignored.");
                    }
                }
                catch (Exception ex)
                {
                    sourceCrs = null;
                    crsSource = "unreadable";
                    string message =
                        $"[Shapefile.Read] Warning: Failed to parse projection file '{prjPath}'. " +
                        $"The file may be corrupted, empty, or formatted with an unsupported projection syntax. Error: {ex.Message}";
                    IoReportHelper.RecordWarning(warnings, message, alsoTrace: true);
                }
            }

            if (sourceCrs == null && assumeCrs != null)
            {
                sourceCrs = assumeCrs;
                crsSource = "assumed";
                info.Add($"[Shapefile.Read] No readable .prj found; assigned assumeCrs '{assumeCrs.Name}'.");
            }

            var fields = new List<NtsField>();
            using (var reader = NetTopologySuite.IO.Esri.Shapefile.OpenRead(path))
            {
                foreach (var dbfField in reader.Fields)
                {
                    var fieldType = MapFieldType(dbfField);
                    fields.Add(NtsField.ByNameAndType(dbfField.Name, fieldType, dbfField.Length));
                }
            }
            var schema = NtsSchema.ByFields(fields);

            var rawFeatures = NetTopologySuite.IO.Esri.Shapefile.ReadAllFeatures(path);
            var features = new List<NtsFeature>();
            int skippedCount = 0;

            foreach (var rawFeature in rawFeatures)
            {
                if (rawFeature.Geometry == null || rawFeature.Geometry.IsEmpty)
                {
                    skippedCount++;
                    continue;
                }

                var wrappedGeom = NtsGeometry.WrapGeometry(rawFeature.Geometry);
                if (wrappedGeom == null)
                {
                    skippedCount++;
                    continue;
                }

                var table = new AttributesTable();
                if (rawFeature.Attributes != null)
                {
                    foreach (var field in schema.Fields)
                    {
                        if (rawFeature.Attributes.Exists(field.Name))
                        {
                            var val = rawFeature.Attributes[field.Name];
                            table.Add(field.Name, (val is DBNull) ? null : val);
                        }
                    }
                }

                var attrs = new NtsRecord(table, schema);
                features.Add(new NtsFeature(rawFeature, wrappedGeom, attrs));
            }

            if (skippedCount > 0)
            {
                IoReportHelper.RecordWarning(
                    warnings,
                    $"[DynamoNTS] {skippedCount} of {rawFeatures.Length} feature(s) had null or empty geometry and were skipped.");
            }

            string layerName = Path.GetFileNameWithoutExtension(path);

            if (features.Count == 0)
            {
                var effectiveCrs = targetCrs ?? sourceCrs;
                var emptyLayer = NtsLayer.CreateEmpty(layerName, schema, effectiveCrs);
                emptyLayer.CrsSource = targetCrs != null ? "override" : crsSource;
                return IoReportHelper.BuildReadResult(emptyLayer, skippedCount, fieldMap, warnings, info);
            }

            var nativeLayer = NtsLayer.ByFeatures(features, layerName, sourceCrs, schema);
            nativeLayer.CrsSource = crsSource;

            if (targetCrs != null)
            {
                if (sourceCrs != null)
                {
                    if (!sourceCrs.IsEquivalentTo(targetCrs))
                    {
                        var reprojected = nativeLayer.Reproject(targetCrs);
                        reprojected.CrsSource = "reprojected";
                        info.Add($"[Shapefile.Read] Reprojected layer '{layerName}' to '{targetCrs.Name}'.");
                        return IoReportHelper.BuildReadResult(reprojected, skippedCount, fieldMap, warnings, info);
                    }

                    var tagged = nativeLayer.WithCoordinateSystem(targetCrs);
                    tagged.CrsSource = crsSource;
                    return IoReportHelper.BuildReadResult(tagged, skippedCount, fieldMap, warnings, info);
                }

                IoReportHelper.RecordWarning(
                    warnings,
                    $"[DynamoNTS] A target CRS was requested but the source CRS of '{layerName}' is unknown, " +
                    "so the coordinates were relabelled instead of transformed.");

                var overriddenLayer = NtsLayer.ByFeatures(features, layerName, targetCrs, schema);
                overriddenLayer.CrsSource = "override";
                return IoReportHelper.BuildReadResult(overriddenLayer, skippedCount, fieldMap, warnings, info);
            }

            return IoReportHelper.BuildReadResult(nativeLayer, skippedCount, fieldMap, warnings, info);
        }

        /// <summary>
        /// Writes an NtsLayer to disk as an ESRI Shapefile dataset (.shp, .shx, .dbf, .prj, and .cpg).
        /// Enforces homogeneous geometry constraints, trims multibyte strings by byte length, and maps field types.
        /// </summary>
        /// <param name="layer">The NtsLayer to export.</param>
        /// <param name="path">Target destination path (.shp).</param>
        /// <param name="overwrite">If false and destination files exist, throws an exception. Defaults to false.</param>
        /// <param name="encoding">Text encoding used for DBF/CPG output (defaults to UTF8).</param>
        /// <returns name="success">True if export succeeded (failures throw).</returns>
        /// <returns name="files">List of files created on disk.</returns>
        /// <returns name="fieldMap">Map of source column names renamed to satisfy DBF limits.</returns>
        /// <returns name="warnings">List of warnings raised during export.</returns>
        [MultiReturn("success", "files", "fieldMap", "warnings")]
        public static Dictionary<string, object> Write(
            NtsLayer layer,
            string path,
            [DefaultArgument("false")] bool overwrite = false,
            [DefaultArgument("DynamoNTS.IO.NtsTextEncoding.UTF8")] NtsTextEncoding encoding = NtsTextEncoding.UTF8)
        {
            if (layer == null) throw new ArgumentNullException(nameof(layer));
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("Destination file path cannot be null or empty.", nameof(path));

            if (layer.Count == 0)
                throw new InvalidOperationException("Cannot write an empty layer to Shapefile.");

            if (!layer.IsHomogeneous)
            {
                throw new InvalidOperationException(
                    $"Cannot export layer '{layer.Name}' to Shapefile because it contains mixed geometry types ({layer.GeometryType}). " +
                    "ESRI Shapefiles require all features in a file to have the exact same geometry type. " +
                    "Use 'layer.FilterByGeometryType' to split the layer before exporting.");
            }

            string shxPath = Path.ChangeExtension(path, ".shx");
            string dbfPath = Path.ChangeExtension(path, ".dbf");
            string prjPath = Path.ChangeExtension(path, ".prj");
            string cpgPath = Path.ChangeExtension(path, ".cpg");

            IoReportHelper.EnsureCanOverwrite(new[] { path, shxPath, dbfPath, prjPath, cpgPath }, overwrite);

            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var warnings = new List<string>();
            var (textEncoding, cpgName) = ResolveEncoding(encoding);

            if (layer.Is3D)
            {
                string message =
                    $"[Shapefile.Write] Warning: Layer '{layer.Name}' contains 3D components (Z), but " +
                    "NetTopologySuite.IO.Esri only supports 2D planar geometries. Elevation (Z) coordinates will not be included in the .shp file.";
                IoReportHelper.RecordWarning(warnings, message, alsoTrace: true);
            }

            var shapeType = ResolveShapeType(layer);
            var (dbfFields, fieldNameToDbfName, renamedMap) = BuildDbfFieldsMapping(layer.Schema.Fields, warnings);

            var options = new ShapefileWriterOptions(shapeType, dbfFields.ToArray())
            {
                Encoding = textEncoding
            };

            using (var writer = NetTopologySuite.IO.Esri.Shapefile.OpenWrite(path, options))
            {
                int skippedFeatures = 0;
                foreach (var f in layer.Features)
                {
                    if (f?.Geometry == null) { skippedFeatures++; continue; }

                    var table = new AttributesTable();
                    foreach (var field in layer.Schema.Fields)
                    {
                        string dbfName = fieldNameToDbfName[field.Name];
                        object? val = f.GetValue(field.Name);

                        if (field.Type == NtsFieldType.String && val is string strVal)
                        {
                            int fieldLen = field.Length > 0 ? field.Length : 50;
                            int maxBytesAllowed = Math.Max(1, Math.Min(254, fieldLen));

                            int actualBytes = textEncoding.GetByteCount(strVal);
                            if (actualBytes > maxBytesAllowed)
                            {
                                string truncated = TruncateStringToBytes(strVal, maxBytesAllowed, textEncoding);
                                string message =
                                    $"[Shapefile.Write] Field '{field.Name}' (DBF: '{dbfName}') truncated from {actualBytes} bytes to {textEncoding.GetByteCount(truncated)} bytes. " +
                                    $"Value: \"{strVal}\" -> \"{truncated}\"";
                                IoReportHelper.RecordWarning(warnings, message, alsoTrace: true);
                                val = truncated;
                            }
                        }

                        table.Add(dbfName, (val is DBNull) ? null : val);
                    }

                    writer.Write(new Feature(f.Geometry.InternalGeometry, table));
                }

                if (skippedFeatures > 0)
                {
                    IoReportHelper.RecordWarning(
                        warnings,
                        $"[DynamoNTS] {skippedFeatures} feature(s) of layer '{layer.Name}' had no geometry and were not written.");
                }
            }

            var createdFiles = new List<string>();
            if (File.Exists(path)) createdFiles.Add(path);
            if (File.Exists(shxPath)) createdFiles.Add(shxPath);
            if (File.Exists(dbfPath)) createdFiles.Add(dbfPath);

            if (layer.CoordinateSystem?.InternalCRS != null)
            {
                var crs = layer.CoordinateSystem.InternalCRS;

                string prjWkt = crs.WKT;
                var toEsriMethod = crs.GetType().GetMethod("ToEsriString", Type.EmptyTypes);
                if (toEsriMethod != null)
                {
                    try
                    {
                        var esriWkt = toEsriMethod.Invoke(crs, null) as string;
                        if (!string.IsNullOrWhiteSpace(esriWkt))
                        {
                            prjWkt = esriWkt;
                        }
                    }
                    catch
                    {
                        // Fallback a WKT OGC estándar
                    }
                }

                File.WriteAllText(prjPath, prjWkt, Encoding.UTF8);
                createdFiles.Add(prjPath);
            }
            else if (overwrite && File.Exists(prjPath))
            {
                File.Delete(prjPath);
            }

            File.WriteAllText(cpgPath, cpgName, Encoding.ASCII);
            createdFiles.Add(cpgPath);

            return IoReportHelper.BuildWriteResult(createdFiles, renamedMap, warnings);
        }

        #endregion

        #region Helpers & Disambiguation

        private static ShapeType ResolveShapeType(NtsLayer layer)
        {
            return layer.GeometryType switch
            {
                NtsGeometryType.Point => ShapeType.Point,
                NtsGeometryType.MultiPoint => ShapeType.MultiPoint,
                NtsGeometryType.LineString or NtsGeometryType.MultiLineString => ShapeType.PolyLine,
                NtsGeometryType.Polygon or NtsGeometryType.MultiPolygon => ShapeType.Polygon,
                _ => ShapeType.Point
            };
        }

        private static (Encoding Encoding, string CpgName) ResolveEncoding(NtsTextEncoding encoding)
        {
            return encoding switch
            {
                NtsTextEncoding.ASCII => (Encoding.ASCII, "ASCII"),
                NtsTextEncoding.ISO88591 => (Encoding.GetEncoding("ISO-8859-1"), "ISO-8859-1"),
                _ => (Encoding.UTF8, "UTF-8")
            };
        }

        private static (List<DbfField> DbfFields, Dictionary<string, string> Mapping, Dictionary<string, string> RenamedMap) BuildDbfFieldsMapping(
            IEnumerable<NtsField> fields,
            List<string> warnings)
        {
            var dbfFields = new List<DbfField>();
            var mapping = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var renamedMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var usedDbfNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var renamedFields = new List<string>();

            foreach (var field in fields)
            {
                string sanitized = Regex.Replace(field.Name.Trim(), @"[^a-zA-Z0-9_]", "_");
                if (string.IsNullOrWhiteSpace(sanitized))
                {
                    sanitized = "ATTR";
                }

                string candidate = sanitized.Length > 10 ? sanitized.Substring(0, 10) : sanitized;

                if (usedDbfNames.Contains(candidate))
                {
                    int counter = 1;
                    while (true)
                    {
                        string suffix = "_" + counter;
                        int prefixMaxLen = 10 - suffix.Length;
                        string prefix = candidate.Length > prefixMaxLen ? candidate.Substring(0, prefixMaxLen) : candidate;
                        string resolved = prefix + suffix;

                        if (!usedDbfNames.Contains(resolved))
                        {
                            candidate = resolved;
                            break;
                        }
                        counter++;
                    }
                }

                if (!string.Equals(candidate, field.Name, StringComparison.Ordinal))
                {
                    renamedFields.Add($"'{field.Name}' -> '{candidate}'");
                    renamedMap[field.Name] = candidate;
                }

                usedDbfNames.Add(candidate);
                mapping[field.Name] = candidate;

                dbfFields.Add(CreateDbfField(candidate, field.Type, field.Length));
            }

            if (renamedFields.Count > 0)
            {
                IoReportHelper.RecordWarning(
                    warnings,
                    $"[DynamoNTS] {renamedFields.Count} attribute name(s) were renamed to satisfy the Shapefile limit " +
                    $"(10 characters, alphanumeric only): {string.Join(", ", renamedFields)}.");
            }

            return (dbfFields, mapping, renamedMap);
        }

        private static NtsFieldType MapFieldType(DbfField field)
        {
            if (field is DbfNumericInt32Field)
                return NtsFieldType.Integer;

            if (field.FieldType == DbfType.Numeric || field.FieldType == DbfType.Float)
            {
                int decimalCount = GetDecimalCount(field);
                if (decimalCount == 0 && field.Length <= 9)
                    return NtsFieldType.Integer;

                return NtsFieldType.Double;
            }

            return field.FieldType switch
            {
                DbfType.Date => NtsFieldType.Date,
                DbfType.Logical => NtsFieldType.Boolean,
                _ => NtsFieldType.String
            };
        }

        private static DbfField CreateDbfField(string dbfName, NtsFieldType type, int length)
        {
            int byteLen = length > 0 ? length : 50;
            byteLen = Math.Max(1, Math.Min(254, byteLen));

            return type switch
            {
                NtsFieldType.Integer => new DbfNumericInt32Field(dbfName),
                NtsFieldType.Double => new DbfNumericDoubleField(dbfName, 18, 8),
                NtsFieldType.Boolean => new DbfLogicalField(dbfName),
                NtsFieldType.Date => new DbfDateField(dbfName),
                _ => new DbfCharacterField(dbfName, byteLen)
            };
        }

        /// <summary>
        /// Trunca una cadena asegurando que su representación en bytes UTF-8
        /// no supere maxBytes, sin cortar secuencias multibyte ni pares de sustitutos a la mitad.
        /// </summary>
        private static string TruncateStringToBytes(string value, int maxBytes, Encoding encoding)
        {
            if (string.IsNullOrEmpty(value) || maxBytes <= 0) return string.Empty;

            if (encoding.GetByteCount(value) <= maxBytes) return value;

            int currentBytes = 0;
            int charIndex = 0;

            while (charIndex < value.Length)
            {
                int charCount = char.IsSurrogatePair(value, charIndex) ? 2 : 1;
                int nextCharBytes = encoding.GetByteCount(value.Substring(charIndex, charCount));

                if (currentBytes + nextCharBytes > maxBytes)
                    break;

                currentBytes += nextCharBytes;
                charIndex += charCount;
            }

            return value.Substring(0, charIndex);
        }

        /// <summary>
        /// Inspecciona de forma segura la escala decimal de un campo DBF.
        /// </summary>
        private static int GetDecimalCount(DbfField field)
        {
            var prop = field.GetType().GetProperty("DecimalCount");
            if (prop != null && prop.CanRead)
            {
                var val = prop.GetValue(field, null);
                if (val is int count) return count;
            }
            return 0;
        }

        #endregion
    }
}