using System;
using System.Collections;
using System.Collections.Generic;
using System.Web.Script.Serialization;

// Null-safe reading of parsed JSON: any missing step gives null instead of throwing.
static class Json
{
    public static object Parse(string text)
    {
        return new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 200 }.DeserializeObject(text);
    }

    public static object Get(object node, params object[] path)
    {
        foreach (object step in path)
        {
            if (node == null) return null;
            string key = step as string;
            if (key != null)
            {
                IDictionary<string, object> d = node as IDictionary<string, object>;
                object v;
                if (d == null || !d.TryGetValue(key, out v)) return null;
                node = v;
            }
            else
            {
                IList l = node as IList; int i = (int)step;
                if (l == null || i < 0 || i >= l.Count) return null;
                node = l[i];
            }
        }
        return node;
    }

    public static string Str(object o) { return o == null ? "" : Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture); }

    public static double Num(object o)
    {
        if (o == null) return 0;
        try { return Convert.ToDouble(o, System.Globalization.CultureInfo.InvariantCulture); } catch { return 0; }
    }

    public static List<object> List(object o)
    {
        List<object> r = new List<object>();
        IList l = o as IList;
        if (l != null) foreach (object x in l) r.Add(x);
        return r;
    }

    public static string Serialize(object o) { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(o); }
}
