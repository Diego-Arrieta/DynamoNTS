using Autodesk.DesignScript.Runtime;
using DynamoServices;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DynGeometry = Autodesk.DesignScript.Geometry;
using NtsAlgo = NetTopologySuite.Algorithm;
using NtsBuffer = NetTopologySuite.Operation.Buffer;
using NtsDensify = NetTopologySuite.Densify;
using NtsDistance = NetTopologySuite.Operation.Distance;
using NtsGeometries = NetTopologySuite.Geometries;
using NtsLineMerge = NetTopologySuite.Operation.Linemerge;
using NtsPolygonize = NetTopologySuite.Operation.Polygonize;
using NtsSimplify = NetTopologySuite.Simplify;
using NtsSnap = NetTopologySuite.Operation.Overlay.Snap;
using NtsUnion = NetTopologySuite.Operation.Union;
using NtsUtilities = NetTopologySuite.Geometries.Utilities;
using NtsValid = NetTopologySuite.Operation.Valid;

namespace DynamoNTS.Geometry
{
    /// <summary>
    /// Abstract base class representing topological geometries backed by NetTopologySuite within Dynamo.
    /// </summary>
    public abstract class NtsGeometry
    {
        private NtsGeometries.Geometry _internalGeometry;

        [IsVisibleInDynamoLibrary(false)]
        private bool? _hasZ;

