using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

// Hosts the page in ui\ (served as https://app.local/). C# reads ESPN and posts one JSON snapshot to the page;
// the page sends validated commands back. No cookies or keys ever go to the page.
partial class MainForm : Form
{
    readonly WebView2 wv = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(14, 15, 18) };
    AppSettings cur;
    Dictionary<string, object> snapshot;
    string lastError, lastErrorKind, proJson;
    int snapWeek;
    readonly NotifyIcon tray = new NotifyIcon { Visible = true, Text = "Fantasy Manager" };
    Dictionary<string, object> wxCache; int wxWeek; DateTime wxAt;
    long fetchedAtMs;
    bool loading;
    readonly LivePoller live;

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);

    // Dark title bar and caption colour (Windows 10 20H1+/11; silently ignored where unsupported).
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            int on = 1, cap = 14 | (15 << 8) | (18 << 16), txt = 230 | (232 << 8) | (235 << 16);
            DwmSetWindowAttribute(Handle, 20, ref on, 4);
            DwmSetWindowAttribute(Handle, 35, ref cap, 4);
            DwmSetWindowAttribute(Handle, 36, ref txt, 4);
        }
        catch { }
    }

    public MainForm()
    {
        Text = "Fantasy Manager"; BackColor = Color.FromArgb(14, 15, 18);
        Text = "Fantasy Manager"; Size = new Size(1280, 820); MinimumSize = new Size(900, 600); StartPosition = FormStartPosition.CenterScreen;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        Controls.Add(wv);
        cur = AppSettings.Load(AppSettings.DefaultPath);
        live = new LivePoller(
            delegate { Dictionary<string, object> snap = snapshot; return snap == null ? null : Live.StartersFrom(snap["roster"]); },
            delegate { return cur; }, delegate { return proJson; }, delegate { return fetchedAtMs; }, Post);
        Shown += delegate { InitWeb(); live.Start(); };
        try { tray.Icon = Icon; } catch { }
        FormClosing += delegate { live.Stop(); tray.Visible = false; tray.Dispose(); };
        // Keep the data (and the bell) fresh while the app stays open.
        System.Windows.Forms.Timer auto = new System.Windows.Forms.Timer { Interval = 15 * 60 * 1000 };
        auto.Tick += delegate { if (cur.MissingMessage() == null && wv.CoreWebView2 != null) Reload(); TiersAuto(); };
        auto.Start();
    }

    async void InitWeb()
    {
        try
        {
            wv.CreationProperties = new CoreWebView2CreationProperties { UserDataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FantasyAssistant", "webview"), AdditionalBrowserArguments = "--autoplay-policy=no-user-gesture-required" };
            await wv.EnsureCoreWebView2Async(null);
            CoreWebView2 core = wv.CoreWebView2;
            string ui = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ui");
            if (!Directory.Exists(ui)) { MessageBox.Show("The ui folder is missing next to the app:\n" + ui); Close(); return; }
            core.SetVirtualHostNameToFolderMapping("app.local", ui, CoreWebView2HostResourceAccessKind.Allow);
            // Lock the page down: it is our own UI, not a browser.
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.NavigationStarting += delegate (object s, CoreWebView2NavigationStartingEventArgs e) { if (!e.Uri.StartsWith("https://app.local/", StringComparison.OrdinalIgnoreCase)) e.Cancel = true; };
            core.NewWindowRequested += delegate (object s, CoreWebView2NewWindowRequestedEventArgs e) { e.Handled = true; };
            core.WebMessageReceived += OnMessage;
            core.Navigate("https://app.local/index.html");
        }
        catch (Exception e) { MessageBox.Show("The app window could not start (" + e.GetType().Name + "). Is Microsoft Edge WebView2 installed?"); Close(); }
    }

    // ---------------------------------------------------------------- to the page
    void Ui(Action a) { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); }

    void Post(Dictionary<string, object> message)
    {
        string json = Json.Serialize(message);
        Ui(() => { if (wv.CoreWebView2 != null) wv.CoreWebView2.PostWebMessageAsJson(json); });
    }

    Dictionary<string, object> Status()
    {
        return new Dictionary<string, object>
        {
            { "signedIn", cur.EspnS2 != "" && cur.Swid != "" }, { "leagueSet", cur.LeagueId != 0 && cur.TeamId != 0 },
            { "leagueId", cur.LeagueId }, { "teamId", cur.TeamId }, { "year", cur.Year }, { "version", Updater.Current },
            { "loading", loading }, { "error", lastError }, { "errorKind", lastErrorKind }, { "fetchedAt", fetchedAtMs == 0 ? null : (object)fetchedAtMs }
        };
    }

    void PostState()
    {
        Post(new Dictionary<string, object> { { "type", "state" }, { "status", Status() }, { "snapshot", snapshot }, { "gamePopups", cur.GamePopupsForPage() } });
    }

    void Toast(string level, string text) { Post(new Dictionary<string, object> { { "type", "toast" }, { "level", level }, { "text", text } }); }

    // This week's forecast per NFL team (kickoff weather at the home stadium), cached 3 hours. Domes carry no numbers.
    void WeatherForPage(Command c)
    {
        int week = snapWeek, year = cur.Year;
        if (week <= 0) { Respond(c, false, null, "League data is not loaded yet."); return; }
        if (wxCache != null && wxWeek == week && (DateTime.UtcNow - wxAt).TotalHours < 3) { Respond(c, true, wxCache, null); return; }
        ThreadPool.QueueUserWorkItem(delegate
        {
            Dictionary<string, object> map = new Dictionary<string, object>();
            try
            {
                foreach (Game g in WeatherService.FetchGames(year, week))
                {
                    WeatherInfo w = WeatherService.FetchFor(g);
                    if (w == null) continue;
                    Dictionary<string, object> e = new Dictionary<string, object> { { "dome", w.Dome }, { "temp", w.TempF }, { "wind", w.WindMph }, { "precip", w.PrecipPct } };
                    map[g.Home] = e; map[g.Away] = e;
                }
            }
            catch (Exception) { }
            Ui(() =>
            {
                if (map.Count > 0) { wxCache = map; wxWeek = week; wxAt = DateTime.UtcNow; }
                Respond(c, true, map, null);
            });
        });
    }

    // ---------------------------------------------------------------- updates from GitHub releases
    ReleaseInfo newest;        // the release the last check found (the page never supplies a URL: install uses only this)

    void UpdateCheck(Command c)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            ReleaseInfo r = null; string err = null;
            try { r = Updater.FetchLatest(); } catch (Exception) { err = "Could not reach GitHub to look for updates."; }
            bool newer = r != null && Updater.IsNewer(r.Tag, Updater.Current);
            if (newer && r.AssetUrl == "") { newer = false; err = "The newest release has no installable file."; }
            Ui(() =>
            {
                newest = newer ? r : null;
                Dictionary<string, object> d = new Dictionary<string, object> { { "current", Updater.Current }, { "available", newer }, { "error", err } };
                if (newer) { d["version"] = r.Tag; d["notes"] = r.Notes; d["page"] = r.PageUrl; d["size"] = r.AssetSize; }
                Respond(c, true, d, null);
            });
        });
    }

    void UpdateInstall(Command c)
    {
        ReleaseInfo r = newest;
        if (r == null) { Respond(c, false, null, "Check for updates first."); return; }
        ThreadPool.QueueUserWorkItem(delegate
        {
            string app = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'), staging = Path.Combine(app, Updater.StagingName), zip = staging + ".zip", err = null;
            try { Updater.Download(r, zip); Updater.Unpack(zip, staging); }
            catch (Exception e) { err = e is UnauthorizedAccessException ? "The app folder is read-only, so it cannot update itself here." : e.Message; try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch (Exception) { } }
            try { if (File.Exists(zip)) File.Delete(zip); } catch (Exception) { }
            Ui(() =>
            {
                if (err != null) { Respond(c, false, null, err); return; }
                try
                {
                    Process.Start(new ProcessStartInfo(Path.Combine(staging, "FantasyAssistant.exe"), "--apply-update " + Process.GetCurrentProcess().Id) { WorkingDirectory = staging, UseShellExecute = false });
                }
                catch (Exception) { Respond(c, false, null, "Could not start the installer."); return; }
                Respond(c, true, null, null);
                Application.Exit();
            });
        });
    }

    void Respond(Command c, bool ok, object data, string error)
    {
        Post(new Dictionary<string, object> { { "type", "response" }, { "reqId", c.ReqId }, { "ok", ok }, { "data", data }, { "error", error } });
    }

    // ---------------------------------------------------------------- from the page
    void OnMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!e.Source.StartsWith("https://app.local/", StringComparison.OrdinalIgnoreCase)) return; // only our own page may command the app
        Command c = null;
        try { c = Commands.Parse(e.WebMessageAsJson); } catch { }
        if (c == null) return;
        switch (c.Name)
        {
            case "ready": if (Program.JustUpdated) { Program.JustUpdated = false; Toast("ok", "Updated to version " + Updater.Current + "."); } PostState(); live.Resend(); if (snapshot == null && !loading && cur.MissingMessage() == null) Reload(); break;
            case "refresh": Reload(); break;
            case "signin": SignIn(); break;
            case "signout": SignOut(); break;
            case "saveSettings": SaveSettings(c); break;
            case "gameExtra": live.RequestExtra(c.Text); break;
            case "setGamePopup": cur.SetGamePopup(c.Text, c.Manual, DateTime.Now); cur.Save(AppSettings.DefaultPath); PostState(); break;
            case "openLink": try { Process.Start(c.Text); } catch { Toast("error", "Could not open that link."); } break;
            case "search": case "freeAgents": PlayerQuery(c); break;
            case "playerCard": PlayerQuery(c); break;
            case "getPack": GetPack(c); break;
            case "copyPack": CopyPack(c); break;
            case "markRead": MarkNotesRead(); break;
            case "fxLog": WatchLog(c.Text); break;
            case "notify": try { tray.ShowBalloonTip(15000, "Fantasy Manager", c.Text.Replace("\r", " ").Replace("\n", " "), ToolTipIcon.Warning); } catch { } break;
            case "weather": WeatherForPage(c); break;
            case "checkUpdate": UpdateCheck(c); break;
            case "installUpdate": UpdateInstall(c); break;
            case "previewLineup": PreviewLineup(c); break;
            case "setLineup": SetLineup(c); break;
            case "tiersView": TiersView(c); break;
            case "tiersRefresh": TiersRefresh(c); break;
            case "tiersSeen": TS.ClearChips(c.Mode); Respond(c, true, null, null); break;
            default: Respond(c, false, null, "That feature is not available yet."); break; // playerCard, copyPack: later stages
        }
    }

    // ---------------------------------------------------------------- bell: changes to your own players
    static string NotesPath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FantasyAssistant", "roster-state.json"); } }

    static long NowMs() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds; }

    List<object> UpdateNotes(Dictionary<string, object> snap)
    {
        List<object> notes = new List<object>();
        try
        {
            string old = File.Exists(NotesPath) ? File.ReadAllText(NotesPath) : null;
            string state = Notifier.Update(old, snap, NowMs(), out notes);
            Directory.CreateDirectory(Path.GetDirectoryName(NotesPath));
            File.WriteAllText(NotesPath, state);
        }
        catch (Exception) { } // notifications are optional: never block the data
        return notes;
    }

    void MarkNotesRead()
    {
        try
        {
            if (!File.Exists(NotesPath) || snapshot == null) return;
            string state = Notifier.MarkRead(File.ReadAllText(NotesPath));
            File.WriteAllText(NotesPath, state);
            snapshot["notifications"] = Json.List(Json.Get(Json.Parse(state), "notes"));
            PostState();
        }
        catch (Exception) { }
    }

    // Lineup Helper: build the text to paste into Claude (also saved to the briefs folder). No Claude API is used.
    string lastPack;
    // Live watch log: what the page saw and whether celebrations fired, so a real game can be checked afterwards. Capped at ~1 MB (older half dropped).
    static readonly object watchLock = new object();
    static void WatchLog(string text)
    {
        try
        {
            string path = Path.Combine(Path.GetDirectoryName(AppSettings.DefaultPath), "live-watch.log");
            lock (watchLock)
            {
                FileInfo fi = new FileInfo(path);
                if (fi.Exists && fi.Length > 1000000) { string[] all = File.ReadAllLines(path); File.WriteAllLines(path, all, System.Text.Encoding.UTF8); string[] half = new string[all.Length / 2]; Array.Copy(all, all.Length - half.Length, half, 0, half.Length); File.WriteAllLines(path, half, System.Text.Encoding.UTF8); }
                File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + text.Replace("\r", " ").Replace("\n", " ") + "\r\n", System.Text.Encoding.UTF8);
            }
        }
        catch (Exception) { }
    }

    void GetPack(Command c)
    {
        if (snapshot == null) { Respond(c, false, null, "League data is not loaded yet."); return; }
        AppSettings s = cur; Dictionary<string, object> snap = snapshot;
        ThreadPool.QueueUserWorkItem(delegate
        {
            string text = null, err = null;
            try { text = Briefing.Run(s, delegate (string step) { Post(new Dictionary<string, object> { { "type", "progress" }, { "text", step } }); }, Briefing.DefaultDir, Packet.Extras(snap) + (string.IsNullOrEmpty(c.Text) ? "" : "\n" + c.Text + "\n")); }
            catch (BriefException ex) { err = ex.Message; }
            catch (Exception ex) { err = "Could not build the data pack (" + ex.GetType().Name + ")."; }
            Ui(delegate { if (text != null) lastPack = text; Respond(c, err == null, text == null ? null : (object)new Dictionary<string, object> { { "text", text }, { "folder", Briefing.DefaultDir } }, err); });
        });
    }

    void CopyPack(Command c)
    {
        if (lastPack == null) { Respond(c, false, null, "Get your data first."); return; }
        try { Clipboard.SetText(lastPack); Respond(c, true, null, null); }
        catch (Exception) { Respond(c, false, null, "Windows would not let the app use the clipboard. Select the text and copy it by hand."); }
    }

    // ---------------------------------------------------------------- lineup changes (the only ESPN write)
    static List<Dictionary<string, object>> RosterOf(Dictionary<string, object> snap)
    {
        List<Dictionary<string, object>> r = new List<Dictionary<string, object>>();
        foreach (object o in (List<object>)snap["roster"]) r.Add((Dictionary<string, object>)o);
        return r;
    }

    static object SwapsData(List<Swap> swaps)
    {
        List<object> list = new List<object>(), want = new List<object>();
        foreach (Swap s in swaps)
        {
            list.Add(new Dictionary<string, object> { { "name", s.Name }, { "from", s.FromSlot }, { "to", s.ToSlot } });
            want.Add(new Dictionary<string, object> { { "id", s.PlayerId }, { "slot", s.ToSlot } });
        }
        return new Dictionary<string, object> { { "swaps", list }, { "want", want } };
    }

    // Reads a pasted Claude reply and says what would change. No network, nothing is sent to ESPN.
    void PreviewLineup(Command c)
    {
        if (snapshot == null) { Respond(c, false, null, "League data is not loaded yet."); return; }
        string err; List<Dictionary<string, object>> roster = RosterOf(snapshot);
        Dictionary<long, string> want = Lineup.ParseBlock(c.Text, roster, out err);
        List<Swap> swaps = want == null ? null : Lineup.Plan(roster, want, out err);
        if (swaps == null) { Respond(c, false, null, err); return; }
        Respond(c, true, SwapsData(swaps), null);
    }

    void SetLineup(Command c)
    {
        if (snapshot == null || loading) { Respond(c, false, null, "League data is still loading. Try again in a moment."); return; }
        string err; List<Swap> swaps = Lineup.Plan(RosterOf(snapshot), c.Want, out err); // always re-checked against the roster the app holds, never the page's idea of it
        if (swaps == null) { Respond(c, false, null, err); return; }
        if (swaps.Count == 0) { Respond(c, false, null, "Nothing to change: those players are already in those slots."); return; }
        AppSettings s = cur; string pj = proJson; string body = Lineup.Body(s.TeamId, s.Swid, snapWeek, swaps);
        Dictionary<long, string> done = new Dictionary<long, string>(); foreach (Swap w in swaps) done[w.PlayerId] = w.ToSlot;
        ThreadPool.QueueUserWorkItem(delegate
        {
            bool verified = false; string e2 = null;
            try
            {
                EspnClient.SetLineup(s, body);
                // ESPN's read side can lag a moment behind a write (seen in the live test), so look a few times before giving up.
                for (int attempt = 0; attempt < 4 && !verified; attempt++)
                {
                    if (attempt > 0) Thread.Sleep(1500);
                    Dictionary<string, object> fresh = Snapshot.Build(EspnClient.GetLeagueRaw(s), pj, s.TeamId);
                    verified = Lineup.Verify(RosterOf(fresh), done);
                }
                if (!verified) e2 = "ESPN accepted the request, but your lineup does not show the change. Check it on ESPN before trying again.";
            }
            catch (BriefException ex) { e2 = ex.Message; }
            catch (Exception) { e2 = "Something went wrong talking to ESPN. Check your lineup on ESPN before trying again."; }
            Ui(delegate { Respond(c, verified, new Dictionary<string, object> { { "verified", verified } }, e2); Reload(); });
        });
    }

    void PlayerQuery(Command c)
    {
        if (snapshot == null || proJson == null) { Respond(c, false, null, "League data is not loaded yet."); return; }
        AppSettings s = cur; string pj = proJson; int week = snapWeek;
        ThreadPool.QueueUserWorkItem(delegate
        {
            object data = null; string err = null;
            try
            {
                if (c.Name == "playerCard")
                {
                    Dictionary<string, object> card = Snapshot.PlayerCard(EspnClient.GetPlayerCardRaw(s, c.Id), week, ProInfo.Parse(pj).WithSeason(s.Year));
                    card["news"] = NewsService.PlayerUpdates(c.Id, 12);
                    data = card;
                }
                else
                {
                    bool search = c.Name == "search";
                    string raw = EspnClient.GetPlayersRaw(s, week, search ? c.Text : null, search ? "" : c.Text, search ? 25 : 40);
                    data = Snapshot.PlayerList(raw, week, ProInfo.Parse(pj).WithSeason(s.Year), 40);
                }
            }
            catch (BriefException ex) { err = ex.Message; }
            catch (Exception) { err = "Could not read players from ESPN."; }
            Ui(() => Respond(c, err == null, data, err));
        });
    }

    void SignIn()
    {
        string s2, sw;
        if (EspnLogin.Run(this, out s2, out sw))
        {
            cur.EspnS2 = s2; cur.Swid = sw; cur.Save(AppSettings.DefaultPath);
            lastError = null; lastErrorKind = null;
            Toast("ok", "Signed in to ESPN.");
            if (cur.MissingMessage() == null) Reload(); else PostState();
        }
    }

    void SignOut()
    {
        cur.EspnS2 = ""; cur.Swid = ""; cur.Save(AppSettings.DefaultPath);
        snapshot = null; fetchedAtMs = 0; lastError = null; lastErrorKind = null;
        try { File.Delete(NotesPath); } catch (Exception) { }
        PostState(); Toast("ok", "Signed out. Your ESPN sign-in was removed from this PC.");
    }

    void SaveSettings(Command c)
    {
        bool changed = false;
        if (c.Text.Trim() != "")
        {
            long lid; int tid;
            if (!AppSettings.ParseLeagueUrl(c.Text, out lid, out tid)) { Toast("error", "That address has no leagueId and teamId. Open your team page on espn.com and copy the address again."); return; }
            if (lid != cur.LeagueId || tid != cur.TeamId) changed = true;
            cur.LeagueId = lid; cur.TeamId = tid;
        }
        if (c.Year != cur.Year) changed = true;
        cur.Year = c.Year;
        cur.Save(AppSettings.DefaultPath);
        if (changed) { snapshot = null; fetchedAtMs = 0; }
        lastError = null; lastErrorKind = null;
        Toast("ok", "Settings saved.");
        if (cur.MissingMessage() == null) Reload(); else PostState();
    }

    void Reload()
    {
        if (loading) return;
        string miss = cur.MissingMessage();
        if (miss != null) { lastError = miss; lastErrorKind = "setup"; PostState(); return; }
        loading = true; lastError = null; lastErrorKind = null; PostState();
        AppSettings s = cur;
        ThreadPool.QueueUserWorkItem(delegate
        {
            Dictionary<string, object> snap = null; string err = null, kind = null, newPro = null;
            try
            {
                string pj2 = EspnClient.GetProRaw(s);
                snap = Snapshot.Build(EspnClient.GetLeagueRaw(s), pj2, s.TeamId);
                newPro = pj2;
                try { snap["matchupRatings"] = Snapshot.MatchupRatings(EspnClient.GetMatchupRaw(s, (int)Json.Num(Json.Get(snap, "league", "week"))), ProInfo.Parse(pj2).WithSeason(s.Year)); } catch (Exception) { snap["matchupRatings"] = new Dictionary<string, object>(); } // optional
                snap["news"] = NewsService.Latest(24); // never throws; empty when feeds are down
                snap["notifications"] = UpdateNotes(snap);
                if (((List<object>)snap["teams"]).Count == 0) throw new BriefException("ESPN returned no teams for that league. Check the league URL and year in Settings.", "format");
            }
            catch (BriefException ex) { snap = null; err = ex.Message; kind = ex.Kind; }
            catch (Exception ex) { snap = null; err = "Could not read ESPN data (" + ex.GetType().Name + "). ESPN may have changed its format."; kind = "format"; }
            Ui(() =>
            {
                loading = false;
                if (snap != null) { snapshot = snap; proJson = newPro; snapWeek = (int)Json.Num(Json.Get(snap, "league", "week")); fetchedAtMs = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds; lastError = null; lastErrorKind = null; }
                else { lastError = err; lastErrorKind = kind; }
                PostState();
            });
        });
    }
}
