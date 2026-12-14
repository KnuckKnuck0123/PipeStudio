using System;
using System.Collections.Generic;
using System.Linq;
using Rhino;
using Rhino.Geometry;
using Rhino.Geometry.Intersect;

namespace PipeStudio
{
    internal sealed class GeneratedMember : IDisposable
    {
        public Guid RailId;
        public readonly List<Brep> Breps = new List<Brep>();
        public void Dispose() { foreach (var b in Breps) b.Dispose(); Breps.Clear(); }
    }

    internal sealed class GeometryBatch : IDisposable
    {
        public readonly List<GeneratedMember> Members = new List<GeneratedMember>();
        public readonly List<string> Errors = new List<string>();
        public readonly List<GeometryIssue> Issues = new List<GeometryIssue>();
        internal void ReportRailError(int index, Guid id, string message)
        {
            var issue = new GeometryIssue { RailIndex = index, RailId = id, Message = message };
            Issues.Add(issue); Errors.Add(issue.Summary);
        }
        internal void ReportJoinError(string message)
        {
            var issue = new GeometryIssue { IsJoin = true, Message = message };
            Issues.Add(issue); Errors.Add(issue.Summary);
        }
        public void Dispose() { foreach (var m in Members) m.Dispose(); Members.Clear(); }
    }

    internal static class GeometryEngine
    {
        private sealed class JoinSpan : IDisposable
        {
            internal Brep Body;
            internal Point3d[] Signature;
            public void Dispose() { Body?.Dispose(); }
        }

