using Autodesk.DesignScript.Runtime;
using DynamoGIS.Geometry;
using System;

namespace DynamoGIS.Analysis
{
    /// <summary>
    /// Topological relational boolean operators (True/False) powered by NetTopologySuite.
    /// Includes resilient fallback execution against non-valid geometries using GeometryFixer.
    /// </summary>
    public static class Relations
    {
        #region Action Nodes

        /// <summary>
        /// Determines whether two geometries topologically intersect (share at least one point in common).
        /// </summary>
        /// <param name="a">The first NTS geometry.</param>
        /// <param name="b">The second NTS geometry.</param>
        /// <returns>True if the geometries intersect; otherwise, false.</returns>
        public static bool Intersects(NtsGeometry a, NtsGeometry b)
        {
            if (a == null) throw new ArgumentNullException(nameof(a));
            if (b == null) throw new ArgumentNullException(nameof(b));

            if (a.InternalGeometry.IsEmpty || b.InternalGeometry.IsEmpty)
                return false;

            return SafePredicate(a.InternalGeometry, b.InternalGeometry, (g1, g2) => g1.Intersects(g2));
        }

        /// <summary>
        /// Determines whether geometry 'a' topologically contains geometry 'b'.
        /// Note: Points on the boundary of 'a' are not considered contained in its interior.
        /// </summary>
        /// <param name="a">The container (host) geometry.</param>
        /// <param name="b">The target geometry.</param>
        /// <returns>True if geometry 'b' lies entirely within geometry 'a'; otherwise, false.</returns>
        public static bool Contains(NtsGeometry a, NtsGeometry b)
        {
            if (a == null) throw new ArgumentNullException(nameof(a));
            if (b == null) throw new ArgumentNullException(nameof(b));

            if (a.InternalGeometry.IsEmpty || b.InternalGeometry.IsEmpty)
                return false;

            return SafePredicate(a.InternalGeometry, b.InternalGeometry, (g1, g2) => g1.Contains(g2));
        }

        /// <summary>
        /// Determines whether geometry 'a' topologically lies within geometry 'b' (inverse of Contains).
        /// </summary>
        /// <param name="a">The target geometry.</param>
        /// <param name="b">The container geometry.</param>
        /// <returns>True if geometry 'a' lies within geometry 'b'; otherwise, false.</returns>
        public static bool Within(NtsGeometry a, NtsGeometry b)
        {
            if (a == null) throw new ArgumentNullException(nameof(a));
            if (b == null) throw new ArgumentNullException(nameof(b));

            if (a.InternalGeometry.IsEmpty || b.InternalGeometry.IsEmpty)
                return false;

            return SafePredicate(a.InternalGeometry, b.InternalGeometry, (g1, g2) => g1.Within(g2));
        }

        /// <summary>
        /// Determines whether geometry 'a' covers geometry 'b'.
        /// Unlike Contains, this returns true even if parts of 'b' lie on the boundary of 'a'.
        /// </summary>
        /// <param name="a">The covering geometry.</param>
        /// <param name="b">The target geometry.</param>
        /// <returns>True if every point of 'b' is a point of 'a'; otherwise, false.</returns>
        public static bool Covers(NtsGeometry a, NtsGeometry b)
        {
            if (a == null) throw new ArgumentNullException(nameof(a));
            if (b == null) throw new ArgumentNullException(nameof(b));

            if (a.InternalGeometry.IsEmpty || b.InternalGeometry.IsEmpty)
                return false;

            return SafePredicate(a.InternalGeometry, b.InternalGeometry, (g1, g2) => g1.Covers(g2));
        }

        /// <summary>
        /// Determines whether geometry 'a' is covered by geometry 'b' (inverse of Covers).
        /// </summary>
        /// <param name="a">The target geometry.</param>
        /// <param name="b">The covering geometry.</param>
        /// <returns>True if every point of 'a' is a point of 'b'; otherwise, false.</returns>
        public static bool CoveredBy(NtsGeometry a, NtsGeometry b)
        {
            if (a == null) throw new ArgumentNullException(nameof(a));
            if (b == null) throw new ArgumentNullException(nameof(b));

            if (a.InternalGeometry.IsEmpty || b.InternalGeometry.IsEmpty)
                return false;

            return SafePredicate(a.InternalGeometry, b.InternalGeometry, (g1, g2) => g1.CoveredBy(g2));
        }

