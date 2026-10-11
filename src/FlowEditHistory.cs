using System;
using System.Collections;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace MacroTouch
{
    // Session-local history of the flow document, not of its shared macro
    // files, recorded rounds or anything done to the game. The owner clears
    // it on file/selection changes and supplies a freshly loaded document to
    // TryUndo/TryRedo. No input, capture or filesystem access happens here.
    internal sealed class FlowEditHistory
    {
        internal const int DefaultMaxEntries = 40;
        internal const long DefaultMaxBytes = 32L * 1024 * 1024;

        private sealed class Entry
        {
            internal string Before, After;
            internal long Bytes { get { return ((long)Before.Length + After.Length) * 2; } }
        }

        private readonly List<Entry> _undo = new List<Entry>();
        private readonly List<Entry> _redo = new List<Entry>();
        private readonly int _maxEntries;
        private readonly long _maxBytes;
        private long _bytes;
        private bool _applying;

        internal FlowEditHistory() : this(DefaultMaxEntries, DefaultMaxBytes) { }

        internal FlowEditHistory(int maxEntries, long maxBytes)
        {
            if (maxEntries < 1) throw new ArgumentOutOfRangeException("maxEntries");
            if (maxBytes < 1) throw new ArgumentOutOfRangeException("maxBytes");
            _maxEntries = maxEntries;
            _maxBytes = maxBytes;
        }

        internal bool CanUndo { get { return _undo.Count > 0; } }
        internal bool CanRedo { get { return _redo.Count > 0; } }
        internal int UndoCount { get { return _undo.Count; } }
        internal int RedoCount { get { return _redo.Count; } }
        internal long RetainedBytes { get { return _bytes; } }

        // For selection refresh checks. Unlike ToJson, this never sanitizes
        // the document, and unlike a reaction signature covers the whole
        // flow. A missing document has no signature.
        internal static string Signature(Flow flow)
        {
            if (flow == null) return null;
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(Snapshot(flow)))).Replace("-", "");
        }

        internal void Clear()
        {
            if (_applying) throw new InvalidOperationException("Não altere o histórico durante seu salvamento.");
            _undo.Clear();
            _redo.Clear();
            _bytes = 0;
        }

        internal bool Record(Flow before, Flow after)
        {
            string why;
            return Record(before, after, out why);
        }

        // Call only after the edit was saved successfully, with independent
        // before/after documents. Snapshots are detached and exact: unlike
        // Flow.Clone/ToJson this does not sanitize or mutate the caller.
        // A no-op is not an edit and does not invalidate a possible redo.
        internal bool Record(Flow before, Flow after, out string why)
        {
            why = null;
            if (_applying) { why = "O histórico está sendo salvo."; return false; }
            if (before == null || after == null) { Clear(); why = "O fluxo não pôde ser lido para guardar a edição."; return false; }
            string a, b;
            try { a = Snapshot(before); b = Snapshot(after); }
            catch (Exception ex) { Clear(); why = "Não consegui guardar esta edição: " + ex.Message; return false; }
            if (a == b) return false;
            if (!string.Equals(before.Name, after.Name, StringComparison.Ordinal))
            { Clear(); why = "Renomear o fluxo inicia um novo histórico."; return false; }

            string expected = ExpectedCurrent();
            if (expected != null && expected != a) Clear(); // a different editor changed the document
            DropRedo();
            var entry = new Entry { Before = a, After = b };
            if (entry.Bytes > _maxBytes)
            {
                // The edit is saved, but cannot fit. Earlier edits no longer
                // describe the current document; do not offer an unsafe undo.
                Clear();
                why = "Esta edição ultrapassa o limite de memória do histórico.";
                return false;
            }
            _undo.Add(entry);
            _bytes += entry.Bytes;
            while (_undo.Count > _maxEntries || _bytes > _maxBytes)
            { _bytes -= _undo[0].Bytes; _undo.RemoveAt(0); }
            return true;
        }

        // `persist` must atomically save exactly this candidate and return
        // true only after success. Throwing or returning false leaves both
        // stacks unchanged; the caller's current document is never mutated.
        // This is for the UI thread; persist must not reenter this history.
        // It is a semantic conflict check, not a cross-process file lock.
        internal bool TryUndo(Flow current, Func<Flow, bool> persist, out Flow restored, out string why)
        { return TryApply(false, current, persist, out restored, out why); }

        internal bool TryRedo(Flow current, Func<Flow, bool> persist, out Flow restored, out string why)
        { return TryApply(true, current, persist, out restored, out why); }

        private bool TryApply(bool redo, Flow current, Func<Flow, bool> persist, out Flow restored, out string why)
        {
            restored = null;
            why = null;
            if (_applying) { why = "O histórico está sendo salvo."; return false; }
            var source = redo ? _redo : _undo;
            var target = redo ? _undo : _redo;
            if (source.Count == 0) { why = redo ? "Nada para refazer." : "Nada para desfazer."; return false; }
            if (current == null) { why = "Não consegui ler o fluxo atual; nada foi alterado."; return false; }
            if (persist == null) { why = "Não há salvamento disponível; nada foi alterado."; return false; }
            var entry = source[source.Count - 1];
            var expected = redo ? entry.Before : entry.After;
            Flow candidate;
            try
            {
                if (Snapshot(current) != expected)
                { why = "O fluxo mudou fora deste histórico. Atualize a página antes de editar; nada foi alterado."; return false; }
                candidate = Restore(redo ? entry.After : entry.Before);
            }
            catch (Exception ex) { why = "Não consegui preparar a edição: " + ex.Message; return false; }
            _applying = true;
            try
            {
                if (!persist(candidate)) { why = "Não consegui salvar a edição; o histórico foi mantido."; return false; }
            }
            catch (Exception ex) { why = "Não consegui salvar a edição; o histórico foi mantido. " + ex.Message; return false; }
            finally { _applying = false; }
            source.RemoveAt(source.Count - 1);
            target.Add(entry);
            restored = candidate;
            return true;
        }

        private string ExpectedCurrent()
        {
            if (_undo.Count > 0) return _undo[_undo.Count - 1].After;
            return _redo.Count == 0 ? null : _redo[_redo.Count - 1].Before;
        }

        private void DropRedo()
        {
            foreach (var entry in _redo) _bytes -= entry.Bytes;
            _redo.Clear();
        }

        private static Flow Restore(string snapshot)
        { return Flow.NewSerializer().Deserialize<Flow>(snapshot); }

        // Compare every writable serialized property (including evidence,
        // image bytes, ids and global exclusions), not Reaction.Signature,
        // which deliberately covers only a subset. Sort object keys for
        // stable equality, retaining list order because it means priority.
        private static string Snapshot(Flow flow)
        {
            var serializer = Flow.NewSerializer();
            object root = serializer.DeserializeObject(serializer.Serialize(flow));
            var result = new StringBuilder();
            AppendCanonical(root, result);
            return result.ToString();
        }

        private static void AppendCanonical(object value, StringBuilder result)
        {
            var map = value as Dictionary<string, object>;
            if (map != null)
            {
                var keys = new List<string>(map.Keys);
                keys.Sort(StringComparer.Ordinal);
                result.Append('{');
                bool first = true;
                foreach (var key in keys)
                {
                    if (!first) result.Append(',');
                    first = false;
                    result.Append(Flow.NewSerializer().Serialize(key)).Append(':');
                    AppendCanonical(map[key], result);
                }
                result.Append('}');
                return;
            }
            var list = value as IList;
            if (list != null)
            {
                result.Append('[');
                for (int i = 0; i < list.Count; i++)
                { if (i > 0) result.Append(','); AppendCanonical(list[i], result); }
                result.Append(']');
                return;
            }
            result.Append(Flow.NewSerializer().Serialize(value));
        }
    }
}