        internal static GeometryBatch Build(RhinoDoc doc, IList<Guid> rails, ProfileSettings settings)
        {
            var batch = new GeometryBatch();
            var error = settings.Validate();
            if (error != null) { batch.Errors.Add(error); return batch; }
            GeometryBatch linearAssembly;
            if (LinearAssemblyBuilder.TryBuild(doc, rails, settings, out linearAssembly))
                return linearAssembly;
            Vector3d? assemblyNormal = null;
            bool straightRails = rails.All(id => {
                var curve = doc.Objects.FindId(id)?.Geometry as Curve;
                Polyline points;
                return curve != null && curve.TryGetPolyline(out points);
            });
            if (settings.JoinMembers && settings.SupportsSectionOffset && rails.Count > 1 && !straightRails)
            {
                var assemblyPoints = new List<Point3d>();
                foreach (var id in rails)
                {
                    var curve = doc.Objects.FindId(id)?.Geometry as Curve;
                    if (curve == null || !curve.IsClosed) continue;
                    var parameters = curve.DivideByCount(64, true);
                    if (parameters != null) assemblyPoints.AddRange(parameters.Select(curve.PointAt));
                }
                Plane assemblyPlane;
                if (assemblyPoints.Count > 2 && Plane.FitPlaneToPoints(assemblyPoints, out assemblyPlane) == PlaneFitResult.Success)
                    assemblyNormal = assemblyPlane.Normal;
            }
            bool spanJoin = settings.JoinMembers && settings.SupportsSectionOffset && rails.All(id =>
                doc.Objects.FindId(id)?.Geometry is PolyCurve c && c.IsClosed);
            var joinSpans = spanJoin ? new List<JoinSpan>() : null;
            bool collapseRoundDuplicates = settings.JoinMembers && settings.Kind == ProfileKind.Circle &&
                settings.AllStations().All(s => Math.Abs(s.Scale - settings.StartScale) < 1e-9) &&
                (settings.CapEnds || rails.All(id => (doc.Objects.FindId(id)?.Geometry as Curve)?.IsClosed == true));
            var roundRails = new List<Curve>();
            for (int i = 0; i < rails.Count; ++i)
            {
                var localSpans = spanJoin ? new List<JoinSpan>() : null;
                var member = new GeneratedMember { RailId = rails[i] };
                try
                {
                    var obj = doc.Objects.FindId(rails[i]);
                    var live = obj == null ? null : obj.Geometry as Curve;
                    if (live == null) throw new InvalidOperationException("Rail no longer exists; select curves again.");
                    using (var rail = live.DuplicateCurve())
                    {
                        if (!rail.IsValid || rail.GetLength() <= doc.ModelAbsoluteTolerance)
                            throw new InvalidOperationException("Rail is invalid or shorter than model tolerance.");
                        if (collapseRoundDuplicates && roundRails.Any(c => SameCurveLocus(c, rail, doc.ModelAbsoluteTolerance * .1)))
                        { member.Dispose(); continue; }
                        if (settings.Placement != SectionPlacement.Center && !rail.IsClosed)
                            throw new InvalidOperationException("Inside and outside placement need a closed border; use Center and section offsets for an open rail.");
                        var stations = settings.AllStations();
                        bool tapered = stations.Any(s => Math.Abs(s.Scale - stations[0].Scale) > 1e-9);
                        if (rail.IsClosed && Math.Abs(settings.StartScale - settings.EndScale) > 1e-9)
                            throw new InvalidOperationException("Closed rails need equal start and end scales.");
                        Brep[] bodies;
                        if (settings.SupportsSectionOffset && rail.IsClosed)
                        {
                            bodies = SweepClosedFrame(doc, rail, settings, stations, assemblyNormal, localSpans);
                        }
                        else if (settings.Kind == ProfileKind.Circle && stations.Count > 2)
                        {
                            var pipeParameters = new double[stations.Count];
                            var pipeRadii = new double[stations.Count];
                            for (int j = 0; j < stations.Count; ++j)
                            {
                                double railParameter;
                                if (j == 0) railParameter = rail.Domain.T0;
                                else if (j == stations.Count - 1) railParameter = rail.Domain.T1;
                                else if (!rail.NormalizedLengthParameter(stations[j].Position, out railParameter))
                                    throw new InvalidOperationException("Cannot place a taper station on this rail.");
                                pipeParameters[j] = rail.Domain.NormalizedParameterAt(railParameter);
                                pipeRadii[j] = settings.Width * stations[j].Scale / 2.0;
                            }
                            bodies = Brep.CreatePipe(rail,
                                pipeParameters, pipeRadii,
                                false, settings.CapEnds ? PipeCapMode.Flat : PipeCapMode.None,
                                false, doc.ModelAbsoluteTolerance, doc.ModelAngleToleranceRadians);
                        }
                        else if (settings.Kind == ProfileKind.Custom || stations.Count > 2)
                        {
                            using (var custom = settings.Kind == ProfileKind.Custom ? CustomProfile.Load(doc, settings) : null)
                                bodies = SweepStations(doc, rail, settings, stations, custom);
                        }
                        else if (settings.Kind == ProfileKind.Circle)
                        {
                            if (!tapered)
                                bodies = Brep.CreatePipe(rail, settings.Width * settings.StartScale / 2.0, false,
                                    settings.CapEnds ? PipeCapMode.Flat : PipeCapMode.None, false,
                                    doc.ModelAbsoluteTolerance, doc.ModelAngleToleranceRadians);
                            else
                            {
                                var parameters = rail.DivideByCount(32, true);
                                var frames = parameters == null ? null : rail.GetPerpendicularFrames(parameters);
                                if (frames == null || frames.Length < 2)
                                    throw new InvalidOperationException("Cannot find taper frames for this rail.");
                                using (var start = new Circle(frames[0], settings.Width * settings.StartScale / 2.0).ToNurbsCurve())
                                using (var end = new Circle(frames[frames.Length - 1], settings.Width * settings.EndScale / 2.0).ToNurbsCurve())
                                {
                                    bodies = SweepContinuous(doc, rail, new Curve[] { start, end }, null);
                                }
                            }
                        }
                        else
                        {
                            var startFrames = SectionFrames(rail, new[] { rail.Domain.T0 }, doc.ModelAbsoluteTolerance);
                            if (startFrames == null || startFrames.Length == 0)
                                throw new InvalidOperationException("Cannot find a start frame for this rail.");
                            var plane = startFrames[0];
                            plane.Rotate(settings.RotationDegrees * Math.PI / 180.0, plane.ZAxis);
                            var points = new List<Point3d>();
                            foreach (var p in ProfileCatalog.GetOutline(settings)) points.Add(plane.PointAt(p[0] * settings.StartScale + settings.OffsetX, p[1] * settings.StartScale + settings.OffsetY));
                            using (var section = new PolylineCurve(points))
                            {
                                if (rail.IsLinear(doc.ModelAbsoluteTolerance) && !tapered)
                                {
                                    using (var surface = Surface.CreateExtrusion(section, rail.PointAtEnd - rail.PointAtStart))
                                        bodies = surface == null ? null : new[] { surface.ToBrep() };
                                }
                                else
                                {
                                    if (!tapered) bodies = SweepContinuous(doc, rail, new Curve[] { section }, null);
                                    else
                                    {
                                        // Use transported frames to keep the two sections consistently oriented.
                                        var parameters = rail.DivideByCount(32, true);
                                        var frames = parameters == null ? null : SectionFrames(rail, parameters, doc.ModelAbsoluteTolerance);
                                        if (frames == null || frames.Length < 2)
                                            throw new InvalidOperationException("Cannot find taper frames for this rail.");
                                        var startFrame = frames[0];
                                        var endFrame = frames[frames.Length - 1];
                                        startFrame.Rotate(settings.RotationDegrees * Math.PI / 180.0, startFrame.ZAxis);
                                        endFrame.Rotate(settings.RotationDegrees * Math.PI / 180.0, endFrame.ZAxis);
                                        var startPoints = new List<Point3d>();
                                        var endPoints = new List<Point3d>();
                                        foreach (var p in ProfileCatalog.GetOutline(settings))
                                        {
                                            startPoints.Add(startFrame.PointAt(p[0] * settings.StartScale + settings.OffsetX, p[1] * settings.StartScale + settings.OffsetY));
                                            endPoints.Add(endFrame.PointAt(p[0] * settings.EndScale + settings.OffsetX, p[1] * settings.EndScale + settings.OffsetY));
                                        }
                                        using (var start = new PolylineCurve(startPoints))
                                        using (var end = new PolylineCurve(endPoints))
                                            bodies = rail.IsLinear(doc.ModelAbsoluteTolerance)
                                                ? Brep.CreateFromLoft(new Curve[] { start, end }, Point3d.Unset,
                                                    Point3d.Unset, LoftType.Straight, false)
                                                : SweepContinuous(doc, rail, new Curve[] { start, end }, null);
                                    }
                                }
                            }
                        }
                        if (settings.Kind == ProfileKind.Circle && !tapered && rail.IsClosed && rail is PolyCurve &&
                            (bodies == null || bodies.Length != 1 || bodies.Any(b => b == null || !b.IsValid || !b.IsSolid)))
                        {
                            if (bodies != null) foreach (var body in bodies) body?.Dispose();
                            bodies = RoundBorderBuilder.Build(doc, rail, settings.Width * settings.StartScale / 2.0);
                        }
                        if (bodies == null || bodies.Length == 0)
                            throw new InvalidOperationException("Sweep failed. Try a smaller section or a simpler rail.");
                        bool separateHollowWalls = settings.Kind == ProfileKind.Custom &&
                            settings.CustomInnerId != Guid.Empty && !settings.CapEnds;
                        if (bodies.Length > 1 && !separateHollowWalls && (settings.CapEnds || rail.IsClosed))
                            bodies = UnionCappedPieces(bodies, doc.ModelAbsoluteTolerance);
                        if (bodies.Length != (separateHollowWalls ? 2 : 1))
                        {
                            foreach (var body in bodies) body?.Dispose();
                            throw new InvalidOperationException("Sweep produced disconnected pieces. Try a simpler rail or smaller section.");
                        }
                        // Take ownership of every result before validating, so failures release them all.
                        foreach (var body in bodies) if (body != null) member.Breps.Add(body);
                        for (int j = 0; j < member.Breps.Count; ++j)
                        {
                            var body = member.Breps[j];
                            // Native sweeps may encode all sharp section corners in one kinky face.
                            // Split creases for predictable meshing and downstream CAD operations.
                            body.Faces.SplitKinkyFaces(doc.ModelAngleToleranceRadians, true);
                            if (settings.CapEnds && !rail.IsClosed && !body.IsSolid)
                            {
                                var capped = body.CapPlanarHoles(doc.ModelAbsoluteTolerance);
                                if (capped != null) { body.Dispose(); body = capped; member.Breps[j] = body; }
                                if (!body.IsSolid) throw new InvalidOperationException("End caps failed; uncheck Flat cap ends or simplify the rail.");
                            }
                            if (rail.IsClosed && !separateHollowWalls && !body.IsSolid)
                                throw new InvalidOperationException("Closed rail produced an open surface. Try a simpler rail or smaller section.");
                            if (body.IsSolid && body.SolidOrientation == BrepSolidOrientation.Inward)
                                body.Flip();
                            if (!body.IsValid) throw new InvalidOperationException("Sweep produced invalid geometry.");
                        }
                        if (member.Breps.Count == 0) throw new InvalidOperationException("No geometry was produced.");
                    }
                    batch.Members.Add(member);
                    if (collapseRoundDuplicates) roundRails.Add(live);
                    if (localSpans != null) joinSpans.AddRange(localSpans);
                }
                catch (Exception ex)
                {
                    member.Dispose();
                    if (localSpans != null) foreach (var span in localSpans) span.Dispose();
                    batch.ReportRailError(i, rails[i], ex.Message);
                }
            }
            try
            {
                if (settings.JoinMembers && batch.Members.Count > 0)
                    JoinBatch(doc, batch, joinSpans);
            }
            catch (Exception ex) { batch.ReportJoinError(ex.Message + " Individual valid members are retained."); }
            finally { if (joinSpans != null) foreach (var span in joinSpans) span.Dispose(); }
            return batch;
        }

