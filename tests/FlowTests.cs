using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Threading;

namespace MacroTouch.Tests
{
    // 3.2: finding a button in the game's picture, steps that look for their
    // button, and flows (a main macro plus reactions to what shows up).
    internal static partial class RegressionTests
    {
        // ---------------- pictures made up for the tests ----------------

        // A busy, smooth picture: random blocks blurred a little, so a patch
        // of it looks like a game and never like a flat colour.
        private static Pixels Backdrop(int w, int h, int seed)
        {
            var rnd = new Random(seed);
            var coarse = new Pixels(Math.Max(1, w / 8), Math.Max(1, h / 8));
            rnd.NextBytes(coarse.Bgr);
            return coarse.Resize(w, h);
        }

        // A distinctive thing to look for: sharp blocks and a border.
        private static Pixels Sticker(int w, int h, int seed)
        {
            var rnd = new Random(seed * 7919 + 13);
            var p = new Pixels(w, h);
            int bw = Math.Max(4, w / 6), bh = Math.Max(4, h / 4);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int o = (y * w + x) * 3;
                    bool border = x < 2 || y < 2 || x >= w - 2 || y >= h - 2;
                    int cell = (x / bw) * 31 + (y / bh) * 17 + seed;
                    var c = border ? new[] { 250, 250, 250 } : new[] { (cell * 53) % 256, (cell * 97 + 40) % 256, (cell * 29 + 90) % 256 };
                    p.Bgr[o] = (byte)c[0]; p.Bgr[o + 1] = (byte)c[1]; p.Bgr[o + 2] = (byte)c[2];
                }
            return p;
        }

        private static Pixels CopyOf(Pixels src)
        {
            var p = new Pixels(src.Width, src.Height);
            Buffer.BlockCopy(src.Bgr, 0, p.Bgr, 0, src.Bgr.Length);
            return p;
        }

        private static void Paste(Pixels dst, Pixels src, Point at)
        {
            for (int y = 0; y < src.Height; y++)
            {
                int dy = at.Y + y;
                if (dy < 0 || dy >= dst.Height) continue;
                for (int x = 0; x < src.Width; x++)
                {
                    int dx = at.X + x;
                    if (dx < 0 || dx >= dst.Width) continue;
                    int so = (y * src.Width + x) * 3, d = (dy * dst.Width + dx) * 3;
                    dst.Bgr[d] = src.Bgr[so]; dst.Bgr[d + 1] = src.Bgr[so + 1]; dst.Bgr[d + 2] = src.Bgr[so + 2];
                }
            }
        }

        // The game as the tests draw it: a backdrop with stickers shown and
        // hidden at the test's will, grabbed like a real screen.
        private sealed class ScriptedView : IGameView
        {
            private readonly Pixels _base;
            private readonly object _gate = new object();
            private readonly Dictionary<string, KeyValuePair<Pixels, Point>> _shown = new Dictionary<string, KeyValuePair<Pixels, Point>>();
            private int _grabs;
            public volatile bool Refuse;
            // Runs on the grabbing thread as each grab starts.
            public volatile Action BeforeGrab;
            public int Grabs { get { return Interlocked.CompareExchange(ref _grabs, 0, 0); } }

            public ScriptedView(Pixels backdrop) { _base = backdrop; }

            public void Show(string key, Pixels sticker, Point at) { lock (_gate) _shown[key] = new KeyValuePair<Pixels, Point>(sticker, at); }
            public void Hide(string key) { lock (_gate) _shown.Remove(key); }

            public bool Grab(out Pixels picture, out Point origin)
            {
                origin = Point.Empty;
                Interlocked.Increment(ref _grabs);
                var before = BeforeGrab;
                if (before != null) before();
                if (Refuse) { picture = null; return false; }
                lock (_gate)
                {
                    var p = CopyOf(_base);
                    foreach (var kv in _shown.Values) Paste(p, kv.Key, kv.Value);
                    picture = p;
                }
                return true;
            }
        }

        // Every tap, in order, with its point.
        private sealed class RecordingInput : IMacroInput
        {
            private readonly List<Point> _taps = new List<Point>();
            public List<Point> Taps { get { lock (_taps) return new List<Point>(_taps); } }
            public int Count { get { lock (_taps) return _taps.Count; } }
            public int LastActionMs { get { return 0; } }
            public bool SupportsPath { get { return false; } }
            public bool Tap(int x, int y, Func<bool> cancelled)
            {
                if (cancelled != null && cancelled()) return false;
                lock (_taps) _taps.Add(new Point(x, y));
                return true;
            }
            public bool Swipe(int x1, int y1, int x2, int y2, int durationMs, Func<bool> cancelled) { return Tap(x1, y1, cancelled); }
            public bool Hold(int x, int y, int durationMs, Func<bool> cancelled) { return Tap(x, y, cancelled); }
            public bool Move(int x, int y) { return true; }
            public bool Press() { return true; }
            public bool Release() { return true; }
            public bool ClickHere(bool rightButton, Func<bool> cancelled) { return Tap(0, 0, cancelled); }
            public void Cancel() { }
        }

