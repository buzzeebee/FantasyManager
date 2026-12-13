using System;
using System.IO;
using System.Windows.Forms;

// Sign-in window: the user logs in to ESPN in an embedded browser and the window reads the two cookies itself.
// Uses a throwaway browser profile, deleted afterwards, so no ESPN session is left behind.
static class EspnLogin
{
    public static bool Run(IWin32Window owner, out string espnS2, out string swid)
    {
        string s2 = null, sw = null;
        string tmpDir = Path.Combine(Path.GetTempPath(), "FantasyAssistant_login_" + Guid.NewGuid().ToString("N"));
        using (Form d = new Form { Text = "Sign in to ESPN (this window closes itself when done)", Width = 560, Height = 760, StartPosition = FormStartPosition.CenterParent })
        {
            Microsoft.Web.WebView2.WinForms.WebView2 wv = new Microsoft.Web.WebView2.WinForms.WebView2 { Dock = DockStyle.Fill };
            wv.CreationProperties = new Microsoft.Web.WebView2.WinForms.CoreWebView2CreationProperties { UserDataFolder = tmpDir };
            d.Controls.Add(wv);
            System.Windows.Forms.Timer poll = new System.Windows.Forms.Timer { Interval = 1000 };
            bool busy = false;
            poll.Tick += async delegate
            {
                if (busy || wv.CoreWebView2 == null) return;
                busy = true;
                try
                {
                    var cs = await wv.CoreWebView2.CookieManager.GetCookiesAsync("https://www.espn.com");
                    string a = null, b = null;
                    foreach (var c in cs)
                    {
                        if (c.Name == "espn_s2" && c.Value.Length > 50) a = c.Value;
                        if (c.Name == "SWID" && c.Value.Length > 10) b = c.Value;
                    }
                    if (a != null && b != null) { s2 = a; sw = b; d.Close(); return; }
                }
                catch { }
                busy = false;
            };
            d.Shown += async delegate
            {
                try
                {
                    await wv.EnsureCoreWebView2Async(null);
                    wv.CoreWebView2.Navigate("https://www.espn.com/login");
                    poll.Start();
                }
                catch (Exception e) { MessageBox.Show("The sign-in browser could not start (" + e.GetType().Name + "). Is Microsoft Edge WebView2 installed?"); d.Close(); }
            };
            d.ShowDialog(owner);
            poll.Stop();
            wv.Dispose();
        }
        try { Directory.Delete(tmpDir, true); } catch { }
        espnS2 = s2; swid = sw;
        return s2 != null;
    }
}
