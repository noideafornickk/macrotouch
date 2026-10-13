using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Web.Script.Serialization;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterValidation3521Tests()
        {
            Run("3.5.21 validação: fixture continua invisível ao sair da pílula, sem desligar guard", TestConcealedTransitions3521);
            Run("3.5.21 validação: ordem JSON no chamador de Fluxos e assinatura do editor", TestReactionJsonOrder3521);
            Run("3.5.21 validação: comparação de restauração distingue campos, valores e ordem dos passos", TestRestoreJsonBoundary3521);
        }

        // These two recording fixtures exercise modal questions while the
        // main window leaves the pill. Production correctly restores its
        // opacity before asking; setting Opacity=0 AFTER the modal returned
        // left an arbitrary visible interval. Cloaking is fixture-only and
        // survives both that restoration and handle recreation. The global
        // visibility guard remains enabled, including its own negative tests.
        private sealed class ConcealedMainForm3521 : MainForm
        {
            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                Assert(Native.TrySetCloaked(Handle, true), "Windows não ocultou a janela da fixture de gravação");
            }
        }

        private static void TestConcealedTransitions3521()
        {
            ResetFormState();
            try
            {
                using (var form = new ConcealedMainForm3521())
                {
                    form.Show();
                    var settings = FormField<Settings>(form, "_settings");
                    settings.Opacity = 100;
                    settings.CompactOpacity = 100;
                    InvokeForm(form, "EnterCompact", new Type[0]);
                    InvokeForm(form, "ExitCompact", new Type[0]);
                    Equal(1.0, form.Opacity, "a fixture contornou a restauração de opacidade de produção");
                    Assert(Native.IsCloaked(form.Handle), "a transição deixou a fixture visível");
                    PumpFor(450);
                    Assert(Native.IsCloaked(form.Handle), "a fixture perdeu o cloak durante a espera modal");
                }
            }
            finally { ResetFormState(); }
        }

        private static string ReorderedJson3521(JavaScriptSerializer ser, string json)
        {
            var map = (Dictionary<string, object>)ser.DeserializeObject(json);
            var keys = new List<string>(map.Keys);
            keys.Reverse();
            var reversed = new Dictionary<string, object>();
            foreach (string key in keys) reversed.Add(key, map[key]);
            return ser.Serialize(reversed);
        }

        // A synthetic Reaction with the identical complete JSON contract.
        // IDictionary gives the real serializer a deterministic key order;
        // merely hiding a CLR property does not: reflection can repopulate
        // the base type's cache and make both subsequent serializations equal.
        // No production hook or replacement serializer is needed.
        private sealed class OrderedReaction3521 : Reaction, IDictionary
        {
            private readonly System.Collections.Specialized.OrderedDictionary _json = new System.Collections.Specialized.OrderedDictionary();
            public OrderedReaction3521(JavaScriptSerializer ser, Reaction value)
            {
                var data = (Dictionary<string, object>)ser.DeserializeObject(ser.Serialize(value));
                var keys = new List<string>(data.Keys);
                keys.Sort(StringComparer.Ordinal);
                keys.Reverse();
                foreach (string key in keys) _json.Add(key, data[key]);
            }
            public object this[object key] { get { return _json[key]; } set { _json[key] = value; } }
            public ICollection Keys { get { return _json.Keys; } }
            public ICollection Values { get { return _json.Values; } }
            public int Count { get { return _json.Count; } }
            public bool IsReadOnly { get { return false; } }
            public bool IsFixedSize { get { return false; } }
            public bool IsSynchronized { get { return false; } }
            public object SyncRoot { get { return this; } }
            public void Add(object key, object value) { _json.Add(key, value); }
            public void Clear() { _json.Clear(); }
            public bool Contains(object key) { return _json.Contains(key); }
            public void Remove(object key) { _json.Remove(key); }
            public void CopyTo(Array array, int index) { _json.CopyTo(array, index); }
            public IDictionaryEnumerator GetEnumerator() { return _json.GetEnumerator(); }
            IEnumerator IEnumerable.GetEnumerator() { return GetEnumerator(); }
        }

        private static void TestReactionJsonOrder3521()
        {
            var ser = Flow.NewSerializer();
            var ordinary = new Reaction { Id = "order3521", Name = "Barra", MinScore = 80 };
            ordinary.Clicks.Add(new ReactionClick { X = 10, Y = 20 });
            ordinary.Clicks.Add(new ReactionClick { X = 30, Y = 40 });
            var reordered = new OrderedReaction3521(ser, ordinary);
            string first = ser.Serialize(ordinary), second = ser.Serialize(reordered);
            Assert(first != second, "a fixture não atingiu a fronteira: JSON textual igual");
            Equal(JsonCanon.OfText(ser, first), JsonCanon.OfText(ser, second), "a fixture alterou o contrato/valor em vez da ordem");
            var same = typeof(FlowsPage).GetMethod("Same", BindingFlags.Static | BindingFlags.NonPublic, null, new[] { typeof(Reaction), typeof(Reaction) }, null);
            var signature = typeof(ReactionEditor).GetMethod("Signature", BindingFlags.Static | BindingFlags.NonPublic);
            Assert((bool)same.Invoke(null, new object[] { ordinary, reordered }), "Fluxos recusou os mesmos valores em ordem diferente");
            Equal((string)signature.Invoke(null, new object[] { ordinary }), (string)signature.Invoke(null, new object[] { reordered }), "o editor inventou uma edição por causa da ordem das chaves");
            reordered["MinScore"] = ordinary.MinScore + 1;
            Assert(!(bool)same.Invoke(null, new object[] { ordinary, reordered }), "Fluxos perdeu mudança real no limiar");
            Assert((string)signature.Invoke(null, new object[] { ordinary }) != (string)signature.Invoke(null, new object[] { reordered }), "assinatura perdeu mudança real");
            reordered["MinScore"] = ordinary.MinScore;
            var clicks = (object[])reordered["Clicks"];
            Array.Reverse(clicks);
            Assert(!(bool)same.Invoke(null, new object[] { ordinary, reordered }), "Fluxos ignorou a ordem dos cliques");
        }

        private static void TestRestoreJsonBoundary3521()
        {
            var ser = Flow.NewSerializer();
            const string original = "{\"Name\":\"Teste\",\"Steps\":[{\"X\":1,\"Y\":2},{\"X\":3,\"Y\":4}]}";
            Equal(JsonCanon.OfText(ser, original), JsonCanon.OfText(ser, ReorderedJson3521(ser, original)), "ordem das chaves alterou conteúdo");
            foreach (var changed in new[] {
                original.Replace("\"X\":1", "\"X\":9"),
                original.Replace("\"Y\":2", "\"Z\":2"),
                "{\"Name\":\"Teste\",\"Steps\":[{\"X\":3,\"Y\":4},{\"X\":1,\"Y\":2}]}" })
                Assert(JsonCanon.OfText(ser, original) != JsonCanon.OfText(ser, changed), "comparação semântica escondeu corrupção de conteúdo");
        }
    }
}