        /// <summary>
        /// Gets or sets the underlying NetTopologySuite geometry instance.
        /// </summary>
        [IsVisibleInDynamoLibrary(false)]
        internal NtsGeometries.Geometry InternalGeometry
        {
            get => _internalGeometry;
            set
            {
                _internalGeometry = value ?? throw new ArgumentNullException(nameof(value));
                _hasZ = null;
            }
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="NtsGeometry"/> class.
        /// </summary>
        /// <param name="geometry">The underlying NetTopologySuite geometry.</param>
        [IsVisibleInDynamoLibrary(false)]
        protected NtsGeometry(NtsGeometries.Geometry geometry)
        {
            _internalGeometry = geometry ?? throw new ArgumentNullException(nameof(geometry));
        }

        #region Spatial Metadata Properties

        /// <summary>
        /// Gets the formal OGC geometry type of this instance.
        /// </summary>
        public virtual NtsGeometryType GeometryType => this switch
        {
            NtsPoint => NtsGeometryType.Point,
            NtsLineString => NtsGeometryType.LineString,
            NtsPolygon => NtsGeometryType.Polygon,
            NtsMultiPoint => NtsGeometryType.MultiPoint,
            NtsMultiLineString => NtsGeometryType.MultiLineString,
            NtsMultiPolygon => NtsGeometryType.MultiPolygon,
            _ => NtsGeometryType.None
        };

        /// <summary>
        /// Indicates whether this geometry contains valid three-dimensional elevation coordinates (Z).
        /// </summary>
        public bool HasZ
        {
            get
            {
                if (_hasZ.HasValue) return _hasZ.Value;

                if (_internalGeometry == null || _internalGeometry.IsEmpty)
                {
                    _hasZ = false;
                    return false;
                }

                var filter = new HasZSequenceFilter();
                _internalGeometry.Apply(filter);

                _hasZ = filter.FoundZ;
                return _hasZ.Value;
            }
        }

        /// <summary>
        /// Indicates whether this geometry is three-dimensional.
        /// </summary>
        [IsVisibleInDynamoLibrary(false)]
        public bool Is3D => HasZ;

        /// <summary>
        /// Gets the coordinate dimension: 3 if elevation coordinates (Z) exist, otherwise 2.
        /// </summary>
        public int CoordinateDimension => HasZ ? 3 : 2;

        #endregion

        #region Dynamo Bridge Factories

        /// <summary>
        /// Converts any supported Dynamo geometry (Point, Curve, PolyCurve or Polygon) into its topological counterpart.
        /// Curves are discretized with the same tolerance criteria used by the PolyCurve conversion.
        /// </summary>
        /// <param name="geometry">The Dynamo geometry to convert.</param>
        /// <param name="keepZ">If true, preserves elevation (Z). Defaults to false (2D).</param>
        /// <param name="curveTolerance">Maximum allowable sagitta (chord height) when tessellating curves. Defaults to 0.01.</param>
        /// <returns name="geometry">The topological geometry, or null if the input type is not supported or null (a warning is raised).</returns>
        public static NtsGeometry? ByDynamoGeometry(
            object? geometry,
            [DefaultArgument("false")] bool keepZ = false,
            [DefaultArgument("0.01")] double curveTolerance = 0.01)
        {
            if (geometry == null)
            {
                LogWarningMessageEvents.OnLogWarningMessage(
                    "[DynamoNTS] Null geometry received. Accepted types: Point, Curve, PolyCurve, Polygon.");
                return null;
            }

            var converted = TryConvertDynamoGeometry(geometry, keepZ, curveTolerance);
            if (converted == null)
            {
                LogWarningMessageEvents.OnLogWarningMessage(
                    $"[DynamoNTS] Unsupported geometry type '{geometry.GetType().Name}'. " +
                    "Accepted types: Point, Curve, PolyCurve, Polygon. The node returned null.");
            }

            return converted;
        }

        /// <summary>
        /// Converts a list of Dynamo geometries into topological geometries while preserving order and list length.
        /// Non-convertible or null positions remain null and raise a warning per skipped item.
        /// </summary>
        /// <param name="geometries">The list of Dynamo geometries to convert.</param>
        /// <param name="keepZ">If true, preserves elevation (Z). Defaults to false (2D).</param>
        /// <param name="curveTolerance">Maximum allowable sagitta (chord height) when tessellating curves. Defaults to 0.01.</param>
        /// <returns name="geometries">Converted topological geometries in the same order, with null for unsupported entries.</returns>
        public static List<NtsGeometry?> ByDynamoGeometries(
            IList<object?> geometries,
            [DefaultArgument("false")] bool keepZ = false,
            [DefaultArgument("0.01")] double curveTolerance = 0.01)
        {
            if (geometries == null) throw new ArgumentNullException(nameof(geometries));

            var results = new List<NtsGeometry?>(geometries.Count);
            foreach (var item in geometries)
            {
                results.Add(ByDynamoGeometry(item, keepZ, curveTolerance));
            }

            return results;
        }

        /// <summary>
        /// Dispatches a supported Dynamo geometry to its NTS wrapper without emitting per-item warnings.
        /// Order of checks is significant because DesignScript Polygon derives from Curve.
        /// </summary>
        [IsVisibleInDynamoLibrary(false)]
        internal static NtsGeometry? TryConvertDynamoGeometry(object? geometry, bool keepZ, double curveTolerance)
        {
            if (geometry == null) return null;

            switch (geometry)
            {
                case DynGeometry.Point point:
                    return NtsPoint.ByPoint(point, keepZ);
                case DynGeometry.Polygon polygon:
                    return NtsPolygon.ByPolygon(polygon, keepZ);
                case DynGeometry.PolyCurve polyCurve:
                    return NtsLineString.ByPolyCurve(polyCurve, keepZ, curveTolerance);
                case DynGeometry.Curve curve:
                    return NtsLineString.ByCurve(curve, keepZ, curveTolerance);
                default:
                    return null;
            }
        }

        #endregion

        #region Action Nodes

        /// <summary>
        /// Converts this geometry back into native Dynamo geometry.
        /// Simple geometries return a single object (Point, PolyCurve or Polygon);
        /// multi-part or heterogeneous geometries return a flat list of Dynamo geometries.
        /// Polygon holes are omitted with a warning.
        /// </summary>
        /// <returns name="geometry">A Dynamo geometry, or a flat list of Dynamo geometries for multi-part results. Null if the geometry is empty.</returns>
        public object? ToDynamo()
        {
            if (InternalGeometry == null || InternalGeometry.IsEmpty) return null;

            switch (this)
            {
                case NtsPoint point:
                    return point.ToPoint();
                case NtsLineString lineString:
                    return lineString.ToPolyCurve();
                case NtsPolygon polygon:
                    return polygon.ToPolygon();
                case NtsMultiPoint multiPoint:
                    return multiPoint.ToPoints();
                case NtsMultiLineString multiLineString:
                    return multiLineString.ToPolyCurves();
                case NtsMultiPolygon multiPolygon:
                    return multiPolygon.ToPolygons();
                case NtsGeometryCollection collection:
                    var parts = new List<object>();
                    foreach (var part in collection.Geometries)
                    {
                        var converted = part.ToDynamo();
                        if (converted is IList nested)
                        {
                            foreach (var nestedItem in nested)
                            {
                                if (nestedItem != null) parts.Add(nestedItem);
                            }
                        }
                        else if (converted != null)
                        {
                            parts.Add(converted);
                        }
                    }
                    return parts;
                default:
                    return null;
            }
        }

        /// <summary>
        /// Computes the topological intersection between this geometry and another geometry.
        /// Retries with GeometryFixer if a TopologyException occurs.
        /// </summary>
        /// <param name="other">The target geometry to intersect with.</param>
        /// <returns>The resulting intersection geometry, or null if no intersection exists.</returns>
        public NtsGeometry? Intersection(NtsGeometry other)
        {
            if (other == null) throw new ArgumentNullException(nameof(other));

            var result = ExecuteOverlay(this.InternalGeometry, other.InternalGeometry, (a, b) => a.Intersection(b));
            return WrapGeometry(result);
        }

        /// <summary>
        /// Computes the topological difference between this geometry and another geometry (this - other).
        /// Retries with GeometryFixer if a TopologyException occurs.
        /// </summary>
        /// <param name="other">The geometry to subtract.</param>
        /// <returns>The resulting difference geometry, or null if the result is empty.</returns>
        public NtsGeometry? Difference(NtsGeometry other)
        {
            if (other == null) throw new ArgumentNullException(nameof(other));

            var result = ExecuteOverlay(this.InternalGeometry, other.InternalGeometry, (a, b) => a.Difference(b));
            return WrapGeometry(result);
        }

        /// <summary>
        /// Computes the topological union of this geometry and another geometry.
        /// Retries with GeometryFixer if a TopologyException occurs.
        /// </summary>
        /// <param name="other">The geometry to combine with this instance.</param>
        /// <returns>The resulting merged geometry, or null if the result is empty.</returns>
        public NtsGeometry? Union(NtsGeometry other)
        {
            if (other == null) throw new ArgumentNullException(nameof(other));

            var result = ExecuteOverlay(this.InternalGeometry, other.InternalGeometry, (a, b) => a.Union(b));
            return WrapGeometry(result);
        }

        /// <summary>
        /// Computes a buffer polygon around the geometry at the specified distance.
        /// Retries with GeometryFixer if a TopologyException occurs.
        /// </summary>
        /// <param name="distance">The buffer distance in coordinate reference system units.</param>
        /// <returns>The resulting buffered polygon geometry, or null if the result is empty.</returns>
        public NtsGeometry? Buffer(double distance)
        {
            var resultGeometry = ExecuteBuffer(this.InternalGeometry, distance);
            return WrapGeometry(resultGeometry);
        }

        /// <summary>
        /// Creates a two-dimensional copy of this geometry by clearing all elevation (Z) components.
        /// </summary>
        /// <returns>A strictly 2D clone of this geometry, or null if the source geometry is empty.</returns>
        public NtsGeometry? Force2D()
        {
            if (this.InternalGeometry == null || this.InternalGeometry.IsEmpty) return null;

            if (!this.HasZ)
            {
                var clone2D = WrapGeometry((NtsGeometries.Geometry)this.InternalGeometry.Copy());
                if (clone2D != null) clone2D._hasZ = false;
                return clone2D;
            }

            var cloned = (NtsGeometries.Geometry)this.InternalGeometry.Copy();
            var filter = new DropZFilter();
            cloned.Apply(filter);
            cloned.GeometryChanged();

            var wrapped = WrapGeometry(cloned);
            if (wrapped != null)
            {
                wrapped._hasZ = false;
            }

            return wrapped;
        }

        #endregion

        #region Query Nodes

        /// <summary>
        /// Computes the minimum Euclidean distance between this geometry and another geometry.
        /// </summary>
        /// <param name="other">The target geometry.</param>
        /// <returns>The minimum Euclidean distance in coordinate units.</returns>
        public double DistanceTo(NtsGeometry other)
        {
            if (other == null) throw new ArgumentNullException(nameof(other));

            return this.InternalGeometry.Distance(other.InternalGeometry);
        }

        #endregion

        #region Validation, Simplification, Envelopes & Proximity Nodes

        /// <summary>
        /// Checks whether this geometry is topologically valid according to OGC rules (no automatic repair).
        /// </summary>
        /// <returns name="isValid">True if valid; otherwise, false.</returns>
        public bool IsValid()
        {
            return InternalGeometry.IsValid;
        }

        /// <summary>
        /// Checks whether this geometry is topologically simple (no anomalous self-intersections).
        /// </summary>
        /// <returns name="isSimple">True if simple; otherwise, false.</returns>
        public bool IsSimple()
        {
            return InternalGeometry.IsSimple;
        }

        /// <summary>
        /// Returns the topological validation error message for this geometry, or null if it is valid.
        /// </summary>
        /// <returns name="message">Validation error description, or null when valid.</returns>
        public string? ValidationMessage()
        {
            var validOp = new NtsValid.IsValidOp(InternalGeometry);
            return validOp.IsValid ? null : validOp.ValidationError?.ToString();
        }

        /// <summary>
        /// Repairs an invalid geometry using GeometryFixer without mutating the input.
        /// Returns an equivalent copy if already valid (no warning), or null if empty.
        /// Throws if the geometry cannot be repaired into a valid result.
        /// </summary>
        /// <returns name="geometry">A valid copy of the geometry, or null if empty.</returns>
        public NtsGeometry? MakeValid()
        {
            if (InternalGeometry.IsEmpty) return null;

            if (InternalGeometry.IsValid)
                return WrapGeometry((NtsGeometries.Geometry)InternalGeometry.Copy());

            var repaired = NtsUtilities.GeometryFixer.Fix(InternalGeometry);
            if (repaired == null || !repaired.IsValid)
            {
                throw new InvalidOperationException(
                    $"Geometry could not be repaired: {ValidationMessage() ?? "unknown topology error"}.");
            }

            return WrapGeometry(repaired);
        }

        /// <summary>
        /// Simplifies this geometry using the Douglas-Peucker algorithm.
        /// Returns null with a warning if the simplification collapses the geometry to empty.
        /// </summary>
        /// <param name="distanceTolerance">Positive distance tolerance in geometry units.</param>
        /// <returns name="geometry">The simplified geometry, or null if collapsed to empty.</returns>
        public NtsGeometry? Simplify(double distanceTolerance)
        {
            ValidatePositiveFinite(distanceTolerance, nameof(distanceTolerance));
            if (InternalGeometry.IsEmpty) return null;

            var result = NtsSimplify.DouglasPeuckerSimplifier.Simplify(InternalGeometry, distanceTolerance);
            var wrapped = WrapGeometry(result);
            if (wrapped == null)
            {
                LogWarningMessageEvents.OnLogWarningMessage(
                    $"[DynamoNTS] Simplify with tolerance {distanceTolerance.ToString(CultureInfo.InvariantCulture)} collapsed the geometry to empty. Try reducing the tolerance.");
            }
            return wrapped;
        }

        /// <summary>
        /// Simplifies this geometry while preserving topological relationships and validity.
        /// Returns null with a warning if the simplification collapses the geometry to empty.
        /// </summary>
        /// <param name="distanceTolerance">Positive distance tolerance in geometry units.</param>
        /// <returns name="geometry">The simplified geometry, or null if collapsed to empty.</returns>
        public NtsGeometry? SimplifyTopologyPreserving(double distanceTolerance)
        {
            ValidatePositiveFinite(distanceTolerance, nameof(distanceTolerance));
            if (InternalGeometry.IsEmpty) return null;

            var result = NtsSimplify.TopologyPreservingSimplifier.Simplify(InternalGeometry, distanceTolerance);
            var wrapped = WrapGeometry(result);
            if (wrapped == null)
            {
                LogWarningMessageEvents.OnLogWarningMessage(
                    $"[DynamoNTS] SimplifyTopologyPreserving with tolerance {distanceTolerance.ToString(CultureInfo.InvariantCulture)} collapsed the geometry to empty. Try reducing the tolerance.");
            }
            return wrapped;
        }

        /// <summary>
        /// Inserts interpolated vertices along segments longer than the specified maximum length.
        /// </summary>
        /// <param name="maxSegmentLength">Positive maximum segment length in geometry units.</param>
        /// <returns name="geometry">The densified geometry, or null if empty.</returns>
        public NtsGeometry? Densify(double maxSegmentLength)
        {
            ValidatePositiveFinite(maxSegmentLength, nameof(maxSegmentLength));
            if (InternalGeometry.IsEmpty) return null;

            var result = NtsDensify.Densifier.Densify(InternalGeometry, maxSegmentLength);
            return WrapGeometry(result);
        }

        /// <summary>
        /// Computes the convex hull enclosing this geometry.
        /// Note: the convex hull of 2 distinct points is a LineString.
        /// </summary>
        /// <returns name="geometry">The convex hull geometry, or null if empty.</returns>
        public NtsGeometry? ConvexHull()
        {
            if (InternalGeometry.IsEmpty) return null;
            return WrapGeometry(InternalGeometry.ConvexHull());
        }

        /// <summary>
        /// Computes the axis-aligned bounding rectangle of this geometry as a polygon (or point/line for degenerate shapes).
        /// </summary>
        /// <returns name="geometry">The bounding envelope geometry, or null if empty.</returns>
        public NtsGeometry? EnvelopeRect()
        {
            if (InternalGeometry.IsEmpty) return null;
            return WrapGeometry(InternalGeometry.Envelope);
        }

        /// <summary>
        /// Computes the minimum bounding circle enclosing this geometry as a tessellated polygon.
        /// </summary>
        /// <returns name="geometry">The minimum bounding circle, or null if empty.</returns>
        public NtsGeometry? MinimumBoundingCircle()
        {
            if (InternalGeometry.IsEmpty) return null;
            var circle = new NtsAlgo.MinimumBoundingCircle(InternalGeometry).GetCircle();
            return WrapGeometry(circle);
        }

        /// <summary>
        /// Computes the minimum-area rotated bounding rectangle (oriented envelope / MBR) enclosing this geometry.
        /// </summary>
        /// <returns name="geometry">The minimum rotated rectangle, or null if empty.</returns>
        public NtsGeometry? MinimumRotatedRectangle()
        {
            if (InternalGeometry.IsEmpty) return null;
            var rect = NtsAlgo.MinimumDiameter.GetMinimumRectangle(InternalGeometry);
            return WrapGeometry(rect);
        }

        /// <summary>
        /// Returns a copy of this geometry with vertex order reversed.
        /// </summary>
        /// <returns name="geometry">The reversed geometry copy, or null if empty.</returns>
        public NtsGeometry? Reverse()
        {
            if (InternalGeometry.IsEmpty) return null;
            return WrapGeometry(InternalGeometry.Reverse());
        }

        /// <summary>
        /// Returns a copy of this geometry in canonical (normalized) orientation and vertex order without mutating the input.
        /// </summary>
        /// <returns name="geometry">The normalized geometry copy, or null if empty.</returns>
        public NtsGeometry? Normalize()
        {
            if (InternalGeometry.IsEmpty) return null;
            return WrapGeometry(InternalGeometry.Normalized());
        }

        /// <summary>
        /// Returns the point on this geometry that lies closest to the other geometry.
        /// </summary>
        /// <param name="other">The target geometry.</param>
        /// <returns name="point">Closest point on this geometry, or null if either geometry is empty.</returns>
        public NtsPoint? ClosestPoint(NtsGeometry other)
        {
            if (other == null) throw new ArgumentNullException(nameof(other));
            if (InternalGeometry.IsEmpty || other.InternalGeometry.IsEmpty) return null;

            var coords = NtsDistance.DistanceOp.NearestPoints(InternalGeometry, other.InternalGeometry);
            if (coords == null || coords.Length < 1) return null;

            var factory = InternalGeometry.Factory ?? NtsGeometries.GeometryFactory.Default;
            return new NtsPoint(factory.CreatePoint(coords[0]));
        }

        /// <summary>
        /// Returns the shortest line segment connecting this geometry and the other geometry (length equals DistanceTo).
        /// </summary>
        /// <param name="other">The target geometry.</param>
        /// <returns name="line">Shortest connecting line segment, or null if either geometry is empty.</returns>
        public NtsGeometry? ShortestLine(NtsGeometry other)
        {
            if (other == null) throw new ArgumentNullException(nameof(other));
            if (InternalGeometry.IsEmpty || other.InternalGeometry.IsEmpty) return null;

            var coords = NtsDistance.DistanceOp.NearestPoints(InternalGeometry, other.InternalGeometry);
            if (coords == null || coords.Length < 2) return null;

            var factory = InternalGeometry.Factory ?? NtsGeometries.GeometryFactory.Default;
            return WrapGeometry(factory.CreateLineString(new[] { coords[0], coords[1] }));
        }

        /// <summary>
        /// Snaps this geometry's own vertices and segments to each other within the given tolerance.
        /// Uses the GeometryFixer retry ladder if a TopologyException occurs.
        /// </summary>
        /// <param name="tolerance">Positive snapping tolerance.</param>
        /// <returns name="geometry">The self-snapped geometry, or null if empty.</returns>
        public NtsGeometry? Snap(double tolerance)
        {
            ValidatePositiveFinite(tolerance, nameof(tolerance));
            if (InternalGeometry.IsEmpty) return null;

            var result = ExecuteUnary(
                InternalGeometry,
                g => NtsSnap.GeometrySnapper.SnapToSelf(g, tolerance, true));
            return result == null ? null : WrapGeometry(result);
        }

        /// <summary>
        /// Snaps this geometry's vertices and segments to another reference geometry within the given tolerance.
        /// Uses the GeometryFixer retry ladder if a TopologyException occurs.
        /// </summary>
        /// <param name="other">The reference geometry to snap to.</param>
        /// <param name="tolerance">Positive snapping tolerance.</param>
        /// <returns name="geometry">The snapped geometry, or null if empty.</returns>
        public NtsGeometry? SnapTo(NtsGeometry other, double tolerance)
        {
            if (other == null) throw new ArgumentNullException(nameof(other));
            ValidatePositiveFinite(tolerance, nameof(tolerance));
            if (InternalGeometry.IsEmpty) return null;
            if (other.InternalGeometry.IsEmpty) return WrapGeometry((NtsGeometries.Geometry)InternalGeometry.Copy());

            var result = ExecuteOverlay(
                InternalGeometry,
                other.InternalGeometry,
                (a, b) => new NtsSnap.GeometrySnapper(a).SnapTo(b, tolerance));
            return result == null ? null : WrapGeometry(result);
        }

        /// <summary>
        /// Computes an offset curve parallel to a linear geometry (positive = left side, negative = right side).
        /// Uses the GeometryFixer retry ladder if a TopologyException occurs.
        /// Returns null with a warning if the offset collapses to empty.
        /// </summary>
        /// <param name="distance">Signed offset distance (positive left, negative right).</param>
        /// <returns name="geometry">The offset curve geometry, or null if empty.</returns>
        public NtsGeometry? OffsetCurve(double distance)
        {
            if (double.IsNaN(distance) || double.IsInfinity(distance))
                throw new ArgumentOutOfRangeException(nameof(distance), "Offset distance must be a finite number.");
            if (InternalGeometry.IsEmpty) return null;

            var result = ExecuteUnary(
                InternalGeometry,
                g => NtsBuffer.OffsetCurve.GetCurve(g, distance));
            var wrapped = result == null ? null : WrapGeometry(result);
            if (wrapped == null)
            {
                LogWarningMessageEvents.OnLogWarningMessage(
                    $"[DynamoNTS] OffsetCurve with distance {distance.ToString(CultureInfo.InvariantCulture)} produced an empty geometry.");
            }
            return wrapped;
        }

        /// <summary>
        /// Splits a linear or areal geometry using a valid linear cutter (LineString or MultiLineString).
        /// If the cutter does not intersect the target, returns a single-element list with a copy of the original geometry.
        /// </summary>
        /// <param name="cutter">Valid linear cutter geometry.</param>
        /// <returns name="parts">List of resulting geometry parts.</returns>
        public List<NtsGeometry> Split(NtsGeometry cutter)
        {
            if (cutter == null) throw new ArgumentNullException(nameof(cutter));
            if (cutter.InternalGeometry.IsEmpty)
                throw new ArgumentException("Cutter geometry cannot be empty.", nameof(cutter));
            if (cutter.InternalGeometry.Dimension != NtsGeometries.Dimension.Curve)
                throw new ArgumentException("Cutter must be a linear geometry (LineString or MultiLineString).", nameof(cutter));
            if (!cutter.InternalGeometry.IsValid)
                throw new ArgumentException($"Cutter geometry is not valid: {cutter.ValidationMessage() ?? "invalid topology"}.", nameof(cutter));

            if (InternalGeometry.IsEmpty) return new List<NtsGeometry>();

            var dim = InternalGeometry.Dimension;
            if (dim != NtsGeometries.Dimension.Curve && dim != NtsGeometries.Dimension.Surface)
                throw new ArgumentException("Split supports only linear and areal target geometries.");

            if (!SafePredicate(InternalGeometry, cutter.InternalGeometry, (a, b) => a.Intersects(b)))
            {
                var copy = WrapGeometry((NtsGeometries.Geometry)InternalGeometry.Copy());
                return copy != null ? new List<NtsGeometry> { copy } : new List<NtsGeometry>();
            }

            if (dim == NtsGeometries.Dimension.Curve)
            {
                var diff = ExecuteOverlay(InternalGeometry, cutter.InternalGeometry, (a, b) => a.Difference(b));
                var parts = new List<NtsGeometry>();
                if (diff != null && !diff.IsEmpty)
                {
                    CollectLines(diff, parts);
                }

                if (parts.Count == 0)
                {
                    var copy = WrapGeometry((NtsGeometries.Geometry)InternalGeometry.Copy());
                    if (copy != null) parts.Add(copy);
                }
                return parts;
            }

            var noded = ExecuteOverlay(InternalGeometry.Boundary, cutter.InternalGeometry, (a, b) => a.Union(b));
            if (noded == null || noded.IsEmpty)
            {
                var copy = WrapGeometry((NtsGeometries.Geometry)InternalGeometry.Copy());
                return copy != null ? new List<NtsGeometry> { copy } : new List<NtsGeometry>();
            }

            var polygonizer = new NtsPolygonize.Polygonizer();
            polygonizer.Add(noded);

            var resultParts = new List<NtsGeometry>();
            foreach (var rawPoly in polygonizer.GetPolygons())
            {
                if (rawPoly is NtsGeometries.Polygon poly && !poly.IsEmpty &&
                    SafePredicate(InternalGeometry, poly.InteriorPoint, (a, p) => a.Covers(p)))
                {
                    resultParts.Add(new NtsPolygon(poly));
                }
            }

            if (resultParts.Count == 0)
            {
                var copy = WrapGeometry((NtsGeometries.Geometry)InternalGeometry.Copy());
                if (copy != null) resultParts.Add(copy);
            }

            return resultParts;
        }

        #endregion

        #region Batch Geometry Operations

        /// <summary>
        /// Computes the unary union (GIS dissolve) of a list of geometries.
        /// Null or empty entries are skipped with a warning. Uses the GeometryFixer retry ladder on TopologyException.
        /// </summary>
        /// <param name="geometries">Collection of geometries to union/dissolve.</param>
        /// <returns name="geometry">The combined geometry, or null if the result is empty.</returns>
        public static NtsGeometry? UnaryUnion(IEnumerable<NtsGeometry> geometries)
        {
            var valid = ExtractValidGeometries(geometries, nameof(geometries));
            var result = ExecuteBatchUnion(valid);
            return result == null ? null : WrapGeometry(result);
        }

        /// <summary>
        /// Merges contiguous linear geometries at shared endpoints into longer LineStrings.
        /// Null or empty entries are skipped with a warning.
        /// </summary>
        /// <param name="geometries">Collection of linear geometries to merge.</param>
        /// <returns name="geometry">Merged LineString or MultiLineString, or null if no lines could be merged.</returns>
        public static NtsGeometry? LineMerge(IEnumerable<NtsGeometry> geometries)
        {
            var valid = ExtractValidGeometries(geometries, nameof(geometries));
            var merger = new NtsLineMerge.LineMerger();
            merger.Add(valid);

            var merged = merger.GetMergedLineStrings();
            if (merged == null || merged.Count == 0) return null;

            return WrapGeometry(NtsGeometries.GeometryFactory.Default.BuildGeometry(merged));
        }

        /// <summary>
        /// Nodes a collection of linear geometries so that all intersections become explicit vertices/split segments.
        /// Null or empty entries are skipped with a warning. Uses the GeometryFixer retry ladder on TopologyException.
        /// </summary>
        /// <param name="geometries">Collection of linear geometries to node.</param>
        /// <returns name="geometry">The noded linework, or null if empty.</returns>
        public static NtsGeometry? NodeLines(IEnumerable<NtsGeometry> geometries)
        {
            var valid = ExtractValidGeometries(geometries, nameof(geometries));
            var result = ExecuteBatchUnion(valid);
            return result == null ? null : WrapGeometry(result);
        }

        /// <summary>
        /// Builds polygons from a collection of closed linework.
        /// Non-polygonizable edges (dangles, cut edges, invalid rings) are discarded with a warning.
        /// </summary>
        /// <param name="geometries">Collection of boundary geometries.</param>
        /// <param name="includeHoles">If true (default), nested rings become interior holes; if false, only exterior rings are kept.</param>
        /// <returns name="geometry">The constructed Polygon or MultiPolygon, or null if no polygons could be formed.</returns>
        public static NtsGeometry? Polygonize(
            IEnumerable<NtsGeometry> geometries,
            [DefaultArgument("true")] bool includeHoles = true)
        {
            var valid = ExtractValidGeometries(geometries, nameof(geometries));
            var polygonizer = new NtsPolygonize.Polygonizer(extractOnlyPolygonal: true);
            polygonizer.Add(valid);

            int rejected = polygonizer.GetDangles().Count
                         + polygonizer.GetCutEdges().Count
                         + polygonizer.GetInvalidRingLines().Count;
            if (rejected > 0)
            {
                LogWarningMessageEvents.OnLogWarningMessage(
                    $"[DynamoNTS] Polygonize discarded {rejected} non-polygonizable edge(s) (dangles, cut edges, or invalid rings).");
            }

            var rawPolys = polygonizer.GetPolygons();
            if (rawPolys == null || rawPolys.Count == 0) return null;

            var factory = NtsGeometries.GeometryFactory.Default;
            var outputPolys = includeHoles
                ? rawPolys.ToList()
                : rawPolys
                    .OfType<NtsGeometries.Polygon>()
                    .Select(p => (NtsGeometries.Geometry)factory.CreatePolygon(factory.CreateLinearRing(p.ExteriorRing.CoordinateSequence)))
                    .ToList();

            if (outputPolys.Count == 0) return null;
            return WrapGeometry(factory.BuildGeometry(outputPolys));
        }

        #endregion

        #region Helper Methods

        /// <summary>
        /// Wraps a raw NetTopologySuite geometry instance into its corresponding DynamoNTS wrapper class.
        /// Flattens heterogeneous or nested GeometryCollections to their dominant spatial dimension.
        /// </summary>
        /// <param name="ntsGeometry">The raw NetTopologySuite geometry.</param>
        /// <returns>The corresponding typed <see cref="NtsGeometry"/> instance, or null if empty.</returns>
        [IsVisibleInDynamoLibrary(false)]
        internal static NtsGeometry? WrapGeometry(NtsGeometries.Geometry ntsGeometry)
        {
            if (ntsGeometry == null || ntsGeometry.IsEmpty) return null;

            if (ntsGeometry is NtsGeometries.Point p) return new NtsPoint(p);
            if (ntsGeometry is NtsGeometries.LineString ls) return new NtsLineString(ls);
            if (ntsGeometry is NtsGeometries.Polygon poly) return new NtsPolygon(poly);

            if (ntsGeometry is NtsGeometries.MultiPoint mp) return new NtsMultiPoint(mp);
            if (ntsGeometry is NtsGeometries.MultiLineString mls) return new NtsMultiLineString(mls);
            if (ntsGeometry is NtsGeometries.MultiPolygon mpoly) return new NtsMultiPolygon(mpoly);

            if (ntsGeometry is NtsGeometries.GeometryCollection gc)
            {
                var polys = new List<NtsGeometries.Polygon>();
                var lines = new List<NtsGeometries.LineString>();
                var points = new List<NtsGeometries.Point>();

                FlattenGeometryCollection(gc, polys, lines, points);

                int dimensionsCount = (polys.Count > 0 ? 1 : 0)
                                    + (lines.Count > 0 ? 1 : 0)
                                    + (points.Count > 0 ? 1 : 0);

                // Caso Mixto: sin pérdida de geometrías usando NtsGeometryCollection
                if (dimensionsCount > 1)
                {
                    var children = new List<NtsGeometry>();
                    foreach (var pItem in polys) children.Add(new NtsPolygon(pItem));
                    foreach (var lItem in lines) children.Add(new NtsLineString(lItem));
                    foreach (var ptItem in points) children.Add(new NtsPoint(ptItem));

                    return new NtsGeometryCollection(gc, children);
                }

                var factory = ntsGeometry.Factory ?? NtsGeometries.GeometryFactory.Default;

                if (polys.Count > 0)
                {
                    if (polys.Count == 1) return new NtsPolygon(polys[0]);
                    return new NtsMultiPolygon(factory.CreateMultiPolygon(polys.ToArray()));
                }

                if (lines.Count > 0)
                {
                    if (lines.Count == 1) return new NtsLineString(lines[0]);
                    return new NtsMultiLineString(factory.CreateMultiLineString(lines.ToArray()));
                }

                if (points.Count > 0)
                {
                    if (points.Count == 1) return new NtsPoint(points[0]);
                    return new NtsMultiPoint(factory.CreateMultiPoint(points.ToArray()));
                }

                return null;
            }

            throw new NotSupportedException($"The geometry type '{ntsGeometry.GeometryType}' is not currently supported in Dynamo wrapper classes.");
        }
        private static void FlattenGeometryCollection(
            NtsGeometries.Geometry geom,
            List<NtsGeometries.Polygon> polys,
            List<NtsGeometries.LineString> lines,
            List<NtsGeometries.Point> points)
        {
            if (geom == null || geom.IsEmpty) return;

            if (geom is NtsGeometries.Polygon p)
            {
                polys.Add(p);
            }
            else if (geom is NtsGeometries.LineString ls)
            {
                lines.Add(ls);
            }
            else if (geom is NtsGeometries.Point pt)
            {
                points.Add(pt);
            }
            else if (geom is NtsGeometries.MultiPolygon mp)
            {
                for (int i = 0; i < mp.NumGeometries; i++)
                {
                    if (mp.GetGeometryN(i) is NtsGeometries.Polygon poly) polys.Add(poly);
                }
            }
            else if (geom is NtsGeometries.MultiLineString mls)
            {
                for (int i = 0; i < mls.NumGeometries; i++)
                {
                    if (mls.GetGeometryN(i) is NtsGeometries.LineString l) lines.Add(l);
                }
            }
            else if (geom is NtsGeometries.MultiPoint mpts)
            {
                for (int i = 0; i < mpts.NumGeometries; i++)
                {
                    if (mpts.GetGeometryN(i) is NtsGeometries.Point p0) points.Add(p0);
                }
            }
            else if (geom is NtsGeometries.GeometryCollection gc)
            {
                for (int i = 0; i < gc.NumGeometries; i++)
                {
                    FlattenGeometryCollection(gc.GetGeometryN(i), polys, lines, points);
                }
            }
        }

        #endregion

        #region Internal Sequence Filters

        private class HasZSequenceFilter : NtsGeometries.ICoordinateSequenceFilter
        {
            public bool FoundZ { get; private set; }
            public bool Done => FoundZ;
            public bool GeometryChanged => false;

            public void Filter(NtsGeometries.CoordinateSequence seq, int i)
            {
                if (seq.HasZ && !double.IsNaN(seq.GetZ(i)))
                {
                    FoundZ = true;
                }
            }
        }

        private class DropZFilter : NtsGeometries.ICoordinateSequenceFilter
        {
            public bool Done => false;
            public bool GeometryChanged { get; private set; }

            public void Filter(NtsGeometries.CoordinateSequence seq, int i)
            {
                if (!seq.HasZ) return;

                seq.SetZ(i, double.NaN);
                GeometryChanged = true;
            }
        }

        #endregion

        #region Boolean Robustness Helpers

        private static NtsGeometries.Geometry? ExecuteOverlay(
            NtsGeometries.Geometry geomA,
            NtsGeometries.Geometry geomB,
            Func<NtsGeometries.Geometry, NtsGeometries.Geometry, NtsGeometries.Geometry> operation)
        {
            try
            {
                return operation(geomA, geomB);
            }
            catch (NtsGeometries.TopologyException)
            {
                var fixedA = geomA.IsValid ? geomA : NtsUtilities.GeometryFixer.Fix(geomA);
                var fixedB = geomB.IsValid ? geomB : NtsUtilities.GeometryFixer.Fix(geomB);

                try
                {
                    return operation(fixedA, fixedB);
                }
                catch (NtsGeometries.TopologyException)
                {
                    fixedA = NtsUtilities.GeometryFixer.Fix(geomA);
                    fixedB = NtsUtilities.GeometryFixer.Fix(geomB);
                    return operation(fixedA, fixedB);
                }
            }
        }

        private static NtsGeometries.Geometry? ExecuteUnary(
            NtsGeometries.Geometry geom,
            Func<NtsGeometries.Geometry, NtsGeometries.Geometry> operation)
        {
            try
            {
                return operation(geom);
            }
            catch (NtsGeometries.TopologyException)
            {
                var fixedGeom = NtsUtilities.GeometryFixer.Fix(geom);
                return operation(fixedGeom);
            }
        }

        private static NtsGeometries.Geometry? ExecuteBatchUnion(IList<NtsGeometries.Geometry> geoms)
        {
            try
            {
                return NtsUnion.UnaryUnionOp.Union(geoms);
            }
            catch (NtsGeometries.TopologyException)
            {
                var fixedInvalid = geoms.Select(g => g.IsValid ? g : NtsUtilities.GeometryFixer.Fix(g)).ToList();
                try
                {
                    return NtsUnion.UnaryUnionOp.Union(fixedInvalid);
                }
                catch (NtsGeometries.TopologyException)
                {
                    var fixedAll = geoms.Select(g => NtsUtilities.GeometryFixer.Fix(g)).ToList();
                    return NtsUnion.UnaryUnionOp.Union(fixedAll);
                }
            }
        }

        private static List<NtsGeometries.Geometry> ExtractValidGeometries(IEnumerable<NtsGeometry> geometries, string paramName)
        {
            if (geometries == null) throw new ArgumentNullException(paramName);

            var all = geometries.ToList();
            var valid = all
                .Where(g => g?.InternalGeometry != null && !g.InternalGeometry.IsEmpty)
                .Select(g => g.InternalGeometry)
                .ToList();

            int skipped = all.Count - valid.Count;
            if (skipped > 0)
            {
                LogWarningMessageEvents.OnLogWarningMessage(
                    $"[DynamoNTS] {skipped} of {all.Count} geometr(ies) were null or empty and were skipped.");
            }

            if (valid.Count == 0)
                throw new ArgumentException("At least one valid non-empty geometry is required.", paramName);

            return valid;
        }

        private static void ValidatePositiveFinite(double value, string paramName)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0)
                throw new ArgumentOutOfRangeException(paramName, "Value must be a finite number greater than 0.");
        }

