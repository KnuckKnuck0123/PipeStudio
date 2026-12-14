using System;
using System.Collections.Generic;
using System.Linq;
using Rhino.Geometry;

namespace PipeStudio
{
    /// <summary>Conservative material checks before a union replaces its inputs.</summary>
    internal static class JoinQuality
    {
        internal static bool CoversInputs(IEnumerable<Brep> inputGeometry,
            IEnumerable<Brep> outputGeometry, double tolerance)
        {
            var inputs = inputGeometry?.ToArray();
            var outputs = outputGeometry?.ToArray();
            if (inputs == null || inputs.Length == 0 || outputs == null || outputs.Length == 0 ||
                outputs.Any(body => body == null || !body.IsValid || !body.IsSolid)) return false;
            try
            {
                double sum = 0, largest = 0, union = 0;
                foreach (var input in inputs)
                {
                    if (input == null || !input.IsValid || !input.IsSolid) return false;
                    double volume = Math.Abs(input.GetVolume());
                    if (!PositiveFinite(volume)) return false;
                    sum += volume; largest = Math.Max(largest, volume);
                    var samples = InteriorSamples(input, tolerance);
                    // Unknown material coverage is not a successful validated union.
                    if (samples.Count == 0) return false;
                    int covered = 0;
                    foreach (var point in samples)
                        if (outputs.Any(body => body.IsPointInside(point, tolerance, false))) covered++;
                    // Require at least 80% interior coverage per input so miter-corner or
                    // deduplicated-end trims pass while dropped beams/branches are rejected.
                    if (covered * 5 < samples.Count * 4) return false;
                }
                foreach (var output in outputs)
                {
                    double volume = Math.Abs(output.GetVolume());
                    if (!PositiveFinite(volume)) return false;
                    union += volume;
                }
                // Mass-property integration and trims can have small numeric error.
                // The union cannot contain more than the sum, or less than one whole input.
                double allowance = Math.Max(sum * .005, Math.Pow(tolerance, 3));
                return PositiveFinite(sum) && PositiveFinite(union) &&
                    union <= sum + allowance && union >= largest - allowance;
            }
            catch { return false; }
        }

        private static bool PositiveFinite(double value)
            => value > 0 && !double.IsNaN(value) && !double.IsInfinity(value);

        private static List<Point3d> InteriorSamples(Brep body, double tolerance)
        {
            var samples = new List<Point3d>();
            double diagonal = body.GetBoundingBox(true).Diagonal.Length;
            double insideTolerance = Math.Max(tolerance * .05, diagonal * 1e-12);
            var depths = new[] { Math.Max(tolerance * 4, diagonal * 1e-5),
                tolerance, tolerance * .25 };
            int stride = Math.Max(1, body.Faces.Count / 24);
            for (int index = 0; index < body.Faces.Count; index += stride)
            {
                var face = body.Faces[index];
                int found = 0;
                foreach (double fu in new[] { .25, .5, .75 })
                {
                    foreach (double fv in new[] { .5, .25, .75 })
                    {
                        double u = face.Domain(0).ParameterAt(fu), v = face.Domain(1).ParameterAt(fv);
                        if (face.IsPointOnFace(u, v) == PointFaceRelation.Exterior) continue;
                        var point = face.PointAt(u, v);
                        var normal = face.NormalAt(u, v);
                        if (!normal.Unitize()) continue;
                        bool added = false;
                        foreach (double depth in depths)
                        {
                            foreach (int sign in new[] { -1, 1 })
                            {
                                var candidate = point + normal * (depth * sign);
                                if (!body.IsPointInside(candidate, insideTolerance, true)) continue;
                                samples.Add(candidate); added = true; break;
                            }
                            if (added) break;
                        }
                        if (added) { found++; break; }
                    }
                    if (found >= 3) break;
                }
            }
            if (samples.Count == 0)
            {
                var bounds = body.GetBoundingBox(true);
                foreach (double x in new[] { .25, .5, .75 })
                    foreach (double y in new[] { .25, .5, .75 })
                        foreach (double z in new[] { .25, .5, .75 })
                        {
                            var point = bounds.PointAt(x, y, z);
                            if (body.IsPointInside(point, insideTolerance, true)) samples.Add(point);
                        }
            }
            return samples;
        }
    }
}
