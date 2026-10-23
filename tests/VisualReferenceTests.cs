using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RunVisualReferenceTests()
        {
            Run("referência visual: JPEG portátil, bitmap independente e clone profundo", TestVisualReferenceImageAndClone);
            Run("referência visual: versão, nomes, processo e pontos inválidos são recusados sem reparo", TestVisualReferenceMetadataBoundary);
            Run("referência visual: tamanho e cabeçalho JPEG validados antes da imagem; cache não oculta edições", TestVisualReferenceImageBoundary);
            Run("referência visual: macro comum preserva passos, formato e aviso assistivo separado", TestVisualReferenceMacroRoundTrip);
            Run("referência visual: início, nó e ação da reação preservam referências independentes", TestVisualReferenceFlowRoundTrip);
            Run("referência visual: pacote exportado/importado preserva fotos sem caminhos privados", TestVisualReferenceBundleRoundTrip);
            Run("referência visual: foto inválida sobrevive ao pacote sem invalidar ações comuns", TestVisualReferenceInvalidBundle);
            Run("referência visual: histórico desfaz e refaz fotos e pontos sem referências compartilhadas", TestVisualReferenceHistory);
            Run("referência visual: limites existentes de macro e fluxo incluem metadados e preservam arquivo anterior", TestVisualReferenceFileLimits);
        }

        private static VisualReference ReferenceFixtureForTests()
        {
            using (var bitmap = new Bitmap(64, 40))
            {
                using (var g = Graphics.FromImage(bitmap))
                {
                    g.Clear(Color.DarkSlateBlue);
                    g.DrawLine(Pens.Gold, 2, 4, 55, 31);
                }
                var r = VisualReference.FromBitmap(bitmap, "game.exe", "Spawn");
                r.Points.Add(new VisualReferencePoint { Id = "unit-1", Name = "Unidade 1", X = 12, Y = 17 });
                return r;
            }
        }

        private static Macro ReferenceMacroFixture()
        {
            var m = new Macro { Name = "Reference Test", Target = "desktop", Kind = "steps", AppName = "game", AppProcess = "game.exe",
                CoordinateMode = "client", WindowWidth = 64, WindowHeight = 40 };
            m.Steps.Add(new Step { Kind = 0, X = 12, Y = 17, X2 = 12, Y2 = 17, DelayAfterMs = 250 });
            return m.Sanitized();
        }

        private static JavaScriptSerializer ReferenceMacroSerializer()
        { return new JavaScriptSerializer { MaxJsonLength = Macro.MaxMacroFileBytes, RecursionLimit = 100 }; }

        private static Flow ReferenceFlowFixture(string macroName)
        {
            var f = new Flow { Name = "Reference Flow Test", Main = macroName, MainReference = ReferenceFixtureForTests() };
            f.Reactions.Add(new Reaction { Id = "reaction", Name = "Chegada", Act = "macro", Macro = macroName,
                VisualReference = ReferenceFixtureForTests(), Then = "switch",
                Next = new FlowNode { Id = "next", Kind = "macro", Macro = macroName, VisualReference = ReferenceFixtureForTests() } });
            f.MainReference.Label = "Início";
            f.Reactions[0].VisualReference.Label = "Ação";
            f.Reactions[0].Next.VisualReference.Label = "Próxima etapa";
            return f;
        }

        private static void AssertReferenceUnavailable(VisualReference r, string message)
        {
            Assert(r.InvalidReason() != null, message);
            bool refused = false;
            try { using (var image = r.Decode()) { } }
            catch (InvalidDataException) { refused = true; }
            Assert(refused, "Decode mostrou referência inválida: " + message);
        }

        private static void TestVisualReferenceImageAndClone()
        {
            var r = ReferenceFixtureForTests();
            Equal(null, r.InvalidReason(), "foto válida recusada");
            using (var first = r.Decode())
            {
                Equal(64, first.Width, "largura perdida"); Equal(40, first.Height, "altura perdida");
                Color before = first.GetPixel(10, 10);
                first.SetPixel(10, 10, Color.Fuchsia);
                using (var second = r.Decode()) Equal(before.ToArgb(), second.GetPixel(10, 10).ToArgb(), "bitmap de apresentação mudou bytes salvos");
            }
            var clone = r.Clone();
            Equal(r.ImageJpeg, clone.ImageJpeg, "clone alterou imagem");
            clone.Points[0].X = 20; clone.Points[0].Name = "Outra unidade"; clone.Points.Add(new VisualReferencePoint { Name = "Segundo", X = 2, Y = 3 });
            Equal(12, r.Points[0].X, "clone compartilha ponto"); Equal("Unidade 1", r.Points[0].Name, "clone compartilha nome");
            Equal(1, r.Points.Count, "clone compartilha lista");
            Equal(null, clone.InvalidReason(), "clone válido recusado");
        }

        private static void TestVisualReferenceMetadataBoundary()
        {
            var good = ReferenceFixtureForTests();
            Action<Action<VisualReference>, string> refuse = delegate(Action<VisualReference> change, string message)
            { var r = good.Clone(); change(r); AssertReferenceUnavailable(r, message); };
            refuse(r => r.Version = 999, "versão desconhecida");
            refuse(r => r.Label = new string('x', 81), "nome de referência excedido");
            refuse(r => r.Label = "texto\u202eexe", "direção invisível no nome");
            refuse(r => r.AppProcess = "", "processo ausente");
            refuse(r => r.AppProcess = @"C:\Private\game.exe", "caminho absoluto em identidade");
            refuse(r => r.AppProcess = @"\\server\share\game.exe", "identidade UNC");
            refuse(r => r.AppProcess = "game.exe:stream", "identidade ADS");
            refuse(r => r.AppProcess = "game", "identidade sem extensão");
            refuse(r => r.Points = null, "lista de pontos ausente");
            refuse(r => r.Points.Add(null), "ponto nulo");
            refuse(r => r.Points[0].Id = "", "id ausente");
            refuse(r => r.Points[0].Id = "../../unit", "id não portátil");
            refuse(r => r.Points.Add(r.Points[0].Clone()), "id repetido");
            refuse(r => r.Points[0].Name = " ", "nome de ponto vazio");
            refuse(r => r.Points[0].Name = new string('x', 81), "nome de ponto excedido");
            refuse(r => r.Points[0].Name = "a\nb", "nome multilinha");
            refuse(r => r.Points[0].Name = "\ud800", "surrogate sem par");
            refuse(r => r.Points[0].X = -1, "x negativo");
            refuse(r => r.Points[0].X = r.Width, "x na borda externa");
            refuse(r => r.Points[0].Y = r.Height, "y na borda externa");
            refuse(r => { while (r.Points.Count <= VisualReference.MaxPoints) r.Points.Add(new VisualReferencePoint { X = 1, Y = 1 }); }, "pontos além do limite");
            var boundary = good.Clone(); boundary.Label = new string('x', 80); boundary.Points[0].Name = new string('u', 80);
            boundary.Points[0].X = boundary.Width - 1; boundary.Points[0].Y = boundary.Height - 1;
            while (boundary.Points.Count < VisualReference.MaxPoints) boundary.Points.Add(new VisualReferencePoint { X = 0, Y = 0 });
            Equal(null, boundary.InvalidReason(), "fronteira válida recusada");
            Equal("Unidade 1", good.Points[0].Name, "validação alterou origem");
        }

        private static void TestVisualReferenceImageBoundary()
        {
            var good = ReferenceFixtureForTests();
            var r = good.Clone(); r.Width = 0; AssertReferenceUnavailable(r, "largura zero");
            r = good.Clone(); r.Height = -1; AssertReferenceUnavailable(r, "altura negativa");
            r = good.Clone(); r.Width = 4097; AssertReferenceUnavailable(r, "lado acima do limite");
            r = good.Clone(); r.Width = r.Height = 4096; AssertReferenceUnavailable(r, "área acima do limite");
            r = good.Clone(); r.Width = int.MaxValue; r.Height = int.MaxValue; AssertReferenceUnavailable(r, "overflow de dimensões");
            r = good.Clone(); r.ImageJpeg = "%%%"; AssertReferenceUnavailable(r, "base64 inválido");
            r = good.Clone(); r.ImageJpeg = new string('A', VisualReference.MaxImageBase64 + 1); AssertReferenceUnavailable(r, "base64 além do limite antes de decode");
            r = good.Clone(); var bytes = Convert.FromBase64String(r.ImageJpeg); bytes[bytes.Length - 1] = 0;
            r.ImageJpeg = Convert.ToBase64String(bytes); AssertReferenceUnavailable(r, "JPEG sem término");
            r = good.Clone(); r.Width++; AssertReferenceUnavailable(r, "metadados divergem do JPEG");
            bytes = Convert.FromBase64String(good.ImageJpeg);
            int frame = -1;
            for (int i = 2; i + 9 < bytes.Length; i++) if (bytes[i] == 0xff && bytes[i + 1] == 0xc0) { frame = i; break; }
            Assert(frame >= 0, "fixture JPEG sem SOF0");
            bytes[frame + 7] = 0xff; bytes[frame + 8] = 0xff;
            r = good.Clone(); r.ImageJpeg = Convert.ToBase64String(bytes); AssertReferenceUnavailable(r, "JPEG declara 65535 px escondidos por metadados pequenos");
            bytes = Convert.FromBase64String(good.ImageJpeg);
            int frameLength = 2 + (bytes[frame + 2] << 8) + bytes[frame + 3];
            var repeatedHeader = new byte[bytes.Length + frameLength];
            Array.Copy(bytes, 0, repeatedHeader, 0, frame + frameLength);
            Array.Copy(bytes, frame, repeatedHeader, frame + frameLength, bytes.Length - frame);
            repeatedHeader[frame + frameLength + 7] = 0xff; repeatedHeader[frame + frameLength + 8] = 0xff;
            int ignoredWidth, ignoredHeight;
            Assert(!CameraProfile.TryJpegDimensions(repeatedHeader, out ignoredWidth, out ignoredHeight), "fronteira JPEG aceitou segundo frame antes do decoder");
            r = good.Clone(); r.ImageJpeg = Convert.ToBase64String(repeatedHeader); AssertReferenceUnavailable(r, "segundo SOF escondia dimensões excessivas");
            r = good.Clone(); Equal(null, r.InvalidReason(), "cache não aqueceu");
            r.ImageJpeg = "not-jpeg"; AssertReferenceUnavailable(r, "cache aceitou bytes substituídos");
            r.ImageJpeg = good.ImageJpeg; Equal(null, r.InvalidReason(), "cache reteve erro antigo");
            r.Points[0].X = -5; AssertReferenceUnavailable(r, "cache ignorou edição de ponto");
            r.Points[0].X = 12; Equal(null, r.InvalidReason(), "cache contaminou metadados reparados");
        }

        private static void TestVisualReferenceMacroRoundTrip()
        {
            var m = ReferenceMacroFixture();
            string steps = ReferenceMacroSerializer().Serialize(m.Steps);
            m.VisualReference = ReferenceFixtureForTests();
            string json = m.ToJson();
            var root = (Dictionary<string, object>)ReferenceMacroSerializer().DeserializeObject(json);
            Assert(!root.ContainsKey("Payload") && !root.ContainsKey("MacroTouchCamera"), "foto assistiva mudou envelope de execução");
            Assert(root.ContainsKey("Steps"), "leitor comum perdeu passos");
            var loaded = Macro.ParseImported(json);
            Assert(loaded != null && loaded.Camera == null && !loaded.NeedsNewFormat && !loaded.HadUnsafeInput, "foto mudou tipo ou segurança dos inputs");
            Equal(steps, ReferenceMacroSerializer().Serialize(loaded.Steps), "foto mudou inputs");
            Equal(m.VisualReference.ImageJpeg, loaded.VisualReference.ImageJpeg, "importação perdeu foto");
            var clone = loaded.Clone(); clone.VisualReference.Points[0].X = 33;
            Equal(12, loaded.VisualReference.Points[0].X, "Macro.Clone compartilha referência");
            loaded.VisualReference.ImageJpeg = "broken";
            loaded = Macro.ParseImported(loaded.ToJson());
            Assert(loaded != null && loaded.VisualReference != null && loaded.VisualReference.ImageJpeg == "broken", "referência inválida descartada silenciosamente");
            Assert(!string.IsNullOrEmpty(loaded.VisualReferenceWarning) && string.IsNullOrEmpty(loaded.ValidationWarning) && !loaded.HadUnsafeInput,
                "aviso assistivo confundido com ação insegura");
            Equal(steps, ReferenceMacroSerializer().Serialize(loaded.Steps), "foto inválida mudou inputs");
            loaded.VisualReference = null; loaded.Sanitized(); Equal(null, loaded.VisualReferenceWarning, "aviso ficou após remoção explícita");
        }

        private static void TestVisualReferenceFlowRoundTrip()
        {
            var f = ReferenceFlowFixture("Reference.json");
            string signature = f.Reactions[0].Signature();
            var loaded = Flow.FromJson(f.ToJson());
            Assert(loaded != null, "fluxo com referência recusado");
            Equal("Início", loaded.MainReference.Label, "foto do início perdida");
            Equal("Ação", loaded.Reactions[0].VisualReference.Label, "foto da ação perdida");
            Equal("Próxima etapa", loaded.Reactions[0].Next.VisualReference.Label, "foto do nó perdida");
            Equal(signature, loaded.Reactions[0].Signature(), "foto alterou prova das ações da reação");
            var clone = loaded.Clone();
            clone.MainReference.Points[0].X = 30; clone.Reactions[0].VisualReference.Points[0].X = 31;
            clone.Reactions[0].Next.VisualReference.Points[0].X = 32;
            Equal(12, loaded.MainReference.Points[0].X, "clone compartilha foto do início");
            Equal(12, loaded.Reactions[0].VisualReference.Points[0].X, "clone compartilha foto da reação");
            Equal(12, loaded.Reactions[0].Next.VisualReference.Points[0].X, "clone compartilha foto do nó");
            foreach (int which in new[] { 0, 1, 2 })
            {
                var invalid = loaded.Clone();
                var bad = which == 0 ? invalid.MainReference : which == 1 ? invalid.Reactions[0].VisualReference : invalid.Reactions[0].Next.VisualReference;
                bad.Version = 999;
                var round = Flow.FromJson(invalid.ToJson());
                Assert(round != null && round.Damage() == null && string.IsNullOrEmpty(round.ValidationWarning), "foto bloqueou fluxo comum");
                Assert(!string.IsNullOrEmpty(round.VisualReferenceWarning), "referência inválida não foi diagnosticada");
                var retained = which == 0 ? round.MainReference : which == 1 ? round.Reactions[0].VisualReference : round.Reactions[0].Next.VisualReference;
                Equal(999, retained.Version, "versão desconhecida foi removida/corrigida sem permissão");
                Equal(signature, round.Reactions[0].Signature(), "foto inválida mudou ação");
            }
        }

        private static void TestVisualReferenceBundleRoundTrip() { VisualReferenceBundleCheck(false); }
        private static void TestVisualReferenceInvalidBundle() { VisualReferenceBundleCheck(true); }

        private static void VisualReferenceBundleCheck(bool invalid)
        {
            ResetFormState(); FreshFlows();
            string main = null;
            try
            {
                var m = ReferenceMacroFixture(); m.VisualReference = ReferenceFixtureForTests();
                m.AppExe = @"C:\ReferencePrivate\game.exe";
                if (invalid) m.VisualReference.ImageJpeg = "invalid-but-preserved";
                main = SaveMacro(m, "visual-reference-contract");
                var f = ReferenceFlowFixture(Path.GetFileName(main));
                if (invalid) f.Reactions[0].Next.VisualReference.Version = 999;
                List<string> missing;
                string bundle = FlowLibrary.ExportBundle(f, out missing);
                Equal(0, missing.Count, "exportação perdeu macro");
                Assert(!bundle.Contains("ReferencePrivate") && !bundle.Contains("\"WindowHandle\"") && !bundle.Contains("\"Pid\""), "dados locais foram exportados");
                // Import into an absent destination. Reusing an identical
                // local macro correctly retains that receiver's own AppExe.
                File.Delete(main);
                var imported = FlowLibrary.ImportBundle(bundle);
                var flow = Flow.Load(imported.FlowPath);
                Assert(flow != null && !imported.MainMissing && imported.Missing.Count == 0, "importação perdeu execução por causa de foto");
                Equal(f.MainReference.ImageJpeg, flow.MainReference.ImageJpeg, "bundle perdeu foto do início");
                Equal(f.Reactions[0].VisualReference.ImageJpeg, flow.Reactions[0].VisualReference.ImageJpeg, "bundle perdeu foto da ação");
                Equal(f.Reactions[0].Next.VisualReference.Version, flow.Reactions[0].Next.VisualReference.Version, "bundle alterou versão da foto");
                var macro = Macro.Load(FlowLibrary.MacroPath(flow.Main));
                Equal(m.VisualReference.ImageJpeg, macro.VisualReference.ImageJpeg, "bundle perdeu foto do macro");
                Equal(12, macro.Steps[0].X, "bundle alterou passo");
                Assert(macro.Camera == null && string.IsNullOrEmpty(macro.AppExe), "bundle ativou câmera ou vazou caminho");
                if (invalid) Assert(!string.IsNullOrEmpty(macro.VisualReferenceWarning) && !string.IsNullOrEmpty(flow.VisualReferenceWarning), "bundle perdeu avisos assistivos");
            }
            finally { FreshFlows(); DeleteMacros("visual-reference-contract"); ResetFormState(); }
        }

        private static void TestVisualReferenceHistory()
        {
            var before = ReferenceFlowFixture("Reference.json");
            var after = before.Clone(); after.MainReference.Points[0].X = 42; after.Reactions[0].VisualReference = null;
            var history = new FlowEditHistory(); Assert(history.Record(before, after), "referência não entrou no histórico");
            Flow restored; string why;
            Assert(history.TryUndo(after, delegate { return true; }, out restored, out why), why);
            Equal(12, restored.MainReference.Points[0].X, "undo perdeu ponto");
            Assert(restored.Reactions[0].VisualReference != null, "undo perdeu foto removida");
            restored.MainReference.Points[0].Name = "changed snapshot";
            Assert(history.TryRedo(before, delegate { return true; }, out restored, out why), why);
            Equal(42, restored.MainReference.Points[0].X, "redo perdeu ponto editado");
            Equal("Unidade 1", restored.MainReference.Points[0].Name, "snapshot compartilhou ponto retornado");
            Assert(restored.Reactions[0].VisualReference == null, "redo não restaurou remoção explícita");
        }

        private static void TestVisualReferenceFileLimits()
        {
            string folder = Path.Combine(Path.GetTempPath(), "mt-reference-limits-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "document.json");
            try
            {
                File.WriteAllText(path, "previous document", Encoding.UTF8);
                var m = ReferenceMacroFixture(); m.VisualReference = ReferenceFixtureForTests();
                m.VisualReference.ImageJpeg = new string('A', Macro.MaxMacroFileBytes);
                AssertReferenceSaveRefused(delegate { m.Save(path); }, path);
                m = null;
                var f = ReferenceFlowFixture("Reference.json");
                f.MainReference.ImageJpeg = new string('A', Flow.MaxFlowFileBytes);
                AssertReferenceSaveRefused(delegate { f.Save(path); }, path);
                Equal(1, Directory.GetFiles(folder).Length, "save recusado deixou arquivo temporário");
            }
            finally { File.Delete(path); Directory.Delete(folder); }
        }

        private static void AssertReferenceSaveRefused(Action save, string path)
        {
            bool refused = false;
            try { save(); }
            catch (InvalidDataException) { refused = true; }
            catch (InvalidOperationException) { refused = true; } // JavaScriptSerializer's own size boundary
            Assert(refused, "arquivo com metadados acima do limite foi aceito");
            Equal("previous document", File.ReadAllText(path, Encoding.UTF8), "recusa destruiu arquivo anterior");
        }
    }
}
