using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.6: the redesign of the Fluxos page, the Controle and the Biblioteca.
    internal static partial class RegressionTests
    {
        private static void RegisterRedesign36Tests()
        {
            RegisterWords36Tests();
            RegisterControl36Tests();
            RegisterFlows36Tests();
            RegisterViewer36Tests();
        }

        // ---- the card's Depois, by the key of each choice ("switch", "back:") ----

        private static void ChooseThen36(ReactionCard card, string key)
        {
            Assert(card.ThenValues.Contains(key), "o Depois não oferece " + key + ": " + string.Join(",", card.ThenValues.ToArray()));
            card.ChooseThen(key);
            PumpFor(60);
        }

        private static string ThenWords36(ReactionCard card) { return ThenWords36(card, card.ThenNow); }

        private static string ThenWords36(ReactionCard card, string key)
        {
            int at = card.ThenValues.IndexOf(key);
            return at < 0 ? "" : card.ThenWords[at];
        }

        // ---- the panel: what is chosen on the map, or the flow's settings ----

        private static bool SettingsShown36(FlowsPage page)
        {
            return OwnVisibleState(PageField<ScrollHost>(page, "_runBody")) && !OwnVisibleState(PageField<ScrollHost>(page, "_detailBody"));
        }

        // Keep the return point local to the page under test. Settings are
        // reached through their header button, details through the map.
        private sealed class ReturnPoint36 { internal string Reaction, Node; }
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FlowsPage, ReturnPoint36> ReturnPoints36 =
            new System.Runtime.CompilerServices.ConditionalWeakTable<FlowsPage, ReturnPoint36>();

        private static void ShowPaneTab3515(FlowsPage page, int part)
        {
            bool now = SettingsShown36(page);
            if (part == 0)
            {
                if (!now)
                {
                    ReturnPoints36.Remove(page);
                    ReturnPoints36.Add(page, new ReturnPoint36 { Reaction = PageField<string>(page, "_selectReaction"), Node = PageField<string>(page, "_selectNode") });
                }
                var setup = PageField<IconButton>(page, "_setup");
                Assert(OwnVisibleState(setup) && setup.Enabled, "Ajustes não está disponível");
                ClickControl(setup);
            }
            else if (part == 1 && now)
            {
                ReturnPoint36 previous;
                if (!ReturnPoints36.TryGetValue(page, out previous)) previous = new ReturnPoint36();
                var map = page.MapControl;
                int row = previous.Reaction == null ? -1 : map.Rows.FindIndex(r => r.Id == previous.Reaction);
                string node = previous.Node;
                if (node != null && PageField<Flow>(page, "_flow").FindNode(node) == null) node = null;
                string item = row >= 0 ? "r:" + row : !string.IsNullOrEmpty(node) ? "n:" + node : "main";
                CallHidden(map, "RevealWithSource", item);
                Point point = row >= 0 ? map.CenterOfRow(row) : item == "main" ? map.CenterOfMain : map.CenterOfNode(node);
                ClickMap(map, point);
                ReturnPoints36.Remove(page);
            }
            PumpFor(20);
        }

        // ---- Mais opções of the chosen reaction, a draft in the panel ----

        private static ReactionOptions OptionsNow36(FlowsPage page) { return PageField<ReactionOptions>(page, "_options"); }

        private static ReactionOptions Options36(FlowsPage page)
        {
            var advanced = PageField<ReactionCard>(page, "_card").AdvancedButton;
            Assert(advanced.Enabled && OwnVisibleState(advanced), "Mais opções indisponível no cartão");
            ClickControl(advanced);
            PumpFor(20);
            var options = OptionsNow36(page);
            Assert(options != null && options.Visible, "Mais opções não abriu no painel");
            Assert(ReferenceEquals(options.Parent, PageField<Card>(page, "_pane")), "Mais opções abriu fora do painel");
            return options;
        }

        // Typed over the name, as the person would.
        private static void OptionName36(ReactionOptions options, string name)
        {
            options.NameField.SelectAllAndFocus();
            CallHidden(options.NameField, "InsertText", name);
        }

        // ---- the order a stage looks in: ↑ in its list ("" the first stage) ----

        private static NodeCard.LookRow LookRow36(FlowsPage page, string nodeId, string reactionId)
        {
            if (string.IsNullOrEmpty(nodeId)) CallHidden(page, "ChooseMain"); else CallHidden(page, "ChooseNode", nodeId);
            PumpFor(20);
            var row = PageField<NodeCard>(page, "_nodeCard").LookFor(reactionId);
            Assert(row != null, "a etapa não lista a reação " + reactionId);
            return row;
        }

        private static void RaiseLook36(FlowsPage page, string nodeId, string reactionId)
        {
            var row = LookRow36(page, nodeId, reactionId);
            Assert(row.Look.CanRise, "a reação " + row.Look.Name + " já é a primeira do grupo dela");
            ClickControl(row.Up);
            PumpFor(30);
        }

        // The line under the flow's title, when it says how the last run ended.
        private static bool ResultShown36(FlowsPage page)
        {
            return OwnVisibleState(page.StateLine) && page.StateLine.Now == TitleLine.Tone.Ended;
        }
    }
}