        private static bool SameCurveLocus(Curve a, Curve b, double tolerance)
        {
            var first = a.GetBoundingBox(true); var second = b.GetBoundingBox(true);
            if (first.Min.DistanceTo(second.Min) > tolerance || first.Max.DistanceTo(second.Max) > tolerance ||
                Math.Abs(a.GetLength() - b.GetLength()) > tolerance) return false;
            double maximum, pa, pb, minimum, qa, qb;
            return Curve.GetDistancesBetweenCurves(a, b, tolerance * .1,
                out maximum, out pa, out pb, out minimum, out qa, out qb) && maximum <= tolerance;
        }

        private static void JoinBatch(RhinoDoc doc, GeometryBatch batch, List<JoinSpan> spans)
        {
            var inputs = new List<Brep>();
            if (spans != null)
            {
                var unique = new List<JoinSpan>();
                foreach (var span in spans)
                {
                    // Reversed shared edges have the same physical section samples.
                    if (unique.Any(other => span.Signature.All(p => other.Signature.Any(q =>
                        p.DistanceTo(q) < doc.ModelAbsoluteTolerance * .1)))) continue;
                    unique.Add(span);
                    inputs.Add(span.Body);
                }
            }
            else inputs.AddRange(batch.Members.SelectMany(m => m.Breps));
            if (inputs.Any(b => !b.IsSolid))
            {
                batch.ReportJoinError("members must be closed solids; enable Flat cap ends for open paths.");
                return;
            }
            // Include deduplicated spans in the coverage reference too: middle
            // sections alone do not establish equivalent miter end geometry.
            var materialInputs = spans != null ? spans.Select(span => span.Body).ToArray() : inputs.ToArray();
            var joined = Brep.CreateBooleanUnion(inputs, doc.ModelAbsoluteTolerance);
            bool complete = JoinQuality.CoversInputs(materialInputs, joined, doc.ModelAbsoluteTolerance);
            if (!complete && spans != null)
            {
                if (joined != null) foreach (var body in joined) body?.Dispose();
                var originalInputs = batch.Members.SelectMany(m => m.Breps).ToArray();
                joined = Brep.CreateBooleanUnion(originalInputs, doc.ModelAbsoluteTolerance);
                materialInputs = originalInputs;
                complete = JoinQuality.CoversInputs(materialInputs, joined, doc.ModelAbsoluteTolerance);
            }
            if (!complete)
            {
                if (joined != null) foreach (var b in joined) b?.Dispose();
                batch.ReportJoinError("could not verify a complete solid union. Individual valid members are retained.");
                return;
            }
            // Prepare every result before committing: a native cleanup exception must
            // leave the original valid members available for the failure fallback.
            var assemblies = new List<GeneratedMember>();
            try
            {
                for (int i = 0; i < joined.Length; ++i)
                {
                    var body = joined[i];
                    if (body.SolidOrientation == BrepSolidOrientation.Inward) body.Flip();
                    body.Compact();
                    if (!body.IsValid || !body.IsSolid)
                        throw new InvalidOperationException("Assembly cleanup produced invalid geometry.");
                    var assembly = new GeneratedMember { RailId = Guid.Empty };
                    assembly.Breps.Add(body);
                    assemblies.Add(assembly);
                }
            }
            catch
            {
                foreach (var body in joined) body?.Dispose();
                throw;
            }
            foreach (var member in batch.Members) member.Dispose();
            batch.Members.Clear();
            batch.Members.AddRange(assemblies);
        }

        // Closed architectural borders need a continuous orientation and a smooth sweep seam.
        // Intersect-and-trim miters can leave overlapping fins on short curved return edges.
        private static Brep[] SweepClosedFrame(RhinoDoc doc, Curve source, ProfileSettings settings,
            IList<TaperStation> stations, Vector3d? assemblyNormal, List<JoinSpan> joinSpans)
        {
            // Conditioning independent sweeps around their own origin avoids
            // native closed-sweep failures on translated but otherwise identical rails.
            // Joined spans retain a common world context and their existing construction.
            if (joinSpans != null || settings.JoinMembers)
                return SweepClosedFrameCore(doc, source, settings, stations, assemblyNormal, joinSpans);
            var center = source.GetBoundingBox(true).Center;
            using (var local = source.DuplicateCurve())
            {
                if (!local.Transform(Transform.Translation(Point3d.Origin - center)))
                    throw new InvalidOperationException("Cannot position the closed border for construction.");
                var bodies = SweepClosedFrameCore(doc, local, settings, stations, null, null);
                if (bodies == null) return null;
                var restore = Transform.Translation(center - Point3d.Origin);
                if (bodies.All(body => body != null && body.Transform(restore))) return bodies;
                foreach (var body in bodies) body?.Dispose();
                throw new InvalidOperationException("Cannot restore the closed border position.");
            }
        }

