using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterMacroPhotoPicker3526Tests()
        {
            Run("3.5.26 foto: escolha na gravação é explícita e cancelar preserva o macro", TestMacroPhotoPickerAcceptance3526);
            Run("3.5.26 foto: foto removida ou alterada após prévia não é aceita", TestMacroPhotoPickerChanged3526);
            Run("3.5.26 foto: gestor usa escolha principal e captura atual secundária sem alterar fluxos", TestMacroPhotoManager3526);
            Run("3.5.26 foto: seletor mantém imagem inteira e ações dentro da janela em 100 a 200%", TestMacroPhotoPickerLayout3526);
        }

        private static void WithMacroPhotoPicker3526(Action<Macro, RoundRecording> action)
        {
            FreshRecordingsDir();
            var macro = ReferenceMacroFixture();
            macro.VisualReference = ReferenceFixtureForTests();
            string why;
            using (var recording = MacroFrameRecording.Start("Foto de teste", macro.AppProcess,
                new Size(macro.WindowWidth, macro.WindowHeight), new DateTime(2026, 11, 9, 10, 0, 0), out why))
            {
                Assert(recording != null, "não criou cache de fotos: " + why);
                for (int i = 0; i < 7; i++)
                {
                    int before = recording.Status.Shots;
                    Assert(recording.Feed(Backdrop(macro.WindowWidth, macro.WindowHeight, i * 13 + 11), i * 1000), "cache recusou frame de teste");
                    Assert(WaitUntil(delegate { return recording.Status.Shots > before; }, 3000), "writer não concluiu frame de teste");
                }
                macro.FrameRecordingId = recording.Finish("Fim", new DateTime(2026, 11, 9, 10, 0, 7));
                var saved = MacroFrameRecording.Open(macro);
                Assert(saved != null && saved.Shots.Count == 7, "cache da fixture não ficou disponível");
                try { action(macro, saved); }
                finally { RoundRecordings.Delete(saved.Id); }
            }
        }

        private static void TestMacroPhotoPickerAcceptance3526()
        {
            WithMacroPhotoPicker3526(delegate(Macro macro, RoundRecording recording)
            {
                string before = JsonCanon.OfText(ReferenceMacroSerializer(), macro.ToJson());
                using (var picker = new MacroPhotoPicker(Theme.Preset("Escuro"), null, macro, recording))
                {
                    Assert(picker.Result == null && picker.CanUseForTests, "abrir seletor já publicou uma foto ou não abriu a primeira");
                    picker.SelectFrame(6);
                    Equal(6, picker.SelectedForTests, "navegação não chegou à última foto");
                    Equal(before, JsonCanon.OfText(ReferenceMacroSerializer(), macro.ToJson()), "navegar alterou o macro");
                    picker.Close();
                    Assert(picker.Result == null, "Cancelar/X publicou uma foto");
                }
                using (var picker = new MacroPhotoPicker(Theme.Preset("Escuro"), null, macro, recording))
                {
                    picker.SelectFrame(3);
                    Assert(picker.UseSelected(), "Usar esta foto não confirmou a seleção");
                    Assert(picker.Result != null && picker.Result.Label.Contains("00:03"), "foto escolhida perdeu seu instante");
                    Equal(macro.WindowWidth, picker.Result.Width, "foto escolhida foi recortada");
                    Equal(macro.WindowHeight, picker.Result.Height, "foto escolhida perdeu altura");
                    Assert(picker.Result.InvalidReason() == null, "foto escolhida não é portátil");
                }
                Equal(before, JsonCanon.OfText(ReferenceMacroSerializer(), macro.ToJson()), "aceitar seletor salvou fora do gestor");
            });
            using (var empty = new MacroPhotoPicker(Theme.Preset("Escuro"), null, ReferenceMacroFixture(), null))
            {
                Assert(!empty.CanUseForTests && empty.Result == null && !empty.UseSelected(), "seletor sem cache aceitou imagem inventada");
                Equal(-1, empty.SelectedForTests, "seletor sem fotos inventou uma seleção");
            }
        }

        private static void TestMacroPhotoPickerChanged3526()
        {
            WithMacroPhotoPicker3526(delegate(Macro macro, RoundRecording recording)
            {
                string path = recording.PhotoPath(0);
                byte[] before = File.ReadAllBytes(path);
                using (var picker = new MacroPhotoPicker(Theme.Preset("Escuro"), null, macro, recording))
                {
                    File.Delete(path);
                    Assert(!picker.UseSelected() && picker.Result == null, "foto apagada depois da prévia foi aceita");
                }
                File.WriteAllBytes(path, before);
                using (var picker = new MacroPhotoPicker(Theme.Preset("Escuro"), null, macro, recording))
                {
                    File.WriteAllBytes(path, File.ReadAllBytes(recording.PhotoPath(1)));
                    Assert(!picker.UseSelected() && picker.Result == null, "foto diferente da prévia foi aceita silenciosamente");
                    File.WriteAllBytes(path, before);
                }
                using (var picker = new MacroPhotoPicker(Theme.Preset("Escuro"), null, macro, recording))
                {
                    File.WriteAllText(recording.PhotoPath(1), "imagem quebrada");
                    picker.SelectFrame(1);
                    Assert(!picker.CanUseForTests && !picker.UseSelected(), "JPEG inválido virou foto de referência");
                    picker.SelectFrame(2);
                    Assert(picker.CanUseForTests, "uma foto ruim impediu escolher outra boa");
                }
            });
        }

        private static void TestMacroPhotoManager3526()
        {
            var old = UiReference(); var chosen = UiReference(); chosen.Label = "Gravação · 00:05";
            int choices = 0, captures = 0;
            using (var form = new VisualReferenceForm(old, delegate { captures++; return UiReference(); }, null, "Macro"))
            {
                form.SimplePhotoMode = true;
                var choose = ReferenceField<IconButton>(form, "_chooseRecording");
                var capture = ReferenceField<IconButton>(form, "_captureButton");
                Assert(OwnVisibleState(choose) && !choose.Enabled, "sem imagens a escolha ficou acionável ou escondida");
                Assert(ReferenceField<TextLabel>(form, "_recordingNote").Text.Contains("Não há imagens"), "ausência de cache não foi explicada");
                form.ChooseFromRecording = delegate { choices++; return null; };
                ClickControl(choose);
                Equal(1, choices, "seleção explícita não pediu as imagens");
                Assert(VisualReferenceForm.Equivalent(old, form.WorkingForTests), "cancelar seletor substituiu a referência");
                form.ChooseFromRecording = delegate { choices++; return chosen; };
                ClickControl(choose);
                Equal(0, captures, "escolher na gravação capturou a tela atual");
                Equal(ButtonRole.Accent, choose.Role, "escolha na gravação não é a ação principal");
                Equal(ButtonRole.Neutral, capture.Role, "captura atual compete como ação principal");
                Equal(chosen.Label, form.WorkingForTests.Label, "seleção não entrou no rascunho");
                Assert(form.Result == null && !form.Changed, "rascunho da seleção foi salvo sem confirmar");
                Assert(form.SaveReference() && form.Changed && form.Result.Label == chosen.Label, "Salvar não confirmou a foto selecionada");
            }
            using (var legacy = new VisualReferenceForm(old, null, null, "Ocorrência"))
                Assert(!OwnVisibleState(ReferenceField<Control>(legacy, "_chooseRecording")), "editor avançado dos fluxos ganhou ação do macro simples");
            Equal("Spawn", old.Label, "gestor mudou a imagem original");
        }

        private static void TestMacroPhotoPickerLayout3526()
        {
            WithMacroPhotoPicker3526(delegate(Macro macro, RoundRecording recording)
            {
                foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f }) AtReactionScale3514(scale, delegate
                {
                    using (var picker = new MacroPhotoPicker(Theme.Preset("Escuro"), null, macro, recording))
                    {
                        // The real constructor limits itself to the physical
                        // desktop. Validate this state before enlarging the
                        // pure geometry fixture: 200% on 1366x768 is not a
                        // fictitious 1300x1080 window.
                        AssertMacroPhotoPickerBounds3526(picker, "construtor/" + scale);
                        picker.MinimumSize = Size.Empty;
                        picker.ClientSize = new Size(picker.LogicalToDeviceUnits(650), picker.LogicalToDeviceUnits(540));
                        picker.PerformLayout();
                        AssertMacroPhotoPickerBounds3526(picker, "ampliado/" + scale);
                        foreach (Control child in picker.Controls)
                            Assert(picker.ClientRectangle.Contains(child.Bounds), "controle do seletor cortado em " + scale + ": " + child.GetType().Name);
                        var strip = ReferenceField<MacroPhotoStrip>(picker, "_strip");
                        for (int i = 0; i < recording.Shots.Count; i++) picker.SelectFrame(i);
                        Assert(strip.CachedForTests > 0 && strip.CachedForTests <= 5, "seletor mantém todas as imagens decodificadas na memória");
                        Assert(picker.PictureForTests.ReadOnly, "a foto do seletor permite inventar pontos");
                        Equal("01:05", MacroPhotoPicker.TimeLabel(65000), "instante não é mostrado como minuto/segundo");
                        string qa = Environment.GetEnvironmentVariable("MT_MACRO_PHOTO_QA");
                        if (!string.IsNullOrEmpty(qa) && scale != 1.25f)
                        {
                            Directory.CreateDirectory(qa);
                            picker.SelectFrame(3);
                            SaveMacroPhotoQa3526(picker, ReferenceField<TextLabel>(picker, "_position"),
                                Path.Combine(qa, "seletor-" + (int)(scale * 100) + ".png"));
                            var reference = MacroFrameRecording.CreateReference(macro, recording, 2);
                            using (var manager = new VisualReferenceForm(reference, delegate { return reference.Clone(); }, null, "Macro de exemplo"))
                            {
                                manager.SimplePhotoMode = true;
                                manager.ChooseFromRecording = delegate { return reference.Clone(); };
                                manager.MinimumSize = Size.Empty;
                                manager.ClientSize = new Size(manager.LogicalToDeviceUnits(650), manager.LogicalToDeviceUnits(600));
                                manager.PerformLayout();
                                SaveMacroPhotoQa3526(manager, ReferenceField<TextLabel>(manager, "_title"),
                                    Path.Combine(qa, "foto-do-macro-" + (int)(scale * 100) + ".png"));
                            }
                        }
                    }
                });
            });
        }

        private static void AssertMacroPhotoPickerBounds3526(MacroPhotoPicker picker, string context)
        {
            foreach (Control a in picker.Controls)
            {
                if (!OwnVisibleState(a)) continue;
                Assert(picker.ClientRectangle.Contains(a.Bounds), context + ": controle fora da área física: " + a.GetType().Name);
                foreach (Control b in picker.Controls)
                    if (!ReferenceEquals(a, b) && OwnVisibleState(b))
                        Assert(!a.Bounds.IntersectsWith(b.Bounds), context + ": controles sobrepostos: " + a.GetType().Name + "/" + b.GetType().Name);
            }
            Assert(picker.PictureForTests.Height >= picker.LogicalToDeviceUnits(45), context + ": foto ficou sem área útil");
        }

        private static void SaveMacroPhotoQa3526(Form form, Control text, string path)
        {
            bool quiet = ChromeForm.QuietForTests;
            // A native window cannot exceed Windows' maximum tracking size on
            // this small desktop. Keep the QA in a physical viewport, just as
            // the constructors do, instead of printing black pixels below the
            // real HWND while managed ClientSize still claims a larger area.
            var work = Screen.PrimaryScreen.WorkingArea;
            var size = new Size(Math.Min(form.ClientSize.Width, Math.Max(1, work.Width - 32)),
                                Math.Min(form.ClientSize.Height, Math.Max(1, work.Height - 32)));
            ChromeForm.QuietForTests = true;
            try
            {
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(-6000, -6000); form.Opacity = 0;
                Native.TrySetCloaked(form.Handle, true); form.Show(); PumpFor(30);
                form.Location = new Point(-6000, -6000); form.ClientSize = size;
                form.PerformLayout(); form.Update(); PumpFor(20);
                WindowGeometrySnapshot geometry;
                Assert(WindowGeometry.TryCapture(form.Handle, out geometry), "QA não obteve a área nativa da janela");
                Equal(form.ClientSize, geometry.ClientBounds.Size, "QA gerenciada ultrapassa a área nativa; prova inválida");
                var picker = form as MacroPhotoPicker;
                if (picker != null) AssertMacroPhotoPickerBounds3526(picker, "QA nativa");
                Assert(form.Visible && text.Visible, "QA não possui janela e texto logicamente visíveis");
                using (var image = new Bitmap(form.ClientSize.Width, form.ClientSize.Height))
                {
                    form.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
                    AssertReferencePicture(image, false, Path.GetFileName(path));
                    int pixels = 0;
                    var bounds = new Rectangle(form.PointToClient(text.PointToScreen(Point.Empty)), text.Size);
                    for (int y = Math.Max(0, bounds.Top); y < Math.Min(image.Height, bounds.Bottom); y++)
                        for (int x = Math.Max(0, bounds.Left); x < Math.Min(image.Width, bounds.Right); x++)
                        {
                            var c = image.GetPixel(x, y);
                            if (c.R > 100 && c.G > 100 && c.B > 100) pixels++;
                        }
                    if (pixels < 20)
                    {
                        image.Save(path + ".failed.png", System.Drawing.Imaging.ImageFormat.Png);
                        Report("    QA diagnóstico: " + Path.GetFileName(path) + " tamanho=" + image.Size +
                            " bounds=" + form.Bounds + " texto=" + bounds + " local=" + text.Bounds +
                            " dpi=" + form.DeviceDpi + " escala=" + Draw.TextScale + " pixels=" + pixels);
                    }
                    Assert(pixels >= 20, "QA não contém o texto esperado; imagem vazia não valida layout");
                    image.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            finally { form.Hide(); ChromeForm.QuietForTests = quiet; }
        }
    }
}