        private sealed class ScriptedRehearsal : IFlowRehearsal
        {
            public Func<FlowRunReaction, FlowAnswer> Answer = delegate { return FlowAnswer.Go; };
            private readonly List<string> _asked = new List<string>();
            public List<string> Asked { get { lock (_asked) return new List<string>(_asked); } }
            public FlowAnswer FirstTime(FlowRunReaction r, FlowSeen seen, FlowLook look, WaitHandle stopped)
            {
                lock (_asked) _asked.Add(r.Name);
                return Answer(r);
            }
        }

        private static List<Step> Taps(params int[] xs)
        {
            var list = new List<Step>();
            foreach (var x in xs) list.Add(new Step { X = x, Y = x, X2 = x, Y2 = x, DelayAfterMs = 60 });
            return list;
        }

        private static FlowRunReaction ReactionOn(int index, string name, Pixels sticker, Point at, Size refSize,
                                                  List<Step> response, IMacroInput input, string then)
        {
            return new FlowRunReaction
            {
                Index = index,
                Name = name,
                Images = new List<FlowRunImage> { new FlowRunImage { Needle = sticker, Cut = new Rectangle(at, sticker.Size), Ref = refSize } },
                NearOnly = true,
                MinScore = 85,
                Response = response,
                ResponseInput = input,
                Then = then
            };
        }

        private static int IndexOfX(List<Point> taps, int x, int from)
        {
            for (int i = Math.Max(0, from); i < taps.Count; i++) if (taps[i].X == x) return i;
            return -1;
        }

        // ---------------- the finder ----------------

        private static void TestImageFinder()
        {
            var hay = Backdrop(1280, 720, 7);
            var button = Sticker(140, 44, 3);
            var at = new Point(913, 377);
            Paste(hay, button, at);
            var r = ImageFind.Best(hay, new Rectangle(0, 0, 1280, 720), button, 85);
            Assert(r.Found && r.At == at && r.Score >= 99, "o botão exato não foi achado na janela inteira: " + r.At + " nota " + r.Score);

            // Somewhere else, a bit darker: found where it is now.
            var hay2 = Backdrop(1280, 720, 11);
            var darker = CopyOf(button);
            for (int i = 0; i < darker.Bgr.Length; i++) darker.Bgr[i] = (byte)(darker.Bgr[i] * 85 / 100);
            var at2 = new Point(221, 530);
            Paste(hay2, darker, at2);
            var r2 = ImageFind.Best(hay2, new Rectangle(0, 0, 1280, 720), button, 85);
            Assert(r2.Found && Math.Abs(r2.At.X - at2.X) <= 1 && Math.Abs(r2.At.Y - at2.Y) <= 1, "o botão mais escuro não foi achado: " + r2.At + " nota " + r2.Score);

            // The same blocks in other colours (channels swapped) do not pass.
            var other = CopyOf(button);
            for (int i = 0; i < other.Bgr.Length; i += 3) { byte b = other.Bgr[i]; other.Bgr[i] = other.Bgr[i + 2]; other.Bgr[i + 2] = b; }
            var hay3 = Backdrop(1280, 720, 11);
            Paste(hay3, other, at2);
            var r3 = ImageFind.Best(hay3, new Rectangle(0, 0, 1280, 720), button, 85);
            Assert(!r3.Found, "o mesmo desenho em outras cores passou como o botão (nota " + r3.Score + ")");

            // A window at 80%: the cut resized with it is found.
            var hay4 = Backdrop(1024, 576, 3);
            var small = button.Resize(112, 35);
            Paste(hay4, small, new Point(700, 300));
            var r4 = ImageFind.Best(hay4, new Rectangle(0, 0, 1024, 576), small, 80);
            Assert(r4.Found && Math.Abs(r4.At.X - 700) <= 2 && Math.Abs(r4.At.Y - 300) <= 2, "janela menor: não achou o botão redimensionado (" + r4.At + ", " + r4.Score + ")");

            // Not there at all; a flat cut is refused; the area limits the search.
            var r5 = ImageFind.Best(Backdrop(1280, 720, 99), new Rectangle(0, 0, 1280, 720), button, 85);
            Assert(!r5.Found, "achou um botão numa tela sem ele (nota " + r5.Score + ")");
            var flat = new Pixels(60, 30);
            for (int i = 0; i < flat.Bgr.Length; i += 3) { flat.Bgr[i] = 200; flat.Bgr[i + 1] = 100; flat.Bgr[i + 2] = 50; }
            Assert(!ImageFind.HasDetail(flat) && !ImageFind.Best(hay, new Rectangle(0, 0, 1280, 720), flat, 50).Found, "um recorte liso foi aceito");
            Assert(ImageFind.Best(hay2, new Rectangle(150, 480, 300, 140), button, 85).Found, "a área certa, limitada, não achou");
            Assert(!ImageFind.Best(hay2, new Rectangle(600, 0, 400, 200), button, 85).Found, "uma área sem o botão achou");

            // Warm, a whole-window search stays well under a quarter second.
            var clock = Stopwatch.StartNew();
            ImageFind.Best(hay, new Rectangle(0, 0, 1280, 720), button, 85);
            clock.Stop();
            Assert(clock.ElapsedMilliseconds < 400, "a busca na janela inteira levou " + clock.ElapsedMilliseconds + " ms");

            // "Near" looks only around where it was cut.
            var look = ImageFind.Look(hay2, button, new Rectangle(at2, button.Size), new Size(1280, 720), true, 85, null);
            Assert(look.Found && look.Area.Contains(new Rectangle(at2, button.Size)), "perto de onde foi recortado: não achou");
            var far = ImageFind.Look(hay, button, new Rectangle(new Point(100, 100), button.Size), new Size(1280, 720), true, 85, null);
            Assert(!far.Found, "perto de outro lugar: achou o botão longe dali");
            var reshaped = ImageFind.Look(hay, button, new Rectangle(at, button.Size), new Size(1280, 1024), true, 85, null);
            Assert(reshaped.Unusable && !reshaped.Found, "a tela mudou de forma: devia recusar a comparação");

            // PNG in base64 goes and comes back the same; junk is not a picture.
            var b64 = button.ToPngBase64();
            var back = Pixels.FromPngBase64(b64, ImageFind.MaxSide);
            Assert(back != null && back.Width == button.Width && ImageFind.ScoreAt(back, Point.Empty, button) == 100, "o PNG em base64 não voltou igual");
            Assert(Pixels.FromPngBase64("não é base64", 100) == null && Pixels.FromPngBase64(Convert.ToBase64String(new byte[] { 1, 2, 3 }), 100) == null, "texto inválido virou imagem");
        }

