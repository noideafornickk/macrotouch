using System;
using System.Collections.Generic;
using System.Drawing;
using MacroTouch.Ui;

namespace MacroTouch
{
    internal enum StepSort { Click, Key, Look }

    // 3.6: a macro's steps as the Controle shows them: where each one is on
    // the game's picture, how long it takes at the speed chosen, and what it
    // does, in words. Only read: nothing here runs or changes the macro.
    internal sealed class StepScene
    {
        internal readonly Macro Of;
        internal readonly List<Step> Steps;
        internal readonly long[] Starts;     // when each one begins, in a lap
        internal readonly int[] Waits;       // the pause after each
        internal readonly long Total;
        private readonly int[] _pair;
        private readonly RectangleF _area;   // what the picture shows, in the steps' own numbers

        internal StepScene(Macro m)
        {
            Of = m;
            Steps = m.Steps ?? new List<Step>();
            int n = Steps.Count;
            Starts = new long[n];
            Waits = new int[n];
            // The same time Macro.CycleMs counts: the speed shortens the
            // pauses, never the actions, nor a pause with a key held.
            var exact = Macro.ExactPauses(Steps);
            double speed = Math.Max(0.1, m.Speed), t = 0;
            for (int i = 0; i < n; i++)
            {
                Starts[i] = (long)Math.Round(t);
                var s = Steps[i];
                if (s == null) continue;
                double wait = Math.Max(0, s.DelayAfterMs) / (exact[i] ? 1 : speed);
                Waits[i] = (int)Math.Min(int.MaxValue, Math.Round(wait));
                t += Math.Max(0, s.ActionMs()) + wait;
            }
            Total = (long)Math.Round(t);
            _pair = Macro.Pairs(Steps);
            _area = AreaOf(m, Steps);
        }

        internal int Count { get { return Steps.Count; } }
        internal bool Touch { get { return !Of.IsDesktop; } }
        internal long EndOf(int i) { return i + 1 < Count ? Starts[i + 1] : Total; }
        internal long Took(int i) { return EndOf(i) - Starts[i]; }

        internal StepSort SortOf(int i)
        {
            var s = Steps[i];
            return s == null || !s.IsKey ? s != null && s.HasFind ? StepSort.Look : StepSort.Click : StepSort.Key;
        }

        internal bool HasPlace(int i) { return i >= 0 && i < Count && Steps[i] != null && !Steps[i].IsKey; }
        internal bool Drags(int i) { return HasPlace(i) && Steps[i].KindValue == StepKind.Swipe; }
        internal bool Holds(int i) { return HasPlace(i) && Steps[i].KindValue == StepKind.Hold; }

        // Where it clicks (and where a drag lets go), as fractions of the picture.
        internal PointF PlaceOf(int i) { return Fraction(Steps[i].X, Steps[i].Y); }
        internal PointF DropOf(int i) { return Fraction(Steps[i].X2, Steps[i].Y2); }
        private PointF Fraction(int x, int y)
        {
            return new PointF(Math.Max(0, Math.Min(1, (x + 0.5f - _area.X) / _area.Width)), Math.Max(0, Math.Min(1, (y + 0.5f - _area.Y) / _area.Height)));
        }
        internal float Aspect { get { return _area.Width / _area.Height; } }

        // The click before it and the one after, past the keys between (-1: none).
        internal int NextPlace(int i, int way)
        {
            for (int k = i + way; k >= 0 && k < Count; k += way) if (HasPlace(k)) return k;
            return -1;
        }

        // The step going on at a moment of the lap.
        internal int StepAt(long ms)
        {
            int i = 0;
            while (i < Count - 1 && Starts[i + 1] <= ms) i++;
            return i;
        }

