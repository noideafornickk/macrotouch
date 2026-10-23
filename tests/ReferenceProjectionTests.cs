using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;

namespace MacroTouch.Tests
{
    // Deterministic geometry only. No screenshots, handles, mouse or keyboard.
    public static class ReferenceProjectionTests
    {
        private static readonly Size Image = new Size(1000, 800);
        private static void Check(bool yes, string message) { if (!yes) throw new Exception(message); }
        private static void Near(double actual, double expected, string message)
        { Check(Math.Abs(actual - expected) < 0.0001, message + ": " + actual + " != " + expected); }

        public static void RunChecks()
        {
            TranslationAndPerspective();
            IndependentReservations();
            TargetCoverageAndError();
            InvalidAndDegenerateData();
            PhotoCoordinates();
            NoInputSurface();
        }

        private static ReferencePosition Translate(ReferencePosition p) { return new ReferencePosition(p.X + 12, p.Y - 7); }
        private static ReferencePosition Perspective(ReferencePosition p)
        {
            double d = .0001 * p.X + .00005 * p.Y + 1;
            return new ReferencePosition((1.02 * p.X + .03 * p.Y + 12) / d, (-.02 * p.X + .99 * p.Y + 7) / d);
        }
        private static List<ReferencePair> Fixture(Func<ReferencePosition, ReferencePosition> project)
        {
            var points = new[] { new ReferencePosition(100, 100), new ReferencePosition(800, 100),
                new ReferencePosition(800, 650), new ReferencePosition(100, 650),
                new ReferencePosition(260, 250), new ReferencePosition(650, 470) };
            var pairs = new List<ReferencePair>();
            for (int i = 0; i < points.Length; i++)
                pairs.Add(new ReferencePair { Name = "P" + i, Reference = points[i], Current = project(points[i]), Reserved = i >= 4 });
            return pairs;
        }
        private static ReferenceProjectionResult Measure(IList<ReferencePair> pairs)
        { return ReferenceProjection.Measure(Image, Image, pairs, null, 2); }

        public static void TranslationAndPerspective()
        {
            foreach (var transform in new Func<ReferencePosition, ReferencePosition>[] { Translate, Perspective })
            {
                var target = new ReferenceTarget { Id = "u1", Name = "Unidade 1", Reference = new ReferencePosition(430, 370) };
                var result = ReferenceProjection.Measure(Image, Image, Fixture(transform), new[] { target }, 2);
                Check(result.State == ReferenceProjectionState.Measured, "a stable relation with independent observations must be measured");
                Check(result.ReservedErrors.Count == 2 && result.FitErrors.Count == 4, "fit and reservations must stay distinct");
                Near(result.MaximumReservedError, 0, "holdout residual");
                var expected = transform(target.Reference);
                Near(result.Targets[0].Projected.X, expected.X, "projected X");
                Near(result.Targets[0].Projected.Y, expected.Y, "projected Y");
                Check(result.Targets[0].Covered && !result.Targets[0].HasObservedError, "projection alone must not invent an observed target error");
            }
            // Extra controls exercise overdetermined least squares (not a four-point-only solver).
            var many = Fixture(Perspective);
            foreach (var p in new[] { new ReferencePosition(450, 100), new ReferencePosition(450, 650), new ReferencePosition(100, 350) })
                many.Add(new ReferencePair { Reference = p, Current = Perspective(p), Name = "extra" });
            var measured = Measure(many);
            Check(measured.State == ReferenceProjectionState.Measured && measured.FitErrors.Count == 7, "overdetermined fit failed");
            Near(measured.MaximumReservedError, 0, "overdetermined holdout residual");
        }