        // ---------------- a step that looks for its button ----------------

        private static Macro FindingMacro(Pixels button, Point cutAt, Size refSize, string where, string otherwise)
        {
            var m = new Macro { Target = "emulator", LoopMode = "infinite", Speed = 1 };
            var look = new Step { X = 5, Y = 5, X2 = 5, Y2 = 5, DelayAfterMs = 40 };
            look.Find = new StepFind
            {
                Image = button.ToPngBase64(),
                X = cutAt.X, Y = cutAt.Y, W = button.Width, H = button.Height,
                RefW = refSize.Width, RefH = refSize.Height,
                ClickX = button.Width / 2, ClickY = button.Height / 2,
                Where = where, MinScore = 85, WaitMs = 300, Else = otherwise
            };
            m.Steps.Add(look);
            m.Steps.Add(new Step { X = 7, Y = 7, X2 = 7, Y2 = 7, DelayAfterMs = 40 });
            return m.Sanitized();
        }

        private static void TestStepFindsItsButton()
        {
            var button = Sticker(60, 40, 5);
            var view = new ScriptedView(Backdrop(800, 600, 21));
            view.Show("botão", button, new Point(600, 200));    // cut at (400, 300); it moved
            var input = new RecordingInput();
            var player = new Player { View = view };
            try
            {
                player.Start(FindingMacro(button, new Point(400, 300), new Size(800, 600), "all", "skip"), PlayerSettings(false), input, null, null, "", 0);
                Assert(WaitUntil(delegate { return input.Count >= 4; }, 4000), "o macro com busca não clicou");
                var taps = input.Taps;
                Equal(new Point(630, 220), taps[0], "o clique não foi no meio do botão onde ele está agora");
                Equal(new Point(7, 7), taps[1], "o passo comum mudou de lugar");
                Equal(new Point(630, 220), taps[2], "no segundo ciclo o clique não achou o botão de novo");
            }
            finally { player.StopAndWait(3000); }

            // A bigger window (125%): the picture is scaled and the click too.
            var big = new ScriptedView(Backdrop(1000, 750, 22));
            big.Show("botão", button.Resize(75, 50), new Point(750, 250));
            var bigInput = new RecordingInput();
            var bigPlayer = new Player { View = big };
            try
            {
                bigPlayer.Start(FindingMacro(button, new Point(400, 300), new Size(800, 600), "all", "skip"), PlayerSettings(false), bigInput, null, null, "", 0);
                Assert(WaitUntil(delegate { return bigInput.Count >= 1; }, 4000), "janela maior: não clicou");
                var first = bigInput.Taps[0];
                Assert(Math.Abs(first.X - 788) <= 2 && Math.Abs(first.Y - 275) <= 2, "janela maior: o clique não acompanhou a escala: " + first);
            }
            finally { bigPlayer.StopAndWait(3000); }

            // "near": the button far from where it was cut is not taken.
            var nearInput = new RecordingInput();
            var nearPlayer = new Player { View = view };
            string said = null;
            nearPlayer.Notice += delegate(string text) { said = text; };
            try
            {
                nearPlayer.Start(FindingMacro(button, new Point(100, 450), new Size(800, 600), "near", "skip"), PlayerSettings(false), nearInput, null, null, "", 0);
                Assert(WaitUntil(delegate { return nearInput.Count >= 2 && said != null; }, 4000), "perto de onde foi recortado: devia pular e seguir");
                foreach (var t in nearInput.Taps) Assert(t == new Point(7, 7), "perto de onde foi recortado: clicou num botão longe dali (" + t + ")");
                StringContains(said, "Passo 1: não achei o botão", "o aviso de botão não achado não disse o passo");
            }
            finally { nearPlayer.StopAndWait(3000); }
        }

