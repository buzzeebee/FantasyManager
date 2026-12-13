using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

static class Program
{
    public static bool JustUpdated;     // started by the update installer: the page says so once

    [STAThread]
    static void Main(string[] args)
    {
        // Update installer mode: this is the copy unpacked in <app>\update-staging. It waits for the app to exit, swaps the files, starts the app again.
        if (args.Length >= 2 && args[0] == "--apply-update") { ApplyUpdate(args[1]); return; }
        JustUpdated = args.Length >= 1 && args[0] == "--updated";
        // One window only: a second launch brings the first to the front instead of opening a duplicate.
        bool first;
        using (System.Threading.Mutex one = new System.Threading.Mutex(true, "FantasyManager.SingleInstance", out first))
        {
            if (!first)
            {
                foreach (System.Diagnostics.Process p in System.Diagnostics.Process.GetProcessesByName("FantasyAssistant"))
                    if (p.Id != System.Diagnostics.Process.GetCurrentProcess().Id && p.MainWindowHandle != IntPtr.Zero) { ShowWindow(p.MainWindowHandle, 9); SetForegroundWindow(p.MainWindowHandle); }
                return;
            }
            Run();
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

    static void ApplyUpdate(string pidText)
    {
        string dir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'), app = Path.GetDirectoryName(dir), exe = app == null ? "" : Path.Combine(app, "FantasyAssistant.exe");
        if (!string.Equals(Path.GetFileName(dir), Updater.StagingName, StringComparison.OrdinalIgnoreCase) || !File.Exists(exe)) return;    // only ever from our own staging folder
        int pid; if (int.TryParse(pidText, out pid)) { try { Process.GetProcessById(pid).WaitForExit(30000); } catch (Exception) { } }
        string err = null;
        try { Updater.Apply(dir, app); } catch (Exception e) { err = e.Message; }
        try { Process.Start(new ProcessStartInfo(exe, err == null ? "--updated" : "") { WorkingDirectory = app, UseShellExecute = false }); } catch (Exception) { }
        if (err != null) MessageBox.Show("The update could not be installed, so your previous version was kept.\n\n" + err, "Fantasy Manager");
    }

    static void Run()
    {
        // leftovers of an update: the staging folder can only be removed once the installer copy has exited
        System.Threading.ThreadPool.QueueUserWorkItem(delegate
        {
            System.Threading.Thread.Sleep(10000);
            try { string s = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Updater.StagingName); if (Directory.Exists(s)) Directory.Delete(s, true); } catch (Exception) { }
        });
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MainForm());
    }
}