        private static Brep[] SweepClosedFrameCore(RhinoDoc doc, Curve source, ProfileSettings settings,
            IList<TaperStation> stations, Vector3d? assemblyNormal, List<JoinSpan> joinSpans)
        {
            using (var rail = source.DuplicateCurve())
            {
                var samples = source.DivideByCount(128, true);
                var points = samples.Select(source.PointAt).ToArray();
                Plane fitted;
                if (Plane.FitPlaneToPoints(points, out fitted) != PlaneFitResult.Success)
                    throw new InvalidOperationException("Cannot find a stable frame for this closed border.");
                var normal = assemblyNormal ?? fitted.Normal;
                // Resolve fitted-plane sign from the loop winding, so X consistently points inward.
                var area = Vector3d.Zero;
                for (int i = 1; i < points.Length; ++i)
                    area += Vector3d.CrossProduct(points[i - 1] - fitted.Origin, points[i] - fitted.Origin);
                if (area * normal < 0) normal = -normal;
                Polyline straightBorder;
                if (source is PolyCurve && (joinSpans != null || !source.TryGetPolyline(out straightBorder)))
                    return BuildMiteredBorder(doc, source, settings, stations, normal, joinSpans);
                double seam = source.Domain.Mid;
                var poly = source as PolyCurve;
                if (poly != null)
                {
                    double longest = -1;
                    for (int i = 0; i < poly.SegmentCount; ++i)
                    {
                        double length = poly.SegmentCurve(i).GetLength();
                        if (length > longest) { longest = length; seam = poly.SegmentDomain(i).Mid; }
                    }
                }
                else if (source.TryGetPolyline(out straightBorder))
                {
                    double longest = -1;
                    for (int i = 1; i < straightBorder.Count; ++i)
                    {
                        double length = straightBorder[i - 1].DistanceTo(straightBorder[i]);
                        if (length <= longest) continue;
                        double parameter;
                        var midpoint = straightBorder[i - 1] + .5 * (straightBorder[i] - straightBorder[i - 1]);
                        if (source.ClosestPoint(midpoint, out parameter))
                        { longest = length; seam = parameter; }
                    }
                }
                double seamFraction = source.GetLength(new Interval(source.Domain.T0, seam)) / source.GetLength();
                if (!rail.ChangeClosedCurveSeam(seam))
                    throw new InvalidOperationException("Cannot relocate the closed border seam.");
                var placed = new List<TaperStation>();
                bool varying = stations.Any(x => Math.Abs(x.Scale - stations[0].Scale) > 1e-9);
                double seamScale = ScaleAt(stations, seamFraction);
                placed.Add(new TaperStation { Position = 0, Scale = seamScale });
                if (varying)
                {
                    foreach (var station in stations.Take(stations.Count - 1))
                    {
                        double position = station.Position - seamFraction;
                        if (position < 0) position += 1;
                        if (position > 1e-8 && position < 1 - 1e-8)
                            placed.Add(new TaperStation { Position = position, Scale = station.Scale });
                    }
                    placed.Sort((a, b) => a.Position.CompareTo(b.Position));
                    placed.Add(new TaperStation { Position = 1, Scale = seamScale });
                }
                var sections = new List<Curve>();
                var parameters = new List<double>();
                try
                {
                    foreach (var station in placed)
                    {
                        double t;
                        if (!rail.NormalizedLengthParameter(station.Position, out t))
                            throw new InvalidOperationException("Cannot locate the border section.");
                        var tangent = rail.TangentAt(t);
                        var inward = Vector3d.CrossProduct(normal, tangent);
                        if (!inward.Unitize()) throw new InvalidOperationException("Border turns perpendicular to its frame plane.");
                        var frame = new Plane(rail.PointAt(t), inward, Vector3d.CrossProduct(tangent, inward));
                        frame.Rotate(settings.RotationDegrees * Math.PI / 180, frame.ZAxis);
                        var outline = ProfileCatalog.GetOutline(settings);
                        double extent = outline.Max(p => Math.Abs(p[0] * (frame.XAxis * inward) + p[1] * (frame.YAxis * inward))) * station.Scale;
                        double alignment = settings.Placement == SectionPlacement.Inside ? extent :
                            settings.Placement == SectionPlacement.Outside ? -extent : 0;
                        frame.Origin += inward * alignment;
                        sections.Add(SectionAt(settings, null, null, frame, station.Scale));
                        parameters.Add(t);
                    }
                    var sweep = new SweepOneRail { SweepTolerance = doc.ModelAbsoluteTolerance,
                        AngleToleranceRadians = doc.ModelAngleToleranceRadians, ClosedSweep = true, MiterType = 2 };
                    sweep.SetRoadlikeUpDirection(normal);
                    return sections.Count == 1 ? sweep.PerformSweep(rail, sections[0]) :
                        sweep.PerformSweep(rail, sections, parameters);
                }
                finally { foreach (var section in sections) section.Dispose(); }
            }
        }