        private static void TestStepFindWhenMissing()
        {
            var button = Sticker(60, 40, 6);
            var view = new ScriptedView(Backdrop(800, 600, 23));   // the button is not on screen

            // "click": where it was recorded.
            var input = new RecordingInput();
            var player = new Player { View = view };
            try
            {
                player.Start(FindingMacro(button, new Point(400, 300), new Size(800, 600), "all", "click"), PlayerSettings(false), input, null, null, "", 0);
                Assert(WaitUntil(delegate { return input.Count >= 2; }, 4000), "sem o botão, \"clicar onde foi gravado\" não clicou");
                Equal(new Point(5, 5), input.Taps[0], "sem o botão, o clique não foi no ponto gravado");
            }
            finally { player.StopAndWait(3000); }

            // "stop": the run ends and says which step.
            var stopInput = new RecordingInput();
            var stopPlayer = new Player { View = view };
            string finished = null;
            stopPlayer.Finished += delegate(string why) { finished = why; };
            stopPlayer.Start(FindingMacro(button, new Point(400, 300), new Size(800, 600), "all", "stop"), PlayerSettings(false), stopInput, null, null, "", 0);
            Assert(WaitUntil(delegate { return finished != null; }, 4000), "sem o botão, \"parar\" não parou");
            Equal("Parado: botão não encontrado", finished, "o motivo da parada");
            StringContains(stopPlayer.LastDetail, "Passo 1", "o detalhe não disse o passo");
            Equal(0, stopInput.Count, "parou, mas clicou alguma coisa antes");

            // No picture at all (capture refused): skipped, never clicked blind.
            var refused = new ScriptedView(Backdrop(800, 600, 24)) { Refuse = true };
            var refInput = new RecordingInput();
            var refPlayer = new Player { View = refused };
            try
            {
                refPlayer.Start(FindingMacro(button, new Point(400, 300), new Size(800, 600), "all", "skip"), PlayerSettings(false), refInput, null, null, "", 0);
                Assert(WaitUntil(delegate { return refInput.Count >= 2; }, 4000), "sem imagem do jogo, o macro parou de andar");
                foreach (var t in refInput.Taps) Assert(t == new Point(7, 7), "sem imagem do jogo, clicou às cegas em " + t);
            }
            finally { refPlayer.StopAndWait(3000); }

            foreach (var fallback in new[] { "click", "stop" })
            {
                var blindInput = new RecordingInput();
                var blindPlayer = new Player { View = refused };
                try
                {
                    blindPlayer.Start(FindingMacro(button, new Point(400, 300), new Size(800, 600), "all", fallback),
                        PlayerSettings(false), blindInput, null, null, "", 0);
                    Assert(WaitUntil(delegate { return !blindPlayer.IsRunning; }, 4000), "sem captura não parou: " + fallback);
                    Equal(0, blindInput.Count, "sem captura usou o ponto gravado: " + fallback);
                    StringContains(blindPlayer.LastDetail ?? "", "sem clicar", "não distinguiu imagem indisponível de botão ausente");
                }
                finally { blindPlayer.StopAndWait(3000); }
            }
        }

        private static void TestStepFindSanitized()
        {
            var ok = new StepFind { Image = "abc", X = 5, Y = 5, W = 20, H = 20, RefW = 100, RefH = 100, ClickX = 10, ClickY = 10 };
            string warn;
            Assert(ok.Clone().Sanitized(out warn) != null && warn == null, "uma busca válida foi mexida: " + warn);
            Assert(new StepFind { Image = "", W = 20, H = 20, RefW = 100, RefH = 100 }.Sanitized(out warn) == null, "busca sem imagem ficou");
            Assert(new StepFind { Image = "x", W = 200, H = 20, RefW = 100, RefH = 100 }.Sanitized(out warn) == null, "imagem maior que a tela ficou");
            var odd = new StepFind { Image = "x", X = 95, Y = -3, W = 20, H = 20, RefW = 100, RefH = 100, ClickX = 50, ClickY = -1, MinScore = 10, WaitMs = 999999, Where = "?", Else = "?" }.Sanitized(out warn);
            Assert(odd != null && odd.X == 80 && odd.Y == 0 && odd.ClickX == 10 && odd.ClickY == 10 && odd.MinScore == StepFind.MinMinScore &&
                   odd.WaitMs == StepFind.MaxWaitMs && odd.Where == "all" && odd.Else == "skip" && warn != null, "valores fora do lugar não foram corrigidos");

            // A drag never looks for a button; an old file without the field loads as before.
            var m = new Macro { Target = "emulator" };
            m.Steps.Add(new Step { Kind = (int)StepKind.Swipe, X = 1, Y = 1, X2 = 50, Y2 = 50, DurationMs = 300, Find = ok.Clone() });
            m.Steps.Add(new Step { X = 3, Y = 3, Find = ok.Clone() });
            m.Sanitized();
            Assert(m.Steps[0].Find == null && m.Steps[1].Find != null, "a busca ficou num arrasto, ou saiu de um clique");
            var copy = m.Clone();
            Assert(copy.Steps[1].Find != null && !ReferenceEquals(copy.Steps[1].Find, m.Steps[1].Find), "a cópia do macro não levou a busca, ou dividiu o mesmo objeto");
            var clone = m.Steps[1].Clone();
            clone.Find.X = 77;
            Assert(m.Steps[1].Find.X != 77, "a cópia do passo mexeu na busca do original");
        }

        // ---------------- flows ----------------

