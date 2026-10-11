using System;
using System.Drawing;
using System.Reflection;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RunFlowMapLayoutTests()
        {
            Run("3.5.10 mapa: recolher detalhes preserva zoom real e foco da vista automática", TestMapAutomaticLayoutViewport);
            Run("3.5.10 mapa: vista manual e seleção sobrevivem ao layout; Ajustar continua explícito", TestMapManualLayoutViewport);
            Run("3.5.10 mapa: a vista capturada é a exibida, mesmo com o antigo cartão sobreposto", TestMapDisplayedLayoutViewport);
            Run("3.5.10 mapa: Mostrar no mapa revela a reação certa mesmo longe, sem mudar a seleção", TestMapReactionFocus3510);
        }

        // Probe what the map actually draws, independently of the new token.
        // The focal point is in world/design pixels; offsets are in control
        // pixels and must change when the body's centre moves.
        private static double[] DisplayedMapViewport3510(FlowMap map)
        {
            var values = new object[3];
            typeof(FlowMap).GetMethod("View", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(map, values);
            int heading = (int)typeof(FlowMap).GetProperty("HeadH", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(map, null);
            double dpi = map.DeviceDpi / 96.0, z = (double)values[0];
            return new[]
            {
                z,
                (map.ClientSize.Width / 2.0 - (double)values[1]) / (z * dpi),
                (heading + Math.Max(0, map.ClientSize.Height - heading) / 2.0 - (double)values[2]) / (z * dpi)
            };
        }

        private static void SameMapViewport3510(double[] before, FlowMap map, string when)
        {
            var after = DisplayedMapViewport3510(map);
            for (int i = 0; i < before.Length; i++)
                Assert(Math.Abs(before[i] - after[i]) < 0.000001,
                    when + ": mudou " + (i == 0 ? "o zoom" : i == 1 ? "o foco horizontal" : "o foco vertical") +
                    " (" + before[i] + " → " + after[i] + ")");
        }

        private static void TestMapAutomaticLayoutViewport()
        {
            using (var map = CrowdedMap(new Size(708, 210)))
            {
                Assert(!map.OwnView, "a prova precisa começar com a vista automática");
                var before = DisplayedMapViewport3510(map);
                var saved = map.CaptureViewport();
                map.Size = new Size(860, 490);
                Assert(Math.Abs(before[0] - DisplayedMapViewport3510(map)[0]) > 0.05,
                    "a sonda: sem preservar, este layout não mudaria o Ajustar automático");
                map.RestoreViewport(saved);
                Assert(map.OwnView, "a vista preservada ficou sujeita a outro Ajustar automático");
                SameMapViewport3510(before, map, "recolher detalhes a partir de Ajustar");

                // A round trip must not accumulate an offset or zoom drift.
                for (int i = 0; i < 10; i++)
                {
                    saved = map.CaptureViewport();
                    map.Size = i % 2 == 0 ? new Size(708, 210) : new Size(860, 490);
                    map.RestoreViewport(saved);
                    SameMapViewport3510(before, map, "alternar o painel pela " + (i + 1) + "ª vez");
                }
            }
        }

        private static void TestMapManualLayoutViewport()
        {
            using (var map = CrowdedMap(new Size(708, 210)))
            {
                map.Selected = "r7";
                map.SelectedNode = "contexto mantido";
                map.MainSelected = true;
                map.ZoomAt(new Point(561, 176), 1.8);
                var before = DisplayedMapViewport3510(map);
                var saved = map.CaptureViewport();
                map.Size = new Size(708, 540);
                map.RestoreViewport(saved);
                SameMapViewport3510(before, map, "ampliar o mapa com zoom manual");
                Equal("r7", map.Selected, "o layout trocou a reação selecionada");
                Equal("contexto mantido", map.SelectedNode, "o layout trocou o macro selecionado");
                Assert(map.MainSelected, "o layout perdeu a seleção do principal");
                map.Fit();
                Assert(!map.OwnView, "Ajustar deixou de voltar à vista automática");
                Assert(Math.Abs(before[0] - DisplayedMapViewport3510(map)[0]) > 0.02,
                    "Ajustar explícito não calculou a vista para o novo espaço");
            }
        }

        private static void TestMapDisplayedLayoutViewport()
        {
            using (var map = CrowdedMap(new Size(708, 320)))
            {
                map.Selected = "r7";
                map.ZoomAt(new Point(510, 190), 2.0);
                map.CoveredBelow = 190;
                var before = DisplayedMapViewport3510(map);
                var saved = map.CaptureViewport();
                map.CoveredBelow = 0;
                map.Size = new Size(708, 480);
                map.RestoreViewport(saved);
                SameMapViewport3510(before, map, "substituir a antiga sobreposição por detalhes acima");
            }
        }

        private static void TestMapReactionFocus3510()
        {
            using (var map = CrowdedMap(new Size(708, 210)))
            {
                map.Selected = "r1";
                map.SelectedNode = "seleção preservada";
                map.MainSelected = true;
                map.ZoomAt(new Point(-1800, -1400), 2.0);
                var body = new RectangleF(4, map.LogicalToDeviceUnits(30) + 4,
                    map.Width - 8, map.Height - map.LogicalToDeviceUnits(30) - 8);
                Assert(!body.IntersectsWith(map.RowOnScreen(7)), "a sonda: a reação já estava na vista antes de Mostrar no mapa");
                map.FocusOnReaction("r7", 0.8);
                Assert(body.Contains(map.RowOnScreen(7)), "Mostrar no mapa não trouxe o cartão da reação para dentro do corpo do mapa");
                Equal(80, map.ZoomPercent, "Mostrar no mapa não usou o zoom pedido");
                Equal("r1", map.Selected, "focar a reação alterou a seleção sem autorização da página");
                Equal("seleção preservada", map.SelectedNode, "focar a reação alterou o macro selecionado");
                Assert(map.MainSelected, "focar a reação perdeu a seleção do principal");

                var before = DisplayedMapViewport3510(map);
                map.FocusOnReaction("ausente", 1.0);
                map.FocusOnReaction(null, 1.0);
                map.FocusOnReaction("r7", double.NaN);
                SameMapViewport3510(before, map, "reação ausente ou zoom inválido");
                map.FocusOnReaction("r7", 200.0);
                Equal(200, map.ZoomPercent, "o foco da reação passou do zoom máximo");
                map.FocusOnReaction("r7", -1.0);
                Equal(20, map.ZoomPercent, "o foco da reação passou do zoom mínimo");
            }
        }
    }
}
