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
        private static void RegisterReactionControls3514Tests()
        {
            Run("3.5.14 reação: Fazer preenche a largura, inclusive opções, sem escolher ação no layout", TestReactionActionFill3514);
            Run("3.5.14 reação: medir altura não encolhe Fazer nem escolhe ação", TestReactionActionMeasure3514);
            Run("3.5.14 reação: área preenchida de Fazer aceita clique e conserva mapeamento clicks/macro/none", TestReactionActionClick3514);
            Run("3.5.14 reação: Ligada à esquerda e Vale no fluxo todo à direita, com legenda inteira a 100/125/150%", TestReactionToggleEnds3514);
        }

        private static void AtReactionScale3514(float scale, Action check)
        {
            AtDpi(96.0 * scale, delegate
            {
                float previous = Draw.TextScale;
                Draw.TextScale = scale;
                try { check(); }
                finally { Draw.TextScale = previous; }
            });
        }

        private static void TestReactionActionFill3514()
        {
            foreach (float scale in new[] { 1f, 1.25f, 1.5f })
            AtReactionScale3514(scale, delegate
            {
                foreach (int width in new[] { 260, 320, 340, 450, 620, 740, 988 })
                foreach (string act in new[] { "clicks", "macro", "none" })
                {
                    var reaction = new Reaction { Name = "Carta", Act = act, Macro = "Resposta com nome comprido.json", Then = "continue" };
                    if (act == "clicks")
                        for (int click = 0; click < 10; click++) reaction.Clicks.Add(new ReactionClick { X = 20 + click, Y = 30 });
                    using (var card = new ReactionCard())
                    {
                        card.ApplyTheme(Theme.Preset("Escuro"));
                        card.Width = card.LogicalToDeviceUnits(width);
                        int events = 0;
                        card.ActChosen += delegate { events++; };
                        card.ThenChosen += delegate { events++; };
                        card.Fill(reaction, ReactionPlace.InMain("Início", 1, 2), null, 0, true, "", false, true);
                        string when = width + "/" + scale + "/" + act;
                        var action = card.ActControl;
                        // 3.5.15: one column at every width: Faz with the picture's edges and Depois' width.
                        var picture = card.PreviewControl;
                        Assert(action.Fill && !action.Stretch, when + ": o seletor não distribui a sobra pelas opções");
                        Equal(picture.Left, action.Left, when + ": Faz tem recuo diferente da imagem");
                        Equal(picture.Right, action.Right, when + ": Faz não termina com a imagem");
                        Equal(card.ThenControl.Bounds.Width, action.Width, when + ": Faz não tem a largura de Depois");
                        Equal(card.Width - card.LogicalToDeviceUnits(10), action.Right, when + ": Faz não usa a borda direita do conteúdo");
                        Assert(action.Width - action.OptionsRight <= action.LogicalToDeviceUnits(5), when + ": última opção deixa faixa vazia");
                        Assert(action.CutReport() == null, when + ": legenda/opção fora da caixa: " + action.CutReport());
                        Assert(card.ClientRectangle.Contains(action.Bounds), when + ": seletor saiu do cartão");
                        Equal(act, reaction.Act, when + ": o layout mudou a ação");
                        Equal(act == "clicks" ? 10 : 0, reaction.Clicks.Count, when + ": o layout mudou os cliques");
                        Equal(0, events, when + ": o layout disparou edição");
                        if (width == 320 && act == "none") SaveReactionControls3514(card, "cartao", width, scale);
                    }
                }
            });
        }

        private static void TestReactionActionMeasure3514()
        {
            foreach (float scale in new[] { 1f, 1.25f, 1.5f })
            AtReactionScale3514(scale, delegate
            {
                using (var card = new ReactionCard())
                {
                    card.Width = card.LogicalToDeviceUnits(450);
                    var reaction = new Reaction { Name = "Carta", Act = "none", Then = "continue" };
                    int events = 0;
                    card.ActChosen += delegate { events++; };
                    card.Fill(reaction, ReactionPlace.InMain("Início", 1, 1), null, 0, true, "", false, true);
                    var bounds = card.ActControl.Bounds;
                    string captions = string.Join("|", card.ActControl.Items.ToArray());
                    string destinations = string.Join("|", card.ThenControl.Items.ToArray());
                    Equal(card.Height, card.FullHeightAt(card.Width), "medir altura usa layout diferente");
                    Equal(bounds, card.ActControl.Bounds, "medir altura encolheu o seletor que estava visível");
                    card.FullHeightAt(card.LogicalToDeviceUnits(260));
                    Equal(bounds, card.ActControl.Bounds, "medir outra largura moveu/encolheu o seletor atual");
                    Equal(captions, string.Join("|", card.ActControl.Items.ToArray()), "medir outra largura trocou as legendas atuais");
                    Equal(destinations, string.Join("|", card.ThenControl.Items.ToArray()), "medir outra largura trocou destinos atuais");
                    card.Relayout();
                    Equal(bounds, card.ActControl.Bounds, "refazer layout perdeu largura total");
                    Equal(0, events, "medir/redimensionar disparou edição");
                    Equal("none", reaction.Act, "medir altura mudou ação");
                }
            });
        }

        private static void TestReactionToggleEnds3514()
        {
            foreach (float scale in new[] { 1f, 1.25f, 1.5f })
            AtReactionScale3514(scale, delegate
            {
                using (var editor = new ReactionEditor(Theme.Preset("Escuro"), new Settings(), 1,
                    new Reaction { Name = "Carta", Act = "none", Then = "continue" }, new List<LibraryEntry>(), null, null))
                {
                    foreach (int width in new[] { 240, 260, 320, 450, 620, 320 })
                    {
                        editor.Size = new Size(editor.LogicalToDeviceUnits(width), editor.LogicalToDeviceUnits(640));
                        string when = width + "/" + scale;
                        var name = PageField<TextField>(editor, "_txtName");
                        var on = PageField<ToggleSwitch>(editor, "_on");
                        var everywhere = PageField<ToggleSwitch>(editor, "_everywhere");
                        var cap = PageField<TextLabel>(editor, "_capEverywhere");
                        var capOn = PageField<TextLabel>(editor, "_capOn");
                        var body = editor.Body.Content;
                        Assert(body.ClientRectangle.Contains(on.Bounds) && body.ClientRectangle.Contains(everywhere.Bounds), when + ": switch saiu do conteúdo");
                        Equal(editor.LogicalToDeviceUnits(48), everywhere.Width, when + ": switch foi apertado");
                        Equal(editor.LogicalToDeviceUnits(24), everywhere.Height, when + ": switch perdeu altura");
                        Assert(!on.Bounds.IntersectsWith(everywhere.Bounds), when + ": switches sobrepostos");
                        if (width < 480)
                        {
                            Equal(name.Left, on.Left, when + ": Ligada não está no extremo esquerdo");
                            Equal(name.Right, everywhere.Right, when + ": Vale no fluxo todo não está no extremo direito");
                            Equal(name.Right, cap.Right, when + ": legenda global não acompanha recuo direito");
                            Assert(cap.Height >= Draw.MeasureWrappedHeight(cap.Text, cap.Font, cap.Width), when + ": legenda global foi cortada");
                            Assert(!cap.Bounds.IntersectsWith(capOn.Bounds), when + ": legendas sobrepostas");
                            Assert(cap.Bottom < everywhere.Top && capOn.Bottom < on.Top, when + ": legenda cobre switch");
                        }
                        else
                        {
                            Equal(editor.Width - editor.LogicalToDeviceUnits(16), everywhere.Right, when + ": switch largo não acompanha recuo direito");
                            Equal(everywhere.Right, cap.Right, when + ": legenda larga não acompanha switch");
                            Assert(cap.Width >= Draw.MeasureText(cap.Text, cap.Font, 0f).Width, when + ": legenda larga cortada");
                        }
                        Equal(ContentAlignment.MiddleRight, cap.TextAlign, when + ": legenda global não está alinhada à direita");
                        Assert(on.Checked && !everywhere.Checked, when + ": layout trocou estado dos switches");
                        Assert(!editor.HasChanges, when + ": layout criou rascunho alterado");
                        if (width == 320 || width == 620) SaveReactionControls3514(editor, "editor", width, scale);
                    }
                }
            });
        }

        private static void TestReactionActionClick3514()
        {
            foreach (float scale in new[] { 1f, 1.25f, 1.5f })
            AtReactionScale3514(scale, delegate
            {
                using (var card = new ReactionCard())
                {
                    card.Width = card.LogicalToDeviceUnits(450);
                    card.Fill(new Reaction { Name = "Carta", Act = "none", Then = "continue" }, ReactionPlace.InMain("Início", 1, 1), null, 0, true, "", false, true);
                    var chosen = new List<string>();
                    card.ActChosen += delegate(string act) { chosen.Add(act); };
                    var action = card.ActControl;
                    var mouseDown = typeof(Segmented).GetMethod("OnMouseDown", BindingFlags.Instance | BindingFlags.NonPublic);
                    foreach (int cell in new[] { 0, 1, 2 })
                    {
                        var at = CellCenter345(action, cell);
                        if (cell == 2) at.X = action.Width - action.LogicalToDeviceUnits(6);
                        mouseDown.Invoke(action, new object[] { new MouseEventArgs(MouseButtons.Left, 1, at.X, at.Y, 0) });
                        Equal(cell, action.SelectedIndex, "a opção deixou de aceitar clique na sua área preenchida");
                    }
                    Equal("clicks,macro,none", string.Join(",", chosen.ToArray()), "o preenchimento mudou o sentido das ações");
                }
            });
        }

        private static void SaveReactionControls3514(Control control, string name, int width, float scale)
        {
            string output = Environment.GetEnvironmentVariable("MT_FOTOS3514_ROOT");
            if (string.IsNullOrEmpty(output)) return;
            Directory.CreateDirectory(output);
            using (var image = new Bitmap(control.Width, control.Height))
            {
                control.DrawToBitmap(image, control.ClientRectangle);
                image.Save(Path.Combine(output, name + "-" + width + "-" + (int)(scale * 100) + ".png"), System.Drawing.Imaging.ImageFormat.Png);
            }
        }
    }
}
