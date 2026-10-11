using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RunFlowMigrationFixTests()
        {
            Run("3.3.5: trazer de outra versão traz o fluxo com a parte que não veio vazia, nunca o homônimo daqui", TestMigrationDependencyIdentity);
            Run("3.3.5: vagas trazidas seguem os fluxos e macros comprovados, nunca homônimos", TestMigrationSlotIdentity);
            Run("3.3.4: autoclique trazido mantém as vagas sem virar dependência de fluxo", TestMigrationAutoClickIdentity);
        }

        private static string MigrationFixBox()
        {
            string box = Path.Combine(Settings.Dir, "migration-fix-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(box);
            return box;
        }

        private static void ClearMigrationFixBox(string box)
        {
            string root = Path.GetFullPath(Settings.Dir).TrimEnd('\\') + "\\";
            string full = Path.GetFullPath(box);
            Assert(full.StartsWith(root, StringComparison.OrdinalIgnoreCase) &&
                   Path.GetFileName(full).StartsWith("migration-fix-", StringComparison.Ordinal), "sandbox de migração fora dos testes");
            if (Directory.Exists(full)) Directory.Delete(full, true);
        }

        private static Macro MigrationFixMacro(int x)
        {
            var m = new Macro { Name = "Dependencia", Target = "desktop" };
            m.Steps.Add(new Step { X = x, Y = 12, DelayAfterMs = 20 });
            return m;
        }

        private static void TestMigrationDependencyIdentity()
        {
            foreach (bool response in new[] { false, true })
                foreach (string variant in new[] { "missing", "empty", "invalid", "invalid-action", "locked", "autoclick" })
                {
                    string box = MigrationFixBox();
                    FileStream held = null;
                    try
                    {
                        string src = Path.Combine(box, "old"), dst = Path.Combine(box, "new");
                        Directory.CreateDirectory(Path.Combine(src, "Macros"));
                        Directory.CreateDirectory(Path.Combine(src, "Fluxos"));
                        Directory.CreateDirectory(Path.Combine(dst, "Macros"));
                        string dependency = Path.Combine(src, "Macros", "Dependencia.json");
                        if (variant == "empty") new Macro().Save(dependency);
                        else if (variant == "autoclick") Macro.NewAutoClick().Save(dependency);
                        else if (variant == "invalid") File.WriteAllText(dependency, "not-json");
                        else if (variant == "invalid-action")
                        {
                            var invalid = MigrationFixMacro(123);
                            invalid.Steps[0].Kind = 999;
                            File.WriteAllText(dependency, new JavaScriptSerializer().Serialize(invalid));
                        }
                        else if (variant == "locked")
                        {
                            MigrationFixMacro(123).Save(dependency);
                            held = new FileStream(dependency, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                        }
                        string sentinel = Path.Combine(dst, "Macros", "Dependencia.json");
                        MigrationFixMacro(777).Save(sentinel);
                        string before = File.ReadAllText(sentinel);
                        var flow = new Flow { Name = "Incoming", Main = "Dependencia.json" };
                        if (response)
                        {
                            MigrationFixMacro(20).Save(Path.Combine(src, "Macros", "Principal.json"));
                            flow.Main = "Principal.json";
                            flow.Reactions.Add(new Reaction { Name = "Resposta", Act = "macro", Macro = "Dependencia.json" });
                        }
                        flow.Save(Path.Combine(src, "Fluxos", "Incoming.json"));
                        var result = Importer.Copy(new Importer.Source { Root = src }, dst, false, false);
                        string where = "dependência " + variant + (response ? " da resposta" : " do principal");
                        Equal(1, result.Flows, where + ": o fluxo não veio");
                        var got = Flow.Load(Path.Combine(dst, "Fluxos", "Incoming.json"));
                        Assert(got != null, where + ": o fluxo trazido não abre");
                        if (response)
                        {
                            Equal("", got.Reactions[0].Macro, where + ": a resposta apontou para o homônimo daqui");
                            Equal(20, Macro.Load(Path.Combine(dst, "Macros", got.Main)).Steps[0].X, where + ": o principal trazido não ficou");
                        }
                        else Equal("", got.Main, where + ": o principal apontou para o homônimo daqui");
                        Assert(result.Partial.Exists(x => x.Contains("Dependencia")), where + ": o resumo não disse o que ficou vazio: " + result.Summary());
                        Assert(result.HasProblems, where + ": o fluxo incompleto não contou como algo a olhar");
                        Equal(before, File.ReadAllText(sentinel), where + ": a importação mudou o homônimo local");
                    }
                    finally { if (held != null) held.Dispose(); ClearMigrationFixBox(box); }
                }
        }

        private static void TestMigrationSlotIdentity()
        {
            string box = MigrationFixBox();
            try
            {
                string src = Path.Combine(box, "old"), dst = Path.Combine(box, "new");
                Directory.CreateDirectory(Path.Combine(src, "Macros"));
                Directory.CreateDirectory(Path.Combine(src, "Fluxos"));
                Directory.CreateDirectory(Path.Combine(dst, "Macros"));
                Directory.CreateDirectory(Path.Combine(dst, "Fluxos"));
                MigrationFixMacro(111).Save(Path.Combine(src, "Macros", "Good.json"));
                MigrationFixMacro(777).Save(Path.Combine(dst, "Macros", "Good.json"));
                MigrationFixMacro(888).Save(Path.Combine(dst, "Macros", "Missing.json"));
                new Flow { Name = "Good", Main = "Good.json" }.Save(Path.Combine(src, "Fluxos", "Good.json"));
                new Flow { Name = "Good local", Main = "Good.json" }.Save(Path.Combine(dst, "Fluxos", "Good.json"));
                new Flow { Name = "Bad", Main = "Missing.json" }.Save(Path.Combine(src, "Fluxos", "Bad.json"));
                new Flow { Name = "Bad local", Main = "Good.json" }.Save(Path.Combine(dst, "Fluxos", "Bad.json"));
                string localFlowBefore = File.ReadAllText(Path.Combine(dst, "Fluxos", "Bad.json"));
                var settings = new Dictionary<string, object> {
                    { "Slot1Path", "Macros\\Good.json" }, { "Slot1Flow", "Good.json" },
                    { "Slot2Path", "Macros\\Missing.json" }, { "Slot2Flow", "Bad.json" }
                };
                var ser = new JavaScriptSerializer();
                File.WriteAllText(Path.Combine(src, "settings.json"), ser.Serialize(settings));
                var result = Importer.Copy(new Importer.Source { Root = src }, dst, true, true);
                Equal(2, result.Flows, "os dois fluxos não vieram (o incompleto também vem, com a parte vazia)");
                var imported = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(Path.Combine(dst, "settings.json")));
                Equal("Good 2.json", imported["Slot1Flow"] as string, "a vaga ficou com fluxo homônimo local");
                Equal("Macros\\Good 2.json", imported["Slot1Path"] as string, "a vaga não seguiu o macro recebido");
                Equal("Bad 2.json", imported["Slot2Flow"] as string, "a vaga não seguiu o fluxo trazido incompleto (ficou com o homônimo local?)");
                Equal("", imported["Slot2Path"] as string, "a vaga ficou com macro ausente homônimo local");
                var good = Flow.Load(Path.Combine(dst, "Fluxos", "Good 2.json"));
                Equal(111, Macro.Load(Path.Combine(dst, "Macros", good.Main)).Steps[0].X, "fluxo válido aponta para macro local errado");
                Equal("", Flow.Load(Path.Combine(dst, "Fluxos", "Bad 2.json")).Main, "o fluxo incompleto apontou para o Missing daqui");
                Equal(localFlowBefore, File.ReadAllText(Path.Combine(dst, "Fluxos", "Bad.json")), "o fluxo local foi sobrescrito");
                var again = Importer.Copy(new Importer.Source { Root = src }, dst, false, false);
                Equal(0, again.Flows, "trazer novamente duplicou os fluxos");
                Equal(2, again.FlowsSame, "trazer novamente não comprovou os fluxos já trazidos");
            }
            finally { ClearMigrationFixBox(box); }
        }

        private static void TestMigrationAutoClickIdentity()
        {
            foreach (bool collision in new[] { false, true })
            {
                string box = MigrationFixBox();
                try
                {
                    string src = Path.Combine(box, "old"), dst = Path.Combine(box, "new");
                    Directory.CreateDirectory(Path.Combine(src, "Macros"));
                    Directory.CreateDirectory(Path.Combine(dst, "Macros"));
                    var auto = Macro.NewAutoClick();
                    auto.Name = "Preset";
                    auto.Save(Path.Combine(src, "Macros", "Preset.json"));
                    if (collision) MigrationFixMacro(999).Save(Path.Combine(dst, "Macros", "Preset.json"));
                    var ser = new JavaScriptSerializer();
                    var settings = new Dictionary<string, object>();
                    foreach (string key in new[] { "Slot1Path", "Slot2Path", "Slot1Auto", "Slot2Auto" })
                        settings[key] = "Macros\\Preset.json";
                    File.WriteAllText(Path.Combine(src, "settings.json"), ser.Serialize(settings));
                    string expected = "Macros\\Preset" + (collision ? " 2" : "") + ".json";
                    var first = Importer.Copy(new Importer.Source { Root = src }, dst, true, true);
                    var again = Importer.Copy(new Importer.Source { Root = src }, dst, true, false);
                    foreach (var result in new[] { first, again })
                        Equal(0, result.Failed.Count, "autoclique válido recusado: " + result.Summary());
                    Equal(1, first.Copied, "autoclique não copiado");
                    Equal(1, again.Same, "autoclique numerado não reutilizado");
                    foreach (string file in new[] { "settings.json", Importer.PendingName })
                    {
                        var brought = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(Path.Combine(dst, file)));
                        foreach (string key in settings.Keys)
                            Equal(expected, brought[key] as string, "autoclique perdido na vaga " + key);
                    }
                    Assert(Macro.Load(Path.Combine(dst, expected)).IsAutoClick, "a vaga aponta para homônimo não autoclique");
                    if (collision) Equal(999, Macro.Load(Path.Combine(dst, "Macros", "Preset.json")).Steps[0].X, "homônimo local alterado");
                }
                finally { ClearMigrationFixBox(box); }
            }
        }
    }
}