        private static void CollectLines(NtsGeometries.Geometry geom, List<NtsGeometry> target)
        {
            if (geom is NtsGeometries.LineString ls && !ls.IsEmpty)
            {
                target.Add(new NtsLineString(ls));
            }
            else if (geom is NtsGeometries.GeometryCollection gc)
            {
                for (int i = 0; i < gc.NumGeometries; i++)
                {
                    CollectLines(gc.GetGeometryN(i), target);
                }
            }
        }

        private static NtsGeometries.Geometry? ExecuteBuffer(NtsGeometries.Geometry geom, double distance)
        {
            try
            {
                return geom.Buffer(distance);
            }
            catch (NtsGeometries.TopologyException)
            {
                var fixedGeom = NtsUtilities.GeometryFixer.Fix(geom);
                return fixedGeom.Buffer(distance);
            }
        }

        /// <summary>
        /// Evaluates a topological predicate, repairing invalid geometries with GeometryFixer when it fails.
        /// Shared by the relation predicates and the layer spatial queries so both behave identically on imperfect data.
        /// </summary>
        [IsVisibleInDynamoLibrary(false)]
        internal static bool SafePredicate(
            NtsGeometries.Geometry geomA,
            NtsGeometries.Geometry geomB,
            Func<NtsGeometries.Geometry, NtsGeometries.Geometry, bool> predicate)
        {
            try
            {
                return predicate(geomA, geomB);
            }
            catch (NtsGeometries.TopologyException)
            {
                var fixedA = geomA.IsValid ? geomA : NtsUtilities.GeometryFixer.Fix(geomA);
                var fixedB = geomB.IsValid ? geomB : NtsUtilities.GeometryFixer.Fix(geomB);

                try
                {
                    return predicate(fixedA, fixedB);
                }
                catch (NtsGeometries.TopologyException)
                {
                    fixedA = NtsUtilities.GeometryFixer.Fix(geomA);
                    fixedB = NtsUtilities.GeometryFixer.Fix(geomB);
                    return predicate(fixedA, fixedB);
                }
            }
        }

