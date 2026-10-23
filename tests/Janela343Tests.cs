using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.4.3: the Janela page's feedback (27/09/2026). Item 6: the previews
    // are drawn once and kept (scrolling repainted them whole at every step).
    // Item 5: the keyboard's preview in a card as wide as the others. Item 3:
    // pinning and unpinning the rail slide the window's left edge.
    internal static partial class RegressionTests
    {
        private static void RunJanela343Tests()
        {
            Run("3.4.3 item 6: prévia da janela desenhada uma vez e refeita só quando muda", TestWindowPreviewCache343);
            Run("3.4.3 item 6: prévia do teclado guarda o fundo e o teclado parado, e acende e apaga igual", TestKeysPreviewCache343);
            Run("3.4.3 item 6, mesma classe: miniatura do fundo na Aparência desenhada uma vez e refeita só quando muda", TestThumbCache343);
            Run("3.4.3 item 5: prévia do teclado num cartão da largura dos outros, texto ao lado, sem cortes", TestKeysStage343);
            Run("3.4.3 item 3: fixar e recolher deslizam a borda esquerda com o miolo e o fundo parados", TestRailSlide343);
            Run("3.4.3 item 3: fixar com a barra aberta por cima, pela página Janela, sem animação e trocando de página no meio", TestRailSlideEdges343);
            Run("3.4.3 item 3: página salva antes da animação, mesmo com gravação lenta ou recusada", TestRailSaveBeforeSlide343);
        }

        private static bool SamePixels343(Bitmap a, Bitmap b)
        {
            if (a.Size != b.Size) return false;
            var r = new Rectangle(0, 0, a.Width, a.Height);
            var da = a.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var db = b.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var x = new byte[da.Stride * da.Height];
                var y = new byte[db.Stride * db.Height];
                Marshal.Copy(da.Scan0, x, 0, x.Length);
                Marshal.Copy(db.Scan0, y, 0, y.Length);
                for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) return false;
                return true;
            }
            finally { a.UnlockBits(da); b.UnlockBits(db); }
        }

        private static Bitmap Shot343(Control c)
        {
            var bmp = new Bitmap(c.Width, c.Height);
            c.DrawToBitmap(bmp, new Rectangle(0, 0, c.Width, c.Height));
            return bmp;
        }

        // No clock, sleep or file-system speed assumption: a slow save advances
        // this host's logical time past the whole animation duration. The real
        // page must finish that boundary before it asks the host to animate.
        private static void TestRailSaveBeforeSlide343()
        {
            foreach (bool refuse in new[] { false, true })
                foreach (int choice in new[] { 2, 1 })
                {
                    var host = new FakePageHost();
                    string expected = choice == 2 ? "icons" : "pinned";
                    host.S.RailMode = choice == 2 ? "pinned" : "icons";
                    using (host.W)
                    using (var page = new WindowPage(host) { Width = 720 })
                    {
                        page.EnterPage();
                        var trace = new List<string>();
                        int logicalMs = 0, animationStartedAt = -1;
                        bool saveFinished = false;
                        host.SaveSettingsFailure = refuse ? "falha de escrita injetada" : null;
                        host.SaveSettingsAction = delegate
                        {
                            Equal(expected, host.S.RailMode, "salvamento recebeu o modo anterior");
                            Equal(-1, animationStartedAt, "animação já começou antes do salvamento");
                            trace.Add("save:begin");
                            logicalMs += 1000; // Simulated durable I/O, no real wait.
                            saveFinished = true;
                            trace.Add("save:end");
                        };
                        host.RailApplyAction = delegate
                        {
                            Assert(saveFinished, "animação começou antes de terminar o salvamento");
                            trace.Add("apply");
                            animationStartedAt = logicalMs;
                            Equal(expected, host.S.RailMode, "falha de save descartou a configuração em memória");
                        };
                        ((Segmented)PageField(page, "_rail")).SelectedIndex = choice;
                        Equal("save:begin,save:end,apply", string.Join(",", trace.ToArray()), "ordem ou quantidade das chamadas mudou");
                        Equal(1000, animationStartedAt, "demora do salvamento foi contada dentro da animação");
                        Equal(expected, host.S.RailMode, "troca não preservou o modo escolhido nesta sessão");
                        var notice = (Control)PageField(page, "Notice");
                        if (refuse)
                        {
                            Assert(OwnVisibleState(notice), "falha no save não mostrou aviso");
                            StringContains(notice.Text, "falha de escrita injetada", "aviso não explicou a falha de gravação");
                            StringContains(notice.Text, "A mudança vale até fechar o app", "aviso não explicou que a mudança segue valendo nesta sessão");
                        }
                        else Assert(!OwnVisibleState(notice), "save bem-sucedido mostrou aviso de falha");
                    }
                }
        }

        private static void TestWindowPreviewCache343()
        {
            string dir = NewTempDir();
            try
            {
                // Pictures of the size people pick (the report's: 1254x1254, 1672x941).
                string bg = Path.Combine(dir, "fundo.png"), strip = Path.Combine(dir, "faixa.png");
                using (var b = Backdrop(1254, 1254, 3431).ToBitmap()) b.Save(bg, ImageFormat.Png);
                using (var b = Backdrop(1672, 941, 3432).ToBitmap()) b.Save(strip, ImageFormat.Png);
                var s = new Settings { BackgroundMode = "image", BackgroundImagePath = bg, CompactImagePath = strip, BackgroundDim = 11 };
                using (var host = new QuietForm { ShowInTaskbar = false, Opacity = 0, ClientSize = new Size(720, 100) })
                {
                    var p = new WindowPreview { Location = Point.Empty, Size = new Size(708, 88) };
                    host.Controls.Add(p);
                    p.Sync(s);
                    host.Show();
                    PumpFor(50);
                    using (var first = Shot343(p))
                    {
                        int renders = p.RendersForTests;
                        Assert(renders >= 1, "a prévia não se desenhou");
                        for (int i = 0; i < 6; i++) { p.Invalidate(); using (Shot343(p)) { } }
                        Equal(renders, p.RendersForTests, "a prévia foi refeita a cada pintura (rolar a página a redesenha)");

                        p.WindowOpacity = 0.5;
                        p.Invalidate();
                        using (var half = Shot343(p))
                        {
                            Equal(renders + 1, p.RendersForTests, "mudar a transparência não refez a prévia");
                            Assert(!SamePixels343(first, half), "a prévia guardada não mostrou a transparência nova");
                        }
                        p.WindowOpacity = 1;
                        p.Invalidate();
                        using (var back = Shot343(p)) Assert(SamePixels343(first, back), "voltar a transparência não voltou a prévia de antes");

                        int before = p.RendersForTests;
                        p.CompactOpacity = 0.3; p.Invalidate(); using (Shot343(p)) { }
                        Equal(before + 1, p.RendersForTests, "a transparência da faixa não refez a prévia");
                        p.Sync(s); using (Shot343(p)) { }
                        Equal(before + 2, p.RendersForTests, "as configurações relidas não refizeram a prévia");
                        p.Size = new Size(600, 88); using (Shot343(p)) { }
                        Equal(before + 3, p.RendersForTests, "outro tamanho não refez a prévia");
                        p.ApplyTheme(Theme.Preset("Claro")); using (Shot343(p)) { }
                        Equal(before + 4, p.RendersForTests, "outro tema não refez a prévia");
                        for (int i = 0; i < 4; i++) { p.Invalidate(); using (Shot343(p)) { } }
                        Equal(before + 4, p.RendersForTests, "depois das mudanças, a prévia voltou a ser refeita a cada pintura");
                    }
                    host.Hide();
                }
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        // The Aparência page's thumbnail of the background: the same photo,
        // scaled at every paint (about 8 ms), on a page that scrolls too.
        private static void TestThumbCache343()
        {
            string dir = NewTempDir();
            try
            {
                string a = Path.Combine(dir, "fundo-a.png"), b = Path.Combine(dir, "fundo-b.png");
                using (var bmp = Backdrop(1254, 1254, 3433).ToBitmap()) bmp.Save(a, ImageFormat.Png);
                using (var bmp = Backdrop(1254, 1254, 3434).ToBitmap()) bmp.Save(b, ImageFormat.Png);
                using (var host = new QuietForm { ShowInTaskbar = false, Opacity = 0, ClientSize = new Size(200, 100) })
                {
                    var t = new Thumb { Location = Point.Empty, Size = new Size(120, 66) };
                    host.Controls.Add(t);
                    t.Path = a;
                    host.Show();
                    PumpFor(50);
                    using (var first = Shot343(t))
                    {
                        int n = t.RendersForTests;
                        Assert(n >= 1, "a miniatura não se desenhou");
                        for (int i = 0; i < 6; i++) { t.Invalidate(); using (Shot343(t)) { } }
                        Equal(n, t.RendersForTests, "a miniatura foi refeita a cada pintura (rolar a página a redesenha)");

                        t.Path = b;
                        using (var other = Shot343(t))
                        {
                            Equal(n + 1, t.RendersForTests, "outra imagem não refez a miniatura");
                            Assert(!SamePixels343(first, other), "a miniatura guardada não mostrou a imagem nova");
                        }
                        t.Path = a;
                        using (var back = Shot343(t)) Assert(SamePixels343(first, back), "voltar a imagem não voltou a miniatura de antes");

                        int before = t.RendersForTests;
                        t.Size = new Size(100, 60); using (Shot343(t)) { }
                        Equal(before + 1, t.RendersForTests, "outro tamanho não refez a miniatura");
                        t.ApplyTheme(Theme.Preset("Claro")); using (Shot343(t)) { }
                        Equal(before + 2, t.RendersForTests, "outro tema não refez a miniatura");
                        t.Path = ""; using (Shot343(t)) { }
                        Equal(before + 3, t.RendersForTests, "sem imagem, a miniatura não foi refeita");
                        for (int i = 0; i < 4; i++) { t.Invalidate(); using (Shot343(t)) { } }
                        Equal(before + 3, t.RendersForTests, "depois das mudanças, a miniatura voltou a ser refeita a cada pintura");
                    }
                    host.Hide();
                }
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        private static void TestKeysPreviewCache343()
        {
            long now = 100000;
            KeysArt.ClockForTests = delegate { return now; };
            try
            {
                using (var host = new QuietForm { ShowInTaskbar = false, Opacity = 0, ClientSize = new Size(500, 290) })
                {
                    var p = new KeysPreview { Location = Point.Empty };
                    host.Controls.Add(p);
                    host.Show();
                    PumpFor(50);
                    using (var idle = Shot343(p))
                    {
                        int backdrop = p.BackdropRendersForTests, keys = p.KeysRendersForTests;
                        for (int i = 0; i < 5; i++) { p.Invalidate(); using (Shot343(p)) { } }
                        Equal(backdrop, p.BackdropRendersForTests, "parada, a prévia refez o fundo a cada pintura");
                        Equal(keys, p.KeysRendersForTests, "parada, a prévia refez o teclado a cada pintura");

                        SendKeyMessage(p.Handle, 0x0100 /* WM_KEYDOWN */, (IntPtr)'W', (IntPtr)((0x11 << 16) | 1));
                        using (var lit = Shot343(p))
                        {
                            Assert(!SamePixels343(idle, lit), "a tecla apertada não acendeu na prévia");
                            Assert(p.KeysRendersForTests > keys, "o teclado aceso não foi redesenhado");
                        }
                        int whileHeld = p.KeysRendersForTests;
                        p.Invalidate(); using (Shot343(p)) { }
                        Assert(p.KeysRendersForTests > whileHeld, "com a tecla segurada (o tempo corre) o teclado ficou parado");

                        SendKeyMessage(p.Handle, 0x0101 /* WM_KEYUP */, (IntPtr)'W', (IntPtr)(unchecked((int)0xC0000001) | (0x11 << 16)));
                        p.Invalidate(); using (Shot343(p)) { }   // a paint in the middle of the fade: not kept
                        now += 10000;   // past any fade
                        p.Invalidate();
                        using (var after = Shot343(p)) Assert(SamePixels343(idle, after), "apagada, a prévia não voltou ao teclado de antes");
                        int settled = p.KeysRendersForTests;
                        p.Invalidate(); using (Shot343(p)) { }
                        Equal(settled, p.KeysRendersForTests, "apagada, a prévia continuou refazendo o teclado");
                        Equal(backdrop, p.BackdropRendersForTests, "uma tecla refez o fundo");

                        p.Corner = "bl"; p.Invalidate(); using (Shot343(p)) { }
                        Equal(backdrop + 1, p.BackdropRendersForTests, "outro canto da faixa não refez o fundo");
                        p.ApplyTheme(Theme.Preset("Claro")); using (Shot343(p)) { }
                        Equal(backdrop + 2, p.BackdropRendersForTests, "outro tema não refez o fundo");
                    }
                    host.Hide();
                }
            }
            finally { KeysArt.ClockForTests = null; }
        }

        private static void TestKeysStage343()
        {
            ResetFormState();
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(100);
                    GoTo(form, "janela");
                    PumpFor(100);
                    var page = (WindowPage)FormField<Dictionary<string, PageBase>>(form, "_pages")["janela"];
                    Func<string, object> field = delegate(string n) { return typeof(WindowPage).GetField(n, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(page); };
                    var stage = (Control)field("_keysStage");
                    var keysCard = (Control)field("_keysCard");
                    var preview = (Control)field("_keysPreview");
                    var corner = (Dropdown)field("_corner");
                    int gap = Dp.Of(page, 8);
                    Equal(keysCard.Left, stage.Left, "o cartão da prévia não começa onde os outros começam");
                    Equal(keysCard.Right, stage.Right, "o cartão da prévia não vai até o fim, como os outros");
                    Assert(preview.Parent == stage, "a prévia não ficou dentro do cartão");
                    Assert(preview.Left > 0 && preview.Top > 0 && preview.Bottom < stage.Height, "a prévia encostou na borda do cartão");
                    Assert(Math.Abs(preview.Height - preview.Width * 9 / 16.0) <= 1, "a prévia perdeu a forma de tela (16:9): " + preview.Size);
                    for (int i = 0; i < 5; i++)
                    {
                        corner.SelectedIndex = i;
                        PumpFor(20);
                        TextLabel previous = null;
                        foreach (var name in new[] { "_keysPreviewCap", "_keysPreviewHint", "_keysPreviewNote" })
                        {
                            var t = (TextLabel)field(name);
                            Assert(t.Parent == stage, name + " fora do cartão");
                            Assert(t.Visible && t.Width > 0 && t.Height > 0, name + " sem lugar");
                            Assert(t.Left >= preview.Right + gap, "\"" + t.Text + "\" por cima da prévia");
                            Assert(t.Right <= stage.Width - gap && t.Bottom <= stage.Height - gap, "\"" + t.Text + "\" saiu do cartão");
                            int need = t.Wrap ? Draw.MeasureWrappedHeight(t.Text, t.Font, t.Width) : Draw.MeasureText(t.Text, t.Font, 0).Height;
                            Assert(need <= t.Height, "\"" + t.Text + "\" cortado (precisa de " + need + ", tem " + t.Height + ")");
                            if (!t.Wrap) Assert(Draw.MeasureText(t.Text, t.Font, 0).Width <= t.Width, "\"" + t.Text + "\" cortado na largura");
                            if (previous != null) Assert(previous.Bottom <= t.Top, "\"" + previous.Text + "\" por cima de \"" + t.Text + "\"");
                            previous = t;
                        }
                    }

                    // A text much longer than today's (larger letters, a longer
                    // explanation): the card grows with it instead of cutting it.
                    var hint = (TextLabel)field("_keysPreviewHint");
                    var note = (TextLabel)field("_keysPreviewNote");
                    string was = hint.Text;
                    try
                    {
                        var longer = new System.Text.StringBuilder();
                        for (int i = 0; i < 30; i++) longer.Append("Aperte teclas e clique nela. ");
                        hint.Text = longer.ToString().Trim();
                        page.Relayout();
                        PumpFor(20);
                        Assert(hint.Height >= Draw.MeasureWrappedHeight(hint.Text, hint.Font, hint.Width), "o texto comprido foi cortado");
                        Assert(hint.Bottom <= note.Top, "o texto comprido ficou por cima da nota");
                        Assert(note.Bottom <= stage.Height - gap, "com texto comprido, a nota saiu do cartão (" + note.Bottom + " em " + stage.Height + ")");
                        Assert(stage.Height > preview.Bottom + Dp.Of(page, 12), "o cartão não cresceu com o texto");
                    }
                    finally { hint.Text = was; page.Relayout(); }
                    Assert(Math.Abs(stage.Height - (preview.Bottom + Dp.Of(page, 12))) <= 1, "de volta ao texto de hoje, o cartão não voltou à altura da prévia");
                    GoTo(form, "controle");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // One step of the slide: the window's left edge and width, the rail's
        // width, where the content right of the rail really is on the screen,
        // where the backdrop is on the screen, and whether the title bar
        // (frosted glass over the backdrop, still on the screen) shows the
        // same pixels as at the first step.
        private sealed class RailStep343
        {
            public int Left, Width, Rail, Content, Backdrop;
            public bool SameTitle;
            public bool Pending;   // the window, the picture, the rail or the title bar still waiting to paint
            public long At;
        }

        private sealed class RailWatch343 : IDisposable
        {
            public readonly List<RailStep343> Steps = new List<RailStep343>();
            public readonly Stopwatch Clock = Stopwatch.StartNew();
            public MainForm Form;
            public RailBar Rail;
            public Bitmap Title, Held;   // the title bar at the first step; the picture held over the content
            public long Began;           // when the click came (Clock)
            // Before the click: the window's left edge, the rail's width and
            // where the content right of it starts on the screen.
            public int LeftBefore, RailBefore, ContentBefore;

            public void Reset()
            {
                Steps.Clear();
                if (Title != null) { Title.Dispose(); Title = null; }
                if (Held != null) { Held.Dispose(); Held = null; }
                Began = Clock.ElapsedMilliseconds;
                if (Form != null && !Form.IsDisposed)
                {
                    LeftBefore = Form.Left;
                    RailBefore = Rail.Width;
                    ContentBefore = Form.Left + Form.Bar.Left;
                }
            }

            public void Dispose()
            {
                Reset();
                Form = null;
            }
        }

        private static readonly FieldInfo HeldPicture343 = typeof(PageFader).GetField("_from", BindingFlags.Instance | BindingFlags.NonPublic);

        [DllImport("user32.dll")]
        private static extern bool GetUpdateRect(IntPtr hWnd, IntPtr lpRect, bool bErase);

        // Whether part of `c` is waiting to be painted.
        private static bool Pending343(Control c)
        {
            return c != null && c.IsHandleCreated && c.Visible && GetUpdateRect(c.Handle, IntPtr.Zero, false);
        }

        // A slide that starts where the window is and does not stand still
        // first. At t = 0 the window is exactly as it was before the click
        // (a jump there is the whole way in one step). And when the slide's
        // clock starts (the last step before the first one that moves), the
        // first frame is already on the screen: nothing of the window, the
        // picture, the rail or the title bar waits to paint. Painted inside
        // the clock, that frame took 40–70 ms and the next step covered half
        // the way or more.
        private static void CheckStart343(string what, RailWatch343 w)
        {
            var steps = w.Steps;
            int moving = steps.FindIndex(delegate(RailStep343 st) { return st.Left != w.LeftBefore || st.Rail != w.RailBefore || st.Content != w.ContentBefore; });
            Assert(moving != 0, what + ": o primeiro passo já saiu do lugar (pulou): borda " + steps[0].Left + " em vez de " + w.LeftBefore +
                   ", conteúdo " + steps[0].Content + " em vez de " + w.ContentBefore + ", barra " + steps[0].Rail + " em vez de " + w.RailBefore);
            Assert(moving > 0, what + ": nenhum passo saiu do lugar");
            Assert(!steps[moving - 1].Pending, what + ": o relógio do deslize começou com o primeiro quadro ainda por pintar (fica parado e depois pula)");
        }

        private static RailWatch343 WatchRail343(MainForm form, PageFader cover)
        {
            var w = new RailWatch343 { Form = form, Rail = FormField<RailBar>(form, "rail") };
            w.Reset();
            form.RailSlideStepForTests = delegate(Rectangle r, int railWidth, int planned)
            {
                var st = new RailStep343
                {
                    Left = r.X, Width = r.Width, Rail = railWidth,
                    Content = cover.PointToScreen(Point.Empty).X,
                    Backdrop = form.Left + form.ArtOffsetForTests,
                    Pending = Pending343(form) || Pending343(cover) || Pending343(w.Rail) || Pending343(form.Bar),
                    At = w.Clock.ElapsedMilliseconds
                };
                var title = Shot343(form.Bar);
                if (w.Title == null) { w.Title = title; st.SameTitle = true; }
                else { st.SameTitle = SamePixels343(w.Title, title); title.Dispose(); }
                var held = HeldPicture343.GetValue(cover) as Bitmap;
                if (w.Held == null && held != null) w.Held = held.Clone(new Rectangle(0, 0, held.Width, held.Height), held.PixelFormat);
                w.Steps.Add(st);
            };
            return w;
        }

        // Null when `part` (a shot of one control) is exactly the pixels of
        // `whole` at `at`; else where and how much they differ. With
        // MT_TESTE_DIAG set, both pictures are saved there.
        private static string DiffRegion343(Bitmap whole, Point at, Bitmap part, string name)
        {
            var r = new Rectangle(at, part.Size);
            if (r.Left < 0 || r.Top < 0 || r.Right > whole.Width || r.Bottom > whole.Height)
                return "fora da foto: " + r + " em " + whole.Size;
            using (var cut = whole.Clone(r, PixelFormat.Format32bppArgb))
            {
                var box = Rectangle.Empty;
                int n = 0, max = 0;
                var rr = new Rectangle(0, 0, cut.Width, cut.Height);
                var da = cut.LockBits(rr, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                var db = part.LockBits(rr, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    var x = new byte[da.Stride * da.Height];
                    var y = new byte[db.Stride * db.Height];
                    Marshal.Copy(da.Scan0, x, 0, x.Length);
                    Marshal.Copy(db.Scan0, y, 0, y.Length);
                    for (int py = 0; py < cut.Height; py++)
                        for (int px = 0; px < cut.Width; px++)
                        {
                            int i = py * da.Stride + px * 4, d = 0;
                            for (int c = 0; c < 4; c++) d = Math.Max(d, Math.Abs(x[i + c] - y[i + c]));
                            if (d == 0) continue;
                            n++;
                            max = Math.Max(max, d);
                            var one = new Rectangle(px, py, 1, 1);
                            box = box.IsEmpty ? one : Rectangle.Union(box, one);
                        }
                }
                finally { cut.UnlockBits(da); part.UnlockBits(db); }
                if (n == 0) return null;
                string dir = Environment.GetEnvironmentVariable("MT_TESTE_DIAG");
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                    cut.Save(Path.Combine(dir, name + "-foto.png"), ImageFormat.Png);
                    part.Save(Path.Combine(dir, name + "-real.png"), ImageFormat.Png);
                }
                return n + " pixels diferentes em " + box + ", diferença máxima " + max;
            }
        }

        private static void CheckSlide343(string what, RailWatch343 w, bool growing, int contentX, int closed, int open)
        {
            var steps = w.Steps;
            Console.WriteLine("    " + what + ": borda esquerda por passo (ms desde o clique): antes " + w.LeftBefore + " | " +
                              string.Join(" ", steps.ConvertAll(delegate(RailStep343 st) { return st.Left + "@" + (st.At - w.Began); }).ToArray()) +
                              " | fim " + w.Form.Left);
            Assert(steps.Count >= 3, what + " não deslizou (" + steps.Count + " passos)");
            for (int i = 0; i < steps.Count; i++)
            {
                var st = steps[i];
                Assert(Math.Abs(st.Content - contentX) <= 1, what + ": o conteúdo andou na tela no passo " + i + " (" + st.Content + " em vez de " + contentX + ")");
                // The backdrop stays with the content (3.4.4): still on the screen
                // while the content is still, moving with it at the screen's edge.
                Equal(st.Content - open, st.Backdrop, what + ": o fundo saiu de junto do conteúdo no passo " + i);
                Assert(st.SameTitle, what + ": a barra de título mudou no passo " + i + " (o fundo andou atrás do vidro)");
                if (i == 0) continue;
                var prev = steps[i - 1];
                Assert(growing ? st.Left <= prev.Left : st.Left >= prev.Left, what + ": a borda esquerda voltou atrás no passo " + i);
                Assert(growing ? st.Rail >= prev.Rail : st.Rail <= prev.Rail, what + ": a barra mudou de sentido no passo " + i);
            }
            Assert(steps.Exists(delegate(RailStep343 st) { return st.Rail > closed && st.Rail < open; }), what + ": a barra não passou por larguras intermediárias");
            CheckStart343(what, w);
            long span = steps[steps.Count - 1].At - steps[0].At;
            Console.WriteLine("    " + what + ": primeiro passo " + (steps[0].At - w.Began) + " ms depois do clique; " + steps.Count + " passos em " + span + " ms (" + (span / Math.Max(1, steps.Count - 1)) + " ms por passo)");
        }

        // The backdrop sits where the content says (3.4.4: anchored to the
        // content, the pinned rail's room on its left): nothing left over
        // from a slide.
        private static bool ArtAnchored343(MainForm form, RailBar rail)
        {
            return form.ArtOffsetForTests == form.Bar.Left - Dp.Of(rail, RailBar.OpenWidth);
        }

        private static void CheckSettled343(string what, MainForm form, RailBar rail, PageFader cover, int width, int railWidth, bool pinned)
        {
            Equal(railWidth, rail.Width, what + ": a barra não parou na largura certa");
            Equal(width, form.Width, what + ": a janela não ficou da largura certa");
            Assert(!cover.Visible && !cover.Holding, what + ": a foto do conteúdo ficou na tela");
            Assert(ArtAnchored343(form, rail), what + ": o fundo não ficou preso ao conteúdo");
            Assert(!rail.Sliding, what + ": a barra continuou desenhando como se deslizasse");
            Equal(pinned, form.Bar.HideTitle, what + ": o nome na barra de título");
            Equal(pinned, rail.Expanded && !rail.IsOpen, what + ": a barra não ficou como o modo pede");
        }

        private static MainForm RailForm343(out RailBar rail, out PageFader cover)
        {
            var s = new Settings { BackgroundMode = "gradient" };   // an art background: the backdrop is made and must stay still
            Assert(s.Save(), "não consegui gravar o settings de teste");
            var form = new MainForm();
            form.Opacity = 0;
            form.Show();
            PumpFor(200);
            var wa = Screen.FromControl(form).WorkingArea;
            form.Location = new Point(wa.Left + 400, wa.Top + 40);   // room to grow on the left
            PumpFor(50);
            rail = FormField<RailBar>(form, "rail");
            cover = FormField<PageFader>(form, "cover");
            return form;
        }

        private static void TestRailSlide343()
        {
            ResetFormState();
            Motion.Enabled = true;
            try
            {
                RailBar rail;
                PageFader cover;
                using (var form = RailForm343(out rail, out cover))
                {
                    var core = FormField<Control>(form, "pnlMain");
                    int coreX = core.PointToScreen(Point.Empty).X;
                    var start = form.Bounds;
                    int closed = rail.Width, open = Dp.Of(rail, RailBar.OpenWidth);
                    using (var watch = WatchRail343(form, cover))
                        foreach (bool pin in new[] { true, false })
                        {
                            // Where the backdrop keeps its size (the end of pinning,
                            // the start of unpinning) the picture that slides is
                            // exactly what the real controls show there: nothing
                            // jumps when one takes over from the other.
                            var at = new Point(core.Left - form.Bar.Left, core.Top - form.Bar.Height);
                            Bitmap before = pin ? null : Shot343(core);
                            try
                            {
                                watch.Reset();
                                rail.SimulatePin();
                                Assert(PumpUntil(delegate { return !FormTween(form, "_railSlide").Running; }, 2000), "o deslize não terminou");
                                string what = pin ? "fixar" : "recolher";
                                CheckSlide343(what, watch, pin, coreX, closed, open);
                                Equal(coreX, core.PointToScreen(Point.Empty).X, what + " tirou o miolo do lugar");
                                CheckSettled343(what, form, rail, cover, pin ? start.Width + (open - closed) : start.Width, pin ? open : closed, pin);
                                Assert(watch.Held != null, what + ": nenhuma foto do conteúdo deslizou");
                                string diff;
                                if (pin)
                                    using (var after = Shot343(core))
                                        diff = DiffRegion343(watch.Held, new Point(core.Left - form.Bar.Left, core.Top - form.Bar.Height), after, "fixar");
                                else diff = DiffRegion343(watch.Held, at, before, "recolher");
                                Assert(diff == null, pin ? "fixar: o miolo de verdade não é a foto que deslizou (pula no fim): " + diff
                                                         : "recolher: a foto que desliza não é o miolo de antes (pula no começo): " + diff);
                            }
                            finally { if (before != null) before.Dispose(); }
                        }
                    Equal(start, form.Bounds, "fixar e recolher não devolveram a janela ao lugar");
                    form.RailSlideStepForTests = null;
                    form.Hide();
                }
            }
            finally { Motion.Enabled = false; ResetFormState(); }
        }

        private static void TestRailSlideEdges343()
        {
            ResetFormState();
            Motion.Enabled = true;
            try
            {
                RailBar rail;
                PageFader cover;
                using (var form = RailForm343(out rail, out cover))
                {
                    var core = FormField<Control>(form, "pnlMain");
                    int coreX = core.PointToScreen(Point.Empty).X;
                    var start = form.Bounds;
                    int closed = rail.Width, open = Dp.Of(rail, RailBar.OpenWidth);
                    var watch = WatchRail343(form, cover);
                    var steps = watch.Steps;

                    // The usual way: the rail opens over the content, then
                    // "Manter aberta". It slides left at its open width.
                    rail.PointerInside = delegate { return true; };
                    rail.SimulateEnter();
                    rail.FireOpenTimer();
                    Assert(PumpUntil(delegate { return !FormTween(form, "_railTween").Running; }, 1500), "a barra não terminou de abrir por cima");
                    Equal(open, rail.Width, "a barra não abriu por cima");
                    watch.Reset();
                    rail.SimulatePin();
                    Assert(PumpUntil(delegate { return !FormTween(form, "_railSlide").Running; }, 2000), "o deslize a partir da barra aberta não terminou");
                    Assert(steps.Count >= 3, "fixar com a barra aberta não deslizou");
                    foreach (var st in steps)
                    {
                        Equal(open, st.Rail, "fixar com a barra aberta encolheu a barra no caminho");
                        Assert(Math.Abs(st.Content - coreX) <= 1, "fixar com a barra aberta: o miolo andou na tela");
                        Assert(st.SameTitle, "fixar com a barra aberta: a barra de título mudou no caminho");
                    }
                    CheckStart343("fixar com a barra aberta", watch);
                    CheckSettled343("fixar com a barra aberta", form, rail, cover, start.Width + (open - closed), open, true);
                    rail.PointerInside = delegate { return false; };

                    // From the Janela page: the content that stays still is the page.
                    GoTo(form, "janela");
                    PumpFor(50);
                    var pages = FormField<Control>(form, "pnlPages");
                    int pageX = pages.PointToScreen(Point.Empty).X;
                    var page = (WindowPage)FormField<Dictionary<string, PageBase>>(form, "_pages")["janela"];
                    var railChoice = (Segmented)typeof(WindowPage).GetField("_rail", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(page);
                    int pageWide = form.Width;
                    foreach (int choice in new[] { 2, 1 })   // Só ícones (unpins), then Sempre aberta
                    {
                        watch.Reset();
                        railChoice.SelectedIndex = choice;
                        Assert(PumpUntil(delegate { return !FormTween(form, "_railSlide").Running; }, 2000), "o deslize pela página Janela não terminou");
                        string what = choice == 2 ? "Só ícones pela página" : "Sempre aberta pela página";
                        CheckSlide343(what, watch, choice == 1, pageX, closed, open);
                        Equal(pageX, pages.PointToScreen(Point.Empty).X, what + " tirou a página do lugar");
                        CheckSettled343(what, form, rail, cover, choice == 1 ? pageWide : pageWide - (open - closed), choice == 1 ? open : closed, choice == 1);
                    }

                    // A page chosen in the middle of the slide: everything put
                    // away, the window as the mode says.
                    watch.Reset();
                    railChoice.SelectedIndex = 0;   // Ao passar o mouse: unpins, slides
                    Assert(FormTween(form, "_railSlide").Running, "a troca pela página não começou a deslizar");
                    GoTo(form, "controle");
                    Assert(!FormTween(form, "_railSlide").Running, "trocar de página não parou o deslize");
                    PumpFor(80);
                    CheckSettled343("página trocada no meio", form, rail, cover, start.Width, closed, false);
                    Equal(coreX, core.PointToScreen(Point.Empty).X, "página trocada no meio: o miolo fora do lugar");

                    // Windows' animations off: at once, no step, same end.
                    Motion.Enabled = false;
                    watch.Reset();
                    rail.SimulatePin();
                    Equal(0, steps.Count, "sem as animações do Windows, fixar deslizou");
                    CheckSettled343("fixar sem animação", form, rail, cover, start.Width + (open - closed), open, true);
                    rail.SimulatePin();
                    CheckSettled343("recolher sem animação", form, rail, cover, start.Width, closed, false);
                    Equal(start, form.Bounds, "sem animação, fixar e recolher não devolveram a janela ao lugar");

                    // Two clicks at once: the second starts where the first ends.
                    Motion.Enabled = true;
                    rail.SimulatePin();
                    rail.SimulatePin();
                    Assert(PumpUntil(delegate { return !FormTween(form, "_railSlide").Running; }, 2000), "dois cliques seguidos não terminaram");
                    CheckSettled343("dois cliques seguidos", form, rail, cover, start.Width, closed, false);
                    Equal(start, form.Bounds, "dois cliques seguidos não devolveram a janela ao lugar");

                    // The drawer opened in the middle: the rail's slide ends
                    // first (one slide of the window at a time), then the
                    // drawer's, and both end in place.
                    rail.SimulatePin();
                    Assert(FormTween(form, "_railSlide").Running, "fixar não começou a deslizar");
                    InvokeForm(form, "SetDrawer", new[] { typeof(bool) }, true);
                    Assert(!FormTween(form, "_railSlide").Running, "abrir a gaveta não terminou o deslize da barra");
                    Assert(!cover.Holding && !cover.Visible && ArtAnchored343(form, rail) && !rail.Sliding, "abrir a gaveta no meio deixou o deslize pela metade");
                    Assert(PumpUntil(delegate { return !FormTween(form, "_windowTween").Running; }, 2000), "a gaveta não terminou de abrir");
                    Equal(coreX, core.PointToScreen(Point.Empty).X, "gaveta aberta no meio do deslize: o miolo fora do lugar");
                    Equal(open, rail.Width, "gaveta aberta no meio do deslize: a barra não ficou fixada");
                    InvokeForm(form, "SetDrawer", new[] { typeof(bool) }, false);
                    Assert(PumpUntil(delegate { return !FormTween(form, "_windowTween").Running; }, 2000), "a gaveta não terminou de fechar");
                    CheckSettled343("gaveta aberta e fechada", form, rail, cover, start.Width + (open - closed), open, true);

                    // Becoming the strip in the middle: everything put away first.
                    rail.SimulatePin();   // unpins, slides
                    Assert(FormTween(form, "_railSlide").Running, "recolher não começou a deslizar");
                    InvokeForm(form, "EnterCompact", new Type[0]);
                    Assert(!FormTween(form, "_railSlide").Running, "virar a faixa não terminou o deslize");
                    Assert(!cover.Holding && !cover.Visible && form.ArtOffsetForTests == 0 && !rail.Sliding, "virar a faixa no meio deixou o deslize pela metade");   // the strip lays its picture over itself
                    InvokeForm(form, "ExitCompact", new Type[0]);
                    form.Opacity = 0;   // the strip and its way back set the window's own transparencies
                    PumpFor(100);
                    CheckSettled343("faixa no meio do deslize", form, rail, cover, start.Width, closed, false);
                    Equal(start, form.Bounds, "faixa no meio do deslize: a janela fora do lugar");

                    // At the left edge of the screen: the window cannot grow
                    // left, so the content moves right with the rail's edge,
                    // and comes back when unpinned.
                    var wa = Screen.FromControl(form).WorkingArea;
                    form.Location = new Point(wa.Left + 20, start.Y);
                    PumpFor(50);
                    var edgeStart = form.Bounds;
                    int edgeCore = core.PointToScreen(Point.Empty).X;
                    foreach (bool pin in new[] { true, false })
                    {
                        watch.Reset();
                        rail.SimulatePin();
                        Assert(PumpUntil(delegate { return !FormTween(form, "_railSlide").Running; }, 2000), "na borda da tela, o deslize não terminou");
                        string what = pin ? "fixar na borda da tela" : "recolher na borda da tela";
                        Assert(steps.Count >= 3, what + " não deslizou (" + steps.Count + " passos)");
                        for (int i = 0; i < steps.Count; i++)
                        {
                            Assert(steps[i].Left >= wa.Left, what + ": a janela saiu da tela no passo " + i);
                            Equal(steps[i].Content - open, steps[i].Backdrop, what + ": o fundo saiu de junto do conteúdo no passo " + i);
                            Equal(steps[i].Left + steps[i].Rail, steps[i].Content, what + ": o conteúdo não acompanhou a borda da barra no passo " + i);
                            if (i > 0) Assert(pin ? steps[i].Content >= steps[i - 1].Content : steps[i].Content <= steps[i - 1].Content,
                                              what + ": o conteúdo voltou atrás no passo " + i);
                        }
                        CheckSettled343(what, form, rail, cover, pin ? edgeStart.Width + (open - closed) : edgeStart.Width, pin ? open : closed, pin);
                        CheckStart343(what, watch);
                        if (pin)
                        {
                            Equal(wa.Left, form.Left, what + ": a janela não encostou na borda");
                            Equal(wa.Left + open, core.PointToScreen(Point.Empty).X - (edgeCore - edgeStart.Left - closed), what + ": o miolo não ficou ao lado da barra");
                        }
                    }
                    Equal(edgeStart, form.Bounds, "na borda da tela, fixar e recolher não devolveram a janela ao lugar");
                    Equal(edgeCore, core.PointToScreen(Point.Empty).X, "na borda da tela, o miolo não voltou ao lugar");

                    form.RailSlideStepForTests = null;
                    watch.Dispose();
                    form.Hide();
                }
            }
            finally { Motion.Enabled = false; ResetFormState(); }
        }
    }
}