        // Reuse one corner polygon on both neighboring spans. Native sweep miters can
        // fold back over short curved returns while still reporting a closed solid.
        private static Brep[] BuildMiteredBorder(RhinoDoc doc, Curve rail,
            ProfileSettings settings, IList<TaperStation> stations, Vector3d normal, List<JoinSpan> joinSpans)
        {
            var segments = rail.DuplicateSegments();
            var faces = new List<Brep>();
            try
            {
                int count = segments.Length;
                var lengths = segments.Select(s => s.GetLength()).ToArray();
                double total = lengths.Sum();
                var starts = new double[count + 1];
                for (int i = 0; i < count; ++i) starts[i + 1] = starts[i] + lengths[i];
                var corners = new Point3d[count][];
                for (int i = 0; i < count; ++i)
                {
                    var incoming = segments[(i + count - 1) % count].TangentAtEnd;
                    var outgoing = segments[i].TangentAtStart;
                    var bisector = incoming + outgoing;
                    double cosine = Math.Sqrt(Math.Max(0, (1 + incoming * outgoing) * .5));
                    if (cosine < .05 || !bisector.Unitize())
                        throw new InvalidOperationException("Border reverses direction too sharply for a mitered section.");
                    var bend = outgoing - incoming;
                    bool kink = bend.Unitize();
                    var origin = segments[i].PointAtStart;
                    corners[i] = BorderSection(settings, origin, bisector, normal,
                        ScaleAt(stations, starts[i] / total));
                    if (kink)
                        for (int j = 0; j < 4; ++j)
                            corners[i][j] += bend * ((corners[i][j] - origin) * bend) * (1 / cosine - 1);
                }
                for (int i = 0; i < count; ++i)
                {
                    var segment = segments[i];
                    var start = corners[i]; var end = corners[(i + 1) % count];
                    var rawStart = BorderSection(settings, segment.PointAtStart, segment.TangentAtStart,
                        normal, ScaleAt(stations, starts[i] / total));
                    var rawEnd = BorderSection(settings, segment.PointAtEnd, segment.TangentAtEnd,
                        normal, ScaleAt(stations, starts[i + 1] / total));
                    double radius = lengths[i];
                    for (int k = 0; k <= 32; ++k)
                    {
                        double curvature = segment.CurvatureAt(segment.Domain.ParameterAt(k / 32.0)).Length;
                        if (curvature > 1e-12) radius = Math.Min(radius, 1 / curvature);
                    }
                    double step = Math.Sqrt(Math.Max(doc.ModelAbsoluteTolerance * radius * 2, 1e-12));
                    int samples = Math.Max(64, (int)Math.Ceiling(lengths[i] / step));
                    if (samples > 4096) throw new InvalidOperationException("Border needs too many samples at this tolerance.");
                    int firstFace = faces.Count;
                    var tracks = new Curve[4];
                    try
                    {
                        double from = Enumerable.Range(0, 4).Max(j => Math.Max(0,
                            (start[j] - rawStart[j]) * segment.TangentAtStart)) + step;
                        double to = Enumerable.Range(0, 4).Max(j => Math.Max(0,
                            -(end[j] - rawEnd[j]) * segment.TangentAtEnd)) + step;
                        if (from + to > lengths[i] * .8)
                        {
                            double ratio = lengths[i] * .8 / (from + to);
                            from *= ratio; to *= ratio;
                        }
                        for (int j = 0; j < 4; ++j)
                        {
                            var track = new List<Point3d>();
                            for (int k = 0; k <= samples; ++k)
                            {
                                double distance = lengths[i] * k / samples;
                                double t;
                                if (k == 0) t = segment.Domain.T0;
                                else if (k == samples) t = segment.Domain.T1;
                                else if (!segment.LengthParameter(distance, out t))
                                    throw new InvalidOperationException("Cannot sample the border.");
                                track.Add(BorderSection(settings, segment.PointAt(t), segment.TangentAt(t), normal,
                                    ScaleAt(stations, (starts[i] + distance) / total))[j]);
                            }
                            tracks[j] = Curve.CreateInterpolatedCurve(track, 3, CurveKnotStyle.Uniform);
                        }
                        ReduceTracks(tracks, doc.ModelAbsoluteTolerance * .25);
                        double a = tracks[0].Domain.ParameterAt(from / lengths[i]);
                        double b = tracks[0].Domain.ParameterAt(1 - to / lengths[i]);
                        if (joinSpans == null)
                        {
                            // Keep section corners at common rail stations. Independent
                            // per-edge interpolation can shear a curved rectangular section.
                            var continuous = new Curve[4];
                            try
                            {
                                double fractionA = from / lengths[i], fractionB = 1 - to / lengths[i];
                                for (int j = 0; j < 4; ++j)
                                    continuous[j] = ContinuousMiterTrack(tracks[j], a, b,
                                        fractionA, fractionB, start[j], end[j],
                                        segment.TangentAtStart, segment.TangentAtEnd);
                                for (int j = 0; j < 4; ++j)
                                    using (var surface = NurbsSurface.CreateRuledSurface(
                                        continuous[j], continuous[(j + 1) % 4]))
                                    {
                                        if (surface == null)
                                            throw new InvalidOperationException("Cannot construct continuous border side.");
                                        faces.Add(surface.ToBrep());
                                    }
                            }
                            finally { foreach (var track in continuous) track?.Dispose(); }
                        }
                        else
                        {
                            // Assembly unions rely on these explicit transition patches
                            // around shared spans and their coincident miter end faces.
                            var midStart = tracks.Select(c => c.PointAt(a)).ToArray();
                            var midEnd = tracks.Select(c => c.PointAt(b)).ToArray();
                            for (int j = 0; j < 4; ++j)
                            {
                                int next = (j + 1) % 4;
                                using (var surface = NurbsSurface.CreateRuledSurface(tracks[j], tracks[next]))
                                using (var trimmed = surface.Trim(new Interval(a, b), surface.Domain(1)))
                                    faces.Add(trimmed.ToBrep());
                                AddTransition(faces, start[j], start[next], midStart[j], midStart[next]);
                                AddTransition(faces, midEnd[j], midEnd[next], end[j], end[next]);
                            }
                            var partFaces = faces.Skip(firstFace).Select(f => f.DuplicateBrep()).ToList();
                            try
                            {
                                foreach (var points in new[] { start, end })
                                    using (var loop = new PolylineCurve(points.Concat(new[] { points[0] })))
                                    {
                                        var caps = Brep.CreatePlanarBreps(loop, doc.ModelAbsoluteTolerance);
                                        if (caps == null) throw new InvalidOperationException("Cannot cap the assembly joint.");
                                        partFaces.AddRange(caps);
                                    }
                                var parts = Brep.JoinBreps(partFaces, doc.ModelAbsoluteTolerance);
                                if (parts == null || parts.Length != 1 || !parts[0].IsSolid || !parts[0].IsValid)
                                {
                                    if (parts != null) foreach (var part in parts) part.Dispose();
                                    throw new InvalidOperationException("Cannot construct a closed assembly span.");
                                }
                                if (parts[0].SolidOrientation == BrepSolidOrientation.Inward) parts[0].Flip();
                                var signature = new List<Point3d>();
                                for (int k = 0; k <= 16; ++k)
                                {
                                    double t;
                                    if (k == 0) t = segment.Domain.T0;
                                    else if (k == 16) t = segment.Domain.T1;
                                    else if (!segment.NormalizedLengthParameter(k / 16.0, out t))
                                        throw new InvalidOperationException("Cannot sample the assembly span.");
                                    signature.AddRange(BorderSection(settings, segment.PointAt(t), segment.TangentAt(t),
                                        normal, ScaleAt(stations, (starts[i] + lengths[i] * k / 16) / total)));
                                }
                                joinSpans.Add(new JoinSpan { Body = parts[0], Signature = signature.ToArray() });
                            }
                            finally { foreach (var face in partFaces) face.Dispose(); }
                        }
                    }
                    finally { foreach (var track in tracks) track?.Dispose(); }
                }
                return Brep.JoinBreps(faces, doc.ModelAbsoluteTolerance);
            }
            finally
            {
                foreach (var face in faces) face.Dispose();
                foreach (var segment in segments) segment.Dispose();
            }
        }

