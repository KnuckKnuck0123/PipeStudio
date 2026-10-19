using System;
using System.Collections.Generic;
using System.Linq;
using Rhino;
using Rhino.Geometry;
using Rhino.Geometry.Intersect;

namespace PipeStudio
{
    /// <summary>Exact, low complexity solids for constant rectangular straight rail networks.</summary>
    internal static class LinearAssemblyBuilder
    {
        private sealed class Span
        {
            internal Point3d A, B;
            internal readonly List<double> Cuts = new List<double> { 0, 1 };
            internal Vector3d Direction => B - A;
        }

        private sealed class Edge
        {
            internal int A, B;
            internal Vector3d X, Y, Tangent;
        }

        internal static bool TryBuild(RhinoDoc doc, IList<Guid> rails, ProfileSettings settings, out GeometryBatch batch)
        {
            if (settings.JoinMembers) return TryBuildJoined(doc, rails, settings, out batch);
            batch = null;
            if (rails.Count == 0 || rails.Any(id =>
                (doc.Objects.FindId(id)?.Geometry as Curve)?.IsClosed != true)) return false;
            // A native closed sweep can distort the section near its relocated
            // seam. Build each straight border exactly without joining rails.
            var perRailSettings = settings.Clone();
            perRailSettings.JoinMembers = true;
            var result = new GeometryBatch();
            try
            {
                foreach (var id in rails)
                {
                    GeometryBatch part;
                    if (!TryBuildJoined(doc, new[] { id }, perRailSettings, out part)) return false;
                    using (part)
                    {
                        foreach (var member in part.Members)
                        {
                            member.RailId = id;
                            result.Members.Add(member);
                        }
                        part.Members.Clear();
                    }
                }
                batch = result;
                return true;
            }
            finally { if (batch == null) result.Dispose(); }
        }

