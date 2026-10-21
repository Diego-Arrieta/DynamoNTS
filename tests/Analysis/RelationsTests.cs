using System;
using DynamoNTS.Analysis;
using DynamoNTS.Geometry;
using DynamoNTS.Tests.Helpers;
using System.Collections.Generic;
using Xunit;

namespace DynamoNTS.Tests.Analysis
{
    public class RelationsTests
    {
        private static readonly NtsPolygon SquareA = TestGeometries.Square(0, 0, 10);
        private static readonly NtsPolygon SquareB = TestGeometries.Square(5, 5, 10);
        private static readonly NtsPolygon SquareAdjacent = TestGeometries.Square(10, 0, 10);
        private static readonly NtsPolygon SquareFar = TestGeometries.Square(100, 100, 10);

        #region Null arguments

        [Theory]
        [InlineData("Intersects")]
        [InlineData("Contains")]
        [InlineData("Within")]
        [InlineData("Covers")]
        [InlineData("CoveredBy")]
        [InlineData("Touches")]
        [InlineData("Crosses")]
        [InlineData("Overlaps")]
        [InlineData("Disjoint")]
        public void Predicate_NullFirstGeometry_ThrowsArgumentNullException(string predicate)
        {
            Assert.Throws<ArgumentNullException>(
                () => Invoke(predicate, null!, SquareA));
        }

        [Theory]
        [InlineData("Intersects")]
        [InlineData("Contains")]
        [InlineData("Within")]
        [InlineData("Covers")]
        [InlineData("CoveredBy")]
        [InlineData("Touches")]
        [InlineData("Crosses")]
        [InlineData("Overlaps")]
        [InlineData("Disjoint")]
        public void Predicate_NullSecondGeometry_ThrowsArgumentNullException(string predicate)
        {
            Assert.Throws<ArgumentNullException>(
                () => Invoke(predicate, SquareA, null!));
        }

        private static bool Invoke(string predicate, NtsGeometry a, NtsGeometry b)
        {
            var method = typeof(Relations).GetMethod(predicate)!;
            try
            {
                return (bool)method.Invoke(null, new object?[] { a, b })!;
            }
            catch (System.Reflection.TargetInvocationException ex)
            {
                throw ex.InnerException ?? ex;
            }
        }

        #endregion

        #region Empty geometry contract

        [Fact]
        public void Predicates_WithEmptyGeometry_GenerallyReturnFalseExceptDisjoint()
        {
            var empty = NtsGeometryCollection.ByGeometries(new List<NtsGeometry>());

            Assert.False(Relations.Intersects(SquareA, empty));
            Assert.False(Relations.Contains(SquareA, empty));
            Assert.False(Relations.Within(empty, SquareA));
            Assert.False(Relations.Covers(SquareA, empty));
            Assert.False(Relations.Touches(SquareA, empty));
            Assert.False(Relations.Crosses(SquareA, empty));
            Assert.False(Relations.Overlaps(SquareA, empty));
            Assert.True(Relations.Disjoint(SquareA, empty));
        }

        #endregion

        #region Overlapping squares

        [Fact]
        public void OverlappingSquares_SupportPartialOverlapSemantics()
        {
            Assert.True(Relations.Intersects(SquareA, SquareB));
            Assert.True(Relations.Overlaps(SquareA, SquareB));
            Assert.False(Relations.Disjoint(SquareA, SquareB));
        }

        [Fact]
        public void OverlappingSquares_AreNeitherContainedNorTouching()
        {
            Assert.False(Relations.Contains(SquareA, SquareB));
            Assert.False(Relations.Within(SquareA, SquareB));
            Assert.False(Relations.Covers(SquareA, SquareB));
            Assert.False(Relations.CoveredBy(SquareA, SquareB));
            Assert.False(Relations.Touches(SquareA, SquareB));
            Assert.False(Relations.Crosses(SquareA, SquareB));
        }

        [Fact]
        public void Squares_AreNotEqualSizeInsideEachOther_RequirementsStillHold()
        {
            var inner = TestGeometries.Square(2, 2, 5);

            Assert.True(Relations.Contains(SquareA, inner));
            Assert.True(Relations.Within(inner, SquareA));
            Assert.True(Relations.Covers(SquareA, inner));
            Assert.True(Relations.CoveredBy(inner, SquareA));
        }

        #endregion

        #region Boundary semantics

        [Fact]
        public void Contains_ExcludesBoundaryPointsWhileCoversIncludesThem()
        {
            var edgePoint = TestGeometries.Point(0, 5);
            var interiorPoint = TestGeometries.Point(6, 6);

            Assert.True(Relations.Contains(SquareA, interiorPoint));
            Assert.True(Relations.Within(interiorPoint, SquareA));
            Assert.False(Relations.Contains(SquareA, edgePoint));
            Assert.False(Relations.Within(edgePoint, SquareA));
            Assert.True(Relations.Covers(SquareA, edgePoint));
            Assert.True(Relations.CoveredBy(edgePoint, SquareA));
        }

        [Fact]
        public void AdjacentSquares_TouchOnlyAlongSharedEdge()
        {
            Assert.True(Relations.Touches(SquareA, SquareAdjacent));
            Assert.True(Relations.Intersects(SquareA, SquareAdjacent));
            Assert.False(Relations.Overlaps(SquareA, SquareAdjacent));
            Assert.False(Relations.Crosses(SquareA, SquareAdjacent));
            Assert.False(Relations.Contains(SquareA, SquareAdjacent));
        }

        [Fact]
        public void FarSquares_AreCompletelyDisjoint()
        {
            Assert.True(Relations.Disjoint(SquareA, SquareFar));
            Assert.False(Relations.Intersects(SquareA, SquareFar));
            Assert.False(Relations.Touches(SquareA, SquareFar));
        }

        [Fact]
        public void LineThroughPolygon_CrossesIt()
        {
            var line = TestGeometries.Line(-5, 5, 15, 5);

            Assert.True(Relations.Crosses(line, SquareA));
            Assert.True(Relations.Intersects(line, SquareA));
            Assert.False(Relations.Within(line, SquareA));
        }

        [Fact]
        public void LineOutsidePolygon_DoesNotCrossIt()
        {
            var line = TestGeometries.Line(-20, -20, -10, -10);

            Assert.False(Relations.Crosses(line, SquareA));
            Assert.True(Relations.Disjoint(line, SquareA));
        }

        [Fact]
        public void WholeLineInsidePolygon_DoesNotCrossButIsWithin()
        {
            var line = TestGeometries.Line(2, 2, 8, 8);

            Assert.False(Relations.Crosses(line, SquareA));
            Assert.True(Relations.Within(line, SquareA));
            Assert.True(Relations.Contains(SquareA, line));
        }

        #endregion
    }
}
