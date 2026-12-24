using Autodesk.DesignScript.Runtime;
using System;

namespace DynamoNTS.Geometry
{
    /// <summary>
    /// Represents standard OGC topological geometry types supported across DynamoNTS layers and features.
    /// Values are selected through the "Geometry Type" dropdown node instead of loose library nodes.
    /// </summary>
    [IsVisibleInDynamoLibrary(false)]
    public enum NtsGeometryType
    {
        /// <summary>
        /// Indicates an empty layer, uninitialized state, or a layer without geometry columns.
        /// </summary>
        None,

        /// <summary>
        /// Single 0-dimensional point entity (X, Y, optional Z).
        /// </summary>
        Point,

        /// <summary>
        /// Single 1-dimensional open or closed curve / polyline.
        /// </summary>
        LineString,

        /// <summary>
        /// Single 2-dimensional planar surface with an exterior ring and optional interior holes.
        /// </summary>
        Polygon,

        /// <summary>
        /// Collection of homogeneous point entities.
        /// </summary>
        MultiPoint,

        /// <summary>
        /// Collection of homogeneous polyline / curve entities.
        /// </summary>
        MultiLineString,

        /// <summary>
        /// Collection of homogeneous planar polygon entities.
        /// </summary>
        MultiPolygon,

        /// <summary>
        /// Heterogeneous or mixed collection containing different geometry types in the same layer.
        /// </summary>
        Mixed
    }

    /// <summary>
    /// Static helpers for the <see cref="NtsGeometryType"/> enum.
    /// </summary>
    [IsVisibleInDynamoLibrary(false)]
    public static class NtsGeometryTypes
    {
        /// <summary>
        /// Parses a geometry type name into its enum value. Used by the "Geometry Type" dropdown node.
        /// </summary>
        /// <param name="name">Exact member name (case-sensitive).</param>
        /// <returns name="geometryType">The parsed <see cref="NtsGeometryType"/> value.</returns>
        public static NtsGeometryType Parse(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Geometry type name cannot be null or empty.", nameof(name));

            if (Enum.TryParse<NtsGeometryType>(name, false, out var parsed)
                && Enum.IsDefined(typeof(NtsGeometryType), parsed)
                && parsed.ToString() == name)
            {
                return parsed;
            }

            throw new ArgumentException(
                $"'{name}' is not a valid geometry type. Valid values: {string.Join(", ", Enum.GetNames(typeof(NtsGeometryType)))}.",
                nameof(name));
        }
    }
}