        // Dense samples are a reference for fitting, not the final control polygon.
        // Fit all four tracks to the same uniform knot vector so ruled sides keep
        // matching section parameters and do not gain knots from incompatible edges.
        private static void ReduceTracks(Curve[] tracks, double tolerance)
        {
            if (ReduceTracksAdaptive(tracks, tolerance)) return;
            int originalCount = tracks.Max(c => { using (var n = c.ToNurbsCurve()) return n.Points.Count; });
            foreach (int count in new[] { 4, 6, 8, 12, 16, 24, 32, 48, 64, 96, 128, 192, 256 })
            {
                if (count >= originalCount) break;
                int checks = Math.Max(64, originalCount * 4);
                var fitted = TrackFitter.Fit(tracks, count, checks);
                if (fitted == null) continue;
                bool accepted = false;
                try
                {
                    bool valid = true;
                    for (int j = 0; j < tracks.Length && valid; ++j)
                    {
                        var reference = tracks[j];
                        var curve = fitted[j];
                        // Also constrain parameter-wise error, rather than just nearest
                        // distance: all section corners must stay at the same station.
                        for (int k = 0; k <= checks; ++k)
                        {
                            double t = k / (double)checks;
                            if (reference.PointAt(reference.Domain.ParameterAt(t)).DistanceTo(curve.PointAt(t)) > tolerance)
                            { valid = false; break; }
                        }
                        if (!valid) break;
                        double maximum, a, b, minimum, c, d;
                        valid = Curve.GetDistancesBetweenCurves(reference, curve, tolerance * .1,
                            out maximum, out a, out b, out minimum, out c, out d) && maximum <= tolerance;
                    }
                    if (!valid) continue;
                    for (int j = 0; j < tracks.Length; ++j)
                    {
                        tracks[j].Dispose(); tracks[j] = fitted[j];
                    }
                    accepted = true;
                    return;
                }
                finally { if (!accepted) foreach (var curve in fitted) curve?.Dispose(); }
            }
        }

        private static bool ReduceTracksAdaptive(Curve[] tracks, double tolerance)
        {
            int originalCount = tracks.Max(c => { using (var n = c.ToNurbsCurve()) return n.Points.Count; });
            int limit = Math.Min(128, originalCount - 1), checks = Math.Max(128, originalCount * 4);
            var knots = new List<double>();
            while (knots.Count + 4 <= limit)
            {
                var fitted = TrackFitter.Fit(tracks, knots.ToArray(), checks);
                if (fitted == null) return false;
                bool accepted = false;
                double worst = 0, position = .5;
                try
                {
                    for (int j = 0; j < tracks.Length; ++j)
                        for (int k = 1; k < checks; ++k)
                        {
                            double t = k / (double)checks;
                            double error = tracks[j].PointAt(tracks[j].Domain.ParameterAt(t)).DistanceTo(fitted[j].PointAt(t));
                            if (error > worst) { worst = error; position = t; }
                        }
                    if (worst <= tolerance)
                    {
                        for (int j = 0; j < tracks.Length; ++j)
                        {
                            double maximum, a, b, minimum, c, d;
                            if (!Curve.GetDistancesBetweenCurves(tracks[j], fitted[j], tolerance * .1,
                                out maximum, out a, out b, out minimum, out c, out d)) return false;
                            if (maximum > worst)
                            { worst = maximum; position = tracks[j].Domain.NormalizedParameterAt(a); }
                        }
                    }
                    if (worst <= tolerance)
                    {
                        for (int j = 0; j < tracks.Length; ++j)
                        { tracks[j].Dispose(); tracks[j] = fitted[j]; }
                        accepted = true;
                        return true;
                    }
                }
                finally { if (!accepted) foreach (var curve in fitted) curve.Dispose(); }
                int index = knots.BinarySearch(position);
                if (index >= 0)
                {
                    double left = index > 0 ? knots[index - 1] : 0;
                    double right = index + 1 < knots.Count ? knots[index + 1] : 1;
                    position = position - left >= right - position ? (left + position) * .5 : (position + right) * .5;
                }
                else
                {
                    index = ~index;
                    double left = index > 0 ? knots[index - 1] : 0;
                    double right = index < knots.Count ? knots[index] : 1;
                    if (Math.Min(position - left, right - position) < 1e-7)
                        position = (left + right) * .5;
                }
                if (position <= 0 || position >= 1 || knots.Contains(position)) return false;
                knots.Add(position); knots.Sort();
            }
            return false;
        }

        // Stitch two cubic Bezier end transitions to the unchanged
        // central NURBS track using explicit common knots. C1 matching at each
        // trim ring eliminates the extra patch seams without re-fitting the span.
        private static Curve ContinuousMiterTrack(Curve reference, double a, double b,
            double fractionA, double fractionB, Point3d cornerStart, Point3d cornerEnd,
            Vector3d startTangent, Vector3d endTangent)
        {
            using (var trimmed = reference.Trim(a, b))
            using (var middle = trimmed?.ToNurbsCurve())
            {
                if (middle == null || middle.Degree != 3 || middle.IsRational ||
                    !(fractionA > 0 && fractionB < 1 && fractionB > fractionA))
                    throw new InvalidOperationException("Unsupported continuous border track.");
                middle.Domain = new Interval(fractionA, fractionB);
                var first = middle.PointAtStart;
                var last = middle.PointAtEnd;
                var derivativeStart = middle.DerivativeAt(fractionA, 1)[1];
                var derivativeEnd = middle.DerivativeAt(fractionB, 1)[1];
                if (!startTangent.Unitize() || !endTangent.Unitize())
                    throw new InvalidOperationException("Invalid border tangent.");
                int count = middle.Points.Count;
                var result = new NurbsCurve(3, false, 4, count + 6);
                try
                {
                    result.Points.SetPoint(0, cornerStart);
                    result.Points.SetPoint(1, cornerStart + startTangent * (cornerStart.DistanceTo(first) / 3));
                    result.Points.SetPoint(2, first - derivativeStart * (fractionA / 3));
                    for (int k = 0; k < count; ++k)
                        result.Points.SetPoint(k + 3, middle.Points[k].Location);
                    result.Points.SetPoint(count + 3, last + derivativeEnd * ((1 - fractionB) / 3));
                    result.Points.SetPoint(count + 4, cornerEnd - endTangent * (last.DistanceTo(cornerEnd) / 3));
                    result.Points.SetPoint(count + 5, cornerEnd);
                    var knots = new List<double> { 0, 0, 0, fractionA, fractionA, fractionA };
                    for (int k = 3; k < middle.Knots.Count - 3; ++k) knots.Add(middle.Knots[k]);
                    knots.AddRange(new[] { fractionB, fractionB, fractionB, 1.0, 1.0, 1.0 });
                    if (knots.Count != result.Knots.Count)
                        throw new InvalidOperationException("Continuous track knot count mismatch.");
                    for (int k = 0; k < knots.Count; ++k) result.Knots[k] = knots[k];
                    if (!result.IsValid)
                        throw new InvalidOperationException("Invalid continuous border track.");
                    return result;
                }
                catch { result.Dispose(); throw; }
            }
        }

        private static void AddTransition(List<Brep> faces, Point3d a, Point3d b, Point3d c, Point3d d)
        {
            using (var first = new LineCurve(a, b))
            using (var second = new LineCurve(c, d))
            using (var surface = NurbsSurface.CreateRuledSurface(first, second))
                faces.Add(surface.ToBrep());
        }

