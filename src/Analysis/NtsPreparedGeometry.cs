using Autodesk.DesignScript.Runtime;
using DynamoNTS.Geometry;
using NetTopologySuite.Geometries;
using NetTopologySuite.Geometries.Prepared;
using System;

namespace DynamoNTS.Analysis
{
    /// <summary>
    /// Pre-indexed wrapper around a geometry for accelerated repeated topological predicate checks.
    /// Falls back silently to standard <see cref="Relations"/> predicates if preparation is unsupported for a geometry type.
    /// </summary>
    public class NtsPreparedGeometry
    {
        private readonly IPreparedGeometry? _prepared;

        /// <summary>
        /// Gets the underlying source geometry.
        /// </summary>
        public NtsGeometry Geometry { get; }

        [IsVisibleInDynamoLibrary(false)]
        internal NtsPreparedGeometry(NtsGeometry geometry, IPreparedGeometry? prepared)
        {
            Geometry = geometry;
            _prepared = prepared;
        }

        /// <summary>
        /// Prepares a geometry for fast repeated spatial predicate evaluation against many candidate geometries.
        /// </summary>
        /// <param name="geometry">The geometry to prepare.</param>
        /// <returns name="preparedGeometry">A prepared geometry handle.</returns>
        public static NtsPreparedGeometry ByGeometry(NtsGeometry geometry)
        {
            if (geometry == null) throw new ArgumentNullException(nameof(geometry));

            IPreparedGeometry? prepared = null;
            try
            {
                prepared = PreparedGeometryFactory.Prepare(geometry.InternalGeometry);
            }
            catch
            {
                prepared = null;
            }

            return new NtsPreparedGeometry(geometry, prepared);
        }

        /// <summary>Determines whether this prepared geometry intersects <paramref name="other"/>.</summary>
        public bool Intersects(NtsGeometry other) => Evaluate(other, false, (p, g) => p.Intersects(g), Relations.Intersects);

        /// <summary>Determines whether this prepared geometry contains <paramref name="other"/>.</summary>
        public bool Contains(NtsGeometry other) => Evaluate(other, false, (p, g) => p.Contains(g), Relations.Contains);

        /// <summary>Determines whether this prepared geometry lies within <paramref name="other"/>.</summary>
        public bool Within(NtsGeometry other) => Evaluate(other, false, (p, g) => p.Within(g), Relations.Within);

        /// <summary>Determines whether this prepared geometry covers <paramref name="other"/>.</summary>
        public bool Covers(NtsGeometry other) => Evaluate(other, false, (p, g) => p.Covers(g), Relations.Covers);

        /// <summary>Determines whether this prepared geometry is covered by <paramref name="other"/>.</summary>
        public bool CoveredBy(NtsGeometry other) => Evaluate(other, false, (p, g) => p.CoveredBy(g), Relations.CoveredBy);

        /// <summary>Determines whether this prepared geometry touches <paramref name="other"/>.</summary>
        public bool Touches(NtsGeometry other) => Evaluate(other, false, (p, g) => p.Touches(g), Relations.Touches);

        /// <summary>Determines whether this prepared geometry crosses <paramref name="other"/>.</summary>
        public bool Crosses(NtsGeometry other) => Evaluate(other, false, (p, g) => p.Crosses(g), Relations.Crosses);

        /// <summary>Determines whether this prepared geometry overlaps <paramref name="other"/>.</summary>
        public bool Overlaps(NtsGeometry other) => Evaluate(other, false, (p, g) => p.Overlaps(g), Relations.Overlaps);

        /// <summary>Determines whether this prepared geometry is disjoint from <paramref name="other"/>.</summary>
        public bool Disjoint(NtsGeometry other) => Evaluate(other, true, (p, g) => p.Disjoint(g), Relations.Disjoint);

        private bool Evaluate(
            NtsGeometry other,
            bool emptyResult,
            Func<IPreparedGeometry, NetTopologySuite.Geometries.Geometry, bool> preparedPredicate,
            Func<NtsGeometry, NtsGeometry, bool> fallback)
        {
            if (other == null) throw new ArgumentNullException(nameof(other));
            if (Geometry.InternalGeometry.IsEmpty || other.InternalGeometry.IsEmpty)
                return emptyResult;

            if (_prepared != null)
            {
                try
                {
                    return preparedPredicate(_prepared, other.InternalGeometry);
                }
                catch (TopologyException)
                {
                    // Fallback to GeometryFixer-backed Relations predicate.
                }
                catch (NotSupportedException)
                {
                    // Fallback for unsupported prepared operation.
                }
            }

            return fallback(Geometry, other);
        }

        /// <inheritdoc />
        public override string ToString()
        {
            return $"NtsPreparedGeometry({Geometry})";
        }
    }
}
