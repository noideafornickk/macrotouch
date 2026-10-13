using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Web.Script.Serialization;

namespace MacroTouch
{
    // JSON compared by its values, not by its text. JavaScriptSerializer
    // writes an object's keys in the order reflection hands its properties
    // over, and that order can change inside one run (the type's cache is
    // rebuilt after a garbage collection, and a property looked up by name
    // comes first): the same object serialized twice and compared as text
    // could look changed. A reaction's edit was then refused as "mudou durante
    // a edição" (seen in the 3.5.18 suite). Keys go in order; lists keep
    // theirs, because their order means something (priority, steps).
    internal static class JsonCanon
    {
        // `value`'s JSON with every object's keys in order.
        public static string Of(JavaScriptSerializer ser, object value)
        {
            return OfText(ser, ser.Serialize(value));
        }

        public static string OfText(JavaScriptSerializer ser, string json)
        {
            var result = new StringBuilder();
            Append(ser, ser.DeserializeObject(json), result);
            return result.ToString();
        }

        public static bool Same(JavaScriptSerializer ser, object a, object b)
        {
            return Of(ser, a) == Of(ser, b);
        }

        private static void Append(JavaScriptSerializer ser, object value, StringBuilder result)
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
                    result.Append(ser.Serialize(key)).Append(':');
                    Append(ser, map[key], result);
                }
                result.Append('}');
                return;
            }
            var list = value as IList;
            if (list != null)
            {
                result.Append('[');
                for (int i = 0; i < list.Count; i++)
                {
                    if (i > 0) result.Append(',');
                    Append(ser, list[i], result);
                }
                result.Append(']');
                return;
            }
            result.Append(ser.Serialize(value));
        }
    }
}
