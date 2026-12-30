using DynamoGIS.Analysis;
using DynamoGIS.Geometry;
using DynamoGIS.IO;
using DynamoGIS.Tests.Helpers;
using System;
using Xunit;

namespace DynamoGIS.Tests.Analysis
{
    public class PreparedAndExtendedRelationsTests
    {
        private static readonly NtsPolygon SquareA = TestGeometries.Square(0, 0, 10);
        private static readonly NtsPolygon SquareB = TestGeometries.Square(5, 5, 10);
        private static readonly NtsPolygon SquareAdjacent = TestGeometries.Square(10, 0, 10);
        private static readonly NtsPolygon SquareFar = TestGeometries.Square(100, 100, 10);
        private static readonly NtsPoint PointInside = TestGeometries.Point(5, 5);
        private static readonly NtsPoint PointOnEdge = TestGeometries.Point(0, 5);

        [Fact]
        public void ExtendedRelations_EvaluateEqualsEqualsExactWithinDistanceAndRelate()
        {
            var sameRev = SquareA.Reverse()!;
            Assert.True(Relations.Equals(SquareA, sameRev));
            Assert.False(Relations.Equals(SquareA, SquareB));

            var shifted = TestGeometries.Square(0.01, 0, 10);
            Assert.True(Relations.EqualsExact(SquareA, SquareA.MakeValid()!, 0.0));
            Assert.False(Relations.EqualsExact(SquareA, shifted, 0.001));
            Assert.True(Relations.EqualsExact(SquareA, shifted, 0.05));
            Assert.Throws<ArgumentOutOfRangeException>(() => Relations.EqualsExact(SquareA, shifted, -0.1));

            Assert.True(Relations.IsWithinDistance(SquareA, SquareFar, 200));
            Assert.False(Relations.IsWithinDistance(SquareA, SquareFar, 5));
            Assert.Throws<ArgumentOutOfRangeException>(() => Relations.IsWithinDistance(SquareA, SquareFar, -1));

            Assert.True(Relations.Relate(SquareA, SquareAdjacent, "FF2F11212"));
            Assert.True(Relations.Relate(SquareA, SquareB, "212101212"));
            Assert.Throws<ArgumentException>(() => Relations.Relate(SquareA, SquareB, "SHORT"));
            Assert.Throws<ArgumentException>(() => Relations.Relate(SquareA, SquareB, "XXXXXXXXX"));
        }

        [Fact]
        public void PreparedGeometry_MatchesAllNineRelationsPredicates()
        {
            var prepared = NtsPreparedGeometry.ByGeometry(SquareA);
            var candidates = new NtsGeometry[] { SquareA, SquareB, SquareAdjacent, SquareFar, PointInside, PointOnEdge };

            foreach (var candidate in candidates)
            {
                Assert.Equal(Relations.Intersects(SquareA, candidate), prepared.Intersects(candidate));
                Assert.Equal(Relations.Contains(SquareA, candidate), prepared.Contains(candidate));
                Assert.Equal(Relations.Within(SquareA, candidate), prepared.Within(candidate));
                Assert.Equal(Relations.Covers(SquareA, candidate), prepared.Covers(candidate));
                Assert.Equal(Relations.CoveredBy(SquareA, candidate), prepared.CoveredBy(candidate));
                Assert.Equal(Relations.Touches(SquareA, candidate), prepared.Touches(candidate));
                Assert.Equal(Relations.Crosses(SquareA, candidate), prepared.Crosses(candidate));
                Assert.Equal(Relations.Overlaps(SquareA, candidate), prepared.Overlaps(candidate));
                Assert.Equal(Relations.Disjoint(SquareA, candidate), prepared.Disjoint(candidate));
            }

            Assert.Contains("NtsPreparedGeometry(", prepared.ToString());
            Assert.Throws<ArgumentNullException>(() => NtsPreparedGeometry.ByGeometry(null!));
            Assert.Throws<ArgumentNullException>(() => prepared.Intersects(null!));
        }

        [Fact]
        public void PreparedGeometry_HandlesInvalidGeometryGracefully()
        {
            var bowtie = WKT.FromText("POLYGON ((0 0, 10 10, 10 0, 0 10, 0 0))")!;
            var prepared = NtsPreparedGeometry.ByGeometry(bowtie);

            Assert.Equal(Relations.Intersects(bowtie, SquareA), prepared.Intersects(SquareA));
        }
    }
}
