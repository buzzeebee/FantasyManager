using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Xml;

// Headlines from public NFL RSS feeds, matched to player names. Fetch never throws.
static class NewsService
{
    static readonly string[] Feeds =
    {
        "https://www.rotowire.com/rss/news.php?sport=NFL",
        "https://www.espn.com/espn/rss/nfl/news",
        "https://www.cbssports.com/rss/headlines/nfl/"
    };

    // Sponsored / betting-promo / shopping items are not news. Matched on headline words and on the link's path.
    static readonly string[] AdWords = { "promo code", "bonus code", "bonus bet", "bet365", "sportsbook", "free bet", "sign-up bonus", "signup bonus", "sign up bonus",
        "no-sweat", "no sweat bet", "parlay", "betmgm", "draftkings", "fanduel", "caesars", "fanatics", "underdog fantasy", "prizepicks", "dabble", "bet $", "bet and get",
        "odds boost", "best bets", "gambling", "sponsored", "advertisement", "% off", "coupon", "discount", "on sale", "gift guide", "shop now", "deal alert", "best deals", "black friday", "cyber monday" };
    static readonly string[] AdLinks = { "/betting", "/sponsored", "/promo", "/shop", "/deals", "/sportsbook", "/odds", "/partner" };
    public static bool IsAd(string title, string link)
    {
        string t = (title ?? "").ToLowerInvariant(), l = (link ?? "").ToLowerInvariant();
        foreach (string w in AdWords) if (t.Contains(w)) return true;
        foreach (string w in AdLinks) if (l.Contains(w)) return true;
        return false;
    }

    public static List<string> ParseRss(string xml)
    {
        List<string> titles = new List<string>();
        try
        {
            XmlReaderSettings rs = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            XmlDocument doc = new XmlDocument();
            using (XmlReader r = XmlReader.Create(new StringReader(xml), rs)) doc.Load(r);
            foreach (XmlNode n in doc.SelectNodes("//item"))
            {
                XmlNode ti = n.SelectSingleNode("title"), li = n.SelectSingleNode("link");
                if (ti != null && ti.InnerText.Trim() != "" && !IsAd(ti.InnerText, li == null ? null : li.InnerText)) titles.Add(ti.InnerText.Trim());
            }
        }
        catch { }
        return titles;
    }

    static string SafeUrl(string u)
    {
        u = (u ?? "").Trim();
        return u.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? u : null;
    }

    // Full items for the Home page: title, link, image, source, time (ms since 1970). Missing parts are null.
    public static List<Dictionary<string, object>> ParseItems(string xml, string source)
    {
        List<Dictionary<string, object>> items = new List<Dictionary<string, object>>();
        try
        {
            XmlReaderSettings rs = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            XmlDocument doc = new XmlDocument();
            using (XmlReader r = XmlReader.Create(new StringReader(xml), rs)) doc.Load(r);
            foreach (XmlNode n in doc.SelectNodes("//item"))
            {
                XmlNode title = n.SelectSingleNode("title");
                if (title == null || title.InnerText.Trim() == "") continue;
                XmlNode link = n.SelectSingleNode("link"), date = n.SelectSingleNode("pubDate");
                if (IsAd(title.InnerText, link == null ? null : link.InnerText)) continue;
                string img = null;
                foreach (XmlNode c in n.ChildNodes)
                {
                    if ((c.LocalName == "thumbnail" || c.LocalName == "content" || c.LocalName == "enclosure") && c.Attributes != null && c.Attributes["url"] != null)
                    {
                        XmlAttribute type = c.Attributes["type"];
                        if (type != null && type.Value.StartsWith("video")) continue;
                        img = SafeUrl(c.Attributes["url"].Value); if (img != null) break;
                    }
                }
                DateTime dt; object ms = null;
                if (date != null && DateTime.TryParse(date.InnerText, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out dt))
                    ms = (long)(dt - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
                Dictionary<string, object> d = new Dictionary<string, object>();
                d["title"] = title.InnerText.Trim(); d["link"] = link == null ? null : SafeUrl(link.InnerText);
                d["image"] = img; d["source"] = source; d["time"] = ms;
                items.Add(d);
            }
        }
        catch { }
        return items;
    }

    // Latest headlines for Home, newest first. Never throws; empty list when every feed fails.
    public static List<Dictionary<string, object>> Latest(int max)
    {
        List<Dictionary<string, object>> all = new List<Dictionary<string, object>>();
        ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
        string[][] feeds = { new[] { "https://www.espn.com/espn/rss/nfl/news", "ESPN" }, new[] { "https://www.cbssports.com/rss/headlines/nfl/", "CBS Sports" } };
        foreach (string[] f in feeds)
        {
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(f[0]);
                req.Timeout = 15000; req.UserAgent = "Mozilla/5.0";
                using (WebResponse resp = req.GetResponse())
                using (StreamReader rd = new StreamReader(resp.GetResponseStream()))
                    all.AddRange(ParseItems(rd.ReadToEnd(), f[1]));
            }
            catch { }
        }
        all.Sort(delegate (Dictionary<string, object> a, Dictionary<string, object> b)
        {
            long x = a["time"] == null ? 0 : (long)a["time"], y = b["time"] == null ? 0 : (long)b["time"];
            return y.CompareTo(x);
        });
        return all.Count > max ? all.GetRange(0, max) : all;
    }