        private static void TestFlowReactionsAndReturn()
        {
            var refSize = new Size(800, 600);
            var view = new ScriptedView(Backdrop(800, 600, 31));
            var input = new RecordingInput();
            var loot = Sticker(60, 40, 41);
            var loss = Sticker(60, 40, 42);
            var end = Sticker(60, 40, 43);
            var run = new FlowRun
            {
                MainName = "principal",
                Main = Taps(1, 2, 3, 4, 5, 6),
                MainInput = input,
                CheckEveryMs = 25,
                Reactions =
                {
                    ReactionOn(0, "Derrota", loss, new Point(300, 100), refSize, Taps(600), input, "restart"),
                    ReactionOn(1, "Recompensa", loot, new Point(500, 300), refSize, Taps(500), input, "continue"),
                    ReactionOn(2, "Fim", end, new Point(100, 450), refSize, null, null, "stop")
                }
            };
            var player = new Player { View = view };
            var acted = new List<string>();
            player.FlowActed += delegate(FlowRunReaction r, string what) { lock (acted) acted.Add(r.Name + ":" + what); };
            string finished = null;
            player.Finished += delegate(string why) { finished = why; };
            player.StartFlow(run, PlayerSettings(false), null, null, "", 0);

            // "continua": the main macro goes on right where it was.
            Assert(WaitUntil(delegate { return input.Count >= 3; }, 3000), "o principal não começou");
            view.Show("loot", loot, new Point(500, 300));
            Assert(WaitUntil(delegate { return IndexOfX(input.Taps, 500, 0) >= 0; }, 3000), "a recompensa apareceu e a reação não agiu");
            Thread.Sleep(150);
            view.Hide("loot");
            Assert(WaitUntil(delegate { var t = input.Taps; int i = IndexOfX(t, 500, 0); return i >= 0 && t.Count > i + 2; }, 3000), "o principal não voltou depois da reação");
            var taps = input.Taps;
            int at = IndexOfX(taps, 500, 0);
            Assert(at > 0, "a reação clicou antes do principal");
            int before = taps[at - 1].X, after = taps[at + 1].X;
            Equal(before % 6 + 1, after, "\"continua\" não voltou ao passo seguinte ao interrompido (antes " + before + ")");
            Equal(1, CountX(taps, 500), "a reação agiu mais de uma vez com a imagem na tela");

            // "do começo": everything is dropped and the main macro starts over.
            view.Show("loss", loss, new Point(300, 100));
            Assert(WaitUntil(delegate { return IndexOfX(input.Taps, 600, 0) >= 0; }, 3000), "a derrota apareceu e a reação não agiu");
            view.Hide("loss");
            Assert(WaitUntil(delegate { var t = input.Taps; int i = IndexOfX(t, 600, 0); return i >= 0 && t.Count > i + 1; }, 3000), "o principal não recomeçou");
            taps = input.Taps;
            Equal(1, taps[IndexOfX(taps, 600, 0) + 1].X, "\"do começo\" não recomeçou o principal no passo 1");

            // "para o fluxo": the run ends and names the reaction.
            view.Show("end", end, new Point(100, 450));
            Assert(WaitUntil(delegate { return finished != null; }, 3000), "o fim apareceu e o fluxo não parou");
            Equal("Fluxo parado: Fim", finished, "o motivo da parada");
            Assert(!player.IsRunning, "o fluxo parou mas o jogador segue rodando");
            lock (acted) Assert(acted.Contains("Recompensa:fez") && acted.Contains("Derrota:fez") && acted.Contains("Fim:fez"), "os avisos das reações: " + string.Join(", ", acted.ToArray()));
        }

        private static int CountX(List<Point> taps, int x)
        {
            int n = 0;
            foreach (var t in taps) if (t.X == x) n++;
            return n;
        }

        private static void TestFlowHigherInterruptsLower()
        {
            var refSize = new Size(800, 600);
            var view = new ScriptedView(Backdrop(800, 600, 51));
            var input = new RecordingInput();
            var urgent = Sticker(60, 40, 61);
            var fight = Sticker(60, 40, 62);
            var lower = Sticker(60, 40, 63);
            var fightSteps = new List<Step>();
            for (int i = 0; i < 6; i++) fightSteps.Add(new Step { X = 800 + i, Y = 800 + i, X2 = 800 + i, Y2 = 800 + i, DelayAfterMs = 90 });
            var run = new FlowRun
            {
                Main = Taps(1, 2, 3),
                MainInput = input,
                CheckEveryMs = 25,
                Reactions =
                {
                    ReactionOn(0, "Urgente", urgent, new Point(50, 50), refSize, Taps(700), input, "continue"),
                    ReactionOn(1, "Luta", fight, new Point(400, 200), refSize, fightSteps, input, "continue"),
                    ReactionOn(2, "Inferior", lower, new Point(650, 450), refSize, Taps(900), input, "continue")
                }
            };
            var player = new Player { View = view };
            player.StartFlow(run, PlayerSettings(false), null, null, "", 0);
            try
            {
                Assert(WaitUntil(delegate { return input.Count >= 2; }, 3000), "o principal não começou");
                view.Show("fight", fight, new Point(400, 200));
                Assert(WaitUntil(delegate { return IndexOfX(input.Taps, 801, 0) >= 0; }, 3000), "a luta não começou");
                view.Hide("fight");
                // Below the fight: must wait for it. Above: interrupts it.
                view.Show("lower", lower, new Point(650, 450));
                view.Show("urgent", urgent, new Point(50, 50));
                Assert(WaitUntil(delegate { return IndexOfX(input.Taps, 700, 0) >= 0; }, 3000), "a reação de cima não interrompeu a luta");
                view.Hide("urgent");
                Assert(WaitUntil(delegate { return IndexOfX(input.Taps, 900, 0) >= 0; }, 4000), "a reação de baixo nunca agiu");
                view.Hide("lower");
                var taps = input.Taps;
                int u = IndexOfX(taps, 700, 0), last = IndexOfX(taps, 805, 0), low = IndexOfX(taps, 900, 0);
                Assert(u > IndexOfX(taps, 801, 0) && u < last, "a de cima não entrou no meio da luta");
                // The fight picked up where it stopped: every step once, in order.
                var fightSeen = new List<int>();
                foreach (var t in taps) if (t.X >= 800 && t.X <= 805) fightSeen.Add(t.X);
                Equal("800,801,802,803,804,805", string.Join(",", fightSeen.ConvertAll(x => x.ToString()).ToArray()), "a luta não voltou de onde parou");
                Assert(low > last, "a reação de baixo interrompeu a luta (devia esperar ela acabar)");
            }
            finally { player.StopAndWait(3000); }
        }

