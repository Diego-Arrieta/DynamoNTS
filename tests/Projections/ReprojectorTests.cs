using System;
using DynamoGIS.Data;
using DynamoGIS.Geometry;
using DynamoGIS.Projections;
using System.Collections.Generic;
using Xunit;
using static DynamoGIS.Tests.Helpers.TestGeometries;

namespace DynamoGIS.Tests.Projections
{
    public class ReprojectorTests
    {
        private static NtsCoordinateSystem Utm33S()
        {
            return NtsCoordinateSystem.ByEPSG(32733);
        }

        #region TransformPoint

        [Fact]
        public void TransformPoint_Wgs84ToUtm33S_MatchesKnownEastingNorthing()
        {
            var result = Reprojector.TransformPoint(15, -33, NtsCoordinateSystem.ByWgs84(), Utm33S());

            Assert.Equal(2, result.Length);
            Assert.Equal(500000.0, result[0], 3);
            Assert.Equal(6348713.056, result[1], 3);
        }

        [Fact]
        public void TransformPoint_EquivalentCrs_IsIdentity()
        {
            var result = Reprojector.TransformPoint(15, -33, NtsCoordinateSystem.ByWgs84(), NtsCoordinateSystem.ByEPSG(4326));

            Assert.Equal(15, result[0], 9);
            Assert.Equal(-33, result[1], 9);
        }

        [Fact]
        public void TransformPoint_NullSource_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(
                () => Reprojector.TransformPoint(15, -33, null!, Utm33S()));
        }

        [Fact]
        public void TransformPoint_NullTarget_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(
                () => Reprojector.TransformPoint(15, -33, NtsCoordinateSystem.ByWgs84(), null!));
        }

        [Fact]
        public void TransformPoint_RoundTripThroughUtm33S_RestoresCoordinates()
        {
            var projected = Reprojector.TransformPoint(15, -33, NtsCoordinateSystem.ByWgs84(), Utm33S());
            var restored = Reprojector.TransformPoint(projected[0], projected[1], Utm33S(), NtsCoordinateSystem.ByWgs84());

            Assert.Equal(15, restored[0], 4);
            Assert.Equal(-33, restored[1], 4);
        }

        #endregion

        #region TransformPoint3D

        [Fact]
        public void TransformPoint3D_Wgs84ToUtm33S_PassesZThrough()
        {
            var result = Reprojector.TransformPoint3D(15, -33, 100, NtsCoordinateSystem.ByWgs84(), Utm33S());

            Assert.Equal(3, result.Length);
            Assert.Equal(500000.0, result[0], 3);
            Assert.Equal(6348713.056, result[1], 3);
            Assert.Equal(100, result[2], 9);
        }

        [Fact]
        public void TransformPoint3D_EquivalentCrs_IsIdentity()
        {
            var result = Reprojector.TransformPoint3D(15, -33, 100, NtsCoordinateSystem.ByWgs84(), NtsCoordinateSystem.ByEPSG(4326));

            Assert.Equal(15, result[0], 9);
            Assert.Equal(-33, result[1], 9);
            Assert.Equal(100, result[2], 9);
        }

        [Fact]
        public void TransformPoint3D_NullSource_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(
                () => Reprojector.TransformPoint3D(15, -33, 100, null!, Utm33S()));
        }

        #endregion

        #region TransformGeometry

        [Fact]
        public void TransformGeometry_EquivalentCrs_KeepsCoordinates()
        {
            var geometry = Reprojector.TransformGeometry(Point(10, 20), NtsCoordinateSystem.ByWgs84(), NtsCoordinateSystem.ByEPSG(4326));

            var point = Assert.IsType<NtsPoint>(geometry);
            Assert.Equal(10, point.X, 9);
            Assert.Equal(20, point.Y, 9);
            Assert.False(point.HasZ);
        }

        [Fact]
        public void TransformGeometry_Wgs84ToUtm33S_ChangesCoordinates()
        {
            var geometry = Reprojector.TransformGeometry(Point(15, -33), NtsCoordinateSystem.ByWgs84(), Utm33S());

            var point = Assert.IsType<NtsPoint>(geometry!);
            Assert.Equal(500000.0, point.X, 3);
            Assert.Equal(6348713.056, point.Y, 3);
        }

        [Fact]
        public void TransformGeometry_NullGeometry_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(
                () => Reprojector.TransformGeometry(null!, NtsCoordinateSystem.ByWgs84(), Utm33S()));
        }

        [Fact]
        public void TransformGeometry_NullSource_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(
                () => Reprojector.TransformGeometry(Point(0, 0), null!, Utm33S()));
        }

        [Fact]
        public void TransformGeometry_NullTarget_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(
                () => Reprojector.TransformGeometry(Point(0, 0), NtsCoordinateSystem.ByWgs84(), null!));
        }

        #endregion

        #region TransformFeature

        [Fact]
        public void TransformFeature_PreservesAttributesWhileReprojecting()
        {
            var feature = Feature(Point(15, -33), new Dictionary<string, object?> { ["Name"] = "A" });

            var transformed = Reprojector.TransformFeature(feature, NtsCoordinateSystem.ByWgs84(), Utm33S());

            Assert.Equal("A", transformed.GetValue("Name"));
            var point = Assert.IsType<NtsPoint>(transformed.Geometry);
            Assert.Equal(500000.0, point.X, 3);
            Assert.Equal(6348713.056, point.Y, 3);
        }

        [Fact]
        public void TransformFeature_EquivalentCrs_ClonesFeature()
        {
            var feature = Feature(Point(15, -33), new Dictionary<string, object?> { ["Name"] = "A" });

            var transformed = Reprojector.TransformFeature(feature, NtsCoordinateSystem.ByWgs84(), NtsCoordinateSystem.ByEPSG(4326));

            Assert.Equal("A", transformed.GetValue("Name"));
            Assert.Equal(15, Assert.IsType<NtsPoint>(transformed.Geometry).X, 9);
        }

        [Fact]
        public void TransformFeature_NullFeature_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(
                () => Reprojector.TransformFeature(null!, NtsCoordinateSystem.ByWgs84(), Utm33S()));
        }

        [Fact]
        public void TransformFeature_NullSource_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(
                () => Reprojector.TransformFeature(
                    Feature(Point(0, 0), new Dictionary<string, object?>()),
                    null!, Utm33S()));
        }

        [Fact]
        public void TransformFeature_NullTarget_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(
                () => Reprojector.TransformFeature(
                    Feature(Point(0, 0), new Dictionary<string, object?>()),
                    NtsCoordinateSystem.ByWgs84(), null!));
        }

        #endregion
    }
}
