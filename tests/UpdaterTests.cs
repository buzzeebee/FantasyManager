using System;
using System.IO;
using System.IO.Compression;
using System.Text;

// Logic tests for Updater: versions, what a release may point at, safe unpacking, replacing files and rolling back.
static class UpdaterTests
{
    static int fails;
    static void Eq(object want, object got, string name) { if (!object.Equals(want, got)) { fails++; Console.WriteLine("FAIL updater " + name + ": want <" + want + "> got <" + got + ">"); } }
    static bool Throws(Action a) { try { a(); return false; } catch (Exception) { return true; } }

    const string Good = "https://github.com/buzzeebee/FantasyManager/releases/download/v1.2.0/FantasyManager-v1.2.0.zip";

    public static int Run()
    {
        fails = 0;
        Versions(); Urls(); Paths(); Release(); Unpacking(); Replacing();
        return fails;
    }

    static void Versions()
    {
        Eq(true, Updater.IsNewer("v1.2.0", "1.0.0"), "v1.2.0 newer");
        Eq(true, Updater.IsNewer("1.10.0", "1.9.0"), "1.10 above 1.9");
        Eq(false, Updater.IsNewer("v1.0.0", "1.0.0"), "same version");
        Eq(false, Updater.IsNewer("1.0", "1.0.0"), "1.0 equals 1.0.0");
        Eq(false, Updater.IsNewer("0.9.9", "1.0.0"), "older");
        Eq(false, Updater.IsNewer("1.2.3-beta", "1.0.0"), "pre-release tag is not offered");
        Eq(false, Updater.IsNewer("latest", "1.0.0"), "text tag");
        Eq(false, Updater.IsNewer(null, "1.0.0"), "null tag");
    }

    static void Urls()
    {
        Eq(true, Updater.AssetUrlOk(Good), "good asset url");
        Eq(false, Updater.AssetUrlOk(Good.Replace("buzzeebee", "someone")), "other repo");
        Eq(false, Updater.AssetUrlOk(Good.Replace("https:", "http:")), "plain http");
        Eq(false, Updater.AssetUrlOk(Good.Replace("//github.com", "//github.com.evil.example")), "look-alike host");
        Eq(false, Updater.AssetUrlOk(Good.Replace("//github.com", "//github.com@evil.example")), "user-info trick");
        Eq(false, Updater.AssetUrlOk("https://github.com/buzzeebee/FantasyManager/archive/main.zip"), "not a release download");
        Eq(true, Updater.AssetNameOk("FantasyManager-v1.2.0.zip"), "good name");
        Eq(false, Updater.AssetNameOk("FantasyManager-v1.2.0.exe"), "exe name");
        Eq(false, Updater.AssetNameOk("evil-v1.2.0.zip"), "other name");
        Eq(false, Updater.AssetNameOk("FantasyManager-../x.zip"), "name with path");
    }

    static void Paths()
    {
        Eq("ui/app.js", Updater.SafeRelPath("ui/app.js"), "plain path");
        Eq("ui/app.js", Updater.SafeRelPath("ui\\app.js"), "backslash path");
        Eq("ui", Updater.SafeRelPath("ui/"), "folder entry");
        Eq(null, Updater.SafeRelPath("../evil.exe"), "dot dot");
        Eq(null, Updater.SafeRelPath("ui/../../evil.exe"), "nested dot dot");
        Eq(null, Updater.SafeRelPath("/abs/file"), "rooted");
        Eq(null, Updater.SafeRelPath("C:\\x\\y"), "drive");
        Eq(null, Updater.SafeRelPath("a//b"), "empty segment");
        Eq(null, Updater.SafeRelPath("x."), "trailing dot");
        Eq(null, Updater.SafeRelPath(""), "empty");
        Eq(true, Updater.EntryAllowed("FantasyAssistant.exe"), "exe allowed");
        Eq(false, Updater.EntryAllowed("evil.exe"), "other root exe");
        Eq(false, Updater.EntryAllowed("run.bat"), "root script");
        Eq(true, Updater.EntryAllowed("ui/pages/home.js"), "ui js");
        Eq(false, Updater.EntryAllowed("ui/run.bat"), "ui script");
        Eq(false, Updater.EntryAllowed("ui/x.dll"), "ui dll");
        Eq(true, Updater.EntryAllowed("ui/vendor/pixelfx/LICENSE"), "library licence file");
        Eq(false, Updater.EntryAllowed("ui/vendor/run"), "other extensionless file");
        Eq(false, Updater.EntryAllowed("other/x.js"), "other folder");
    }

    static void Release()
    {
        string json = "{\"tag_name\":\"v1.2.0\",\"draft\":false,\"prerelease\":false,\"body\":\"- Faster lineup\\r\\n- Fix\",\"html_url\":\"https://github.com/buzzeebee/FantasyManager/releases/tag/v1.2.0\"," +
            "\"assets\":[{\"name\":\"notes.txt\",\"browser_download_url\":\"https://github.com/buzzeebee/FantasyManager/releases/download/v1.2.0/notes.txt\",\"size\":10}," +
            "{\"name\":\"FantasyManager-v1.2.0.zip\",\"browser_download_url\":\"" + Good + "\",\"size\":4096}]}";
        ReleaseInfo r = Updater.ParseRelease(json);
        Eq("1.2.0", r == null ? null : r.Tag, "release tag");
        Eq("FantasyManager-v1.2.0.zip", r == null ? null : r.AssetName, "release asset");
        Eq(4096L, r == null ? 0L : r.AssetSize, "release size");
        Eq("- Faster lineup\n- Fix", r == null ? null : r.Notes, "release notes");
        Eq(true, r != null && r.PageUrl.EndsWith("v1.2.0"), "release page");
        Eq(null, Updater.ParseRelease(json.Replace("\"prerelease\":false", "\"prerelease\":true")), "pre-release skipped");
        Eq(null, Updater.ParseRelease(json.Replace("\"draft\":false", "\"draft\":true")), "draft skipped");
        Eq(null, Updater.ParseRelease("not json"), "bad json");
        ReleaseInfo bad = Updater.ParseRelease(json.Replace("buzzeebee/FantasyManager/releases/download/v1.2.0/FantasyManager", "evil/x/releases/download/v1.2.0/FantasyManager"));
        Eq("", bad == null ? "x" : bad.AssetUrl, "asset from another repo refused");
        ReleaseInfo big = Updater.ParseRelease(json.Replace("\"size\":4096", "\"size\":999999999"));
        Eq("", big == null ? "x" : big.AssetUrl, "oversized asset refused");
    }