        private static void TestFlowWaitsForThePictureToGo()
        {
            int keptRearm = Player.RearmMs;
            Player.RearmMs = 600;
            var refSize = new Size(800, 600);
            var view = new ScriptedView(Backdrop(800, 600, 71));
            var input = new RecordingInput();
            var pop = Sticker(60, 40, 72);
            var run = new FlowRun
            {
                Main = Taps(1, 2),
                MainInput = input,
                CheckEveryMs = 25,
                Reactions = { ReactionOn(0, "Aviso", pop, new Point(200, 200), refSize, Taps(500), input, "continue") }
            };
            var player = new Player { View = view };
            try
            {
                player.StartFlow(run, PlayerSettings(false), null, null, "", 0);
                view.Show("pop", pop, new Point(200, 200));
                Assert(WaitUntil(delegate { return CountX(input.Taps, 500) >= 1; }, 3000), "o aviso não fez a reação agir");
                Thread.Sleep(300);
                Equal(1, CountX(input.Taps, 500), "com a imagem ainda na tela, a reação agiu de novo em rajada");
                // Still there after the rearm time: it may act again (the click did not take).
                Assert(WaitUntil(delegate { return CountX(input.Taps, 500) >= 2; }, 3000), "a imagem continuou na tela e a reação nunca tentou de novo");
                view.Hide("pop");
                Thread.Sleep(200);
                int n = CountX(input.Taps, 500);
                view.Show("pop", pop, new Point(200, 200));
                Assert(WaitUntil(delegate { return CountX(input.Taps, 500) > n; }, 3000), "a imagem sumiu e voltou, e a reação não agiu");
            }
            finally
            {
                player.StopAndWait(3000);
                Player.RearmMs = keptRearm;
            }
        }

        private static void TestFlowRehearsalAsksFirst()
        {
            var refSize = new Size(800, 600);
            var view = new ScriptedView(Backdrop(800, 600, 81));
            var input = new RecordingInput();
            var good = Sticker(60, 40, 82);
            var wrong = Sticker(60, 40, 83);
            var rehearsal = new ScriptedRehearsal();
            rehearsal.Answer = delegate(FlowRunReaction r) { return r.Name == "Errada" ? FlowAnswer.Deny : FlowAnswer.Go; };
            var run = new FlowRun
            {
                Main = Taps(1, 2, 3),
                MainInput = input,
                CheckEveryMs = 25,
                Rehearsal = rehearsal,
                Reactions =
                {
                    ReactionOn(0, "Errada", wrong, new Point(100, 100), refSize, Taps(600), input, "stop"),
                    ReactionOn(1, "Certa", good, new Point(500, 300), refSize, Taps(500), input, "continue")
                }
            };
            var player = new Player { View = view };
            var acted = new List<string>();
            player.FlowActed += delegate(FlowRunReaction r, string what) { lock (acted) acted.Add(r.Name + ":" + what); };
            try
            {
                player.StartFlow(run, PlayerSettings(false), null, null, "", 0);
                view.Show("wrong", wrong, new Point(100, 100));
                Assert(WaitUntil(delegate { lock (acted) return acted.Contains("Errada:negada"); }, 3000), "\"não é isso\" não foi registrado");
                Thread.Sleep(200);
                Assert(player.IsRunning, "\"não é isso\" numa reação de parar parou o fluxo");
                Equal(0, CountX(input.Taps, 600), "a reação negada agiu mesmo assim");
                view.Hide("wrong");
                view.Show("wrong", wrong, new Point(100, 100));
                Thread.Sleep(250);
                Equal(1, CountOf(rehearsal.Asked, "Errada"), "a reação negada perguntou de novo no mesmo ensaio");

                view.Show("good", good, new Point(500, 300));
                Assert(WaitUntil(delegate { return CountX(input.Taps, 500) >= 1; }, 3000), "a reação confirmada não agiu");
                view.Hide("good");
                Thread.Sleep(200);
                view.Show("good", good, new Point(500, 300));
                Assert(WaitUntil(delegate { return CountX(input.Taps, 500) >= 2; }, 3000), "a reação confirmada não agiu na segunda vez");
                Equal(1, CountOf(rehearsal.Asked, "Certa"), "a reação confirmada perguntou de novo");
            }
            finally { player.StopAndWait(3000); }
        }

