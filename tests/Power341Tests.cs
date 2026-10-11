using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RunPower341Tests()
        {
            Run("3.4.1: energia: zero e exceção não fingem sucesso, avisam e repetem", TestPower341Failure);
            Run("3.4.1: energia: liberar falha, relógio tenta novamente sem macro rodando", TestPower341ReleaseFailure);
            Run("3.4.1: energia: duas vagas compartilham pedido até a última parar", TestPower341TwoSlots);
            Run("3.4.1: energia: Dispose sem Close libera na thread dona e limita tentativas", TestPower341Dispose);
            Run("3.4.1: energia: aviso aparece na faixa compacta de uma e duas vagas sem esconder Parar", TestPower341Compact);
        }

        private static object Power341Slot(MainForm form, int index, bool running)
        {
            object slot = FormField<Array>(form, "_slots").GetValue(index);
            slot.GetType().GetField("Running").SetValue(slot, running);
            return slot;
        }

        private static void TestPower341Failure()
        {
            ResetFormState();
            int calls = 0;
            MainForm.SetExecutionStateForTests = delegate(uint flags)
            {
                calls++;
                if (calls == 1) return 0;
                if (calls == 2) throw new InvalidOperationException("Windows indisponível");
                return Native.ES_CONTINUOUS;
            };
            try
            {
                using (var form = new MainForm())
                {
                    object slot = Power341Slot(form, 0, true);
                    InvokeForm(form, "SyncKeepAwake", new Type[0]);
                    Assert(!FormField<bool>(form, "_keptAwake"), "retorno zero virou sucesso");
                    StringContains(FormField<string>(form, "_powerNote"), "não confirmou", "falha ficou invisível");
                    string line = (string)typeof(MainForm).GetMethod("RunLine", BindingFlags.NonPublic | BindingFlags.Instance)
                        .Invoke(form, new[] { slot });
                    StringContains(line, "Energia", "aviso não alcançou a linha de execução");
                    InvokeForm(form, "ClockTick", new Type[0]);
                    Assert(!FormField<bool>(form, "_keptAwake"), "exceção virou sucesso");
                    Equal(2, calls, "o relógio não repetiu a tentativa");
                    InvokeForm(form, "ClockTick", new Type[0]);
                    Assert(FormField<bool>(form, "_keptAwake"), "recuperação não confirmou o pedido");
                    Equal("", FormField<string>(form, "_powerNote"), "aviso sobreviveu à recuperação");
                    InvokeForm(form, "ClockTick", new Type[0]);
                    Equal(3, calls, "pedido aceito foi repetido");
                    Power341Slot(form, 0, false);
                }
            }
            finally { MainForm.SetExecutionStateForTests = null; ResetFormState(); }
        }

        private static void TestPower341ReleaseFailure()
        {
            ResetFormState();
            var flagsSeen = new List<uint>();
            MainForm.SetExecutionStateForTests = delegate(uint flags)
            {
                flagsSeen.Add(flags);
                return flagsSeen.Count == 2 ? 0u : Native.ES_CONTINUOUS;
            };
            try
            {
                using (var form = new MainForm())
                {
                    Power341Slot(form, 0, true);
                    InvokeForm(form, "SyncKeepAwake", new Type[0]);
                    Power341Slot(form, 0, false);
                    InvokeForm(form, "SyncKeepAwake", new Type[0]);
                    Assert(FormField<bool>(form, "_keptAwake"), "liberação não aceita foi esquecida");
                    Assert(FormField<Timer>(form, "_clockTimer").Enabled, "sem relógio para tentar liberar novamente");
                    StringContains(FormField<Control>(form, "lblInfo").Text, "não confirmou liberar", "falha de liberação silenciosa");
                    InvokeForm(form, "ClockTick", new Type[0]);
                    Assert(!FormField<bool>(form, "_keptAwake"), "liberação recuperada não foi guardada");
                    Assert(!FormField<Timer>(form, "_clockTimer").Enabled, "relógio ficou vivo sem necessidade");
                    Equal(3, flagsSeen.Count, "não houve nova tentativa");
                    Equal(Native.ES_CONTINUOUS, flagsSeen[2], "tentou pedir energia em vez de liberar");
                }
            }
            finally { MainForm.SetExecutionStateForTests = null; ResetFormState(); }
        }

        private static void TestPower341TwoSlots()
        {
            ResetFormState();
            var asked = new List<uint>();
            MainForm.SetExecutionStateForTests = delegate(uint flags) { asked.Add(flags); return Native.ES_CONTINUOUS; };
            try
            {
                using (var form = new MainForm())
                {
                    Power341Slot(form, 0, true);
                    InvokeForm(form, "SyncKeepAwake", new Type[0]);
                    Power341Slot(form, 1, true);
                    InvokeForm(form, "SyncKeepAwake", new Type[0]);
                    Power341Slot(form, 0, false);
                    InvokeForm(form, "SyncKeepAwake", new Type[0]);
                    Equal(1, asked.Count, "parar primeira vaga liberou pedido da outra");
                    Power341Slot(form, 1, false);
                    InvokeForm(form, "SyncKeepAwake", new Type[0]);
                    Equal(2, asked.Count, "última vaga não liberou");
                    Equal(Native.ES_CONTINUOUS, asked[1], "liberação incorreta");
                }
            }
            finally { MainForm.SetExecutionStateForTests = null; ResetFormState(); }
        }

        private static void TestPower341Dispose()
        {
            ResetFormState();
            int calls = 0, owner = System.Threading.Thread.CurrentThread.ManagedThreadId;
            MainForm.SetExecutionStateForTests = delegate(uint flags)
            {
                Equal(owner, System.Threading.Thread.CurrentThread.ManagedThreadId, "pedido mudou de thread");
                calls++;
                return calls == 2 || calls == 3 ? 0u : Native.ES_CONTINUOUS;
            };
            try
            {
                var form = new MainForm();
                Power341Slot(form, 0, true);
                InvokeForm(form, "SyncKeepAwake", new Type[0]);
                form.Dispose();
                Equal(4, calls, "Dispose não fez as tentativas limitadas de liberação");
                Assert(!FormField<bool>(form, "_keptAwake"), "Dispose esqueceu a liberação recuperável");

                calls = 0;
                MainForm.SetExecutionStateForTests = delegate(uint flags) { return ++calls == 1 ? Native.ES_CONTINUOUS : 0u; };
                form = new MainForm();
                Power341Slot(form, 0, true);
                InvokeForm(form, "SyncKeepAwake", new Type[0]);
                form.Dispose();
                Equal(4, calls, "falha permanente repetiu sem limite");
                Assert(FormField<bool>(form, "_keptAwake"), "falha permanente foi declarada sucesso");
            }
            finally { MainForm.SetExecutionStateForTests = null; ResetFormState(); }
        }

        private static void TestPower341Compact()
        {
            ResetFormState();
            bool succeeds = false;
            MainForm.SetExecutionStateForTests = delegate(uint flags) { return succeeds ? Native.ES_CONTINUOUS : 0u; };
            try
            {
                using (var form = new MainForm())
                {
                    var slots = FormField<Array>(form, "_slots");
                    for (int count = 1; count <= 2; count++)
                    {
                        for (int i = 0; i < count; i++)
                        {
                            object slot = slots.GetValue(i);
                            slot.GetType().GetField("Used").SetValue(slot, true);
                            slot.GetType().GetField("Macro").SetValue(slot, StepsMacro("Energia " + i, i == 0 ? "desktop" : "emulator"));
                            typeof(MainForm).GetMethod("MarkRunStarted", BindingFlags.Instance | BindingFlags.NonPublic, null,
                                new[] { slot.GetType(), typeof(bool), typeof(string), typeof(bool) }, null)
                                .Invoke(form, new object[] { slot, true, "", true });
                        }
                        InvokeForm(form, "SyncKeepAwake", new Type[0]);
                        InvokeForm(form, "UpdateCompact", new Type[0]);
                        Assert(FormField<bool>(form, "_compact"), "cenário não compactou como a configuração padrão");
                        Assert(!OwnVisibleState(FormField<Control>(form, "pnlMain")), "janela principal deveria estar escondida");
                        for (int i = 0; i < count; i++)
                        {
                            var main = FormField<TextLabel>(form, i == 0 ? "lblCompactMain" : "lblCompact2Main");
                            var stop = FormField<IconButton>(form, i == 0 ? "btnCompactStop" : "btnCompactStop2");
                            Assert(OwnVisibleState(main) && main.Text.Contains("suspender"), "aviso não apareceu na faixa da vaga " + i);
                            Assert(stop.Enabled && OwnVisibleState(stop), "aviso escondeu Parar");
                            Assert(main.Right < stop.Left, "aviso cobriu Parar");
                            StringContains(FormField<ToolTip>(form, "_tips").GetToolTip(main), "não confirmou", "faixa perdeu detalhe completo");
                        }
                        // Recover, then fail to release with no slot left running.
                        succeeds = true;
                        InvokeForm(form, "ClockTick", new Type[0]);
                        Assert(!FormField<TextLabel>(form, "lblCompactMain").Text.Contains("suspender"), "aviso não saiu depois de aceito");
                        for (int i = 0; i < count; i++) Power341Slot(form, i, false);
                        succeeds = false;
                        InvokeForm(form, "SyncKeepAwake", new Type[0]);
                        StringContains(FormField<ToolTip>(form, "_tips").GetToolTip(FormField<TextLabel>(form, "lblCompactMain")),
                            "liberar", "liberação pendente sumiu da faixa");
                        succeeds = true;
                        InvokeForm(form, "ClockTick", new Type[0]);
                        Equal("", FormField<string>(form, "_powerNote"), "liberação recuperada não limpou aviso");
                        succeeds = false;
                    }
                }
            }
            finally { MainForm.SetExecutionStateForTests = null; ResetFormState(); }
        }
    }
}
