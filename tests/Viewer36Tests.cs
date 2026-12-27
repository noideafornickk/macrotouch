using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.6: the window of the photos when the page asks for one reaction: one
    // question at a time, over the photo, and back to the flow once it is saved.
    internal static partial class RegressionTests
    {
        private static void RegisterViewer36Tests()
        {
            Run("3.6 fotos: Nova reação abre já na foto, pergunta a tela, o recorte e o nome, e depois o que ele faz", TestGuidedNew36);
            Run("3.6 fotos: em Próxima etapa a tela só é olhada, e a janela devolve para a escolha do macro", TestGuidedStage36);
            Run("3.6 fotos: na recuperação, uma tela do caminho pede um clique só; a do começo nunca é clicada", TestGuidedRecovery36);
            Run("3.6 fotos: Mais uma foto se junta às outras, sem mudar o que a reação faz, até o limite", TestGuidedMore36);
            Run("3.6 fotos: Onde ele clica abre direto nos cliques e não mexe nas fotos", TestGuidedPoints36);
            Run("3.6 fotos: Tirar uma foto agora aparece quando a página pediu, e fecha sem criar nada", TestGuidedLive36);
            Run("3.6 fotos: com as fotos interrompidas, o motivo vem antes de escolher a tela", TestGuidedStopped36);
        }

        private static readonly Rectangle Sign36 = new Rectangle(160, 60, 90, 40);   // ViewerFlow352's, from 4 to 6 s

        // A click on the photo, with the mouse.
        private static void ClickPhoto36(RecordingViewer v, Point p)
        {
            var frame = ViewerField<Control>(v, "_frame");
            var at = v.MarksForTests.ToView(p);
            var lp = (IntPtr)((at.Y << 16) | (at.X & 0xFFFF));
            SendMessage(frame.Handle, 0x0201, (IntPtr)1, lp);
            SendMessage(frame.Handle, 0x0202, IntPtr.Zero, lp);
            PumpFor(40);
        }

        // The window on a reaction that is there ("points", "more", "": its photo).
        private static RecordingViewer OpenOn36(RoundRecording rec, string path, string reactionId, string target)
        {
            var settings = new Settings();
            var v = Quiet<RecordingViewer>(delegate { return new RecordingViewer(Theme.Resolve(settings), settings, rec, path, reactionId, 0); });
            v.SetTarget(target, null);
            v.Show();
            PumpFor(150);
            return v;
        }

        private static void Closed36(RecordingViewer v, string after)
        {
            Assert(v.IsDisposed || !v.Visible, after + ", a janela das fotos continuou aberta");
        }

        // The sign cut on its photo, up to the button that goes on.
        private static void MarkSign36(RecordingViewer v, RoundRecording rec)
        {
            v.GoTo(rec.ShotAt(5000));
            v.MarksForTests.Set(Sign36, null);
            v.Recount();
            WaitCount(v, "recorte");
            Assert(v.CanNext, "o recorte não deixou seguir: " + v.VerdictText);
        }

        private static void TestGuidedNew36()
        {
            ResetFormState();
            RoundRecording rec;
            Reaction old;
            string path = ViewerFlow352(out rec, out old);
            using (var v = OpenViewer356(rec, path, RecordingViewer.NewTarget))
            {
                Equal("Cut", v.ModeName, "Nova reação não abriu já na foto");
                Equal("Escolha a foto|Marque o que importa|Dê um nome", string.Join("|", new List<string>(v.StepNames).ToArray()), "os três passos");
                StringContains(v.AskText, "Qual tela ele deve reconhecer?", "a pergunta da tela");
                StringContains(v.AskText, "Para a etapa 1", "não disse de que etapa ela é");
                Assert(v.NameAsked && !v.ActAsked, "a foto não pediu o nome, ou já perguntou o que ele faz");
                Equal("Usar esta tela", v.NextCaption, "o botão que segue");
                Assert(!v.CanNext, "seguiu sem nada marcado na foto");
                ViewerField<TextField>(v, "_name").Text = "Sinal";
                MarkSign36(v, rec);
                v.Next();
                PumpFor(30);
                Equal("Clicks", v.ModeName, "Usar esta tela não passou para o que ele faz");
                StringContains(v.AskText, "O que ele faz quando Sinal aparecer?", "a segunda pergunta, com o nome dado");
                Assert(v.ActAsked && !v.NameAsked, "a segunda tela não perguntou o que ele faz, ou pediu o nome de novo");
                Equal("clicks", v.ActNow, "ela não começou em Clicar");
                Assert(!v.CanSave, "salvou uma reação que clica sem nenhum ponto");
                ClickPhoto36(v, new Point(200, 80));
                Equal(1, v.MarksForTests.Clicks.Count, "o clique na foto não marcou o ponto");
                Assert(v.CanSave, "com o ponto marcado, Salvar continuou desligado");
                Equal<string>(null, v.Save(), "salvar a reação falhou");
                PumpFor(40);
                Closed36(v, "salva a reação que a página pediu");
                var f = Flow.Load(path);
                Equal(2, f.Reactions.Count, "reações depois de salvar");
                var made = f.FindReaction(v.SavedReactionId);
                Assert(made != null, "a janela não disse qual reação salvou");
                Equal("Sinal|clicks|continue|1", made.Name + "|" + made.Act + "|" + made.Then + "|" + made.Clicks.Count, "a reação salva");
                Equal(rec.Id, made.SourceRecording, "de que rodada a foto veio");
                Equal(Sign36, new Rectangle(made.Images[0].X, made.Images[0].Y, made.Images[0].W, made.Images[0].H), "o pedaço marcado");
                Assert(f.FindReaction(old.Id) != null, "a reação que já existia sumiu");
            }
        }

        private static void TestGuidedStage36()
        {
            ResetFormState();
            RoundRecording rec;
            Reaction old;
            string path = ViewerFlow352(out rec, out old);
            using (var v = OpenViewer356(rec, path, RecordingViewer.StageTarget))
            {
                Equal("Cut", v.ModeName, "Próxima etapa não abriu já na foto");
                StringContains(v.AskText, "o fluxo passa para outro macro", "não disse para que a tela serve");
                Equal("Usar e escolher o macro", v.NextCaption, "o botão não disse que o macro vem depois");
                MarkSign36(v, rec);
                v.Next();
                PumpFor(40);
                Closed36(v, "escolhida a tela da próxima etapa");
                Equal(false, v.ActAsked, "perguntou o que ele faz: na próxima etapa a tela só é olhada");
                var made = Flow.Load(path).FindReaction(v.SavedReactionId);
                Assert(made != null, "a tela da próxima etapa não foi salva");
                Equal("none|continue|0", made.Act + "|" + made.Then + "|" + made.Clicks.Count, "a tela da próxima etapa não ficou só olhada, à espera do macro");
            }
        }

        private static void TestGuidedRecovery36()
        {
            ResetFormState();
            RoundRecording rec;
            Reaction old, trigger, back;
            ViewerFlow352(out rec, out old);
            var flow = RecoveryFlow36(out trigger, out back);
            flow.Main = "Principal PC.json";
            flow.Recording = rec.Id;
            string path = FlowLibrary.Save(flow, "Recupera");
            string node = trigger.Next.Id;
            Assert(!string.IsNullOrEmpty(node), "a espera da recuperação não tem id (a prova não valeria)");

            // Two of them: the second must not turn the first into a wait with
            // no way out.
            string way = null;
            foreach (string named in new[] { "Aviso", "Convite" })
            using (var v = OpenViewer356(rec, path, RecordingViewer.NewTarget + RecordingViewer.WayTarget + node))
            {
                ViewerField<TextField>(v, "_name").Text = named;
                StringContains(v.AskText, "Qual tela ele precisa fechar?", "a pergunta de uma tela do caminho");
                StringContains(v.AskText, "Um clique por tela", "não avisou que é um clique por tela");
                MarkSign36(v, rec);
                v.Next();
                PumpFor(30);
                Equal("Clicks", v.ModeName, "a tela do caminho não pediu onde clicar");
                StringContains(v.AskText, "Onde ele clica para fechar", "a pergunta do clique");
                Assert(!v.ActAsked, "na recuperação nenhum macro roda, e a janela ofereceu escolher");
                ClickPhoto36(v, new Point(200, 80));
                ClickPhoto36(v, new Point(300, 200));
                Equal(1, v.MarksForTests.Clicks.Count, "uma tela da recuperação aceitou mais de um clique");
                Equal<string>(null, v.Save(), "salvar a tela do caminho falhou");
                PumpFor(40);
                Closed36(v, "salva a tela do caminho");
                var f = Flow.Load(path);
                var made = f.FindReaction(v.SavedReactionId);
                Equal("clicks|continue|1", made.Act + "|" + made.Then + "|" + made.Clicks.Count, "a tela do caminho");
                Equal(node, f.NodeOf(made.Id), "a tela do caminho não ficou na recuperação");
                var before = way == null ? null : f.FindReaction(way);
                Assert(made.Next == null && (before == null || (before.Then == "continue" && before.Next == null)),
                    "uma tela do caminho ganhou uma espera própria, sem saída");
                way = made.Id;
            }
            Equal(2, Flow.Load(path).ReactionsOf(node).FindAll(r => r.Act == "clicks").Count, "as duas telas do caminho");

            using (var v = OpenViewer356(rec, path, RecordingViewer.NewTarget + RecordingViewer.StartTarget + node))
            {
                StringContains(v.AskText, "Qual é a tela do começo?", "a pergunta da tela do começo");
                StringContains(v.AskText, "sem clicar", "não disse que ela não é clicada");
                MarkSign36(v, rec);
                v.Next();
                PumpFor(40);
                Closed36(v, "escolhida a tela do começo");
                var f = Flow.Load(path);
                var made = f.FindReaction(v.SavedReactionId);
                Equal("none|back||0", made.Act + "|" + made.Then + "|" + (made.BackTo ?? "") + "|" + made.Clicks.Count, "a tela do começo não volta à etapa 1 sem clicar");
                Equal(node, f.NodeOf(made.Id), "a tela do começo não ficou na recuperação");
            }
        }

        private static void TestGuidedMore36()
        {
            ResetFormState();
            RoundRecording rec;
            Reaction old;
            string path = ViewerFlow352(out rec, out old);
            string first = Flow.Load(path).FindReaction(old.Id).Images[0].Png;
            for (int n = 2; n <= Flow.MaxImagesPerReaction; n++)
                using (var v = OpenOn36(rec, path, old.Id, RecordingViewer.MoreTarget))
                {
                    Equal("Cut", v.ModeName, "Mais uma foto não abriu na foto");
                    StringContains(v.AskText, "Mais uma foto para Antiga", "a pergunta de mais uma foto");
                    StringContains(v.AskText, "Vale qualquer uma delas", "não disse para que serve mais uma");
                    Equal("Usar esta foto", v.NextCaption, "o botão que junta a foto");
                    Assert(!v.NameAsked, "mais uma foto pediu o nome de uma reação que já tem um");
                    MarkSign36(v, rec);
                    v.Next();
                    PumpFor(40);
                    Closed36(v, "juntada a foto");
                    Assert(v.PhotoAdded, "a janela não disse que juntou uma foto");
                    var r = Flow.Load(path).FindReaction(old.Id);
                    Equal(n, r.Images.Count, "fotos da reação");
                    Equal(first, r.Images[0].Png, "a primeira foto mudou");
                    Equal("Antiga|none|continue", r.Name + "|" + r.Act + "|" + r.Then, "mais uma foto mudou o resto da reação");
                }
            using (var v = OpenOn36(rec, path, old.Id, RecordingViewer.MoreTarget))
            {
                MarkSign36(v, rec);
                v.Next();
                PumpFor(40);
                Equal("Cut", v.ModeName, "com as fotos no limite, a janela não ficou na mesma tela");
                StringContains(v.NoteText, "o máximo", "não disse por que a foto não entrou");
                Assert(!v.PhotoAdded, "disse que juntou uma foto além do limite");
                Equal(Flow.MaxImagesPerReaction, Flow.Load(path).FindReaction(old.Id).Images.Count, "a reação passou do limite de fotos");
                v.Close();
            }
        }

        private static void TestGuidedPoints36()
        {
            ResetFormState();
            RoundRecording rec;
            Reaction old;
            string path = ViewerFlow352(out rec, out old);
            string id;
            using (var v = OpenViewer356(rec, path, RecordingViewer.NewTarget))
            {
                ViewerField<TextField>(v, "_name").Text = "Sinal";
                MarkSign36(v, rec);
                v.Next();
                PumpFor(30);
                ClickPhoto36(v, new Point(200, 80));
                Equal<string>(null, v.Save(), "preparar a reação que clica falhou");
                PumpFor(40);
                id = v.SavedReactionId;
            }
            var before = Flow.Load(path).FindReaction(id);

            using (var v = OpenOn36(rec, path, id, RecordingViewer.PointsTarget))
            {
                Equal("Clicks", v.ModeName, "com a foto desta rodada, Onde ele clica não abriu direto nos cliques");
                StringContains(v.AskText, "Onde ele clica quando Sinal aparecer?", "a pergunta dos pontos");
                Assert(!v.ActAsked, "Onde ele clica perguntou também o que ele faz");
                Equal(1, v.MarksForTests.Clicks.Count, "o ponto que ela já tinha não apareceu");
                ClickPhoto36(v, new Point(300, 200));
                Equal(2, v.MarksForTests.Clicks.Count, "o segundo ponto não entrou");
                Equal<string>(null, v.Save(), "salvar os pontos falhou");
                PumpFor(40);
                Closed36(v, "salvos os pontos");
                var r = Flow.Load(path).FindReaction(id);
                Equal(2, r.Clicks.Count, "os pontos salvos");
                Equal(before.Images[0].Png, r.Images[0].Png, "mudar os pontos trocou a foto");
                Equal(before.SourceMs, r.SourceMs, "mudar os pontos mudou de onde a foto veio");
                Equal(before.Then, r.Then, "mudar os pontos mudou o destino");
            }

            // Its photo is not from this round: the screen first, then the point.
            Clicking352(path, old.Id);
            using (var v = OpenOn36(rec, path, old.Id, RecordingViewer.PointsTarget))
            {
                Equal("Cut", v.ModeName, "com a foto de outra rodada, os cliques abriram numa foto que não é a dela");
                StringContains(v.AskText, "Mostre a tela de novo", "não disse por que pede a foto antes");
                v.Close();
            }
        }

        private static void TestGuidedLive36()
        {
            ResetFormState();
            RoundRecording rec;
            Reaction old;
            string path = ViewerFlow352(out rec, out old);
            string before = File.ReadAllText(path);
            using (var v = OpenViewer356(rec, path, RecordingViewer.NewTarget))
            {
                Assert(v.LiveShown, "Tirar uma foto agora não apareceu numa reação pedida pela página");
                v.AskLive();
                PumpFor(40);
                Closed36(v, "pedida a foto do jogo agora");
                Assert(v.LiveRequested, "o pedido da foto agora não chegou à página");
                Assert(v.SavedReactionId == null, "pedir a foto agora salvou uma reação");
            }
            Equal(before, File.ReadAllText(path), "pedir a foto agora mexeu no arquivo do fluxo");
            // Opened to look at the round, it makes them from its own photos.
            using (var v = OpenViewer356(rec, path, ""))
            {
                Equal("Browse", v.ModeName, "Fotos da rodada não abriu nas fotos");
                v.StartCut();
                PumpFor(30);
                Assert(!v.LiveShown, "nas Fotos da rodada, a foto agora apareceu sem a página ter pedido");
                v.Back();
                PumpFor(30);
                Equal("Browse", v.ModeName, "Cancelar, nas Fotos da rodada, não voltou às fotos");
                v.Close();
            }
            // Asked for by the page, Cancelar goes back to it.
            using (var v = OpenViewer356(rec, path, RecordingViewer.NewTarget))
            {
                v.Back();
                PumpFor(30);
                Closed36(v, "cancelada a reação que a página pediu");
                Assert(!v.LiveRequested && v.SavedReactionId == null, "Cancelar pediu ou salvou alguma coisa");
            }
            Equal(before, File.ReadAllText(path), "cancelar mexeu no arquivo do fluxo");
        }

        private static void TestGuidedStopped36()
        {
            ResetFormState();
            RoundRecording rec;
            Reaction old;
            string path = ViewerFlow352(out rec, out old);
            var settings = new Settings();
            using (var v = Quiet<RecordingViewer>(delegate { return new RecordingViewer(Theme.Resolve(settings), settings, rec, path, null, 0); }))
            {
                v.End = new MainForm.TakeEnd
                {
                    Reason = "Parado: alvo mudou", Detail = "Passo 1: outra janela estava na frente do ponto.",
                    Problem = true, Pending = true, BeforeText = "4:00, de 25/09 06:10"
                };
                int kept = 0;
                v.KeepPending = delegate { kept++; return null; };
                v.SetTarget(RecordingViewer.NewTarget, null);
                v.Show();
                PumpFor(100);
                Equal("Browse", v.ModeName, "com as fotos interrompidas, a janela pulou o motivo e abriu na escolha da tela");
                Assert(v.BannerText.Length > 0 && v.KeepShown, "o motivo e a escolha de ficar com estas não apareceram");
                v.StartCut();
                PumpFor(30);
                Assert(!v.LiveShown, "com as fotos por decidir, a foto agora apareceu (as de antes se perderiam sem pergunta)");
                Equal(0, kept, "abrir o recorte já ficou com as fotos novas");
                v.Back();
                PumpFor(30);
                Equal("Browse", v.ModeName, "Cancelar não voltou ao motivo");
                v.StartCut();
                MarkSign36(v, rec);
                v.Next();
                PumpFor(30);
                v.ActControl.SelectedIndex = 2;   // Só olhar
                PumpFor(20);
                Equal<string>(null, v.Save(), "salvar com as fotos por decidir falhou");
                PumpFor(40);
                Equal(1, kept, "criar uma reação nas fotos novas não ficou com elas");
                Assert(Flow.Load(path).FindReaction(v.SavedReactionId) != null, "a reação não foi salva");
            }
        }
    }
}
