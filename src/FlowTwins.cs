using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace MacroTouch
{
    // 3.6: a picture that also knows the screen of a reaction looked for after
    // it in the same place: the first one would act on the other's screen.
    // Measured on the photos of the flow's round, away from the window's
    // thread, and kept per pair: an edit measures only what it changed.
    internal sealed class FlowTwins : IDisposable
    {
        // The tests turn it off: it reads the round's photos on its own time.
        internal static bool Measures = true;
        private const int Most = 400;          // pairs measured for one flow

        private sealed class Pair
        {
            public Reaction First, Second;
            public string Key;
            public int Shot;
        }

        private readonly Dictionary<string, bool> _known = new Dictionary<string, bool>();
        private readonly Dictionary<string, string> _now = new Dictionary<string, string>();
        private int _turn;                     // each flow shown lets go of the one before

        // The other one's id for the reaction `id`, or null.
        public string Of(string id)
        {
            string other;
            return id != null && _now.TryGetValue(id, out other) ? other : null;
        }

        public void Dispose() { Interlocked.Increment(ref _turn); }

        // What is known of this flow, at once; the rest is measured, and
        // `found` runs on the thread of `home` when it said something new.
        public void Watch(Flow flow, RoundRecording rec, Control home, Action found)
        {
            int turn = Interlocked.Increment(ref _turn);
            _now.Clear();
            if (!Measures || flow == null || rec == null || rec.Shots.Count == 0) return;
            var pairs = PairsOf(flow, rec);
            var todo = new List<Pair>();
            foreach (var p in pairs)
            {
                bool twin;
                if (!_known.TryGetValue(p.Key, out twin)) todo.Add(p);
                else if (twin && !_now.ContainsKey(p.First.Id)) _now[p.First.Id] = p.Second.Id;
            }
            if (todo.Count == 0 || pairs.Count > Most || home == null || !home.IsHandleCreated) return;
            // Each photo is read once: the pairs of one, together.
            todo.Sort((a, b) => a.Shot.CompareTo(b.Shot));
            var worker = new Thread(delegate()
            {
                var said = Measure(todo, rec, () => turn != Thread.VolatileRead(ref _turn));
                if (turn != Thread.VolatileRead(ref _turn)) return;
                try
                {
                    home.BeginInvoke((Action)delegate
                    {
                        foreach (var kv in said) _known[kv.Key] = kv.Value;
                        if (turn != _turn || home.IsDisposed) return;
                        bool any = false;
                        foreach (var p in pairs)
                        {
                            bool twin;
                            if (_now.ContainsKey(p.First.Id) || !_known.TryGetValue(p.Key, out twin) || !twin) continue;
                            _now[p.First.Id] = p.Second.Id;
                            any = true;
                        }
                        if (any) found();
                    });
                }
                catch (InvalidOperationException) { }   // the page is gone
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Fotos parecidas" };
            worker.Start();
        }

        // In each place, every reaction with the ones looked for after it.
        private static List<Pair> PairsOf(Flow flow, RoundRecording rec)
        {
            var pairs = new List<Pair>();
            var seen = new HashSet<string>();
            var marks = new Dictionary<string, string>();
            var places = new List<string> { "" };
            foreach (var n in flow.AllNodes()) places.Add(n.Id);
            foreach (var place in places)
            {
                var looked = FlowScope.In(flow, place, FlowScope.InRecovery(flow, place)).FindAll(FlowScope.Ready);
                for (int a = 0; a < looked.Count; a++)
                    for (int b = a + 1; b < looked.Count; b++)
                    {
                        Reaction first = looked[a], second = looked[b];
                        if (second.SourceRecording != rec.Id || second.SourceMs < 0 || !seen.Add(first.Id + "|" + second.Id)) continue;
                        string mark;
                        if (!marks.TryGetValue(first.Id, out mark)) marks[first.Id] = mark = MarkOf(first);
                        int shot = rec.ShotAt(second.SourceMs);
                        pairs.Add(new Pair { First = first, Second = second, Shot = shot, Key = mark + "|" + rec.Id + "|" + shot });
                    }
            }
            return pairs;
        }

        // What of a reaction the measure depends on: its pictures, where it
        // looks and how alike it asks.
        private static string MarkOf(Reaction r)
        {
            var sb = new StringBuilder().Append(r.Where).Append(r.MinScore);
            foreach (var im in r.Images)
            {
                string png = im.Png ?? "";
                foreach (int n in new[] { im.X, im.Y, im.W, im.H, im.RefW, im.RefH, png.Length, png.GetHashCode() }) sb.Append(',').Append(n);
            }
            return sb.ToString();
        }

        private static Dictionary<string, bool> Measure(List<Pair> todo, RoundRecording rec, Func<bool> cancelled)
        {
            var said = new Dictionary<string, bool>();
            Pixels photo = null;
            int at = -1;
            foreach (var p in todo)
            {
                if (cancelled()) break;
                try
                {
                    if (p.Shot != at) { photo = null; at = p.Shot; photo = rec.LoadPixels(p.Shot); }
                    if (photo == null) continue;
                    said[p.Key] = ReactionLookalikes.Measure(new[] { p.First, p.Second }, new[] { null, photo }, new[] { "", "" }, cancelled).Count > 0;
                }
                catch { }   // a photo gone or unreadable: nothing is said about it
            }
            return said;
        }
    }
}
