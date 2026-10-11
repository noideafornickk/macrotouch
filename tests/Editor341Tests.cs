using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RunEditor341Tests()
        {
            Run("3.4.1 editor R8: mover recusa sobreposição sem perder eventos ou pausas", TestEditor341MovePairs);
            Run("3.4.1 editor R8: trocar e adicionar recusam tecla já segurada", TestEditor341AddSwapPairs);
            Run("3.4.1 editor R8: atalhos compostos no contexto são recusados", TestEditor341ComposedShortcuts);
            Run("3.4.1 editor R8: salvar recusa sequência que o saneamento descartaria", TestEditor341SaveBoundary);
            Run("3.4.1 editor R9: viewport cabe em 1366x728 a 100 125 150 e primeira tecla", TestEditor341Viewport);
            Run("3.4.1 editor R9: mapa retorna ao viewport e preserva passos e rodapé", TestEditor341MapReturn);
            Run("3.4.1 editor A1: Dispose no mapa para timer e solta callbacks e janela dona", TestEditor341DisposeOnMap);
            Run("3.4.1 editor A1: falha no picker descarta janela e devolve hotkeys", TestEditor341PickerFailure);
            Run("3.4.1 editor A5: cartões ocultos acompanham mudança de DPI antes de revelar", TestEditor341HiddenDpi);
        }

        private static Macro Editor341Macro(params Step[] steps)
        {
            return new Macro { Target = "desktop", Resolution = "1366x768", Steps = new List<Step>(steps) };
        }

        private static string Editor341Stamp(Macro m)
        {
            var parts = new List<string>();
            foreach (var s in m.Steps)
                parts.Add(s.KeyVk + ":" + s.KeyScan + ":" + s.Kind + ":" + s.DurationMs + ":" + s.DelayAfterMs + ":" + s.X + ":" + s.Y);
            return string.Join("|", parts.ToArray());
        }

        private static void Editor341Pick(int vk, int scan, bool hold)
        {
            EditorForm.PickKeyForTests = delegate(KeyPickForm f)
            {
                f.Box.OnKey(vk, scan);
                if (KeyNames.IsModifier(vk)) f.Box.OnKeyReleased(vk, scan);
                if (hold)
                {
                    var mode = (Segmented)typeof(KeyPickForm).GetField("_mode", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(f);
                    mode.SelectedIndex = 1;
                }
                return DialogResult.OK;
            };
        }

        private static void TestEditor341MovePairs()
        {
            var m = Editor341Macro(KeyStep('W', 0x11, StepKind.Down, 100), KeyStep('W', 0x11, StepKind.Up, 200),
                                   KeyStep('W', 0x11, StepKind.Down, 300), KeyStep('W', 0x11, StepKind.Up, 400));
            using (var overlay = new OverlayForm())
            using (var editor = NewEditor(m, overlay, delegate { return null; }))
            {
                string before = Editor341Stamp(m);
                long total;
                var times = Macro.StartTimes(m.Steps, out total);
                Equal(1000L, total, "cenário deve conter as quatro pausas");
                var list = EditorField<StepList>(editor, "list");
                list.SelectedIndex = 2;
                EditorCall(editor, "MoveStep", -1);
                Equal(before, Editor341Stamp(m), "subir o segundo Down sobrepôs os pares");
                Assert(!editor.Changed, "recusa marcou como alterado");
                list.SelectedIndex = 1;
                EditorCall(editor, "MoveStep", 1);
                Equal(before, Editor341Stamp(m), "descer o primeiro Up sobrepôs os pares");
                long afterTotal;
                var after = Macro.StartTimes(m.Steps, out afterTotal);
                Equal(total, afterTotal, "recusa perdeu duração");
                for (int i = 0; i < times.Length; i++) Equal(times[i], after[i], "recusa mudou tempo do passo " + i);
                string dir = NewTempDir();
                string path = Path.Combine(dir, "pares.json");
                m.Save(path);
                Equal(before, Editor341Stamp(Macro.Load(path)), "salvar/reabrir eliminou eventos ou pausas");
                Assert(!m.HadUnsafeInput, "a edição chegou ao reparo do saneamento");
            }
            // A different key can overlap W, and a valid move remains undoable.
            m = Editor341Macro(KeyStep('W', 0x11, StepKind.Down, 100), KeyStep('W', 0x11, StepKind.Up, 200),
                               KeyStep('D', 0x20, StepKind.Tap, 300));
            using (var overlay = new OverlayForm())
            using (var editor = NewEditor(m, overlay, delegate { return null; }))
            {
                string before = Editor341Stamp(m);
                EditorField<StepList>(editor, "list").SelectedIndex = 2;
                EditorCall(editor, "MoveStep", -1);
                Equal((int)'D', m.Steps[1].KeyVk, "movimento válido de D foi bloqueado");
                EditorCall(editor, "UndoLast");
                Equal(before, Editor341Stamp(m), "Desfazer não restaurou o movimento válido");
            }
        }

        private static void TestEditor341AddSwapPairs()
        {
            try
            {
                var m = Editor341Macro(KeyStep('W', 0x11, StepKind.Down, 100), KeyStep('A', 0x1E, StepKind.Down, 200),
                                       KeyStep('A', 0x1E, StepKind.Up, 300), KeyStep('W', 0x11, StepKind.Up, 400));
                using (var overlay = new OverlayForm())
                using (var editor = NewEditor(m, overlay, delegate { return null; }))
                {
                    string before = Editor341Stamp(m);
                    var list = EditorField<StepList>(editor, "list");
                    list.SelectedIndex = 1;
                    Editor341Pick('W', 0x11, false);
                    EditorCall(editor, "SwapKey");
                    Equal(before, Editor341Stamp(m), "trocar A por W sobrepôs os pares");
                    Assert(!editor.Changed, "troca recusada mudou Changed");
                    list.SelectedIndex = 0;
                    foreach (bool hold in new[] { false, true })
                    {
                        Editor341Pick('W', 0x11, hold);
                        EditorCall(editor, "AddKey");
                        Equal(before, Editor341Stamp(m), "adicionou W " + (hold ? "Hold" : "Tap") + " enquanto W já segurada");
                    }
                    // Same physical scan with a different label must not bypass overlap checks.
                    Editor341Pick('Q', 0x11, false);
                    EditorCall(editor, "AddKey");
                    Equal(before, Editor341Stamp(m), "VK diferente disfarçou o mesmo scan W");
                    list.SelectedIndex = 1;
                    Editor341Pick('D', 0x20, false);
                    EditorCall(editor, "SwapKey");
                    Equal((int)'D', m.Steps[1].KeyVk, "troca válida não entrou");
                    Equal((int)'D', m.Steps[2].KeyVk, "troca válida perdeu a outra metade");
                    list.SelectedIndex = 3;
                    Editor341Pick('W', 0x11, false);
                    EditorCall(editor, "AddKey");
                    Equal(5, m.Steps.Count, "W depois do Up não entrou");
                    Equal(StepKind.Tap, m.Steps[4].KindValue, "passo depois do Up não é Tap");
                }
            }
            finally { EditorForm.PickKeyForTests = null; }
        }

        private static void TestEditor341ComposedShortcuts()
        {
            try
            {
                var m = Editor341Macro(KeyStep(KeyNames.VK_LMENU, 0x38, StepKind.Down, 100),
                    KeyStep('W', 0x11, StepKind.Tap, 200), KeyStep(KeyNames.VK_LMENU, 0x38, StepKind.Up, 300),
                    KeyStep(KeyNames.VK_F4, 0x3E, StepKind.Tap, 400));
                using (var overlay = new OverlayForm())
                using (var editor = NewEditor(m, overlay, delegate { return null; }))
                {
                    var list = EditorField<StepList>(editor, "list");
                    string before = Editor341Stamp(m);
                    Editor341Pick(KeyNames.VK_F4, 0x3E, false);
                    list.SelectedIndex = 0;
                    EditorCall(editor, "AddKey");
                    Equal(before, Editor341Stamp(m), "F4 adicionado formou Alt+F4");
                    list.SelectedIndex = 1;
                    EditorCall(editor, "SwapKey");
                    Equal(before, Editor341Stamp(m), "troca W por F4 formou Alt+F4");
                    list.SelectedIndex = 3;
                    EditorCall(editor, "MoveStep", -1);
                    Equal(before, Editor341Stamp(m), "mover F4 formou Alt+F4");
                    StringContains(EditorField<TextLabel>(editor, "lblHint").Text, "atalho do Windows", "recusa não explica a composição");
                    list.SelectedIndex = 3;
                    EditorCall(editor, "AddKey");
                    Equal(5, m.Steps.Count, "F4 fora de Alt segurado foi bloqueado");
                }
                m = Editor341Macro(KeyStep(KeyNames.VK_LSHIFT, 0x2A, StepKind.Down, 100), KeyStep(KeyNames.VK_LSHIFT, 0x2A, StepKind.Up, 100));
                using (var overlay = new OverlayForm())
                using (var editor = NewEditor(m, overlay, delegate { return null; }))
                {
                    editor.AppKeyRole = delegate(int vk, uint mods) { return vk == '6' && mods == Native.MOD_SHIFT ? "a tecla de gravar" : null; };
                    string before = Editor341Stamp(m);
                    EditorField<StepList>(editor, "list").SelectedIndex = 0;
                    Editor341Pick('6', 0x07, false);
                    EditorCall(editor, "AddKey");
                    Equal(before, Editor341Stamp(m), "6 com Shift já segurado formou hotkey do app");
                }
            }
            finally { EditorForm.PickKeyForTests = null; }
        }

        private static void TestEditor341SaveBoundary()
        {
            var invalid = new[] {
                Editor341Macro(KeyStep('W', 0x11, StepKind.Up, 123)),
                Editor341Macro(KeyStep('W', 0x11, StepKind.Down, 123)),
                Editor341Macro(KeyStep('W', 0x11, StepKind.Down, 10), KeyStep('W', 0x11, StepKind.Down, 20), KeyStep('W', 0x11, StepKind.Up, 30)),
                Editor341Macro(KeyStep('W', 0x11, StepKind.Down, 10), KeyStep('W', 0x11, StepKind.Tap, 20), KeyStep('W', 0x11, StepKind.Up, 30)),
                Editor341Macro(KeyStep(KeyNames.VK_LMENU, 0x38, StepKind.Down, 10), KeyStep(KeyNames.VK_F4, 0x3E, StepKind.Tap, 20), KeyStep(KeyNames.VK_LMENU, 0x38, StepKind.Up, 30))
            };
            foreach (var m in invalid)
            {
                using (var overlay = new OverlayForm())
                using (var editor = NewEditor(m, overlay, delegate { return null; }))
                {
                    string before = Editor341Stamp(m);
                    EditorCall(editor, "SaveAndClose");
                    Assert(!editor.Accepted && editor.DialogResult != DialogResult.OK, "Salvar aceitou sequência inválida: " + before);
                    Equal(before, Editor341Stamp(m), "Salvar recusado descartou conteúdo");
                    Assert(!string.IsNullOrEmpty(EditorField<TextLabel>(editor, "lblHint").Text), "Salvar recusado não explicou o motivo");
                    typeof(EditorForm).GetProperty("Changed").GetSetMethod(true).Invoke(editor, new object[] { true });
                    bool mayClose = true;
                    var asked = Answering("Salvar", delegate { mayClose = (bool)EditorCall(editor, "ConfirmDiscard"); });
                    Assert(asked != null, "cenário não abriu a confirmação ao fechar");
                    Assert(!mayClose && !editor.Accepted, "Salvar pela confirmação aceitou sequência inválida");
                    Equal(before, Editor341Stamp(m), "Salvar pela confirmação descartou conteúdo");
                }
            }
            var valid = Editor341Macro(KeyStep('W', 0x11, StepKind.Down, 100), KeyStep('W', 0x11, StepKind.Up, 200));
            using (var overlay = new OverlayForm())
            using (var editor = NewEditor(valid, overlay, delegate { return null; }))
            {
                EditorCall(editor, "SaveAndClose");
                Assert(editor.Accepted, "Salvar recusou par válido");
            }
            var alias = Editor341Macro(KeyStep(KeyNames.VK_SHIFT, 0x2A, StepKind.Down, 50), KeyStep(KeyNames.VK_LSHIFT, 0x2A, StepKind.Up, 70));
            string stamp = Editor341Stamp(alias);
            alias.Sanitized();
            Equal(stamp, Editor341Stamp(alias), "nomes VK genérico/lateral da mesma tecla perderam o par no saneamento");
            Assert(!alias.HadUnsafeInput, "identidade física válida exigiu reparo");
        }

        private static void Editor341CheckViewport(EditorForm editor, Rectangle area, string label)
        {
            Assert(area.Contains(editor.Bounds), label + ": editor fora da área útil: " + editor.Bounds);
            var viewport = EditorField<ScrollHost>(editor, "_editorViewport");
            foreach (var name in new[] { "btnClose", "btnCancel", "lblHint" })
            {
                var c = EditorField<Control>(editor, name);
                Assert(c.Parent == editor && editor.ClientRectangle.Contains(c.Bounds), label + ": rodapé saiu/foi para o scroll: " + name);
                Assert(viewport.Bottom <= c.Top, label + ": conteúdo cobre rodapé " + name);
            }
            Assert(viewport.Top >= editor.Bar.Bottom, label + ": conteúdo cobre título");
            // Tab/reveal and the scrollbar can reach the last action at every DPI.
            var last = EditorField<IconButton>(editor, "btnShowAll");
            viewport.Reveal(last);
            int top = last.Top + viewport.Content.Top;
            Assert(top >= 0 && top + last.Height <= viewport.Height, label + ": ação final inalcançável pelo scroll");
            Assert(viewport.Offset <= viewport.MaxOffset, label + ": offset fora dos limites");
            viewport.Offset = 0;
        }

        private static void TestEditor341Viewport()
        {
            var area = new Rectangle(0, 0, 1366, 728);
            EditorForm.WorkingAreaForTests = delegate { return area; };
            try
            {
                foreach (int dpi in new[] { 96, 120, 144 })
                {
                    AtDpi(dpi, delegate
                    {
                        var m = Editor341Macro(new Step { X = 100, Y = 100, DelayAfterMs = 500 });
                        using (var overlay = new OverlayForm())
                        using (var editor = NewEditor(m, overlay, delegate { return null; }))
                        {
                            editor.Location = new Point(1100, 600);
                            EditorCall(editor, "LayoutEditor");
                            Editor341CheckViewport(editor, area, "só clique " + dpi);
                            string before = Editor341Stamp(m);
                            Editor341Pick('W', 0x11, false);
                            EditorCall(editor, "AddKey");
                            Equal(2, m.Steps.Count, "primeira tecla não entrou");
                            Assert(Editor341Stamp(m).StartsWith(before + "|", StringComparison.Ordinal), "primeira tecla alterou clique existente");
                            Editor341CheckViewport(editor, area, "primeira tecla " + dpi);
                            Assert(EditorField<ScrollHost>(editor, "_editorViewport").MaxOffset > 0, "cenário com teclas não exerceu scroll " + dpi);
                            Editor341Render(editor, dpi);
                        }
                    });
                }
                // A big monitor preserves the spacious layout instead of forcing a tiny viewport everywhere.
                area = new Rectangle(-1920, 0, 1920, 1080);
                using (var overlay = new OverlayForm())
                using (var editor = NewEditor(Editor341Macro(KeyStep('W', 0x11, StepKind.Tap, 100)), overlay, delegate { return null; }))
                {
                    Editor341CheckViewport(editor, area, "monitor à esquerda");
                    Equal(0, EditorField<ScrollHost>(editor, "_editorViewport").MaxOffset, "monitor grande ainda exige scroll");
                }
            }
            finally { EditorForm.WorkingAreaForTests = null; EditorForm.PickKeyForTests = null; }
        }

        // Optional artifacts, only in an explicitly chosen existing test
        // directory. Draws our own controls; never captures the user's desktop.
        private static void Editor341Render(EditorForm editor, int dpi)
        {
            string dir = Environment.GetEnvironmentVariable("MACROTOUCH_EDITOR_RENDER_DIR");
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            float textScale = Draw.TextScale;
            try
            {
                Draw.TextScale = dpi / 96f;
                editor.Opacity = 0;
                editor.Show();
                editor.PerformLayout();
                var viewport = EditorField<ScrollHost>(editor, "_editorViewport");
                foreach (bool bottom in new[] { false, true })
                {
                    viewport.Offset = bottom ? viewport.MaxOffset : 0;
                    using (var bitmap = new Bitmap(editor.Width, editor.Height))
                    {
                        editor.DrawToBitmap(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
                        bitmap.Save(Path.Combine(dir, "editor-" + dpi + (bottom ? "-bottom.png" : "-top.png")), System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                editor.Hide();
            }
            finally { Draw.TextScale = textScale; }
        }

        private static void TestEditor341MapReturn()
        {
            var area = new Rectangle(0, 0, 1366, 728);
            EditorForm.WorkingAreaForTests = delegate { return area; };
            try
            {
                var m = Editor341Macro(new Step { X = 100, Y = 100, DelayAfterMs = 500 }, KeyStep('W', 0x11, StepKind.Tap, 100));
                using (var overlay = new OverlayForm())
                using (var editor = NewEditor(m, overlay, delegate { return RenderSurface.Desktop(new Rectangle(0, 0, 1366, 768)); }))
                {
                    // Exercise restoration without showing the full-screen input shield.
                    string before = Editor341Stamp(m);
                    var viewport = EditorField<ScrollHost>(editor, "_editorViewport");
                    viewport.Offset = viewport.MaxOffset;
                    int scroll = viewport.Offset;
                    var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                    typeof(EditorForm).GetField("_editorBounds", flags).SetValue(editor, editor.Bounds);
                    typeof(EditorForm).GetField("_visualMode", flags).SetValue(editor, true);
                    var visible = EditorField<Dictionary<Control, bool>>(editor, "_normalVisibility");
                    foreach (Control c in editor.Controls)
                        if (c == viewport || c == EditorField<IconButton>(editor, "btnClose") || c == EditorField<IconButton>(editor, "btnCancel")) visible[c] = true;
                    viewport.Visible = false;
                    editor.ClientSize = new Size(700, 120);
                    EditorCall(editor, "ExitVisualMode", "retorno de teste");
                    Editor341CheckViewport(editor, area, "retorno do mapa");
                    Equal(before, Editor341Stamp(m), "retornar do mapa alterou passos");
                    Assert(!EditorField<bool>(editor, "_visualMode"), "mapa continuou ativo");
                    Assert(viewport.MaxOffset >= scroll, "retorno perdeu a área rolável");
                }
            }
            finally { EditorForm.WorkingAreaForTests = null; }
        }

        private static int Editor341Handlers(OverlayForm overlay, string name)
        {
            var handler = (Delegate)typeof(OverlayForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(overlay);
            return handler == null ? 0 : handler.GetInvocationList().Length;
        }

        private static void TestEditor341DisposeOnMap()
        {
            var screen = SystemInformation.VirtualScreen;
            var area = new Rectangle(screen.Left - 1200, screen.Top - 1200, 800, 600);
            var m = new Macro { Target = "desktop", Resolution = "800x600", Steps = new List<Step> {
                new Step { X = area.Left + 100, Y = area.Top + 100, X2 = area.Left + 100, Y2 = area.Top + 100, DelayAfterMs = 300 } } };
            using (var owner = new QuietForm { Opacity = 0, ShowInTaskbar = false })
            using (var overlay = new OverlayForm())
            {
                owner.Show();
                string[] events = { "Hidden", "StepMoved", "StepMoveStarted", "StepDropping", "StepDropped", "StepSelected" };
                var baseline = new Dictionary<string, int>();
                foreach (var name in events) baseline[name] = Editor341Handlers(overlay, name);
                using (var editor = NewEditor(m, overlay, delegate { return RenderSurface.Desktop(area); }))
                {
                    editor.Show(owner);
                    EditorCall(editor, "EnterVisualMode");
                    var timer = EditorField<System.Windows.Forms.Timer>(editor, "_surfaceWatch");
                    Assert(EditorField<bool>(editor, "_visualMode") && timer.Enabled && overlay.Showing, "cenário não iniciou mapa com vigia ativo");
                    Assert(EditorField<Form>(editor, "_steppedAside") == owner, "cenário não afastou a janela dona");
                    foreach (var name in events) Assert(Editor341Handlers(overlay, name) > baseline[name], "callback não registrado: " + name);
                    editor.Dispose();   // deliberately no Close/FormClosed
                    Assert(!timer.Enabled, "Dispose deixou o timer do mapa ativo");
                    Assert(EditorField<System.Windows.Forms.Timer>(editor, "_surfaceWatch") == null, "Dispose deixou referência ao timer");
                    foreach (var name in events) Equal(baseline[name], Editor341Handlers(overlay, name), "Dispose deixou callback " + name);
                    Assert(!overlay.Showing, "Dispose deixou mapa visível");
                    Assert(owner.Visible && !Native.IsCloaked(owner.Handle), "Dispose não devolveu a janela dona");
                    Assert(EditorField<Form>(editor, "_steppedAside") == null, "Dispose reteve a janela dona");
                    editor.Dispose();   // idempotent
                    PumpFor(400);      // more than one tick of a desktop map
                }
                owner.Hide();
            }
        }

        private static void TestEditor341PickerFailure()
        {
            try
            {
                var m = Editor341Macro(KeyStep('W', 0x11, StepKind.Tap, 100));
                using (var overlay = new OverlayForm())
                using (var editor = NewEditor(m, overlay, delegate { return null; }))
                {
                    int free = 0, retake = 0;
                    editor.FreeHotkeys = delegate(bool release) { if (release) free++; else retake++; };
                    KeyPickForm picker = null;
                    EditorForm.PickKeyForTests = delegate(KeyPickForm f) { picker = f; throw new InvalidOperationException("picker derrubado"); };
                    string before = Editor341Stamp(m);
                    bool failed = false;
                    try { EditorCall(editor, "AddKey"); }
                    catch (TargetInvocationException ex) { failed = ex.InnerException is InvalidOperationException && ex.InnerException.Message == "picker derrubado"; }
                    Assert(failed && picker != null, "dependência do picker não falhou na fronteira");
                    Assert(picker.IsDisposed, "exceção deixou a janela do picker viva");
                    Equal(1, free, "hotkeys não foram liberadas uma vez");
                    Equal(1, retake, "hotkeys não foram retomadas uma vez");
                    Equal(before, Editor341Stamp(m), "picker falho alterou passos");
                    Assert(!editor.Changed, "picker falho marcou macro alterado");
                }
            }
            finally { EditorForm.PickKeyForTests = null; }
        }

        private static void TestEditor341HiddenDpi()
        {
            var before = EditorForm.WorkingAreaForTests;
            EditorForm.WorkingAreaForTests = delegate { return new Rectangle(0, 0, 1920, 1080); };
            try
            {
                var m = Editor341Macro(new Step { X = 50, Y = 60, DelayAfterMs = 100 });
                using (var overlay = new OverlayForm())
                using (var editor = NewEditor(m, overlay, delegate { return null; }))
                {
                    var key = EditorField<Card>(editor, "keyCard");
                    var note = EditorField<Card>(editor, "noteCard");
                    var timeline = EditorField<StepTimeline>(editor, "timeline");
                    int oldWidth = key.Width;
                    Assert(!OwnVisibleState(key) && !OwnVisibleState(note) && !OwnVisibleState(timeline), "cenário não começou com os controles ocultos");
                    foreach (int dpi in new[] { 120, 144, 96 })
                    {
                        AtDpi(dpi, delegate
                        {
                            EditorCall(editor, "LayoutEditor");
                            Equal(Dp.Of(editor, 236), key.Width, "cartão da tecla oculto manteve largura da escala anterior");
                            Equal(Dp.Of(editor, 58), key.Height, "cartão da tecla oculto manteve altura da escala anterior");
                            Equal(Dp.Of(editor, 60), note.Height, "nota oculta manteve altura da escala anterior");
                            Equal(Dp.Of(editor, 688), timeline.Width, "linha do tempo oculta manteve largura da escala anterior");
                            Equal(Dp.Of(editor, 132), timeline.Height, "linha do tempo oculta manteve altura da escala anterior");
                            if (dpi > 96) Assert(key.Width > oldWidth, "cenário não mudou o DPI do mesmo editor");
                        });
                    }
                    Editor341Pick('D', 0x20, false);
                    EditorCall(editor, "AddKey");
                    Assert(OwnVisibleState(key) && OwnVisibleState(note) && OwnVisibleState(timeline), "os controles não foram revelados com a primeira tecla");
                    Equal(Dp.Of(editor, 236), key.Width, "revelar cartão perdeu escala");
                    EditorCall(editor, "DeleteSelected");
                    Assert(!OwnVisibleState(key) && !OwnVisibleState(timeline), "remover a única tecla não escondeu os controles");
                }
            }
            finally { EditorForm.WorkingAreaForTests = before; EditorForm.PickKeyForTests = null; }
        }
    }
}
