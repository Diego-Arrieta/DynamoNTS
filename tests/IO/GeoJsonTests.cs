using DynamoGIS.Data;
using DynamoGIS.Geometry;
using DynamoGIS.Projections;
using DynamoGIS.IO;
using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace DynamoGIS.Tests.IO
{
    public class GeoJsonTests
    {
        private const string PointJson = "{\"type\":\"Point\",\"coordinates\":[1,2]}";

        #region FromGeometry

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void FromGeometry_BlankInput_ThrowsArgumentException(string? json)
        {
            Assert.Throws<ArgumentException>(() => GeoJSON.FromGeometry(json!));
        }

        [Fact]
        public void FromGeometry_PointObject_ParsesCoordinates()
        {
            var geometry = GeoJSON.FromGeometry(PointJson);

            var point = Assert.IsType<NtsPoint>(geometry);
            Assert.Equal(1, point.X);
            Assert.Equal(2, point.Y);
        }

        [Fact]
        public void FromGeometry_MalformedJson_ThrowsJsonException()
        {
            Assert.ThrowsAny<Newtonsoft.Json.JsonException>(() => GeoJSON.FromGeometry("not json"));
        }

        [Fact]
        public void Parse_DoesNotModifySharedGeoJsonSerializerDimension()
        {
            int before = NetTopologySuite.IO.GeoJsonSerializer.Dimension;

            var geometry = GeoJSON.FromGeometry("{\"type\":\"Point\",\"coordinates\":[1,2,3]}");
            var point = Assert.IsType<NtsPoint>(geometry);
            Assert.True(point.HasZ);
            Assert.Equal(3, point.Z);
            Assert.Equal(before, NetTopologySuite.IO.GeoJsonSerializer.Dimension);

            var layerResult = GeoJSON.Read("{\"type\":\"FeatureCollection\",\"features\":[{\"type\":\"Feature\",\"properties\":{\"Name\":\"A\"},\"geometry\":{\"type\":\"Point\",\"coordinates\":[1,2,3]}}]}");
            var layer = Assert.IsType<NtsLayer>(layerResult["layer"]);
            Assert.Equal(3, Assert.IsType<NtsPoint>(layer.Geometries[0]).Z);
            Assert.Equal(before, NetTopologySuite.IO.GeoJsonSerializer.Dimension);
        }

        #endregion

        #region ToGeometry

        [Fact]
        public void ToGeometry_NullGeometry_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => GeoJSON.ToGeometry(null!));
        }

        [Fact]
        public void ToGeometry_Point2D_SerializesCoordinates()
        {
            var json = GeoJSON.ToGeometry(NtsPoint.ByCoordinates(1, 2));

            Assert.Equal("{\"type\":\"Point\",\"coordinates\":[1.0,2.0]}", json);
        }

        [Fact]
        public void ToGeometry_Point3D_WritesElevation()
        {
            var json = GeoJSON.ToGeometry(NtsPoint.ByCoordinatesXYZ(1, 2, 3));

            Assert.Equal("{\"type\":\"Point\",\"coordinates\":[1.0,2.0,3.0]}", json);
        }

        #endregion

        #region Round trip

        [Fact]
        public void GeoJson_RoundTrip_PreservesCoordinates()
        {
            var geometry = GeoJSON.FromGeometry(GeoJSON.ToGeometry(NtsPoint.ByCoordinates(1, 2)));

            var point = Assert.IsType<NtsPoint>(geometry);
            Assert.Equal(1, point.X);
            Assert.Equal(2, point.Y);
            Assert.Equal(0, point.Z);
        }

        [Fact]
        public void FromGeometry_CoordinatesWithZ_PreservesElevation()
        {
            var geometry = GeoJSON.FromGeometry("{\"type\":\"Point\",\"coordinates\":[1,2,3]}");

            var point = Assert.IsType<NtsPoint>(geometry);
            Assert.True(point.HasZ);
            Assert.Equal(3, point.Z);
        }

        [Fact]
        public void GeoJson_RoundTrip_PreservesElevation()
        {
            var geometry = GeoJSON.FromGeometry(GeoJSON.ToGeometry(NtsPoint.ByCoordinatesXYZ(1, 2, 3)));

            var point = Assert.IsType<NtsPoint>(geometry);
            Assert.True(point.HasZ);
            Assert.Equal(3, point.Z);
        }

        [Fact]
        public void Layer_RoundTrip_PreservesElevation()
        {
            var layer = NtsLayer.ByGeometries(new List<NtsGeometry> { NtsPoint.ByCoordinatesXYZ(1, 2, 3) }, "Test", NtsCoordinateSystem.ByWgs84());
            string path = Path.Combine(Path.GetTempPath(), $"dynamont_z_{Guid.NewGuid():N}.geojson");

            try
            {
                var writeResult = GeoJSON.Write(layer, path);
                Assert.True((bool)writeResult["success"]);
                var readResult = GeoJSON.Read(path);
                var reread = Assert.IsType<NtsLayer>(readResult["layer"]);

                Assert.True(reread.Is3D);
                Assert.Equal(3, Assert.IsType<NtsPoint>(reread.Geometries[0]).Z);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void FromGeometry_CoordinatesWithoutZ_RemainsPlanar()
        {
            var geometry = GeoJSON.FromGeometry(PointJson);

            Assert.False(geometry!.HasZ);
        }

        #endregion
    }
}
