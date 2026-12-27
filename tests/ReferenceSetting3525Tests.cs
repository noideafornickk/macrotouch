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
        private static void RegisterReferenceSetting3525Tests()
        {
            Run("3.5.25 preparação: arquivos antigos ficam desligados e escolha sobrevive a clone, formatos e importação", TestReferenceSettingRoundTrip3525);
            Run("3.5.25 preparação: escolha no Controle pertence ao macro e reabrir não altera outras preferências", TestReferenceSettingControl3525);
            Run("3.5.25 preparação: cartão cabe em Controle normal e amplo a 100 e 150% e não aparece em fluxo ou autoclique", TestReferenceSettingLayout3525);
            Run("3.5.25 foto do macro: modo simples não abre guia nem altera pontos ocultos; salvar e cancelar preservam transação", TestSimplePhotoMode3525);
            Run("3.5.25 foto do macro: captura explícita e layout simples mantêm foto inteira e ações claras", TestSimplePhotoLayout3525);
            Run("3.5.25 foto do macro: referência órfã continua acessível no Controle sem habilitar captura ou preparação", TestOrphanControlPhoto3525);
            Run("3.5.25 foto do macro: macro vinculado vazio mostra gestor da foto sem oferecer iniciar e preserva captura permitida", TestEmptyControlPhoto3525);
        }

        private static void TestReferenceSettingRoundTrip3525()
        {
            Assert(!new Macro().ShowGuideBeforePlay, "macro novo exige guia sem escolha");
            var old = Macro.ParseImported("{\"Name\":\"Antigo\",\"Target\":\"desktop\",\"Steps\":[{\"X\":20,\"Y\":30}]}");
            Assert(old != null && !old.ShowGuideBeforePlay, "arquivo antigo passou a exigir preparação");
            foreach (bool photo in new[] { false, true })
            foreach (bool newFormat in new[] { false, true })
            {
                var macro = ReferenceMacroFixture();
                macro.ShowGuideBeforePlay = true;
                if (photo) macro.VisualReference = ReferenceFixtureForTests();
                if (newFormat) macro.Steps[0].Button = "right";
                var text = macro.ToJson();
                var parsed = Macro.ParseImported(text);
                Assert(parsed != null && parsed.ShowGuideBeforePlay, "formato/importação descartou preparação por macro");
                Equal(photo, parsed.VisualReference != null, "preparação inventou ou removeu foto");
                Equal(1, parsed.Steps.Count, "escolha alterou os passos");
                Assert(macro.Clone().ShowGuideBeforePlay, "clone descartou preparação");
                parsed.ShowGuideBeforePlay = false;
                Assert(!Macro.ParseImported(parsed.ToJson()).ShowGuideBeforePlay, "desligar não sobrevive a salvar/reabrir");
                Assert(macro.ShowGuideBeforePlay, "desligar no clone alterou a origem");
            }
        }

        private static void TestReferenceSettingControl3525()
        {
            string path = null;
            try
            {
                path = SaveMacro(ReferenceMacroFixture(), "guide-choice-3525-" + Guid.NewGuid().ToString("N"));
                WithControl3517(false, delegate(MainForm form)
                {
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                    Drawer3517(form, true);
                    FormField<TabStrip>(form, "drawerTabs").SelectedIndex = 0;
                    var toggle = FormField<ToggleSwitch>(form, "swGuideBeforePlay");
                    var settings = FormField<Settings>(form, "_settings");
                    bool capture = settings.ReferenceOnRecord;
                    int position = settings.JitterPx, timing = settings.JitterPercent;
                    Assert(!toggle.Checked, "macro antigo entrou ligado");
                    toggle.Checked = true;
                    Assert(Macro.Load(path).ShowGuideBeforePlay, "toggle não gravou no arquivo do macro");
                    Equal(capture, settings.ReferenceOnRecord, "escolha alterou captura global");
                    Equal(position, settings.JitterPx, "escolha alterou variação de posição");
                    Equal(timing, settings.JitterPercent, "escolha alterou variação de tempo");
                    string before = File.ReadAllText(path);
                    for (int i = 0; i < 3; i++) InvokeForm(form, "RefreshDetails", new Type[0]);
                    Equal(before, File.ReadAllText(path), "sincronizar a tela regravou o macro");
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                    Assert(toggle.Checked, "reabrir perdeu a escolha");
                    toggle.Checked = false;
                    Assert(!Macro.Load(path).ShowGuideBeforePlay, "desligar não foi salvo");
                });
            }
            finally { if (path != null && File.Exists(path)) File.Delete(path); ResetFormState(); }
        }

        private static void AssertPreparationCard3525(MainForm form)
        {
            var card = FormField<Control>(form, "guidePreparation");
            Assert(OwnVisibleState(card), "preparação ficou escondida em Ações");
            foreach (Control child in card.Controls)
                Assert(child.Left >= 0 && child.Top >= 0 && child.Right <= card.ClientSize.Width && child.Bottom <= card.ClientSize.Height,
                    "controle cortado na preparação: " + child.GetType().Name);
            var label = FormField<Control>(form, "lblGuideChoice");
            var toggle = FormField<Control>(form, "swGuideBeforePlay");
            Assert(!label.Bounds.IntersectsWith(toggle.Bounds), "texto encosta no toggle");
            var prepare = FormField<IconButton>(form, "btnPrepareMacro");
            var photo = FormField<IconButton>(form, "btnGuidePhoto");
            Assert(!prepare.Bounds.IntersectsWith(photo.Bounds), "ações da preparação se sobrepõem");
            Equal("Preparar já", prepare.Caption, "ação não explica a preparação");
            Equal("Pôr a foto", photo.Caption, "macro sem foto oferece substituição");
        }

        // 3.6: the wide Controle has the same choice in the card of how it
        // runs; what to show and Preparar já come with it on.
        private static void AssertPreparationPane3525(MainForm form, string path)
        {
            var pane = Side36(form, 0);
            Assert(OwnVisibleState(pane) && OwnVisibleState(pane.Guide) && pane.Guide.Enabled, "preparação ficou escondida no Controle largo");
            Assert(!pane.GuideSwitch.Checked && !OwnVisibleState(pane.Prepare), "macro antigo entrou ligado no Controle largo");
            pane.GuideSwitch.Checked = true; PumpFor(20);
            Assert(Macro.Load(path).ShowGuideBeforePlay, "a chave do Controle largo não gravou no arquivo do macro");
            var parts = new Control[] { pane.Guide, pane.GuideShows, pane.Prepare };
            for (int i = 0; i < parts.Length; i++)
            {
                Assert(OwnVisibleState(parts[i]) && pane.ClientRectangle.Contains(parts[i].Bounds),
                    "controle cortado na preparação: " + parts[i].GetType().Name);
                for (int j = 0; j < i; j++) Assert(!parts[i].Bounds.IntersectsWith(parts[j].Bounds), "ações da preparação se sobrepõem");
            }
            Equal("Preparar já", pane.Prepare.Caption, "ação não explica a preparação");
            Assert(pane.GuideShows.SelectedIndex == 1 && pane.GuideShows.Off.Contains(0) && pane.GuideShows.Off.Contains(2),
                "macro sem foto oferece mostrar a foto");
            pane.GuideSwitch.Checked = false; PumpFor(20);
            Assert(!Macro.Load(path).ShowGuideBeforePlay, "desligar no Controle largo não foi salvo");
        }

        private static void TestReferenceSettingLayout3525()
        {
            string path = null;
            float savedScale = Draw.TextScale;
            try
            {
                path = SaveMacro(ReferenceMacroFixture(), "guide-layout-3525-" + Guid.NewGuid().ToString("N"));
                foreach (int dpi in new[] { 96, 144 }) AtDpi(dpi, delegate
                {
                    foreach (bool wide in new[] { false, true }) WithControl3517(wide, delegate(MainForm form)
                    {
                        InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                        Drawer3517(form, true);
                        FormField<TabStrip>(form, "drawerTabs").SelectedIndex = 0;
                        InvokeForm(form, "RefreshDetails", new Type[0]);
                        bool full = WideFull3518(form);
                        if (full) AssertPreparationPane3525(form, path); else AssertPreparationCard3525(form);
                        var slot = Slot(form, 0); var type = slot.GetType();
                        var macro = (Macro)type.GetField("Macro").GetValue(slot);
                        Action<string> gone = delegate(string why)
                        {
                            InvokeForm(form, full ? "RefreshFull" : "RefreshDetails", new Type[0]);
                            Assert(!OwnVisibleState(full ? Side36(form, 0).Guide : FormField<Control>(form, "guidePreparation")), why);
                        };
                        try
                        {
                            type.GetField("Flow").SetValue(slot, new Flow { Main = Path.GetFileName(path) });
                            type.GetField("FlowMainPath").SetValue(slot, path);
                            gone("fluxo herdou confirmação interativa de macro");
                            type.GetField("Flow").SetValue(slot, null); type.GetField("FlowMainPath").SetValue(slot, "");
                            macro.Kind = "autoclick";
                            gone("autoclique mostra guia de enquadramento");
                        }
                        finally
                        {
                            macro.Kind = "steps";
                            type.GetField("Flow").SetValue(slot, null); type.GetField("FlowMainPath").SetValue(slot, "");
                        }
                    });
                });
            }
            finally { Draw.TextScale = savedScale; if (path != null && File.Exists(path)) File.Delete(path); ResetFormState(); }
        }

        private static void TestSimplePhotoMode3525()
        {
            var original = UiReference();
            original.Points.Add(new VisualReferencePoint { Name = "Lembrete antigo", X = 30, Y = 40 });
            int guides = 0;
            using (var photo = new VisualReferenceForm(original, null, delegate { guides++; }, "Meu macro"))
            {
                photo.SimplePhotoMode = true; photo.ShowGuideOnOpen = true;
                photo.GuideSteps = new[] { new Step { X = 30, Y = 40 } };
                photo.ShowGuideForCurrent();
                typeof(Form).GetMethod("OnShown", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(photo, new object[] { EventArgs.Empty });
                Equal(0, guides, "gestão da foto abriu o guia automaticamente");
                Equal("Foto do macro", photo.Text, "janela simples usa o nome do editor avançado");
                foreach (string field in new[] { "_guide", "_compare", "_help", "_pointCard" })
                    Assert(!OwnVisibleState(ReferenceField<Control>(photo, field)), "modo simples mostrou " + field);
                var picture = (ReferencePicture)photo.PictureForTests;
                Assert(picture.ReadOnly, "foto simples continua editável");
                picture.Size = new Size(220, 140);
                typeof(ReferencePicture).GetMethod("OnMouseDown", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(picture,
                    new object[] { new MouseEventArgs(MouseButtons.Left, 1, 110, 70, 0) });
                photo.SelectPoint(0); photo.RenameSelectedPoint("Editado"); photo.AddPoint(new Point(10, 20)); photo.RemoveSelectedPoint();
                Assert(VisualReferenceForm.Equivalent(original, photo.WorkingForTests), "modo simples alterou os pontos antigos ocultos");
                Assert(photo.SaveReference() && !photo.Changed, "ver e salvar a foto inventou alterações");
                Assert(VisualReferenceForm.Equivalent(original, photo.Result), "salvar a foto descartou dados antigos");
            }
            using (var legacy = new VisualReferenceForm(original, null, delegate { guides++; }, "Ocorrência do fluxo"))
            {
                Assert(!legacy.SimplePhotoMode && !((ReferencePicture)legacy.PictureForTests).ReadOnly,
                    "modo novo alterou o editor das ocorrências de fluxo");
                legacy.ShowGuideForCurrent(); Equal(1, guides, "guia legado deixou de abrir");
                legacy.RenameSelectedPoint("Outro nome");
                Assert(!VisualReferenceForm.Equivalent(original, legacy.WorkingForTests), "editor legado deixou de editar pontos");
                Assert(legacy.Result == null && !legacy.Changed, "rascunho sem salvar foi publicado");
            }
            Equal("Lembrete antigo", original.Points[0].Name, "cancelar alterou o objeto original");
        }

        private static void TestSimplePhotoLayout3525()
        {
            int captures = 0;
            var original = UiReference();
            var replacement = UiReference(); replacement.Label = "Outra foto";
            foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f }) AtReactionScale3514(scale, delegate
            {
                using (var photo = new VisualReferenceForm(original, delegate { captures++; return replacement; }, null, "Meu macro"))
                {
                    photo.SimplePhotoMode = true;
                    photo.MinimumSize = Size.Empty;
                    photo.ClientSize = new Size(photo.LogicalToDeviceUnits(620), photo.LogicalToDeviceUnits(470));
                    photo.PerformLayout();
                    var capture = ReferenceField<IconButton>(photo, "_captureButton");
                    var remove = ReferenceField<IconButton>(photo, "_remove");
                    Equal("Capturar foto atual", capture.Caption, "captura não explica a origem da imagem");
                    Equal("Tirar a foto", remove.Caption, "remoção continua com termo ambíguo");
                    Equal(capture.Left, remove.Left, "ações simples têm margens diferentes");
                    Equal(capture.Width, remove.Width, "ações simples não usam a largura disponível");
                    Equal(capture.Width, photo.PictureForTests.Width, "a foto não acompanha a largura das ações");
                    Assert(capture.Bottom <= remove.Top && remove.Bottom <= photo.PictureForTests.Top, "ações cobrem a foto");
                    foreach (Control child in photo.Controls)
                        Assert(photo.ClientRectangle.Contains(child.Bounds), "controle simples saiu da janela em " + scale);
                    Equal(original.Label, photo.WorkingForTests.Label, "abrir gestor já substituiu a foto");
                    int before = captures;
                    ClickControl(capture);
                    Equal(before + 1, captures, "ação explícita não capturou a foto");
                    Equal("Outra foto", photo.WorkingForTests.Label, "captura não entrou no rascunho");
                    Equal("Spawn", original.Label, "captura alterou a origem");
                    Assert(photo.SaveReference() && photo.Changed && photo.Result.Label == "Outra foto", "Salvar não entregou a foto nova");
                }
            });
        }

        private static void TestOrphanControlPhoto3525()
        { AssertUnavailablePreparationPhoto3525(false); }

        private static void TestEmptyControlPhoto3525()
        { AssertUnavailablePreparationPhoto3525(true); }

        private static void AssertUnavailablePreparationPhoto3525(bool boundEmpty)
        {
            string path = null;
            try
            {
                var macro = ReferenceMacroFixture();
                if (boundEmpty)
                {
                    macro.Steps.Clear();
                    macro.ShowGuideBeforePlay = true;
                }
                else { macro.AppProcess = ""; macro.AppName = ""; macro.CoordinateMode = "screen"; }
                macro.VisualReference = ReferenceFixtureForTests();
                path = SaveMacro(macro, "guide-orphan-3525-" + Guid.NewGuid().ToString("N"));
                string bytes = File.ReadAllText(path);
                WithControl3517(false, delegate(MainForm form)
                {
                    if (boundEmpty)
                    {
                        // The public picker rejects empty macros. Exercise a
                        // previously loaded slot/document directly instead.
                        var slot = Slot(form, 0);
                        slot.GetType().GetField("Macro").SetValue(slot, Macro.Load(path));
                        slot.GetType().GetField("Path").SetValue(slot, path);
                        slot.GetType().GetField("Dirty").SetValue(slot, false);
                        InvokeForm(form, "RefreshAll", new Type[0]);
                    }
                    else InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                    Drawer3517(form, true);
                    FormField<TabStrip>(form, "drawerTabs").SelectedIndex = 1;
                    InvokeForm(form, "RefreshDetails", new Type[0]);
                    Assert(!OwnVisibleState(FormField<Control>(form, "guidePreparation")),
                        "macro sem passos ou vínculo mostra preparação executável");
                    var open = FormField<IconButton>(form, "btnVisualReference");
                    Assert(OwnVisibleState(open) && open.Enabled, "foto órfã perdeu acesso em Detalhes");
                    Equal("Ver a foto do jogo…", open.Caption, "foto sem macro preparável oferece preparar o jogo");
                    bool seen = false; Exception failure = null; int ticks = 0;
                    using (var timer = new System.Windows.Forms.Timer { Interval = 20 })
                    {
                        timer.Tick += delegate
                        {
                            var forms = new List<Form>();
                            foreach (Form current in Application.OpenForms) forms.Add(current);
                            foreach (Form current in forms)
                            {
                                var photo = current as VisualReferenceForm;
                                if (photo == null) continue;
                                timer.Stop(); seen = true;
                                try
                                {
                                    Assert(photo.SimplePhotoMode, "foto órfã abriu o editor avançado");
                                    Equal(boundEmpty, ReferenceField<IconButton>(photo, "_captureButton").Enabled,
                                        "permissão de captura não respeita o vínculo independente dos passos");
                                    Assert(ReferenceField<IconButton>(photo, "_remove").Enabled,
                                        "foto órfã não pode ser removida explicitamente");
                                    Assert(!OwnVisibleState(ReferenceField<Control>(photo, "_guide")),
                                        "gestor da foto oferece guia de execução");
                                    foreach (Control child in Tree(photo))
                                    {
                                        var button = child as IconButton;
                                        Assert(button == null || button.Caption != "Iniciar macro" || !OwnVisibleState(button),
                                            "gestor da foto oferece iniciar um macro vazio");
                                    }
                                    Assert(FormField<ManualPreparationTicket>(form, "_preparation") == null,
                                        "ver a foto criou uma preparação executável");
                                    Assert(VisualReferenceForm.Equivalent(macro.VisualReference, photo.WorkingForTests),
                                        "abrir foto órfã alterou a referência");
                                }
                                catch (Exception ex) { failure = ex; }
                                finally { ClickControl(ReferenceField<IconButton>(photo, "_cancel")); }
                                return;
                            }
                            // A wrong modal must fail this assertion, rather than
                            // leave an unattended regression run waiting forever.
                            if (++ticks > 100)
                            {
                                timer.Stop(); failure = new Exception("a ação abriu uma janela diferente do gestor da foto");
                                foreach (Form current in forms) if (current != form && current.Modal) current.Close();
                            }
                        };
                        timer.Start();
                        ClickControl(open);
                        timer.Stop();
                    }
                    if (failure != null) throw failure;
                    Assert(seen, "Ver a foto do jogo, de macro sem passos ou vínculo, não abriu o gestor da foto");
                    Equal(bytes, File.ReadAllText(path), "cancelar gestor órfão gravou o macro");
                    Equal(path, SlotString(Slot(form, 0), "Path"), "visualizar foto órfã trocou a vaga");
                    Assert(!FormField<bool>(form, "_recording"), "visualizar foto órfã iniciou gravação");
                });
            }
            finally { if (path != null && File.Exists(path)) File.Delete(path); ResetFormState(); }
        }
    }
}