        public static void IndependentReservations()
        {
            var pairs = Fixture(Translate);
            pairs[4].Current = new ReferencePosition(pairs[4].Current.X + 11, pairs[4].Current.Y);
            var target = new ReferenceTarget { Reference = new ReferencePosition(430, 370), Name = "target" };
            var result = ReferenceProjection.Measure(Image, Image, pairs, new[] { target }, 2);
            Check(result.State == ReferenceProjectionState.Mismatch, "a bad independent observation must not be accepted");
            Near(result.ReservedErrors[0].ErrorPixels, 11, "wrong reserved destination must be measured, not used to fit");
            Near(result.Targets[0].Projected.X, 442, "a reservation changed the fitted X");
            Near(result.Targets[0].Projected.Y, 363, "a reservation changed the fitted Y");
            foreach (var error in result.FitErrors) Near(error.ErrorPixels, 0, "held-out data leaked into the fit");
            pairs = Fixture(Translate); pairs.RemoveAt(5);
            Check(Measure(pairs).State == ReferenceProjectionState.Unverified, "one reserved observation is insufficient");
            pairs = Fixture(Translate); pairs[4].Reserved = false; pairs[5].Reserved = false;
            Check(Measure(pairs).State == ReferenceProjectionState.Unverified, "all fit points are not validation");
            pairs = Fixture(Translate); pairs[4].Reference = pairs[0].Reference; pairs[4].Current = pairs[0].Current;
            Check(Measure(pairs).State == ReferenceProjectionState.Unverified, "a training point reused as reservation is not independent");
            pairs = Fixture(Translate); pairs[4].Current = pairs[1].Current;
            Check(Measure(pairs).State == ReferenceProjectionState.Unverified, "reusing a destination in a reservation is not independent");
            pairs = Fixture(Translate); pairs[4].Reference = new ReferencePosition(50, 300); pairs[4].Current = Translate(pairs[4].Reference);
            result = Measure(pairs);
            Check(result.State == ReferenceProjectionState.Mismatch && !result.ReservedErrors[0].Covered, "an extrapolated reservation must not validate the model");
        }

        public static void TargetCoverageAndError()
        {
            var targets = new[] {
                new ReferenceTarget { Id = "inside", Name = "inside", Reference = new ReferencePosition(430, 370), Observed = new ReferencePosition(445, 367) },
                new ReferenceTarget { Id = "outside", Name = "outside", Reference = new ReferencePosition(50, 350) },
                new ReferenceTarget { Id = "boundary", Name = "boundary", Reference = new ReferencePosition(100, 400) }
            };
            var result = ReferenceProjection.Measure(Image, Image, Fixture(Translate), targets, 2);
            Check(result.State == ReferenceProjectionState.Mismatch, "a known target error above the limit must not be hidden by good reservations");
            Check(result.Targets[0].Covered && result.Targets[0].HasObservedError, "independent target observation was lost");
            Near(result.Targets[0].ObservedErrorPixels, 5, "target error is Euclidean distance to independent observation");
            Check(!result.Targets[1].Covered, "an in-image target outside the support polygon must not be extrapolated");
            Check(result.Targets[2].Covered, "a target on the supported edge was rejected by floating point noise");
            Check(result.Targets[0].Id == "inside" && result.Targets[1].Id == "outside", "target identity/order must survive projection");
        }

