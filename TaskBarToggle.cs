using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Microsoft.Win32;

public static class TaskBarToggle
{
    public static void Main(string[] args)
    {
        string regPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        string logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"logs\taskbar.log");
        int newVal = 0;
        try
        {
            using (var key = Registry.CurrentUser.OpenSubKey(regPath, true))
            {
                object v = key.GetValue("MMTaskbarEnabled");
                int cur = (v == null) ? 1 : Convert.ToInt32(v);
                newVal = (cur == 0) ? 1 : 0;
                key.SetValue("MMTaskbarEnabled", newVal, RegistryValueKind.DWord);
            }
            File.AppendAllText(logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " MMbars=" + newVal + "\r\n");

            // Explorer has to reload for the taskbar change to take effect.
            foreach (var p in Process.GetProcessesByName("explorer")) { try { p.Kill(); } catch { } }
            Thread.Sleep(2500);
            if (Process.GetProcessesByName("explorer").Length == 0) Process.Start("explorer.exe");
            Thread.Sleep(3000);

            // Explorer restart destroys the desktop host that owns the overlay window; restart it too.
            foreach (var p in Process.GetProcessesByName("ScreenNumbers")) { try { p.Kill(); } catch { } }
            Thread.Sleep(500);
            string sn = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ScreenNumbers.exe");
            if (File.Exists(sn)) Process.Start(sn);
            File.AppendAllText(logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " explorer restarted, ScreenNumbers restarted\r\n");
        }
        catch (Exception ex)
        {
            File.AppendAllText(logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ERROR " + ex.Message + "\r\n");
        }
    }
}
