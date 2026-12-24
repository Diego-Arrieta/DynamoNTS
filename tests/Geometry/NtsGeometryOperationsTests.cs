using DynamoNTS.Geometry;
using DynamoNTS.IO;
using DynamoNTS.Tests.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace DynamoNTS.Tests.Geometry
{
    [Collection("WarningCapture")]
    public class NtsGeometryOperationsTests
    {
        private static NtsGeometry BowtiePolygon() =>
            WKT.FromText("POLYGON ((0 0, 10 10, 10 0, 0 10, 0 0))")!;

        #region Validation (RF-1)

        [Fact]
        public void Validation_ValidAndInvalidGeometries_ReportAndRepairWithoutMutating()
        {
            using var warnings = new WarningCapture();
            var square = TestGeometries.Square(0, 0, 10);

            Assert.True(square.IsValid());
            Assert.True(square.IsSimple());
            Assert.Null(square.ValidationMessage());

            var validCopy = square.MakeValid()!;
            Assert.Equal(WKB.ToHex(square), WKB.ToHex(validCopy));
            Assert.Empty(warnings.Messages);

            var bowtie = BowtiePolygon();
            Assert.False(bowtie.IsValid());
            Assert.NotNull(bowtie.ValidationMessage());

            var fixedGeom = bowtie.MakeValid()!;
            Assert.True(fixedGeom.IsValid());
            Assert.False(bowtie.IsValid());
        }

        #endregion

        #region Simplify & Densify (RF-2)

        [Fact]
        public void SimplifyAndDensify_AdjustVerticesAndWarnOnCollapse()
        {
            var denseLine = TestGeometries.Line(0, 0, 5, 0.01, 10, 0);

            var simplified = Assert.IsType<NtsLineString>(denseLine.Simplify(0.5));
            Assert.Equal(10, simplified.Length, 5);
            Assert.Equal(WKB.ToHex(TestGeometries.Line(0, 0, 10, 0)), WKB.ToHex(simplified));

            var topoSimplified = Assert.IsType<NtsLineString>(denseLine.SimplifyTopologyPreserving(0.5));
            Assert.Equal(10, topoSimplified.Length, 5);

            var densified = Assert.IsType<NtsLineString>(simplified.Densify(2.5));
            Assert.Equal(10, densified.Length, 5);
            Assert.NotEqual(WKB.ToHex(simplified), WKB.ToHex(densified));

            using (var warnings = new WarningCapture())
            {
                var collapsed = TestGeometries.Square(0, 0, 1).Simplify(100);
                Assert.Null(collapsed);
                Assert.Single(warnings.Messages);
            }

            Assert.Throws<ArgumentOutOfRangeException>(() => denseLine.Simplify(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => denseLine.SimplifyTopologyPreserving(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => denseLine.Densify(0));
        }

        #endregion

        #region Envelopes (RF-3)

        [Fact]
        public void Envelopes_ComputeConvexHullEnvelopeCircleAndRotatedRect()
        {
            var twoPoints = TestGeometries.MultiPoint(TestGeometries.Point(0, 0), TestGeometries.Point(3, 4));
            Assert.IsType<NtsLineString>(twoPoints.ConvexHull());

            var diagonal = TestGeometries.Line(0, 0, 10, 10, 11, 9, 1, -1, 0, 0);
            var env = Assert.IsType<NtsPolygon>(diagonal.EnvelopeRect());
            var mbr = Assert.IsType<NtsPolygon>(diagonal.MinimumRotatedRectangle());
            var circle = Assert.IsType<NtsPolygon>(diagonal.MinimumBoundingCircle());

            Assert.True(mbr.Area < env.Area);
            Assert.True(circle.Area > mbr.Area);
        }

        #endregion

        #region Reverse, Normalize, Proximity (RF-4)

        [Fact]
        public void ReverseNormalizeAndProximity_PreserveImmutabilityAndMatchDistance()
        {
            var line = TestGeometries.Line(0, 0, 10, 0);
            var reversed = Assert.IsType<NtsLineString>(line.Reverse());

            Assert.Equal(10, reversed.StartPoint.X);
            Assert.Equal(0, line.StartPoint.X);

            var unnormalized = TestGeometries.Line(10, 0, 0, 0);
            var normalized = Assert.IsType<NtsLineString>(unnormalized.Normalize());
            Assert.Equal(0, normalized.StartPoint.X);
            Assert.Equal(10, unnormalized.StartPoint.X);

            var square = TestGeometries.Square(0, 0, 10);
            var pt = TestGeometries.Point(15, 5);
            var closest = square.ClosestPoint(pt)!;
            var shortest = Assert.IsType<NtsLineString>(square.ShortestLine(pt));

            Assert.Equal(10, closest.X, 6);
            Assert.Equal(5, closest.Y, 6);
            Assert.Equal(square.DistanceTo(pt), shortest.Length, 6);

            var insidePt = TestGeometries.Point(5, 5);
            var zeroLine = Assert.IsType<NtsLineString>(square.ShortestLine(insidePt));
            Assert.Equal(0, zeroLine.Length, 6);
        }

        #endregion

        #region Snap, OffsetCurve, Split (RF-5)

        [Fact]
        public void SnapAndSnapTo_CloseSmallGapsWithinTolerance()
        {
            var line = TestGeometries.Line(0, 0, 9.9, 0);
            var target = TestGeometries.Line(10, 0, 20, 0);

            var snapped = Assert.IsType<NtsLineString>(line.SnapTo(target, 0.5));
            Assert.Equal(10, snapped.EndPoint.X, 6);

            var selfSnapped = line.Snap(0.05);
            Assert.NotNull(selfSnapped);
            Assert.Throws<ArgumentOutOfRangeException>(() => line.Snap(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => line.SnapTo(target, -1));
        }

        [Fact]
        public void OffsetCurve_OffsetsLeftAndRightAndValidatesDistance()
        {
            var line = TestGeometries.Line(0, 0, 10, 0);

            var left = Assert.IsType<NtsLineString>(line.OffsetCurve(2));
            var right = Assert.IsType<NtsLineString>(line.OffsetCurve(-2));

            Assert.Equal(2, left.StartPoint.Y, 6);
            Assert.Equal(-2, right.StartPoint.Y, 6);
            Assert.Throws<ArgumentOutOfRangeException>(() => line.OffsetCurve(double.NaN));
        }

        [Fact]
        public void Split_SplitsLinesAndPolygonsAndHandlesNonIntersectingCutter()
        {
            var line = TestGeometries.Line(0, 0, 10, 0);
            var cutter = TestGeometries.Line(5, -5, 5, 15);

            var lineParts = line.Split(cutter);
            Assert.Equal(2, lineParts.Count);
            Assert.Equal(10, lineParts.OfType<NtsLineString>().Sum(l => l.Length), 6);

            var square = TestGeometries.Square(0, 0, 10);
            var polyParts = square.Split(cutter);
            Assert.Equal(2, polyParts.Count);
            Assert.Equal(100, polyParts.OfType<NtsPolygon>().Sum(p => p.Area), 6);

            var farCutter = TestGeometries.Line(50, 0, 50, 10);
            var untouched = square.Split(farCutter);
            Assert.Single(untouched);
            Assert.Equal(WKB.ToHex(square), WKB.ToHex(untouched[0]));

            Assert.Throws<ArgumentException>(() => square.Split(TestGeometries.Square(2, 2, 3)));
        }

        #endregion

        #region Batch Operations (RF-7)

        [Fact]
        public void UnaryUnion_LineMerge_AndNodeLines_ProcessListsAndSkipNulls()
        {
            using (var warnings = new WarningCapture())
            {
                var unioned = Assert.IsType<NtsPolygon>(NtsGeometry.UnaryUnion(new NtsGeometry?[]
                {
                    TestGeometries.Square(0, 0, 10),
                    null,
                    TestGeometries.Square(5, 0, 10)
                }!));
                Assert.Equal(150, unioned.Area, 6);
                Assert.Single(warnings.Messages);
            }

            Assert.Throws<ArgumentException>(() => NtsGeometry.UnaryUnion(new NtsGeometry[] { }));

            var merged = Assert.IsType<NtsLineString>(NtsGeometry.LineMerge(new[]
            {
                TestGeometries.Line(0, 0, 5, 0),
                TestGeometries.Line(5, 0, 10, 0)
            }));
            Assert.Equal(10, merged.Length, 6);

            var noded = Assert.IsType<NtsMultiLineString>(NtsGeometry.NodeLines(new[]
            {
                TestGeometries.Line(0, 0, 10, 0),
                TestGeometries.Line(5, -5, 5, 5)
            }));
            Assert.Equal(4, noded.Count);
        }

        [Fact]
        public void Polygonize_RespectsIncludeHolesAndWarnsOnDangles()
        {
            var outer = TestGeometries.Line(0, 0, 10, 0, 10, 10, 0, 10, 0, 0);
            var inner = TestGeometries.Line(2, 2, 8, 2, 8, 8, 2, 8, 2, 2);
            var dangle = TestGeometries.Line(20, 20, 30, 30);

            using (var warnings = new WarningCapture())
            {
                var withHoles = Assert.IsType<NtsPolygon>(NtsGeometry.Polygonize(new[] { outer, inner, dangle }, includeHoles: true));
                Assert.Equal(64, withHoles.Area, 6);
                Assert.Equal(1, withHoles.HoleCount);
                Assert.Single(warnings.Messages);
            }

            var withoutHoles = Assert.IsType<NtsPolygon>(NtsGeometry.Polygonize(new[] { outer, inner }, includeHoles: false));
            Assert.Equal(100, withoutHoles.Area, 6);
            Assert.Equal(0, withoutHoles.HoleCount);
        }

        #endregion
    }
}
