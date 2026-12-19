using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

public static class TaskBarToggle
{
    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr FindWindowEx(IntPtr parentHandle, IntPtr childAfter, string className, string windowTitle);
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")]
    static extern bool EnumWindows(EnumProc f, IntPtr l);

    static IntPtr FindDesktopHost()
    {
        IntPtr host = IntPtr.Zero;
        EnumWindows((h, l) =>
        {
            if (FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) { host = h; return false; }
            return true;
        }, IntPtr.Zero);
        return host;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassName(IntPtr h, System.Text.StringBuilder sb, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetWindowText(IntPtr h, System.Text.StringBuilder sb, int n);
    [DllImport("user32.dll")]
    static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);

    // explorer.exe with no shell running starts the shell and opens its default folder (Home).
    static void CloseHomeWindow()
    {
        for (int i = 0; i < 30; i++)
        {
            bool hit = false;
            EnumWindows((h, l) =>
            {
                var c = new System.Text.StringBuilder(64); GetClassName(h, c, 64);
                if (c.ToString() != "CabinetWClass") return true;
                var tx = new System.Text.StringBuilder(260); GetWindowText(h, tx, 260);
                string title = tx.ToString();
                if (title == "Home - File Explorer" || title == "Home")
                {
                    PostMessage(h, 0x0010, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE
                    hit = true;
                }
                return true;
            }, IntPtr.Zero);
            if (hit) return;
            Thread.Sleep(100);
        }
    }

    static void KillAll(string name)
    {
        foreach (var p in Process.GetProcessesByName(name)) { try { p.Kill(); } catch { } }
    }

    public static void Main(string[] args)
    {
        var sw = Stopwatch.StartNew();
        string regPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        string logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"logs\taskbar.log");
        try
        {
            using (var key = Registry.CurrentUser.OpenSubKey(regPath, true))
            {
                object v = key.GetValue("MMTaskbarEnabled");
                int cur = (v == null) ? 1 : Convert.ToInt32(v);
                int newVal = (cur == 0) ? 1 : 0;
                key.SetValue("MMTaskbarEnabled", newVal, RegistryValueKind.DWord);
            }

            long t0 = sw.ElapsedMilliseconds;
            KillAll("explorer");
            long t1 = sw.ElapsedMilliseconds;
            Process.Start(new ProcessStartInfo { FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), UseShellExecute = false });
            long t2 = sw.ElapsedMilliseconds;

            // Wait for the new desktop host (WorkerW owning SHELLDLL_DefView) instead of a fixed sleep.
            // The old overlay died with the old desktop host; start a fresh one right away,
            // it binds to the new desktop host itself once Explorer has one.
            KillAll("ScreenNumbers");
            string sn = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ScreenNumbers.exe");
            if (File.Exists(sn)) Process.Start(new ProcessStartInfo { FileName = sn, UseShellExecute = false });

            long elapsed = sw.ElapsedMilliseconds;
            File.AppendAllText(logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " toggled in " + elapsed + " ms\r\n");

            // Wait for the Home window explorer spawns, close it, then let the process end.
            var t = new Thread(CloseHomeWindow);
            t.IsBackground = false;
            t.Start();
        }
        catch (Exception ex)
        {
            File.AppendAllText(logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ERROR " + ex.Message + "\r\n");
        }
    }
}
