using System;
using DynamoNTS.Data;
using DynamoNTS.Geometry;
using DynamoNTS.Projections;
using DynamoNTS.Tests.Helpers;
using System.Collections.Generic;
using Xunit;

namespace DynamoNTS.Tests.Data
{
    [Collection("WarningCapture")]
    public class NtsLayerTests
    {
        private static NtsFeature FeatureWithProperties(double x, double y, Dictionary<string, object?> properties)
        {
            return TestGeometries.Feature(TestGeometries.Point(x, y), properties);
        }

        #region ByFeatures

        [Fact]
        public void ByFeatures_NullOrEmptyList_ThrowsArgumentException()
        {
            Assert.Throws<ArgumentException>(() => NtsLayer.ByFeatures(null!));
            Assert.Throws<ArgumentException>(() => NtsLayer.ByFeatures(new List<NtsFeature>()));
        }

        [Fact]
        public void ByFeatures_InfersSchemaFromFeatureAttributes()
        {
            var layer = TestGeometries.Layer("Test", null,
                FeatureWithProperties(0, 0, new Dictionary<string, object?> { ["Name"] = "A", ["N"] = 1 }),
                FeatureWithProperties(1, 1, new Dictionary<string, object?> { ["Name"] = "B", ["N"] = 2 }));

            Assert.Equal(2, layer.Schema.FieldCount);
            Assert.Equal(new[] { "Name", "N" }, layer.Schema.FieldNames.ToArray());
        }

        [Fact]
        public void ByFeatures_RespectsSchemaOverride()
        {
            var schema = NtsSchema.ByFields(new List<NtsField>
            {
                NtsField.ByNameAndType("Name", NtsFieldType.String),
                NtsField.ByNameAndType("Extra", NtsFieldType.Double)
            });

            var layer = NtsLayer.ByFeatures(
                new List<NtsFeature> { FeatureWithProperties(0, 0, new Dictionary<string, object?> { ["Name"] = "A" }) },
                "Test", null, schema);

            Assert.Same(schema, layer.Schema);
            Assert.Equal("A", layer.Features[0].GetValue("Name"));
            Assert.Null(layer.Features[0].GetValue("Extra"));
        }

        [Fact]
        public void ByFeatures_KeepsNameAndCoordinateSystem()
        {
            var layer = TestGeometries.Layer("Test", NtsCoordinateSystem.ByWgs84(),
                FeatureWithProperties(0, 0, new Dictionary<string, object?>()));

            Assert.Equal("Test", layer.Name);
            Assert.Equal(4326, layer.CoordinateSystem!.EPSG);
            Assert.Equal("none", layer.CrsSource);
        }

        [Fact]
        public void ByFeatures_KeepsFeaturesWithoutNullGeometries()
        {
            var layer = TestGeometries.Layer("Test", null,
                FeatureWithProperties(0, 0, new Dictionary<string, object?>()));

            Assert.Single(layer.Features);
            Assert.Equal(1, layer.Count);
        }

        #endregion

        #region ByGeometries

        [Fact]
        public void ByGeometries_NullOrEmptyCollection_ThrowsArgumentException()
        {
            Assert.Throws<ArgumentException>(() => NtsLayer.ByGeometries(null!));
            Assert.Throws<ArgumentException>(() => NtsLayer.ByGeometries(new List<NtsGeometry>()));
        }

        [Fact]
        public void ByGeometries_CreatesFidSchemaWithSequentialValues()
        {
            var geometries = new List<NtsGeometry>
            {
                TestGeometries.Point(0, 0),
                TestGeometries.Point(10, 10)
            };

            var layer = NtsLayer.ByGeometries(geometries, "Test", NtsCoordinateSystem.ByWgs84());

            Assert.Equal(new[] { "FID" }, layer.Schema.FieldNames.ToArray());
            Assert.Equal(new object?[] { 1, 2 }, layer.GetColumnValues("FID").ToArray());
            Assert.Equal(NtsGeometryType.Point, layer.GeometryType);
            Assert.Equal(4326, layer.CoordinateSystem!.EPSG);
            Assert.True(layer.IsHomogeneous);
        }

        [Fact]
        public void ByGeometries_SkipsNullEntriesKeepingInputIndexFid()
        {
            var geometries = new List<NtsGeometry?>
            {
                TestGeometries.Point(0, 0),
                null,
                TestGeometries.Point(10, 10)
            };

            var layer = NtsLayer.ByGeometries(geometries!, "Test");

            Assert.Equal(2, layer.Count);
            Assert.Equal(new object?[] { 1, 3 }, layer.GetColumnValues("FID").ToArray());
        }