        /// <summary>
        /// Determines whether two geometries touch at their boundaries without their interiors overlapping.
        /// </summary>
        /// <param name="a">The first NTS geometry.</param>
        /// <param name="b">The second NTS geometry.</param>
        /// <returns>True if the geometries touch at a boundary point; otherwise, false.</returns>
        public static bool Touches(NtsGeometry a, NtsGeometry b)
        {
            if (a == null) throw new ArgumentNullException(nameof(a));
            if (b == null) throw new ArgumentNullException(nameof(b));

            if (a.InternalGeometry.IsEmpty || b.InternalGeometry.IsEmpty)
                return false;

            return SafePredicate(a.InternalGeometry, b.InternalGeometry, (g1, g2) => g1.Touches(g2));
        }

        /// <summary>
        /// Determines whether two geometries cross each other (their interiors intersect in points of lower dimension).
        /// </summary>
        /// <param name="a">The first NTS geometry.</param>
        /// <param name="b">The second NTS geometry.</param>
        /// <returns>True if the geometries cross; otherwise, false.</returns>
        public static bool Crosses(NtsGeometry a, NtsGeometry b)
        {
            if (a == null) throw new ArgumentNullException(nameof(a));
            if (b == null) throw new ArgumentNullException(nameof(b));

            if (a.InternalGeometry.IsEmpty || b.InternalGeometry.IsEmpty)
                return false;

            return SafePredicate(a.InternalGeometry, b.InternalGeometry, (g1, g2) => g1.Crosses(g2));
        }

        /// <summary>
        /// Determines whether two geometries of the same dimension partially overlap.
        /// </summary>
        /// <param name="a">The first NTS geometry.</param>
        /// <param name="b">The second NTS geometry.</param>
        /// <returns>True if the geometries overlap; otherwise, false.</returns>
        public static bool Overlaps(NtsGeometry a, NtsGeometry b)
        {
            if (a == null) throw new ArgumentNullException(nameof(a));
            if (b == null) throw new ArgumentNullException(nameof(b));

            if (a.InternalGeometry.IsEmpty || b.InternalGeometry.IsEmpty)
                return false;

            return SafePredicate(a.InternalGeometry, b.InternalGeometry, (g1, g2) => g1.Overlaps(g2));
        }

        /// <summary>
        /// Determines whether two geometries are completely disjoint (share no points in common).
        /// </summary>
        /// <param name="a">The first NTS geometry.</param>
        /// <param name="b">The second NTS geometry.</param>
        /// <returns>True if the geometries are disjoint; otherwise, false.</returns>
        public static bool Disjoint(NtsGeometry a, NtsGeometry b)
        {
            if (a == null) throw new ArgumentNullException(nameof(a));
            if (b == null) throw new ArgumentNullException(nameof(b));

            if (a.InternalGeometry.IsEmpty || b.InternalGeometry.IsEmpty)
                return true;

            return SafePredicate(a.InternalGeometry, b.InternalGeometry, (g1, g2) => g1.Disjoint(g2));
        }

        /// <summary>
        /// Determines whether two geometries are topologically equal (occupy the exact same point set).
        /// </summary>
        /// <param name="a">The first NTS geometry.</param>
        /// <param name="b">The second NTS geometry.</param>
        /// <returns>True if topologically equal; otherwise, false.</returns>
        public static bool Equals(NtsGeometry a, NtsGeometry b)
        {
            if (a == null) throw new ArgumentNullException(nameof(a));
            if (b == null) throw new ArgumentNullException(nameof(b));

            if (a.InternalGeometry.IsEmpty || b.InternalGeometry.IsEmpty)
                return false;

            return SafePredicate(a.InternalGeometry, b.InternalGeometry, (g1, g2) => g1.EqualsTopologically(g2));
        }

