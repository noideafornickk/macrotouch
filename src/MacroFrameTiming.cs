using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;

namespace MacroTouch
{
    // Optional metadata in the local gallery. Never used to drive playback.
    // Times follow the original entries, not the delays serialized for replay.
    public sealed class MacroFrameTiming
    {
        public int StopMs { get; set; }
        public List<int> Starts { get; set; }
        public List<int> Ends { get; set; }
        public string StepsId { get; set; }

        internal static MacroFrameTiming Begin(int count, long stop)
        {
            if (count <= 0 || count > Macro.MaxStepCount || stop < 0 || stop > RoundRecorder.LimitMs) return null;
            return new MacroFrameTiming
            {
                StopMs = (int)stop, Starts = new List<int>(count), Ends = new List<int>(count)
            };
        }

        internal void Add(long start, long end)
        {
            if (Starts.Count >= Macro.MaxStepCount || start < 0 || end < start || end > StopMs) return;
            Starts.Add((int)start);
            Ends.Add((int)end);
        }

        internal bool Valid()
        {
            if (Starts == null || Ends == null || Starts.Count == 0 || Starts.Count > Macro.MaxStepCount ||
                Ends.Count != Starts.Count || StopMs < 0 || StopMs > RoundRecorder.MaxMinutes * 60000 ||
                StepsId == null || StepsId.Length != 44) return false;
            int previous = 0;
            for (int i = 0; i < Starts.Count; i++)
            {
                if (Starts[i] < previous || Ends[i] < Starts[i] || Ends[i] > StopMs) return false;
                previous = Starts[i];
            }
            return true;
        }

        // A rename is harmless, an edited click is not. The offline reader
        // checks this key before trusting the times. Only fixed-size fields
        // matter here, so even long mouse paths never need serializing.
        internal bool Bind(List<Step> steps)
        {
            if (Starts.Count != steps.Count) return false;
            try
            {
                using (var bytes = new MemoryStream(steps.Count * 40))
                using (var writer = new BinaryWriter(bytes))
                using (var sha = SHA256.Create())
                {
                    foreach (var s in steps)
                    {
                        writer.Write(s.Kind); writer.Write(s.KeyVk); writer.Write(s.KeyScan);
                        writer.Write(s.X); writer.Write(s.Y); writer.Write(s.X2); writer.Write(s.Y2);
                        writer.Write(s.IsRight ? 1 : 0); writer.Write(s.DurationMs); writer.Write(s.DelayAfterMs);
                    }
                    StepsId = Convert.ToBase64String(sha.ComputeHash(bytes.GetBuffer(), 0, (int)bytes.Length));
                }
                return Valid();
            }
            // A missing provider must not prevent the take from being saved.
            catch (Exception) { return false; }
        }
    }
}