    // ESPN's own per-player updates (practice reports, injuries, game notes), newest first. Never throws; empty when ESPN does not answer.
    // Only "Rotowire" items are player updates; the other items are general articles that merely mention the player.
    public static List<Dictionary<string, object>> PlayerUpdates(long id, int max)
    {
        List<Dictionary<string, object>> r = new List<Dictionary<string, object>>();
        try
        {
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create("https://site.api.espn.com/apis/fantasy/v2/games/ffl/news/players?playerId=" + id);
            req.Timeout = 15000; req.UserAgent = "Mozilla/5.0";
            string text;
            using (WebResponse resp = req.GetResponse())
            using (StreamReader rd = new StreamReader(resp.GetResponseStream())) text = rd.ReadToEnd();
            foreach (object it in Json.List(Json.Get(Json.Parse(text), "feed")))
            {
                if (Json.Str(Json.Get(it, "type")) != "Rotowire") continue;
                string head = Json.Str(Json.Get(it, "headline")).Trim();
                if (head == "") continue;
                DateTime dt; object ms = null;
                if (DateTime.TryParse(Json.Str(Json.Get(it, "published")), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out dt))
                    ms = (long)(dt - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
                Dictionary<string, object> d = new Dictionary<string, object>();
                d["headline"] = head; d["story"] = Json.Str(Json.Get(it, "story")).Trim(); d["time"] = ms;
                r.Add(d);
                if (r.Count >= max) break;
            }
        }
        catch { }
        return r;
    }

    // shortcut: matches on the headline only (not the summary); upgrade if too many players get no news.
    public static Dictionary<string, List<string>> Match(IList<string> names, IList<string> headlines, int maxPerPlayer)
    {
        Dictionary<string, List<string>> r = new Dictionary<string, List<string>>();
        foreach (string name in names)
        {
            List<string> hits = new List<string>();
            foreach (string h in headlines)
            {
                if (name != "" && h.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0) hits.Add(h);
                if (hits.Count >= maxPerPlayer) break;
            }
            r[name] = hits;
        }
        return r;
    }

    public static Dictionary<string, List<string>> Fetch(IList<string> names)
    {
        List<string> all = new List<string>();
        ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
        foreach (string url in Feeds)
        {
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Timeout = 15000; req.UserAgent = "Mozilla/5.0";
                using (WebResponse resp = req.GetResponse())
                using (StreamReader rd = new StreamReader(resp.GetResponseStream()))
                    all.AddRange(ParseRss(rd.ReadToEnd()));
            }
            catch { }
        }
        return Match(names, all, 2);
    }
}