        private static bool TryBuildJoined(RhinoDoc doc, IList<Guid> rails, ProfileSettings settings, out GeometryBatch batch)
        {
            batch = null;
            if (!settings.JoinMembers || !settings.SupportsSectionOffset || !settings.CapEnds ||
                settings.Placement != SectionPlacement.Center || settings.OffsetX != 0 || settings.OffsetY != 0 ||
                settings.Validate() != null || rails.Count == 0) return false;
            var stations = settings.AllStations();
            if (stations.Any(s => Math.Abs(s.Scale - stations[0].Scale) > 1e-9)) return false;
            var owned = new List<Brep>();
            var result = new GeometryBatch();
            try
            {
                double tolerance = doc.ModelAbsoluteTolerance;
                var spans = new List<Span>();
                foreach (var id in rails)
                {
                    var curve = doc.Objects.FindId(id)?.Geometry as Curve;
                    if (curve == null || !curve.IsValid || !Extract(curve, spans, tolerance)) return false;
                }
                // Bound quadratic topology work; general sweeps remain available beyond this limit.
                if (spans.Count == 0 || spans.Count > 2000) return false;
                for (int i = 0; i < spans.Count; i++)
                for (int j = i + 1; j < spans.Count; j++)
                {
                    var a = spans[i]; var b = spans[j];
                    if (!BoundsMeet(a, b, tolerance)) continue;
                    ProjectEndpoint(a.A, b, tolerance);
                    ProjectEndpoint(a.B, b, tolerance);
                    ProjectEndpoint(b.A, a, tolerance);
                    ProjectEndpoint(b.B, a, tolerance);
                    double ta, tb;
                    if (Intersection.LineLine(new Line(a.A, a.B), new Line(b.A, b.B), out ta, out tb, tolerance, true))
                    {
                        a.Cuts.Add(Math.Max(0, Math.Min(1, ta)));
                        b.Cuts.Add(Math.Max(0, Math.Min(1, tb)));
                    }
                }
                var nodes = new List<Point3d>();
                var edges = new List<Edge>();
                var unique = new HashSet<long>();
                foreach (var span in spans)
                {
                    span.Cuts.Sort();
                    var previous = span.A;
                    foreach (double t in span.Cuts.Skip(1))
                    {
                        var next = span.A + t * span.Direction;
                        if (previous.DistanceTo(next) <= tolerance) continue;
                        int a = Node(nodes, previous, tolerance), b = Node(nodes, next, tolerance);
                        previous = next;
                        if (a == b) continue;
                        long key = ((long)Math.Min(a, b) << 32) | (uint)Math.Max(a, b);
                        if (!unique.Add(key)) continue;
                        // A canonical direction makes reversed duplicates and independent rails agree.
                        if (Compare(nodes[a], nodes[b]) > 0) { int swap = a; a = b; b = swap; }
                        var tangent = nodes[b] - nodes[a]; tangent.Unitize();
                        var up = Math.Abs(tangent * Vector3d.ZAxis) > 0.999999 ? Vector3d.YAxis : Vector3d.ZAxis;
                        var x = Vector3d.CrossProduct(up, tangent); x.Unitize();
                        var y = Vector3d.CrossProduct(tangent, x); y.Unitize();
                        double angle = settings.RotationDegrees * Math.PI / 180.0;
                        x.Rotate(angle, tangent); y.Rotate(angle, tangent);
                        edges.Add(new Edge { A = a, B = b, X = x, Y = y, Tangent = tangent });
                    }
                }
                if (edges.Count == 0 || edges.Count > 4000) return false;
                var incident = new List<int>[nodes.Count];
                for (int i = 0; i < nodes.Count; i++) incident[i] = new List<int>();
                for (int i = 0; i < edges.Count; i++) { incident[edges[i].A].Add(i); incident[edges[i].B].Add(i); }
                ReframePlanarComponents(nodes, edges, incident, settings.RotationDegrees, tolerance);
                var outline = ProfileCatalog.GetOutline(settings);
                double halfWidth = outline.Max(p => Math.Abs(p[0])) * settings.StartScale;
                double halfHeight = outline.Max(p => Math.Abs(p[1])) * settings.StartScale;
                var boxes = new Brep[edges.Count];
                for (int i = 0; i < edges.Count; i++)
                {
                    var edge = edges[i];
                    double start = Extension(edge, incident[edge.A], edges, halfWidth, halfHeight, tolerance);
                    double end = Extension(edge, incident[edge.B], edges, halfWidth, halfHeight, tolerance);
                    var plane = new Plane(nodes[edge.A], edge.X, edge.Y);
                    var box = new Box(plane, new Interval(-halfWidth, halfWidth), new Interval(-halfHeight, halfHeight),
                        new Interval(-start, nodes[edge.A].DistanceTo(nodes[edge.B]) + end)).ToBrep();
                    if (box == null || !box.IsValid || !box.IsSolid) { box?.Dispose(); return false; }
                    boxes[i] = box; owned.Add(box);
                }
                var visited = new bool[edges.Count];
                for (int seed = 0; seed < edges.Count; seed++)
                {
                    if (visited[seed]) continue;
                    var component = new List<Brep>();
                    var queue = new Queue<int>(); queue.Enqueue(seed); visited[seed] = true;
                    while (queue.Count > 0)
                    {
                        int index = queue.Dequeue(); var edge = edges[index]; component.Add(boxes[index]);
                        foreach (int node in new[] { edge.A, edge.B })
                        foreach (int neighbor in incident[node])
                            if (!visited[neighbor]) { visited[neighbor] = true; queue.Enqueue(neighbor); }
                    }
                    Brep body;
                    if (component.Count == 1) { body = component[0]; owned.Remove(body); }
                    else
                    {
                        var union = Brep.CreateBooleanUnion(component, tolerance);
                        if (union == null) return false;
                        owned.AddRange(union.Where(b => b != null));
                        if (union.Length != 1 || union[0] == null || !union[0].IsValid || !union[0].IsSolid) return false;
                        body = union[0]; owned.Remove(body);
                    }
                    var member = new GeneratedMember { RailId = Guid.Empty };
                    member.Breps.Add(body); result.Members.Add(member);
                    body.MergeCoplanarFaces(tolerance);
                    body.Compact();
                    if (!body.IsValid || !body.IsSolid) return false;
                    if (body.SolidOrientation == BrepSolidOrientation.Inward) body.Flip();
                }
                // Separate rail graphs can still intersect once their finite sections are built.
                // Union those solids together while allowing genuinely disjoint assemblies.
                if (result.Members.Count > 1)
                {
                    var union = Brep.CreateBooleanUnion(result.Members.SelectMany(m => m.Breps), tolerance);
                    if (union == null || union.Length == 0) return false;
                    owned.AddRange(union.Where(b => b != null));
                    if (union.Any(b => b == null || !b.IsValid || !b.IsSolid)) return false;
                    foreach (var body in union)
                    {
                        body.MergeCoplanarFaces(tolerance);
                        body.Compact();
                        if (!body.IsValid || !body.IsSolid) return false;
                        if (body.SolidOrientation == BrepSolidOrientation.Inward) body.Flip();
                    }
                    result.Dispose();
                    foreach (var body in union)
                    {
                        var member = new GeneratedMember { RailId = Guid.Empty };
                        member.Breps.Add(body); result.Members.Add(member); owned.Remove(body);
                    }
                }
                batch = result;
                return true;
            }
            catch { return false; }
            finally
            {
                foreach (var body in owned) body.Dispose();
                if (batch == null) result.Dispose();
            }
        }

        private static double Extension(Edge current, List<int> incident, List<Edge> edges, double w, double h, double tolerance)
        {
            if (incident.Count < 2) return 0;
            double extension = 2 * tolerance;
            foreach (int index in incident)
            {
                var other = edges[index];
                extension = Math.Max(extension, Math.Abs(other.X * current.Tangent) * w + Math.Abs(other.Y * current.Tangent) * h);
            }
            return extension;
        }

