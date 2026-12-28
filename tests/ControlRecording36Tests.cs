using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterControlRecording36Tests()
        {
            Run("3.6 Controle: Novo macro preserva a escolha quando o arquivo não pode ser salvo", TestNewRecordingBlocked36);
            Run("3.6 Controle: Gravar de novo repete Novo macro e nunca assume a gravação descartada", TestRetryAnother36);
            Run("3.6 Controle: a tecla Gravar segue o lado emprestado ao fluxo", TestFlowRecordKey36);
        }

        private static void WithRecording36(Action<MainForm, string> check)
        {
            ResetFormState();
            string name = "controle-gravacao-" + Guid.NewGuid().ToString("N");
            string original = SaveMacro(ClientMacro(name, 3), name);
            try
            {
                Assert(new Settings { Target = "desktop", CompactOnPlay = false, FlowsWide = true }.Save(),
                    "não salvou as configurações de ensaio");
                using (var form = new ConcealedMainForm3521())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(100);
                    NoAdbCheck3518(form);
                    Load36(form, original);
                    check(form, original);
                }
            }
            finally { DeleteMacros(name); ResetFormState(); }
        }

        // Start through the real menu/shortcut paths. As in Record(), feed
        // captures directly into the fixture without moving the mouse.
        private static void StartAnother36(MainForm form, bool retry)
        {
            var question = Answering("Cancelar", delegate
            {
                if (retry) InvokeForm(form, "ToggleRecord", new Type[0]);
                else ((IPageHost)form).MakeNew("macro");
            });
            Assert(question == null, "gravar outro pediu para substituir o arquivo selecionado");
            Assert(FormField<bool>(form, "_recording") && FormField<bool>(form, "_recordFresh"), "a gravação separada não começou");
            var recorder = FormField<object>(form, "_recorder");
            var capture = recorder.GetType().GetNestedType("Capture", BindingFlags.NonPublic);
            var entries = (IList)recorder.GetType().GetField("_captures", Hidden).GetValue(recorder);
            entries.Add(NewCapture(capture, 500, 400, 500, 400, 100, 160));
            entries.Add(NewCapture(capture, 560, 400, 560, 400, 900, 960));
        }

        private static void TestNewRecordingBlocked36()
        {
            WithRecording36(delegate(MainForm form, string original)
            {
                var slot = SlotMacro36(form, 0);
                var before = File.ReadAllBytes(original);
                Directory.CreateDirectory(FlowLibrary.Dir);
                string broken = Path.Combine(FlowLibrary.Dir, Guid.NewGuid().ToString("N") + FlowLibrary.Extension);
                string drafts = Path.Combine(Settings.Dir, "Rascunhos");
                Directory.CreateDirectory(drafts);
                var existing = new HashSet<string>(Directory.GetFiles(drafts), StringComparer.OrdinalIgnoreCase);
                string copy = null;
                try
                {
                    StartAnother36(form, false);
                    File.WriteAllText(broken, "{");
                    var prompts = Answering("Depois", delegate { InvokeForm(form, "StopRecording", new Type[0]); });
                    Assert(prompts == null, "uma gravação que não foi para a Biblioteca pediu nome");
                    Assert(ReferenceEquals(slot, SlotMacro36(form, 0)), "a escolha foi trocada antes de salvar a nova gravação");
                    Equal(original, SelectedPath(form), "a vaga perdeu o caminho original");
                    Equal(original, Settings.Load().Slot1Path, "a vaga no disco mudou");
                    Assert(Equal35(before, File.ReadAllBytes(original)), "o arquivo anterior mudou");
                    foreach (string file in Directory.GetFiles(drafts))
                        if (!existing.Contains(file)) { copy = file; break; }
                    Assert(copy != null && Macro.Load(copy).Steps.Count == 2, "a gravação não foi preservada no rascunho");
                    StringContains(FormField<TextLabel>(form, "lblInfo").Text, copy, "o aviso não identifica o arquivo recuperável");
                    var duplicate = Answering("Cancelar", delegate { InvokeForm(form, "SaveCopy", new Type[0]); });
                    Assert(duplicate == null, "Duplicar ofereceu um nome sem conhecer as referências");
                    StringContains(FormField<TextLabel>(form, "lblStatus").Text, "Não consegui salvar", "Duplicar falhou em silêncio");
                }
                finally
                {
                    File.Delete(broken);
                    if (copy != null) File.Delete(copy);
                }
            });
        }

        private static void TestRetryAnother36()
        {
            WithRecording36(delegate(MainForm form, string original)
            {
                var before = File.ReadAllBytes(original);
                string made, buttons, texts;
                Action stop = delegate { InvokeForm(form, "StopRecording", new Type[0]); };
                StartAnother36(form, false);
                Assert(AnswerName354(form, "Gravar de novo", stop, out made, out buttons, out texts), "faltou a escolha de nome");
                Assert(!File.Exists(made) && InTrash354(made), "o descarte não foi para a Lixeira");
                Equal(original, SelectedPath(form), "o Controle não devolveu o macro anterior");
                Assert(!FormField<bool>(form, "_recording"), "o descarte iniciou a gravação sem a tecla");
                StartAnother36(form, true);
                string moved = original + ".moved";
                File.Move(original, moved);
                try
                {
                    Assert(AnswerName354(form, "Gravar de novo", stop, out made, out buttons, out texts), "a segunda gravação não era nova");
                    Equal("", SelectedPath(form), "a vaga apontou para a gravação descartada");
                    Assert(!SlotMacro36(form, 0).HasContent && !File.Exists(made), "um item descartado ficou pronto para rodar");
                    Assert(Equal35(before, File.ReadAllBytes(moved)), "o atalho substituiu o macro de antes");
                    StringContains(FormField<TextLabel>(form, "lblInfo").Text, "reabrir", "a falha ao repor o arquivo ficou escondida");
                }
                finally { File.Move(moved, original); }
            });
        }

        private static void TestFlowRecordKey36()
        {
            Flow flow;
            string path = BossFlowPath35(out flow);
            var target = new FlowRecordTarget { FlowPath = path, FlowName = flow.Name, Part = "node",
                NodeId = flow.Reactions[1].Next.Id, What = "Tela do chefão", Desktop = true };
            try
            {
                WithRecording36(delegate(MainForm form, string original)
                {
                    Do36(form, "AddSecondSlot");
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 0);
                    string why;
                    Assert(((IPageHost)form).RecordForFlow(target, out why), "o empréstimo não começou: " + why);
                    InvokeForm(form, "TogglePlay", new[] { typeof(int) }, 1);
                    Equal(1, FormField<int>(form, "_sel"), "o teste não mudou para o outro lado");
                    StringContains(SlotString(Slot(form, 1), "RefusedWhy"), "Grave algo antes", "o segundo lado não recusou a execução");
                    Equal(MainForm.FullView.ForFlow, form.CurrentFullViewForTests, "a tela saiu da gravação do fluxo");
                    InvokeForm(form, "ToggleRecord", new Type[0]);
                    Equal(0, FormField<int>(form, "_sel"), "a tecla foi para o outro lado");
                    Assert(FormField<bool>(form, "_recording") && form.FlowRecordActive, "a tecla não iniciou a gravação do fluxo");
                    InvokeForm(form, "StopRecording", new Type[0]);
                    Do36(form, "BackToFlow");
                    Equal(original, SlotString(Slot(form, 0), "Path"), "a vaga emprestada não voltou");
                    Equal("", SlotString(Slot(form, 1), "Path"), "a gravação alterou o outro lado");
                });
            }
            finally { FreshFlows(); DeleteMacros("Enel-Portal", "Luta do boss"); }
        }
    }
}
