using System;
using System.Collections.Generic;
using System.Linq;
using Rhino;
using Rhino.Geometry;

namespace PipeStudio
{
    /// <summary>Native circular tubes with short ruled miter transitions at border corners.</summary>
    internal static class RoundBorderBuilder
    {
        internal static Brep[] Build(RhinoDoc doc, Curve source, double radius)
        {
            if (!(source is PolyCurve) || !source.IsClosed || !source.IsValid || radius <= 0 ||
                double.IsNaN(radius) || double.IsInfinity(radius))
                return null;
            var pieces = new List<Brep>();
            var curves = new List<Curve>();
            Brep[] joined = null;
            try
            {
                var segments = source.DuplicateSegments();
                if (segments == null) return null;
                curves.AddRange(segments);
                if (segments.Length < 2) return null;
                int count = segments.Length;
                double tolerance = doc.ModelAbsoluteTolerance;
                var samples = new List<Point3d>();
                foreach (var segment in segments)
                {
                    samples.Add(segment.PointAtStart);
                    samples.Add(segment.PointAt(segment.Domain.Mid));
                }
                Plane fitted;
                if (Plane.FitPlaneToPoints(samples, out fitted) != PlaneFitResult.Success) return null;
                var corners = new Curve[count];
                var allowances = new double[count];
                for (int i = 0; i < count; i++)
                {
                    var incoming = segments[(i + count - 1) % count].TangentAtEnd;
                    var outgoing = segments[i].TangentAtStart;
                    if (!incoming.Unitize() || !outgoing.Unitize()) return null;
                    double dot = Math.Max(-1, Math.Min(1, incoming * outgoing));
                    double cosine = Math.Sqrt((1 + dot) * .5);
                    if (cosine < .05) return null;
                    var bisector = incoming + outgoing;
                    if (!bisector.Unitize()) return null;
                    Point3d point = segments[i].PointAtStart;
                    Plane frame = Frame(point, bisector, fitted.Normal);
                    var corner = new Circle(frame, radius).ToNurbsCurve();
                    curves.Add(corner);
                    var bend = outgoing - incoming;
                    if (bend.Unitize())
                    {
                        var minor = Vector3d.CrossProduct(bisector, bend);
                        if (!minor.Unitize()) return null;
                        if (!corner.Transform(Transform.Scale(new Plane(point, bend, minor), 1 / cosine, 1, 1)))
                            return null;
                    }
                    corners[i] = corner;
                    allowances[i] = radius * Math.Sqrt((1 - dot) * .5) / cosine + tolerance * 2;
                }
                for (int i = 0; i < count; i++)
                {
                    var segment = segments[i];
                    double length = segment.GetLength();
                    if (length <= tolerance * 4) return null;
                    double startDistance = Math.Min(allowances[i], length * .35);
                    double endDistance = Math.Min(allowances[(i + 1) % count], length * .35);
                    double start, end;
                    if (!segment.LengthParameter(startDistance, out start) ||
                        !segment.LengthParameter(length - endDistance, out end)) return null;
                    var trimmed = segment.Trim(start, end);
                    if (trimmed == null) return null;
                    curves.Add(trimmed);
                    var tube = Brep.CreatePipe(trimmed, radius, false, PipeCapMode.None, false,
                        tolerance, doc.ModelAngleToleranceRadians);
                    if (tube == null || tube.Length == 0) return null;
                    pieces.AddRange(tube);
                    var first = new Circle(SectionFrame(trimmed.PointAtStart, trimmed.TangentAtStart,
                        corners[i].PointAtStart - segment.PointAtStart), radius).ToNurbsCurve();
                    curves.Add(first);
                    var last = new Circle(SectionFrame(trimmed.PointAtEnd, trimmed.TangentAtEnd,
                        corners[(i + 1) % count].PointAtStart - segment.PointAtEnd), radius).ToNurbsCurve();
                    curves.Add(last);
                    var startTransition = Brep.CreateFromLoft(new[] { corners[i], first },
                        Point3d.Unset, Point3d.Unset, LoftType.Straight, false);
                    if (startTransition == null || startTransition.Length == 0) return null;
                    pieces.AddRange(startTransition);
                    var endTransition = Brep.CreateFromLoft(new[] { last, corners[(i + 1) % count] },
                        Point3d.Unset, Point3d.Unset, LoftType.Straight, false);
                    if (endTransition == null || endTransition.Length == 0) return null;
                    pieces.AddRange(endTransition);

                }
                if (pieces.Any(b => b == null || !b.IsValid)) return null;
                joined = Brep.JoinBreps(pieces, tolerance);
                if (joined == null || joined.Length != 1 || joined[0] == null || !joined[0].IsValid || !joined[0].IsSolid)
                    return null;
                if (joined[0].SolidOrientation == BrepSolidOrientation.Inward) joined[0].Flip();
                joined[0].Compact();
                var result = joined;
                joined = null;
                return result;
            }
            catch { return null; }
            finally
            {
                if (joined != null) foreach (var brep in joined) brep?.Dispose();
                foreach (var brep in pieces) brep?.Dispose();
                foreach (var curve in curves) curve?.Dispose();
            }
        }

        private static Plane Frame(Point3d point, Vector3d tangent, Vector3d normal)
        {
            tangent.Unitize();
            var x = Vector3d.CrossProduct(normal, tangent);
            if (!x.Unitize())
            {
                var alternative = Math.Abs(tangent * Vector3d.ZAxis) < .9 ? Vector3d.ZAxis : Vector3d.YAxis;
                x = Vector3d.CrossProduct(alternative, tangent); x.Unitize();
            }
            var y = Vector3d.CrossProduct(tangent, x); y.Unitize();
            return new Plane(point, x, y);
        }

        private static Plane SectionFrame(Point3d point, Vector3d tangent, Vector3d seam)
        {
            tangent.Unitize();
            var x = seam - tangent * (seam * tangent);
            x.Unitize();
            var y = Vector3d.CrossProduct(tangent, x); y.Unitize();
            return new Plane(point, x, y);
        }
    }
}
