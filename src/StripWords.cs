using System;

namespace MacroTouch
{
    // 3.6: what the strip over the game says under its row, for a macro and
    // for a flow: what to do or what is going on, in bold, then the rest. A
    // macro that just runs has nothing to add: its name and time are enough.
    internal static class StripWords
    {
        // The player's "Começa em 3..." as the strip says it: "Começa em 3 s".
        internal static string Count(string status)
        {
            string s = (status ?? "").TrimEnd('.', ' ');
            return s.Length > 0 && char.IsDigit(s[s.Length - 1]) ? s + " s" : s;
        }

        // While it counts down: what the person does until it starts.
        internal static FlowLineText Starting(bool mouse, bool auto)
        {
            return !mouse ? new FlowLineText("info", "Toca dentro do BlueStacks", "o mouse fica livre")
                 : auto ? new FlowLineText("info", "Deixe o mouse onde ele vai clicar", "")
                 : new FlowLineText("info", "Clique no jogo e solte o mouse", "");
        }

        // Paused: the cause the status carries ("Pausado: Roblox saiu da
        // frente"), and what brings it back.
        internal static FlowLineText Paused(string status, string app)
        {
            const string head = "Pausado: ";
            string why = (status ?? "").TrimEnd('.');
            why = why.StartsWith(head, StringComparison.Ordinal) ? why.Substring(head.Length) : why == "Pausado" ? "" : why;
            if (why.Length == 0) return new FlowLineText("info", "Pausado", "");
            bool named = (!string.IsNullOrEmpty(app) && why.StartsWith(app + " ", StringComparison.Ordinal)) ||
                         why.StartsWith("BlueStacks ", StringComparison.Ordinal) || why.StartsWith("jogo ", StringComparison.Ordinal);
            return new FlowLineText("info", head + (named ? "o " : "") + why, Advice(why));
        }

        // Why it stopped by itself, alone: "Parado: janela do jogo fechou" and
        // "Fluxo parado: limite de recuperações atingido" say it stopped twice.
        internal static string Cause(string status)
        {
            string why = (status ?? "").TrimEnd('.');
            foreach (string head in new[] { "Fluxo parado: ", "Parado: " })
                if (why.Length > head.Length && why.StartsWith(head, StringComparison.Ordinal)) return why.Substring(head.Length);
            return why;
        }

        internal static string Stopped(string status)
        {
            string why = Cause(status);
            return why.Length == 0 ? "Parou sozinho" : char.ToUpper(why[0]) + why.Substring(1);
        }

        // What to do about each cause ("": it says all there is to say).
        internal static string Advice(string why)
        {
            if (why.EndsWith(" saiu da frente", StringComparison.Ordinal) || why.EndsWith(" não está na frente", StringComparison.Ordinal)) return "volte ao jogo";
            if (why.StartsWith("outra janela do ", StringComparison.Ordinal)) return "volte à janela em que ele começou";
            if (why.EndsWith(" minimizado", StringComparison.Ordinal)) return "abra a janela do jogo";
            if (why.StartsWith("mouse fora ", StringComparison.Ordinal)) return "volte o mouse para dentro";
            switch (why)
            {
                case "proporção mudou": return "deixe a janela como na gravação";
                case "janela se ajustando": return "continua quando ela parar";
                case "janela fora do lugar": return "deixe a janela como na gravação";
                case "BlueStacks fechado": return "abra o BlueStacks";
                case "BlueStacks iniciando": return "espere a tela inicial";
                case "ADB desligado": return "ligue o ADB no BlueStacks";
                case "ADB recusado": return "desligue e ligue o ADB no BlueStacks";
                case "aguardando o ADB": return "espere o BlueStacks abrir";
                case "várias instâncias": return "feche as extras do BlueStacks";
                case "porta do ADB ocupada": return "reinicie o PC";
                case "ADB com erro": return "feche e abra o BlueStacks";
                case "emulador não responde": return "continua quando ele responder";
                default: return "";
            }
        }
    }
}
