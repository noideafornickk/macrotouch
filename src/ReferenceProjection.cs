using System;
using System.Collections.Generic;
using System.Drawing;

namespace MacroTouch
{
    // An image-only experiment. No capture, HWND, timing, input or execution
    // permission lives here. A measured relation is not a click-error bound.
    public struct ReferencePosition
    {
        public double X, Y;
        public ReferencePosition(double x, double y) { X = x; Y = y; }
    }

    public sealed class ReferencePair
    {
        public string Name;
        public ReferencePosition Reference, Current;
        // Chosen before measuring. Reserved observations never enter the fit.
        public bool Reserved;
    }

    public sealed class ReferenceTarget
    {
        public string Id, Name;
        public ReferencePosition Reference;
        // A manually observed destination, not the projected destination.
        public ReferencePosition? Observed;
    }

    public enum ReferenceProjectionState { Unverified, Mismatch, Measured }

    public sealed class ReferenceProjectionError
    {
        public string Name;
        public ReferencePosition Observed, Projected;
        public bool Covered;
        public double ErrorPixels;
    }

    public sealed class ReferenceTargetProjection
    {
        public string Id, Name, Reason;
        public ReferencePosition Projected;
        public bool Covered, HasObservedError;
        public double ObservedErrorPixels;
    }

    public sealed class ReferenceProjectionResult
    {
        public ReferenceProjectionState State;
        public string Reason;
        public readonly List<ReferenceProjectionError> FitErrors = new List<ReferenceProjectionError>();
        public readonly List<ReferenceProjectionError> ReservedErrors = new List<ReferenceProjectionError>();
        public readonly List<ReferenceTargetProjection> Targets = new List<ReferenceTargetProjection>();
        public double MaximumReservedError;
        public double DiagnosticLimitPixels;
    }

    // Shared pixel-centre mapping for the image-only teaching surface. DPI
    // changes only the viewport; stored points remain original image pixels.
    internal static class ReferencePhotoCoordinates
    {
        internal static RectangleF Fit(Size image, Size viewport)
        {
            if (image.Width < 1 || image.Height < 1 || viewport.Width <= 2 || viewport.Height <= 2) return RectangleF.Empty;
            float scale = Math.Min((viewport.Width - 2f) / image.Width, (viewport.Height - 2f) / image.Height);
            return new RectangleF((viewport.Width - image.Width * scale) / 2, (viewport.Height - image.Height * scale) / 2,
                image.Width * scale, image.Height * scale);
        }
        internal static PointF ToViewport(ReferencePosition point, Size image, RectangleF area)
        { return new PointF(area.X + (float)((point.X + .5) * area.Width / image.Width), area.Y + (float)((point.Y + .5) * area.Height / image.Height)); }
        internal static bool TryFromViewport(PointF point, Size image, RectangleF area, out ReferencePosition position)
        {
            position = new ReferencePosition();
            if (image.Width < 1 || image.Height < 1 || area.Width <= 0 || area.Height <= 0 || !area.Contains(point)) return false;
            position = new ReferencePosition(Math.Max(0, Math.Min(image.Width - 1, (point.X - area.X) * image.Width / area.Width - .5)),
                Math.Max(0, Math.Min(image.Height - 1, (point.Y - area.Y) * image.Height / area.Height - .5)));
            return true;
        }
    }

    public static class ReferenceProjection
    {
        public const int MaximumPairs = 64;
        public const int MaximumTargets = 256;
        // Numerical/experimental coverage guards, not unit-placement margins.
        private const double MinimumHullFraction = 0.01;
        private const double MinimumSpreadRatio = 0.001;