        // The recorded game's area, or the screen it was recorded on; a macro
        // with neither, or with steps on a monitor to the left: as far as they go.
        private static RectangleF AreaOf(Macro m, List<Step> steps)
        {
            if ((m.CoordinateMode == "client" || m.CoordinateMode == "window") && m.WindowWidth > 0 && m.WindowHeight > 0)
                return new RectangleF(m.WindowLeft, m.WindowTop, m.WindowWidth, m.WindowHeight);
            var area = RectangleF.Empty;
            var parts = (m.Resolution ?? "").ToLowerInvariant().Split('x');
            int w, h;
            if (parts.Length == 2 && int.TryParse(parts[0], out w) && int.TryParse(parts[1], out h) && w > 0 && h > 0) area = new RectangleF(0, 0, w, h);
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            foreach (var s in steps)
            {
                if (s == null || s.IsKey) continue;
                x0 = Math.Min(x0, s.X); x1 = Math.Max(x1, s.X);
                y0 = Math.Min(y0, s.Y); y1 = Math.Max(y1, s.Y);
                if (s.KindValue != StepKind.Swipe) continue;
                x0 = Math.Min(x0, s.X2); x1 = Math.Max(x1, s.X2);
                y0 = Math.Min(y0, s.Y2); y1 = Math.Max(y1, s.Y2);
            }
            if (x0 > x1) return area.IsEmpty ? new RectangleF(0, 0, 1366, 768) : area;
            if (!area.IsEmpty && x0 >= area.Left && y0 >= area.Top && x1 < area.Right && y1 < area.Bottom) return area;
            float edge = Math.Max(40, Math.Max(x1 - x0, y1 - y0) * 0.12f);
            var all = RectangleF.FromLTRB(x0 - edge, y0 - edge, x1 + edge, y1 + edge);
            if (!area.IsEmpty) return RectangleF.Union(area, all);
            // No size kept: the shape of a screen around them.
            float want = 16f / 9f;
            if (all.Width / all.Height < want) all.Inflate((all.Height * want - all.Width) / 2, 0);
            else all.Inflate(0, (all.Width / want - all.Height) / 2);
            return all;
        }

        // ---- in words ----

        // "Clica", "Segura a tecla W por 1,2 s".
        internal string Name(int i)
        {
            var s = Steps[i];
            if (s == null) return "Passo vazio";
            if (s.IsKey)
            {
                string key = "a tecla " + KeyLook.NameOf(s);
                switch (s.KindValue)
                {
                    case StepKind.Down: return "Segura " + key + (_pair[i] > i ? " por " + Time(Starts[_pair[i]] - Starts[i]) : "");
                    case StepKind.Up: return "Solta " + key;
                    case StepKind.Hold: return "Segura " + key + " por " + Time(s.DurationMs);
                    default: return "Aperta " + key;
                }
            }
            if (s.HasFind) return Touch ? "Procura a imagem e toca nela" : "Procura a imagem e clica nela";
            string took = Time(s.DurationMs);
            if (s.KindValue == StepKind.Swipe) return "Arrasta " + (Touch ? "o dedo" : s.IsRight ? "com o botão direito" : "com o botão esquerdo") + ", em " + took;
            if (s.KindValue == StepKind.Hold) return "Segura " + (Touch ? "o toque" : s.IsRight ? "o botão direito" : "o clique") + " por " + took;
            return Touch ? "Toca" : s.IsRight ? "Clica com o botão direito" : "Clica";
        }

        // "Passo 4 de 14 · depois espera 0,5 s".
        internal string Line(int i) { return "Passo " + (i + 1) + " de " + Count + " · " + After(i); }

        private string After(int i)
        {
            var s = Steps[i];
            if (s != null && s.HasFind)
                return "se não achar em " + Time(s.Find.WaitMs) + ", " +
                       (s.Find.Else == "click" ? Touch ? "toca onde foi gravado" : "clica onde foi gravado" : s.Find.Else == "stop" ? "termina" : "pula este passo");
            if (i == Count - 1) return Waits[i] > 0 ? "no fim da volta, espera " + Time(Waits[i]) : "no fim da volta, começa outra";
            return Waits[i] > 0 ? "depois espera " + Time(Waits[i]) : "e já vai para o próximo";
        }

        // "9 cliques, 2 arrastos e 4 teclas".
        internal string Sorts()
        {
            int clicks = 0, drags = 0, keys = 0, looks = 0;
            foreach (var s in Steps)
            {
                if (s == null) continue;
                if (s.IsKey) { if (s.KindValue != StepKind.Up) keys++; }
                else if (s.HasFind) looks++;
                else if (s.KindValue == StepKind.Swipe) drags++;
                else clicks++;
            }
            var said = new List<string>();
            if (clicks > 0) said.Add(clicks + (Touch ? clicks == 1 ? " toque" : " toques" : clicks == 1 ? " clique" : " cliques"));
            if (drags > 0) said.Add(drags + (drags == 1 ? " arrasto" : " arrastos"));
            if (keys > 0) said.Add(keys + (keys == 1 ? " tecla" : " teclas"));
            if (looks > 0) said.Add(looks + (looks == 1 ? " imagem procurada" : " imagens procuradas"));
            if (said.Count < 2) return said.Count == 0 ? "" : said[0];
            return string.Join(", ", said.GetRange(0, said.Count - 1).ToArray()) + " e " + said[said.Count - 1];
        }