        private static Point3d[] BorderSection(ProfileSettings settings, Point3d origin,
            Vector3d tangent, Vector3d normal, double scale)
        {
            var inward = Vector3d.CrossProduct(normal, tangent);
            if (!inward.Unitize()) throw new InvalidOperationException("Border turns perpendicular to its frame plane.");
            var frame = new Plane(origin, inward, Vector3d.CrossProduct(tangent, inward));
            frame.Rotate(settings.RotationDegrees * Math.PI / 180, tangent);
            var outline = ProfileCatalog.GetOutline(settings);
            double extent = outline.Max(p => Math.Abs(p[0] * (frame.XAxis * inward) +
                p[1] * (frame.YAxis * inward))) * scale;
            double alignment = settings.Placement == SectionPlacement.Inside ? extent :
                settings.Placement == SectionPlacement.Outside ? -extent : 0;
            frame.Origin += inward * alignment;
            return outline.Take(4).Select(p => frame.PointAt(p[0] * scale + settings.OffsetX,
                p[1] * scale + settings.OffsetY)).ToArray();
        }

        private static double ScaleAt(IList<TaperStation> stations, double position)
        {
            for (int i = 1; i < stations.Count; ++i)
                if (position <= stations[i].Position)
                {
                    var left = stations[i - 1]; var right = stations[i];
                    double fraction = (position - left.Position) / (right.Position - left.Position);
                    return left.Scale + fraction * (right.Scale - left.Scale);
                }
            return stations[stations.Count - 1].Scale;
        }

        private static Brep[] UnionCappedPieces(Brep[] pieces, double tolerance)
        {
            var capped = new List<Brep>();
            try
            {
                foreach (var piece in pieces)
                {
                    if (piece == null) return pieces;
                    var solid = piece.IsSolid ? piece.DuplicateBrep() : piece.CapPlanarHoles(tolerance);
                    if (solid == null || !solid.IsValid || !solid.IsSolid)
                    {
                        solid?.Dispose();
                        return pieces;
                    }
                    capped.Add(solid);
                }
                var union = Brep.CreateBooleanUnion(capped, tolerance);
                if (union == null) return pieces;
                if (union.Length == 1 && JoinQuality.CoversInputs(capped, union, tolerance))
                {
                    foreach (var piece in pieces) piece.Dispose();
                    return union;
                }
                foreach (var body in union) body?.Dispose();
                return pieces;
            }
            finally
            {
                foreach (var solid in capped) solid.Dispose();
            }
        }

        // Use the same orientation for section placement and sweep transport. A planar
        // rail has a natural up direction, including through curvature inflections.
        private static bool PlanarUp(Curve rail, double tolerance, out Vector3d normal)
        {
            normal = Vector3d.Unset;
            Plane plane;
            if (rail.IsLinear(tolerance) || !rail.TryGetPlane(out plane, tolerance)) return false;
            normal = plane.Normal;
            double dominant = Math.Abs(normal.X) >= Math.Abs(normal.Y) && Math.Abs(normal.X) >= Math.Abs(normal.Z)
                ? normal.X : Math.Abs(normal.Y) >= Math.Abs(normal.Z) ? normal.Y : normal.Z;
            if (dominant < 0) normal = -normal;
            return normal.Unitize();
        }

        private static Plane[] SectionFrames(Curve rail, double[] parameters, double tolerance)
        {
            Vector3d normal;
            if (PlanarUp(rail, tolerance, out normal))
            {
                return parameters.Select(t => {
                    var tangent = rail.TangentAt(t);
                    var x = Vector3d.CrossProduct(normal, tangent); x.Unitize();
                    return new Plane(rail.PointAt(t), x, Vector3d.CrossProduct(tangent, x));
                }).ToArray();
            }
            // Transport through the whole rail even when only the end sections are
            // requested. Sparse taper stations must not skip spatial bends.
            var samples = rail.DivideByCount(128, true);
            if (samples == null) return null;
            var all = samples.Concat(parameters).Distinct().OrderBy(t => t).ToArray();
            var frames = rail.GetPerpendicularFrames(all);
            if (frames == null || frames.Length != all.Length) return null;
            return parameters.Select(t => frames[Array.BinarySearch(all, t)]).ToArray();
        }

        private static Brep[] SweepContinuous(RhinoDoc doc, Curve rail, Curve[] sections, double[] parameters)
        {
            var sweep = new SweepOneRail
            {
                SweepTolerance = doc.ModelAbsoluteTolerance,
                AngleToleranceRadians = doc.ModelAngleToleranceRadians,
                ClosedSweep = rail.IsClosed,
                MiterType = 1
            };
            Vector3d normal;
            if (PlanarUp(rail, doc.ModelAbsoluteTolerance, out normal))
                sweep.SetRoadlikeUpDirection(normal);
            Brep[] bodies = sections.Length == 1 ? sweep.PerformSweep(rail, sections[0]) :
                parameters == null ? sweep.PerformSweep(rail, sections) : sweep.PerformSweep(rail, sections, parameters);
            if (bodies != null && bodies.Length == 1 && (!rail.IsClosed || bodies[0].IsSolid))
                return bodies;

            // SweepOneRail can return one unjoinable surface per polyline segment. Rhino's
            // segmented sweep miters and joins those segments before the outer ends are capped.
            var segmented = Brep.CreateFromSweepSegmented(rail, sections, rail.IsClosed, doc.ModelAbsoluteTolerance);
            if (segmented != null && segmented.Length == 1 && (!rail.IsClosed || segmented[0].IsSolid))
            {
                if (bodies != null) foreach (var body in bodies) body?.Dispose();
                return segmented;
            }
            if (segmented != null) foreach (var body in segmented) body?.Dispose();
            return bodies;
        }