        public static ReferenceProjectionResult Measure(Size referenceSize, Size currentSize,
            IList<ReferencePair> pairs, IList<ReferenceTarget> targets, double diagnosticLimitPixels)
        {
            var result = new ReferenceProjectionResult { State = ReferenceProjectionState.Unverified,
                DiagnosticLimitPixels = diagnosticLimitPixels };
            if (!ValidSize(referenceSize) || !ValidSize(currentSize))
                return Refuse(result, "Dimensões de imagem inválidas.");
            if (!Finite(diagnosticLimitPixels) || diagnosticLimitPixels <= 0 || diagnosticLimitPixels > 100)
                return Refuse(result, "O limite de comparação precisa estar entre 0 e 100 px.");
            if (pairs == null || pairs.Count > MaximumPairs || (targets != null && targets.Count > MaximumTargets))
                return Refuse(result, "Quantidade de pontos inválida.");

            var fit = new List<ReferencePair>();
            var reserved = new List<ReferencePair>();
            var source = new List<ReferencePosition>();
            var destination = new List<ReferencePosition>();
            for (int i = 0; i < pairs.Count; i++)
            {
                var pair = pairs[i];
                if (pair == null || !Inside(pair.Reference, referenceSize) || !Inside(pair.Current, currentSize))
                    return Refuse(result, "Um ponto está fora da imagem ou tem coordenadas inválidas.");
                for (int j = 0; j < i; j++)
                    if (Distance(pair.Reference, pairs[j].Reference) < 1 || Distance(pair.Current, pairs[j].Current) < 1)
                        return Refuse(result, "Pontos repetidos ou muito próximos: as reservas devem ser independentes do ajuste.");
                if (pair.Reserved) reserved.Add(pair);
                else { fit.Add(pair); source.Add(pair.Reference); destination.Add(pair.Current); }
            }
            if (fit.Count < 4) return Refuse(result, "Marque pelo menos quatro pares de ajuste, bem distribuídos no mesmo plano.");
            if (reserved.Count < 2) return Refuse(result, "Marque pelo menos dois pares reservados, separados dos pontos de ajuste.");
            if (targets != null)
                foreach (var target in targets)
                    if (target == null || !Inside(target.Reference, referenceSize) ||
                        (target.Observed.HasValue && !Inside(target.Observed.Value, currentSize)))
                        return Refuse(result, "Um alvo possui coordenadas inválidas.");

            var sourceHull = Hull(source);
            var destinationHull = Hull(destination);
            if (!Spread(source, sourceHull, referenceSize) || !Spread(destination, destinationHull, currentSize))
                return Refuse(result, "Pontos alinhados ou concentrados demais. Distribua o ajuste ao redor dos alvos.");
            double[] matrix;
            if (!Fit(source, destination, out matrix))
                return Refuse(result, "Não foi possível estimar uma transformação estável com esses pontos.");
            // Reject a horizon crossing inside the supported source region.
            double sign = 0;
            foreach (var vertex in sourceHull)
            {
                double d = matrix[6] * vertex.X + matrix[7] * vertex.Y + matrix[8];
                if (!Finite(d) || Math.Abs(d) < 1e-8 || (sign != 0 && Math.Sign(d) != sign))
                    return Refuse(result, "A transformação cruza uma região sem projeção estável.");
                sign = Math.Sign(d);
            }

            bool mismatch = false;
            foreach (var pair in fit)
            {
                ReferencePosition projected;
                if (!Project(matrix, pair.Reference, out projected))
                    return Refuse(result, "Um ponto de ajuste não pode ser projetado.");
                double error = Distance(projected, pair.Current);
                result.FitErrors.Add(new ReferenceProjectionError { Name = pair.Name,
                    Observed = pair.Current, Projected = projected, Covered = true, ErrorPixels = error });
                if (error > diagnosticLimitPixels) mismatch = true;
            }
            foreach (var pair in reserved)
            {
                ReferencePosition projected;
                if (!Project(matrix, pair.Reference, out projected))
                    return Refuse(result, "Um ponto reservado não pode ser projetado.");
                bool covered = InHull(pair.Reference, sourceHull) && InHull(pair.Current, destinationHull)
                    && InHull(projected, destinationHull) && Inside(projected, currentSize);
                double error = Distance(projected, pair.Current);
                result.ReservedErrors.Add(new ReferenceProjectionError { Name = pair.Name,
                    Observed = pair.Current, Projected = projected, Covered = covered, ErrorPixels = error });
                result.MaximumReservedError = Math.Max(result.MaximumReservedError, error);
                if (!covered || error > diagnosticLimitPixels) mismatch = true;
            }
            if (targets != null)
                foreach (var target in targets)
                {
                    ReferencePosition projected;
                    bool projectedOk = Project(matrix, target.Reference, out projected);
                    bool covered = projectedOk && Inside(projected, currentSize) &&
                        InHull(target.Reference, sourceHull) && InHull(projected, destinationHull);
                    var item = new ReferenceTargetProjection { Id = target.Id, Name = target.Name,
                        Projected = projected, Covered = covered,
                        Reason = covered ? "Projeção diagnóstica; margem de clique não medida." : "Fora da área sustentada: não extrapolar." };
                    if (covered && target.Observed.HasValue)
                    {
                        item.HasObservedError = true;
                        item.ObservedErrorPixels = Distance(projected, target.Observed.Value);
                        if (item.ObservedErrorPixels > diagnosticLimitPixels) mismatch = true;
                    }
                    result.Targets.Add(item);
                }
            result.State = mismatch ? ReferenceProjectionState.Mismatch : ReferenceProjectionState.Measured;
            result.Reason = mismatch
                ? "Ajustes, reservas ou alvos observados não sustentam o limite escolhido, ou há reservas fora da área de ajuste. Nenhum comando foi enviado."
                : "Relação medida nas reservas. Isso não confirma o enquadramento 3D nem a segurança dos cliques.";
            return result;
        }