        #endregion

        /// <inheritdoc />
        public override string ToString()
        {
            string dim = HasZ ? "3D" : "2D";
            var inv = CultureInfo.InvariantCulture;

            switch (this)
            {
                case NtsPoint pt:
                    if (HasZ)
                        return string.Format(inv, "NtsPoint({0}, X={1:G6}, Y={2:G6}, Z={3:G6})", dim, pt.X, pt.Y, pt.Z);
                    return string.Format(inv, "NtsPoint({0}, X={1:G6}, Y={2:G6})", dim, pt.X, pt.Y);
                case NtsLineString ls:
                    return string.Format(inv, "NtsLineString({0}, Length={1:G6})", dim, ls.Length);
                case NtsPolygon poly:
                    return poly.HasHoles
                        ? string.Format(inv, "NtsPolygon({0}, Area={1:G6}, Holes={2})", dim, poly.Area, poly.HoleCount)
                        : string.Format(inv, "NtsPolygon({0}, Area={1:G6})", dim, poly.Area);
                case NtsMultiPoint mp:
                    return string.Format(inv, "NtsMultiPoint({0}, Count={1})", dim, mp.Count);
                case NtsMultiLineString mls:
                    return string.Format(inv, "NtsMultiLineString({0}, Count={1}, Length={2:G6})", dim, mls.Count, mls.Length);
                case NtsMultiPolygon mpoly:
                    return string.Format(inv, "NtsMultiPolygon({0}, Count={1}, Area={2:G6})", dim, mpoly.Count, mpoly.Area);
                case NtsGeometryCollection gc:
                    return string.Format(inv, "NtsGeometryCollection({0}, Count={1})", dim, gc.Count);
                default:
                    return $"{GetType().Name}({dim}, Type={GeometryType})";
            }
        }
    }
}