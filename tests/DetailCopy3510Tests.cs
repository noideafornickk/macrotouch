using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RunDetailCopy3510Tests()
        {
            Run("3.5.10 detalhes: espera distingue retorno ao principal da entrada por reação, sem alterar valores nem disparar eventos", TestArrivalCopy3510);
            Run("3.5.10/3.5.15 detalhes: Quando aparecer / Fazer / Depois, sem alterar a reação (a ordem é do topo do painel)", TestReactionCopy3510);
            Run("3.5.10 detalhes: títulos e imagem cabem a 100%, 125% e 150%, também após mudar de macro para reação", TestDetailCopyLayout3510);
            Run("3.5.10/3.5.15 detalhes: Pôr no fim da linha está no ⋯; o pé do cartão não sobrepõe nem corta botões", TestReactionFooter3510);
        }

        private static void TestArrivalCopy3510()
        {
            using (var card = new NodeCard { Width = 740 })
            {
                int events = 0;
                card.WaitChanged += delegate { events++; };
                card.FillMain("Início", "macro principal", false, "Roda uma vez e espera.", false, true, true, "", 3500, true);
                // 3.5.15: the caption is the block's eyebrow; the full name stays the field's.
                Equal("ESPERA AO VOLTAR", card.WaitCaption, "a espera do principal ainda parece a contagem inicial");
                Equal("Espera ao voltar ou reiniciar", card.WaitControl.AccessibleName, "a espera do principal perdeu o nome acessível");
                StringContains(card.WaitHint, "Não muda a contagem do início", "o principal não distingue a espera da contagem inicial");
                Equal(3500, card.WaitControl.Value, "mostrar o texto mudou a espera do principal");
                Equal(0, events, "mostrar o principal disparou uma alteração");
                card.Fill("Início › Posicionamento", "macro", false, "Repete até sair.", false, false, true, true, "", 1500, false);
                Equal("ESPERA AO ENTRAR", card.WaitCaption, "a ramificação continuou dizendo voltar ao principal");
                Equal("Espera ao entrar por reação", card.WaitControl.AccessibleName, "a ramificação perdeu o nome acessível da espera");
                StringContains(card.WaitHint, "Não espera entre os ciclos", "a ramificação não explicou que a espera não vale entre ciclos");
                Equal(1500, card.WaitControl.Value, "mostrar a ramificação mudou a espera");
                Equal(0, events, "trocar a seleção disparou uma alteração");
                card.Fill("Início › Espera", "só olha", false, "Espera a próxima reação.", false, true, false, true, "", 0, false);
                Assert(!card.WaitShown, "o contexto de só olhar passou a oferecer espera de macro");
                Equal(0, events, "mostrar só olhar disparou uma alteração");
            }
        }

        private static void TestReactionCopy3510()
        {
            var reaction = new Reaction { Name = "Carta", Act = "none", Then = "continue" };
            using (var card = new ReactionCard { Width = 740 })
            {
                int acts = 0, thens = 0;
                card.ActChosen += delegate { acts++; };
                card.ThenChosen += delegate { thens++; };
                card.Fill(reaction, ReactionPlace.InMain("Início", 1, 3), null, 0, false, "", false, false);
                // 3.5.26: the card describes the sequence Quando aparecer / Fazer / Depois.
                Equal("QUANDO APARECER", PageField<TextLabel>(card, "_whenCap").Text, "a imagem não tem título de condição");
                Equal("FAZER", PageField<TextLabel>(card, "_actCap").Text, "a ação não tem o verbo do cartão");
                Equal("DEPOIS", PageField<TextLabel>(card, "_thenCap").Text, "o destino perdeu o título");
                Equal("Clicar,Rodar macro,Só olhar", string.Join(",", card.ActControl.Items.ToArray()), "a ação não usa as palavras do glossário");
                // The order is the panel heading's (no arrows on the card: they were twins).
                foreach (var name in new[] { "_up", "_down", "_order", "_name" })
                    Assert(typeof(ReactionCard).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic) == null, "o cartão voltou a ter " + name + ", que é do topo do painel");
                card.Fill(reaction, ReactionPlace.InMain("Início", 3, 3), null, 0, false, "", false, false);
                Equal("none", reaction.Act, "a apresentação alterou o que a reação faz");
                Equal("continue", reaction.Then, "a apresentação alterou o destino");
                Equal(0, acts, "refazer detalhes disparou mudança de ação");
                Equal(0, thens, "refazer detalhes disparou mudança de destino");
            }
        }

        private static void TestDetailCopyLayout3510()
        {
            var helper = typeof(Control).Assembly.GetType("System.Windows.Forms.DpiHelper");
            var dpi = helper == null ? null : helper.GetField("deviceDpi", BindingFlags.Static | BindingFlags.NonPublic);
            var init = helper == null ? null : helper.GetField("isInitialized", BindingFlags.Static | BindingFlags.NonPublic);
            Assert(dpi != null && init != null && dpi.FieldType == typeof(double), "o WinForms desta máquina não deixa simular DPI");
            object oldDpi = dpi.GetValue(null), oldInit = init.GetValue(null);
            try
            {
                init.SetValue(null, true);
                foreach (double scale in new[] { 96.0, 120.0, 144.0 })
                {
                    dpi.SetValue(null, scale);
                    foreach (int width in new[] { 300, 340, 440, 560, 698 })
                    {
                        using (var card = new ReactionCard())
                        {
                            card.Width = card.LogicalToDeviceUnits(width);
                            var r = new Reaction { Name = "Carta", Act = "none", Then = "continue" };
                            card.Fill(r, ReactionPlace.InMain("Início", 1, 1), null, 0, false, "", false, false);
                            var when = PageField<Control>(card, "_whenCap");
                            var picture = PageField<Control>(card, "_preview");
                            var image = card.ImageButton;
                            Assert(when.Bottom <= picture.Top, "o título Quando cobriu a imagem a " + scale + " DPI");
                            Assert(picture.Height >= card.LogicalToDeviceUnits(96) && picture.Height <= card.LogicalToDeviceUnits(150), "a foto saiu da faixa de altura do cartão: " + picture.Height);
                            Assert(image.Top >= picture.Bottom && image.Bottom <= card.Height - card.LogicalToDeviceUnits(8), "Trocar a imagem saiu de debaixo da foto ou do cartão");
                            Equal(card.FullHeightAt(card.Width), card.Height, "a página recebe uma altura diferente da usada pelo cartão");
                            CheckReactionFooter3510(card, "só olhar, " + width + " px / " + scale + " DPI");
                            r.Act = "macro";
                            r.Macro = "Resposta.json";
                            card.Fill(r, ReactionPlace.InMain("Início", 1, 1), null, 0, false, "", false, false);
                            Equal(card.FullHeightAt(card.Width), card.Height, "a altura do macro de resposta não bate com a usada pela página");
                            CheckReactionFooter3510(card, "macro de resposta, " + width + " px / " + scale + " DPI");
                            r.Act = "none";
                            card.Fill(r, ReactionPlace.InMain("Início", 1, 1), null, 0, false, "", false, false);
                            Equal(card.FullHeightAt(card.Width), card.Height, "trocar de macro para só olhar deixou altura antiga");
                        }
                        using (var node = new NodeCard())
                        {
                            node.Width = node.LogicalToDeviceUnits(width);
                            node.FillMain("Início", "macro principal", false, "Roda uma vez e espera.", false, true, true, "", 6000, true);
                            var caption = PageField<Control>(node, "_waitCap");
                            var input = node.WaitControl;
                            var hint = PageField<Control>(node, "_waitHint");
                            Assert(caption.Bottom <= input.Top, "o título da espera cobriu o campo");
                            Assert(input.Right <= node.Width, "a espera saiu pela lateral");
                            // Beside the field when it fits in one line, else under it (3.5.3).
                            Assert((hint.Left >= input.Right || hint.Top >= input.Bottom) && !hint.Bounds.IntersectsWith(input.Bounds) && hint.Right <= node.Width && hint.Bottom <= node.Height,
                                   "a explicação da espera cobriu o campo ou saiu do cartão (" + hint.Bounds + ", campo " + input.Bounds + ")");
                            Equal(node.HeightAt(node.Width), node.Height, "a página recebe uma altura diferente do cartão de macro");
                        }
                    }
                }
            }
            finally
            {
                dpi.SetValue(null, oldDpi);
                init.SetValue(null, oldInit);
            }
        }

        private static void TestReactionFooter3510()
        {
            using (var card = new ReactionCard { Width = 340 })
            {
                var reaction = new Reaction { Name = "Carta", Act = "none", Then = "continue" };
                card.Fill(reaction, ReactionPlace.InMain("Início", 1, 2), null, 0, false, "", false, false);
                CheckReactionFooter3510(card, "cartão de 340 px");
            }
        }

        // 3.5.15: the foot is Avançado and ⋯ (Pôr no fim da linha, gravar um
        // macro novo, remover): whole, apart, inside the card, over nothing.
        private static void CheckReactionFooter3510(ReactionCard card, string when)
        {
            var buttons = new[] { card.AdvancedButton, card.MoreButton };
            var body = new[] { "_state", "_preview", "_image", "_score", "_say", "_then", "_act", "_actMacro", "_editMacro", "_badPic" };
            Equal("Avançado", card.AdvancedButton.Caption, when + ": Avançado perdeu a palavra");
            Assert(card.AdvancedButton.Width >= card.AdvancedButton.NaturalWidth, when + ": o pé apertou Avançado");
            for (int i = 0; i < buttons.Length; i++)
            {
                var button = buttons[i];
                Assert(card.ClientRectangle.Contains(button.Bounds), when + ": " + (button.AccessibleName ?? button.Caption) + " saiu do cartão");
                for (int j = i + 1; j < buttons.Length; j++)
                    Assert(!button.Bounds.IntersectsWith(buttons[j].Bounds), when + ": os botões do pé se cobriram");
                foreach (string name in body)
                {
                    var control = PageField<Control>(card, name);
                    if (OwnVisibleState(control))
                        Assert(!button.Bounds.IntersectsWith(control.Bounds), when + ": um botão do pé cobriu " + name);
                }
            }
            var menu = OpenCardMenu3515(card, "more");
            StringContains(MenuText3515(menu), "lineend=" + ReactionCard.LineEndCaption, when + ": o ⋯ não oferece Pôr no fim da linha");
            StringContains(MenuText3515(menu), "remove=Remover a reação…", when + ": o ⋯ não oferece remover");
            menu.Close();
            Equal(card.FullHeightAt(card.Width), card.Height, when + ": medir e posicionar usam alturas diferentes");
        }
    }
}
