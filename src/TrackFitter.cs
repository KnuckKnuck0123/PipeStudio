using System;
using Rhino.Geometry;

namespace PipeStudio
{
    // Fit every section track with the same parameters and knots, preserving the
    // correspondence required by the ruled surfaces between neighboring tracks.
    internal static class TrackFitter
    {
        internal static NurbsCurve[] Fit(Curve[] reference, int count, int checks)
        {
            if (count < 4) return null;
            var internalKnots = new double[count - 4];
            for (int i = 0; i < internalKnots.Length; ++i)
                internalKnots[i] = (double)(i + 1) / (count - 3);
            return Fit(reference, internalKnots, checks);
        }

        internal static NurbsCurve[] Fit(Curve[] reference, double[] internalKnots, int checks)
        {
            if (reference == null || reference.Length == 0 || internalKnots == null)
                return null;
            int count = internalKnots.Length + 4;
            if (checks < count) return null;
            int unknowns = count - 2, coordinates = reference.Length * 3;
            var matrix = new double[unknowns, 4];
            var values = new double[unknowns, coordinates];
            var knots = new double[count + 4];
            for (int i = 0; i < internalKnots.Length; ++i)
            {
                double value = internalKnots[i];
                if (!(value > 0 && value < 1) || (i > 0 && value < internalKnots[i - 1])) return null;
                knots[i + 4] = value;
            }
            for (int i = count; i < knots.Length; ++i) knots[i] = 1;
            var ends = new Point3d[reference.Length, 2];
            for (int c = 0; c < reference.Length; ++c)
            {
                ends[c, 0] = reference[c].PointAtStart;
                ends[c, 1] = reference[c].PointAtEnd;
            }
            for (int sample = 1; sample < checks; ++sample)
            {
                double t = (double)sample / checks;
                int span = 3;
                while (span < count - 1 && t >= knots[span + 1]) ++span;
                var basis = Basis(knots, span, t);
                var target = new double[coordinates];
                for (int c = 0; c < reference.Length; ++c)
                {
                    var p = reference[c].PointAt(reference[c].Domain.ParameterAt(t));
                    for (int k = 0; k < 4; ++k)
                    {
                        int control = span - 3 + k;
                        if (control == 0) p -= basis[k] * (Vector3d)ends[c, 0];
                        if (control == count - 1) p -= basis[k] * (Vector3d)ends[c, 1];
                    }
                    target[c * 3] = p.X; target[c * 3 + 1] = p.Y; target[c * 3 + 2] = p.Z;
                }
                for (int k = 0; k < 4; ++k)
                {
                    int row = span - 4 + k;
                    if (row < 0 || row >= unknowns) continue;
                    for (int c = 0; c < coordinates; ++c) values[row, c] += basis[k] * target[c];
                    for (int j = 0; j <= k; ++j)
                    {
                        int column = span - 4 + j;
                        if (column >= 0 && column < unknowns)
                            matrix[row, row - column] += basis[k] * basis[j];
                    }
                }
            }
            // Cubic basis functions overlap at most three neighbors. Factor the
            // symmetric normal matrix in place using its four lower diagonals.
            for (int i = 0; i < unknowns; ++i)
                for (int j = Math.Max(0, i - 3); j <= i; ++j)
                {
                    double v = matrix[i, i - j];
                    for (int k = Math.Max(0, i - 3); k < j; ++k)
                        v -= matrix[i, i - k] * matrix[j, j - k];
                    if (i == j)
                    {
                        if (!(v > 1e-14)) return null;
                        matrix[i, 0] = Math.Sqrt(v);
                    }
                    else matrix[i, i - j] = v / matrix[j, 0];
                }
            for (int i = 0; i < unknowns; ++i)
                for (int c = 0; c < coordinates; ++c)
                {
                    double v = values[i, c];
                    for (int j = Math.Max(0, i - 3); j < i; ++j) v -= matrix[i, i - j] * values[j, c];
                    values[i, c] = v / matrix[i, 0];
                }
            for (int i = unknowns - 1; i >= 0; --i)
                for (int c = 0; c < coordinates; ++c)
                {
                    double v = values[i, c];
                    for (int j = i + 1; j <= Math.Min(unknowns - 1, i + 3); ++j)
                        v -= matrix[j, j - i] * values[j, c];
                    values[i, c] = v / matrix[i, 0];
                }
            var result = new NurbsCurve[reference.Length];
            try
            {
                for (int c = 0; c < result.Length; ++c)
                {
                    var curve = result[c] = new NurbsCurve(3, false, 4, count);
                    for (int i = 0; i < curve.Knots.Count; ++i) curve.Knots[i] = knots[i + 1];
                    curve.Points.SetPoint(0, ends[c, 0]);
                    curve.Points.SetPoint(count - 1, ends[c, 1]);
                    for (int i = 0; i < unknowns; ++i)
                        curve.Points.SetPoint(i + 1, values[i, c * 3], values[i, c * 3 + 1], values[i, c * 3 + 2]);
                }
                return result;
            }
            catch
            {
                foreach (var curve in result) curve?.Dispose();
                throw;
            }
        }

        private static double[] Basis(double[] knots, int span, double t)
        {
            var values = new double[4]; var left = new double[4]; var right = new double[4];
            values[0] = 1;
            for (int degree = 1; degree <= 3; ++degree)
            {
                left[degree] = t - knots[span + 1 - degree];
                right[degree] = knots[span + degree] - t;
                double saved = 0;
                for (int i = 0; i < degree; ++i)
                {
                    double v = values[i] / (right[i + 1] + left[degree - i]);
                    values[i] = saved + right[i + 1] * v;
                    saved = left[degree - i] * v;
                }
                values[degree] = saved;
            }
            return values;
        }
    }
}
