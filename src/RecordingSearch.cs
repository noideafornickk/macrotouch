using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace MacroTouch
{
    // Where pictures show up across a recording, looked for as a run looks
    // for them (Player.LookFor: the same search, the same minimum). Each photo
    // file is decoded and looked at once; a second that did not change shares
    // the answer of its file. Runs on the caller's thread (a worker), a few
    // photos at a time, and stops when asked.
    internal sealed class RecordingSearch
    {
        // [probe][file - 1]
        public LookResult[][] ByFile;
        public bool Cancelled;
        private RoundRecording _rec;

        public RoundRecording Recording { get { return _rec; } }

        // A cut found in 90% or more of 20 or more photos would act all the
        // time (counted exactly: 18 of 21 is 85.7%, not 90%).
        internal static bool NearlyAlways(int seconds, int total)
        {
            return total >= 20 && seconds * 10L >= total * 9L;
        }

        public static RecordingSearch Run(RoundRecording rec, IList<FlowRunReaction> probes, Func<bool> cancelled, Action<int, int> progress)
        {
            var result = new RecordingSearch { _rec = rec };
            int files = rec.Photos;
            result.ByFile = new LookResult[probes.Count][];
            for (int p = 0; p < probes.Count; p++) result.ByFile[p] = new LookResult[files];
            // One second of each file to read it from.
            var firstShot = new int[files + 1];
            for (int f = 0; f <= files; f++) firstShot[f] = -1;
            for (int i = 0; i < rec.Shots.Count; i++)
            {
                int f = rec.Shots[i].F;
                if (f >= 1 && f <= files && firstShot[f] < 0) firstShot[f] = i;
            }
            int done = 0;
            var options = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Math.Min(4, Environment.ProcessorCount - 1)) };
            Parallel.For(1, files + 1, options, delegate(int f, ParallelLoopState state)
            {
                if (cancelled != null && cancelled()) { state.Stop(); return; }
                int shot = firstShot[f];
                if (shot >= 0)
                {
                    Pixels px = null;
                    try { px = rec.LoadPixels(shot); } catch { px = null; }
                    if (px != null)
                        for (int p = 0; p < probes.Count; p++)
                        {
                            try { result.ByFile[p][f - 1] = Player.LookFor(probes[p], px, null); }
                            catch { result.ByFile[p][f - 1] = new LookResult(); }
                        }
                }
                int n = Interlocked.Increment(ref done);
                if (progress != null) try { progress(n, files); } catch { }
            });
            result.Cancelled = cancelled != null && cancelled();
            return result;
        }

        public LookResult At(int probe, int shot)
        {
            int f = _rec.Shots[shot].F;
            var list = ByFile[probe];
            return f >= 1 && f <= list.Length ? list[f - 1] : new LookResult();
        }

        public bool FoundAt(int probe, int shot) { return At(probe, shot).Found; }

        // Not one photo could be looked in (its picture was cut on a window of
        // another shape): "it did not show up" would not be true.
        public bool NeverSearchable(int probe)
        {
            if (_rec.Shots.Count == 0) return false;
            for (int i = 0; i < _rec.Shots.Count; i++) if (!At(probe, i).Unusable) return false;
            return true;
        }

        // In how many seconds it shows up.
        public int Seconds(int probe)
        {
            int n = 0;
            for (int i = 0; i < _rec.Shots.Count; i++) if (FoundAt(probe, i)) n++;
            return n;
        }

        // The stretches of seconds in a row where it shows up (first, last shot).
        public List<KeyValuePair<int, int>> Spans(int probe)
        {
            var spans = new List<KeyValuePair<int, int>>();
            int start = -1;
            for (int i = 0; i <= _rec.Shots.Count; i++)
            {
                bool on = i < _rec.Shots.Count && FoundAt(probe, i);
                if (on && start < 0) start = i;
                else if (!on && start >= 0) { spans.Add(new KeyValuePair<int, int>(start, i - 1)); start = -1; }
            }
            return spans;
        }

        // "0:41 a 0:44 e 2:10", at most `max` of them ("e mais 3").
        public string SpansText(int probe, int max)
        {
            var spans = Spans(probe);
            var parts = new List<string>();
            for (int i = 0; i < spans.Count && i < max; i++)
            {
                string a = MainForm.TakeClock(_rec.Shots[spans[i].Key].T), b = MainForm.TakeClock(_rec.Shots[spans[i].Value].T);
                parts.Add(a == b ? a : a + " a " + b);
            }
            string text = parts.Count <= 1 ? string.Join("", parts.ToArray())
                        : string.Join(", ", parts.GetRange(0, parts.Count - 1).ToArray()) + " e " + parts[parts.Count - 1];
            if (spans.Count > max) text += " e mais " + (spans.Count - max);
            return text;
        }

        // When a run would act on it, the recording played as a round: once
        // when it shows up, and again only after it went away or stayed
        // Player.RearmMs (the run's rule). Each reaction alone: which one of
        // two seen together wins depends on their order (Conflicts says it).
        public List<int> Acts(int probe)
        {
            var acts = new List<int>();
            bool armed = true;
            int actedAt = 0;
            for (int i = 0; i < _rec.Shots.Count; i++)
            {
                bool found = FoundAt(probe, i);
                int t = _rec.Shots[i].T;
                if (!armed && (!found || t - actedAt >= Player.RearmMs)) armed = true;
                if (found && armed) { acts.Add(i); armed = false; actedAt = t; }
            }
            return acts;
        }

        // The seconds where it was alike but below its minimum: where it
        // almost acted (within 10 points).
        public List<int> Near(int probe, int minScore)
        {
            var near = new List<int>();
            for (int i = 0; i < _rec.Shots.Count; i++)
            {
                var l = At(probe, i);
                if (!l.Found && !l.Unusable && l.Score >= minScore - 10 && l.Score < minScore) near.Add(i);
            }
            return near;
        }

        // The seconds where both show up at once.
        public int Together(int a, int b)
        {
            int n = 0;
            for (int i = 0; i < _rec.Shots.Count; i++) if (FoundAt(a, i) && FoundAt(b, i)) n++;
            return n;
        }

        // The lowest and highest score of the seconds where it shows up.
        public void Range(int probe, out int low, out int high)
        {
            low = 101;
            high = -1;
            for (int i = 0; i < _rec.Shots.Count; i++)
            {
                var l = At(probe, i);
                if (!l.Found) continue;
                low = Math.Min(low, l.Score);
                high = Math.Max(high, l.Score);
            }
        }
    }
}
