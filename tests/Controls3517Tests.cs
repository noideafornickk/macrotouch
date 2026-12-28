using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // The 3.5.17 change is a window/layout contract, not a second execution
    // surface. These checks use the real MainForm controls and native styles;
    // no test starts a macro, sends game input, or moves the physical cursor.
    internal static partial class RegressionTests
    {
        private static void RegisterControls3517Tests()
        {
            Run("3.5.17 Controle: maximizar é global, navegar não encolhe, restaurar e reabrir lembram o mesmo estado", TestControlWideNavigation3517);
            Run("3.5.17 Controle: abrir e recolher o painel ampliado não muda a janela nem duplica os controles ou troca a automação", TestControlWideDrawer3517);
            Run("3.5.17 Controle: no tamanho normal o painel ainda cresce ao lado, e a troca de tamanho reutiliza o mesmo miolo", TestControlSmallDrawer3517);
            Run("3.5.17 Controle: layout ampliado sem cortes a 100/125/150%, trilho, duas vagas, PC, emulador, autoclique e duas abas", TestControlWideLayout3517);
            Run("3.5.17 Controle: área útil curta/estreita empilha o painel, rola até o fim e mantém a janela dentro da tela", TestControlShortArea3517);
            Run("3.5.17 Controle: alternar normal/ampliado não acumula inscrições de foco e controle removido não rola o host antigo", TestControlTracking3517);
            Run("3.5.17 Controle: recolher o painel devolve o foco ao resumo só se o campo estava lá, sem ativar a janela", TestControlDrawerFocus3517);
            Run("3.5.17 Controle: Trocar cabe no viewport curto a 150%, Esc devolve foco e Enter seleciona sem executar", TestControlPicker3517);
            Run("3.5.17 Controle: trilho curto rola com roda/teclado, Ajuda e Aparência continuam acessíveis e o rodapé não vira um item oculto", TestControlShortRail3517);
            Run("3.5.17 Controle: abrir/recolher o trilho preserva a rolagem manual, mudar a altura revela seleção ou foco", TestControlRailWidthScroll3517);
            Run("3.5.17 Controle: pílula volta ao mesmo tamanho, página, painel, seleção e preferência sem iniciar execução", TestControlPillRestore3517);
            Run("3.5.17 Janela: principal não topmost por padrão, preferência antiga preservada, ligar/desligar muda o estilo nativo", TestMainWindowPolicy3517);
            Run("3.5.17 Janela: pílula preserva foco ativo local, preferência e tamanho ao entrar, mudar opacidade e sair (normal/minimizada)", TestPillLocalFocus3517);
            Run("3.5.17 Janela: recriar o handle preserva o topmost real da principal/pílula sem roubar foco", TestWindowHandlePolicy3517);
            Run("3.5.17 Janela: minimizar/restaurar pelo comando do Windows funciona no Controle normal/ampliado e nas páginas", TestMainWindowMinimize3517);
            Run("3.5.17 Testes: exceção de visibilidade manual exige referência exata, dois opt-ins e prazo válido", TestForegroundPromptGuard3517);
            RunWindowForeground3517("3.5.17 Janela real: pílula fica nativamente acima do jogo e preserva foreground global ao entrar, mudar opacidade e sair", TestPillNativeForeground3517);
            // A drawing artifact is produced only when explicitly requested.
            // It is not reported as a passing capture in an ordinary run.
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MT_CONTROLE_3517_QA")))
                Run("3.5.17 QA: capturas dos controles reais (sem fotografar a tela do usuário)", TestControlPictures3517);
        }

        private static readonly string[] Pages3517 = {
            "controle", "biblioteca", "fluxos", "teclas", "aorodar",
            "setravar", "janela", "aparencia", "ajuda"
        };

        private static void WithControl3517(bool wide, Action<MainForm> action)
        {
            ResetFormState();
            var settings = new Settings {
                FlowsWide = wide, RailMode = "icons", Target = "desktop",
                AlwaysOnTop = false, DrawerOpen = false, OpenMode = "last"
            };
            Assert(settings.Save(), "não consegui preparar as configurações isoladas do Controle");
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show(); PumpFor(100);
                    action(form);
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        private static IconButton Maximize3517(MainForm form)
        {
            return PageField<IconButton>(form.Bar, "_max");
        }

        private static void Drawer3517(MainForm form, bool open)
        {
            InvokeForm(form, "SetDrawer", new[] { typeof(bool) }, open);
            PumpFor(30);
        }

        private static void TestControlWideNavigation3517()
        {
            WithControl3517(false, delegate(MainForm form)
            {
                var area = Screen.FromControl(form).WorkingArea;
                var max = Maximize3517(form);
                Assert(OwnVisibleState(max), "o Controle normal não oferece maximizar");
                Assert(form.Width < area.Width && !form.Bar.Maximized, "a preparação não está no Controle normal");
                ClickControl(max); PumpFor(40);
                Equal(area, form.Bounds, "maximizar pelo Controle não ocupou a área de trabalho");
                foreach (var key in Pages3517)
                {
                    GoTo(form, key); PumpFor(20);
                    Equal(key, FormField<string>(form, "_page"), "a navegação não chegou a " + key);
                    Equal(area, form.Bounds, "navegar para " + key + " encolheu a janela");
                    Assert(form.Bar.Maximized && Maximize3517(form).Icon == Icons.Restore,
                        "a barra não compartilha o estado ampliado em " + key);
                    Assert(Settings.Load().FlowsWide, "a navegação apagou a preferência ampliada em " + key);
                }
                GoTo(form, "controle"); PumpFor(20);
                ClickControl(max); PumpFor(30);
                Assert(!form.Bar.Maximized && !Settings.Load().FlowsWide && form.Width < area.Width,
                    "restaurar pelo Controle não desfez o estado global");
                foreach (var key in Pages3517)
                {
                    GoTo(form, key); PumpFor(15);
                    Assert(form.Width < area.Width && !form.Bar.Maximized,
                        "restaurar no Controle não valeu na página " + key);
                }
                GoTo(form, "controle");
                ClickControl(Maximize3517(form)); PumpFor(30);
                Assert(Settings.Load().FlowsWide, "o estado ampliado não foi persistido antes de reabrir");
                using (var reopened = new MainForm())
                {
                    reopened.Opacity = 0; reopened.Show(); PumpFor(60);
                    Equal("controle", FormField<string>(reopened, "_page"), "a nova janela não começa no Controle");
                    Equal(Screen.FromControl(reopened).WorkingArea, reopened.Bounds,
                        "reabrir no Controle perdeu o tamanho maximizado guardado");
                    Assert(reopened.Bar.Maximized, "reabrir não restaurou o estado da barra");
                    reopened.Hide();
                }
            });
        }

        // 3.6: only an area too narrow for the wide Controle keeps the small
        // window's card and drawer when maximized.
        private static void NarrowArea3517(MainForm form)
        {
            var monitor = Screen.FromControl(form).WorkingArea;
            form.WorkAreaForTests = delegate { return new Rectangle(monitor.Location, new Size(form.LogicalToDeviceUnits(760), Math.Min(monitor.Height, form.LogicalToDeviceUnits(700)))); };
            InvokeForm(form, "ApplyLayout", new Type[0]);
            PumpFor(20);
            Assert(!WideFull3518(form), "a área estreita usou o Controle largo");
        }

        private static void TestControlWideDrawer3517()
        {
            string path = SaveMacro(StepsMacro("Controle3517 preservado", "desktop"), "controle3517-preservado");
            try { WithControl3517(true, delegate(MainForm form)
            {
                NarrowArea3517(form);
                InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                var core = FormField<Control>(form, "pnlMain");
                var drawer = FormField<Control>(form, "pnlDrawer");
                var play = FormField<Control>(form, "btnPlay");
                var tabs = FormField<TabStrip>(form, "drawerTabs");
                var modes = FormField<Segmented>(form, "segWhere");
                var slots = FormField<Array>(form, "_slots");
                var selected = SelectedPath(form);
                var size = form.Bounds;
                int selectedIndex = FormField<int>(form, "_sel"), mode = modes.SelectedIndex;
                Assert(!OwnVisibleState(drawer), "a preparação abriu o painel sozinho");
                for (int i = 0; i < 3; i++)
                {
                    Drawer3517(form, true);
                    Equal(size, form.Bounds, "abrir o painel ampliado mudou os limites da janela");
                    Assert(OwnVisibleState(drawer), "abrir o painel ampliado não mostrou o painel");
                    Assert(!core.Bounds.IntersectsWith(drawer.Bounds), "o painel ampliado cobre a automação");
                    foreach (int tab in new[] { 0, 1 })
                    {
                        tabs.SelectedIndex = tab; PumpFor(10);
                        Equal(size, form.Bounds, "trocar a aba do painel mudou os limites da janela");
                        Equal(tab == 0, OwnVisibleState(FormField<Control>(form, "drawerRun")), "a aba Como rodar não corresponde à escolha");
                        Equal(tab == 1, OwnVisibleState(FormField<Control>(form, "drawerDetails")), "a aba Detalhes não corresponde à escolha");
                    }
                    ClickControl(FormField<Control>(form, "btnDrawerClose")); PumpFor(20);
                    Equal(size, form.Bounds, "recolher o painel ampliado encolheu a janela");
                    Assert(!OwnVisibleState(drawer) && !Settings.Load().DrawerOpen,
                        "recolher deixou o painel visível ou não guardou a escolha");
                }
                Assert(ReferenceEquals(core, FormField<Control>(form, "pnlMain")) &&
                    ReferenceEquals(drawer, FormField<Control>(form, "pnlDrawer")) &&
                    ReferenceEquals(play, FormField<Control>(form, "btnPlay")) &&
                    ReferenceEquals(slots, FormField<Array>(form, "_slots")), "o layout criou uma segunda superfície de execução");
                Equal(selected, SelectedPath(form), "abrir/recolher o painel trocou a automação");
                Equal(selectedIndex, FormField<int>(form, "_sel"), "abrir/recolher o painel trocou a vaga");
                Equal(mode, modes.SelectedIndex, "abrir/recolher o painel trocou o modo");
                Equal(path, SelectedPath(form), "o macro real da preparação foi removido do Controle");
            }); }
            finally { DeleteMacros("controle3517-preservado"); }
        }

        private static void TestControlSmallDrawer3517()
        {
            WithControl3517(false, delegate(MainForm form)
            {
                var core = FormField<Control>(form, "pnlMain");
                var drawer = FormField<Control>(form, "pnlDrawer");
                var play = FormField<Control>(form, "btnPlay");
                var normal = form.Bounds;
                var corePosition = core.PointToScreen(Point.Empty);
                Drawer3517(form, true);
                Assert(form.Width > normal.Width && drawer.Left >= core.Right,
                    "o painel normal deixou de crescer ao lado do Controle");
                Equal(corePosition, core.PointToScreen(Point.Empty), "o painel normal deslocou o miolo");
                var withDrawer = form.Size;
                ClickControl(Maximize3517(form)); PumpFor(30);
                Assert(form.Bar.Maximized, "o Controle com painel não ampliou");
                ClickControl(Maximize3517(form)); PumpFor(30);
                Equal(withDrawer, form.Size, "restaurar não devolveu o tamanho normal com painel");
                Assert(OwnVisibleState(drawer) && ReferenceEquals(play, FormField<Control>(form, "btnPlay")),
                    "restaurar trocou o botão de execução ou perdeu o painel aberto");
                Drawer3517(form, false);
                Equal(normal.Size, form.Size, "o painel normal recolhido não devolveu o tamanho pequeno");
                Assert(core.Parent == form && drawer.Parent == form,
                    "o modo normal manteve os controles presos ao contêiner ampliado");
                CheckLayout(form, "Controle normal depois do ampliado");
            });
        }

        private static void TestControlWideLayout3517()
        {
            float savedScale = Draw.TextScale;
            try
            {
                foreach (int dpi in new[] { 96, 120, 144 }) AtDpi(dpi, delegate
                {
                    WithControl3517(true, delegate(MainForm form)
                    {
                        Equal(dpi, form.DeviceDpi, "a preparação do Controle não está no DPI pedido");
                        var core = FormField<Control>(form, "pnlMain");
                        var drawer = FormField<Control>(form, "pnlDrawer");
                        var workspace = FormField<ScrollHost>(form, "controlWorkspace");
                        var header = FormField<Control>(form, "controlHeader");
                        var settings = FormField<Settings>(form, "_settings");
                        var modes = FormField<Segmented>(form, "segWhere");
                        var tabs = FormField<TabStrip>(form, "drawerTabs");
                        // 3.5.18: with room, the approved full layout has no page title
                        // (the bar says "Controle"); the 3.5.17 column keeps it.
                        bool full = WideFull3518(form);
                        Assert(OwnVisibleState(workspace) && OwnVisibleState(header) == !full,
                            "o Controle ampliado não mostra sua área de trabalho, ou o título não segue o layout (completo=" + full + ")");
                        Assert(core.Parent == workspace.Content && drawer.Parent == workspace.Content,
                            "o Controle ampliado não reutiliza o miolo e o painel na área rolável");
                        InvokeForm(form, "AddSecondSlot", new Type[0]);
                        FormField<MacroPicker>(form, "picker").Close();
                        foreach (var rail in new[] { "icons", "pinned", "hover" })
                        {
                            settings.RailMode = rail;
                            InvokeForm(form, "ApplyLayout", new Type[0]);
                            foreach (int slot in new[] { 0, 1 })
                            {
                                InvokeForm(form, "SelectSlot", new[] { typeof(int) }, slot);
                                // This is a layout matrix, not a request to run two
                                // mouse targets. Leave the opposite slot empty so
                                // every requested mode is genuinely selectable.
                                InvokeForm(form, "PutBlankMacroInSlot", new[] { typeof(int), typeof(string) }, 1 - slot, "emulator");
                                foreach (int mode in new[] { 1, 0, 2 })
                                {
                                    modes.SelectedIndex = mode; PumpFor(10);
                                    Equal(mode, modes.SelectedIndex, "a preparação não chegou ao modo " + mode + " na vaga " + slot);
                                    foreach (bool asked in new[] { false, true })
                                    {
                                        Drawer3517(form, asked);
                                        bool open = OwnVisibleState(drawer);
                                        Equal(asked && !WideFull3518(form), open, "o painel da janela pequena não segue o tipo de tela");
                                        Equal(Screen.FromControl(form).WorkingArea, form.Bounds,
                                            "um modo/painel/trilho perdeu o maximizado a " + dpi + " DPI");
                                        if (WideFull3518(form))
                                        {
                                            // 3.6: a card for each slot; the small window's controls stay out of sight.
                                            var sides = FormField<RunPane[]>(form, "fullRun");
                                            Assert(OwnVisibleState(sides[0]) && OwnVisibleState(sides[1]) && !sides[0].Bounds.IntersectsWith(sides[1].Bounds),
                                                "os dois lados não ficam separados no Controle largo");
                                            foreach (string small in new[] { "cardSlots", "cardSel", "btnSummary" })
                                                Assert(!OwnVisibleState(FormField<Control>(form, small)), small + " apareceu no Controle largo");
                                        }
                                        else
                                        {
                                            Assert(header.Bottom <= core.Top, "o título invade os controles");
                                            Assert(core.Width <= form.LogicalToDeviceUnits(520), "o cartão ampliado foi esticado pela tela inteira");
                                        }
                                        if (open) Assert(!core.Bounds.IntersectsWith(drawer.Bounds), "as colunas se sobrepõem");
                                        foreach (int tab in new[] { 0, 1 })
                                        {
                                            tabs.SelectedIndex = tab; PumpFor(10);
                                            CheckLayout(form, "Controle3517 DPI" + dpi + " rail" + rail + " vaga" + slot + " modo" + mode + " painel" + open + " aba" + tab);
                                        }
                                        Assert(workspace.Content.Height >= core.Bottom,
                                            "a rolagem do Controle termina antes da última ação");
                                        if (open) Assert(workspace.Content.Height >= drawer.Bottom,
                                            "a rolagem do Controle termina antes do painel");
                                    }
                                }
                            }
                        }
                    });
                });
            }
            finally { Draw.TextScale = savedScale; ResetFormState(); }
        }

        private static void TestControlPillRestore3517()
        {
            foreach (bool wide in new[] { false, true })
                foreach (string page in new[] { "controle", "fluxos" })
                    WithControl3517(wide, delegate(MainForm form)
                    {
                        Drawer3517(form, true);
                        FormField<TabStrip>(form, "drawerTabs").SelectedIndex = 1;
                        bool panel = FormField<bool>(form, "_drawerOpen");
                        Equal(!WideFull3518(form), panel, "o painel da janela pequena não segue o tipo de tela");
                        if (page != "controle") GoTo(form, page);
                        PumpFor(20);
                        var bounds = form.Bounds;
                        var slots = FormField<Array>(form, "_slots");
                        var selected = SelectedPath(form);
                        InvokeForm(form, "EnterCompact", new Type[0]); PumpFor(20);
                        Assert(FormField<bool>(form, "_compact") && !OwnVisibleState(form.Bar), "a preparação não virou a pílula");
                        Assert(form.Width < bounds.Width, "a pílula não é menor que a janela de configuração");
                        InvokeForm(form, "ExitCompact", new Type[0]); form.Opacity = 0; PumpFor(30);
                        Equal(bounds.Size, form.Size, "sair da pílula perdeu o tamanho " + page + " wide=" + wide);
                        if (wide) Equal(bounds, form.Bounds, "sair da pílula perdeu os limites maximizado");
                        Equal(page, FormField<string>(form, "_page"), "sair da pílula trocou a página");
                        Equal(panel, FormField<bool>(form, "_drawerOpen"), "sair da pílula mudou o painel escolhido");
                        Equal(1, FormField<TabStrip>(form, "drawerTabs").SelectedIndex, "sair da pílula trocou a aba do painel");
                        Equal(wide, Settings.Load().FlowsWide, "a pílula sobrescreveu a preferência de tamanho");
                        Equal(selected, SelectedPath(form), "a pílula trocou a automação selecionada");
                        Assert(ReferenceEquals(slots, FormField<Array>(form, "_slots")), "a pílula recriou as vagas");
                        Equal(0, (int)typeof(MainForm).GetProperty("RunningCount", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form, null),
                            "uma transição de layout iniciou uma execução");
                    });
        }

        private static void TestControlShortArea3517()
        {
            float savedScale = Draw.TextScale;
            try
            {
                foreach (int dpi in new[] { 96, 120, 144 }) AtDpi(dpi, delegate
                {
                    WithControl3517(true, delegate(MainForm form)
                    {
                        var monitor = Screen.FromControl(form).WorkingArea;
                        var core = FormField<Control>(form, "pnlMain");
                        var drawer = FormField<Control>(form, "pnlDrawer");
                        var workspace = FormField<ScrollHost>(form, "controlWorkspace");
                        var settings = FormField<Settings>(form, "_settings");
                        settings.RailMode = "pinned";
                        InvokeForm(form, "AddSecondSlot", new Type[0]);
                        FormField<MacroPicker>(form, "picker").Close();
                        foreach (var size in new[] { new Size(760, 560), new Size(1024, 640) })
                        {
                            var area = new Rectangle(monitor.Location, size);
                            form.WorkAreaForTests = delegate { return area; };
                            InvokeForm(form, "ApplyLayout", new Type[0]);
                            Drawer3517(form, true);
                            Equal(area, form.Bounds, "ampliar na área curta usou uma altura mínima fora da tela");
                            if (WideFull3518(form))
                            {
                                // 3.6: both sides whole, the rest a scroll away.
                                Assert(!OwnVisibleState(drawer), "o painel da janela pequena apareceu no Controle largo");
                                CheckLayout(form, "Controle largo, área " + size + " DPI" + dpi);
                                workspace.Offset = workspace.MaxOffset;
                                foreach (var side in FormField<RunPane[]>(form, "fullRun"))
                                    Assert(side.Right <= core.Width && core.Top + side.Bottom + workspace.Content.Top <= workspace.ClientSize.Height,
                                        "a rolagem não chega ao fim de um dos lados");
                                workspace.Offset = 0;
                                continue;
                            }
                            Assert(core.Right <= workspace.Content.Width && drawer.Right <= workspace.Content.Width,
                                "as ações saem pela lateral da tela estreita");
                            if (size.Width == 760 || dpi == 144)
                                Assert(drawer.Top >= core.Bottom, "o painel estreito não empilhou abaixo do miolo");
                            Assert(!core.Bounds.IntersectsWith(drawer.Bounds), "empilhar o painel cobriu ações do miolo");
                            if (size.Width == 760)
                                Assert(workspace.MaxOffset > 0, "a preparação curta não exerce a rolagem do painel empilhado");
                            CheckLayout(form, "Controle3517 área " + size + " DPI" + dpi);
                            workspace.Offset = workspace.MaxOffset;
                            Assert(drawer.Bottom + workspace.Content.Top <= workspace.ClientSize.Height,
                                "a rolagem não chega ao fim do painel empilhado");
                            Drawer3517(form, false);
                            Equal(area, form.Bounds, "recolher o painel na tela estreita encolheu a janela");
                            Assert(!OwnVisibleState(drawer), "o painel estreito recolhido continua visível");
                            CheckLayout(form, "Controle3517 área curta sem painel DPI" + dpi);
                            workspace.Offset = 0;
                        }
                        form.WorkAreaForTests = null;
                    });
                });
            }
            finally { Draw.TextScale = savedScale; ResetFormState(); }
        }

        private static void TestMainWindowPolicy3517()
        {
            ResetFormState();
            Assert(!new Settings().AlwaysOnTop, "uma instalação nova ainda fixa a janela principal por padrão");
            WithControl3517(false, delegate(MainForm form)
            {
                Assert(!Z354.TopMost(form.Handle), "a janela principal nova ficou nativamente topmost");
                GoTo(form, "janela"); PumpFor(20);
                var toggle = PageField<ToggleSwitch>(PageOf(form, "janela"), "_top");
                toggle.Checked = true; form.Opacity = 0; PumpFor(20);
                Assert(Z354.TopMost(form.Handle) && Settings.Load().AlwaysOnTop, "ligar Ficar por cima não atualizou o estilo e a preferência");
                toggle.Checked = false; form.Opacity = 0; PumpFor(20);
                Assert(!Z354.TopMost(form.Handle) && !Settings.Load().AlwaysOnTop, "desligar Ficar por cima não removeu o estilo nativo");
            });
            var old = new Settings { AlwaysOnTop = true };
            Assert(old.Save(), "não consegui preparar a preferência antiga de Ficar por cima");
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0; form.Show(); PumpFor(60);
                    Assert(FormField<Settings>(form, "_settings").AlwaysOnTop && Z354.TopMost(form.Handle),
                        "a preferência existente de Ficar por cima foi descartada");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        private static void RunWindowForeground3517(string name, Action test)
        {
            if (!MatchesFilter(name)) return;
            if (Environment.GetEnvironmentVariable("MT_JANELA_3517_REAL") != "1")
            {
                _skipped++;
                Report("  SKIP  " + name + ": exige desktop ativo e PC livre; use MT_JANELA_3517_REAL=1 para conceder foreground à janela de ensaio (sem executar macro)");
                return;
            }
            Run(name, test);
        }

        private static void TestPillLocalFocus3517()
        {
            CheckPillTransitions3517(false);
        }

        private static void TestPillNativeForeground3517()
        {
            CheckPillTransitions3517(true);
        }

        private static void CheckPillTransitions3517(bool realForeground)
        {
            // GetActiveWindow is thread-local, not the desktop foreground.
            // The portable contract deliberately asserts only local focus and
            // UI state. Promotion into the native topmost band is a separate
            // opt-in proof with genuine foreground, bit 8 AND relative z-order.
            // Neither fixture sends input, starts a macro or moves the cursor.
            foreach (bool pin in new[] { false, true })
                foreach (bool minimized in new[] { false, true })
                    WithControl3517(true, delegate(MainForm form)
                    {
                        var settings = FormField<Settings>(form, "_settings");
                        settings.AlwaysOnTop = pin;
                        ((IPageHost)form).ApplyWindow(); form.Opacity = 0;
                        if (realForeground) Equal(pin, Z354.TopMost(form.Handle), "a preparação não aplicou a preferência " + pin);
                        if (minimized) { form.WindowState = FormWindowState.Minimized; PumpFor(20); }
                        using (var game = realForeground ? ForegroundGame3517() : Elsewhere())
                        {
                            if (realForeground) PrepareForegroundGame3517(game, pin, minimized);
                            else { game.Show(); game.Controls[0].Focus(); PumpFor(30); }
                            Equal(game.Handle, GetActiveWindow(), "o jogo de ensaio não ficou ativo; a fronteira de foco não está exercida");
                            InvokeForm(form, "EnterCompact", new Type[0]); PumpFor(20);
                            Assert(FormField<bool>(form, "_compact"), "entrar na pílula não mudou o estado compacto");
                            Equal(FormWindowState.Normal, form.WindowState, "entrar na pílula deixou a janela minimizada");
                            Equal(pin, settings.AlwaysOnTop, "entrar na pílula sobrescreveu a preferência da principal");
                            Equal(game.Handle, GetActiveWindow(), "entrar na pílula roubou o foco ativo local do jogo de ensaio");
                            if (realForeground) CheckPillNativeOrder3517(form, game, "entrada", pin, minimized);
                            // Hover usa o setter real de Opacity: <1 -> 1 reescreve o
                            // ExStyle por outro caminho do Framework, não só UpdateStyles.
                            // Movemos apenas a janela de ensaio, nunca o cursor físico.
                            var pointer = Cursor.Position;
                            var pillBounds = form.Bounds;
                            foreach (bool inside in new[] { true, false, true, false })
                            {
                                form.Location = inside ? new Point(pointer.X - 10, pointer.Y - 10) :
                                    new Point(pointer.X + 300, pointer.Y + 300);
                                InvokeForm(form, "HoverTick", new Type[0]); PumpFor(10);
                                Equal(inside ? 1.0 : settings.CompactOpacity / 100.0, form.Opacity,
                                    "a fronteira não mudou a opacidade da pílula: inside=" + inside);
                                Equal(game.Handle, GetActiveWindow(), "o hover da pílula roubou o foco ativo local do jogo de ensaio");
                                if (realForeground) CheckPillNativeOrder3517(form, game, "hover inside=" + inside, pin, minimized);
                            }
                            form.Bounds = pillBounds;
                            InvokeForm(form, "ExitCompact", new Type[0]); form.Opacity = 0; PumpFor(20);
                            Assert(!FormField<bool>(form, "_compact"), "sair da pílula manteve o estado compacto");
                            Equal(pin, settings.AlwaysOnTop, "sair da pílula sobrescreveu a preferência da principal");
                            Equal(game.Handle, GetActiveWindow(), "sair da pílula roubou o foco ativo local do jogo de ensaio");
                            if (realForeground)
                            {
                                Equal(game.Handle, Native.GetForegroundWindow(), "sair da pílula roubou o foreground real do jogo de ensaio");
                                Equal(pin, Z354.TopMost(form.Handle), "sair da pílula deixou a principal com topmost real errado");
                            }
                            Equal(Screen.FromControl(form).WorkingArea, form.Bounds, "sair da pílula perdeu o tamanho maximizado");
                            game.Hide();
                        }
                    });
        }

        private static void CheckPillNativeOrder3517(MainForm form, Form game, string phase, bool pin, bool minimized)
        {
            string scenario = phase + ", pin=" + pin + ", minimized=" + minimized;
            Equal(game.Handle, Native.GetForegroundWindow(), "a pílula roubou o foreground global: " + scenario);
            Assert(Z354.TopMost(form.Handle), "a pílula não tem WS_EX_TOPMOST nativo: " + scenario);
            Assert(Z354.Above(form.Handle, game.Handle), "a pílula não está acima do jogo na pilha nativa: " + scenario);
        }

        private const long ForegroundPromptLimitMs3517 = 45000;
        private static Form _foregroundPrompt3517;
        private static System.Diagnostics.Stopwatch _foregroundPromptClock3517;

        // This exception belongs only to the visible manual prompt, never to
        // MainForm, another test window or a run without both explicit opt-ins.
        // The monotonic clock is armed before Show and cleared in finally.
        private static bool ForegroundPromptGuardExempt3517(Form form)
        {
            return ForegroundPromptGuardPolicy3517(form, _foregroundPromptClock3517 == null
                ? (long?)null : _foregroundPromptClock3517.ElapsedMilliseconds);
        }

        private static bool ForegroundPromptGuardPolicy3517(Form form, long? elapsedMilliseconds)
        {
            return form is ForegroundGameForm3517 && ReferenceEquals(form, _foregroundPrompt3517) &&
                Environment.GetEnvironmentVariable("MT_JANELA_3517_REAL") == "1" &&
                Environment.GetEnvironmentVariable("MT_JANELA_3517_CLIQUE") == "1" &&
                elapsedMilliseconds.HasValue && elapsedMilliseconds.Value >= 0 &&
                elapsedMilliseconds.Value < ForegroundPromptLimitMs3517;
        }

        private static void TestForegroundPromptGuard3517()
        {
            var savedPrompt = _foregroundPrompt3517;
            var savedClock = _foregroundPromptClock3517;
            string savedReal = Environment.GetEnvironmentVariable("MT_JANELA_3517_REAL");
            string savedClick = Environment.GetEnvironmentVariable("MT_JANELA_3517_CLIQUE");
            var clock = new System.Diagnostics.Stopwatch();
            try
            {
                using (var prompt = new ForegroundGameForm3517())
                using (var other = new Form())
                using (var main = new MainForm())
                {
                    clock.Start();
                    _foregroundPrompt3517 = prompt;
                    _foregroundPromptClock3517 = clock;
                    Environment.SetEnvironmentVariable("MT_JANELA_3517_REAL", "1");
                    Environment.SetEnvironmentVariable("MT_JANELA_3517_CLIQUE", "1");
                    Assert(ForegroundPromptGuardExempt3517(prompt), "o prompt exato com dois opt-ins e relógio vivo não foi isento");
                    Assert(!ForegroundPromptGuardExempt3517(other), "a exceção manual isentou outra Form");
                    Assert(!ForegroundPromptGuardExempt3517(main), "a exceção manual isentou a janela principal");
                    Assert(ForegroundPromptGuardPolicy3517(prompt, ForegroundPromptLimitMs3517 - 1), "o prazo foi encerrado antes de 45 s");
                    Assert(!ForegroundPromptGuardPolicy3517(prompt, ForegroundPromptLimitMs3517), "o prazo exato de 45 s ainda concede a exceção");
                    Assert(!ForegroundPromptGuardPolicy3517(prompt, ForegroundPromptLimitMs3517 + 1), "o prazo expirado ainda concede a exceção");
                    Assert(!ForegroundPromptGuardPolicy3517(prompt, -1), "um relógio inválido concede a exceção");
                    _foregroundPromptClock3517 = null;
                    Assert(!ForegroundPromptGuardExempt3517(prompt), "relógio ausente concede a exceção");
                    _foregroundPromptClock3517 = clock;
                    _foregroundPrompt3517 = other;
                    Assert(!ForegroundPromptGuardExempt3517(other), "uma Form que não é o prompt foi isenta mesmo sendo a referência guardada");
                    _foregroundPrompt3517 = main;
                    Assert(!ForegroundPromptGuardExempt3517(main), "a janela principal foi isenta mesmo sendo a referência guardada");
                    _foregroundPrompt3517 = prompt;
                    foreach (var missing in new[] { "MT_JANELA_3517_REAL", "MT_JANELA_3517_CLIQUE" })
                    {
                        Environment.SetEnvironmentVariable(missing, null);
                        Assert(!ForegroundPromptGuardExempt3517(prompt), "a exceção não exige " + missing);
                        Environment.SetEnvironmentVariable(missing, "1");
                    }
                    Environment.SetEnvironmentVariable("MT_JANELA_3517_REAL", null);
                    Environment.SetEnvironmentVariable("MT_JANELA_3517_CLIQUE", null);
                    Assert(!ForegroundPromptGuardExempt3517(prompt), "sem opt-ins ainda houve exceção de visibilidade");
                }
            }
            finally
            {
                clock.Stop();
                _foregroundPrompt3517 = savedPrompt;
                _foregroundPromptClock3517 = savedClock;
                Environment.SetEnvironmentVariable("MT_JANELA_3517_REAL", savedReal);
                Environment.SetEnvironmentVariable("MT_JANELA_3517_CLIQUE", savedClick);
            }
        }

        private sealed class ForegroundGameForm3517 : Form
        {
            internal bool PromptAboveOthers;
            protected override CreateParams CreateParams
            {
                get
                {
                    var cp = base.CreateParams;
                    if (PromptAboveOthers) cp.ExStyle |= Native.WS_EX_TOPMOST;
                    else cp.ExStyle &= ~Native.WS_EX_TOPMOST;
                    return cp;
                }
            }
        }

        private static void PrepareForegroundGame3517(Form game, bool pin, bool minimized)
        {
            var prompt = (ForegroundGameForm3517)game;
            bool manual = prompt.PromptAboveOthers;
            bool prepared = false;
            if (manual)
            {
                Assert(_foregroundPrompt3517 == null, "já existe uma espera manual de foreground");
                _foregroundPrompt3517 = game;
                _foregroundPromptClock3517 = System.Diagnostics.Stopwatch.StartNew();
            }
            try
            {
                game.Show(); game.Controls[0].Focus(); PumpFor(30);
                // Show may already have acquired foreground. The boundary is
                // the actual foreground, not a redundant API request's return.
                var foregroundBefore = Native.GetForegroundWindow();
                if (foregroundBefore != game.Handle)
                {
                    bool requested = Native.SetForegroundWindow(game.Handle);
                    PumpFor(25);
                    if (Native.GetForegroundWindow() != game.Handle && manual)
                    {
                        Report("  AGUARDANDO  Clique na pequena janela 'MacroTouch: teste de janela', no alto à esquerda (até 45 s; sem executar macro).");
                        while (Native.GetForegroundWindow() != game.Handle && ForegroundPromptGuardExempt3517(game))
                            PumpFor(50);
                    }
                    var foregroundAfter = Native.GetForegroundWindow();
                    Assert(foregroundAfter == game.Handle,
                        "não foi possível preparar foreground real: request=" + requested +
                        ", beforeHWND=0x" + foregroundBefore.ToInt64().ToString("X") +
                        ", beforePID=" + Native.ProcessIdOfWindow(foregroundBefore) +
                        ", afterHWND=0x" + foregroundAfter.ToInt64().ToString("X") +
                        ", afterPID=" + Native.ProcessIdOfWindow(foregroundAfter) +
                        ", gameHWND=0x" + game.Handle.ToInt64().ToString("X") +
                        ", gamePID=" + Native.ProcessIdOfWindow(game.Handle) +
                        ", pin=" + pin + ", minimized=" + minimized);
                }
                Equal(game.Handle, Native.GetForegroundWindow(), "a fronteira exige foreground real, não só janela ativa da thread");
                // The temporary pin only makes the manual prompt findable.
                // Remove it without activation before testing the real pill;
                // neither its bit nor its band may affect the strict proof.
                if (manual)
                {
                    prompt.PromptAboveOthers = false;
                    Assert(Native.SetWindowPos(game.Handle, Native.HWND_NOTOPMOST, 0, 0, 0, 0,
                        Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE),
                        "não consegui retirar o pin temporário da janela de ensaio");
                    Assert(!Z354.TopMost(game.Handle), "a janela de ensaio manteve WS_EX_TOPMOST após a espera manual");
                    Equal(game.Handle, Native.GetForegroundWindow(), "retirar o pin temporário perdeu o foreground do ensaio");
                }
                // Keep the real HWND in foreground, only hide its pixels.
                game.Opacity = 0;
                Assert(!Z354.TopMost(game.Handle), "a opacidade repôs o pin temporário da janela de ensaio");
                Equal(game.Handle, Native.GetForegroundWindow(), "ficar transparente perdeu o foreground real do ensaio");
                prepared = true;
            }
            finally
            {
                if (manual)
                {
                    try
                    {
                        prompt.PromptAboveOthers = false;
                        if (game.IsHandleCreated && !game.IsDisposed)
                        {
                            Native.SetWindowPos(game.Handle, Native.HWND_NOTOPMOST, 0, 0, 0, 0,
                                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
                            if (!prepared) game.Hide();
                        }
                    }
                    finally
                    {
                        _foregroundPromptClock3517.Stop();
                        _foregroundPromptClock3517 = null;
                        _foregroundPrompt3517 = null;
                        _onScreenSince.Remove(game);
                    }
                }
            }
        }

        private static Form ForegroundGame3517()
        {
            var area = Screen.PrimaryScreen.WorkingArea;
            var form = new ForegroundGameForm3517 {
                FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = true,
                StartPosition = FormStartPosition.Manual,
                Bounds = new Rectangle(area.Left + 24, area.Top + 24, 220, 80),
                Text = "MacroTouch: teste de janela (sem executar macro)",
                PromptAboveOthers = Environment.GetEnvironmentVariable("MT_JANELA_3517_REAL") == "1" &&
                    Environment.GetEnvironmentVariable("MT_JANELA_3517_CLIQUE") == "1"
            };
            form.Controls.Add(new Button { Text = "Teste de janela — sem executar macro", Dock = DockStyle.Fill });
            return form;
        }

        private static void TestMainWindowMinimize3517()
        {
            foreach (bool wide in new[] { false, true })
                WithControl3517(wide, delegate(MainForm form)
                {
                    foreach (var page in new[] { "controle", "biblioteca", "fluxos", "janela" })
                    {
                        GoTo(form, page); PumpFor(15);
                        var prior = form.Size;
                        Assert((Z354.GetWindowLong(form.Handle, -16 /* GWL_STYLE */) & 0x00020000 /* WS_MINIMIZEBOX */) != 0,
                            "a janela " + page + " não oferece minimizar ao Windows");
                        SendMessage(form.Handle, 0x0112 /* WM_SYSCOMMAND */, (IntPtr)0xF020 /* SC_MINIMIZE */, IntPtr.Zero);
                        PumpFor(30);
                        Equal(FormWindowState.Minimized, form.WindowState, "o comando nativo de minimizar foi ignorado em " + page);
                        SendMessage(form.Handle, 0x0112, (IntPtr)0xF120 /* SC_RESTORE */, IntPtr.Zero);
                        PumpFor(40);
                        Equal(FormWindowState.Normal, form.WindowState, "o comando nativo de restaurar não voltou em " + page);
                        Equal(prior, form.Size, "minimizar/restaurar mudou o tamanho de " + page);
                        Equal(page, FormField<string>(form, "_page"), "minimizar/restaurar mudou a página");
                        Equal(wide, Settings.Load().FlowsWide, "minimizar/restaurar mudou a preferência global");
                        if (wide) Equal(Screen.FromControl(form).WorkingArea, form.Bounds, "restaurar perdeu a área maximizada");
                    }
                });
        }

        private static void TestWindowHandlePolicy3517()
        {
            foreach (bool pin in new[] { false, true })
                foreach (bool pill in new[] { false, true })
                    WithControl3517(true, delegate(MainForm form)
                    {
                        var settings = FormField<Settings>(form, "_settings");
                        settings.AlwaysOnTop = pin;
                        ((IPageHost)form).ApplyWindow(); form.Opacity = 0;
                        if (pill) { InvokeForm(form, "EnterCompact", new Type[0]); PumpFor(20); }
                        using (var game = Elsewhere())
                        {
                            game.Show(); game.Controls[0].Focus(); PumpFor(30);
                            Equal(game.Handle, GetActiveWindow(), "a preparação de recriação não deixou o jogo de ensaio ativo");
                            typeof(Control).GetMethod("RecreateHandle", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, null);
                            PumpFor(30);
                            Assert(form.IsHandleCreated && Z354.TopMost(form.Handle) == (pin || pill),
                                "a recriação perdeu a política nativa de z-order pin=" + pin + " pill=" + pill);
                            Equal(game.Handle, GetActiveWindow(), "recriar o handle roubou o foco do jogo de ensaio");
                            if (pill)
                            {
                                InvokeForm(form, "ExitCompact", new Type[0]); form.Opacity = 0; PumpFor(20);
                                Equal(pin, Z354.TopMost(form.Handle), "sair da pílula após recriar o handle deixou topmost errado");
                                Equal(game.Handle, GetActiveWindow(), "sair da pílula após recriar o handle roubou foco");
                            }
                            game.Hide();
                        }
                    });
        }

        private static int EventCount3517(Control control, string keyName)
        {
            var key = typeof(Control).GetField(keyName, BindingFlags.Static | BindingFlags.NonPublic);
            Assert(key != null, "o Framework desta máquina não expõe a chave de evento " + keyName + " para verificar inscrições");
            var events = (EventHandlerList)typeof(Component).GetProperty("Events", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(control, null);
            var handler = events[key.GetValue(null)] as Delegate;
            return handler == null ? 0 : handler.GetInvocationList().Length;
        }

        private static void TestControlTracking3517()
        {
            WithControl3517(true, delegate(MainForm form)
            {
                var play = FormField<Control>(form, "btnPlay");
                var core = FormField<Control>(form, "pnlMain");
                var workspace = FormField<ScrollHost>(form, "controlWorkspace");
                int firstFocus = EventCount3517(play, "EventGotFocus"), firstAdded = EventCount3517(core, "EventControlAdded");
                Assert(firstFocus > 0 && firstAdded > 0, "a preparação não tem a observação de foco/filhos do ScrollHost");
                for (int i = 0; i < 5; i++)
                {
                    ClickControl(Maximize3517(form)); PumpFor(15);
                    Assert(core.Parent == form, "restaurar não retirou o miolo do host rolável");
                    ClickControl(Maximize3517(form)); PumpFor(15);
                    Assert(core.Parent == workspace.Content, "ampliar não pôs o miolo de volta no host");
                    Equal(firstFocus, EventCount3517(play, "EventGotFocus"), "alternar o Controle acumulou handlers de GotFocus");
                    Equal(firstAdded, EventCount3517(core, "EventControlAdded"), "alternar o Controle acumulou handlers de ControlAdded");
                }
            });
            using (var oldHost = new ScrollHost { Size = new Size(260, 140), ContentHeight = 600 })
            using (var newHost = new ScrollHost { Size = new Size(260, 140), ContentHeight = 600 })
            using (var button = new IconButton { Caption = "Teste", Bounds = new Rectangle(8, 440, 140, 30) })
            {
                int initial = EventCount3517(button, "EventGotFocus");
                oldHost.Content.Controls.Add(button);
                Equal(initial + 1, EventCount3517(button, "EventGotFocus"), "adicionar o campo não o inscreveu uma vez");
                oldHost.Offset = 100;
                newHost.Content.Controls.Add(button);
                Equal(initial + 1, EventCount3517(button, "EventGotFocus"), "reparentear manteve a inscrição do host antigo");
                typeof(Control).GetMethod("OnGotFocus", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(button, new object[] { EventArgs.Empty });
                Equal(100, oldHost.Offset, "o foco de um campo removido moveu o host antigo");
                oldHost.Reveal(button);
                Equal(100, oldHost.Offset, "um Reveal atrasado de campo removido moveu o host antigo");
                Assert(newHost.Offset > 0, "a preparação não exerceu Reveal no novo host");
                newHost.Content.Controls.Remove(button);
                Equal(initial, EventCount3517(button, "EventGotFocus"), "remover o campo não desinscreveu o host novo");
            }
        }

        private static void TestControlDrawerFocus3517()
        {
            string path = SaveMacro(StepsMacro("Controle3517 foco", "desktop"), "controle3517-foco");
            try { foreach (bool wide in new[] { false, true })
                WithControl3517(wide, delegate(MainForm form)
                {
                    if (wide) NarrowArea3517(form);
                    // (The first page, with nothing chosen, has neither Rodar nor the summary.)
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                    var play = FormField<Control>(form, "btnPlay");
                    var speed = FormField<Control>(form, "segSpeed");
                    Drawer3517(form, true);
                    speed.Select(); PumpFor(20);
                    Equal(speed, KeyboardFocus.Remembered(form), "a preparação não deixou o campo do painel selecionado");
                    Drawer3517(form, false);
                    var summary = FormField<Control>(form, "btnSummary");
                    Assert(OwnVisibleState(summary), "recolher o painel não deixou visível o que o reabre");
                    Equal(summary, KeyboardFocus.Remembered(form), "recolher deixou o teclado num campo escondido do painel");
                    Drawer3517(form, true);
                    play.Select(); PumpFor(20);
                    Equal(play, KeyboardFocus.Remembered(form), "a preparação não deixou o foco fora do painel");
                    Drawer3517(form, false);
                    Equal(play, KeyboardFocus.Remembered(form), "recolher mudou o foco que estava fora do painel");
                    Drawer3517(form, true);
                    speed.Select(); PumpFor(15);
                    using (var game = Elsewhere())
                    {
                        game.Show(); game.Controls[0].Focus(); PumpFor(25);
                        Equal(game.Handle, GetActiveWindow(), "a preparação de recolher atrás do jogo não o deixou ativo");
                        Drawer3517(form, false);
                        Equal(summary, KeyboardFocus.Remembered(form), "recolher atrás do jogo não preparou o resumo para o retorno do teclado");
                        Equal(game.Handle, GetActiveWindow(), "recolher o painel ativou a janela principal atrás do jogo");
                        game.Hide();
                    }
                }); }
            finally { DeleteMacros("controle3517-foco"); }
        }

        private static void TestControlPictures3517()
        {
            string root = Environment.GetEnvironmentVariable("MT_CONTROLE_3517_QA");
            Assert(!string.IsNullOrWhiteSpace(root) && Path.IsPathRooted(root), "a pasta QA precisa ser um caminho absoluto explícito");
            string output = Path.Combine(Path.GetFullPath(root), "controle-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(output);
            string pc = SaveMacro(StepsMacro("Macro de exemplo", "desktop"), "controle3517-qa-pc");
            string emu = SaveMacro(StepsMacro("Macro do emulador", "emulator"), "controle3517-qa-emu");
            Action<MainForm, string> picture = delegate(MainForm form, string name)
            {
                using (var bitmap = new Bitmap(form.ClientSize.Width, form.ClientSize.Height))
                {
                    form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                    bitmap.Save(Path.Combine(output, name + ".png"), ImageFormat.Png);
                }
            };
            float savedScale = Draw.TextScale;
            try
            {
                WithControl3517(true, delegate(MainForm form)
                {
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, pc);
                    InvokeForm(form, "AddSecondSlot", new Type[0]);
                    FormField<MacroPicker>(form, "picker").Close();
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, emu);
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 0);
                    var settings = FormField<Settings>(form, "_settings");
                    settings.RailMode = "pinned";
                    ((IPageHost)form).ApplyTheme();
                    InvokeForm(form, "ApplyLayout", new Type[0]);
                    Drawer3517(form, true);
                    picture(form, "01-ampliado-painel-escuro");
                    Drawer3517(form, false);
                    picture(form, "02-ampliado-recolhido-escuro");
                    settings.ThemeName = "Meia-noite"; settings.AccentHex = "#00E5E5";
                    ((IPageHost)form).ApplyTheme();
                    Drawer3517(form, true);
                    picture(form, "03-ampliado-painel-cyan");
                    ClickControl(Maximize3517(form)); PumpFor(30);
                    picture(form, "04-normal-painel-cyan");
                    Drawer3517(form, false);
                    picture(form, "05-normal-recolhido-cyan");
                });
                AtDpi(144, delegate
                {
                    WithControl3517(true, delegate(MainForm form)
                    {
                        var monitor = Screen.FromControl(form).WorkingArea;
                        form.WorkAreaForTests = delegate { return new Rectangle(monitor.Location, new Size(1024, 640)); };
                        InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, pc);
                        FormField<Settings>(form, "_settings").RailMode = "pinned";
                        InvokeForm(form, "ApplyLayout", new Type[0]);
                        Drawer3517(form, true);
                        picture(form, "06-area-curta-150-inicio");
                        var workspace = FormField<ScrollHost>(form, "controlWorkspace");
                        workspace.Offset = workspace.MaxOffset;
                        picture(form, "07-area-curta-150-fim");
                    });
                });
                Assert(Directory.GetFiles(output, "*.png").Length == 7, "a QA não produziu as sete vistas solicitadas");
                Report("  QA3517  " + output);
            }
            finally
            {
                Draw.TextScale = savedScale;
                DeleteMacros("controle3517-qa-pc", "controle3517-qa-emu");
                ResetFormState();
            }
        }

        private static void TestControlPicker3517()
        {
            float savedScale = Draw.TextScale;
            var names = new string[10];
            string here = null;
            try
            {
                for (int i = 0; i < names.Length; i++)
                {
                    names[i] = "controle3517-picker-" + i;
                    string made = SaveMacro(StepsMacro("Macro de escolha " + i, "desktop"), names[i]);
                    if (i == 0) here = made;
                }
                AtDpi(144, delegate
                {
                    WithControl3517(true, delegate(MainForm form)
                    {
                        var monitor = Screen.FromControl(form).WorkingArea;
                        form.WorkAreaForTests = delegate { return new Rectangle(monitor.Location, new Size(1024, 640)); };
                        InvokeForm(form, "ApplyLayout", new Type[0]);
                        InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, here);   // Trocar is not on the first page
                        var workspace = FormField<ScrollHost>(form, "controlWorkspace");
                        var core = FormField<Control>(form, "pnlMain");
                        var swap = FormField<Control>(form, "btnSwap");
                        var picker = FormField<MacroPicker>(form, "picker");
                        workspace.Offset = 0;
                        swap.Select(); PumpFor(20);
                        InvokeForm(form, "OpenPicker", new[] { typeof(Control) }, swap); PumpFor(25);
                        Assert(OwnVisibleState(picker), "Trocar não abriu a lista no Controle rolável");
                        Assert(picker.Left >= 0 && picker.Top >= 0 && picker.Right <= core.ClientSize.Width && picker.Bottom <= core.ClientSize.Height,
                            "a lista de Trocar saiu do próprio miolo");
                        var viewport = workspace.RectangleToScreen(workspace.ClientRectangle);
                        var listRect = picker.RectangleToScreen(picker.ClientRectangle);
                        Assert(viewport.Contains(listRect), "a lista de Trocar ficou parcialmente fora do viewport rolável: " + listRect + " em " + viewport);
                        var original = SelectedPath(form);
                        Key3516(picker, Keys.Escape);
                        Assert(!OwnVisibleState(picker), "Esc não fechou a lista de Trocar");
                        Equal(swap, KeyboardFocus.Remembered(form), "Esc não devolveu o teclado a Trocar");
                        Equal(original, SelectedPath(form), "Esc alterou a automação selecionada");
                        InvokeForm(form, "OpenPicker", new[] { typeof(Control) }, swap); PumpFor(20);
                        Key3516(picker, Keys.Home); Key3516(picker, Keys.Down);   // the first is the one already here
                        int cursor = PageField<int>(picker, "_cursor");
                        var rows = PageField<System.Collections.IList>(picker, "_rows");
                        Assert(cursor >= 0 && cursor < rows.Count, "Home e ↓ não selecionaram uma automação da lista");
                        var entry = (LibraryEntry)rows[cursor].GetType().GetField("Entry").GetValue(rows[cursor]);
                        Assert(entry.Path != original, "o cursor ficou no macro que já está aqui (a sonda não provaria nada)");
                        Key3516(picker, Keys.Enter); PumpFor(20);
                        Assert(!OwnVisibleState(picker), "Enter não fechou a lista depois de escolher");
                        Equal(entry.Path, SelectedPath(form), "Enter não colocou o macro escolhido na vaga");
                        Equal(0, (int)typeof(MainForm).GetProperty("RunningCount", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form, null),
                            "escolher na lista iniciou uma execução");
                    });
                });
            }
            finally { Draw.TextScale = savedScale; DeleteMacros(names); ResetFormState(); }
        }

        private static Rectangle RailNavigation3517(RailBar rail)
        {
            return (Rectangle)typeof(RailBar).GetProperty("NavigationArea", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(rail, null);
        }

        private static Rectangle[] RailRows3517(RailBar rail)
        {
            return (Rectangle[])typeof(RailBar).GetMethod("EntryRects", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(rail, null);
        }

        private static int RailAt3517(RailBar rail, string key)
        {
            for (int i = 0; i < rail.Entries.Count; i++) if (rail.Entries[i].Key == key) return i;
            throw new InvalidOperationException("a preparação não tem a entrada do trilho " + key);
        }

        private static void TestControlShortRail3517()
        {
            float savedScale = Draw.TextScale;
            try
            {
                foreach (int dpi in new[] { 120, 144 }) AtDpi(dpi, delegate
                {
                    WithControl3517(true, delegate(MainForm form)
                    {
                        var screen = Screen.FromControl(form).WorkingArea;
                        var area = new Rectangle(screen.Location, new Size(760, 560));
                        form.WorkAreaForTests = delegate { return area; };
                        var settings = FormField<Settings>(form, "_settings");
                        settings.RailMode = "pinned";
                        InvokeForm(form, "ApplyLayout", new Type[0]);
                        var rail = FormField<RailBar>(form, "rail");
                        int help = RailAt3517(rail, "ajuda"), appearance = RailAt3517(rail, "aparencia");
                        rail.NavigationOffset = 0;
                        var hidden = RailRows3517(rail)[help];
                        Assert(!RailNavigation3517(rail).Contains(hidden), "a preparação não é um trilho que precisa rolar");
                        var hit = typeof(RailBar).GetMethod("HitTest", BindingFlags.Instance | BindingFlags.NonPublic);
                        var foot = (Rectangle)typeof(RailBar).GetMethod("FootButton", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(rail, null);
                        int underFoot = (int)hit.Invoke(rail, new object[] { new Point(foot.Left + foot.Width / 2, foot.Top + foot.Height / 2) });
                        Assert(underFoot < 0, "o ponto do rodapé foi tratado como um item oculto atrás dele");
                        int pinEvents = 0;
                        EventHandler pin = delegate { pinEvents++; };
                        rail.PinClicked += pin;
                        MouseOn(rail, "OnMouseDown", MouseButtons.Left, foot.Left + foot.Width / 2, foot.Top + foot.Height / 2);
                        rail.PinClicked -= pin;
                        Equal(1, pinEvents, "o rodapé fixo perdeu sua ação no trilho curto");
                        Equal("controle", FormField<string>(form, "_page"), "clicar no rodapé abriu um item oculto");
                        // The real pin action changed pinned to hover. Restore
                        // pinned to test its keyboard stops, including the foot.
                        settings.RailMode = "pinned";
                        InvokeForm(form, "ApplyLayout", new Type[0]);
                        rail.Select();
                        Key3516(rail, Keys.End); Key3516(rail, Keys.Up);
                        Equal(help, rail.KeyboardCursor, "End/↑ não chegou à Ajuda antes do rodapé");
                        Assert(rail.NavigationOffset > 0 && RailNavigation3517(rail).Contains(RailRows3517(rail)[help]),
                            "o teclado não revelou a Ajuda inteira no viewport do trilho");
                        Key3516(rail, Keys.Enter);
                        Equal("ajuda", FormField<string>(form, "_page"), "Enter na Ajuda revelada não navegou");
                        Equal(area, form.Bounds, "navegar pelo trilho curto mudou a área maximizada");
                        GoTo(form, "controle");
                        rail.NavigationOffset = 0;
                        var wheel = typeof(Control).GetMethod("OnMouseWheel", BindingFlags.Instance | BindingFlags.NonPublic);
                        for (int i = 0; i < 12; i++) wheel.Invoke(rail, new object[] { new MouseEventArgs(MouseButtons.None, 0, rail.Width / 2, rail.Height / 2, -120) });
                        Assert(rail.NavigationOffset > 0, "a roda não rolou o trilho curto");
                        var appearanceRow = RailRows3517(rail)[appearance];
                        Assert(RailNavigation3517(rail).Contains(appearanceRow), "a roda não alcança a entrada Aparência inteira");
                        var point = new Point(appearanceRow.Left + appearanceRow.Width / 2, appearanceRow.Top + appearanceRow.Height / 2);
                        Equal(appearance, (int)hit.Invoke(rail, new object[] { point }), "o hit test não acompanha a posição rolada de Aparência");
                        MouseOn(rail, "OnMouseDown", MouseButtons.Left, point.X, point.Y);
                        Equal("aparencia", FormField<string>(form, "_page"), "clicar em Aparência depois da roda abriu outra página");
                        Assert(rail.CutReport() == null, "o trilho com viewport rolável continua reportando corte: " + rail.CutReport());
                    });
                });
            }
            finally { Draw.TextScale = savedScale; ResetFormState(); }
        }

        private static void TestControlRailWidthScroll3517()
        {
            float savedScale = Draw.TextScale;
            try
            {
                AtDpi(144, delegate
                {
                    WithControl3517(true, delegate(MainForm form)
                    {
                        var screen = Screen.FromControl(form).WorkingArea;
                        form.WorkAreaForTests = delegate { return new Rectangle(screen.Location, new Size(760, 560)); };
                        FormField<Settings>(form, "_settings").RailMode = "hover";
                        InvokeForm(form, "ApplyLayout", new Type[0]);
                        var rail = FormField<RailBar>(form, "rail");
                        int help = RailAt3517(rail, "ajuda"), control = RailAt3517(rail, "controle");
                        FormField<ControlWelcome>(form, "fullWelcome").Record.Select(); PumpFor(20);
                        Assert(!rail.Focused, "a preparação deixou o foco no trilho, não fora dele");
                        rail.NavigationOffset = int.MaxValue;
                        int offset = rail.NavigationOffset;
                        Assert(offset > 0 && RailNavigation3517(rail).Contains(RailRows3517(rail)[help]),
                            "a preparação não rolou manualmente até a Ajuda inteira");
                        // PlaceRail's tween changes these physical widths,
                        // while the selected page and vertical view stay put.
                        for (int i = 0; i < 3; i++)
                        {
                            rail.Width = (int)Math.Round(RailBar.OpenWidth * rail.DeviceDpi / 96.0);
                            Equal(offset, rail.NavigationOffset, "abrir a largura do trilho saltou a rolagem manual para a seleção");
                            rail.Width = (int)Math.Round(RailBar.ClosedWidth * rail.DeviceDpi / 96.0);
                            Equal(offset, rail.NavigationOffset, "recolher a largura do trilho saltou a rolagem manual para a seleção");
                            rail.Selected = "controle";
                            Equal(offset, rail.NavigationOffset, "repetir a seleção atual apagou a rolagem manual");
                            Assert(RailNavigation3517(rail).Contains(RailRows3517(rail)[help]), "a Ajuda saiu da vista durante o tween de largura");
                        }
                        // A real change of vertical space is different: reveal
                        // the selected page, or the cursor when keyboard-owned.
                        rail.Height -= 20;
                        Assert(RailNavigation3517(rail).Contains(RailRows3517(rail)[control]),
                            "mudar a altura deixou a seleção fora da vista do trilho");
                        rail.Focus(); PumpFor(20);
                        Assert(rail.Focused, "a contraprova não deu o foco real ao trilho");
                        Key3516(rail, Keys.End); Key3516(rail, Keys.Up);
                        Equal(help, rail.KeyboardCursor, "a contraprova não deixou o cursor de teclado na Ajuda");
                        rail.NavigationOffset = 0;
                        Assert(!RailNavigation3517(rail).Contains(RailRows3517(rail)[help]), "a contraprova não ocultou a Ajuda em foco");
                        rail.Height -= 20;
                        Assert(RailNavigation3517(rail).Contains(RailRows3517(rail)[help]),
                            "mudar a altura não revelou o cursor em foco do trilho");
                    });
                });
            }
            finally { Draw.TextScale = savedScale; ResetFormState(); }
        }
    }
}