        /// <summary>
        /// Determines whether two geometries have identical structure and coordinates within the given tolerance.
        /// </summary>
        /// <param name="a">The first NTS geometry.</param>
        /// <param name="b">The second NTS geometry.</param>
        /// <param name="tolerance">Non-negative coordinate comparison tolerance (defaults to 0.0).</param>
        /// <returns>True if structurally equal within tolerance; otherwise, false.</returns>
        public static bool EqualsExact(
            NtsGeometry a,
            NtsGeometry b,
            [DefaultArgument("0.0")] double tolerance = 0.0)
        {
            if (a == null) throw new ArgumentNullException(nameof(a));
            if (b == null) throw new ArgumentNullException(nameof(b));
            if (double.IsNaN(tolerance) || double.IsInfinity(tolerance) || tolerance < 0)
                throw new ArgumentOutOfRangeException(nameof(tolerance), "Tolerance must be a finite number greater than or equal to 0.");

            if (a.InternalGeometry.IsEmpty || b.InternalGeometry.IsEmpty)
                return false;

            return SafePredicate(a.InternalGeometry, b.InternalGeometry, (g1, g2) => g1.EqualsExact(g2, tolerance));
        }

        /// <summary>
        /// Determines whether the minimum distance between two geometries is less than or equal to the specified distance.
        /// </summary>
        /// <param name="a">The first NTS geometry.</param>
        /// <param name="b">The second NTS geometry.</param>
        /// <param name="distance">Non-negative distance threshold.</param>
        /// <returns>True if within distance; otherwise, false.</returns>
        public static bool IsWithinDistance(NtsGeometry a, NtsGeometry b, double distance)
        {
            if (a == null) throw new ArgumentNullException(nameof(a));
            if (b == null) throw new ArgumentNullException(nameof(b));
            if (double.IsNaN(distance) || double.IsInfinity(distance) || distance < 0)
                throw new ArgumentOutOfRangeException(nameof(distance), "Distance must be a finite number greater than or equal to 0.");

            if (a.InternalGeometry.IsEmpty || b.InternalGeometry.IsEmpty)
                return false;

            return SafePredicate(a.InternalGeometry, b.InternalGeometry, (g1, g2) => g1.IsWithinDistance(g2, distance));
        }

        /// <summary>
        /// Evaluates whether the DE-9IM intersection matrix of two geometries matches the given 9-character pattern.
        /// </summary>
        /// <param name="a">The first NTS geometry.</param>
        /// <param name="b">The second NTS geometry.</param>
        /// <param name="pattern">9-character DE-9IM pattern using only '0', '1', '2', 'T', 'F', or '*'.</param>
        /// <returns>True if the intersection matrix matches the pattern; otherwise, false.</returns>
        public static bool Relate(NtsGeometry a, NtsGeometry b, string pattern)
        {
            if (a == null) throw new ArgumentNullException(nameof(a));
            if (b == null) throw new ArgumentNullException(nameof(b));
            if (pattern == null || pattern.Length != 9)
                throw new ArgumentException("DE-9IM pattern must be exactly 9 characters long using only '0', '1', '2', 'T', 'F', or '*'.", nameof(pattern));

            foreach (char c in pattern)
            {
                if ("012TF*tf".IndexOf(c) < 0)
                    throw new ArgumentException($"Invalid character '{c}' in DE-9IM pattern '{pattern}'. Allowed characters: '0', '1', '2', 'T', 'F', '*'.", nameof(pattern));
            }

            if (a.InternalGeometry.IsEmpty || b.InternalGeometry.IsEmpty)
                return false;

            string normalized = pattern.ToUpperInvariant();
            return SafePredicate(a.InternalGeometry, b.InternalGeometry, (g1, g2) => g1.Relate(g2, normalized));
        }

        #endregion

        #region Internal Resilient Predicate Helper

        private static bool SafePredicate(
            NetTopologySuite.Geometries.Geometry geomA,
            NetTopologySuite.Geometries.Geometry geomB,
            Func<NetTopologySuite.Geometries.Geometry, NetTopologySuite.Geometries.Geometry, bool> predicate)
        {
            return NtsGeometry.SafePredicate(geomA, geomB, predicate);
        }

        #endregion
    }
}