using Autodesk.DesignScript.Runtime;
using DynamoGIS.Data;
using DynamoGIS.Geometry;
using DynamoGIS.Projections;
using DynamoServices;
using NetTopologySuite.Geometries;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace DynamoGIS.IO
{
    /// <summary>
    /// Provides methods to import and export GPS Exchange Format (.gpx) vector datasets.
    /// GPX operates natively in WGS84 geographic coordinates (EPSG:4326).
    /// </summary>
    public static class GPX
    {
        private static readonly XNamespace GpxNs = "http://www.topografix.com/GPX/1/1";

        #region Action Nodes

        /// <summary>
        /// Reads a GPX file from disk and reconstructs Waypoints, Routes, and Tracks into an NtsLayer.
        /// Preserves per-vertex timestamps from track and route points into the 'Timestamps' attribute.
        /// </summary>
        /// <param name="path">Path to the .gpx file.</param>
        /// <param name="assumeCrs">Ignored for GPX (WGS84 is mandated by the format); recorded in report info when supplied.</param>
        /// <param name="targetCrs">Optional target Coordinate Reference System to reproject the data into.</param>
        /// <returns name="layer">The loaded NtsLayer instance.</returns>
        /// <returns name="report">Dictionary with featureCount, skippedCount, crsSource, fieldMap, warnings, and info.</returns>
        [MultiReturn("layer", "report")]
        public static Dictionary<string, object> Read(
            string path,
            [DefaultArgument("null")] NtsCoordinateSystem? assumeCrs = null,
            [DefaultArgument("null")] NtsCoordinateSystem? targetCrs = null)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("GPX file path cannot be null or empty.", nameof(path));

            if (!File.Exists(path))
                throw new FileNotFoundException($"GPX file not found: '{path}'");

            var warnings = new List<string>();
            var info = new List<string>();
            var fieldMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            if (assumeCrs != null)
            {
                info.Add("[GPX.Read] GPX mandates WGS84 (EPSG:4326); assumeCrs was ignored.");
            }

            var doc = XDocument.Load(path);
            var geomFactory = GeometryFactory.Default;

            var features = new List<NtsFeature>();
            var fieldNames = new List<string>();
            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int skippedRoutes = 0;
            int skippedSegments = 0;

            void TrackFieldNames(Dictionary<string, object?> attrs)
            {
                foreach (var key in attrs.Keys)
                {
                    if (seenNames.Add(key))
                    {
                        fieldNames.Add(key);
                    }
                }
            }

            var waypoints = doc.Descendants().Where(e => e.Name.LocalName == "wpt");
            foreach (var wpt in waypoints)
            {
                var coord = ParsePointCoordinate(wpt);
                if (coord == null) continue;

                var pointGeom = NtsGeometry.WrapGeometry(geomFactory.CreatePoint(coord));
                if (pointGeom == null) continue;

                var rawAttrs = ExtractStandardAttributes(wpt);
                rawAttrs["Type"] = "Waypoint";

                TrackFieldNames(rawAttrs);
                var record = NtsRecord.ByDictionary(rawAttrs);
                features.Add(NtsFeature.ByRecord(pointGeom, record));
            }

            var routes = doc.Descendants().Where(e => e.Name.LocalName == "rte");
            foreach (var rte in routes)
            {
                var ptElements = rte.Elements().Where(e => e.Name.LocalName == "rtept").ToList();
                var coords = new List<Coordinate>();
                var timestamps = new List<string>();
                DateTime? firstPtTime = null;

                foreach (var ptElem in ptElements)
                {
                    var coord = ParsePointCoordinate(ptElem);
                    if (coord == null) continue;
                    coords.Add(coord);

                    var timeElem = ptElem.Elements().FirstOrDefault(e => e.Name.LocalName == "time");
                    string timeVal = timeElem?.Value ?? string.Empty;
                    timestamps.Add(timeVal);

                    if (!firstPtTime.HasValue && !string.IsNullOrWhiteSpace(timeVal))
                    {
                        if (DateTime.TryParse(timeVal, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var dt))
                        {
                            firstPtTime = dt;
                        }
                    }
                }

                if (coords.Count < 2) { skippedRoutes++; continue; }

                var lineGeom = NtsGeometry.WrapGeometry(geomFactory.CreateLineString(coords.ToArray()));
                if (lineGeom == null) { skippedRoutes++; continue; }

                var rawAttrs = ExtractStandardAttributes(rte);
                rawAttrs["Type"] = "Route";

                if (timestamps.Any(t => !string.IsNullOrEmpty(t)))
                {
                    rawAttrs["Timestamps"] = string.Join(";", timestamps);
                }

                if (!rawAttrs.ContainsKey("Time") && firstPtTime.HasValue)
                {
                    rawAttrs["Time"] = firstPtTime.Value;
                }

                TrackFieldNames(rawAttrs);
                var record = NtsRecord.ByDictionary(rawAttrs);
                features.Add(NtsFeature.ByRecord(lineGeom, record));
            }

            var tracks = doc.Descendants().Where(e => e.Name.LocalName == "trk");
            foreach (var trk in tracks)
            {
                var trackAttrs = ExtractStandardAttributes(trk);
                trackAttrs["Type"] = "Track";

                var segments = trk.Elements().Where(e => e.Name.LocalName == "trkseg");
                foreach (var seg in segments)
                {
                    var ptElements = seg.Elements().Where(e => e.Name.LocalName == "trkpt").ToList();
                    var coords = new List<Coordinate>();
                    var timestamps = new List<string>();
                    DateTime? firstPtTime = null;

                    foreach (var ptElem in ptElements)
                    {
                        var coord = ParsePointCoordinate(ptElem);
                        if (coord == null) continue;
                        coords.Add(coord);

                        var timeElem = ptElem.Elements().FirstOrDefault(e => e.Name.LocalName == "time");
                        string timeVal = timeElem?.Value ?? string.Empty;
                        timestamps.Add(timeVal);

                        if (!firstPtTime.HasValue && !string.IsNullOrWhiteSpace(timeVal))
                        {
                            if (DateTime.TryParse(timeVal, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var dt))
                            {
                                firstPtTime = dt;
                            }
                        }
                    }

                    if (coords.Count < 2) { skippedSegments++; continue; }

                    var lineGeom = NtsGeometry.WrapGeometry(geomFactory.CreateLineString(coords.ToArray()));
                    if (lineGeom == null) { skippedSegments++; continue; }

                    var rawAttrs = new Dictionary<string, object?>(trackAttrs, StringComparer.OrdinalIgnoreCase);

                    if (timestamps.Any(t => !string.IsNullOrEmpty(t)))
                    {
                        rawAttrs["Timestamps"] = string.Join(";", timestamps);
                    }

                    if (!rawAttrs.ContainsKey("Time") && firstPtTime.HasValue)
                    {
                        rawAttrs["Time"] = firstPtTime.Value;
                    }

                    TrackFieldNames(rawAttrs);
                    var record = NtsRecord.ByDictionary(rawAttrs);
                    features.Add(NtsFeature.ByRecord(lineGeom, record));
                }
            }

            int skippedCount = skippedRoutes + skippedSegments;
            if (skippedCount > 0)
            {
                IoReportHelper.RecordWarning(
                    warnings,
                    $"[DynamoGIS] {skippedRoutes} route(s) and {skippedSegments} track segment(s) had fewer than 2 valid points and were skipped.");
            }

            if (features.Count == 0)
                throw new InvalidOperationException("No valid waypoints, routes, or tracks could be parsed from the GPX file.");

            var inferredFields = new List<NtsField>();
            foreach (var name in fieldNames)
            {
                var values = features.Select(feat => feat.GetValue(name));
                inferredFields.Add(NtsField.InferField(name, values));
            }

            var schema = inferredFields.Count > 0
                ? NtsSchema.ByFields(inferredFields)
                : NtsSchema.Empty();

            string layerName = Path.GetFileNameWithoutExtension(path);
            var layer = NtsLayer.ByFeatures(features, layerName, NtsCoordinateSystem.ByWgs84(), schema);
            layer.CrsSource = "embedded";

            if (targetCrs != null && !targetCrs.IsEquivalentTo(NtsCoordinateSystem.ByWgs84()))
            {
                var reprojected = layer.Reproject(targetCrs);
                reprojected.CrsSource = "reprojected";
                info.Add($"[GPX.Read] Reprojected layer '{layerName}' to '{targetCrs.Name}'.");
                return IoReportHelper.BuildReadResult(reprojected, skippedCount, fieldMap, warnings, info);
            }

            return IoReportHelper.BuildReadResult(layer, skippedCount, fieldMap, warnings, info);
        }

        /// <summary>
        /// Writes an NtsLayer to disk as a GPX 1.1 file.
        /// Reprojects to WGS84 if a different CRS is defined, or validates geographic coordinate bounds if CRS is undefined.
        /// Adheres strictly to GPX 1.1 schema sequence and warns if polygon interior holes are omitted.
        /// </summary>
        /// <param name="layer">The NtsLayer to export.</param>
        /// <param name="path">Target destination path (.gpx).</param>
        /// <param name="overwrite">If false and destination file exists, throws an exception. Defaults to false.</param>
        /// <returns name="success">True if export succeeded (failures throw).</returns>
        /// <returns name="files">List of files created on disk.</returns>
        /// <returns name="fieldMap">Empty map (GPX preserves standard metadata names).</returns>
        /// <returns name="warnings">List of warnings raised during export.</returns>
        [MultiReturn("success", "files", "fieldMap", "warnings")]
        public static Dictionary<string, object> Write(
            NtsLayer layer,
            string path,
            [DefaultArgument("false")] bool overwrite = false)
        {
            if (layer == null) throw new ArgumentNullException(nameof(layer));
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("Destination path cannot be null or empty.", nameof(path));

            if (layer.Count == 0)
                throw new InvalidOperationException("Cannot write an empty layer to GPX.");

            IoReportHelper.EnsureCanOverwrite(new[] { path }, overwrite);

            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var warnings = new List<string>();
            NtsLayer exportLayer = layer;
            if (layer.CoordinateSystem != null)
            {
                if (!layer.CoordinateSystem.IsEquivalentTo(NtsCoordinateSystem.ByWgs84()))
                {
                    exportLayer = layer.Reproject(NtsCoordinateSystem.ByWgs84());
                }
            }
            else
            {
                ValidateGeographicBounds(layer, "GPX");
            }

            var metadataElem = new XElement(GpxNs + "metadata",
                new XElement(GpxNs + "name", exportLayer.Name));

            var env = exportLayer.Extents()?.InternalGeometry?.EnvelopeInternal;
            if (env != null && !env.IsNull)
            {
                metadataElem.Add(new XElement(GpxNs + "bounds",
                    new XAttribute("minlat", env.MinY.ToString("F8", CultureInfo.InvariantCulture)),
                    new XAttribute("minlon", env.MinX.ToString("F8", CultureInfo.InvariantCulture)),
                    new XAttribute("maxlat", env.MaxY.ToString("F8", CultureInfo.InvariantCulture)),
                    new XAttribute("maxlon", env.MaxX.ToString("F8", CultureInfo.InvariantCulture))));
            }

            var gpxRoot = new XElement(GpxNs + "gpx",
                new XAttribute("version", "1.1"),
                new XAttribute("creator", "DynamoGIS"),
                metadataElem);

            int unsupportedFeatures = 0;

            foreach (var feature in exportLayer.Features)
            {
                if (feature?.Geometry == null) { unsupportedFeatures++; continue; }


                if (feature.Geometry is NtsPoint pt)
                {
                    AddWaypoint(gpxRoot, pt.InternalPoint.Coordinate, feature);
                }
                else if (feature.Geometry is NtsMultiPoint mp)
                {
                    foreach (var p in mp.Explode())
                    {
                        AddWaypoint(gpxRoot, p.InternalPoint.Coordinate, feature);
                    }
                }

                else if (feature.Geometry is NtsLineString line)
                {
                    var trkElem = new XElement(GpxNs + "trk");
                    AppendTrackMetadata(trkElem, feature);
                    trkElem.Add(CreateTrackSegment(line.InternalLineString.Coordinates));
                    gpxRoot.Add(trkElem);
                }
                else if (feature.Geometry is NtsMultiLineString mline)
                {
                    var trkElem = new XElement(GpxNs + "trk");
                    AppendTrackMetadata(trkElem, feature);
                    foreach (var subLine in mline.Explode())
                    {
                        trkElem.Add(CreateTrackSegment(subLine.InternalLineString.Coordinates));
                    }
                    gpxRoot.Add(trkElem);
                }

                else if (feature.Geometry is NtsPolygon poly)
                {
                    if (poly.InternalPolygon.NumInteriorRings > 0)
                    {
                        string message =
                            $"[GPX.Write] Warning: Polygon in layer '{exportLayer.Name}' contains " +
                            $"{poly.InternalPolygon.NumInteriorRings} interior ring(s) (holes). GPX only supports linear tracks and cannot represent holes; interior rings were omitted.";
                        IoReportHelper.RecordWarning(warnings, message, alsoTrace: true);
                    }

                    var trkElem = new XElement(GpxNs + "trk");
                    AppendTrackMetadata(trkElem, feature);
                    trkElem.Add(CreateTrackSegment(poly.InternalPolygon.ExteriorRing.Coordinates));
                    gpxRoot.Add(trkElem);
                }
                else if (feature.Geometry is NtsMultiPolygon mpoly)
                {
                    int totalHoles = mpoly.InternalMultiPolygon.Geometries
                        .OfType<Polygon>()
                        .Sum(p => p.NumInteriorRings);

                    if (totalHoles > 0)
                    {
                        string message =
                            $"[GPX.Write] Warning: MultiPolygon in layer '{exportLayer.Name}' contains " +
                            $"{totalHoles} total interior ring(s) (holes). GPX only supports linear tracks and cannot represent holes; interior rings were omitted.";
                        IoReportHelper.RecordWarning(warnings, message, alsoTrace: true);
                    }

                    var trkElem = new XElement(GpxNs + "trk");
                    AppendTrackMetadata(trkElem, feature);
                    foreach (var subPoly in mpoly.Explode())
                    {
                        trkElem.Add(CreateTrackSegment(subPoly.InternalPolygon.ExteriorRing.Coordinates));
                    }
                    gpxRoot.Add(trkElem);
                }
                else
                {
                    unsupportedFeatures++;
                }
            }

            if (unsupportedFeatures > 0)
            {
                IoReportHelper.RecordWarning(
                    warnings,
                    $"[DynamoGIS] {unsupportedFeatures} feature(s) of layer '{exportLayer.Name}' have a geometry type that GPX cannot represent and were not written.");
            }

            var xDoc = new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), gpxRoot);
            xDoc.Save(path);

            return IoReportHelper.BuildWriteResult(new List<string> { path }, new Dictionary<string, string>(), warnings);
        }

        #endregion

        #region Internal Helpers

        /// <summary>
        /// Adds a waypoint adhering to GPX 1.1 child order: ele -> time -> name -> desc.
        /// </summary>
        private static void AddWaypoint(XElement root, Coordinate coord, NtsFeature feature)
        {
            if (coord == null) return;

            var wptElem = new XElement(GpxNs + "wpt",
                new XAttribute("lat", coord.Y.ToString("F8", CultureInfo.InvariantCulture)),
                new XAttribute("lon", coord.X.ToString("F8", CultureInfo.InvariantCulture)));

            if (!double.IsNaN(coord.Z))
            {
                wptElem.Add(new XElement(GpxNs + "ele", coord.Z.ToString("F3", CultureInfo.InvariantCulture)));
            }

            object? time = feature.GetValue("Time") ?? feature.GetValue("time");
            if (time is DateTime dt)
            {
                wptElem.Add(new XElement(GpxNs + "time", dt.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ")));
            }
            else if (time is string timeStr && !string.IsNullOrWhiteSpace(timeStr))
            {
                if (DateTime.TryParse(timeStr, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var parsedDt))
                {
                    wptElem.Add(new XElement(GpxNs + "time", parsedDt.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ")));
                }
            }

            object? name = feature.GetValue("Name") ?? feature.GetValue("name");
            if (name != null && !string.IsNullOrWhiteSpace(name.ToString()))
            {
                wptElem.Add(new XElement(GpxNs + "name", name.ToString()));
            }

            // 4. <desc>
            object? desc = feature.GetValue("Description") ?? feature.GetValue("desc") ?? feature.GetValue("description");
            if (desc != null && !string.IsNullOrWhiteSpace(desc.ToString()))
            {
                wptElem.Add(new XElement(GpxNs + "desc", desc.ToString()));
            }

            root.Add(wptElem);
        }

        /// <summary>
        /// Appends track metadata allowed by GPX 1.1 trkType (name and desc).
        /// Note: GPX 1.1 trkType does not allow a direct time child element.
        /// </summary>
        private static void AppendTrackMetadata(XElement trkElem, NtsFeature feature)
        {
            object? name = feature.GetValue("Name") ?? feature.GetValue("name");
            if (name != null && !string.IsNullOrWhiteSpace(name.ToString()))
            {
                trkElem.Add(new XElement(GpxNs + "name", name.ToString()));
            }

            object? desc = feature.GetValue("Description") ?? feature.GetValue("desc") ?? feature.GetValue("description");
            if (desc != null && !string.IsNullOrWhiteSpace(desc.ToString()))
            {
                trkElem.Add(new XElement(GpxNs + "desc", desc.ToString()));
            }
        }

        private static XElement CreateTrackSegment(Coordinate[] coordinates)
        {
            var trkSeg = new XElement(GpxNs + "trkseg");
            foreach (var coord in coordinates)
            {
                var ptElem = new XElement(GpxNs + "trkpt",
                    new XAttribute("lat", coord.Y.ToString("F8", CultureInfo.InvariantCulture)),
                    new XAttribute("lon", coord.X.ToString("F8", CultureInfo.InvariantCulture)));

                if (!double.IsNaN(coord.Z))
                {
                    ptElem.Add(new XElement(GpxNs + "ele", coord.Z.ToString("F3", CultureInfo.InvariantCulture)));
                }

                trkSeg.Add(ptElem);
            }
            return trkSeg;
        }

        private static Coordinate? ParsePointCoordinate(XElement elem)
        {
            var latAttr = elem.Attribute("lat")?.Value;
            var lonAttr = elem.Attribute("lon")?.Value;

            if (latAttr == null || lonAttr == null) return null;

            if (double.TryParse(latAttr, NumberStyles.Float, CultureInfo.InvariantCulture, out double lat) &&
                double.TryParse(lonAttr, NumberStyles.Float, CultureInfo.InvariantCulture, out double lon))
            {
                var eleElem = elem.Elements().FirstOrDefault(e => e.Name.LocalName == "ele");
                if (eleElem != null && double.TryParse(eleElem.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double ele))
                {
                    return new CoordinateZ(lon, lat, ele);
                }

                return new Coordinate(lon, lat);
            }

            return null;
        }

        private static Dictionary<string, object?> ExtractStandardAttributes(XElement element)
        {
            var attrs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

            var nameElem = element.Elements().FirstOrDefault(e => e.Name.LocalName == "name");
            if (nameElem != null && !string.IsNullOrWhiteSpace(nameElem.Value))
            {
                attrs["Name"] = nameElem.Value;
            }

            var descElem = element.Elements().FirstOrDefault(e => e.Name.LocalName == "desc");
            if (descElem != null && !string.IsNullOrWhiteSpace(descElem.Value))
            {
                attrs["Description"] = descElem.Value;
            }

            var timeElem = element.Elements().FirstOrDefault(e => e.Name.LocalName == "time");
            if (timeElem != null && !string.IsNullOrWhiteSpace(timeElem.Value))
            {
                if (DateTime.TryParse(timeElem.Value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var dt))
                {
                    attrs["Time"] = dt;
                }
                else
                {
                    attrs["Time"] = timeElem.Value;
                }
            }

            var eleElem = element.Elements().FirstOrDefault(e => e.Name.LocalName == "ele");
            if (eleElem != null && double.TryParse(eleElem.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double ele))
            {
                attrs["Elevation"] = ele;
            }

            return attrs;
        }

        private static void ValidateGeographicBounds(NtsLayer layer, string format)
        {
            var env = layer.Extents()?.InternalGeometry?.EnvelopeInternal;
            if (env == null || env.IsNull) return;

            if (env.MinX < -180.0 || env.MaxX > 180.0 || env.MinY < -90.0 || env.MaxY > 90.0)
            {
                throw new InvalidOperationException(
                    $"Cannot export layer '{layer.Name}' to {format} because it has no Coordinate Reference System (CRS) defined " +
                    $"and its coordinates fall outside valid WGS84 geographic limits (Longitude: [-180, 180], Latitude: [-90, 90]). " +
                    $"Detected bounds: [X: {env.MinX:F2}..{env.MaxX:F2}, Y: {env.MinY:F2}..{env.MaxY:F2}]. " +
                    "The data appears to use projected coordinates (e.g., UTM). Assign a CRS before exporting.");
            }
        }

        #endregion
    }
}