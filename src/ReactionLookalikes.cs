using System;
using System.Collections.Generic;
using System.Drawing;

namespace MacroTouch
{
    // 3.5.15 (S3, S4): a reaction whose picture is also found on the screen
    // where another reaction of the same box was cut (the recording's photo):
    // on that screen the one looked for first acts, and the other never does.
    // Measured with the app's own matcher (ImageFind.Look: the same "perto do
    // lugar" area and minimum the run uses), on photos only: nothing is
    // captured, nothing runs. Kept out of the Prévia's own types (its boundary
    // is audited); the Prévia calls Measure off its UI thread.
    internal sealed class ReactionLookalike
    {
        public string Id = "", OtherId = "", OtherName = "";
        public int Score, Min;
        public bool Above;          // the reaction is looked for before the other (it wins there)

        // "também reconhece a tela de “Reação 2”".
        public string Short { get { return "também reconhece a tela de “" + OtherName + "”"; } }

        public string Long
        {
            get
            {
                return "Nas fotos da rodada, também reconhece a tela de “" + OtherName + "” (nota " + Score + "; mínimo " + Min + "). " +
                       (Above ? "Olhada antes, age lá no lugar dela." : "“" + OtherName + "” é olhada antes e age lá.");
            }
        }
    }

    internal static class ReactionLookalikes
    {
        // `ordered`: a box's reactions in the order the run looks for them (the
        // first wins); `photos`: the photo each was cut from (null: none);
        // `names`: as the Prévia names them. Only the ones that win where they
        // should not (above the other) are kept: below, the other acts first.
        internal static List<ReactionLookalike> Measure(IList<Reaction> ordered, IList<Pixels> photos, IList<string> names, Func<bool> cancelled)
        {
            var found = new List<ReactionLookalike>();
            if (ordered == null || photos == null || names == null) return found;
            int n = Math.Min(ordered.Count, Math.Min(photos.Count, names.Count));
            for (int a = 0; a < n; a++)
            {
                var ra = ordered[a];
                if (ra == null || !ra.HasImage) continue;
                var needles = new List<KeyValuePair<ReactionImage, Pixels>>();
                foreach (var im in ra.Images)
                {
                    if (im == null) continue;
                    var px = Pixels.FromPngBase64(im.Png, ImageFind.MaxSide);
                    if (px != null) needles.Add(new KeyValuePair<ReactionImage, Pixels>(im, px));
                }
                for (int b = a + 1; b < n; b++)
                {
                    if (cancelled != null && cancelled()) return found;
                    var rb = ordered[b];
                    if (rb == null || photos[b] == null || SameScreen(ra, rb)) continue;
                    int best = 0;
                    bool hit = false;
                    foreach (var kv in needles)
                    {
                        var im = kv.Key;
                        var look = ImageFind.Look(photos[b], kv.Value, new Rectangle(im.X, im.Y, im.W, im.H), new Size(im.RefW, im.RefH),
                                                  ra.Where != "all", ra.MinScore, null);
                        if (look.Unusable) continue;
                        best = Math.Max(best, look.Score);
                        hit |= look.Found;
                    }
                    if (hit) found.Add(new ReactionLookalike { Id = ra.Id, OtherId = rb.Id, OtherName = names[b] ?? "", Score = best, Min = ra.MinScore, Above = true });
                }
            }
            return found;
        }

        // Two reactions cut from the same photo: they share a screen by design
        // (the order decides there), not a likeness of two screens.
        private static bool SameScreen(Reaction a, Reaction b)
        {
            return !string.IsNullOrEmpty(a.SourceRecording) && a.SourceRecording == b.SourceRecording && a.SourceMs >= 0 && a.SourceMs == b.SourceMs;
        }
    }
}
