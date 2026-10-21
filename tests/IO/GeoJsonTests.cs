using DynamoNTS.Geometry;
using DynamoNTS.IO;
using System;
using Xunit;

namespace DynamoNTS.Tests.IO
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
            Assert.ThrowsAny<Exception>(() => GeoJSON.FromGeometry("not json"));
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
        public void ToGeometry_Point3D_WritesPlanarCoordinates()
        {
            var json = GeoJSON.ToGeometry(NtsPoint.ByCoordinatesXYZ(1, 2, 3));

            Assert.Equal("{\"type\":\"Point\",\"coordinates\":[1.0,2.0]}", json);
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
        public void FromGeometry_CoordinatesWithZ_ProducesPlanarPoint()
        {
            var geometry = GeoJSON.FromGeometry("{\"type\":\"Point\",\"coordinates\":[1,2,3]}");

            var point = Assert.IsType<NtsPoint>(geometry);
            Assert.Equal(1, point.X);
            Assert.Equal(2, point.Y);
            Assert.Equal(0, point.Z);
        }

        #endregion
    }
}
