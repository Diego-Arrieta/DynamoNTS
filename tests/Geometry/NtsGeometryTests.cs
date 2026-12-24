using DynamoNTS.Geometry;
using DynamoNTS.Tests.Helpers;
using System;
using System.Collections.Generic;
using Xunit;

namespace DynamoNTS.Tests.Geometry
{
    [Collection("WarningCapture")]
    public class NtsGeometryTests
    {
        [Fact]
        public void ByDynamoGeometry_NullInput_ReturnsNullAndWarns()
        {
            using var warnings = new WarningCapture();

            var result = NtsGeometry.ByDynamoGeometry(null);

            Assert.Null(result);
            Assert.Single(warnings.Messages);
            Assert.Contains("Point", warnings.Messages[0]);
            Assert.Contains("Polygon", warnings.Messages[0]);
        }

        [Fact]
        public void ByDynamoGeometry_UnsupportedType_ReturnsNullAndNamesType()
        {
            using var warnings = new WarningCapture();

            var result = NtsGeometry.ByDynamoGeometry("not-a-geometry");

            Assert.Null(result);
            Assert.Single(warnings.Messages);
            Assert.Contains("String", warnings.Messages[0]);
            Assert.Contains("Curve", warnings.Messages[0]);
        }

        [Fact]
        public void ByDynamoGeometries_NullList_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => NtsGeometry.ByDynamoGeometries(null!));
        }

        [Fact]
        public void ByDynamoGeometries_PreservesLengthAndWarnsPerInvalidItem()
        {
            using var warnings = new WarningCapture();

            var results = NtsGeometry.ByDynamoGeometries(new object?[] { null, 123, "bad" });

            Assert.Equal(3, results.Count);
            Assert.All(results, r => Assert.Null(r));
            Assert.Equal(3, warnings.Messages.Count);
        }

        [Fact]
        public void ToString_FormatsAllConcreteWrappersDeterministically()
        {
            var pt2d = NtsPoint.ByCoordinates(1.5, 2.5);
            var pt3d = NtsPoint.ByCoordinatesXYZ(1.5, 2.5, 3.5);
            var line = NtsLineString.ByNtsPoints(new[] { NtsPoint.ByCoordinates(0, 0), NtsPoint.ByCoordinates(3, 4) });
            var square = TestGeometries.Square(0, 0, 10);
            var polyWithHole = TestGeometries.SquareWithHole(0, 0, 10, 4);
            var mpt = NtsMultiPoint.ByPoints(new[] { pt2d, NtsPoint.ByCoordinates(4, 5) });
            var mls = NtsMultiLineString.ByLineStrings(new[] { line });
            var mpoly = NtsMultiPolygon.ByPolygons(new[] { square });
            var col = NtsGeometryCollection.ByGeometries(new NtsGeometry[] { pt2d, line });

            Assert.Equal("NtsPoint(2D, X=1.5, Y=2.5)", pt2d.ToString());
            Assert.Equal("NtsPoint(3D, X=1.5, Y=2.5, Z=3.5)", pt3d.ToString());
            Assert.Equal("NtsLineString(2D, Length=5)", line.ToString());
            Assert.Equal("NtsPolygon(2D, Area=100)", square.ToString());
            Assert.Equal("NtsPolygon(2D, Area=96, Holes=1)", polyWithHole.ToString());
            Assert.Equal("NtsMultiPoint(2D, Count=2)", mpt.ToString());
            Assert.Equal("NtsMultiLineString(2D, Count=1, Length=5)", mls.ToString());
            Assert.Equal("NtsMultiPolygon(2D, Count=1, Area=100)", mpoly.ToString());
            Assert.Equal("NtsGeometryCollection(2D, Count=2)", col.ToString());
        }
    }
}