        // "0,5 s", "13,1 s", "1 min 54 s".
        internal static string Time(long ms)
        {
            if (ms >= 3570000) { long min = (ms + 30000) / 60000; return min / 60 + " h" + (min % 60 == 0 ? "" : " " + min % 60 + " min"); }
            if (ms >= 59500) { long sec = (ms + 500) / 1000; return sec / 60 + " min" + (sec % 60 == 0 ? "" : " " + sec % 60 + " s"); }
            return (ms / 1000.0).ToString(ms > 0 && ms < 100 ? "0.##" : "0.#", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',') + " s";
        }

        // How long a lap takes, without decimals unless it is short.
        internal static string Lap(long ms) { return ms < 3000 || ms >= 59500 ? Time(ms) : (ms + 500) / 1000 + " s"; }

        // "14 passos, 13 s".
        internal static string Facts(Macro m)
        {
            int n = m.Steps == null ? 0 : m.Steps.Count;
            return (n == 1 ? "1 passo" : n + " passos") + ", " + Lap(m.CycleMs(m.Speed));
        }
    }

    // The colour of each sort of step: a click in the person's accent, a key
    // in violet, one that looks for a picture in green. The chosen one takes
    // the full colour; the others, a breath of it with the words in it.
    internal static class StepTone
    {
        private static readonly Color Violet = Color.FromArgb(0x6D, 0x55, 0xB0), Green = Color.FromArgb(0x1B, 0x7F, 0x50);

        internal static Color Fill(Theme t, StepSort s) { return s == StepSort.Key ? Violet : s == StepSort.Look ? Green : t.AccentFill; }
        internal static Color On(Theme t, StepSort s) { return s == StepSort.Click ? t.AccentText : Color.White; }

        internal static Color Rest(Theme t, StepSort s)
        {
            var tint = s == StepSort.Key ? Color.FromArgb(0x8A, 0x6F, 0xD8) : s == StepSort.Look ? Color.FromArgb(0x2F, 0xA8, 0x6A) : t.Accent;
            return Theme.Blend(t.Surface, tint, t.IsDark ? 0.19 : 0.16);
        }

        internal static Color Ink(Theme t, StepSort s)
        {
            var c = s == StepSort.Key ? Color.FromArgb(0xB7, 0x9C, 0xF0) : s == StepSort.Look ? t.Success : t.Accent;
            return Theme.Apart(c, Rest(t, s), t.IsDark ? 6.4 : 4.8);
        }
    }

    // The picture a macro keeps, decoded once: let go with the next one.
    internal sealed class MacroPicture : IDisposable
    {
        private string _of;
        private Bitmap _picture;

        // Null: none, or one that does not match the recording (another
        // window size, another game).
        internal Bitmap Of(Macro m)
        {
            string jpeg = m == null || m.VisualReference == null ? null : m.VisualReference.ImageJpeg;
            if (string.IsNullOrEmpty(jpeg) || !Fits(m)) { Dispose(); return null; }
            if (ReferenceEquals(jpeg, _of) || jpeg == _of) return _picture;
            Dispose();
            _of = jpeg;
            try { _picture = m.VisualReference.Decode(); }
            catch (System.IO.InvalidDataException) { _picture = null; }
            return _picture;
        }

        private static bool Fits(Macro m)
        {
            var r = m.VisualReference;
            return MainForm.SupportsVisualReference(m) && r.InvalidReason() == null &&
                   string.Equals(r.AppProcess, m.AppProcess, StringComparison.OrdinalIgnoreCase) &&
                   MainForm.RecordedGuideSize(m, null) == new Size(r.Width, r.Height);
        }

        public void Dispose()
        {
            if (_picture != null) _picture.Dispose();
            _picture = null;
            _of = null;
        }
    }
}