        private static Brep[] SweepStations(RhinoDoc doc, Curve rail, ProfileSettings settings,
            IList<TaperStation> stations, CustomProfile custom)
        {
            var parameters = new double[stations.Count];
            for (int i = 0; i < stations.Count; ++i)
            {
                if (i == 0) parameters[i] = rail.Domain.T0;
                else if (i == stations.Count - 1) parameters[i] = rail.Domain.T1;
                else if (!rail.NormalizedLengthParameter(stations[i].Position, out parameters[i]))
                    throw new InvalidOperationException("Cannot place a taper station on this rail.");
            }
            var frames = SectionFrames(rail, parameters, doc.ModelAbsoluteTolerance);
            if (frames == null || frames.Length != stations.Count)
                throw new InvalidOperationException("Cannot find section frames for this rail.");
            var outer = new Curve[stations.Count];
            var inner = custom?.Inner == null ? null : new Curve[stations.Count];
            try
            {
                for (int i = 0; i < stations.Count; ++i)
                {
                    var frame = frames[i];
                    frame.Rotate(settings.RotationDegrees * Math.PI / 180.0, frame.ZAxis);
                    outer[i] = SectionAt(settings, custom?.Outer, custom?.Plane, frame, stations[i].Scale);
                    if (inner != null) inner[i] = SectionAt(settings, custom.Inner, custom.Plane, frame, stations[i].Scale);
                }
                var outside = SweepContinuous(doc, rail, outer, parameters);
                if (inner == null) return outside;
                var inside = SweepContinuous(doc, rail, inner, parameters);
                if (outside == null || outside.Length == 0 || inside == null || inside.Length == 0)
                {
                    if (outside != null) foreach (var body in outside) body.Dispose();
                    if (inside != null) foreach (var body in inside) body.Dispose();
                    throw new InvalidOperationException("Hollow profile sweep failed.");
                }
                if (!settings.CapEnds) return outside.Concat(inside).ToArray();
                Brep[] startCaps = null;
                Brep[] endCaps = null;
                try
                {
                    startCaps = Brep.CreatePlanarBreps(new Curve[] { outer[0], inner[0] }, doc.ModelAbsoluteTolerance);
                    endCaps = Brep.CreatePlanarBreps(new Curve[] { outer[outer.Length - 1], inner[inner.Length - 1] }, doc.ModelAbsoluteTolerance);
                    if (startCaps == null || startCaps.Length == 0 || endCaps == null || endCaps.Length == 0)
                        throw new InvalidOperationException("Could not form hollow end rings.");
                    var pieces = outside.Concat(inside).Concat(startCaps).Concat(endCaps).ToArray();
                    var result = Brep.JoinBreps(pieces, doc.ModelAbsoluteTolerance);
                    if (result == null || result.Length == 0 || result.Any(body => !body.IsSolid))
                    {
                        if (result != null) foreach (var body in result) body.Dispose();
                        throw new InvalidOperationException("Could not join the hollow wall. Try a simpler rail or wider wall.");
                    }
                    return result;
                }
                finally
                {
                    foreach (var body in outside) body.Dispose();
                    foreach (var body in inside) body.Dispose();
                    if (startCaps != null) foreach (var body in startCaps) body.Dispose();
                    if (endCaps != null) foreach (var body in endCaps) body.Dispose();
                }
            }
            finally
            {
                foreach (var section in outer) section?.Dispose();
                if (inner != null) foreach (var section in inner) section?.Dispose();
            }
        }

        private static Curve SectionAt(ProfileSettings settings, Curve source, Plane? sourcePlane, Plane frame, double scale)
        {
            if (source != null)
            {
                var section = source.DuplicateCurve();
                section.Transform(Transform.PlaneToPlane(sourcePlane.Value, frame));
                section.Transform(Transform.Scale(frame, scale, scale, scale));
                return section;
            }
            if (settings.Kind == ProfileKind.Circle)
                return new Circle(frame, settings.Width * scale / 2.0).ToNurbsCurve();
            var points = new List<Point3d>();
            foreach (var point in ProfileCatalog.GetOutline(settings))
                points.Add(frame.PointAt(point[0] * scale + settings.OffsetX, point[1] * scale + settings.OffsetY));
            return new PolylineCurve(points);
        }

        private sealed class CustomProfile : IDisposable
        {
            internal Curve Outer;
            internal Curve Inner;
            internal Plane Plane;

            internal static CustomProfile Load(RhinoDoc doc, ProfileSettings settings)
            {
                var profile = new CustomProfile();
                try
                {
                    profile.Outer = (doc.Objects.FindId(settings.CustomOuterId)?.Geometry as Curve)?.DuplicateCurve();
                    if (settings.CustomInnerId != Guid.Empty)
                        profile.Inner = (doc.Objects.FindId(settings.CustomInnerId)?.Geometry as Curve)?.DuplicateCurve();
                    if (profile.Outer == null || (settings.CustomInnerId != Guid.Empty && profile.Inner == null))
                        throw new InvalidOperationException("A custom profile curve was deleted; select it again.");
                    if (!profile.Outer.IsValid || !profile.Outer.IsClosed ||
                        !profile.Outer.TryGetPlane(out profile.Plane, doc.ModelAbsoluteTolerance))
                        throw new InvalidOperationException("Outer profile must be a valid closed planar curve.");
                    using (var self = Intersection.CurveSelf(profile.Outer, doc.ModelAbsoluteTolerance))
                        if (self != null && self.Count > 0)
                            throw new InvalidOperationException("Outer profile must not cross itself.");
                    using (var area = AreaMassProperties.Compute(profile.Outer))
                    {
                        if (area == null || area.Area <= doc.ModelAbsoluteTolerance * doc.ModelAbsoluteTolerance)
                            throw new InvalidOperationException("Outer profile has no usable area.");
                        profile.Plane.Origin = area.Centroid;
                    }
                    if (profile.Inner != null)
                    {
                        Plane innerPlane;
                        if (!profile.Inner.IsValid || !profile.Inner.IsClosed ||
                            !profile.Inner.TryGetPlane(out innerPlane, doc.ModelAbsoluteTolerance))
                            throw new InvalidOperationException("Inner profile must be a valid closed planar curve.");
                        using (var self = Intersection.CurveSelf(profile.Inner, doc.ModelAbsoluteTolerance))
                            if (self != null && self.Count > 0)
                                throw new InvalidOperationException("Inner profile must not cross itself.");
                        if (Math.Abs(profile.Plane.DistanceTo(innerPlane.Origin)) > doc.ModelAbsoluteTolerance ||
                            Math.Abs(Math.Abs(profile.Plane.Normal * innerPlane.Normal) - 1) > 1e-6)
                            throw new InvalidOperationException("Profile curves must lie in the same plane.");
                        if (Curve.PlanarClosedCurveRelationship(profile.Outer, profile.Inner, profile.Plane,
                            doc.ModelAbsoluteTolerance) != RegionContainment.BInsideA)
                            throw new InvalidOperationException("The inner curve must be strictly inside the outer curve.");
                    }
                    return profile;
                }
                catch { profile.Dispose(); throw; }
            }

            public void Dispose() { Outer?.Dispose(); Inner?.Dispose(); }
        }
    }
}
