using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.5.18: the approved study "Controle ampliado", built as a layout of the
    // same controls. The real MainForm, hidden; no group starts a macro, sends
    // game input, records, moves the physical cursor or asks ADB anything.
    internal static partial class RegressionTests
    {
        private static void RegisterControls3518Tests()
        {
            Run("3.5.18 Controle ampliado: vagas lado a lado em metades, a 2ª vaga do mesmo tamanho e a ação no cartão da vaga escolhida", TestWideSlots3518);
            Run("3.5.18 Controle ampliado: cartão em grade, Rodar e os botões embaixo, o canto do ícone livre e o estado com os chips numa linha", TestWideHero3518);
            Run("3.5.18 Controle ampliado: O que ele faz mostra os passos do macro só leitura, rola sem levar a página e usa duas colunas sem o painel", TestWideSteps3518);
            Run("3.5.18 Controle ampliado: painel recolhido mostra Como roda no cartão com as palavras do painel e o botão reabre o painel", TestWideRunSummary3518);
            Run("3.5.18 Controle ampliado: autoclique mostra intervalo, botão, onde e janela com os fatos de Detalhes e sem Regravar", TestWideAutoClick3518);
            Run("3.5.18 Controle ampliado: vaga vazia oferece Biblioteca e Autoclique pelos caminhos de Trocar e de Modo, e Gravar segue o botão do cartão", TestWideEmpty3518);
            Run("3.5.18 Controle ampliado: sem cortes nem sobreposições a 100/125/150% em 1366×728 e 1200×700; área estreita volta à coluna da 3.5.17", TestWideMatrix3518);
            Run("3.5.18 Controle: o chip diz 'Segue a janela do jogo' só no ampliado e volta ao tamanho da tela no normal", TestWideChip3518);
            Run("3.5.18 Tabela de passos: só leitura não seleciona, duas colunas continuam a numeração, largura estica as colunas e o editor fica como era", TestStepListModes3518);
            Run("3.5.18 Controle: a tecla da vaga é a mesma no cartão da vaga, no Rodar, em Detalhes e no Como roda", TestSlotKeys3518);
            Run("3.5.18 Controle ampliado: a 125% o painel que não cabe ao lado abre embaixo e já aparece na tela", TestWideStackedDrawer3518);
            Run("3.5.18 Texto: o espaço no fim de 'Tela do PC · ' conta na medida da linha do cartão", TestTrailingSpace3518);
            Run("3.5.18 JSON por valor: chaves em outra ordem continuam iguais, ordem das listas e valores ainda contam, e os pontos do app comparam por valor", TestJsonCanon3518);
            Run("3.5.18 Controle ampliado: fluxo na vaga mostra os passos do principal, a linha do fluxo e Ver no mapa abre a página Fluxos", TestWideFlow3518);
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MT_CONTROLE_3518_QA")))
                Run("3.5.18 QA: capturas do Controle ampliado (estudo aprovado, controles reais)", TestControlPictures3518);
        }

        private static readonly Size Laptop3518 = new Size(1366, 728);

        private static bool WideFull3518(MainForm form)
        {
            return (bool)typeof(MainForm).GetProperty("WideFull", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form, null);
        }

        private static Control DrawerOpener3518(MainForm form)
        {
            return (Control)typeof(MainForm).GetProperty("DrawerOpener", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form, null);
        }

        private static MainForm.WideContent Content3518(MainForm form)
        {
            return (MainForm.WideContent)typeof(MainForm).GetProperty("CurrentWideContent", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form, null);
        }

        private static Macro SelectedMacro3518(MainForm form)
        {
            var slots = FormField<Array>(form, "_slots");
            var slot = slots.GetValue(FormField<int>(form, "_sel"));
            return (Macro)slot.GetType().GetField("Macro").GetValue(slot);
        }

        // The emulator's chip is never asked over ADB here: the flag the
        // check raises while it runs keeps it from starting.
        private static void NoAdbCheck3518(MainForm form)
        {
            typeof(MainForm).GetField("_emuChecking", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(form, true);
        }

        // The wide Controle in a work area of `area` (the user's screen is
        // 1366×768 with its taskbar: 1366×728), whatever monitor runs the test.
        private static void WithWide3518(Size area, Action<MainForm> action)
        {
            WithControl3517(true, delegate(MainForm form)
            {
                NoAdbCheck3518(form);
                var monitor = Screen.FromControl(form).WorkingArea;
                form.WorkAreaForTests = delegate { return new Rectangle(monitor.Location, area); };
                InvokeForm(form, "ApplyLayout", new Type[0]);
                PumpFor(20);
                try { action(form); }
                finally { form.WorkAreaForTests = null; }
            });
        }

        // A screen macro tied to a game that is "open": the test's own
        // process, so the chip can say the game is running.
        private static Macro BoundMacro3518(string name)
        {
            var m = StepsMacro(name, "desktop");
            using (var me = Process.GetCurrentProcess()) m.AppProcess = me.ProcessName + ".exe";
            m.AppName = "Roblox";
            m.CoordinateMode = "client";
            m.WindowWidth = 1366;
            m.WindowHeight = 768;
            return m;
        }

        private static bool Wheel3518(Control c, int delta)
        {
            var e = new HandledMouseEventArgs(MouseButtons.None, 0, c.Width / 2, c.Height / 2, delta);
            typeof(Control).GetMethod("OnMouseWheel", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(c, new object[] { e });
            return e.Handled;
        }

        private static void MouseDown3518(Control c, Point at)
        {
            typeof(Control).GetMethod("OnMouseDown", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(c, new object[] { new MouseEventArgs(MouseButtons.Left, 1, at.X, at.Y, 0) });
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr SendMessage3518(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        private static void TestWideSlots3518()
        {
            string path = SaveMacro(BoundMacro3518("Coleta3518"), "controle3518-vagas");
            try
            {
                WithWide3518(Laptop3518, delegate(MainForm form)
                {
                    Assert(WideFull3518(form), "1366×728 não usou o layout completo do Controle ampliado");
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path); PumpFor(10);
                    var row0 = FormField<SlotRow>(form, "slotRow0");
                    var row1 = FormField<SlotRow>(form, "slotRow1");
                    var add = FormField<ActionCard>(form, "btnAddSlot");
                    var clear = FormField<IconButton>(form, "btnClearSlot");
                    var drop = FormField<IconButton>(form, "btnDropSlot");
                    var slots = FormField<Control>(form, "cardSlots");
                    var workspace = FormField<ScrollHost>(form, "controlWorkspace");
                    Assert(slots.Parent == workspace.Content, "as vagas não ficaram sobre a largura inteira do Controle");
                    Assert(row0.CardStyle && add.CardStyle && OwnVisibleState(add), "a 1ª vaga e a 2ª vaga não viraram cartões");
                    Equal(row0.Top, add.Top, "a 2ª vaga não está na linha da 1ª");
                    Assert(Math.Abs(row0.Width - add.Width) <= 1, "a 2ª vaga não tem o tamanho da 1ª: " + row0.Width + " × " + add.Width);
                    Assert(add.Left > row0.Right && add.Right <= slots.Width, "a 2ª vaga não ocupa a outra metade");
                    Assert(OwnVisibleState(clear) && clear.Parent == row0 && clear.Right <= row0.Width,
                        "Remover não ficou dentro do cartão da vaga escolhida");
                    Assert(row0.ReserveRight >= clear.Width, "o cartão da vaga não deixou espaço para Remover");
                    CheckLayout(form, "3518 uma vaga");
                    InvokeForm(form, "AddSecondSlot", new Type[0]);
                    FormField<MacroPicker>(form, "picker").Close(); PumpFor(10);
                    Assert(OwnVisibleState(row1) && !OwnVisibleState(add), "duas vagas não puseram o 2º cartão no lugar de + 2ª vaga");
                    Assert(Math.Abs(row0.Width - row1.Width) <= 1 && row0.Top == row1.Top, "as duas vagas não ficaram em metades iguais");
                    Assert(OwnVisibleState(drop) && drop.Parent == row1, "Fechar 2ª vaga não ficou no cartão da 2ª vaga");
                    Equal(0, row0.ReserveRight, "o cartão da vaga não escolhida guardou espaço para uma ação");
                    CheckLayout(form, "3518 duas vagas");
                    ClickControl(Maximize3517(form)); PumpFor(30);
                    Assert(!row0.CardStyle && !row1.CardStyle && !add.CardStyle, "a janela normal ficou com os cartões do ampliado");
                    Assert(slots.Parent == FormField<Control>(form, "pnlMain"), "as vagas não voltaram ao miolo da janela normal");
                    Assert(drop.Parent == slots && clear.Parent == slots, "as ações das vagas não voltaram ao cabeçalho");
                    Assert(OwnVisibleState(FormField<Control>(form, "lblSlotsCap")), "AUTOMAÇÕES sumiu da janela normal");
                    CheckLayout(form, "3518 vagas no normal");
                });
            }
            finally { DeleteMacros("controle3518-vagas"); }
        }

        private static void TestWideHero3518()
        {
            string path = SaveMacro(BoundMacro3518("Cartao3518"), "controle3518-cartao");
            try
            {
                WithWide3518(Laptop3518, delegate(MainForm form)
                {
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path); PumpFor(10);
                    var card = FormField<HeroCard>(form, "cardSel");
                    var title = FormField<Control>(form, "lblTitle");
                    var play = FormField<Control>(form, "btnPlay");
                    var tiles = new[] { FormField<TileButton>(form, "btnEditSteps"), FormField<TileButton>(form, "btnRecord"), FormField<TileButton>(form, "btnSwap") };
                    var status = FormField<Control>(form, "lblStatus");
                    var chip = FormField<Control>(form, "lblEmu");
                    var rec = FormField<Control>(form, "lblRecorded");
                    var info = FormField<Control>(form, "lblInfo");
                    foreach (bool open in new[] { true, false })
                    {
                        Drawer3517(form, open);
                        string when = open ? "com o painel" : "sem o painel";
                        Equal(-66, card.MarkTop, "o ícone do jogo não começa mais alto no cartão ampliado " + when);
                        Assert(play.Top > title.Bottom, "Rodar não desceu para baixo da linha do nome " + when);
                        Assert(card.Width - play.Right <= form.LogicalToDeviceUnits(24), "Rodar não ficou à direita " + when);
                        foreach (var t in tiles)
                            if (OwnVisibleState(t))
                                Assert(t.Horizontal && t.Top >= play.Bottom && t.Left >= play.Left && t.Right <= play.Right,
                                    t.Caption + " não ficou deitado embaixo do Rodar " + when);
                        // The game's picture lives in the top right corner, above
                        // Rodar: no control may sit there.
                        var corner = new Rectangle(play.Left, 0, card.Width - play.Left, play.Top);
                        foreach (Control c in card.Controls)
                            Assert(!OwnVisibleState(c) || !c.Bounds.IntersectsWith(corner),
                                c.GetType().Name + " cobre o canto do ícone do jogo " + when + ": " + c.Bounds + " em " + corner);
                        int mid = play.Top + play.Height / 2;
                        Assert(Math.Abs(status.Top + status.Height / 2 - mid) <= form.LogicalToDeviceUnits(3), "o estado não está na altura do Rodar " + when);
                        Assert(OwnVisibleState(chip) && OwnVisibleState(rec), "o chip do jogo ou 'Gravado em' sumiu da linha do estado " + when);
                        Assert(chip.Top == rec.Top && chip.Left > status.Right && rec.Left > chip.Right, "o estado e os chips não estão numa linha só " + when);
                        Equal("Gravado em 1366×768", rec.Text, "o chip da gravação não diz o tamanho gravado " + when);
                        var tile = tiles[0];
                        Assert(Math.Abs(info.Top + info.Height / 2 - (tile.Top + tile.Height / 2)) <= form.LogicalToDeviceUnits(3),
                            "a linha de explicação não acompanha os botões " + when);
                        CheckLayout(form, "3518 cartão " + when);
                    }
                    // Trocar, at the card's bottom right: its list stays in the core and in view.
                    var picker = FormField<MacroPicker>(form, "picker");
                    var core = FormField<Control>(form, "pnlMain");
                    var workspace = FormField<ScrollHost>(form, "controlWorkspace");
                    InvokeForm(form, "OpenPicker", new[] { typeof(Control) }, tiles[2]); PumpFor(25);
                    Assert(OwnVisibleState(picker), "Trocar não abriu a lista no layout completo");
                    Assert(picker.Left >= 0 && picker.Top >= 0 && picker.Right <= core.ClientSize.Width && picker.Bottom <= core.ClientSize.Height,
                        "a lista de Trocar saiu do miolo do layout completo");
                    Assert(workspace.RectangleToScreen(workspace.ClientRectangle).Contains(picker.RectangleToScreen(picker.ClientRectangle)),
                        "a lista de Trocar ficou fora da área visível do layout completo");
                    picker.Close(); PumpFor(10);
                    // The small window keeps its own card.
                    ClickControl(Maximize3517(form)); PumpFor(30);
                    Equal(-46, card.MarkTop, "o ícone do jogo da janela normal mudou de lugar");
                    Assert(!tiles[0].Horizontal && play.Top < tiles[0].Top, "o cartão da janela normal mudou");
                    CheckLayout(form, "3518 cartão normal");
                });
            }
            finally { DeleteMacros("controle3518-cartao"); }
        }

        private static void TestWideSteps3518()
        {
            var macro = BoundMacro3518("Passos3518");
            for (int i = 0; i < 25; i++) macro.Steps.Add(new Step { X = 10 + i, Y = 20, X2 = 10 + i, Y2 = 20, DelayAfterMs = 300 });
            string path = SaveMacro(macro, "controle3518-passos");
            try
            {
                WithWide3518(Laptop3518, delegate(MainForm form)
                {
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path); PumpFor(10);
                    var list = FormField<StepList>(form, "stepsView");
                    Drawer3517(form, true);
                    Equal(MainForm.WideContent.Steps, Content3518(form), "um macro gravado não mostra os passos embaixo do cartão");
                    Assert(OwnVisibleState(list) && list.ReadOnly && !list.TabStop, "O que ele faz não mostra a tabela só leitura");
                    Assert(ReferenceEquals(list.Steps, SelectedMacro3518(form).Steps), "a tabela não mostra os passos do macro da vaga");
                    Equal(30, list.Steps.Count, "a tabela não tem os 30 passos do macro");
                    Equal(1, list.Columns, "com o painel aberto a tabela usou duas colunas");
                    var foot = FormField<TextLabel>(form, "lblWideFoot");
                    Assert(foot.Text.StartsWith("30 passos") && foot.Text.Contains("só leitura"), "a linha embaixo da tabela não diz os passos: " + foot.Text);
                    // Read only: a click neither picks a step nor takes the keyboard.
                    var focusBefore = KeyboardFocus.Remembered(form);
                    MouseDown3518(list, new Point(list.Width / 3, list.HeaderHeight + list.RowHeight / 2));
                    Equal(-1, list.SelectedIndex, "clicar numa linha da tabela só leitura escolheu o passo");
                    Equal(focusBefore, KeyboardFocus.Remembered(form), "clicar na tabela só leitura tomou o teclado");
                    // The wheel moves the table and keeps the page; at the end it lets go.
                    Assert(Wheel3518(list, -120) && list.FirstVisibleRow == 1, "a roda não rolou a tabela, ou deixou a página rolar junto");
                    Assert(Wheel3518(list, 120) && list.FirstVisibleRow == 0, "a roda para cima não voltou a tabela");
                    Assert(!Wheel3518(list, 120), "no começo da tabela a roda ainda foi tomada por ela (a página não rolaria)");
                    // The link over the table opens the same thing as the Passos tile.
                    Equal("Editar em Passos", FormField<LinkText>(form, "lnkWideSteps").Text, "o link sobre os passos não diz o que faz");
                    CheckLayout(form, "3518 passos com painel");
                    Drawer3517(form, false);
                    Equal(2, list.Columns, "sem o painel, na largura do notebook, a tabela não usou duas colunas");
                    int rows = (list.Height - list.HeaderHeight - 2) / list.RowHeight;
                    var second = list.RowAt(list.Width - list.Width / 4, list.HeaderHeight + 1 + list.RowHeight / 2);
                    Equal(rows, second, "a 2ª coluna não continua a numeração onde a 1ª termina");
                    CheckLayout(form, "3518 passos sem painel");
                });
                // A short screen: the page scrolls, and the wheel over the table at
                // its start goes on to the page through the real message chain.
                WithWide3518(new Size(1366, 520), delegate(MainForm form)
                {
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path); PumpFor(10);
                    Drawer3517(form, true);
                    var list = FormField<StepList>(form, "stepsView");
                    var workspace = FormField<ScrollHost>(form, "controlWorkspace");
                    Assert(workspace.MaxOffset > 0, "a preparação curta não rola a página do Controle");
                    workspace.Offset = workspace.MaxOffset;
                    int bottom = workspace.Offset;
                    var at = list.PointToScreen(new Point(list.Width / 2, list.Height / 2));
                    IntPtr lParam = (IntPtr)((at.Y << 16) | (at.X & 0xFFFF));
                    SendMessage3518(list.Handle, 0x020A, (IntPtr)(-120 << 16), lParam); PumpFor(10);
                    Equal(1, list.FirstVisibleRow, "a roda pela mensagem real não rolou a tabela");
                    Equal(bottom, workspace.Offset, "a roda sobre a tabela levou a página junto");
                    SendMessage3518(list.Handle, 0x020A, (IntPtr)(120 << 16), lParam); PumpFor(10);
                    SendMessage3518(list.Handle, 0x020A, (IntPtr)(120 << 16), lParam); PumpFor(10);
                    Equal(0, list.FirstVisibleRow, "a tabela não voltou ao começo");
                    Assert(workspace.Offset < bottom, "no começo da tabela a roda não seguiu para a página");
                    CheckLayout(form, "3518 passos tela curta");
                });
            }
            finally { DeleteMacros("controle3518-passos"); }
        }

        private static void TestWideRunSummary3518()
        {
            var macro = BoundMacro3518("Resumo3518");
            string path = SaveMacro(macro, "controle3518-resumo");
            try
            {
                WithWide3518(Laptop3518, delegate(MainForm form)
                {
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path); PumpFor(10);
                    var box = FormField<RunSummaryBox>(form, "runSummary");
                    var speed = FormField<Segmented>(form, "segSpeed");
                    Drawer3517(form, true);
                    Assert(!OwnVisibleState(box), "com o painel aberto o cartão também mostra Como roda");
                    speed.SelectedIndex = 3; PumpFor(10);   // 5x, chosen in the panel
                    Drawer3517(form, false);
                    Assert(OwnVisibleState(box), "sem o painel, o cartão largo não mostra Como roda");
                    var parts = MainForm.SummaryParts(SelectedMacro3518(form), true);
                    Equal(4, box.Lines.Count, "Como roda não tem modo, velocidade, repetir e teclas");
                    Equal("Modo", box.Lines[0].Name, "Como roda não usa o nome do painel para o modo");
                    Equal("Velocidade", box.Lines[1].Name, "Como roda não usa o nome do painel para a velocidade");
                    Equal("Repetir", box.Lines[2].Name, "Como roda não usa o nome do painel para repetir");
                    Equal(parts[0], box.Lines[0].Value, "Como roda diz outro modo");
                    Equal("5x", box.Lines[1].Value, "a velocidade escolhida no painel não chegou ao Como roda");
                    Equal(parts[2], box.Lines[2].Value, "Como roda diz outra repetição");
                    Assert(box.Lines[3].Keys != null && box.Lines[3].Keys.Length >= 1, "Como roda não mostra as teclas");
                    Equal(DrawerOpener3518(form), box.Open, "sem o painel, o que o reabre não é o botão do Como roda");
                    ClickControl(box.Open); PumpFor(30);
                    Assert(FormField<bool>(form, "_drawerOpen") && OwnVisibleState(FormField<Control>(form, "pnlDrawer")),
                        "Mostrar Como rodar não reabriu o painel");
                    Assert(!OwnVisibleState(box), "o painel reaberto deixou o Como roda no cartão");
                    Equal(0, (int)typeof(MainForm).GetProperty("RunningCount", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form, null),
                        "abrir e recolher o painel iniciou uma execução");
                });
                // Narrower than the card with three columns: the line under the
                // card (the small window's) brings the panel back.
                WithWide3518(new Size(1000, 728), delegate(MainForm form)
                {
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path); PumpFor(10);
                    Drawer3517(form, false);
                    Assert(WideFull3518(form), "1000 px ainda deviam caber no layout completo");
                    var summary = FormField<Control>(form, "btnSummary");
                    Assert(!OwnVisibleState(FormField<Control>(form, "runSummary")) && OwnVisibleState(summary) &&
                        DrawerOpener3518(form) == summary, "sem espaço para Como roda no cartão, a linha do resumo não apareceu");
                    CheckLayout(form, "3518 resumo na linha");
                });
            }
            finally { DeleteMacros("controle3518-resumo"); }
        }

        private static void TestWideAutoClick3518()
        {
            var auto = Macro.NewAutoClick();
            auto.Name = "Auto3518";
            auto.IntervalMs = 1000;
            using (var me = Process.GetCurrentProcess()) auto.AppProcess = me.ProcessName + ".exe";
            auto.AppName = "Roblox";
            string path = SaveMacro(auto, "controle3518-auto");
            try
            {
                WithWide3518(Laptop3518, delegate(MainForm form)
                {
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path); PumpFor(10);
                    Drawer3517(form, true);
                    Equal(MainForm.WideContent.AutoClick, Content3518(form), "o autoclique não mostra como ele clica");
                    var interval = FormField<KvBlock>(form, "kvAutoInterval");
                    var button = FormField<KvBlock>(form, "kvAutoButton");
                    var where = FormField<KvBlock>(form, "kvAutoWhere");
                    var window = FormField<KvBlock>(form, "kvAutoWindow");
                    foreach (var k in new[] { interval, button, where, window })
                        Assert(OwnVisibleState(k), "o autoclique não mostra o quadro " + k.Caption);
                    Assert(!OwnVisibleState(FormField<Control>(form, "stepsView")), "o autoclique mostrou uma tabela de passos");
                    Assert(!OwnVisibleState(FormField<Control>(form, "btnRecord")), "o autoclique ganhou Regravar");
                    Equal("1 s", interval.Value, "o intervalo do autoclique não é o dele");
                    Equal("Esquerdo", button.Value, "o botão do autoclique não é o dele");
                    var details = FormField<KvBlock>(form, "kvTarget");
                    Equal(details.Value, window.Value, "o autoclique diz a janela de outro jeito que Detalhes");
                    Equal(details.Note, window.Note, "a nota da janela do autoclique difere de Detalhes");
                    Assert(window.Value.Contains("Roblox"), "a janela do autoclique preso ao jogo não diz o jogo: " + window.Value);
                    Equal("Trocar janela", FormField<TileButton>(form, "btnEditSteps").Caption, "o autoclique preso ao jogo não oferece Trocar janela");
                    CheckLayout(form, "3518 autoclique com painel");
                    Drawer3517(form, false);
                    CheckLayout(form, "3518 autoclique sem painel");
                });
            }
            finally { DeleteMacros("controle3518-auto"); }
        }

        private static void TestWideEmpty3518()
        {
            WithWide3518(Laptop3518, delegate(MainForm form)
            {
                Drawer3517(form, true);
                Equal(MainForm.WideContent.Empty, Content3518(form), "a preparação não começou com a vaga vazia");
                var lib = FormField<ActionCard>(form, "cardPickLibrary");
                var rec = FormField<ActionCard>(form, "cardRecordNew");
                var auto = FormField<ActionCard>(form, "cardNewAuto");
                foreach (var c in new[] { lib, rec, auto }) Assert(OwnVisibleState(c) && c.CardStyle, "a vaga vazia não mostra " + c.Caption);
                Assert(!OwnVisibleState(FormField<Control>(form, "stepsView")), "a vaga vazia mostrou uma tabela vazia");
                Equal(FormField<Control>(form, "btnRecord").Enabled, rec.Enabled, "Gravar um macro não segue o Gravar do cartão");
                Equal("Gravar", FormField<TileButton>(form, "btnRecord").Caption, "o botão do cartão da vaga vazia não é Gravar");
                CheckLayout(form, "3518 vaga vazia");
                var picker = FormField<MacroPicker>(form, "picker");
                ClickControl(lib); PumpFor(20);
                Assert(OwnVisibleState(picker), "Escolher da Biblioteca não abriu a lista de Trocar");
                var core = FormField<Control>(form, "pnlMain");
                var workspace = FormField<ScrollHost>(form, "controlWorkspace");
                Assert(picker.Left >= 0 && picker.Top >= 0 && picker.Right <= core.ClientSize.Width && picker.Bottom <= core.ClientSize.Height,
                    "a lista de Trocar saiu do miolo do layout completo");
                Assert(workspace.RectangleToScreen(workspace.ClientRectangle).Contains(picker.RectangleToScreen(picker.ClientRectangle)),
                    "a lista de Trocar ficou fora da área visível do layout completo");
                picker.Close(); PumpFor(10);
                ClickControl(auto); PumpFor(30);
                Assert(SelectedMacro3518(form).IsAutoClick, "Criar um autoclique não levou a vaga ao autoclique");
                Equal(2, FormField<Segmented>(form, "segWhere").SelectedIndex, "Criar um autoclique não passou pelo Modo do painel");
                Equal(MainForm.WideContent.AutoClick, Content3518(form), "depois de criar o autoclique, o Controle não mostrou como ele clica");
                Assert(OwnVisibleState(FormField<Control>(form, "kvAutoInterval")) && !OwnVisibleState(lib), "o layout não trocou para o autoclique");
                Equal(0, (int)typeof(MainForm).GetProperty("RunningCount", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form, null),
                    "escolher pela vaga vazia iniciou uma execução");
                CheckLayout(form, "3518 vaga vazia virou autoclique");
            });
        }

        private static void TestWideMatrix3518()
        {
            string pc = SaveMacro(BoundMacro3518("Matriz PC 3518"), "controle3518-m-pc");
            string emu = SaveMacro(StepsMacro("Matriz Emulador 3518", "emulator"), "controle3518-m-emu");
            var auto = Macro.NewAutoClick();
            auto.Name = "Matriz Auto 3518";
            string ac = SaveMacro(auto, "controle3518-m-auto");
            float savedScale = Draw.TextScale;
            try
            {
                foreach (int dpi in new[] { 96, 120, 144 }) AtDpi(dpi, delegate
                {
                    foreach (var area in new[] { Laptop3518, new Size(1200, 700) })   // a larger area than the screen of the run gets clamped by Windows
                        WithWide3518(area, delegate(MainForm form)
                        {
                            var workspace = FormField<ScrollHost>(form, "controlWorkspace");
                            var core = FormField<Control>(form, "pnlMain");
                            var drawer = FormField<Control>(form, "pnlDrawer");
                            var tabs = FormField<TabStrip>(form, "drawerTabs");
                            Assert(WideFull3518(form), "a área " + area + " a " + dpi + " DPI não usou o layout completo");
                            Action<string> check = delegate(string state)
                            {
                                foreach (bool open in new[] { true, false })
                                {
                                    Drawer3517(form, open);
                                    foreach (int tab in open ? new[] { 0, 1 } : new[] { 0 })
                                    {
                                        tabs.SelectedIndex = tab; PumpFor(5);
                                        string label = "3518 " + area.Width + "x" + area.Height + " DPI" + dpi + " " + state + " painel" + open + " aba" + tab;
                                        CheckLayout(form, label);
                                        if (open) Assert(!core.Bounds.IntersectsWith(drawer.Bounds), "as colunas se sobrepõem em " + label);
                                        Assert(workspace.Content.Height >= core.Bottom && (!open || workspace.Content.Height >= drawer.Bottom),
                                            "a rolagem termina antes do fim em " + label);
                                    }
                                }
                            };
                            check("vazia");
                            InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, pc); PumpFor(10);
                            check("pc");
                            InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, ac); PumpFor(10);
                            check("autoclique");
                            InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, pc); PumpFor(10);
                            InvokeForm(form, "AddSecondSlot", new Type[0]);
                            FormField<MacroPicker>(form, "picker").Close();
                            InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, emu); PumpFor(10);
                            check("duas vagas emulador");
                        });
                    // A narrow area falls back to the 3.5.17 column: title, small card.
                    foreach (var narrow in new[] { new Size(760, 560), new Size(1024, 640) })
                    {
                        if (narrow.Width == 1024 && dpi != 144) continue;
                        WithWide3518(narrow, delegate(MainForm form)
                        {
                            InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, pc); PumpFor(10);
                            Assert(!WideFull3518(form), "a área estreita " + narrow + " a " + dpi + " DPI não voltou à coluna");
                            Assert(OwnVisibleState(FormField<Control>(form, "controlHeader")), "a coluna estreita perdeu o título");
                            Assert(FormField<Control>(form, "cardSlots").Parent == FormField<Control>(form, "pnlMain"), "a coluna estreita não usa as vagas do miolo");
                            foreach (var c in new[] { "stepsView", "runSummary", "lblRecorded", "cardPickLibrary" })
                                Assert(!OwnVisibleState(FormField<Control>(form, c)), c + " apareceu na coluna estreita");
                            foreach (bool open in new[] { true, false })
                            {
                                Drawer3517(form, open);
                                CheckLayout(form, "3518 estreita " + narrow + " DPI" + dpi + " painel" + open);
                            }
                        });
                    }
                });
            }
            finally { Draw.TextScale = savedScale; DeleteMacros("controle3518-m-pc", "controle3518-m-emu", "controle3518-m-auto"); ResetFormState(); }
        }

        private static void TestWideChip3518()
        {
            string path = SaveMacro(BoundMacro3518("Chip3518"), "controle3518-chip");
            try
            {
                WithWide3518(Laptop3518, delegate(MainForm form)
                {
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path); PumpFor(10);
                    var chip = FormField<ChipLabel>(form, "lblEmu");
                    Equal("Segue a janela do Roblox", chip.Text, "o chip ampliado não diz que o macro segue a janela do jogo");
                    var vs = SystemInformation.VirtualScreen;
                    ClickControl(Maximize3517(form)); PumpFor(30);
                    Equal("Roblox · " + vs.Width + "×" + vs.Height, chip.Text, "o chip da janela normal mudou de texto");
                    ClickControl(Maximize3517(form)); PumpFor(30);
                    Equal("Segue a janela do Roblox", chip.Text, "voltar ao ampliado não devolveu o texto do chip");
                });
            }
            finally { DeleteMacros("controle3518-chip"); }
        }

        private static void TestStepListModes3518()
        {
            var steps = new List<Step>();
            for (int i = 0; i < 20; i++) steps.Add(new Step { X = i, Y = i, X2 = i, Y2 = i, DelayAfterMs = 100 });
            // A key held from step 3 to step 9: its bar crosses the blocks.
            steps[3] = new Step { KeyVk = 0x45, KeyName = "E", KindValue = StepKind.Down };
            steps[9] = new Step { KeyVk = 0x45, KeyName = "E", KindValue = StepKind.Up };
            using (var form = new Form { ShowInTaskbar = false, Opacity = 0, Size = new Size(1300, 600) })
            {
                var editor = new StepList { Steps = steps, Bounds = new Rectangle(0, 0, 640, 300) };
                var view = new StepList { Steps = steps, ReadOnly = true, Stretch = true, Bounds = new Rectangle(0, 300, 1100, 230) };
                form.Controls.Add(editor);
                form.Controls.Add(view);
                form.Show(); PumpFor(30);
                // The editor's list: as it always was.
                Equal(1, editor.Columns, "a tabela do editor ganhou colunas");
                int[] defaults = editor.ColumnWidthsForTests;
                Equal(editor.LogicalToDeviceUnits(104), defaults[1], "a coluna AÇÃO do editor mudou de largura");
                Equal(editor.LogicalToDeviceUnits(118), defaults[2], "a coluna POSIÇÃO do editor mudou de largura");
                MouseDown3518(editor, new Point(60, editor.HeaderHeight + editor.RowHeight * 2 + 4));
                Equal(2, editor.SelectedIndex, "clicar numa linha do editor não escolheu o passo");
                // Read only: no pick by click, and the wheel answers only when it moves.
                MouseDown3518(view, new Point(60, view.HeaderHeight + view.RowHeight + 4));
                Equal(-1, view.SelectedIndex, "a tabela só leitura escolheu um passo");
                int[] stretched = view.ColumnWidthsForTests;
                Assert(stretched[1] > defaults[1] && stretched[2] > defaults[2], "a tabela larga não esticou as colunas");
                // Two blocks: the second goes on where the first ends.
                view.Columns = 2;
                int rows = (view.Height - view.HeaderHeight - 2) / view.RowHeight;
                Equal(rows, view.RowAt(view.Width - 40, view.HeaderHeight + 1 + view.RowHeight / 2), "o 2º bloco não começa no passo seguinte ao fim do 1º");
                Equal(0, view.RowAt(40, view.HeaderHeight + 1 + view.RowHeight / 2), "o 1º bloco não começa no primeiro passo");
                Equal(-1, view.RowAt(40, view.HeaderHeight + 1 + view.RowHeight * rows + 2), "o 1º bloco mostrou uma linha cortada embaixo");
                Assert(Wheel3518(view, -120) && view.FirstVisibleRow == 1, "a roda não rolou a tabela de dois blocos");
                for (int i = 0; i < 40; i++) Wheel3518(view, -120);
                Equal(steps.Count - rows * 2, view.FirstVisibleRow, "o fim da rolagem de dois blocos não mostra o último passo");
                Assert(!Wheel3518(view, -120), "no fim da tabela a roda ainda foi tomada por ela");
                using (var bmp = new Bitmap(view.Width, view.Height)) view.DrawToBitmap(bmp, new Rectangle(Point.Empty, bmp.Size));   // paints both blocks and the bar
                form.Hide();
            }
        }

        private static void TestSlotKeys3518()
        {
            string path = SaveMacro(BoundMacro3518("Teclas3518"), "controle3518-teclas");
            try
            {
                WithWide3518(Laptop3518, delegate(MainForm form)
                {
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path); PumpFor(10);
                    Drawer3517(form, false);
                    var key = (Hotkey)InvokeForm(form, "SlotPlayKey", new[] { typeof(int) }, 0);
                    Assert(key != null && key.IsBound, "a vaga 1 não tem tecla na preparação");
                    Equal(key.Display(), FormField<SlotRow>(form, "slotRow0").KeyText, "o cartão da vaga mostra outra tecla");
                    Equal(key.Display(), FormField<KvBlock>(form, "kvKeys").KeyChip, "Detalhes mostra outra tecla da vaga");
                    var box = FormField<RunSummaryBox>(form, "runSummary");
                    var keys = box.Lines[box.Lines.Count - 1].Keys;
                    Assert(keys != null && keys[0] == key.Display(), "Como roda mostra outra tecla da vaga");
                    var play = FormField<PlayButton>(form, "btnPlay");
                    Assert(play.Hint == "" || play.Hint == key.Display(), "Rodar mostra outra tecla: " + play.Hint);
                });
            }
            finally { DeleteMacros("controle3518-teclas"); }
        }

        private static void TestWideStackedDrawer3518()
        {
            string path = SaveMacro(BoundMacro3518("Empilhado3518"), "controle3518-empilhado");
            float savedScale = Draw.TextScale;
            try
            {
                AtDpi(120, delegate
                {
                    WithWide3518(Laptop3518, delegate(MainForm form)
                    {
                        FormField<Settings>(form, "_settings").RailMode = "pinned";
                        InvokeForm(form, "ApplyLayout", new Type[0]);
                        InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path); PumpFor(10);
                        var core = FormField<Control>(form, "pnlMain");
                        var drawer = FormField<Control>(form, "pnlDrawer");
                        var workspace = FormField<ScrollHost>(form, "controlWorkspace");
                        Drawer3517(form, false);
                        workspace.Offset = 0;
                        Drawer3517(form, true);
                        Assert(WideFull3518(form) && drawer.Top >= core.Bottom, "a preparação não pôs o painel embaixo do miolo a 125%");
                        int top = drawer.Top + workspace.Content.Top;
                        Assert(top >= 0 && top < workspace.ClientSize.Height && workspace.Offset > 0,
                            "o painel aberto embaixo ficou fora da tela: topo " + top + " numa vista de " + workspace.ClientSize.Height);
                        CheckLayout(form, "3518 painel empilhado a 125%");
                    });
                });
            }
            finally { Draw.TextScale = savedScale; DeleteMacros("controle3518-empilhado"); ResetFormState(); }
        }

        private static void TestTrailingSpace3518()
        {
            Equal("Tela do PC · ", Draw.KeepTrailingSpace("Tela do PC · "), "o espaço no fim não foi guardado");
            Equal("Tela do PC", Draw.KeepTrailingSpace("Tela do PC"), "um texto sem espaço no fim mudou");
            Assert(Draw.MeasureText(Draw.KeepTrailingSpace("A · "), Fonts.Info, 0f).Width > Draw.MeasureText("A ·", Fonts.Info, 0f).Width,
                "o espaço guardado não conta na medida");
            var need = typeof(SubLine).GetMethod("NeedWidth", BindingFlags.Instance | BindingFlags.NonPublic);
            using (var withSpace = new SubLine { Prefix = "Tela do PC · ", Suffix = "Roblox" })
            using (var without = new SubLine { Prefix = "Tela do PC ·", Suffix = "Roblox" })
                Assert((int)need.Invoke(withSpace, null) > (int)need.Invoke(without, null),
                    "a linha do cartão não mede o espaço depois do ponto (o nome do jogo encostava nele a 125%)");
        }

        private static void TestJsonCanon3518()
        {
            var ser = new System.Web.Script.Serialization.JavaScriptSerializer();
            // The boundary: the same values, keys in another order.
            Equal(JsonCanon.OfText(ser, "{\"a\":1,\"b\":[2,{\"d\":4,\"c\":\"x\"}],\"e\":null}"),
                  JsonCanon.OfText(ser, "{\"e\":null,\"b\":[2,{\"c\":\"x\",\"d\":4}],\"a\":1}"),
                  "o mesmo JSON com as chaves em outra ordem não ficou igual");
            // ... and what must still count.
            Assert(JsonCanon.OfText(ser, "[1,2]") != JsonCanon.OfText(ser, "[2,1]"), "a ordem de uma lista deixou de contar");
            Assert(JsonCanon.OfText(ser, "{\"a\":1}") != JsonCanon.OfText(ser, "{\"a\":2}"), "um valor diferente ficou igual");
            Assert(JsonCanon.OfText(ser, "{\"a\":1}") != JsonCanon.OfText(ser, "{\"a\":1,\"b\":0}"), "uma chave a mais ficou igual");

            // The app's comparisons: equal for a copy, different for a change.
            var reaction = new Reaction { Id = "r1", Name = "Reação 1", MinScore = 80 };
            var same = typeof(FlowsPage).GetMethod("Same", BindingFlags.Static | BindingFlags.NonPublic, null, new[] { typeof(Reaction), typeof(Reaction) }, null);
            var copy = ser.Deserialize<Reaction>(ser.Serialize(reaction));
            Assert((bool)same.Invoke(null, new object[] { reaction, copy }), "a página Fluxos tomou uma cópia da reação por outra");
            copy.MinScore = 81;
            Assert(!(bool)same.Invoke(null, new object[] { reaction, copy }), "a página Fluxos não viu a reação mudada");

            var macro = StepsMacro("Json3518", "desktop");
            var other = macro.Clone();
            other.Name = "Outro nome";
            Assert(FlowLibrary.SameContent(macro, other), "a biblioteca de fluxos tomou o mesmo macro (outro nome) por outro");
            other.Steps[0].X += 1;
            Assert(!FlowLibrary.SameContent(macro, other), "a biblioteca de fluxos não viu o passo mudado");

            var importSame = typeof(Importer).GetMethod("SameContent", BindingFlags.Static | BindingFlags.NonPublic, null, new[] { typeof(Macro), typeof(Macro) }, null);
            var mine = macro.Clone();
            mine.Name = "Meu";
            Assert((bool)importSame.Invoke(null, new object[] { mine, macro.Clone() }), "Trazer de outra versão tomou o mesmo macro por outro");
            Equal("Meu", mine.Name, "comparar mudou o nome do macro daqui");
            var changed = macro.Clone();
            changed.Speed = 2;
            Assert(!(bool)importSame.Invoke(null, new object[] { mine, changed }), "Trazer de outra versão não viu o macro mudado");
        }

        private static void TestWideFlow3518()
        {
            Flow flow;
            string path = BossFlowPath35(out flow);
            WithWide3518(Laptop3518, delegate(MainForm form)
            {
                var args = new object[] { path, null };
                Assert((bool)InvokeForm(form, "LoadFlowIntoSelected", new[] { typeof(string), typeof(string).MakeByRefType() }, args),
                    "o fluxo não entrou na vaga: " + args[1]);
                PumpFor(20);
                Equal(MainForm.WideContent.Steps, Content3518(form), "o fluxo na vaga não mostra os passos do principal");
                var list = FormField<StepList>(form, "stepsView");
                Assert(OwnVisibleState(list) && list.Steps.Count == 3, "a tabela não mostra os 3 passos do principal do fluxo");
                var link = FormField<LinkText>(form, "lnkWideSteps");
                Equal("Ver no mapa", link.Text, "o link de um fluxo não leva ao mapa");
                string foot = FormField<TextLabel>(form, "lblWideFoot").Text;
                Assert(foot.StartsWith("Fluxo: começa pelo") && foot.Contains("reações"), "a linha do fluxo não diz por onde ele começa: " + foot);
                CheckLayout(form, "3518 fluxo na vaga");
                // The link does what the tile does: the flow on its page.
                ClickControl(link); PumpFor(30);
                Equal("fluxos", FormField<string>(form, "_page"), "Ver no mapa não abriu a página Fluxos");
                GoTo(form, "controle"); PumpFor(20);
            });
        }

        // Pictures of the real controls at the size of the user's screen, in
        // his theme, for the comparison with the approved study. The game's
        // icons come from a folder given by the run (the app's own cache).
        private static void TestControlPictures3518()
        {
            string root = Environment.GetEnvironmentVariable("MT_CONTROLE_3518_QA");
            Assert(Path.IsPathRooted(root), "a pasta QA precisa ser um caminho absoluto explícito");
            string output = Path.Combine(Path.GetFullPath(root), "controle-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            string icons = Environment.GetEnvironmentVariable("MT_CONTROLE_3518_ICONS");
            string me;
            using (var p = Process.GetCurrentProcess()) me = p.ProcessName + ".exe";
            if (!string.IsNullOrEmpty(icons) && Directory.Exists(icons))
            {
                Directory.CreateDirectory(MacroLibrary.IconsDir);
                Action<string, string> copy = delegate(string from, string to)
                {
                    string src = Path.Combine(icons, from);
                    if (File.Exists(src)) File.Copy(src, Path.Combine(MacroLibrary.IconsDir, to), true);
                };
                copy("robloxplayerbeta.exe.png", MacroLibrary.Sanitize(me) + ".png");
                copy("robloxplayerbeta.exe.256.png", MacroLibrary.Sanitize(me) + ".256.png");
                copy("HD-Player.exe.256.png", "HD-Player.exe.256.png");
                copy("bluestacks.png", "bluestacks.png");
            }
            var pcMacro = BoundMacro3518("Coleta diária");
            pcMacro.Steps.Clear();
            Func<int, int, int, Step> click = delegate(int x, int y, int wait) { return new Step { X = x, Y = y, X2 = x, Y2 = y, DelayAfterMs = wait }; };
            pcMacro.Steps.Add(click(683, 412, 800));
            pcMacro.Steps.Add(new Step { KeyVk = 0x45, KeyName = "E", DelayAfterMs = 300 });
            pcMacro.Steps.Add(click(1204, 96, 1200));
            pcMacro.Steps.Add(new Step { KindValue = StepKind.Swipe, X = 640, Y = 500, X2 = 640, Y2 = 300, DurationMs = 400, DelayAfterMs = 600 });
            pcMacro.Steps.Add(new Step { KindValue = StepKind.Hold, X = 700, Y = 520, X2 = 700, Y2 = 520, DurationMs = 1500, DelayAfterMs = 400 });
            pcMacro.Steps.Add(new Step { KeyVk = 0x20, KeyName = "Espaço", DelayAfterMs = 200 });
            pcMacro.Steps.Add(new Step { X = 420, Y = 610, X2 = 420, Y2 = 610, Button = "right", DelayAfterMs = 800 });
            pcMacro.Steps.Add(click(683, 412, 500));
            pcMacro.Steps.Add(new Step { KeyVk = 0x1B, KeyName = "Esc", DelayAfterMs = 400 });
            pcMacro.Steps.Add(click(980, 655, 1000));
            pcMacro.Steps.Add(new Step { KindValue = StepKind.Swipe, X = 300, Y = 400, X2 = 900, Y2 = 400, DurationMs = 500, DelayAfterMs = 700 });
            pcMacro.Steps.Add(click(683, 412, 300));
            string pc = SaveMacro(pcMacro, "Coleta diária");
            var emuMacro = StepsMacro("Pesca automática", "emulator");
            emuMacro.Resolution = "1600x900";
            string emu = SaveMacro(emuMacro, "Pesca automática");
            var autoMacro = Macro.NewAutoClick();
            autoMacro.Name = "Autoclique";
            autoMacro.IntervalMs = 1000;
            autoMacro.AppProcess = me;
            autoMacro.AppName = "Roblox";
            string ac = SaveMacro(autoMacro, "Autoclique");
            Action<MainForm, string> picture = delegate(MainForm form, string name)
            {
                PumpFor(30);
                using (var bitmap = new Bitmap(form.ClientSize.Width, form.ClientSize.Height))
                {
                    form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                    bitmap.Save(Path.Combine(output, name + ".png"), ImageFormat.Png);
                }
            };
            Action<MainForm> theme = delegate(MainForm form)
            {
                var settings = FormField<Settings>(form, "_settings");
                settings.ThemeName = "Meia-noite";   // the user's: cyan accent on the gradient backdrop
                settings.AccentHex = "#00FFFF";
                settings.BackgroundMode = "gradient";
                settings.RailMode = "pinned";
                ((IPageHost)form).ApplyTheme();
                InvokeForm(form, "ApplyLayout", new Type[0]);
            };
            float savedScale = Draw.TextScale;
            try
            {
                WithWide3518(Laptop3518, delegate(MainForm form)
                {
                    theme(form);
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, pc);
                    Drawer3517(form, true);
                    FormField<TabStrip>(form, "drawerTabs").SelectedIndex = 0;
                    picture(form, "01-pc-painel-aberto");
                    Drawer3517(form, false);
                    picture(form, "02-pc-painel-recolhido");
                    InvokeForm(form, "AddSecondSlot", new Type[0]);
                    FormField<MacroPicker>(form, "picker").Close();
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, emu);
                    Drawer3517(form, true);
                    FormField<TabStrip>(form, "drawerTabs").SelectedIndex = 1;
                    picture(form, "03-duas-vagas-emulador-detalhes");
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 0);
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, ac);
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 0);
                    FormField<TabStrip>(form, "drawerTabs").SelectedIndex = 0;
                    picture(form, "04-autoclique");
                });
                WithWide3518(Laptop3518, delegate(MainForm form)
                {
                    theme(form);
                    Drawer3517(form, true);
                    FormField<TabStrip>(form, "drawerTabs").SelectedIndex = 0;
                    picture(form, "05-vaga-vazia");
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, pc);
                    ClickControl(Maximize3517(form)); PumpFor(40);
                    picture(form, "06-janela-normal");
                });
                AtDpi(120, delegate
                {
                    WithWide3518(Laptop3518, delegate(MainForm form)
                    {
                        theme(form);
                        InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, pc);
                        Drawer3517(form, true);
                        picture(form, "07-pc-125-painel");
                        Drawer3517(form, false);
                        picture(form, "08-pc-125-recolhido");
                        ClickControl(FormField<Control>(form, "btnSummary")); PumpFor(30);
                        picture(form, "09-pc-125-painel-aberto-pela-linha");
                    });
                });
                Report("  QA3518  " + output);
            }
            finally
            {
                Draw.TextScale = savedScale;
                DeleteMacros("Coleta diária", "Pesca automática", "Autoclique");
                ResetFormState();
            }
        }
    }
}