        public static void InvalidAndDegenerateData()
        {
            var pairs = Fixture(Translate);
            pairs[0].Reference = new ReferencePosition(double.NaN, 20);
            Check(Measure(pairs).State == ReferenceProjectionState.Unverified, "NaN source accepted");
            pairs = Fixture(Translate); pairs[0].Current = new ReferencePosition(100, double.PositiveInfinity);
            Check(Measure(pairs).State == ReferenceProjectionState.Unverified, "infinite destination accepted");
            pairs = Fixture(Translate); pairs[0].Reference = new ReferencePosition(-1, 100);
            Check(Measure(pairs).State == ReferenceProjectionState.Unverified, "negative image coordinates accepted");
            pairs = Fixture(Translate); pairs[0].Current = new ReferencePosition(Image.Width, 100);
            Check(Measure(pairs).State == ReferenceProjectionState.Unverified, "right-edge outside image accepted");
            pairs = Fixture(Translate); pairs[1].Reference = pairs[0].Reference;
            Check(Measure(pairs).State == ReferenceProjectionState.Unverified, "duplicated fit source accepted");
            pairs = Fixture(Translate);
            for (int i = 0; i < 4; i++) pairs[i].Reference = new ReferencePosition(100 + 100 * i, 100 + 50 * i);
            Check(Measure(pairs).State == ReferenceProjectionState.Unverified, "collinear source accepted");
            pairs = Fixture(Translate);
            for (int i = 0; i < 4; i++) pairs[i].Current = new ReferencePosition(100 + 100 * i, 100 + 50 * i);
            Check(Measure(pairs).State == ReferenceProjectionState.Unverified, "collinear destination accepted");
            pairs = Fixture(Translate);
            var concentrated = new[] { new ReferencePosition(100, 100), new ReferencePosition(104, 100), new ReferencePosition(104, 104), new ReferencePosition(100, 104) };
            for (int i = 0; i < 4; i++) { pairs[i].Reference = concentrated[i]; pairs[i].Current = Translate(concentrated[i]); }
            Check(Measure(pairs).State == ReferenceProjectionState.Unverified, "tiny support region accepted");
            pairs = Fixture(Translate);
            pairs[0].Current = new ReferencePosition(300, 400); // inconsistent with the remaining scene; no permissive fallback
            Check(Measure(pairs).State != ReferenceProjectionState.Measured, "inconsistent fit was accepted");
            Check(ReferenceProjection.Measure(Size.Empty, Image, Fixture(Translate), null, 2).State == ReferenceProjectionState.Unverified, "empty image accepted");
            Check(ReferenceProjection.Measure(Image, Image, Fixture(Translate), null, double.NaN).State == ReferenceProjectionState.Unverified, "NaN comparison limit accepted");
            Check(ReferenceProjection.Measure(Image, Image, Fixture(Translate), null, 0).State == ReferenceProjectionState.Unverified, "zero comparison limit accepted");
            Check(ReferenceProjection.Measure(Image, Image, null, null, 2).State == ReferenceProjectionState.Unverified, "null pairs accepted");
            Check(ReferenceProjection.Measure(Image, Image, Fixture(Translate), new[] { new ReferenceTarget { Reference = new ReferencePosition(5000, 20) } }, 2).State == ReferenceProjectionState.Unverified, "invalid target accepted");
            pairs = Fixture(Translate); pairs.Add(null);
            Check(Measure(pairs).State == ReferenceProjectionState.Unverified, "null pair accepted");
            pairs = new List<ReferencePair>();
            for (int i = 0; i <= ReferenceProjection.MaximumPairs; i++) pairs.Add(new ReferencePair());
            Check(Measure(pairs).State == ReferenceProjectionState.Unverified, "unbounded pair count accepted");
        }

        public static void NoInputSurface()
        {
            // Architecture boundary, supplemental to numerical tests: the API
            // exposes measurements, no callback/handle to authorize execution.
            foreach (var method in typeof(ReferenceProjection).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            {
                Check(method.GetCustomAttributes(typeof(DllImportAttribute), false).Length == 0, "projection contains a native binding");
                foreach (var parameter in method.GetParameters())
                    Check(parameter.ParameterType != typeof(IntPtr) && !typeof(Delegate).IsAssignableFrom(parameter.ParameterType), "projection exposes an action/handle capability");
            }
            foreach (var field in typeof(ReferenceProjectionResult).GetFields(BindingFlags.Public | BindingFlags.Instance))
                Check(!typeof(Delegate).IsAssignableFrom(field.FieldType) && field.FieldType != typeof(IntPtr), "measurement result carries an action capability");
        }

        public static void PhotoCoordinates()
        {
            var image = new Size(1366, 705);
            foreach (var viewport in new[] { new Size(520, 330), new Size(650, 413), new Size(1040, 660), new Size(250, 700) })
            {
                var area = ReferencePhotoCoordinates.Fit(image, viewport);
                foreach (var point in new[] { new ReferencePosition(0, 0), new ReferencePosition(1365, 704), new ReferencePosition(816, 453) })
                {
                    var display = ReferencePhotoCoordinates.ToViewport(point, image, area);
                    ReferencePosition measured;
                    Check(ReferencePhotoCoordinates.TryFromViewport(display, image, area, out measured), "displayed photo point could not be picked");
                    Check(Math.Abs(measured.X - point.X) < .001 && Math.Abs(measured.Y - point.Y) < .001, "photo coordinates changed with preview size/DPI");
                }
                ReferencePosition ignored;
                Check(!ReferencePhotoCoordinates.TryFromViewport(new PointF(0, 0), image, area, out ignored), "letterbox was accepted as a photo point");
                Check(!ReferencePhotoCoordinates.TryFromViewport(new PointF(area.Right, area.Bottom), image, area, out ignored), "exclusive bottom/right edge accepted");
            }
            Check(ReferencePhotoCoordinates.Fit(image, Size.Empty).IsEmpty, "empty viewport mapping accepted");
        }
    }
}
