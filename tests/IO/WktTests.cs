using DynamoGIS.Geometry;
using DynamoGIS.IO;
using System;
using Xunit;

namespace DynamoGIS.Tests.IO
{
    public class WktTests
    {
        #region FromText

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void FromText_BlankInput_ThrowsArgumentException(string? wkt)
        {
            Assert.Throws<ArgumentException>(() => WKT.FromText(wkt!));
        }

        [Fact]
        public void FromText_Point2D_ParsesCoordinates()
        {
            var geometry = WKT.FromText("POINT (1 2)");

            var point = Assert.IsType<NtsPoint>(geometry);
            Assert.Equal(1, point.X);
            Assert.Equal(2, point.Y);
            Assert.False(point.HasZ);
        }

        [Fact]
        public void FromText_PointZ_ParsesElevation()
        {
            var geometry = WKT.FromText("POINT Z (1 2 3)");

            var point = Assert.IsType<NtsPoint>(geometry);
            Assert.True(point.HasZ);
            Assert.Equal(3, point.Z);
        }

        [Fact]
        public void FromText_LineString_AllowsMultipleVertices()
        {
            var geometry = WKT.FromText("LINESTRING (0 0, 3 4)");

            Assert.IsType<NtsLineString>(geometry);
        }

        [Fact]
        public void FromText_Polygon_ParsesClosedRing()
        {
            var geometry = WKT.FromText("POLYGON ((0 0, 10 0, 10 10, 0 10, 0 0))");

            Assert.IsType<NtsPolygon>(geometry);
        }

        [Fact]
        public void FromText_EmptyPoint_ReturnsNull()
        {
            Assert.Null(WKT.FromText("POINT EMPTY"));
        }

        [Fact]
        public void FromText_MalformedWkt_ThrowsParseException()
        {
            Assert.ThrowsAny<Exception>(() => WKT.FromText("NOT A WKT"));
        }

        #endregion

        #region ToText

        [Fact]
        public void ToText_NullGeometry_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => WKT.ToText(null!));
        }

        [Fact]
        public void ToText_Point2D_UsesTwoDimensions()
        {
            var text = WKT.ToText(TestWktPoint(1, 2));

            Assert.Equal("POINT (1 2)", text);
        }

        [Fact]
        public void ToText_Point3D_UsesZDimensions()
        {
            var text = WKT.ToText(TestWktPointZ(1, 2, 3));

            Assert.Equal("POINT Z(1 2 3)", text);
        }

        #endregion

        #region Round trip

        [Fact]
        public void Wkt_RoundTrip_PreservesGeometry()
        {
            var original = WKT.FromText("POLYGON ((0 0, 10 0, 10 10, 0 10, 0 0))");

            var cycled = WKT.FromText(WKT.ToText(original!));

            Assert.Equal(
                WKB.ToHex(original!),
                WKB.ToHex(cycled!));
        }

        private static NtsPoint TestWktPoint(double x, double y)
        {
            return NtsPoint.ByCoordinates(x, y);
        }

        private static NtsPoint TestWktPointZ(double x, double y, double z)
        {
            return NtsPoint.ByCoordinatesXYZ(x, y, z);
        }

        #endregion
    }
}
