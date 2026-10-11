using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace MacroTouch
{
    // Fixed-layout beta only. This component measures, makes at most one
    // bounded camera gesture at a time, and measures again. It never clicks a
    // macro step and never authorizes playback; the caller must ask the person
    // to confirm the result before starting one.
    public static class CameraVisionController
    {
        private static readonly string[] Regions = { "LU2", "LL1", "RU1", "RU2", "RL1", "LL2", "RL2" };
        private const int Width = 1366, Height = 705;
        private const int HelperTimeoutMs = 20000;
        private const double NearZeroPx = 2.5;
        private const double MaxMotionPx = 15.0;
        private const double MaxFitErrorPx = 2.5;
        private static int _busy;
        internal static string HelperPathForTests = null;

        public static string HelperPath
        {
            get { return HelperPathForTests ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "camera-vision", "CameraVisionHelper.exe"); }
        }

        public static string EncodeReferenceJpeg(Pixels picture)
        {
            if (picture == null || picture.Width != Width || picture.Height != Height)
                throw new ArgumentException("A foto precisa ter 1366x705 pixels.", "picture");
            using (var bmp = picture.ToBitmap())
            using (var ms = new MemoryStream())
            {
                bmp.Save(ms, ImageFormat.Jpeg);
                return Convert.ToBase64String(ms.ToArray());
            }
        }

        public static double[] Calibrate(Pixels reference, IntPtr hwnd, Point safePointClient,
                                         Func<bool> canceled, out string why)
        {
            why = null;
            if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
            { why = "Outro ajuste de camera esta em andamento."; return null; }
            try { return CalibrateCore(reference, hwnd, safePointClient, canceled); }
            catch (Exception ex) { why = ex.Message; return null; }
            finally { Interlocked.Exchange(ref _busy, 0); }
        }

        public static bool Align(CameraProfile profile, IntPtr hwnd, Func<bool> canceled, out string why)
        {
            why = null;
            if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
            { why = "Outro ajuste de camera esta em andamento."; return false; }
            try
            {
                AlignCore(profile, hwnd, canceled);
                return true;
            }
            catch (Exception ex) { why = ex.Message; return false; }
            finally { Interlocked.Exchange(ref _busy, 0); }
        }

        public static bool CheckPose(CameraProfile profile, IntPtr hwnd, out string why)
        {
            return CheckPose(profile, hwnd, null, out why);
        }

        public static bool CheckPose(CameraProfile profile, IntPtr hwnd, Func<bool> canceled, out string why)
        {
            why = null;
            if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
            { why = "Outro ajuste de camera esta em andamento."; return false; }
            try
            {
                CheckPoseCore(profile, hwnd, canceled);
                return true;
            }
            catch (Exception ex) { why = ex.Message; return false; }
            finally { Interlocked.Exchange(ref _busy, 0); }
        }

        internal sealed class Evidence
        {
            public readonly double[,] Vector = new double[7, 2];
            public double Maximum;
        }

        private sealed class GameContext
        {
            public IntPtr Hwnd;
            public uint Pid;
            public Rectangle Client;
        }

        private static GameContext Context(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || Native.GetForegroundWindow() != hwnd ||
                !Native.IsWindow(hwnd) || !Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd) ||
                Snapshot.IsHung(hwnd))
                throw new InvalidOperationException("O jogo precisa estar visivel, em foco e respondendo.");
            WindowGeometrySnapshot geometry;
            if (!WindowGeometry.TryCapture(hwnd, out geometry) || !geometry.IsValid ||
                geometry.ClientBounds.Width != Width || geometry.ClientBounds.Height != Height)
                throw new InvalidOperationException("A area interna do jogo deve estar em 1366x705 para este beta.");
            uint pid = Native.ProcessIdOfWindow(hwnd);
            if (pid == 0 || pid == (uint)Process.GetCurrentProcess().Id)
                throw new InvalidOperationException("Nao confirmei o processo da janela do jogo.");
            return new GameContext { Hwnd = hwnd, Pid = pid, Client = geometry.ClientBounds };
        }

        private static void StillSame(GameContext context, Func<bool> canceled)
        {
            if (canceled != null && canceled()) throw new OperationCanceledException("Ajuste de camera cancelado.");
            GameContext now = Context(context.Hwnd);
            if (now.Pid != context.Pid || now.Client != context.Client)
                throw new InvalidOperationException("Janela, processo ou tamanho mudou; ajuste interrompido.");
        }

        private static Pixels Grab(GameContext context, Func<bool> canceled)
        {
            StillSame(context, canceled);
            Pixels picture;
            Point origin;
            // Runs on a worker thread. CleanGrab enumerates WinForms windows
            // and must stay on their UI thread; the game is required to be in
            // front here, and the seven-region matcher refuses occlusion.
            if (!new DesktopGameView(delegate { return context.Hwnd; }).Grab(out picture, out origin) ||
                picture == null || picture.Width != Width || picture.Height != Height || origin != context.Client.Location)
                throw new InvalidOperationException("Nao consegui fotografar somente a area interna do jogo.");
            StillSame(context, canceled);
            return picture;
        }

        private static void PauseChecked(GameContext context, Func<bool> canceled, int millis)
        {
            for (int left = millis; left > 0;)
            {
                int delay = Math.Min(50, left);
                Thread.Sleep(delay);
                left -= delay;
                StillSame(context, canceled);
            }
        }

        private static double[] CalibrateCore(Pixels reference, IntPtr hwnd, Point safePoint,
                                               Func<bool> canceled)
        {
            if (reference == null || reference.Width != Width || reference.Height != Height)
                throw new InvalidDataException("Referencia de camera de outro tamanho.");
            GameContext context = Context(hwnd);
            CheckSafePoint(safePoint);
            Pixels baseline = Grab(context, canceled);
            RequireNearZero(Measure(reference, baseline, canceled), 1.5,
                "A camera mudou depois da foto ensinada; volte ao angulo inicial.");
            double[,] xPlus = SignedPulse(context, reference, safePoint, baseline, 3, 0, canceled);
            Pixels afterXPlus = GrabSettled(context, canceled);
            double[,] xMinus = SignedPulse(context, reference, safePoint, afterXPlus, -3, 0, canceled);
            Pixels afterXMinus = GrabSettled(context, canceled);
            RequireReverse(xPlus, xMinus, "horizontal");
            RequireNearZero(Measure(reference, afterXMinus, canceled), 1.5,
                "O giro horizontal nao voltou ao alvo; parei a calibracao.");
            double[,] yPlus = SignedPulse(context, reference, safePoint, afterXMinus, 0, 6, canceled);
            Pixels afterYPlus = GrabSettled(context, canceled);
            double[,] yMinus = SignedPulse(context, reference, safePoint, afterYPlus, 0, -6, canceled);
            Pixels afterYMinus = GrabSettled(context, canceled);
            RequireReverse(yPlus, yMinus, "vertical");
            RequireNearZero(Measure(reference, afterYMinus, canceled), 1.5,
                "O giro vertical nao voltou ao alvo; parei a calibracao.");
            double[] j = new double[CameraProfile.JacobianLength];
            for (int i = 0; i < 7; i++)
            {
                j[i * 4] = (xPlus[i, 0] - xMinus[i, 0]) / 6.0;
                j[i * 4 + 2] = (xPlus[i, 1] - xMinus[i, 1]) / 6.0;
                j[i * 4 + 1] = (yPlus[i, 0] - yMinus[i, 0]) / 12.0;
                j[i * 4 + 3] = (yPlus[i, 1] - yMinus[i, 1]) / 12.0;
            }
            RequireWellConditioned(j);
            return j;
        }

        private static double[,] SignedPulse(GameContext context, Pixels reference, Point safePoint,
                                              Pixels before, int dx, int dy, Func<bool> canceled)
        {
            StillSame(context, canceled);
            Pixels fresh = Grab(context, canceled);
            RequireNearZero(Measure(before, fresh, canceled), 1.5,
                "O jogo mudou entre dois gestos de calibracao.");
            Pulse(context, reference, fresh, safePoint, dx, dy, canceled);
            Pixels after = GrabSettled(context, canceled);
            return Measure(fresh, after, canceled).Vector;
        }

        private static Pixels GrabSettled(GameContext context, Func<bool> canceled)
        {
            PauseChecked(context, canceled, 200);
            Pixels first = Grab(context, canceled);
            PauseChecked(context, canceled, 200);
            Pixels second = Grab(context, canceled);
            RequireNearZero(Measure(first, second, canceled), 1.5,
                "A camera ainda nao estabilizou depois do giro.");
            return second;
        }

        private static void RequireReverse(double[,] positive, double[,] negative, string axis)
        {
            for (int i = 0; i < 7; i++)
                if (Length(positive[i, 0] + negative[i, 0], positive[i, 1] + negative[i, 1]) > 1.0)
                    throw new InvalidOperationException("A calibracao " + axis + " nao voltou ao mesmo enquadramento.");
        }

        private static void RequireWellConditioned(double[] j)
        {
            double aa = 0, bb = 0, ab = 0;
            for (int i = 0; i < 5; i++)
            {
                int p = i * 4;
                aa += j[p] * j[p] + j[p + 2] * j[p + 2];
                bb += j[p + 1] * j[p + 1] + j[p + 3] * j[p + 3];
                ab += j[p] * j[p + 1] + j[p + 2] * j[p + 3];
            }
            double disc = Math.Sqrt(Math.Max(0, (aa - bb) * (aa - bb) + 4 * ab * ab));
            double large = Math.Sqrt(Math.Max(0, (aa + bb + disc) / 2));
            double small = Math.Sqrt(Math.Max(0, (aa + bb - disc) / 2));
            if (small < .35 || large / small > 15)
                throw new InvalidOperationException("As respostas horizontal e vertical da camera sao ambiguas.");
            // The profile's own stricter per-region finite/conditioning checks
            // run at save time; here the fitted five controls must be usable.
            foreach (double v in j)
                if (double.IsNaN(v) || double.IsInfinity(v))
                    throw new InvalidOperationException("Calibracao de camera nao numerica.");
        }

        private static void CheckSafePoint(Point point)
        {
            if (point.X < 64 || point.Y < 64 || point.X >= Width - 64 || point.Y >= Height - 64)
                throw new InvalidOperationException("O ponto ensinado esta perto demais da borda do jogo.");
            if (!CameraProfile.SafeFloorClient.Contains(point))
                throw new InvalidOperationException("O ponto ensinado nao esta no piso conferido para este beta.");
        }

        private static void Pulse(GameContext context, Pixels reference, Pixels current, Point safePoint,
                                  int dx, int dy, Func<bool> canceled)
        {
            StillSame(context, canceled);
            // Scene evidence is not enough: the person's taught floor point
            // itself must still be recognizable in the most recent frame.
            Pixels justBefore = Grab(context, canceled);
            if (!SafePatch(reference, justBefore, safePoint) ||
                !SameSafePatch(current, justBefore, safePoint))
                throw new InvalidOperationException("Nao reconheci o chao no ponto ensinado para girar a camera.");
            var freshAt = Stopwatch.StartNew();
            var request = new CameraPulseRequest {
                Window = context.Hwnd, ProcessId = context.Pid,
                ExpectedClientBounds = context.Client, DragPointClient = safePoint,
                Dx = dx, Dy = dy,
                CancelRequested = canceled,
                SafeDragPoint = delegate { return freshAt.ElapsedMilliseconds <= 500 &&
                    (canceled == null || !canceled()); }
            };
            CameraPulseRuntime.Execute(request);
        }

        internal static bool SafePatch(Pixels reference, Pixels current, Point point)
        {
            if (reference == null || current == null || reference.Width != Width ||
                current.Width != Width || reference.Height != Height || current.Height != Height) return false;
            const int half = 16, reach = 20;
            var original = new Rectangle(point.X - half, point.Y - half, half * 2, half * 2);
            Pixels patch = reference.Crop(original);
            if (patch == null || !ImageFind.HasDetail(patch)) return false;
            var search = new Rectangle(original.Left - reach, original.Top - reach,
                original.Width + 2 * reach, original.Height + 2 * reach);
            var hit = ImageFind.Best(current, search, patch, 90);
            return hit.Found && Math.Abs(hit.At.X - original.X) <= reach &&
                Math.Abs(hit.At.Y - original.Y) <= reach;
        }

        private static bool SameSafePatch(Pixels measured, Pixels latest, Point point)
        {
            const int half = 16;
            var area = new Rectangle(point.X - half, point.Y - half, half * 2, half * 2);
            Pixels patch = measured.Crop(area);
            return patch != null && ImageFind.HasDetail(patch) &&
                ImageFind.ScoreAt(latest, area.Location, patch) >= 90;
        }

        private static void RequireNearZero(Evidence evidence, double limit, string why)
        {
            if (evidence.Maximum > limit) throw new InvalidOperationException(why);
        }

        private static double Length(double x, double y) { return Math.Sqrt(x * x + y * y); }

        private static void AlignCore(CameraProfile profile, IntPtr hwnd, Func<bool> canceled)
        {
            ValidateProfile(profile);
            GameContext context = Context(hwnd);
            Point safePoint = DragPoint(profile);
            Pixels reference = DecodeReference(profile);
            for (int attempt = 0; attempt <= 4; attempt++)
            {
                Pixels current = GrabSettled(context, canceled);
                Evidence evidence = Measure(reference, current, canceled);
                if (evidence.Maximum <= NearZeroPx)
                {
                    CheckPoseCore(profile, hwnd, canceled);
                    return;
                }
                if (attempt == 4)
                    throw new InvalidOperationException("Quatro giros pequenos nao bastaram; nao iniciei o macro.");
                Point pulse = Propose(profile.Jacobian, evidence);
                if (pulse.IsEmpty)
                    throw new InvalidOperationException("Nao encontrei um giro pequeno que melhore a vista com seguranca.");
                Pulse(context, reference, current, safePoint, pulse.X, pulse.Y, canceled);
            }
        }

        private static void CheckPoseCore(CameraProfile profile, IntPtr hwnd, Func<bool> canceled)
        {
            ValidateProfile(profile);
            GameContext context = Context(hwnd);
            Pixels reference = DecodeReference(profile);
            Pixels one = Grab(context, canceled);
            RequireNearZero(Measure(reference, one, canceled), NearZeroPx,
                "Primeira foto final nao corresponde ao angulo ensinado.");
            PauseChecked(context, canceled, 250);
            Pixels two = Grab(context, canceled);
            RequireNearZero(Measure(reference, two, canceled), NearZeroPx,
                "Segunda foto final nao corresponde ao angulo ensinado.");
            RequireNearZero(Measure(one, two, canceled), 1.5,
                "O cenario moveu entre as duas fotos finais.");
        }

        private static void ValidateProfile(CameraProfile profile)
        {
            var shape = new Macro { Target = "desktop", Kind = "steps", AppProcess = "pinned.exe",
                CoordinateMode = "client", WindowWidth = Width, WindowHeight = Height };
            string why = profile == null ? "sem perfil" : profile.InvalidReason(shape);
            if (why != null) throw new InvalidDataException("Perfil de camera recusado: " + why);
        }

        private static Point DragPoint(CameraProfile profile)
        {
            var p = new Point((int)Math.Round((double)Width * profile.SafeDragXppm / CameraProfile.PpmScale),
                              (int)Math.Round((double)Height * profile.SafeDragYppm / CameraProfile.PpmScale));
            CheckSafePoint(p);
            return p;
        }

        private static Pixels DecodeReference(CameraProfile profile)
        {
            byte[] bytes = Convert.FromBase64String(profile.ReferenceJpeg);
            using (var stream = new MemoryStream(bytes, false))
            using (var raw = Image.FromStream(stream, true, true))
            using (var bmp = new Bitmap(Width, Height, PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(bmp))
                    g.DrawImage(raw, new Rectangle(0, 0, Width, Height));
                return Pixels.FromBitmap(bmp);
            }
        }

        // Least-squares on the five controls only; the last two regions are
        // independent holdouts. Exactly one axis, exactly one calibrated pulse.
        internal static Point Propose(double[] jacobian, Evidence evidence)
        {
            if (jacobian == null || jacobian.Length != 28 || evidence == null ||
                evidence.Maximum > MaxMotionPx)
                throw new InvalidOperationException("A vista esta fora da vizinhanca calibrada.");
            double aa = 0, ab = 0, bb = 0, ay = 0, by = 0;
            for (int i = 0; i < 5; i++)
            {
                int p = i * 4;
                double xx = jacobian[p], xy = jacobian[p + 1];
                double yx = jacobian[p + 2], yy = jacobian[p + 3];
                double vx = evidence.Vector[i, 0], vy = evidence.Vector[i, 1];
                aa += xx * xx + yx * yx;
                ab += xx * xy + yx * yy;
                bb += xy * xy + yy * yy;
                ay += xx * vx + yx * vy;
                by += xy * vx + yy * vy;
            }
            double determinant = aa * bb - ab * ab;
            if (determinant <= .01) throw new InvalidOperationException("A calibracao nao distingue os dois eixos.");
            double x = (bb * ay - ab * by) / determinant;
            double y = (aa * by - ab * ay) / determinant;
            if (double.IsNaN(x) || double.IsNaN(y) || Math.Abs(x) > 5 || Math.Abs(y) > 10)
                throw new InvalidOperationException("O desvio excede a calibracao local.");
            double beforeSq = 0, worst = 0;
            for (int i = 0; i < 7; i++)
            {
                int p = i * 4;
                double rx = jacobian[p] * x + jacobian[p + 1] * y - evidence.Vector[i, 0];
                double ry = jacobian[p + 2] * x + jacobian[p + 3] * y - evidence.Vector[i, 1];
                if (Length(rx, ry) > MaxFitErrorPx)
                    throw new InvalidOperationException(i < 5
                        ? "Cinco regioes de controle discordam da camera calibrada."
                        : "As duas regioes independentes discordam da camera calibrada.");
                double mag = Length(evidence.Vector[i, 0], evidence.Vector[i, 1]);
                beforeSq += mag * mag;
                worst = Math.Max(worst, mag);
            }
            int[] axes = Math.Abs(x / 3) >= Math.Abs(y / 6) ? new[] { 0, 1 } : new[] { 1, 0 };
            foreach (int axis in axes)
            {
                double amount = axis == 0 ? x : y;
                int step = axis == 0 ? 3 : 6;
                if (Math.Abs(amount / step) < .60) continue;
                int dx = axis == 0 ? (amount > 0 ? -step : step) : 0;
                int dy = axis == 1 ? (amount > 0 ? -step : step) : 0;
                double afterSq = 0, afterWorst = 0;
                for (int i = 0; i < 7; i++)
                {
                    int p = i * 4;
                    double px = jacobian[p] * (x + dx) + jacobian[p + 1] * (y + dy);
                    double py = jacobian[p + 2] * (x + dx) + jacobian[p + 3] * (y + dy);
                    double mag = Length(px, py);
                    afterSq += mag * mag;
                    afterWorst = Math.Max(afterWorst, mag);
                }
                if (Math.Sqrt(afterSq) <= Math.Sqrt(beforeSq) * .80 && afterWorst < worst - .4)
                    return new Point(dx, dy);
            }
            return Point.Empty;
        }

        private static Evidence Measure(Pixels reference, Pixels current, Func<bool> canceled)
        {
            if (reference == null || current == null || reference.Width != Width ||
                reference.Height != Height || current.Width != Width || current.Height != Height)
                throw new InvalidDataException("Fotos de camera com tamanho diferente da calibracao beta.");
            using (var a = new TemporaryPicture(reference))
            using (var b = new TemporaryPicture(current))
                return ParseEvidence(RunHelper(a.Path, b.Path, canceled));
        }

        internal static Evidence MeasureFilesForTests(string reference, string current)
        {
            return ParseEvidence(RunHelper(reference, current, null));
        }

        private sealed class TemporaryPicture : IDisposable
        {
            public readonly string Path;
            public TemporaryPicture(Pixels picture)
            {
                Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(),
                    "MacroTouchCamera-" + Guid.NewGuid().ToString("N") + ".png");
                try
                {
                    using (var file = new FileStream(Path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
                    using (var bitmap = picture.ToBitmap()) bitmap.Save(file, ImageFormat.Png);
                }
                catch { TryDelete(); throw; }
            }
            public void Dispose() { TryDelete(); }
            private void TryDelete()
            {
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    try { File.Delete(Path); return; }
                    catch (IOException) { Thread.Sleep(30); }
                    catch (UnauthorizedAccessException) { return; }
                }
            }
        }

        private static string RunHelper(string reference, string current, Func<bool> canceled)
        {
            if (canceled != null && canceled())
                throw new OperationCanceledException("Ajuste de camera cancelado.");
            string exe = HelperPath;
            if (!File.Exists(exe))
                throw new FileNotFoundException("O verificador de camera nao veio no pacote do aplicativo.", exe);
            var info = new ProcessStartInfo(exe, "measure " + Quote(reference) + " " + Quote(current)) {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                WorkingDirectory = System.IO.Path.GetDirectoryName(exe)
            };
            using (var process = new Process { StartInfo = info })
            {
                if (!process.Start()) throw new InvalidOperationException("Nao consegui iniciar o verificador de camera.");
                Task<string> output = process.StandardOutput.ReadToEndAsync();
                Task<string> error = process.StandardError.ReadToEndAsync();
                var clock = Stopwatch.StartNew();
                while (!process.WaitForExit(100))
                {
                    if (clock.ElapsedMilliseconds > HelperTimeoutMs || (canceled != null && canceled()))
                    {
                        try { process.Kill(); } catch { }
                        // Release the helper's image handles before the using
                        // scope deletes the two temporary game screenshots.
                        try { process.WaitForExit(1000); } catch { }
                        throw new OperationCanceledException("Verificacao de camera cancelada ou fora do prazo.");
                    }
                }
                if (!Task.WaitAll(new Task[] { output, error }, 1000))
                    throw new InvalidOperationException("O verificador nao encerrou sua resposta.");
                string line = output.Result.Trim();
                if (line.Length == 0 || line.Length > 512 * 1024 || line.IndexOf('\n') >= 0 || process.ExitCode != 0)
                    throw new InvalidOperationException("O verificador de camera recusou a imagem ou respondeu incorretamente.");
                return line;
            }
        }

        private static string Quote(string value) { return "\"" + value.Replace("\"", "\\\"") + "\""; }

        internal static Evidence ParseEvidence(string json)
        {
            var ser = new JavaScriptSerializer { MaxJsonLength = 512 * 1024, RecursionLimit = 20 };
            var root = Dict(ser.DeserializeObject(json), "resposta");
            double anti = Number(root, "regionalAntiSymmetryMaxPx");
            if (Text(root, "visionProfileVersion") != CameraProfile.FixedVisionVersion ||
                Text(root, "status") != "MEASURED" ||
                !Boolean(root, "bidirectionalScene") || !Boolean(root, "bidirectionalPose") ||
                !Boolean(root, "bidirectionalHoldouts") ||
                Count(root, "sevenRegionCoverage") != 7 || anti < 0 || anti > 2.5)
                throw new InvalidDataException("A cena, as sete regioes ou reservas independentes nao foram confirmadas.");
            var forward = Dict(Get(root, "forward"), "forward");
            var reverse = Dict(Get(root, "reverse"), "reverse");
            if (!Boolean(forward, "sceneRecognized") || !Boolean(reverse, "sceneRecognized") ||
                !Boolean(forward, "holdoutPass") || !Boolean(reverse, "holdoutPass"))
                throw new InvalidDataException("Confirmacao bidirecional incompleta.");
            var f = Dict(Get(forward, "sevenRegions"), "regioes");
            var r = Dict(Get(reverse, "sevenRegions"), "regioes inversas");
            var result = new Evidence();
            for (int i = 0; i < 7; i++)
            {
                double[] a = Region(f, Regions[i]);
                double[] b = Region(r, Regions[i]);
                if (Length(a[0] + b[0], a[1] + b[1]) > 2.5)
                    throw new InvalidDataException("Regiao " + Regions[i] + " discordou no caminho inverso.");
                result.Vector[i, 0] = a[0]; result.Vector[i, 1] = a[1];
                result.Maximum = Math.Max(result.Maximum, Length(a[0], a[1]));
            }
            return result;
        }

        private static double[] Region(Dictionary<string, object> regions, string name)
        {
            var item = Dict(Get(regions, name), name);
            if (Count(item, "n") < 15) throw new InvalidDataException("Poucos marcos na regiao " + name + ".");
            var values = Get(item, "medianDxDy") as object[];
            if (values == null || values.Length != 2)
                throw new InvalidDataException("Deslocamento ausente na regiao " + name + ".");
            return new[] { Finite(values[0], name), Finite(values[1], name) };
        }

        private static object Get(Dictionary<string, object> map, string key)
        {
            object value;
            if (!map.TryGetValue(key, out value) || value == null)
                throw new InvalidDataException("O verificador omitiu " + key + ".");
            return value;
        }

        private static Dictionary<string, object> Dict(object value, string name)
        {
            var result = value as Dictionary<string, object>;
            if (result == null) throw new InvalidDataException("Objeto " + name + " invalido.");
            return result;
        }

        private static string Text(Dictionary<string, object> map, string key)
        {
            var value = Get(map, key) as string;
            if (value == null) throw new InvalidDataException("Campo " + key + " invalido.");
            return value;
        }

        private static bool Boolean(Dictionary<string, object> map, string key)
        {
            object value = Get(map, key);
            if (!(value is bool)) throw new InvalidDataException("Campo " + key + " invalido.");
            return (bool)value;
        }

        private static double Number(Dictionary<string, object> map, string key)
        {
            return Finite(Get(map, key), key);
        }

        private static int Count(Dictionary<string, object> map, string key)
        {
            object value = Get(map, key);
            if (!(value is int) || (int)value < 0 || (int)value > 100000)
                throw new InvalidDataException("Contagem " + key + " invalida.");
            return (int)value;
        }

        private static double Finite(object value, string key)
        {
            if (!(value is int) && !(value is long) && !(value is double) && !(value is decimal))
                throw new InvalidDataException("Numero " + key + " invalido.");
            double result = Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture);
            if (double.IsNaN(result) || double.IsInfinity(result) || Math.Abs(result) > 100000)
                throw new InvalidDataException("Numero " + key + " fora do limite.");
            return result;
        }
    }
}
