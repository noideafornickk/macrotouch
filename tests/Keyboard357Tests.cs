using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RunKeyboard357Tests()
        {
            Run("3.5.7: teclado manual fica no monitor e conserva posição relativa; opacidade antiga não muda", TestKeyboard357Placement);
            Run("3.5.7: Janela salva lugar livre e transparência do teclado, sem mudar a da janela", TestKeyboard357SettingsPage);
            Run("3.5.7: exclusão das fotos falha: teclado de gravação some, sem contaminar capturas", TestKeyboard357CaptureFailure);
            Run("3.5.7: você joga acende teclas e mouse por consulta, sem bordas do macro principal", TestKeyboard357PersonPlaying);
            Run("3.5.7: ajustar no jogo só antes de gravar, alça some e posição é salva", TestKeyboard357Adjustment);
        }

        private static void TestKeyboard357Placement()
        {
            var settings = new Settings { KeysOverlaySize = 173, KeysOverlayPos = "stay", KeysOverlayX = -50,
                                          KeysOverlayY = 10050, KeysOverlayOpacity = 0 };
            typeof(Settings).GetMethod("Sanitized", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(settings, null);
            Equal(160, settings.KeysOverlaySize, "tamanho fora do limite");
            Equal("stay", settings.KeysOverlayPos, "posição manual apagada pela sanitização");
            Equal(0, settings.KeysOverlayX, "coordenada negativa");
            Equal(10000, settings.KeysOverlayY, "coordenada acima do limite");
            Equal(86, settings.KeysOverlayOpacity, "arquivo antigo deveria conservar os 86% históricos");

            var work = new Rectangle(-1920, 40, 1920, 1040);
            var size = new Size(438, 136);
            var place = KeysArt.PlaceManual(work, size, 7500, 2500);
            var ratios = KeysArt.ManualFractions(work, size, place.Location);
            Assert(Math.Abs(ratios.X - 7500) <= 5 && Math.Abs(ratios.Y - 2500) <= 5, "posição não volta no mesmo lugar relativo");
            var smaller = KeysArt.PlaceManual(new Rectangle(1920, 0, 1280, 720), size, ratios.X, ratios.Y);
            Assert(smaller.Left >= 1920 && smaller.Right <= 3200 && smaller.Top >= 0 && smaller.Bottom <= 720,
                   "posição salva saiu da área útil de outro monitor");
        }

        private static void TestKeyboard357SettingsPage()
        {
            ResetFormState();
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    InvokeForm(form, "GoToPage", new[] { typeof(string) }, "janela");
                    var pages = FormField<Dictionary<string, PageBase>>(form, "_pages");
                    var page = (WindowPage)pages["janela"];
                    var settings = FormField<Settings>(form, "_settings");
                    var field = typeof(WindowPage).GetField("_keysOpacity", BindingFlags.Instance | BindingFlags.NonPublic);
                    ((SliderBox)field.GetValue(page)).Slider.Value = 45;
                    Equal(55, settings.KeysOverlayOpacity, "transparência do teclado");
                    Equal(100, settings.Opacity, "transparência do teclado alterou a janela principal");
                    var pos = (Dropdown)typeof(WindowPage).GetField("_keysPos", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(page);
                    pos.SelectedIndex = 6;
                    Equal("stay", settings.KeysOverlayPos, "Onde eu deixar não foi guardado");
                    page.LeavePage();
                    var saved = Settings.Load();
                    Equal(55, saved.KeysOverlayOpacity, "transparência não persistiu");
                    Equal("stay", saved.KeysOverlayPos, "posição manual não persistiu");
                }
            }
            finally { ResetFormState(); }
        }

        private static void TestKeyboard357CaptureFailure()
        {
            ResetFormState();
            KeysOverlay.ExcludeForTests = delegate { return false; };
            try
            {
                using (var form = new MainForm())
                {
                    typeof(MainForm).GetField("_recording", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(form, true);
                    InvokeForm(form, "SyncKeysOverlay", new Type[0]);
                    Equal("", FormField<string>(form, "_keysOverlayMode"), "teclado ficou visível sem exclusão das fotos");
                    Assert(FormField<bool>(form, "_keysOverlayInPhotos"), "falha de exclusão não foi lembrada");
                    var overlay = FormField<KeysOverlay>(form, "_keysOverlay");
                    Assert(overlay == null || !overlay.Visible, "teclado contaminaria a gravação");
                    InvokeForm(form, "SyncKeysOverlay", new Type[0]);
                    Equal("", FormField<string>(form, "_keysOverlayMode"), "teclado reapareceu após falha");
                }
            }
            finally { KeysOverlay.ExcludeForTests = null; ResetFormState(); }
        }

        private static void TestKeyboard357PersonPlaying()
        {
            ResetFormState();
            KeysOverlay.ExcludeForTests = delegate { return true; };
            MainForm.LiveKeyStateForTests = delegate(int vk) { return (short)(vk == 'W' || vk == 0x01 ? 0x8000 : 0); };
            try
            {
                using (var game = new QuietForm())
                using (var form = new MainForm())
                {
                    game.Show();
                    MainForm.ForegroundForTests = delegate { return game.Handle; };
                    var slot = FormField<Array>(form, "_slots").GetValue(0);
                    slot.GetType().GetField("Running").SetValue(slot, true);
                    slot.GetType().GetField("TargetWindow").SetValue(slot, game.Handle);
                    var macro = new Macro { Target = "desktop" };
                    macro.Steps.Add(new Step { KindValue = StepKind.Tap, KeyVk = 'D', KeyScan = 0x20 });
                    slot.GetType().GetField("Macro").SetValue(slot, macro);
                    var takeType = typeof(MainForm).GetNestedType("RoundTake", BindingFlags.NonPublic);
                    var take = Activator.CreateInstance(takeType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                                                        null, new object[] { form, 0, "flow.json", false }, null);
                    typeof(MainForm).GetField("_activeTake", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(form, take);
                    InvokeForm(form, "SyncKeysOverlay", new Type[0]);
                    Equal("live", FormField<string>(form, "_keysOverlayMode"), "você joga ficou no modo do macro");
                    var overlay = FormField<KeysOverlay>(form, "_keysOverlay");
                    Equal(KeysArt.PlainEdge, overlay.Art.CapOutline(KeysArt.CapOf('D', 0x20)).Color, "teclas do principal ganharam borda mesmo sem rodar");
                    InvokeForm(form, "PollLiveKeys", new Type[0]);
                    Assert(overlay.Art.IsLit(KeysArt.CapOf('W', 0x11)) && overlay.Art.LeftLit, "W e mouse da pessoa não acenderam");
                    MainForm.LiveKeyStateForTests = delegate { return 0; };
                    InvokeForm(form, "PollLiveKeys", new Type[0]);
                    Assert(!overlay.Art.IsLit(KeysArt.CapOf('W', 0x11)) && !overlay.Art.LeftLit, "W e mouse não apagaram");
                    var settings = FormField<Settings>(form, "_settings");
                    settings.KeysOverlayRecord = false;
                    InvokeForm(form, "SyncKeysOverlay", new Type[0]);
                    Equal("", FormField<string>(form, "_keysOverlayMode"), "desligar o teclado da gravação mostrou o teclado do macro que não roda");
                    typeof(MainForm).GetField("_activeTake", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(form, null);
                    slot.GetType().GetField("Running").SetValue(slot, false);
                    InvokeForm(form, "SyncKeysOverlay", new Type[0]);
                }
            }
            finally
            {
                MainForm.ForegroundForTests = null;
                MainForm.LiveKeyStateForTests = null;
                KeysOverlay.ExcludeForTests = null;
                ResetFormState();
            }
        }

        private static void TestKeyboard357Adjustment()
        {
            ResetFormState();
            KeysOverlay.ExcludeForTests = delegate { return true; };
            KeysAdjustHandle.ExcludeForTests = delegate { return true; };
            try
            {
                using (var game = new QuietForm())
                using (var form = new MainForm())
                {
                    game.Show();
                    MainForm.AdjustWindowForTests = delegate { return game.Handle; };
                    object[] args = { null };
                    var begin = typeof(MainForm).GetMethod("BeginAdjustKeysOverlay", BindingFlags.Instance | BindingFlags.NonPublic);
                    Assert((bool)begin.Invoke(form, args), "ajuste antes de gravar foi recusado: " + args[0]);
                    InvokeForm(form, "WatchAdjustGame", new Type[0]);
                    Equal("adjust", FormField<string>(form, "_keysOverlayMode"), "jogo não recebeu teclado para ajuste");
                    var overlay = FormField<KeysOverlay>(form, "_keysOverlay");
                    var handle = FormField<KeysAdjustHandle>(form, "_keysAdjustHandle");
                    Assert(overlay.Visible && handle.Visible, "teclado ou alça não apareceram");
                    int ex = GetWindowLong(handle.Handle, -20);
                    Assert((ex & Native.WS_EX_NOACTIVATE) != 0 && (ex & Native.WS_EX_TRANSPARENT) == 0,
                           "alça deve aceitar arrasto sem pegar foco; teclado segue atravessável");
                    typeof(MainForm).GetField("_keysAdjustStartBounds", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(form, overlay.Bounds);
                    typeof(MainForm).GetField("_keysAdjustStartSize", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(form, 100);
                    InvokeForm(form, "AdjustKeysOverlayBy", new[] { typeof(Point), typeof(bool) }, new Point(100, -40), false);
                    var settings = FormField<Settings>(form, "_settings");
                    Equal("stay", settings.KeysOverlayPos, "arrasto não entrou em Onde eu deixar");
                    InvokeForm(form, "SaveAdjustedKeysOverlay", new Type[0]);
                    Equal("stay", Settings.Load().KeysOverlayPos, "arrasto não persistiu");
                    InvokeForm(form, "EndAdjustKeysOverlay", new Type[0]);
                    Assert(!overlay.Visible && handle.IsDisposed, "alça ou teclado ficaram após concluir");

                    // Exclusion is a boundary, not only a preferred visual
                    // option: a handle that could enter a photo must not stay.
                    KeysAdjustHandle.ExcludeForTests = delegate { return false; };
                    args[0] = null;
                    Assert((bool)begin.Invoke(form, args), "segunda tentativa de ajuste foi recusada");
                    InvokeForm(form, "WatchAdjustGame", new Type[0]);
                    Assert(!FormField<bool>(form, "_keysAdjusting") && !overlay.Visible,
                           "alça que apareceria nas fotos deixou o ajuste ativo");

                    var slot = FormField<Array>(form, "_slots").GetValue(0);
                    slot.GetType().GetField("Running").SetValue(slot, true);
                    args[0] = null;
                    Assert(!(bool)begin.Invoke(form, args), "ajuste abriu durante um macro rodando");
                    slot.GetType().GetField("Running").SetValue(slot, false);
                }
            }
            finally
            {
                MainForm.AdjustWindowForTests = null;
                KeysOverlay.ExcludeForTests = null;
                KeysAdjustHandle.ExcludeForTests = null;
                ResetFormState();
            }
        }
    }
}
