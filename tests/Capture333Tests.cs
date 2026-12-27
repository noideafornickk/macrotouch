using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.3.3 (Estudo 21): the capture in two steps (the cut, then the clicks),
    // the reaction's window with the two ways to change its picture (and where
    // the picture came from, said right), and the questions in their new box.
    internal static partial class RegressionTests
    {
        // A click (press and release in place) or a drag, as the mouse does it.
        private static void MouseOn333(Control c, Point from, Point to)
        {
            Func<Point, IntPtr> lp = delegate(Point p) { return (IntPtr)((p.Y << 16) | (p.X & 0xFFFF)); };
            SendMessage(c.Handle, 0x0201 /* WM_LBUTTONDOWN */, (IntPtr)1, lp(from));
            if (from != to)
            {
                SendMessage(c.Handle, 0x0200 /* WM_MOUSEMOVE */, (IntPtr)1, lp(new Point((from.X + to.X) / 2, (from.Y + to.Y) / 2)));
                SendMessage(c.Handle, 0x0200, (IntPtr)1, lp(to));
            }
            SendMessage(c.Handle, 0x0202 /* WM_LBUTTONUP */, IntPtr.Zero, lp(to));
        }

        // One capture over a 640 × 360 game; `step` runs every 30 ms with the
        // bar and its frozen picture (null while it waits) until it says it is
        // done, or 8 s pass (the bar closes then: a test never waits for a person).
        private static CaptureResult RunCapture333(CaptureRequest req, IGameView view, Func<CaptureBar, FreezeView, bool> step)
        {
            var s = new Settings();
            var t = Theme.Resolve(s);
            Func<Rectangle> area = delegate { return new Rectangle(0, 0, 640, 360); };
            var clock = Stopwatch.StartNew();
            bool done = false;
            var timer = new System.Windows.Forms.Timer { Interval = 30 };
            timer.Tick += delegate
            {
                var bar = CaptureSession.Active;
                if (bar == null || !bar.IsHandleCreated || done) return;
                if (clock.ElapsedMilliseconds > 8000) { done = true; bar.Close(); return; }
                var freeze = (FreezeView)typeof(CaptureBar).GetField("_freeze", Hidden).GetValue(bar);
                timer.Stop();
                try { done = step(bar, freeze); }
                catch (Exception ex) { done = true; bar.Close(); throw new Exception("o passo do teste falhou: " + ex.Message, ex); }
                finally { if (!done) timer.Start(); }
                // Done without Salvar (a step that only looks): the bar closes, cancelled.
                if (done && CaptureSession.Active == bar && !bar.IsDisposed) bar.Close();
            };
            timer.Start();
            try { return CaptureSession.Run(t, s, req, view, area, null); }
            finally { timer.Stop(); timer.Dispose(); }
        }

        // The cut alone, then the clicks alone (D2): a click on the picture
        // while the cut is made is no point to click; Próximo only with a cut
        // that serves; in the clicks the cut stays put; back to the cut, the
        // points stay, dimmed.
        private static void TestCaptureTwoSteps()
        {
            var frame = Backdrop(640, 360, 31);
            Paste(frame, Sticker(70, 34, 5), new Point(200, 120));
            Paste(frame, new Pixels(80, 60), new Point(420, 250));   // flat: a cut there is smooth
            var problems = new List<string>();
            Action<bool, string> check = delegate(bool ok, string what) { if (!ok) problems.Add(what); };
            var req = new CaptureRequest { Title = "Teste · Reação 1", What = "a tela", WantClicks = true, MaxClicks = 20, NeedClicks = true, Frozen = frame };
            var res = RunCapture333(req, new ScriptedView(frame), delegate(CaptureBar bar, FreezeView fz)
            {
                if (fz == null) return false;
                check(bar.StageName == "Cut", "a imagem entregue não começou no recorte: " + bar.StageName);
                check(string.Join(",", bar.StepsShown) == "Recortar,Clicar" && bar.StepOn == 0, "os passos da imagem entregue: " + string.Join(",", bar.StepsShown) + " em " + bar.StepOn);
                check(fz.AllowsCut && !fz.AllowsClicks, "no passo do recorte, a imagem aceitou cliques");
                check(fz.FrozenTagShown, "o aviso de imagem congelada não apareceu (a prova abaixo não provaria nada)");
                SendMessage(fz.Handle, 0x0200 /* WM_MOUSEMOVE */, IntPtr.Zero, (IntPtr)((24 << 16) | 30));
                check(!fz.FrozenTagShown, "com o mouse em cima, o aviso de imagem congelada continuou cobrindo o canto do jogo");
                SendMessage(fz.Handle, 0x0200, IntPtr.Zero, (IntPtr)((300 << 16) | 300));
                check(fz.FrozenTagShown, "longe do mouse, o aviso de imagem congelada não voltou");
                MouseOn333(fz, new Point(100, 100), new Point(100, 100));
                check(fz.Clicks.Count == 0, "um clique solto no passo do recorte virou ponto de clique");
                check(!bar.CanNext, "Próximo ficou ativo sem recorte");
                MouseOn333(fz, new Point(425, 255), new Point(495, 305));
                check(!fz.Cut.IsEmpty, "arrastar não fez o recorte");
                check(!bar.CanNext, "Próximo ficou ativo com um recorte liso");
                check(bar.HintText.Contains("liso"), "o recorte liso não disse por quê: " + bar.HintText);
                fz.Set(new Rectangle(200, 120, 70, 34), new List<Point>());
                check(bar.CanNext && !bar.CanSave, "com um bom recorte, Próximo não ficou ativo (ou Salvar apareceu antes dos cliques)");
                check(bar.HintText.Contains("Tem detalhe"), "o bom recorte não disse que serve: " + bar.HintText);
                bar.Next();
                check(bar.StageName == "Clicks" && bar.StepOn == 1, "Próximo não levou aos cliques: " + bar.StageName);
                check(!fz.AllowsCut && fz.AllowsClicks, "no passo dos cliques, a imagem ainda aceitou recorte");
                check(!bar.CanSave, "Salvar ficou ativo sem clique, com o clique exigido");
                MouseOn333(fz, new Point(420, 200), new Point(470, 240));
                check(fz.Cut == new Rectangle(200, 120, 70, 34), "arrastar no passo dos cliques mexeu no recorte: " + fz.Cut);
                MouseOn333(fz, new Point(300, 210), new Point(300, 210));
                check(fz.Clicks.Count == 1, "clicar na imagem não marcou o ponto: " + fz.Clicks.Count);
                check(bar.CanSave, "com um clique, Salvar não ficou ativo");
                bar.BackToCut();
                check(bar.StageName == "Cut" && fz.Clicks.Count == 1 && fz.ClicksDimmed, "← Recorte perdeu o clique ou não o deixou esmaecido");
                bar.Next();
                CallHidden(bar, "Save");
                return true;
            });
            Assert(problems.Count == 0, string.Join(" | ", problems.ToArray()));
            Assert(res != null, "a captura em dois passos não salvou");
            Equal(new Rectangle(200, 120, 70, 34), res.Cut, "o recorte salvo");
            Equal(1, res.Clicks.Count, "os cliques salvos");
        }

        // The other captures: live again (the picture of now while it waits,
        // the three steps, the cut of before kept beside a new one, Congelar
        // de novo), the clicks alone (the rehearsal's adjustment), a picture
        // with no clicks, and a step's button (the click in the middle of it).
        private static void TestCaptureVariants()
        {
            var frame = Backdrop(640, 360, 31);
            Paste(frame, Sticker(70, 34, 5), new Point(200, 120));
            Paste(frame, new Pixels(80, 60), new Point(420, 250));
            var view = new ScriptedView(frame);
            var key = new Hotkey(Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT, Keys.F10);
            var problems = new List<string>();
            Action<bool, string> check = delegate(bool ok, string what) { if (!ok) problems.Add(what); };

            // Live, again.
            var before = new Rectangle(200, 120, 70, 34);
            var live = new CaptureRequest
            {
                Title = "Capturar no jogo · Reação 1", Owner = "Reação 1", Purpose = "imagem nova, do jogo", What = "a tela de Reação 1",
                Key = key, WantClicks = true, MaxClicks = 20, NeedClicks = true, Current = frame.Crop(before),
                StartCut = before, StartClicks = new List<Point> { new Point(230, 137) }
            };
            int phase = 0;
            var res = RunCapture333(live, view, delegate(CaptureBar bar, FreezeView fz)
            {
                if (phase == 0)
                {
                    check(bar.StageName == "Wait", "a captura ao vivo não começou esperando: " + bar.StageName);
                    check(string.Join(",", bar.StepsShown) == "Congelar,Recortar,Clicar" && bar.StepOn == 0, "os passos da captura ao vivo: " + string.Join(",", bar.StepsShown));
                    check(bar.GrabCaption == "Congelar agora", "o botão de congelar: " + bar.GrabCaption);
                    check(bar.HintText.Contains("Deixe a tela de Reação 1 aparecer no jogo"), "o que fazer, esperando: " + bar.HintText);
                    check(bar.ThumbHasPicture, "esperando, a barra não mostrou a imagem de agora");
                    phase = 1;
                    bar.Freeze();
                    return false;
                }
                if (phase == 1)
                {
                    if (fz == null) return false;   // the picture comes off the window's thread
                    check(bar.StageName == "Cut" && bar.StepOn == 1, "congelada, a barra não foi ao recorte");
                    check(fz.Reference == before, "o recorte de antes não ficou de referência: " + fz.Reference);
                    check(fz.Cut == before && fz.Clicks.Count == 1 && fz.ClicksDimmed, "o recorte e o clique de antes não vieram (o clique esmaecido)");
                    check(bar.CancelHint == key.Display(), "congelada, o Cancelar não disse que a tecla cancela: " + bar.CancelHint);
                    fz.Set(new Rectangle(180, 100, 120, 70), new List<Point>(fz.Clicks));
                    check(fz.Reference == before && fz.Cut != fz.Reference, "um recorte novo apagou o de antes");
                    phase = 2;
                    CallHidden(bar, "Unfreeze");
                    return false;
                }
                if (phase == 2)
                {
                    check(fz == null && bar.StageName == "Wait" && bar.ThumbHasPicture, "Congelar de novo não voltou a esperar, com a imagem de agora");
                    phase = 3;
                    bar.Freeze();
                    return false;
                }
                if (fz == null) return false;
                bar.Next();
                CallHidden(bar, "Save");
                return true;
            });
            Assert(res != null && res.Clicks.Count == 1 && res.Cut == before, "a captura ao vivo de novo não salvou o recorte e o clique de antes");

            // The clicks alone: straight to them, one step (no steps shown), the cut not judged.
            var adjust = new CaptureRequest
            {
                Title = "Ajustar o clique · Recompensa", Owner = "Recompensa", Purpose = "ajustar o clique", What = "a tela",
                WantClicks = true, MaxClicks = 20, NeedClicks = true, ClicksOnly = true, Frozen = frame,
                StartCut = new Rectangle(425, 255, 60, 40), StartClicks = new List<Point>()
            };
            res = RunCapture333(adjust, view, delegate(CaptureBar bar, FreezeView fz)
            {
                if (fz == null) return false;
                check(bar.StageName == "Clicks" && bar.StepsShown.Count == 0, "o ajuste do clique não foi direto aos cliques: " + bar.StageName + " " + string.Join(",", bar.StepsShown));
                check(!fz.AllowsCut && fz.AllowsClicks, "no ajuste do clique, a imagem aceitou recorte");
                MouseOn333(fz, new Point(300, 200), new Point(300, 200));
                check(bar.CanSave, "com um clique, o ajuste não deixou salvar (o recorte do ensaio foi julgado?)");
                CallHidden(bar, "Save");
                return true;
            });
            Assert(res != null && res.Clicks.Count == 1, "o ajuste do clique não salvou o clique");

            // A picture with no clicks: two steps, Salvar from the cut.
            var more = new CaptureRequest { Title = "Mais uma imagem · Reação 1", What = "a tela de Reação 1" };
            phase = 0;
            res = RunCapture333(more, view, delegate(CaptureBar bar, FreezeView fz)
            {
                if (phase == 0)
                {
                    check(string.Join(",", bar.StepsShown) == "Congelar,Recortar", "os passos de uma imagem sem clique: " + string.Join(",", bar.StepsShown));
                    check(!bar.ThumbHasPicture, "sem imagem de agora, a barra mostrou uma");
                    phase = 1;
                    bar.Freeze();
                    return false;
                }
                if (fz == null) return false;
                fz.Set(new Rectangle(200, 120, 70, 34), null);
                check(bar.CanSave && !bar.CanNext, "sem clique, Salvar não ficou no passo do recorte");
                CallHidden(bar, "Save");
                return true;
            });
            Assert(res != null && res.Clicks.Count == 0 && res.Cut == new Rectangle(200, 120, 70, 34), "a imagem sem clique não salvou só o recorte");

            // A step's button: the click comes in the middle of the cut, stays inside it.
            var button = new CaptureRequest
            {
                Title = "Capturar o botão · Passo 2", Owner = "Passo 2", What = "o botão", Looker = "o passo",
                WantClicks = true, MaxClicks = 1, ClickInsideCut = true, NeedClicks = true, Frozen = frame
            };
            res = RunCapture333(button, view, delegate(CaptureBar bar, FreezeView fz)
            {
                if (fz == null) return false;
                check(bar.HintText.Contains("em volta do botão"), "o que fazer com o botão: " + bar.HintText);
                fz.Set(new Rectangle(200, 120, 70, 34), new List<Point>());
                check(bar.HintText.Contains("o passo vai procurar"), "o botão não disse quem procura: " + bar.HintText);
                bar.Next();
                check(fz.Clicks.Count == 1 && fz.Clicks[0] == new Point(235, 137), "o clique do botão não veio no meio: " + (fz.Clicks.Count > 0 ? fz.Clicks[0].ToString() : "nenhum"));
                MouseOn333(fz, new Point(100, 100), new Point(100, 100));
                check(fz.Clicks.Count == 1 && fz.Clicks[0] == new Point(235, 137), "um clique fora do botão mudou o ponto");
                MouseOn333(fz, new Point(210, 125), new Point(210, 125));
                check(fz.Clicks.Count == 1 && fz.Clicks[0] == new Point(210, 125), "um clique dentro do botão não mudou o ponto");
                CallHidden(bar, "Save");
                return true;
            });
            Assert(res != null && res.Clicks.Count == 1 && res.Clicks[0] == new Point(210, 125), "o botão não salvou o ponto escolhido");
            Assert(problems.Count == 0, string.Join(" | ", problems.ToArray()));
        }

        // The reaction's window (D1, D5): both ways to change the picture, the
        // photo it came from, and, after Capturar no jogo, no photo of the
        // recording any more (3.3.2 kept "foto de 1:14", and the card drew the
        // new cut on that old photo). Escolher na gravação takes a copy and
        // brings back what is chosen; only OK keeps it.
        private static void TestReactionFormSourceAndPick()
        {
            var settings = new Settings();
            var theme = Theme.Resolve(settings);
            var frame = Backdrop(640, 360, 3);
            var sticker = Sticker(70, 34, 4);
            Paste(frame, sticker, new Point(200, 120));
            var macros = new List<LibraryEntry>();
            CaptureRequest asked = null;
            CaptureFunc capture = delegate(CaptureRequest req, out string why)
            {
                why = null;
                asked = req;
                return new CaptureResult { Frame = frame, Cut = new Rectangle(190, 110, 90, 54), Clicks = new List<Point> { new Point(240, 140) } };
            };
            ViewFunc viewOf = delegate(out string why) { why = null; return new ScriptedView(frame); };
            Func<Reaction> fromRecording = delegate
            {
                var r = new Reaction { Name = "Recompensa", Act = "clicks", SourceRecording = "20260925-061000-a1b2", SourceMs = 74000 };
                r.Images.Add(ImageOfSticker(sticker, new Point(200, 120), new Size(640, 360)));
                r.Clicks.Add(new ReactionClick { X = 235, Y = 137, DelayAfterMs = 800 });
                r.ClickRefW = 640;
                r.ClickRefH = 360;
                r.MarkChecked(true, "conferida");
                return r;
            };
            Reaction given = null;
            var extras = new ReactionFormExtras
            {
                FlowName = "Farm", MainName = "Enel", HasRecording = true,
                Photo = delegate(Reaction x) { return x.SourceMs == 74000 ? frame : null; },
                Pick = delegate(Reaction working, IWin32Window owner, out string why)
                {
                    why = null;
                    given = working;
                    string w;
                    var image = ReactionForm.ImageFrom(frame, new Rectangle(195, 115, 80, 44), out w);
                    var p = new ReactionPick { Image = image, SourceRecording = "20260925-061000-a1b2", SourceMs = 76000, Photo = frame, ClickRefW = 640, ClickRefH = 360 };
                    p.Clicks.Add(new ReactionClick { X = 236, Y = 138, DelayAfterMs = 800 });
                    return p;
                }
            };
            Func<ReactionForm, string, Control> part = delegate(ReactionForm f, string name) { return PageField<Control>(f, name); };

            using (var f = new ReactionForm(theme, settings, 1, fromRecording(), macros, capture, viewOf, extras))
            {
                f.Opacity = 0;
                f.Show();
                Application.DoEvents();
                CheckLayout(f, "reação da gravação, com as duas maneiras");
                Assert(f.PreviewFromRecording, "a janela não mostrou a foto da gravação em volta do recorte");
                Equal("1:14 da rodada", f.PreviewTag, "a janela não disse de que foto da gravação a imagem veio");
                double box = f.PreviewSize.Width / (double)f.PreviewSize.Height;
                Assert(Math.Abs(f.PreviewAspect - box) < 0.05, "a foto da gravação saiu no formato errado (" + f.PreviewAspect.ToString("0.00") + " numa caixa de " + box.ToString("0.00") + ")");
                Assert(f.PickShown && part(f, "_pick").Visible, "com gravação, Escolher na gravação não apareceu");
                StringContains(f.MarkText, "conferida", "a marca de conferida");
                // Grown at the bottom edge of the screen (the note of what changed), it stays on it.
                var wa = Screen.FromControl(f).WorkingArea;
                f.Top = wa.Bottom - f.Height;
                int before = f.Height;
                // Capturar no jogo.
                ClickControl(part(f, "_grab"));
                Assert(f.Height > before, "a nota do que mudou não fez a janela crescer (a prova não provaria nada)");
                Assert(f.Bottom <= wa.Bottom, "a janela da reação cresceu para baixo da borda da tela");
                Assert(asked != null && asked.Current != null && asked.StartCut == new Rectangle(200, 120, 70, 34), "a captura não levou a imagem de agora e o recorte de antes");
                Equal("Recompensa", asked.Owner, "a barra não disse de quem é a captura");
                Assert(!f.PreviewFromRecording, "capturada no jogo, a janela continuou mostrando a foto da gravação");
                Equal("capturada no jogo · agora", f.PreviewTag, "a janela não disse que a imagem veio do jogo agora");
                StringContains(f.ChangeNote, "do jogo, agora", "a janela não disse o que mudou");
                StringContains(f.ChangeNote, "Aplicar guarda", "a janela não disse que nada foi gravado ainda");
                StringContains(f.MarkText, "a imagem mudou", "a marca não disse que a imagem mudou");
                CheckLayout(f, "reação com a imagem nova do jogo");
                ClickControl(part(f, "_ok"));
                var res = f.Result;
                Assert(res != null, "OK não devolveu a reação");
                Equal("", res.SourceRecording ?? "", "a imagem do jogo ficou dizendo que veio da gravação");
                Equal(-1, res.SourceMs, "a imagem do jogo ficou com o instante da gravação");
                Equal(190, res.Images[0].X, "a imagem do jogo não ficou");
                Assert(!res.IsChecked, "a imagem nova ficou com a marca de conferida da antiga");
            }

            // Escolher na gravação: a copy goes, what is chosen comes back.
            using (var f = new ReactionForm(theme, settings, 1, fromRecording(), macros, capture, viewOf, extras))
            {
                f.Opacity = 0;
                f.Show();
                Application.DoEvents();
                ClickControl(part(f, "_pick"));
                Assert(given != null && given.Images.Count == 1 && given.Images[0].X == 200 && given.Clicks.Count == 1,
                       "a gravação não recebeu a cópia da reação, com o recorte e o clique");
                Assert(f.PreviewFromRecording, "escolhida na gravação, a janela não mostrou a foto");
                Equal("1:16 da rodada", f.PreviewTag, "a janela não disse a foto nova");
                StringContains(f.ChangeNote, "da foto de 1:16 da gravação", "a janela não disse de onde veio a imagem nova");
                ClickControl(part(f, "_ok"));
                var res = f.Result;
                Assert(res != null, "OK não devolveu a reação escolhida");
                Equal(76000, res.SourceMs, "a foto escolhida não ficou");
                Equal(195, res.Images[0].X, "a imagem escolhida não ficou");
                Assert(res.Clicks.Count == 1 && res.Clicks[0].X == 236, "o clique escolhido não ficou");
            }

            // Cancelar after choosing: nothing is kept.
            using (var f = new ReactionForm(theme, settings, 1, fromRecording(), macros, capture, viewOf, extras))
            {
                f.Opacity = 0;
                f.Show();
                Application.DoEvents();
                ClickControl(part(f, "_pick"));
                ClickControl(part(f, "_cancel"));
                Assert(f.Result == null, "Cancelar guardou a imagem escolhida na gravação");
            }

            // No recording: only Capturar no jogo, and why.
            using (var f = new ReactionForm(theme, settings, 1, fromRecording(), macros, capture, viewOf, new ReactionFormExtras { FlowName = "Farm" }))
            {
                f.Opacity = 0;
                f.Show();
                Application.DoEvents();
                Assert(!f.PickShown && !part(f, "_pick").Visible, "sem gravação, Escolher na gravação apareceu");
                StringContains(((TextLabel)part(f, "_images")).Text, "não tem gravação", "sem gravação, a janela não disse por quê");
                CheckLayout(f, "reação sem gravação");
            }
        }

        // The new box of the questions (D4): the question as the title, the
        // object apart, the marked words without their marks, the icon by what
        // the buttons do; and the Library asks with Cancelar first.
        private static void TestQuestionBox333()
        {
            var settings = new Settings();
            var theme = Theme.Resolve(settings);
            var spec = new ChoiceSpec
            {
                Context = "Fluxos", Title = "Mandar para a Lixeira?", ObjectName = "Farm com eventos", ObjectIcon = Icons.Flow,
                Message = "Ele vai para a pasta **Fluxos\\Lixeira**. **Não tem volta.**",
                Buttons = new[] { "Cancelar", "Mandar para a Lixeira" }, Roles = new[] { ButtonRole.Neutral, ButtonRole.Danger }, ButtonIcons = new[] { "", Icons.Trash }
            };
            using (var box = new ChoiceForm(theme, settings, spec))
            {
                box.Opacity = 0;
                box.Show();
                Application.DoEvents();
                CheckLayout(box, "pergunta nova, com o nome à parte");
                var all = new List<string>();
                IconBadge badge = null;
                foreach (var c in Tree(box))
                {
                    var t = c as TextLabel;
                    if (t != null) all.Add(t.Text);
                    var b = c as IconBadge;
                    if (b != null) badge = b;
                }
                string joined = string.Join(" | ", all.ToArray());
                StringContains(joined, "Mandar para a Lixeira?", "a pergunta não virou o título");
                StringContains(joined, "Farm com eventos", "o nome não apareceu à parte");
                StringContains(joined, "Ele vai para a pasta Fluxos\\Lixeira. Não tem volta.", "o texto não chegou inteiro, sem as marcas");
                Assert(!joined.Contains("**"), "as marcas de negrito apareceram no texto: " + joined);
                Assert(badge != null && badge.Icon == Icons.Trash && badge.Danger, "a pergunta que manda para a Lixeira não ganhou a lixeira vermelha");
                Equal("Cancelar", ((IconButton)box.ActiveControl).Caption, "a pergunta não abriu no Cancelar");
                Equal("Mandar para a Lixeira?", box.Text, "o título da janela");
            }
            // The icon by the buttons, when none is given.
            Func<string[], ButtonRole[], string> iconOf = delegate(string[] buttons, ButtonRole[] roles)
            {
                using (var box = new ChoiceForm(theme, settings, "Pergunta", "Texto.", buttons, roles, null, null))
                    foreach (Control c in box.Controls) { var b = c as IconBadge; if (b != null) return b.Icon; }
                return null;
            };
            Equal(Icons.Warning, iconOf(new[] { "Voltar", "Descartar", "Salvar" }, new[] { ButtonRole.Ghost, ButtonRole.DangerOutline, ButtonRole.Accent }), "o ícone de Descartar");
            Equal(Icons.Trash, iconOf(new[] { "Cancelar", "Apagar todas" }, new[] { ButtonRole.Neutral, ButtonRole.Danger }), "o ícone de Apagar");
            Equal(Icons.Help, iconOf(new[] { "Cancelar", "Ajustar e rodar" }, new[] { ButtonRole.Ghost, ButtonRole.Accent }), "o ícone de uma pergunta comum");
            Equal(Icons.Info, iconOf(new[] { "OK" }, new[] { ButtonRole.Accent }), "o ícone de um aviso");

            // What Esc does, said only when it is true.
            Func<string[], string> escOf = delegate(string[] buttons)
            {
                using (var box = new ChoiceForm(theme, settings, "Pergunta", "Texto.", buttons, null, null, null))
                    foreach (var c in Tree(box)) { var t = c as TextLabel; if (t != null && t.Text.StartsWith("Esc")) return t.Text; }
                return "";
            };
            Equal("Esc cancela", escOf(new[] { "Cancelar", "Apagar" }), "com Cancelar, a pergunta não disse que Esc cancela");
            Equal("Esc fecha", escOf(new[] { "OK" }), "um aviso não disse que Esc fecha");
            Equal("", escOf(new[] { "Salvar como cópia", "Salvar nos dois" }), "sem Cancelar (Esc escolhe um lado), a pergunta prometeu que Esc cancela");
            // Line breaks kept, a word longer than the line broken, bold without marks.
            using (var rich = new RichLabel { Font = Fonts.Body })
            {
                rich.SetMarkup("Achei a cópia 3.2.1.\n\nTambém achei:\n• a 3.1\n• a **2.9.16**");
                Equal(5, rich.LinesFor(2000), "as quebras de linha da pergunta sumiram");
                StringContains(rich.Text, "\n• a 2.9.16", "o texto da pergunta perdeu a quebra ou ficou com as marcas");
                rich.SetMarkup("Essa pasta não tem macros: C:\\Users\\Alguem\\Documents\\Uma\\Pasta\\Muito\\Comprida\\De\\Outra\\Versao\\MacroTouch");
                int one = rich.LinesFor(2000), narrow = rich.LinesFor(200);
                Assert(one == 1 && narrow >= 3, "um caminho mais largo que a linha não quebrou (" + one + " e " + narrow + " linhas)");
            }
            var half = new Reaction { Name = "X", Act = "clicks" };
            half.Images.Add(ImageOfSticker(Sticker(40, 30, 2), new Point(10, 10), new Size(640, 360)));
            // 3.6: it names the ways there are: the round's photos only when there are some.
            Equal("Falta marcar onde clicar: marque o clique no jogo.", ReactionCard.SayFor(half, "Enel", false), "sem gravação, a frase mandou usar a gravação");
            StringContains(ReactionCard.SayFor(half, "Enel", true), "marque o clique nas fotos da rodada, ou no jogo", "com gravação, a frase não disse onde marcar o clique");
            StringContains(ReactionCard.SayFor(new Reaction { Act = "clicks" }, "Enel", false), "Falta a foto: tire uma do jogo", "sem foto, a frase falou em marcar o clique");

            // The Library: Cancelar first, the action last (it had the red one first).
            var host = new FakePageHost();
            var lib = new LibraryPage(host);
            host.AskAnswer = 1;
            var farm = new LibraryEntry { Name = "Farm" };
            bool yes = (bool)CallHidden(lib, "Confirm", "Apagar de vez?", farm, "Ele sai do disco.", "Apagar de vez");
            Assert(host.LastSpec != null, "a Biblioteca não perguntou pela caixa nova");
            Equal("Cancelar|Apagar de vez", string.Join("|", host.LastSpec.Buttons), "na Biblioteca, a ação não ficou por último");
            Equal("Farm", host.LastSpec.ObjectName, "na Biblioteca, o nome não ficou à parte");
            Assert(yes, "com a ação escolhida, a Biblioteca não confirmou");
            host.AskAnswer = 0;
            Assert(!(bool)CallHidden(lib, "Confirm", "Apagar de vez?", farm, "Ele sai do disco.", "Apagar de vez"), "com Cancelar, a Biblioteca confirmou");
            // Tirar a proteção had the red one first too.
            string name = "Protecao-" + Guid.NewGuid().ToString("N");
            string path = SaveMacro(ClientMacro(name, 2), name);
            try
            {
                host.AskAnswer = 0;
                Equal("", LibraryPage.Unbind(host, path, false, "Jogo de teste"), "com Cancelar, Tirar a proteção não cancelou");
                Equal("Cancelar|Tirar a proteção", string.Join("|", host.LastSpec.Buttons), "em Tirar a proteção, a ação não ficou por último");
                Assert(Macro.Load(path).IsBound, "Cancelar removeu a proteção");
                host.AskAnswer = 1;
                Equal(null, LibraryPage.Unbind(host, path, false, "Jogo de teste"), "a confirmação não removeu a proteção");
                Assert(!Macro.Load(path).IsBound, "o vínculo permaneceu após confirmar");
            }
            finally { DeleteMacros(name); }
        }

        // Desfazer takes back the clicks there already were (they came with no
        // undo); a long key beside Cancelar widens the bar instead of running
        // over Desfazer; grown at the bottom of the screen, the bar stays on it.
        private static void TestCaptureUndoAndFit()
        {
            var frame = Backdrop(640, 360, 31);
            Paste(frame, Sticker(70, 34, 5), new Point(200, 120));
            Paste(frame, new Pixels(80, 60), new Point(420, 250));
            var view = new ScriptedView(frame);
            var problems = new List<string>();
            Action<bool, string> check = delegate(bool ok, string what) { if (!ok) problems.Add(what); };
            var three = new List<Point> { new Point(230, 137), new Point(300, 200), new Point(350, 220) };
            var adjust = new CaptureRequest
            {
                Title = "Ajustar o clique · Recompensa", What = "a tela", WantClicks = true, MaxClicks = 20, NeedClicks = true,
                ClicksOnly = true, Frozen = frame, StartCut = new Rectangle(200, 120, 70, 34), StartClicks = three
            };
            var res = RunCapture333(adjust, view, delegate(CaptureBar bar, FreezeView fz)
            {
                if (fz == null) return false;
                check(fz.Clicks.Count == 3 && fz.CanUndo, "os três cliques de antes não vieram, ou Desfazer não podia tirá-los");
                fz.Undo();
                check(fz.Clicks.Count == 2 && fz.Clicks[1] == new Point(300, 200), "Desfazer não tirou o último clique de antes");
                fz.Undo();
                check(fz.Clicks.Count == 1 && fz.Cut == new Rectangle(200, 120, 70, 34), "Desfazer não tirou o segundo, ou mexeu no recorte");
                CallHidden(bar, "Save");
                return true;
            });
            Assert(res != null && res.Clicks.Count == 1, "o ajuste não salvou o clique que sobrou");

            // A long key: the bar widens; grown at the bottom edge, it stays on the screen.
            var key = new Hotkey(Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT, Keys.Scroll);
            var live = new CaptureRequest { Title = "Capturar no jogo · Reação com um nome", What = "a tela", Key = key, WantClicks = true, NeedClicks = true };
            int phase = 0;
            bool keyOn = false, grewOff = false;
            Rectangle wa = Rectangle.Empty;
            res = RunCapture333(live, view, delegate(CaptureBar bar, FreezeView fz)
            {
                if (phase == 0) { phase = 1; bar.Freeze(); return false; }
                if (fz == null) return false;
                keyOn = bar.CancelHint.Length > 0;
                var undo = (Control)typeof(CaptureBar).GetField("_undo", Hidden).GetValue(bar);
                var cancel = (Control)typeof(CaptureBar).GetField("_cancel", Hidden).GetValue(bar);
                var again = (Control)typeof(CaptureBar).GetField("_again", Hidden).GetValue(bar);
                check(Math.Max(undo.Right, again.Right) <= cancel.Left, "a tecla longa do Cancelar passou por cima de Desfazer (" + undo.Right + " > " + cancel.Left + ")");
                wa = Screen.FromControl(bar).WorkingArea;
                bar.Top = wa.Bottom - bar.Height;
                int before = bar.Height;
                fz.Set(new Rectangle(425, 255, 70, 50), new List<Point>());   // smooth: the verdict comes, the bar grows
                check(bar.Height > before, "o aviso do recorte não fez a barra crescer (a prova não provaria nada)");
                grewOff = bar.Bottom > wa.Bottom;
                return true;
            });
            Assert(keyOn, "a barra não ficou com a tecla longa (a prova da largura não provaria nada)");
            Assert(!grewOff, "a barra cresceu para baixo da borda da tela");
            Assert(problems.Count == 0, string.Join(" | ", problems.ToArray()));
        }

        // No text cut and nothing over something else, at 100%, 125% and 150%:
        // the capture bar in each step, the reaction's window, "Procurar este
        // botão" (its Tab as it reads) and a question with a long name, a list
        // and a field.
        private static void TestLayout333()
        {
            var frame = Backdrop(640, 360, 31);
            Paste(frame, Sticker(70, 34, 5), new Point(200, 120));
            Paste(frame, new Pixels(80, 60), new Point(420, 250));
            var view = new ScriptedView(frame);
            var key = new Hotkey(Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT, Keys.F10);
            var sticker = Sticker(70, 34, 4);
            Action<string> check = delegate(string at)
            {
                var settings = new Settings();
                var theme = Theme.Resolve(settings);
                var problems = new List<string>();
                var req = new CaptureRequest
                {
                    Title = "Capturar no jogo · Recompensa com um nome comprido", Owner = "Recompensa com um nome comprido", Purpose = "imagem nova, do jogo",
                    What = "a tela de Recompensa com um nome comprido", Key = key, WantClicks = true, MaxClicks = 20, NeedClicks = true,
                    Current = frame.Crop(new Rectangle(200, 120, 70, 34)), StartCut = new Rectangle(200, 120, 70, 34), StartClicks = new List<Point> { new Point(230, 137) }
                };
                int phase = 0;
                RunCapture333(req, view, delegate(CaptureBar bar, FreezeView fz)
                {
                    try
                    {
                        if (phase == 0) { CheckLayout(bar, "barra esperando a " + at); phase = 1; bar.Freeze(); return false; }
                        if (fz == null) return false;
                        CheckLayout(bar, "barra no recorte a " + at);
                        fz.Set(new Rectangle(425, 255, 70, 50), new List<Point>(fz.Clicks));
                        CheckLayout(bar, "barra com recorte liso a " + at);
                        fz.Set(new Rectangle(200, 120, 70, 34), new List<Point>(fz.Clicks));
                        bar.Next();
                        CheckLayout(bar, "barra nos cliques a " + at);
                        var bOrder = new List<string>();
                        Control bc = bar.GetNextControl(null, true);
                        for (int i = 0; i < 40 && bc != null; i++, bc = bar.GetNextControl(bc, true))
                            foreach (var name in new[] { "_backCut", "_undo", "_cancel", "_save" })
                                if (ReferenceEquals(bc, typeof(CaptureBar).GetField(name, Hidden).GetValue(bar))) bOrder.Add(name);
                        if (string.Join(",", bOrder.ToArray()) != "_backCut,_undo,_cancel,_save")
                            problems.Add("o Tab da barra nos cliques não segue a ordem da tela: " + string.Join(",", bOrder.ToArray()));
                    }
                    catch (Exception ex) { problems.Add(ex.Message); }
                    return true;
                });
                Assert(problems.Count == 0, string.Join(" | ", problems.ToArray()));

                var r = new Reaction { Name = "Recompensa com um nome comprido", Act = "clicks", SourceRecording = "20260925-061000-a1b2", SourceMs = 74000 };
                r.Images.Add(ImageOfSticker(sticker, new Point(200, 120), new Size(640, 360)));
                r.Clicks.Add(new ReactionClick { X = 235, Y = 137, DelayAfterMs = 800 });
                r.ClickRefW = 640;
                r.ClickRefH = 360;
                CaptureFunc capture = delegate(CaptureRequest rq, out string why)
                {
                    why = null;
                    return new CaptureResult { Frame = frame, Cut = new Rectangle(190, 110, 90, 54), Clicks = new List<Point> { new Point(240, 140) } };
                };
                ViewFunc viewOf = delegate(out string why) { why = null; return view; };
                var extras = new ReactionFormExtras { FlowName = "Fluxo com um nome comprido para a barra", MainName = "Enel", HasRecording = true, Photo = delegate(Reaction x) { return frame; } };
                using (var f = new ReactionForm(theme, settings, 12, r, new List<LibraryEntry>(), capture, viewOf, extras))
                {
                    f.Opacity = 0;
                    f.Show();
                    PumpFor(60);
                    CheckLayout(f, "janela da reação a " + at);
                    var rOrder = new List<string>();
                    Control rc = f.GetNextControl(null, true);
                    for (int i = 0; i < 60 && rc != null; i++, rc = f.GetNextControl(rc, true))
                        foreach (var name in new[] { "_txtName", "_pick", "_grab", "_test", "_where", "_score", "_do", "_then", "_cancel", "_ok" })
                            if (ReferenceEquals(rc, PageField<Control>(f, name))) rOrder.Add(name);
                    Equal("_txtName,_pick,_grab,_test,_where,_score,_do,_then,_cancel,_ok", string.Join(",", rOrder.ToArray()), "o Tab da janela da reação não segue a ordem da tela");
                    ClickControl(PageField<Control>(f, "_grab"));
                    PumpFor(30);
                    CheckLayout(f, "janela da reação com a imagem nova a " + at);
                    f.Close();
                }
                var find = new StepFind { Image = sticker.ToPngBase64(), X = 200, Y = 120, W = 70, H = 34, RefW = 640, RefH = 360, ClickX = 35, ClickY = 17 };
                using (var sf = new StepFindForm(theme, settings, 12, find, capture, viewOf))
                {
                    sf.Opacity = 0;
                    sf.Show();
                    PumpFor(60);
                    CheckLayout(sf, "Procurar este botão a " + at);
                    // Grown at the bottom edge (a long answer of Testar agora), it stays on the screen.
                    var waS = Screen.FromControl(sf).WorkingArea;
                    sf.Top = waS.Bottom - sf.Height;
                    int beforeS = sf.Height;
                    CallHidden(sf, "Say", "Não achei na tela de agora (o mais parecido ficou em 61%; o mínimo é 85%). Deixe o botão aparecer e teste de novo. Esta frase é comprida de propósito, para a janela crescer.");
                    Assert(sf.Height > beforeS, "a resposta longa não fez Procurar este botão crescer (a prova não provaria nada)");
                    Assert(sf.Bottom <= waS.Bottom, "Procurar este botão cresceu para baixo da borda da tela");
                    // Tab as it reads: the button's actions, then where, how alike, if not found, how long.
                    var order = new List<string>();
                    Control c = sf.GetNextControl(null, true);
                    for (int i = 0; i < 40 && c != null; i++, c = sf.GetNextControl(c, true))
                        foreach (var name in new[] { "_grab", "_test", "_remove", "_where", "_score", "_else", "_wait", "_cancel", "_ok" })
                            if (ReferenceEquals(c, typeof(StepFindForm).GetField(name, Hidden).GetValue(sf))) order.Add(name);
                    Equal("_grab,_test,_remove,_where,_score,_else,_wait,_cancel,_ok", string.Join(",", order.ToArray()), "o Tab de Procurar este botão não segue a ordem da tela");
                    sf.Close();
                }
                var spec = new ChoiceSpec
                {
                    Context = "Biblioteca", Title = "Mandar para a Lixeira?", ObjectIcon = Icons.Play,
                    ObjectName = "Farm do boss da ilha com eventos de fim de semana e um nome muito comprido mesmo",
                    Message = "Ele é usado no fluxo **\"Farm com eventos\"**.\n\nNa Lixeira, esse fluxo não roda até ele voltar (**Restaurar**).",
                    Buttons = new[] { "Cancelar", "Mandar para a Lixeira" }, Roles = new[] { ButtonRole.Neutral, ButtonRole.Danger },
                    ButtonIcons = new[] { "", Icons.Trash }, TextValue = "um nome", Placeholder = "Nome"
                };
                using (var box = new ChoiceForm(theme, settings, spec))
                {
                    box.Opacity = 0;
                    box.Show();
                    PumpFor(60);
                    CheckLayout(box, "pergunta com nome comprido a " + at);
                    box.Close();
                }
            };
            check("100%");
            foreach (var at in new[] { new { Dpi = 120.0, Scale = 1.25f }, new { Dpi = 144.0, Scale = 1.5f } })
                AtDpi(at.Dpi, delegate
                {
                    try
                    {
                        Draw.TextScale = at.Scale;
                        check((int)(at.Scale * 100) + "%");
                    }
                    finally { Draw.TextScale = 1f; }
                });
        }
    }
}
