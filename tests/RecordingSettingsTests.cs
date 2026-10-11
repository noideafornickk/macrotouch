using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.3: the recordings in the settings, their cleaning when the app
    // opens, and the copy that comes from another version.
    internal static partial class RegressionTests
    {
        private static T PageField<T>(object page, string name)
        {
            var f = page.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            // ReactionForm is now only a dialog host. The editor's production
            // controls / working copy live in the same reusable component
            // as the flow inspector; inspect those instead of adding aliases.
            var reactionForm = page as ReactionForm;
            if (f == null && reactionForm != null)
            {
                page = reactionForm.Editor;
                f = page.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            }
            Assert(f != null, "campo da página não encontrado: " + name);
            return (T)f.GetValue(page);
        }

        private static void TestRecordingSettingsCard()
        {
            FreshRecordingsDir();
            FreshFlows();
            string opened = null;
            RoundRecordings.OpenFolderForTests = delegate(string dir) { opened = dir; };
            try
            {
                var mine = MakeRecordingAt(DateTime.Now.AddDays(-2), 101);
                var orphan = MakeRecordingAt(DateTime.Now.AddDays(-3), 103);
                var flow = new Flow { Name = "Farm de boss" };
                flow.Recording = mine.Id;
                FlowLibrary.Save(flow, "Farm de boss");
                var host = new FakePageHost();
                host.S.RecordingKeepDays = 30;
                using (var page = new PlaybackPage(host))
                {
                    page.Size = new Size(700, 900);
                    page.EnterPage();
                    Equal(1, PageField<Segmented>(page, "_keep").SelectedIndex, "30 dias não veio escolhido");
                    var row = PageField<SettingRow>(page, "_storedRow");
                    Equal("2 gravações: Farm de boss e Fluxo 103 (sem fluxo).", row.Desc.Text, "o que está guardado");
                    Equal(RoundRecorder.SizeText(RoundRecordings.TotalBytes()), PageField<TextLabel>(page, "_storedSize").Text, "quanto ocupam");
                    // Nunca: saved at once.
                    PageField<Segmented>(page, "_keep").SelectedIndex = 2;
                    Equal(0, host.S.RecordingKeepDays, "Nunca não ficou nas configurações");
                    PageField<Segmented>(page, "_keep").SelectedIndex = 0;
                    Equal(7, host.S.RecordingKeepDays, "7 dias não ficou nas configurações");
                    ClickControl(PageField<IconButton>(page, "_openDir"));
                    Equal(RoundRecordings.Dir, opened, "Abrir a pasta não abriu a pasta das gravações");
                    // Apagar todas asks first; Cancelar keeps them.
                    host.AskAnswer = 0;
                    ClickControl(PageField<IconButton>(page, "_deleteAll"));
                    StringContains(host.LastAsk, "As 2 gravações", "a pergunta não disse quantas");
                    StringContains(host.LastAsk, "As reações continuam", "a pergunta não disse que as reações ficam");
                    Assert(RoundRecordings.Exists(mine.Id) && RoundRecordings.Exists(orphan.Id), "Cancelar apagou gravação");
                    host.AskAnswer = 1;
                    ClickControl(PageField<IconButton>(page, "_deleteAll"));
                    Assert(!RoundRecordings.Exists(mine.Id) && !RoundRecordings.Exists(orphan.Id), "Apagar todas deixou gravação");
                    Equal("Nenhuma gravação guardada.", row.Desc.Text, "depois de apagar, o cartão não disse que não há nenhuma");
                    Assert(!PageField<IconButton>(page, "_deleteAll").Enabled, "sem gravações, Apagar todas ficou ativo");
                    StringContains(PageField<NoticeLabel>(page, "Notice").Text, "2 gravações apagadas", "a página não disse o que apagou");
                    // The flow keeps working without it (its reactions keep their own pictures).
                    Assert(Flow.Load(FlowLibrary.PathFor("Farm de boss")) != null, "apagar as gravações estragou o fluxo");
                }
            }
            finally
            {
                RoundRecordings.OpenFolderForTests = null;
                FreshRecordingsDir();
                FreshFlows();
            }
        }

        private static void TestRecordingsCleanedAtStart()
        {
            ResetFormState();
            FreshRecordingsDir();
            bool before = MainForm.CleanRecordingsAtStart;
            var done = new ManualResetEvent(false);
            List<string> gone = null;
            MainForm.RecordingsCleanedForTests = delegate(List<string> ids) { gone = ids; done.Set(); };
            MainForm.CleanRecordingsAtStart = true;
            try
            {
                var old = MakeRecordingAt(DateTime.Now.AddDays(-10), 111);
                var young = MakeRecordingAt(DateTime.Now.AddDays(-2), 113);
                var s = new Settings { RecordingKeepDays = 7 };
                Assert(s.Save(), "settings não salvou: " + Settings.LastSaveError);
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    Assert(PumpUntil(delegate { return done.WaitOne(0); }, 10000), "abrir o app não limpou as gravações");
                    form.Hide();
                }
                Equal(old.Id, Joined(gone), "abrir o app apagou outra coisa");
                Assert(!RoundRecordings.Exists(old.Id), "a gravação sem uso há 10 dias ficou");
                Assert(RoundRecordings.Exists(young.Id), "a gravação de 2 dias foi apagada");
                // Nunca: nothing goes.
                var older = MakeRecordingAt(DateTime.Now.AddDays(-40), 115);
                s.RecordingKeepDays = 0;
                Assert(s.Save(), "settings não salvou: " + Settings.LastSaveError);
                done.Reset();
                gone = null;
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    Assert(PumpUntil(delegate { return done.WaitOne(0); }, 10000), "abrir o app com Nunca não passou pela limpeza");
                    form.Hide();
                }
                Equal(0, gone.Count, "com Nunca, abrir o app apagou gravação");
                Assert(RoundRecordings.Exists(older.Id), "com Nunca, a gravação de 40 dias foi apagada");
            }
            finally
            {
                MainForm.CleanRecordingsAtStart = before;
                MainForm.RecordingsCleanedForTests = null;
                FreshRecordingsDir();
                ResetFormState();
            }
        }

        private static void TestBringRecordingsFromOtherCopy()
        {
            FreshBox();
            FreshFlows();
            FreshRecordingsDir();
            string oldRoot = Path.Combine(ImportBox, "antiga", "MacroTouch");
            string link = null, outside = NewTempDir();
            try
            {
                // A recording made there: moved into the other copy's folder.
                var made = MakeRecordingAt(DateTime.Now.AddDays(-1), 121);
                var theirs = Path.Combine(oldRoot, RoundRecordings.FolderName, made.Id);
                Directory.CreateDirectory(Path.GetDirectoryName(theirs));
                Directory.Move(made.Folder, theirs);
                File.WriteAllText(Path.Combine(theirs, "nota.txt"), "de lá");
                Directory.CreateDirectory(Path.Combine(oldRoot, "Fluxos"));
                var flow = new Flow { Name = "Fluxo com gravação" };
                flow.Recording = made.Id;
                flow.Save(Path.Combine(oldRoot, "Fluxos", "Fluxo com gravação.json"));
                // A flow there whose recording leads elsewhere (a junction): not followed.
                var linkId = RoundRecordings.NewId(DateTime.Now.AddDays(-2));
                File.WriteAllText(Path.Combine(outside, RoundRecording.IndexName), File.ReadAllText(Path.Combine(theirs, RoundRecording.IndexName)));
                link = Path.Combine(oldRoot, RoundRecordings.FolderName, linkId);
                MakeJunction(link, outside);
                var other = new Flow { Name = "Fluxo da junção" };
                other.Recording = linkId;
                other.Save(Path.Combine(oldRoot, "Fluxos", "Fluxo da junção.json"));

                var result = Importer.Copy(new Importer.Source { Root = oldRoot }, Settings.Dir, false, false);
                Equal(2, result.Flows, "os fluxos da outra cópia não vieram: " + result.Summary());
                Equal(1, result.Recordings, "a gravação do fluxo não veio junto: " + result.Summary());
                StringContains(result.Summary(), "1 gravação", "o resumo não contou a gravação");
                var here = RoundRecordings.Open(made.Id);
                Assert(here != null && here.Shots.Count == made.Shots.Count, "a gravação trazida não abre aqui");
                Assert(File.Exists(here.PhotoPath(0)), "as fotos da gravação não vieram");
                Assert(!File.Exists(Path.Combine(here.Folder, "nota.txt")), "um arquivo alheio veio com a gravação");
                Assert(!RoundRecordings.Exists(linkId) && !Directory.Exists(Path.Combine(RoundRecordings.Dir, linkId)), "a gravação da junção foi trazida");
                Equal(made.Id, Flow.Load(Path.Combine(FlowLibrary.Dir, "Fluxo com gravação.json")).Recording, "o fluxo trazido perdeu a gravação");
                // Again: the flow is the same and its recording is already here.
                var again = Importer.Copy(new Importer.Source { Root = oldRoot }, Settings.Dir, false, false);
                Equal(0, again.Recordings, "trazer de novo copiou a gravação outra vez");
                // A recording deleted here comes back with a flow that is the same.
                RoundRecordings.Delete(made.Id);
                var back = Importer.Copy(new Importer.Source { Root = oldRoot }, Settings.Dir, false, false);
                Equal(1, back.Recordings, "a gravação apagada aqui não voltou com o fluxo igual");
            }
            finally
            {
                if (link != null && Directory.Exists(link)) Directory.Delete(link);   // the junction only
                if (Directory.Exists(ImportBox)) Directory.Delete(ImportBox, true);
                Directory.Delete(outside, true);
                FreshRecordingsDir();
                FreshFlows();
            }
        }
    }
}