    static string Temp(string name)
    {
        string d = Path.Combine(Path.GetTempPath(), "fa_upd_" + name + "_" + Guid.NewGuid().ToString("N").Substring(0, 6));
        Directory.CreateDirectory(d); return d;
    }
    static void MakeZip(string path, params string[] nameAndText)
    {
        using (ZipArchive z = ZipFile.Open(path, ZipArchiveMode.Create))
            for (int i = 0; i < nameAndText.Length; i += 2)
                using (StreamWriter w = new StreamWriter(z.CreateEntry(nameAndText[i]).Open(), new UTF8Encoding(false))) w.Write(nameAndText[i + 1]);
    }

    static void Unpacking()
    {
        string d = Temp("unpack"), zip = Path.Combine(d, "a.zip"), st = Path.Combine(d, "st");
        MakeZip(zip, "FantasyAssistant.exe", "new", "ui/index.html", "<html>", "ui/pages/home.js", "x");
        Updater.Unpack(zip, st);
        Eq("new", File.ReadAllText(Path.Combine(st, "FantasyAssistant.exe")), "unpacked exe");
        Eq(true, File.Exists(Path.Combine(st, "ui", "pages", "home.js")), "unpacked nested file");
        MakeZip(zip + "1", "FantasyAssistant.exe", "new", "../evil.exe", "x");
        Eq(true, Throws(delegate { Updater.Unpack(zip + "1", st); }), "dot dot entry refused");
        MakeZip(zip + "2", "FantasyAssistant.exe", "new", "ui/run.bat", "x");
        Eq(true, Throws(delegate { Updater.Unpack(zip + "2", st); }), "script entry refused");
        MakeZip(zip + "3", "ui/index.html", "<html>");
        Eq(true, Throws(delegate { Updater.Unpack(zip + "3", st); }), "zip without exe refused");
        MakeZip(zip + "4", "FantasyAssistant.exe", "new", "evil.exe", "x");
        Eq(true, Throws(delegate { Updater.Unpack(zip + "4", st); }), "extra root exe refused");
        try { Directory.Delete(d, true); } catch (Exception) { }
    }

    static void Replacing()
    {
        string d = Temp("apply"), app = Path.Combine(d, "app"), st = Path.Combine(app, Updater.StagingName), zip = Path.Combine(d, "u.zip");
        Directory.CreateDirectory(Path.Combine(app, "ui"));
        File.WriteAllText(Path.Combine(app, "FantasyAssistant.exe"), "old");
        File.WriteAllText(Path.Combine(app, "Microsoft.Web.WebView2.Core.dll"), "olddll");
        File.WriteAllText(Path.Combine(app, "ui", "index.html"), "oldhtml");
        File.WriteAllText(Path.Combine(app, "ui", "only-old.js"), "gone");
        MakeZip(zip, "FantasyAssistant.exe", "new", "Microsoft.Web.WebView2.Core.dll", "newdll", "ui/index.html", "newhtml");
        Updater.Unpack(zip, st);
        Updater.Apply(st, app);
        Eq("new", File.ReadAllText(Path.Combine(app, "FantasyAssistant.exe")), "exe replaced");
        Eq("newhtml", File.ReadAllText(Path.Combine(app, "ui", "index.html")), "ui replaced");
        Eq(false, File.Exists(Path.Combine(app, "ui", "only-old.js")), "removed file is gone");
        Eq("old", File.ReadAllText(Path.Combine(app, Updater.BackupName, "FantasyAssistant.exe")), "old exe kept");
        Eq("oldhtml", File.ReadAllText(Path.Combine(app, Updater.BackupName, "ui", "index.html")), "old ui kept");

        // second update fails on a locked file: everything must be back as it was
        int tries = Updater.MoveTries; Updater.MoveTries = 1;
        string st2 = Path.Combine(app, "stage2"), zip2 = Path.Combine(d, "u2.zip");
        MakeZip(zip2, "FantasyAssistant.exe", "newer", "Microsoft.Web.WebView2.Core.dll", "newerdll", "ui/index.html", "newerhtml");
        Updater.Unpack(zip2, st2);
        using (FileStream lockIt = new FileStream(Path.Combine(app, "Microsoft.Web.WebView2.Core.dll"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Eq(true, Throws(delegate { Updater.Apply(st2, app); }), "locked file makes the update fail");
        }
        Updater.MoveTries = tries;
        Eq("new", File.ReadAllText(Path.Combine(app, "FantasyAssistant.exe")), "exe rolled back");
        Eq("newdll", File.ReadAllText(Path.Combine(app, "Microsoft.Web.WebView2.Core.dll")), "locked dll untouched");
        Eq("newhtml", File.ReadAllText(Path.Combine(app, "ui", "index.html")), "ui rolled back");
        try { Directory.Delete(d, true); } catch (Exception) { }
    }
}
