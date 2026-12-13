using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

// In-app updates from this project's public GitHub releases.
// Check: GET the latest release, compare its tag with Current. Download: the release's zip, from github.com only.
// Install: unpack into <app>\update-staging (every entry checked first), then the staged copy of the app replaces the files after this
// one has exited (Apply), keeping the old files in <app>\previous-version and putting them back if anything fails.
class ReleaseInfo
{
    public string Tag = "", Notes = "", PageUrl = "", AssetName = "", AssetUrl = "";
    public long AssetSize;
}

static class Updater
{
    public const string Repo = "buzzeebee/FantasyManager";
    public const string Current = "1.0.0";                 // bump this, build, then run package.ps1 for a release
    public const string StagingName = "update-staging", BackupName = "previous-version";
    const long MaxZip = 100L * 1024 * 1024, MaxUnpacked = 300L * 1024 * 1024, MaxJson = 1024 * 1024;
    public static int MoveTries = 10;                      // tests lower this

    static readonly string[] RootFiles = { "FantasyAssistant.exe", "Microsoft.Web.WebView2.Core.dll", "Microsoft.Web.WebView2.WinForms.dll", "WebView2Loader.dll", "logo.ico", "README.md", "LICENSE" };
    static readonly string[] UiExt = { ".js", ".css", ".html", ".png", ".jpg", ".jpeg", ".webp", ".svg", ".ico", ".json", ".txt", ".md", ".woff", ".woff2", ".mp3", ".wav", ".ogg" };

    // ------------------------------------------------------------ versions
    static bool Parts(string s, out int[] p)
    {
        p = null; if (s == null) return false;
        s = s.Trim(); if (s.StartsWith("v") || s.StartsWith("V")) s = s.Substring(1);
        if (!Regex.IsMatch(s, @"^\d{1,4}(\.\d{1,4}){1,3}$")) return false;      // 1.2 .. 1.2.3.4; anything like 1.2.3-beta is not a release
        string[] t = s.Split('.'); p = new int[4];
        for (int i = 0; i < t.Length; i++) p[i] = int.Parse(t[i]);
        return true;
    }
    public static bool IsNewer(string tag, string current)
    {
        int[] a, b;
        if (!Parts(tag, out a) || !Parts(current, out b)) return false;
        for (int i = 0; i < 4; i++) if (a[i] != b[i]) return a[i] > b[i];
        return false;
    }

    // ------------------------------------------------------------ what a release may point at
    public static bool AssetNameOk(string name) { return name != null && Regex.IsMatch(name, @"^FantasyManager-v?\d[0-9A-Za-z.\-]*\.zip$"); }
    public static bool AssetUrlOk(string url)
    {
        Uri u;
        if (!Uri.TryCreate(url, UriKind.Absolute, out u)) return false;
        return u.Scheme == Uri.UriSchemeHttps && u.Host == "github.com" && u.Port == 443 && string.IsNullOrEmpty(u.UserInfo) &&
            u.AbsolutePath.StartsWith("/" + Repo + "/releases/download/", StringComparison.OrdinalIgnoreCase);
    }

    // null for a draft, a pre-release, an unreadable tag; AssetUrl stays "" when the release has no acceptable zip
    public static ReleaseInfo ParseRelease(string json)
    {
        object d; try { d = Json.Parse(json); } catch (Exception) { return null; }
        if (d == null) return null;
        object draft = Json.Get(d, "draft"), pre = Json.Get(d, "prerelease");
        if ((draft is bool && (bool)draft) || (pre is bool && (bool)pre)) return null;
        string tag = Json.Str(Json.Get(d, "tag_name")); int[] p;
        if (!Parts(tag, out p)) return null;
        ReleaseInfo r = new ReleaseInfo { Tag = tag.TrimStart('v', 'V') };
        r.Notes = Json.Str(Json.Get(d, "body")).Replace("\r\n", "\n").Trim();
        if (r.Notes.Length > 6000) r.Notes = r.Notes.Substring(0, 6000) + "\n…";
        string page = Json.Str(Json.Get(d, "html_url"));
        if (page.StartsWith("https://github.com/" + Repo + "/", StringComparison.OrdinalIgnoreCase)) r.PageUrl = page;
        IEnumerable assets = Json.Get(d, "assets") as IEnumerable;
        if (assets != null && !(assets is string))
            foreach (object a in assets)
            {
                string name = Json.Str(Json.Get(a, "name")), url = Json.Str(Json.Get(a, "browser_download_url")); long size = (long)Json.Num(Json.Get(a, "size"));
                if (AssetNameOk(name) && AssetUrlOk(url) && size > 0 && size <= MaxZip) { r.AssetName = name; r.AssetUrl = url; r.AssetSize = size; break; }
            }
        return r;
    }

