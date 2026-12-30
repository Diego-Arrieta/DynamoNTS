using Autodesk.DesignScript.Runtime;
using DynamoServices;
using System;
using System.Collections.Generic;
using System.Linq;
using DynGeometry = Autodesk.DesignScript.Geometry;
using NtsGeometries = NetTopologySuite.Geometries;

namespace DynamoGIS.Geometry
{
    /// <summary>
    /// Represents a collection of topological LineStrings from NetTopologySuite.
    /// </summary>
    public class NtsMultiLineString : NtsGeometry
    {
        [IsVisibleInDynamoLibrary(false)]
        internal NtsGeometries.MultiLineString InternalMultiLineString
        {
            get => (NtsGeometries.MultiLineString)InternalGeometry;
            set => InternalGeometry = value;
        }

        [IsVisibleInDynamoLibrary(false)]
        internal NtsMultiLineString(NtsGeometries.MultiLineString multiLineString) : base(multiLineString)
        {
        }

        #region Create Nodes

        /// <summary>
        /// Creates an NtsMultiLineString from a collection of individual NtsLineString instances.
        /// </summary>
        /// <param name="lineStrings">Collection of topological line strings.</param>
        /// <returns name="multiLineString">The constructed NtsMultiLineString instance.</returns>
        public static NtsMultiLineString ByLineStrings(IEnumerable<NtsLineString> lineStrings)
        {
            if (lineStrings == null) throw new ArgumentNullException(nameof(lineStrings));

            var allLines = lineStrings.ToList();
            var ntsLines = allLines
                .Where(l => l != null && !l.InternalGeometry.IsEmpty)
                .Select(l => l.InternalLineString)
                .ToArray();

            int skipped = allLines.Count - ntsLines.Length;
            if (skipped > 0)
            {
                LogWarningMessageEvents.OnLogWarningMessage(
                    $"[DynamoGIS] {skipped} of {allLines.Count} line string(s) were null or empty and were skipped.");
            }

            if (ntsLines.Length == 0)
                throw new ArgumentException("At least one valid LineString is required.");

            var factory = NtsGeometries.GeometryFactory.Default;
            return new NtsMultiLineString(factory.CreateMultiLineString(ntsLines));
        }

        #endregion

        #region Action Nodes

        /// <summary>
        /// Converts the MultiLineString parts into native Dynamo PolyCurves.
        /// </summary>
        /// <returns name="polyCurves">List of native Dynamo PolyCurves.</returns>
        public List<DynGeometry.PolyCurve> ToPolyCurves()
        {
            var list = new List<DynGeometry.PolyCurve>();
            for (int i = 0; i < InternalMultiLineString.NumGeometries; i++)
            {
                if (InternalMultiLineString.GetGeometryN(i) is NtsGeometries.LineString ls)
                {
                    var wrapper = new NtsLineString(ls);
                    list.Add(wrapper.ToPolyCurve());
                }
            }
            return list;
        }

        /// <summary>
        /// Deconstructs the MultiLineString into individual NtsLineString components.
        /// </summary>
        /// <returns name="lineStrings">List of individual NtsLineString instances.</returns>
        public List<NtsLineString> Explode()
        {
            var list = new List<NtsLineString>();
            for (int i = 0; i < InternalMultiLineString.NumGeometries; i++)
            {
                if (InternalMultiLineString.GetGeometryN(i) is NtsGeometries.LineString ls)
                {
                    list.Add(new NtsLineString(ls));
                }
            }
            return list;
        }

        #endregion

        #region Query Nodes

        /// <summary>
        /// Gets the total number of LineString elements in this collection.
        /// </summary>
        public int Count => InternalMultiLineString.NumGeometries;

        /// <summary>
        /// Gets the combined total length of all LineStrings in this collection.
        /// </summary>
        public double Length => InternalMultiLineString.Length;

        #endregion
    }
}