        private static ReferenceProjectionResult Refuse(ReferenceProjectionResult result, string reason)
        { result.State = ReferenceProjectionState.Unverified; result.Reason = reason; return result; }
        private static bool Finite(double value) { return !double.IsNaN(value) && !double.IsInfinity(value); }
        private static bool ValidSize(Size size)
        { return size.Width > 1 && size.Height > 1 && size.Width <= 16384 && size.Height <= 16384 && (long)size.Width * size.Height <= 32000000; }
        private static bool Inside(ReferencePosition p, Size size)
        { return Finite(p.X) && Finite(p.Y) && p.X >= 0 && p.Y >= 0 && p.X <= size.Width - 1 && p.Y <= size.Height - 1; }
        private static double Distance(ReferencePosition a, ReferencePosition b)
        { double x = a.X - b.X, y = a.Y - b.Y; return Math.Sqrt(x * x + y * y); }
        private static double Cross(ReferencePosition a, ReferencePosition b, ReferencePosition c)
        { return (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X); }

        private static List<ReferencePosition> Hull(List<ReferencePosition> points)
        {
            var sorted = new List<ReferencePosition>(points);
            sorted.Sort(delegate(ReferencePosition a, ReferencePosition b) { int x = a.X.CompareTo(b.X); return x != 0 ? x : a.Y.CompareTo(b.Y); });
            var hull = new List<ReferencePosition>();
            foreach (var p in sorted)
            {
                while (hull.Count >= 2 && Cross(hull[hull.Count - 2], hull[hull.Count - 1], p) <= 0) hull.RemoveAt(hull.Count - 1);
                hull.Add(p);
            }
            int lower = hull.Count;
            for (int i = sorted.Count - 2; i >= 0; i--)
            {
                var p = sorted[i];
                while (hull.Count > lower && Cross(hull[hull.Count - 2], hull[hull.Count - 1], p) <= 0) hull.RemoveAt(hull.Count - 1);
                hull.Add(p);
            }
            if (hull.Count > 1) hull.RemoveAt(hull.Count - 1);
            return hull;
        }

        private static bool InHull(ReferencePosition point, List<ReferencePosition> hull)
        {
            if (hull.Count < 3) return false;
            for (int i = 0; i < hull.Count; i++)
                if (Cross(hull[i], hull[(i + 1) % hull.Count], point) < -0.00001) return false;
            return true;
        }

        private static bool Spread(List<ReferencePosition> points, List<ReferencePosition> hull, Size image)
        {
            if (hull.Count < 3) return false;
            double area = 0;
            for (int i = 0; i < hull.Count; i++)
                area += hull[i].X * hull[(i + 1) % hull.Count].Y - hull[i].Y * hull[(i + 1) % hull.Count].X;
            if (Math.Abs(area) * .5 < image.Width * (double)image.Height * MinimumHullFraction) return false;
            double mx = 0, my = 0;
            foreach (var p in points) { mx += p.X; my += p.Y; }
            mx /= points.Count; my /= points.Count;
            double xx = 0, yy = 0, xy = 0;
            foreach (var p in points) { double x = p.X - mx, y = p.Y - my; xx += x * x; yy += y * y; xy += x * y; }
            double trace = xx + yy, root = Math.Sqrt((xx - yy) * (xx - yy) + 4 * xy * xy);
            return trace > 0 && (trace - root) / (trace + root) > MinimumSpreadRatio;
        }

