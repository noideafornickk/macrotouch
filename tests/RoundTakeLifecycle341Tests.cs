using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RunRoundTakeLifecycle341Tests()
        {
            Run("3.4.1 fechamento A1: Dispose durante rodada encerra timer, faixa e escritor sem Close", TestRoundTakeDispose341);
        }

        private static int Take341Handlers(Player player, string name)
        {
            var value = (Delegate)typeof(Player).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(player);
            return value == null ? 0 : value.GetInvocationList().Length;
        }

        private static void TestRoundTakeDispose341()
        {
            Assert(ChromeForm.QuietForTests, "a faixa precisa ficar cloaked nesta prova");
            ResetFormState(); FreshFlows(); FreshRecordingsDir();
            object take = null;
            MainForm form = null;
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            try
            {
                string flowPath = FlowLibrary.Save(new Flow { Name = "Dispose rodada 341", Main = "principal-inerte.json" }, "Dispose rodada 341");
                form = new MainForm(); // no Show/Handle: no real hotkeys or foreground hook
                Assert(!form.IsHandleCreated, "a janela principal instalaria hooks reais");
                object slot = FormField<Array>(form, "_slots").GetValue(0);
                var player = (Player)slot.GetType().GetField("Player").GetValue(slot);
                int looked = Take341Handlers(player, "FlowLooked"), state = Take341Handlers(player, "StateChanged");
                var rec = StartRecording("Dispose rodada 341", DateTime.Now);
                Assert(FeedAndWait(rec, Backdrop(80, 60, 31), 0), "a foto sintética não foi aceita");
                take = NewTake(form, 0, flowPath, false);
                typeof(MainForm).GetField("_activeTake", flags).SetValue(form, take);
                typeof(MainForm).GetField("_pendingTake", flags).SetValue(form, NewTake(form, 1, flowPath, false));
                var screen = SystemInformation.VirtualScreen;
                Func<Rectangle> area = delegate { return new Rectangle(screen.Left - 1000, screen.Top - 1000, 640, 360); };
                var main = new Macro { Name = "Inerte", Target = "desktop", Resolution = "640x360" };
                take.GetType().GetMethod("Begin").Invoke(take, new object[] { rec, slot, Flow.Load(flowPath), main, area });
                var timer = (System.Windows.Forms.Timer)take.GetType().GetField("_tick", flags).GetValue(take);
                var bar = TakeBarOf(take);
                Assert(timer.Enabled && bar.Visible && Native.IsCloaked(bar.Handle), "a rodada não abriu faixa oculta e timer ativo");
                Assert(!player.IsRunning && !form.IsHandleCreated, "o cenário não pode iniciar player/input ou hooks da MainForm");
                Assert(Take341Handlers(player, "FlowLooked") > looked && Take341Handlers(player, "StateChanged") > state, "callbacks da rodada não foram inscritos");

                form.Dispose(); // deliberately no Close/FormClosed/OnClosingForm
                Assert(!timer.Enabled, "Dispose deixou timer da rodada ativo");
                Assert(bar.IsDisposed, "Dispose deixou faixa da rodada viva");
                Assert(ActiveTake(form) == null && FormField<object>(form, "_pendingTake") == null, "Dispose reteve rodada ativa/pendente");
                Equal(looked, Take341Handlers(player, "FlowLooked"), "Dispose reteve callback de foto");
                Equal(state, Take341Handlers(player, "StateChanged"), "Dispose reteve callback de estado");
                Assert(!rec.Feed(Backdrop(80, 60, 32), 1000), "escritor continuou aceitando fotos depois de Dispose");
                string id = FlowRecording(flowPath);
                Assert(id == rec.Id, "Dispose não vinculou as fotos ao fluxo");
                var saved = RoundRecordings.Open(id);
                Assert(saved != null && saved.Finished && saved.Shots.Count == 1, "Dispose não finalizou a foto já gravada");
                form.Dispose(); // idempotent, no duplicate finalization
                Equal(id, FlowRecording(flowPath), "segundo Dispose alterou a gravação finalizada");
                PumpFor(400);
            }
            finally
            {
                // A failing mutation must not itself leave the writer/bar alive.
                if (take != null) take.GetType().GetMethod("EndOnClose").Invoke(take, null);
                if (form != null) form.Dispose();
                FreshRecordingsDir(); FreshFlows(); ResetFormState();
            }
        }
    }
}