    // ------------------------------------------------------------ network
    static string ReadCapped(Stream s, long max)
    {
        using (MemoryStream m = new MemoryStream())
        {
            byte[] buf = new byte[8192]; int n;
            while ((n = s.Read(buf, 0, buf.Length)) > 0) { m.Write(buf, 0, n); if (m.Length > max) throw new IOException("Answer too large."); }
            return Encoding.UTF8.GetString(m.ToArray());
        }
    }

    // The newest release, or null when the repository has none yet.
    public static ReleaseInfo FetchLatest()
    {
        ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
        HttpWebRequest r = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/" + Repo + "/releases/latest");
        r.Timeout = 15000; r.ReadWriteTimeout = 15000; r.UserAgent = "FantasyManager-Updater"; r.Accept = "application/vnd.github+json"; r.AllowAutoRedirect = false;
        try
        {
            using (HttpWebResponse resp = (HttpWebResponse)r.GetResponse())
            using (Stream s = resp.GetResponseStream()) return ParseRelease(ReadCapped(s, MaxJson));
        }
        catch (WebException e)
        {
            HttpWebResponse hr = e.Response as HttpWebResponse;
            if (hr != null && hr.StatusCode == HttpStatusCode.NotFound) return null;
            throw;
        }
    }

    // Saves the release's zip. GitHub sends release files through its own download host, so redirects are followed, but only to GitHub hosts.
    public static void Download(ReleaseInfo rel, string zipPath)
    {
        if (rel == null || !AssetUrlOk(rel.AssetUrl) || !AssetNameOk(rel.AssetName)) throw new IOException("The release has no installable file.");
        ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
        HttpWebRequest r = (HttpWebRequest)WebRequest.Create(rel.AssetUrl);
        r.Timeout = 30000; r.ReadWriteTimeout = 30000; r.UserAgent = "FantasyManager-Updater"; r.Accept = "application/octet-stream"; r.MaximumAutomaticRedirections = 5;
        using (HttpWebResponse resp = (HttpWebResponse)r.GetResponse())
        {
            Uri fin = resp.ResponseUri;
            if (fin.Scheme != Uri.UriSchemeHttps || !(fin.Host == "github.com" || fin.Host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase)))
                throw new IOException("The download came from an unexpected address.");
            if (resp.ContentLength > MaxZip) throw new IOException("The download is too large.");
            long total = 0;
            using (Stream s = resp.GetResponseStream())
            using (FileStream f = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                byte[] buf = new byte[65536]; int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0) { total += n; if (total > MaxZip) throw new IOException("The download is too large."); f.Write(buf, 0, n); }
            }
            if (rel.AssetSize > 0 && total != rel.AssetSize) throw new IOException("The download is incomplete.");
        }
    }

    // ------------------------------------------------------------ unpacking (every entry checked before it is written)
    // Forward-slash relative path, or null when the name could leave the folder or is not a plain name.
    public static string SafeRelPath(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        string n = name.Replace('\\', '/');
        if (n.StartsWith("/") || n.IndexOf(':') >= 0) return null;
        string[] parts = n.Split('/'); List<string> keep = new List<string>();
        char[] bad = Path.GetInvalidFileNameChars();
        for (int i = 0; i < parts.Length; i++)
        {
            string s = parts[i];
            if (s.Length == 0) { if (i == parts.Length - 1) continue; return null; }
            if (s == "." || s == ".." || s.EndsWith(".") || s.EndsWith(" ") || s.IndexOfAny(bad) >= 0) return null;
            keep.Add(s);
        }
        return keep.Count == 0 ? null : string.Join("/", keep.ToArray());
    }
    public static bool EntryAllowed(string rel)
    {
        if (rel.IndexOf('/') < 0) return Array.Exists(RootFiles, delegate (string f) { return string.Equals(f, rel, StringComparison.OrdinalIgnoreCase); });
        if (!rel.StartsWith("ui/", StringComparison.OrdinalIgnoreCase)) return false;
        if (string.Equals(Path.GetFileName(rel), "LICENSE", StringComparison.Ordinal)) return true;        // licence files of bundled libraries have no extension
        return Array.Exists(UiExt, delegate (string x) { return string.Equals(x, Path.GetExtension(rel), StringComparison.OrdinalIgnoreCase); });
    }

    public static void Unpack(string zipPath, string stagingDir)
    {
        if (Directory.Exists(stagingDir)) Directory.Delete(stagingDir, true);
        Directory.CreateDirectory(stagingDir);
        bool exe = false; long all = 0;
        using (ZipArchive z = ZipFile.OpenRead(zipPath))
        {
            foreach (ZipArchiveEntry e in z.Entries)
            {
                string rel = SafeRelPath(e.FullName);
                if (rel == null) throw new IOException("The update has an unsafe file name.");
                if (e.FullName.EndsWith("/") || e.FullName.EndsWith("\\")) continue;       // a folder entry
                if (!EntryAllowed(rel)) throw new IOException("The update has a file that is not allowed: " + rel);
                all += e.Length; if (all > MaxUnpacked) throw new IOException("The update is too large.");
                if (string.Equals(rel, "FantasyAssistant.exe", StringComparison.OrdinalIgnoreCase)) exe = true;
                string dest = Path.Combine(stagingDir, rel.Replace('/', '\\'));
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                long written = 0;
                using (Stream s = e.Open())
                using (FileStream f = new FileStream(dest, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    byte[] buf = new byte[65536]; int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0) { written += n; if (written > e.Length) throw new IOException("The update is damaged."); f.Write(buf, 0, n); }
                }
            }
        }
        if (!exe) throw new IOException("The update has no FantasyAssistant.exe.");
    }

    // ------------------------------------------------------------ replacing the files (runs in the staged copy, after the app has exited)
    class Step { public string Name; public bool IsDir, HadOld, BackedUp, Installed; }

    static void Retry(Action a)
    {
        for (int i = 1; ; i++)
        {
            try { a(); return; }
            catch (IOException) { if (i >= MoveTries) throw; System.Threading.Thread.Sleep(500); }
            catch (UnauthorizedAccessException) { if (i >= MoveTries) throw; System.Threading.Thread.Sleep(500); }
        }
    }
    static void Put(string src, string dst, bool dir) { if (dir) Directory.Move(src, dst); else File.Copy(src, dst, false); }
    static void Remove(string p, bool dir) { if (dir) { if (Directory.Exists(p)) Directory.Delete(p, true); } else if (File.Exists(p)) File.Delete(p); }

    // Every top-level item in stagingDir replaces the same item in appDir. The replaced items go to appDir\previous-version.
    // Any failure puts everything back and rethrows.
    public static void Apply(string stagingDir, string appDir)
    {
        string backup = Path.Combine(appDir, BackupName);
        Retry(delegate { if (Directory.Exists(backup)) Directory.Delete(backup, true); });
        Directory.CreateDirectory(backup);
        List<Step> done = new List<Step>();
        try
        {
            foreach (string src in Directory.GetFileSystemEntries(stagingDir))
            {
                Step st = new Step { Name = Path.GetFileName(src), IsDir = Directory.Exists(src) };
                string dst = Path.Combine(appDir, st.Name), bak = Path.Combine(backup, st.Name);
                st.HadOld = st.IsDir ? Directory.Exists(dst) : File.Exists(dst);
                done.Add(st);
                string d = dst, b = bak, s2 = src; bool dir = st.IsDir;
                if (st.HadOld) { Retry(delegate { Put2(d, b, dir); }); st.BackedUp = true; }
                Retry(delegate { Put(s2, d, dir); }); st.Installed = true;
            }
        }
        catch (Exception)
        {
            for (int i = done.Count - 1; i >= 0; i--)
            {
                Step st = done[i]; string dst = Path.Combine(appDir, st.Name), bak = Path.Combine(backup, st.Name);
                if (st.Installed) { try { Remove(dst, st.IsDir); } catch (Exception) { } }      // only what we put there, never the original
                if (st.BackedUp) { try { Put2(bak, dst, st.IsDir); } catch (Exception) { } }
            }
            throw;
        }
    }
    // old item out of the way: a rename for both files and folders
    static void Put2(string src, string dst, bool dir) { if (dir) Directory.Move(src, dst); else File.Move(src, dst); }
}