        private static bool Fit(List<ReferencePosition> source, List<ReferencePosition> destination, out double[] matrix)
        {
            matrix = null;
            double[] a = Normalization(source), b = Normalization(destination);
            if (a == null || b == null) return false;
            var normal = new double[8, 9];
            for (int i = 0; i < source.Count; i++)
            {
                double x = a[0] * (source[i].X - a[1]), y = a[0] * (source[i].Y - a[2]);
                double u = b[0] * (destination[i].X - b[1]), v = b[0] * (destination[i].Y - b[2]);
                Accumulate(normal, new[] { x, y, 1.0, 0.0, 0.0, 0.0, -u * x, -u * y }, u);
                Accumulate(normal, new[] { 0.0, 0.0, 0.0, x, y, 1.0, -v * x, -v * y }, v);
            }
            double[] solution;
            if (!Solve(normal, out solution)) return false;
            var h = new[] { solution[0], solution[1], solution[2], solution[3], solution[4], solution[5], solution[6], solution[7], 1.0 };
            double det = h[0] * (h[4] * h[8] - h[5] * h[7]) - h[1] * (h[3] * h[8] - h[5] * h[6]) + h[2] * (h[3] * h[7] - h[4] * h[6]);
            double magnitude = 0;
            foreach (double value in h) magnitude = Math.Max(magnitude, Math.Abs(value));
            if (!Finite(det) || Math.Abs(det) < 1e-9 * magnitude * magnitude * magnitude) return false;
            double[] from = { a[0], 0, -a[0] * a[1], 0, a[0], -a[0] * a[2], 0, 0, 1 };
            double[] to = { 1 / b[0], 0, b[1], 0, 1 / b[0], b[2], 0, 0, 1 };
            matrix = Multiply(Multiply(to, h), from);
            double max = 0;
            foreach (double value in matrix) { if (!Finite(value)) return false; max = Math.Max(max, Math.Abs(value)); }
            if (max <= 0) return false;
            for (int i = 0; i < matrix.Length; i++) matrix[i] /= max;
            return true;
        }

        private static double[] Normalization(List<ReferencePosition> points)
        {
            double x = 0, y = 0, distance = 0;
            foreach (var p in points) { x += p.X; y += p.Y; }
            x /= points.Count; y /= points.Count;
            foreach (var p in points) distance += Distance(p, new ReferencePosition(x, y));
            distance /= points.Count;
            return distance < 1e-8 ? null : new[] { Math.Sqrt(2) / distance, x, y };
        }
        private static void Accumulate(double[,] normal, double[] row, double value)
        {
            for (int i = 0; i < 8; i++)
            {
                for (int j = 0; j < 8; j++) normal[i, j] += row[i] * row[j];
                normal[i, 8] += row[i] * value;
            }
        }
        private static bool Solve(double[,] matrix, out double[] answer)
        {
            answer = null;
            double max = 0;
            for (int i = 0; i < 8; i++) for (int j = 0; j < 8; j++) max = Math.Max(max, Math.Abs(matrix[i, j]));
            if (!Finite(max) || max == 0) return false;
            for (int column = 0; column < 8; column++)
            {
                int pivot = column;
                for (int row = column + 1; row < 8; row++)
                    if (Math.Abs(matrix[row, column]) > Math.Abs(matrix[pivot, column])) pivot = row;
                if (!Finite(matrix[pivot, column]) || Math.Abs(matrix[pivot, column]) < max * 1e-10) return false;
                if (pivot != column) for (int j = column; j <= 8; j++)
                { double t = matrix[column, j]; matrix[column, j] = matrix[pivot, j]; matrix[pivot, j] = t; }
                double divisor = matrix[column, column];
                for (int j = column; j <= 8; j++) matrix[column, j] /= divisor;
                for (int row = 0; row < 8; row++)
                {
                    if (row == column) continue;
                    double factor = matrix[row, column];
                    for (int j = column; j <= 8; j++) matrix[row, j] -= factor * matrix[column, j];
                }
            }
            answer = new double[8];
            for (int i = 0; i < 8; i++) { answer[i] = matrix[i, 8]; if (!Finite(answer[i])) return false; }
            return true;
        }
        private static double[] Multiply(double[] a, double[] b)
        {
            var result = new double[9];
            for (int row = 0; row < 3; row++) for (int column = 0; column < 3; column++)
                for (int k = 0; k < 3; k++) result[row * 3 + column] += a[row * 3 + k] * b[k * 3 + column];
            return result;
        }
        private static bool Project(double[] matrix, ReferencePosition p, out ReferencePosition projected)
        {
            projected = new ReferencePosition();
            double d = matrix[6] * p.X + matrix[7] * p.Y + matrix[8];
            if (!Finite(d) || Math.Abs(d) < 1e-8) return false;
            projected = new ReferencePosition((matrix[0] * p.X + matrix[1] * p.Y + matrix[2]) / d,
                (matrix[3] * p.X + matrix[4] * p.Y + matrix[5]) / d);
            return Finite(projected.X) && Finite(projected.Y);
        }
    }
}
