using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace MacroTouch.Tests
{
    // Standalone, deterministic file-format proof. Compile with all src files
    // except Program.cs and /main:MacroTouch.Tests.CameraEnvelopeTests.
    public static class CameraEnvelopeTests
    {
        private static int _checks;

        public static int Main()
        {
            try
            {
                RunChecks();
                Console.WriteLine("PASS: camera envelope " + _checks + " checks");
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }

        public static void RunChecks()
        {
            RoundTripAndLegacyBoundary();
            InvalidProfilesFailClosed();
            ImportedAndClonedStayProtected();
        }

        private static void Check(bool yes, string message)
        {
            _checks++;
            if (!yes) throw new Exception(message);
        }

        private static Macro Good()
        {
            var m = new Macro {
                Name = "camera test", Target = "desktop", Kind = "steps",
                AppName = "Roblox", AppProcess = "robloxplayerbeta.exe",
                CoordinateMode = "client", WindowLeft = 0, WindowTop = 23,
                WindowWidth = 1366, WindowHeight = 705
            };
            m.Steps.Add(new Step { Kind = 0, X = 500, Y = 400, X2 = 500, Y2 = 400 });
            var matrix = new double[28];
            for (int i = 0; i < 7; i++) { matrix[i * 4] = -1.3; matrix[i * 4 + 3] = -.35; }
            m.Camera = new CameraProfile {
                ReferenceJpeg = MakeJpeg(), RefWidth = 1366, RefHeight = 705,
                SafeDragXppm = 717000, SafeDragYppm = 681000, Jacobian = matrix
            };
            return m;
        }

        private static string MakeJpeg()
        {
            using (var bitmap = new Bitmap(1366, 705))
            using (var g = Graphics.FromImage(bitmap))
            using (var ms = new MemoryStream())
            {
                g.Clear(Color.DarkGreen);
                g.DrawLine(Pens.White, 20, 20, 800, 600);
                bitmap.Save(ms, ImageFormat.Jpeg);
                return Convert.ToBase64String(ms.ToArray());
            }
        }

        private static void RoundTripAndLegacyBoundary()
        {
            var m = Good();
            string json = m.ToJson();
            var ser = new JavaScriptSerializer { MaxJsonLength = Macro.MaxMacroFileBytes };
            var root = (Dictionary<string, object>)ser.DeserializeObject(json);
            Check(root.Count == 2 && root.ContainsKey("MacroTouchCamera") && root.ContainsKey("Payload"), "camera is not an atomic envelope");
            Check(!root.ContainsKey("Steps") && !root.ContainsKey("steps") && !root.ContainsKey("Actions"), "legacy reader could execute actions");
            string path = Path.Combine(Path.GetTempPath(), "mt-camera-envelope-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                m.Save(path);
                var loaded = Macro.Load(path);
                Check(loaded != null && loaded.Camera != null && loaded.Steps.Count == 1, "new reader lost actions/profile");
                Check(loaded.Camera.Jacobian.Length == 28 && loaded.Camera.ReferenceJpeg == m.Camera.ReferenceJpeg, "profile changed during round-trip");
            }
            finally { try { File.Delete(path); } catch { } }
        }

        private static void InvalidProfilesFailClosed()
        {
            var m = Good();
            var ser = new JavaScriptSerializer { MaxJsonLength = Macro.MaxMacroFileBytes };
            string good = m.ToJson();
            Check(Macro.ParseImported(good) != null, "valid envelope refused");
            Check(Macro.ParseImported(good.Replace("\"MacroTouchCamera\":1", "\"MacroTouchCamera\":2")) == null, "unknown version accepted");
            Check(Macro.ParseImported(good.Replace("\"ReferenceJpeg\":", "\"ReferenceMissing\":")) == null, "missing reference accepted");
            Check(Macro.ParseImported(good.Replace(m.Camera.ReferenceJpeg, "%%%")) == null,
                "malformed base64 profile escaped the safe loader");
            var root = (Dictionary<string, object>)ser.DeserializeObject(good);
            root.Add("Steps", new object[] { new Dictionary<string, object> { { "Kind", 0 }, { "X", 9 }, { "Y", 9 } } });
            Check(Macro.ParseImported(ser.Serialize(root)) == null, "mixed envelope and root actions accepted");
            var bad = Good();
            bad.Camera.Jacobian[24] = double.NaN;
            bool refused = false;
            try { bad.ToJson(); } catch (InvalidDataException) { refused = true; }
            Check(refused, "nonfinite calibration saved");
            bad = Good();
            bad.Camera.SafeDragXppm = 999999;
            refused = false;
            try { bad.ToJson(); } catch (InvalidDataException) { refused = true; }
            Check(refused, "unsafe edge drag point saved");
            bad = Good();
            bad.Camera.SafeDragXppm = 730000; // 997px: within the client but outside the audited beta floor
            refused = false;
            try { bad.ToJson(); } catch (InvalidDataException) { refused = true; }
            Check(refused, "point outside the audited floor saved");
            foreach (var corner in new[] { new Point(960, 460), new Point(960, 500),
                                           new Point(995, 460), new Point(995, 500) })
            {
                var boundary = Good();
                boundary.Camera.SafeDragXppm = (int)Math.Round(corner.X * 1000000.0 / 1366);
                boundary.Camera.SafeDragYppm = (int)Math.Round(corner.Y * 1000000.0 / 705);
                Check(Macro.ParseImported(boundary.ToJson()) != null,
                    "a user-marked audited-floor edge did not survive ppm round-trip: " + corner);
            }
            bad = Good();
            bad.WindowWidth = 1300;
            refused = false;
            try { bad.ToJson(); } catch (InvalidDataException) { refused = true; }
            Check(refused, "mismatched window size saved");
            var plain = Good();
            plain.Camera = null;
            var plainRoot = (Dictionary<string, object>)ser.DeserializeObject(plain.ToJson());
            plainRoot["Camera"] = ser.DeserializeObject(ser.Serialize(m.Camera));
            Check(Macro.ParseImported(ser.Serialize(plainRoot)) == null, "unwrapped camera data accepted as ordinary clicks");
        }

        private static void ImportedAndClonedStayProtected()
        {
            var m = Good();
            m.AppExe = @"C:\Games\Roblox.exe";
            var clone = m.Clone();
            Check(clone.Camera != null && clone.Camera.ReferenceJpeg == m.Camera.ReferenceJpeg, "clone lost profile");
            clone.Camera.Jacobian[0] = -2;
            Check(m.Camera.Jacobian[0] != clone.Camera.Jacobian[0], "clone shares calibration array");
            var imported = Macro.ParseImported(m.ToJson());
            Check(imported != null && imported.Camera != null && imported.AppExe.Length == 0, "import did not preserve profile and remove sender path");
            imported.AppProcess = ""; // what an old Unbind implementation does
            bool refused = false;
            try { imported.ToJson(); } catch (InvalidDataException) { refused = true; }
            Check(refused, "unbind could silently save a camera macro without its window");
        }
    }
}