        // Every tap with the time it came (ms since the input was made).
        private sealed class TimedInput : IMacroInput
        {
            private readonly Stopwatch _clock = Stopwatch.StartNew();
            private readonly List<KeyValuePair<int, long>> _taps = new List<KeyValuePair<int, long>>();
            public List<KeyValuePair<int, long>> Taps { get { lock (_taps) return new List<KeyValuePair<int, long>>(_taps); } }
            public long TimeOf(int x, int nth)
            {
                int seen = 0;
                foreach (var t in Taps) if (t.Key == x && seen++ == nth) return t.Value;
                return -1;
            }
            public int LastActionMs { get { return 0; } }
            public bool SupportsPath { get { return false; } }
            public bool Tap(int x, int y, Func<bool> cancelled)
            {
                if (cancelled != null && cancelled()) return false;
                lock (_taps) _taps.Add(new KeyValuePair<int, long>(x, _clock.ElapsedMilliseconds));
                return true;
            }
            public bool Swipe(int x1, int y1, int x2, int y2, int durationMs, Func<bool> cancelled) { return Tap(x1, y1, cancelled); }
            public bool Hold(int x, int y, int durationMs, Func<bool> cancelled) { return Tap(x, y, cancelled); }
            public bool Move(int x, int y) { return true; }
            public bool Press() { return true; }
            public bool Release() { return true; }
            public bool ClickHere(bool rightButton, Func<bool> cancelled) { return Tap(0, 0, cancelled); }
            public void Cancel() { }
        }

        // "Continua de onde parou": a reaction that shows up in the middle of
        // a pause of the main macro does not cut it short; the main macro
        // waits what was left of it (the reaction's own time not counting).
        // With nothing to do, and with clicks to do.
        private static void TestFlowContinueKeepsThePause()
        {
            foreach (bool clicks in new[] { false, true })
            {
                var sticker = Sticker(60, 30, 41);
                var view = new ScriptedView(Backdrop(640, 360, 40));
                var input = new TimedInput();
                var main = new List<Step>
                {
                    new Step { X = 10, Y = 10, X2 = 10, Y2 = 10, DelayAfterMs = 900 },
                    new Step { X = 20, Y = 20, X2 = 20, Y2 = 20, DelayAfterMs = 100 }
                };
                var response = clicks ? new List<Step> { new Step { X = 77, Y = 77, X2 = 77, Y2 = 77, DelayAfterMs = 150 } } : null;
                var run = new FlowRun { MainName = "principal", Main = main, MainInput = input, CheckEveryMs = 40 };
                run.Reactions.Add(ReactionOn(0, "Aviso", sticker, new Point(300, 100), new Size(640, 360), response, input, "continue"));
                var player = new Player { View = view };
                player.StartFlow(run, PlayerSettings(false), null, null, "", 0);
                try
                {
                    Assert(WaitUntil(delegate { return input.TimeOf(10, 0) >= 0; }, 3000), "o principal não começou");
                    long first = input.TimeOf(10, 0);
                    Thread.Sleep(200);
                    view.Show("aviso", sticker, new Point(300, 100));
                    Assert(WaitUntil(delegate { return input.TimeOf(20, 0) >= 0; }, 4000), "o principal não seguiu depois da reação");
                    long second = input.TimeOf(20, 0);
                    long gap = second - first;
                    Assert(gap >= 800, (clicks ? "com cliques: " : "sem clique: ") + "a pausa de 900 ms foi cortada pela reação (o passo seguinte veio em " + gap + " ms)");
                    if (clicks)
                    {
                        long answer = input.TimeOf(77, 0);
                        Assert(answer > first && answer < second, "a reação não clicou dentro da pausa do principal");
                        Assert(second - answer >= 500, "depois da reação, o principal não cumpriu o resto da pausa (" + (second - answer) + " ms)");
                    }
                }
                finally
                {
                    player.Stop();
                    Assert(player.StopAndWait(3000), "o fluxo de teste não parou");
                }
            }
        }

        private static int CountOf(List<string> list, string item)
        {
            int n = 0;
            foreach (var s in list) if (s == item) n++;
            return n;
        }

        private static void TestFlowWatchOnlyNeverActs()
        {
            var refSize = new Size(800, 600);
            var view = new ScriptedView(Backdrop(800, 600, 91));
            var input = new RecordingInput();
            var pop = Sticker(60, 40, 92);
            var rehearsal = new ScriptedRehearsal();
            var run = new FlowRun
            {
                Main = null,                     // the person plays
                CheckEveryMs = 25,
                Rehearsal = rehearsal,
                Reactions = { ReactionOn(0, "Aviso", pop, new Point(300, 300), refSize, Taps(500), input, "stop") }
            };
            var player = new Player { View = view };
            var acted = new List<string>();
            player.FlowActed += delegate(FlowRunReaction r, string what) { lock (acted) acted.Add(r.Name + ":" + what); };
            try
            {
                player.StartFlow(run, PlayerSettings(false), null, null, "", 0);
                Thread.Sleep(150);
                Assert(player.IsRunning, "o ensaio só olhando parou sozinho");
                view.Show("pop", pop, new Point(300, 300));
                Assert(WaitUntil(delegate { lock (acted) return acted.Contains("Aviso:viu"); }, 3000), "o ensaio só olhando não viu o aviso");
                Thread.Sleep(200);
                Equal(0, input.Count, "o ensaio só olhando clicou");
                Assert(player.IsRunning, "o ensaio só olhando obedeceu \"para o fluxo\"");
            }
            finally { player.StopAndWait(3000); }
        }

