using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Web.Script.Serialization;

namespace MacroTouch.Tests
{
    // Offline-only parser and local-solver tests; no HWND, game or input.
    public static class CameraVisionControllerTests
    {
        private static readonly string[] Names = { "LU2", "LL1", "RU1", "RU2", "RL1", "LL2", "RL2" };
        private static int _checks;

        public static int Main()
        {
            try
            {
                RunChecks();
                Console.WriteLine("PASS: camera vision controller " + _checks + " checks");
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }

        public static void RunChecks()
        {
            RunSyntheticChecks();
            RunHelperFixtureChecks();
        }

        public static void RunSyntheticChecks()
        {
            ParserBoundaries();
            SolverBoundaries();
        }

        public static void RunHelperFixtureChecks()
        {
            ActualHelperBoundary();
        }

        private static void Check(bool yes, string why)
        {
            _checks++;
            if (!yes) throw new Exception(why);
        }

        private static Dictionary<string, object> Region(double x, double y, int n)
        {
            return new Dictionary<string, object> {
                { "n", n }, { "medianDxDy", new[] { x, y } }, { "medianMovePx", Math.Sqrt(x * x + y * y) }
            };
        }

        private static Dictionary<string, object> Fixture(double x, double y)
        {
            var f = new Dictionary<string, object>();
            var r = new Dictionary<string, object>();
            foreach (string name in Names)
            {
                f[name] = Region(x, y, 25);
                r[name] = Region(-x, -y, 25);
            }
            return new Dictionary<string, object> {
                { "status", "MEASURED" }, { "visionProfileVersion", CameraProfile.FixedVisionVersion },
                { "bidirectionalScene", true }, { "bidirectionalPose", true },
                { "bidirectionalHoldouts", true }, { "sevenRegionCoverage", 7 },
                { "regionalAntiSymmetryMaxPx", 0.0 },
                { "forward", new Dictionary<string, object> {
                    { "sceneRecognized", true }, { "holdoutPass", true }, { "sevenRegions", f } } },
                { "reverse", new Dictionary<string, object> {
                    { "sceneRecognized", true }, { "holdoutPass", true }, { "sevenRegions", r } } }
            };
        }

        private static string Json(Dictionary<string, object> root)
        {
            return new JavaScriptSerializer().Serialize(root);
        }

        private static bool Refuses(Dictionary<string, object> root)
        {
            try { CameraVisionController.ParseEvidence(Json(root)); return false; }
            catch (InvalidDataException) { return true; }
        }

        private static void ParserBoundaries()
        {
            var good = Fixture(-4, 2);
            var evidence = CameraVisionController.ParseEvidence(Json(good));
            Check(evidence.Maximum > 4 && evidence.Vector[0, 0] == -4, "valid seven-region evidence was lost");
            var v = Fixture(-4, 2); v["visionProfileVersion"] = "other-layout";
            Check(Refuses(v), "unknown ROI order/version accepted");
            v = Fixture(-4, 2); v["status"] = "REFUSED";
            Check(Refuses(v), "refused helper outcome accepted");
            v = Fixture(-4, 2); v["bidirectionalScene"] = false;
            Check(Refuses(v), "scene failure accepted");
            v = Fixture(-4, 2); v["bidirectionalPose"] = false;
            Check(Refuses(v), "broad pose failure accepted");
            v = Fixture(-4, 2); v["bidirectionalHoldouts"] = false;
            Check(Refuses(v), "independent holdout failure accepted");
            v = Fixture(-4, 2); v["sevenRegionCoverage"] = 6;
            Check(Refuses(v), "missing region accepted");
            v = Fixture(-4, 2); v["regionalAntiSymmetryMaxPx"] = 2.6;
            Check(Refuses(v), "antisymmetry failure accepted");
            v = Fixture(-4, 2);
            var forward = (Dictionary<string, object>)v["forward"];
            var regions = (Dictionary<string, object>)forward["sevenRegions"];
            ((Dictionary<string, object>)regions["LU2"])["n"] = 14;
            Check(Refuses(v), "sparse region accepted");
            v = Fixture(-4, 2);
            forward = (Dictionary<string, object>)v["forward"];
            regions = (Dictionary<string, object>)forward["sevenRegions"];
            regions.Remove("RL2");
            Check(Refuses(v), "missing holdout accepted");
            v = Fixture(-4, 2);
            var reverse = (Dictionary<string, object>)v["reverse"];
            regions = (Dictionary<string, object>)reverse["sevenRegions"];
            ((Dictionary<string, object>)regions["LL2"])["medianDxDy"] = new[] { 20.0, 20.0 };
            Check(Refuses(v), "direction mismatch accepted");
        }

        private static double[] Jacobian()
        {
            var j = new double[28];
            for (int i = 0; i < 7; i++) { j[i * 4] = -1.3; j[i * 4 + 3] = -.35; }
            return j;
        }

        private static CameraVisionController.Evidence Pose(double[] j, double x, double y)
        {
            var e = new CameraVisionController.Evidence();
            for (int i = 0; i < 7; i++)
            {
                int p = i * 4;
                e.Vector[i, 0] = j[p] * x + j[p + 1] * y;
                e.Vector[i, 1] = j[p + 2] * x + j[p + 3] * y;
                e.Maximum = Math.Max(e.Maximum,
                    Math.Sqrt(e.Vector[i, 0] * e.Vector[i, 0] + e.Vector[i, 1] * e.Vector[i, 1]));
            }
            return e;
        }

        private static bool SolverRefuses(double[] j, CameraVisionController.Evidence e)
        {
            try { CameraVisionController.Propose(j, e); return false; }
            catch (InvalidOperationException) { return true; }
        }

        private static void SolverBoundaries()
        {
            var j = Jacobian();
            var e = Pose(j, 3, 6);
            Check(CameraVisionController.Propose(j, e) == new Point(-3, 0), "did not choose bounded X correction");
            Check(CameraVisionController.Propose(j, Pose(j, .3, .5)).IsEmpty, "micro-motion invented a pulse");
            e = Pose(j, 3, 6); e.Vector[6, 0] += 5;
            Check(SolverRefuses(j, e), "bad holdout accepted");
            e = Pose(j, 20, 6);
            Check(SolverRefuses(j, e), "far pose extrapolated");
            j = Jacobian();
            for (int i = 0; i < 7; i++) j[i * 4 + 3] = 0;
            Check(SolverRefuses(j, Pose(Jacobian(), 3, 6)), "singular camera model accepted");
        }

        private static void ActualHelperBoundary()
        {
            string root = CameraFixtureOptions.RequireRoot();
            string dir = Path.Combine(root, "tests", "evidence", "camera-probe", "20260930-193136-target-dca740");
            string a = Path.Combine(dir, "frame-2.png"), b = Path.Combine(dir, "frame-3.png");
            string helper = Path.Combine(root, "tests", "manual", "camera-vision-helper", "lib", "CameraVisionHelper.exe");
            Check(File.Exists(a) && File.Exists(b) && File.Exists(helper), "offline helper fixture missing");
            CameraVisionController.HelperPathForTests = Path.GetFullPath(helper);
            string jpeg = Path.Combine(Path.GetTempPath(), "mt-camera-test-" + Guid.NewGuid().ToString("N") + ".jpg");
            try
            {
                using (var image = Image.FromFile(a)) image.Save(jpeg, ImageFormat.Jpeg);
                var png = CameraVisionController.MeasureFilesForTests(Path.GetFullPath(a), Path.GetFullPath(b));
                var jpg = CameraVisionController.MeasureFilesForTests(jpeg, Path.GetFullPath(b));
                Check(png.Maximum < 1.5 && jpg.Maximum < 1.5,
                    "same-scene PNG/JPEG lost seven-region measurement");
                for (int i = 0; i < 7; i++)
                {
                    double diffX = png.Vector[i, 0] - jpg.Vector[i, 0];
                    double diffY = png.Vector[i, 1] - jpg.Vector[i, 1];
                    Check(Math.Sqrt(diffX * diffX + diffY * diffY) <= 1.0,
                        "JPEG reference changed a region beyond one pixel");
                }
                Pixels saved;
                using (var image = new Bitmap(jpeg)) saved = Pixels.FromBitmap(image);
                string[] floorFrames = {
                    a,
                    Path.Combine(root, "tests", "evidence", "camera-probe", "20260930-193721-nudge-16eb9d", "after-settled.png"),
                    Path.Combine(root, "tests", "evidence", "camera-probe", "20260930-193742-nudge-8e6951", "after-settled.png"),
                    Path.Combine(root, "tests", "evidence", "camera-probe", "20260930-193800-target-b0e5ef", "frame-3.png"),
                    Path.Combine(root, "tests", "evidence", "camera-probe", "20260930-193926-target-9905d6", "frame-3.png")
                };
                foreach (string frame in floorFrames)
                {
                    Check(File.Exists(frame), "safe-floor fixture missing: " + frame);
                    using (var image = new Bitmap(frame))
                        Check(CameraVisionController.SafePatch(saved, Pixels.FromBitmap(image), new Point(980, 480)),
                            "saved JPEG safe patch not recognized in " + frame);
                }
                using (var covered = new Bitmap(b))
                {
                    using (var paint = Graphics.FromImage(covered))
                        paint.FillRectangle(Brushes.Black, new Rectangle(920, 420, 120, 120));
                    Check(!CameraVisionController.SafePatch(saved, Pixels.FromBitmap(covered), new Point(980, 480)),
                        "an obscured drag point passed only because the rest of the scene matched");
                }
                // A profile stores JPEG, but calibration sees raw PNG frames.
                // Both paths must agree also after the actual bounded X/Y
                // gestures, not only on two near-identical baseline photos.
                for (int stage = 1; stage <= 3; stage++)
                {
                    var raw = CameraVisionController.MeasureFilesForTests(Path.GetFullPath(a), floorFrames[stage]);
                    var compressed = CameraVisionController.MeasureFilesForTests(jpeg, floorFrames[stage]);
                    for (int i = 0; i < 7; i++)
                    {
                        double dx = raw.Vector[i, 0] - compressed.Vector[i, 0];
                        double dy = raw.Vector[i, 1] - compressed.Vector[i, 1];
                        Check(Math.Sqrt(dx * dx + dy * dy) <= 1.0,
                            "JPEG/Png camera measurements split after pulse in " + floorFrames[stage]);
                    }
                }
            }
            finally
            {
                CameraVisionController.HelperPathForTests = null;
                try { File.Delete(jpeg); } catch { }
            }
        }

    }
}
