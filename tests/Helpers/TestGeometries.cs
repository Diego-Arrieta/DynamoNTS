using System.Collections.Generic;
using DynamoNTS.Data;
using DynamoNTS.Geometry;
using DynamoNTS.Projections;

namespace DynamoNTS.Tests.Helpers
{
    /// <summary>
    /// Centralized builders that construct pure NTS geometries, features, and layers
    /// through the Autodesk-free public factories. These are test fixtures only
    /// (no assertions); the geometry factories themselves are not under test here.
    /// </summary>
    internal static class TestGeometries
    {
        internal static NtsPoint Point(double x, double y)
        {
            return NtsPoint.ByCoordinates(x, y);
        }

        internal static NtsPoint Point3D(double x, double y, double z)
        {
            return NtsPoint.ByCoordinatesXYZ(x, y, z);
        }

        internal static NtsLineString Line(params double[] coordinatePairs)
        {
            var points = new List<NtsPoint>();
            for (int i = 0; i + 1 < coordinatePairs.Length; i += 2)
            {
                points.Add(NtsPoint.ByCoordinates(coordinatePairs[i], coordinatePairs[i + 1]));
            }

            return NtsLineString.ByNtsPoints(points);
        }

        internal static NtsPolygon Square(double x, double y, double size)
        {
            return NtsPolygon.ByRings(Line(
                x, y,
                x + size, y,
                x + size, y + size,
                x, y + size,
                x, y));
        }

        internal static NtsPolygon SquareWithHole(double x, double y, double size, double inset)
        {
            var hole = Line(
                x + inset, y + inset,
                x + size - inset, y + inset,
                x + size - inset, y + size - inset,
                x + inset, y + size - inset,
                x + inset, y + inset);

            return NtsPolygon.ByRings(
                Line(x, y, x + size, y, x + size, y + size, x, y + size, x, y),
                new List<NtsLineString> { hole });
        }

        internal static NtsMultiPoint MultiPoint(params NtsPoint[] points)
        {
            return NtsMultiPoint.ByPoints(points);
        }

        internal static NtsMultiLineString MultiLineString(params NtsLineString[] lineStrings)
        {
            return NtsMultiLineString.ByLineStrings(lineStrings);
        }

        internal static NtsMultiPolygon MultiPolygon(params NtsPolygon[] polygons)
        {
            return NtsMultiPolygon.ByPolygons(polygons);
        }

        internal static NtsFeature Feature(NtsGeometry geometry, Dictionary<string, object?> properties)
        {
            return NtsFeature.ByDictionary(geometry, properties);
        }

        internal static NtsLayer Layer(string name, NtsCoordinateSystem? coordinateSystem, params NtsFeature[] features)
        {
            return NtsLayer.ByFeatures(features, name, coordinateSystem);
        }
    }
}