        private static void TestFlowPausesOnRequest()
        {
            var view = new ScriptedView(Backdrop(800, 600, 101));
            var input = new RecordingInput();
            var run = new FlowRun { Main = Taps(1, 2, 3), MainInput = input, CheckEveryMs = 25 };
            var player = new Player { View = view };
            try
            {
                player.StartFlow(run, PlayerSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return input.Count >= 2; }, 3000), "o principal não começou");
                player.RequestPause();
                Thread.Sleep(200);
                int held = input.Count;
                Thread.Sleep(300);
                Equal(held, input.Count, "pausado, o fluxo continuou clicando");
                player.Resume();
                Assert(WaitUntil(delegate { return input.Count > held; }, 3000), "depois de retomar, o fluxo não voltou a clicar");
                player.RequestPause();
                Assert(player.StopAndWait(2000), "pausado, o fluxo não parou quando pedido");
            }
            finally { player.StopAndWait(3000); player.Resume(); }
        }

        private static void TestFlowFileAndRules()
        {
            var f = new Flow { Name = "Enel com eventos", Main = "Enel-Portal.json" };
            var r = new Reaction { Name = "Recompensa", Act = "macro", Macro = "Coletar.json", Then = "continue" };
            r.Images.Add(new ReactionImage { Png = Sticker(40, 30, 1).ToPngBase64(), X = 10, Y = 10, W = 40, H = 30, RefW = 800, RefH = 600 });
            f.Reactions.Add(r);
            var back = Flow.FromJson(f.ToJson());
            Assert(back != null && back.Name == f.Name && back.Main == "Enel-Portal.json" && back.Reactions.Count == 1 &&
                   back.Reactions[0].Images.Count == 1 && back.Reactions[0].Macro == "Coletar.json", "o fluxo não voltou igual do arquivo");

            // A received flow cannot point outside the library.
            Equal("", Flow.CleanFileName(@"..\..\Windows\x.json"), "um caminho com pastas virou nome de macro");
            Equal("", Flow.CleanFileName(@"C:\a.json"), "um caminho de disco virou nome de macro");
            Equal("", Flow.CleanFileName("sem extensão"), "um nome sem .json virou macro");
            Equal("Enel-Portal.json", Flow.CleanFileName("Enel-Portal.json"), "um nome certo foi recusado");

            Assert(back.Uses("enel-portal.json") && back.Uses("Coletar.json") && !back.Uses("Outro.json"), "Uses errou quais macros o fluxo usa");
            Assert(back.Retarget("Coletar.json", "Coletar 2.json") && back.Reactions[0].Macro == "Coletar 2.json", "renomear o macro não levou o fluxo junto");
            Assert(back.Retarget("Coletar 2.json", null) && back.Reactions[0].Act == "none", "apagar o macro deixou a reação apontando para o nada");

            // A rehearsal vouches for what it saw: changing it asks for another.
            var c = back.Reactions[0];
            c.MarkChecked(true, "apareceu 2 vezes");
            Assert(c.IsChecked && !c.IsBad, "a reação confirmada não ficou conferida");
            c.Images.Add(new ReactionImage { Png = Sticker(40, 30, 2).ToPngBase64(), X = 10, Y = 10, W = 40, H = 30, RefW = 800, RefH = 600 });
            Assert(!c.IsChecked, "a reação ganhou outra imagem e continuou conferida");
            c.MarkChecked(false, "confundiu");
            Assert(c.IsBad && !c.IsChecked, "a reação que viu errado não ficou marcada");
            c.Then = "restart";
            Assert(c.IsBad, "mudar o \"depois\" desfez a marca (não muda o que foi visto)");
            c.MinScore = 90;
            Assert(!c.IsBad, "mudar a semelhança mínima manteve a marca antiga");

            // Out of range values are brought back; too many reactions are cut.
            var wild = new Flow { LoopMode = "x", MaxMinutes = -5 };
            for (int i = 0; i < Flow.MaxReactions + 3; i++) wild.Reactions.Add(new Reaction { Id = "igual", Where = "?", Act = "?", Then = "?", MinScore = 5 });
            wild.Sanitized();
            Assert(wild.LoopMode == "infinite" && wild.MaxMinutes == 60 && wild.Reactions.Count == Flow.MaxReactions, "o fluxo fora do lugar não foi corrigido");
            var ids = new HashSet<string>();
            foreach (var x in wild.Reactions) Assert(ids.Add(x.Id) && x.Where == "near" && x.Act == "clicks" && x.Then == "continue" && x.MinScore == StepFind.MinMinScore, "uma reação fora do lugar não foi corrigida");
            Assert(Flow.FromJson("{\"Steps\":[]}") == null, "um macro foi lido como fluxo");
        }
    }
}