        // Closed planar frames use their own plane for profile depth, just as the
        // individual border sweep does. World up remains the reference for a
        // spatial network or a component consisting only of collinear members.
        private static void ReframePlanarComponents(List<Point3d> nodes, List<Edge> edges,
            List<int>[] incident, double rotation, double tolerance)
        {
            var visited = new bool[edges.Count];
            for (int seed = 0; seed < edges.Count; ++seed)
            {
                if (visited[seed]) continue;
                var component = new List<int>();
                var indices = new HashSet<int>();
                var queue = new Queue<int>();
                queue.Enqueue(seed); visited[seed] = true;
                while (queue.Count > 0)
                {
                    int index = queue.Dequeue();
                    component.Add(index);
                    foreach (int node in new[] { edges[index].A, edges[index].B })
                    {
                        indices.Add(node);
                        foreach (int neighbor in incident[node])
                            if (!visited[neighbor]) { visited[neighbor] = true; queue.Enqueue(neighbor); }
                    }
                }
                var points = indices.Select(i => nodes[i]).ToArray();
                if (points.Length < 3) continue;
                var origin = points[0];
                var farthest = points.OrderByDescending(p => p.DistanceToSquared(origin)).First();
                var baseline = farthest - origin;
                double length = baseline.Length;
                if (length <= tolerance || !points.Any(p =>
                    Vector3d.CrossProduct(baseline, p - origin).Length > tolerance * length)) continue;
                Plane plane;
                if (Plane.FitPlaneToPoints(points, out plane) != PlaneFitResult.Success ||
                    points.Any(p => Math.Abs(plane.DistanceTo(p)) > tolerance)) continue;
                var normal = plane.Normal;
                // The fit can reverse its normal when input order changes.
                double dominant = Math.Abs(normal.X) >= Math.Abs(normal.Y) && Math.Abs(normal.X) >= Math.Abs(normal.Z)
                    ? normal.X : Math.Abs(normal.Y) >= Math.Abs(normal.Z) ? normal.Y : normal.Z;
                if (dominant < 0) normal = -normal;
                foreach (int index in component)
                {
                    var edge = edges[index];
                    var x = Vector3d.CrossProduct(normal, edge.Tangent);
                    if (!x.Unitize()) continue;
                    var y = Vector3d.CrossProduct(edge.Tangent, x); y.Unitize();
                    double angle = rotation * Math.PI / 180.0;
                    x.Rotate(angle, edge.Tangent); y.Rotate(angle, edge.Tangent);
                    edge.X = x; edge.Y = y;
                }
            }
        }

        private static bool Extract(Curve curve, List<Span> spans, double tolerance)
        {
            Polyline polyline;
            if (curve.TryGetPolyline(out polyline))
            {
                for (int i = 1; i < polyline.Count; i++) Add(spans, polyline[i - 1], polyline[i], tolerance);
                return true;
            }
            if (curve.IsLinear(tolerance)) { Add(spans, curve.PointAtStart, curve.PointAtEnd, tolerance); return true; }
            var polycurve = curve as PolyCurve;
            if (polycurve == null) return false;
            for (int i = 0; i < polycurve.SegmentCount; i++)
                if (!Extract(polycurve.SegmentCurve(i), spans, tolerance)) return false;
            return true;
        }

        private static void Add(List<Span> spans, Point3d a, Point3d b, double tolerance)
        { if (a.DistanceTo(b) > tolerance) spans.Add(new Span { A = a, B = b }); }

        private static int Node(List<Point3d> nodes, Point3d point, double tolerance)
        {
            for (int i = 0; i < nodes.Count; i++) if (nodes[i].DistanceTo(point) <= tolerance) return i;
            nodes.Add(point); return nodes.Count - 1;
        }

        private static int Compare(Point3d a, Point3d b)
        {
            int x = a.X.CompareTo(b.X); if (x != 0) return x;
            int y = a.Y.CompareTo(b.Y); return y != 0 ? y : a.Z.CompareTo(b.Z);
        }

        private static void ProjectEndpoint(Point3d point, Span span, double tolerance)
        {
            var direction = span.Direction;
            double t = ((point - span.A) * direction) / direction.SquareLength;
            if (t < 0 || t > 1) return;
            if (point.DistanceTo(span.A + t * direction) <= tolerance) span.Cuts.Add(t);
        }

        private static bool BoundsMeet(Span a, Span b, double t)
        {
            return Math.Min(a.A.X, a.B.X) <= Math.Max(b.A.X, b.B.X) + t && Math.Max(a.A.X, a.B.X) + t >= Math.Min(b.A.X, b.B.X) &&
                Math.Min(a.A.Y, a.B.Y) <= Math.Max(b.A.Y, b.B.Y) + t && Math.Max(a.A.Y, a.B.Y) + t >= Math.Min(b.A.Y, b.B.Y) &&
                Math.Min(a.A.Z, a.B.Z) <= Math.Max(b.A.Z, b.B.Z) + t && Math.Max(a.A.Z, a.B.Z) + t >= Math.Min(b.A.Z, b.B.Z);
        }
    }
}
