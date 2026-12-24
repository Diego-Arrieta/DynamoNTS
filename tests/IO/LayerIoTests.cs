using DynamoNTS.Data;
using DynamoNTS.Geometry;
using DynamoNTS.IO;
using DynamoNTS.Projections;
using DynamoNTS.Tests.Helpers;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace DynamoNTS.Tests.IO
{
    [Collection("WarningCapture")]
    public class LayerIoTests : IDisposable
    {
        private readonly string _tempDir;

        public LayerIoTests()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), $"dynamonts_io_{Guid.NewGuid():N}");
            Directory.CreateDirectory(_tempDir);
        }

        public void Dispose()
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, true);
        }

        [Fact]
        public void Shapefile_WriteAndRead_ReportsFilesFieldMapEncodingAndOverwrite()
        {
            var layer = NtsLayer.ByTable(
                new[] { "X", "Y", "VeryLongColumnName", "Label" },
                new object?[][]
                {
                    new object?[] { 500000.0, 8600000.0, 42, "Alpha" },
                    new object?[] { 500100.0, 8600100.0, 99, "Beta" }
                },
                "Sites",
                NtsCoordinateSystem.ByWgs84Utm(18, false));

            string shpPath = Path.Combine(_tempDir, "sites.shp");

            var writeResult = Shapefile.Write(layer, shpPath, overwrite: false, encoding: NtsTextEncoding.ISO88591);
            Assert.True((bool)writeResult["success"]);

            var files = (List<string>)writeResult["files"];
            Assert.Contains(files, f => f.EndsWith(".shp", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(files, f => f.EndsWith(".dbf", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(files, f => f.EndsWith(".prj", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(files, f => f.EndsWith(".cpg", StringComparison.OrdinalIgnoreCase));
            Assert.Equal("ISO-8859-1", File.ReadAllText(Path.ChangeExtension(shpPath, ".cpg")));

            var fieldMap = (Dictionary<string, string>)writeResult["fieldMap"];
            Assert.True(fieldMap.ContainsKey("VeryLongColumnName"));

            var overwriteEx = Assert.Throws<IOException>(() => Shapefile.Write(layer, shpPath, overwrite: false));
            Assert.Contains("overwrite", overwriteEx.Message, StringComparison.OrdinalIgnoreCase);

            var readResult = Shapefile.Read(shpPath, assumeCrs: NtsCoordinateSystem.ByWgs84());
            var loaded = Assert.IsType<NtsLayer>(readResult["layer"]);
            var report = (Dictionary<string, object>)readResult["report"];

            Assert.Equal(2, loaded.Count);
            Assert.Equal("prj", report["crsSource"]);
            Assert.Equal(2, report["featureCount"]);
            Assert.Equal(0, report["skippedCount"]);
            Assert.NotEmpty((List<string>)report["info"]);
            Assert.Empty((List<string>)report["warnings"]);

            var noCrsLayer = NtsLayer.ByGeometries(new List<NtsGeometry> { NtsPoint.ByCoordinates(1, 2) }, "Plain");
            var overwriteRes = Shapefile.Write(noCrsLayer, shpPath, overwrite: true, encoding: NtsTextEncoding.ASCII);
            Assert.True((bool)overwriteRes["success"]);
            Assert.Equal("ASCII", File.ReadAllText(Path.ChangeExtension(shpPath, ".cpg")));
            Assert.False(File.Exists(Path.ChangeExtension(shpPath, ".prj")));

            var assumedRead = Shapefile.Read(shpPath, assumeCrs: NtsCoordinateSystem.ByWgs84());
            var assumedReport = (Dictionary<string, object>)assumedRead["report"];
            Assert.Equal("assumed", assumedReport["crsSource"]);
        }

        [Fact]
        public void GeoJSON_OverwriteAssumeCrsAndReport_WorkAsSpecified()
        {
            string path = Path.Combine(_tempDir, "pts.geojson");
            var layer = NtsLayer.ByTable(
                new[] { "X", "Y", "Name" },
                new object?[][] { new object?[] { -77.0, -12.0, "Lima" } },
                "Cities",
                NtsCoordinateSystem.ByWgs84());

            var writeRes = GeoJSON.Write(layer, path);
            Assert.True((bool)writeRes["success"]);
            Assert.Single((List<string>)writeRes["files"]);
            Assert.Throws<IOException>(() => GeoJSON.Write(layer, path, overwrite: false));

            var readRes = GeoJSON.Read(path, assumeCrs: NtsCoordinateSystem.ByWebMercator());
            var loaded = Assert.IsType<NtsLayer>(readRes["layer"]);
            var report = (Dictionary<string, object>)readRes["report"];

            Assert.Equal(1, loaded.Count);
            Assert.Equal("assumed", report["crsSource"]);
            Assert.Equal(3857, loaded.CoordinateSystem!.EPSG);
        }

        [Fact]
        public void KmlAndGpx_WriteReadReportsAndAssumeCrsInfo_WorkAsSpecified()
        {
            var layer = NtsLayer.ByTable(
                new[] { "X", "Y", "Name" },
                new object?[][] { new object?[] { -77.04, -12.04, "Plaza" } },
                "Points",
                NtsCoordinateSystem.ByWgs84());

            string kmlPath = Path.Combine(_tempDir, "points.kml");
            string gpxPath = Path.Combine(_tempDir, "points.gpx");

            Assert.True((bool)KML.Write(layer, kmlPath)["success"]);
            Assert.Throws<IOException>(() => KML.Write(layer, kmlPath, overwrite: false));
            using (var warnings = new WarningCapture())
            {
                var kmlRead = KML.Read(kmlPath, assumeCrs: NtsCoordinateSystem.ByWebMercator());
                var kmlReport = (Dictionary<string, object>)kmlRead["report"];
                Assert.Equal(1, kmlReport["featureCount"]);
                Assert.Equal("embedded", kmlReport["crsSource"]);
                Assert.NotEmpty((List<string>)kmlReport["info"]);
                Assert.Empty(warnings.Messages);
            }

            Assert.True((bool)GPX.Write(layer, gpxPath)["success"]);
            Assert.Throws<IOException>(() => GPX.Write(layer, gpxPath, overwrite: false));
            using (var warnings = new WarningCapture())
            {
                var gpxRead = GPX.Read(gpxPath, assumeCrs: NtsCoordinateSystem.ByWebMercator());
                var gpxReport = (Dictionary<string, object>)gpxRead["report"];
                Assert.Equal(1, gpxReport["featureCount"]);
                Assert.Equal("embedded", gpxReport["crsSource"]);
                Assert.NotEmpty((List<string>)gpxReport["info"]);
                Assert.Empty(warnings.Messages);
            }
        }

        [Fact]
        public void EndToEnd_LayerOnlyWorkflow_CompletesWithoutSchemaOrRecord()
        {
            var imported = NtsLayer.ByTable(
                new[] { "X", "Y", "Category", "Value" },
                new object?[][]
                {
                    new object?[] { 0, 0, "A", 10 },
                    new object?[] { 1, 1, "B", 50 },
                    new object?[] { 2, 2, "A", 30 }
                },
                "Raw",
                NtsCoordinateSystem.ByWgs84());

            var filtered = imported.Where("Value", NtsFilterOperator.GreaterOrEqual, 20);
            var enriched = filtered.WithColumn("Tier", new object?[] { "High", "Mid" });
            var sorted = enriched.SortBy("Value", ascending: false);

            string shpPath = Path.Combine(_tempDir, "e2e.shp");
            var writeRes = Shapefile.Write(sorted, shpPath, overwrite: true);
            Assert.True((bool)writeRes["success"]);

            var readLayer = (NtsLayer)Shapefile.Read(shpPath)["layer"];
            var table = readLayer.ToTable();
            var rows = (List<List<object?>>)table["rows"];

            Assert.Equal(2, rows.Count);
            Assert.Equal("High", readLayer.GetColumnValues("Tier").First());
        }
    }
}