        #endregion

        #region CreateEmpty

        [Fact]
        public void CreateEmpty_NullSchema_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => NtsLayer.CreateEmpty("Test", null!));
        }

        [Fact]
        public void CreateEmpty_HasNoFeaturesOrGeometryType()
        {
            var schema = NtsSchema.ByFields(new List<NtsField> { NtsField.ByNameAndType("Name", NtsFieldType.String) });

            var layer = NtsLayer.CreateEmpty("Test", schema, NtsCoordinateSystem.ByWgs84());

            Assert.Equal(0, layer.Count);
            Assert.Equal(NtsGeometryType.None, layer.GeometryType);
            Assert.False(layer.IsHomogeneous);
            Assert.Null(layer.Extents());
        }

        #endregion

        #region Geometry type detection

        [Fact]
        public void GeometryType_HomogeneousPolygon_IsDetected()
        {
            var layer = NtsLayer.ByGeometries(new List<NtsGeometry>
            {
                TestGeometries.Square(0, 0, 10)
            }, "Test");

            Assert.Equal(NtsGeometryType.Polygon, layer.GeometryType);
            Assert.True(layer.IsHomogeneous);
        }

        [Fact]
        public void GeometryType_DifferentDimensions_Mixed()
        {
            var layer = NtsLayer.ByGeometries(new List<NtsGeometry>
            {
                TestGeometries.Point(0, 0),
                TestGeometries.Square(0, 0, 10)
            }, "Test");

            Assert.Equal(NtsGeometryType.Mixed, layer.GeometryType);
            Assert.False(layer.IsHomogeneous);
        }

        [Fact]
        public void GeometryType_PointAndMultiPoint_PrefersMultiVariant()
        {
            var layer = NtsLayer.ByGeometries(new List<NtsGeometry>
            {
                TestGeometries.Point(0, 0),
                TestGeometries.MultiPoint(TestGeometries.Point(1, 1))
            }, "Test");

            Assert.Equal(NtsGeometryType.MultiPoint, layer.GeometryType);
        }

        #endregion

        #region Dimensionality

        [Fact]
        public void LayerDimension_ReflectsZOfFeatures()
        {
            var layer3D = NtsLayer.ByGeometries(new List<NtsGeometry> { TestGeometries.Point3D(1, 1, 5) }, "Test");
            var layer2D = NtsLayer.ByGeometries(new List<NtsGeometry> { TestGeometries.Point(1, 1) }, "Test");

            Assert.True(layer3D.Is3D);
            Assert.Equal(3, layer3D.CoordinateDimension);
            Assert.False(layer2D.Is3D);
            Assert.Equal(2, layer2D.CoordinateDimension);
        }

        #endregion

        #region Spatial queries

        [Fact]
        public void QueryIntersects_ReturnsOnlyIntersectingFeatures()
        {
            var layer = NtsLayer.ByGeometries(new List<NtsGeometry>
            {
                TestGeometries.Point(0, 0),
                TestGeometries.Point(10, 10)
            }, "Test");

            var matches = layer.QueryIntersects(TestGeometries.Square(0, 0, 5));

            Assert.Single(matches);
            Assert.Equal(0, Assert.IsType<NtsPoint>(matches[0].Geometry).X);
        }

        [Fact]
        public void QueryIntersects_NullOrEmptySearch_ReturnsEmptyList()
        {
            var layer = NtsLayer.ByGeometries(
                new List<NtsGeometry> { TestGeometries.Point(0, 0) }, "Test");

            Assert.Empty(layer.QueryIntersects(null!));
        }

        [Fact]
        public void QueryIntersects_InvalidGeometry_DoesNotBreakTheGraph()
        {
            var bowtie = NtsPolygon.ByRings(TestGeometries.Line(
                0, 0,
                10, 10,
                10, 0,
                0, 10,
                0, 0));

            var layer = NtsLayer.ByGeometries(new List<NtsGeometry> { bowtie }, "Test");

            var matches = layer.QueryIntersects(TestGeometries.Square(0, 0, 5));

            Assert.Single(matches);
        }

        #endregion

        #region Filtering

        [Fact]
        public void FilterByGeometryType_KeepsOnlyRequestedTypeAndRenamesLayer()
        {
            var layer = NtsLayer.ByGeometries(new List<NtsGeometry>
            {
                TestGeometries.Point(0, 0),
                TestGeometries.Square(0, 0, 10)
            }, "Test");

            var filtered = layer.FilterByGeometryType(NtsGeometryType.Polygon);

            Assert.Equal("Test_Polygon", filtered.Name);
            Assert.Single(filtered.Features);
            Assert.Equal(NtsGeometryType.Polygon, filtered.GeometryType);
        }

        [Fact]
        public void Where_Equal_MatchesTypedValues()
        {
            var layer = TestGeometries.Layer("Test", null,
                FeatureWithProperties(0, 0, new Dictionary<string, object?> { ["Cat"] = "X" }),
                FeatureWithProperties(1, 1, new Dictionary<string, object?> { ["Cat"] = "Y" }));

            var filtered = layer.Where("Cat", NtsFilterOperator.Equal, "X");

            Assert.Equal("Test_Where", filtered.Name);
            Assert.Single(filtered.Features);
        }

        [Fact]
        public void Where_Equal_CoercesTargetToFieldType()
        {
            var layer = TestGeometries.Layer("Test", null,
                FeatureWithProperties(0, 0, new Dictionary<string, object?> { ["N"] = 10 }),
                FeatureWithProperties(1, 1, new Dictionary<string, object?> { ["N"] = 20 }));

            var filtered = layer.Where("N", NtsFilterOperator.Equal, "10");

            Assert.Single(filtered.Features);
            Assert.Equal(10, filtered.Features[0].GetValue("N"));
        }

        [Fact]
        public void Where_Equal_ComparesNumbersWithinTolerance()
        {
            var layer = TestGeometries.Layer("Test", null,
                FeatureWithProperties(0, 0, new Dictionary<string, object?> { ["F"] = 1.0 }),
                FeatureWithProperties(1, 1, new Dictionary<string, object?> { ["F"] = 1.0000000001 }));

            var filtered = layer.Where("F", NtsFilterOperator.Equal, 1.0);

            Assert.Equal(2, filtered.Count);
        }

        [Fact]
        public void Where_BlankFieldName_ThrowsArgumentException()
        {
            var layer = TestGeometries.Layer("Test", null,
                FeatureWithProperties(0, 0, new Dictionary<string, object?>()));

            Assert.Throws<ArgumentException>(() => layer.Where("  ", NtsFilterOperator.Equal, "X"));
        }

        [Fact]
        public void Force2D_ClearsZAndSuffixesLayerName()
        {
            var layer = NtsLayer.ByGeometries(
                new List<NtsGeometry> { TestGeometries.Point3D(1, 2, 3) }, "Test");

            var flat = layer.Force2D();

            Assert.Equal("Test_2D", flat.Name);
            Assert.False(flat.Is3D);
            var point = Assert.IsType<NtsPoint>(flat.Geometries[0]);
            Assert.Equal(1, point.X);
            Assert.Equal(2, point.Y);
        }

        #endregion

        #region Schema migration

        [Fact]
        public void WithSchema_DropsRemovedFieldsAndKeepsMatchingOnes()
        {
            var layer = TestGeometries.Layer("Test", null,
                FeatureWithProperties(0, 0, new Dictionary<string, object?> { ["Name"] = "A", ["N"] = 10 }));

            var migrated = layer.WithSchema(NtsSchema.ByFields(new List<NtsField>
            {
                NtsField.ByNameAndType("Name", NtsFieldType.String)
            }));

            Assert.Equal(new[] { "Name" }, migrated.Schema.FieldNames.ToArray());
            Assert.Equal("A", migrated.Features[0].GetValue("Name"));
            Assert.Equal("Test", migrated.Name);
        }

        [Fact]
        public void WithSchema_AddsMissingFieldsAsNull()
        {
            var created = NtsLayer.ByGeometries(new List<NtsGeometry> { TestGeometries.Point(0, 0) }, "Test");

            var migrated = created.WithSchema(NtsSchema.ByFields(new List<NtsField>
            {
                NtsField.ByNameAndType("Name", NtsFieldType.String)
            }));

            Assert.Equal("Name", migrated.Schema.FieldNames[0]);
            Assert.Null(migrated.Features[0].GetValue("Name"));
        }

        [Fact]
        public void WithSchema_NullSchema_ThrowsArgumentNullException()
        {
            var layer = NtsLayer.ByGeometries(new List<NtsGeometry> { TestGeometries.Point(0, 0) }, "Test");

            Assert.Throws<ArgumentNullException>(() => layer.WithSchema(null!));
        }

        #endregion

        #region Coordinate systems

        [Fact]
        public void WithCoordinateSystem_AssignsCrsWithoutChangingCoordinates()
        {
            var layer = NtsLayer.ByGeometries(new List<NtsGeometry> { TestGeometries.Point(1, 2) }, "Test");

            var updated = layer.WithCoordinateSystem(NtsCoordinateSystem.ByWebMercator());

            Assert.Equal(3857, updated.CoordinateSystem!.EPSG);
            var point = Assert.IsType<NtsPoint>(updated.Geometries[0]);
            Assert.Equal(1, point.X);
            Assert.Equal(2, point.Y);
        }

        [Fact]
        public void WithCoordinateSystem_Null_ThrowsArgumentNullException()
        {
            var layer = NtsLayer.ByGeometries(new List<NtsGeometry> { TestGeometries.Point(0, 0) }, "Test");

            Assert.Throws<ArgumentNullException>(() => layer.WithCoordinateSystem(null!));
        }

        [Fact]
        public void Reproject_LayerWithoutCrs_ThrowsInvalidOperationException()
        {
            var layer = NtsLayer.ByGeometries(new List<NtsGeometry> { TestGeometries.Point(0, 0) }, "Test");

            var exception = Assert.Throws<InvalidOperationException>(() => layer.Reproject(null!));

            Assert.Contains("undefined Coordinate Reference System", exception.Message);
        }

        [Fact]
        public void Reproject_NullTarget_ThrowsArgumentNullException()
        {
            var layer = NtsLayer.ByGeometries(
                new List<NtsGeometry> { TestGeometries.Point(0, 0) }, "Test",
                NtsCoordinateSystem.ByWgs84());

            Assert.Throws<ArgumentNullException>(() => layer.Reproject(null!));
        }

        [Fact]
        public void Reproject_TransformsCoordinatesAndMarksCrsSource()
        {
            var layer = NtsLayer.ByGeometries(
                new List<NtsGeometry> { TestGeometries.Point(15, -33) }, "Test",
                NtsCoordinateSystem.ByWgs84());

            var reprojected = layer.Reproject(NtsCoordinateSystem.ByEPSG(32733));

            Assert.Equal(32733, reprojected.CoordinateSystem!.EPSG);
            Assert.Equal("reprojected", reprojected.CrsSource);
            var point = Assert.IsType<NtsPoint>(reprojected.Geometries[0]);
            Assert.Equal(500000.0, point.X, 3);
            Assert.Equal(6348713.056, point.Y, 3);
        }

        [Fact]
        public void Reproject_EquivalentCrs_ClonesWithoutChangingCoordinates()
        {
            var layer = NtsLayer.ByGeometries(
                new List<NtsGeometry> { TestGeometries.Point(1, 2) }, "Test",
                NtsCoordinateSystem.ByWgs84());

            var reprojected = layer.Reproject(NtsCoordinateSystem.ByEPSG(4326));

            Assert.Equal("reprojected", reprojected.CrsSource);
            var point = Assert.IsType<NtsPoint>(reprojected.Geometries[0]);
            Assert.Equal(1, point.X);
            Assert.Equal(2, point.Y);
        }

        #endregion

        #region Feature management

        [Fact]
        public void AddFeatures_NullOrEmpty_ReturnsSameInstance()
        {
            var layer = NtsLayer.ByGeometries(new List<NtsGeometry> { TestGeometries.Point(0, 0) }, "Test");

            Assert.Same(layer, layer.AddFeatures(null!));
            Assert.Same(layer, layer.AddFeatures(new List<NtsFeature>()));
        }

        [Fact]
        public void AddFeatures_AppendsFeaturesInNewLayer()
        {
            var layer = NtsLayer.ByGeometries(
                new List<NtsGeometry> { TestGeometries.Point(0, 0) }, "Test");

            var combined = layer.AddFeatures(new List<NtsFeature>
            {
                TestGeometries.Feature(TestGeometries.Point(5, 5), new Dictionary<string, object?>())
            });

            Assert.Equal(2, combined.Count);
            Assert.NotSame(layer, combined);
        }

        #endregion

        #region Reporting

        [Fact]
        public void Extents_ReturnsEnvelopePolygonOfAllFeatures()
        {
            var layer = NtsLayer.ByGeometries(new List<NtsGeometry>
            {
                TestGeometries.Point(0, 0),
                TestGeometries.Point(10, 10)
            }, "Test");

            var extents = Assert.IsType<NtsPolygon>(layer.Extents());

            Assert.True(extents.Area > 99);
        }

        [Fact]
        public void ExtentsNumbers_ReturnsTheFourBoundsAsNumbers()
        {
            var layer = NtsLayer.ByGeometries(new List<NtsGeometry>
            {
                TestGeometries.Point(-3, 4),
                TestGeometries.Point(11, 20)
            }, "Test");

            var bounds = layer.ExtentsNumbers();

            Assert.Equal(4, bounds.Length);
            Assert.Equal(-3.0, bounds[0]);
            Assert.Equal(4.0, bounds[1]);
            Assert.Equal(11.0, bounds[2]);
            Assert.Equal(20.0, bounds[3]);
        }

        [Fact]
        public void ExtentsNumbers_EmptyLayer_ReturnsNullsAndWarns()
        {
            var layer = NtsLayer.CreateEmpty("Test", NtsSchema.Empty());

            using var capture = new WarningCapture();
            var bounds = layer.ExtentsNumbers();

            Assert.Equal(new double?[] { null, null, null, null }, bounds);
            Assert.NotEmpty(capture.Messages);
        }

        [Fact]
        public void ByFeatures_SkippedFeatures_RaiseWarning()
        {
            using var capture = new WarningCapture();

            NtsLayer.ByFeatures(new List<NtsFeature> { null! }, "Test");

            Assert.NotEmpty(capture.Messages);
        }

        [Fact]
        public void SpatialSummary_ReportsFullMetadata()
        {
            var layer = NtsLayer.ByGeometries(
                new List<NtsGeometry> { TestGeometries.Point(0, 0) }, "Test",
                NtsCoordinateSystem.ByWgs84());

            var summary = layer.SpatialSummary();

            Assert.Equal("Test", summary["Name"]);
            Assert.Equal(1, summary["FeatureCount"]);
            Assert.Equal("Point", summary["GeometryType"]);
            Assert.True((bool)summary["IsHomogeneous"]!);
            Assert.Equal(4326, summary["EPSG"]);
            Assert.Equal("WGS 84", summary["CRS"]);
            Assert.Equal(1, summary["FieldCount"]);
            Assert.Equal(0.0, summary["XMin"]);
            Assert.Equal(0.0, summary["YMin"]);
        }

        [Fact]
        public void SpatialSummary_UndefinedCrs_ReportsZeroEpsg()
        {
            var layer = NtsLayer.ByGeometries(
                new List<NtsGeometry> { TestGeometries.Point(0, 0) }, "Test");

            var summary = layer.SpatialSummary();

            Assert.Equal(0, summary["EPSG"]);
            Assert.Equal("Undefined", summary["CRS"]);
        }

        [Fact]
        public void GetColumnValues_ReturnsOneValuePerFeature()
        {
            var layer = TestGeometries.Layer("Test", null,
                FeatureWithProperties(0, 0, new Dictionary<string, object?> { ["Name"] = "A" }),
                FeatureWithProperties(1, 1, new Dictionary<string, object?> { ["Name"] = "B" }),
                FeatureWithProperties(2, 2, new Dictionary<string, object?>()));

            var values = layer.GetColumnValues("Name");

            Assert.Equal(new object?[] { "A", "B", null }, values.ToArray());
        }

        [Fact]
        public void GetColumnValues_BlankFieldName_ThrowsArgumentException()
        {
            var layer = NtsLayer.ByGeometries(new List<NtsGeometry> { TestGeometries.Point(0, 0) }, "Test");

            Assert.Throws<ArgumentException>(() => layer.GetColumnValues(""));
        }

        [Fact]
        public void ToDictionaries_ReturnsOneDictionaryPerFeature()
        {
            var layer = TestGeometries.Layer("Test", null,
                FeatureWithProperties(0, 0, new Dictionary<string, object?> { ["Name"] = "A" }),
                FeatureWithProperties(1, 1, new Dictionary<string, object?>()));

            var dictionaries = layer.ToDictionaries();

            Assert.Equal(2, dictionaries.Count);
            Assert.Equal("A", dictionaries[0]["Name"]);
        }

        [Fact]
        public void ToString_FormatsLayerSummary()
        {
            var layer = NtsLayer.ByGeometries(
                new List<NtsGeometry> { TestGeometries.Point(0, 0), TestGeometries.Point(1, 1) }, "Test",
                NtsCoordinateSystem.ByWgs84());

            Assert.Equal(
                "NtsLayer(Name='Test', Features=2, Type=Point, Dim=2D, Fields=1, CRS=EPSG:4326)",
                layer.ToString());
        }

        #endregion
    }
}
