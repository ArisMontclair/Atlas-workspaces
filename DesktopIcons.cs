using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

class DesktopIcons
{
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string win);
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] static extern IntPtr VirtualAllocEx(IntPtr h, IntPtr addr, IntPtr size, uint type, uint prot);
    [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(IntPtr h, IntPtr addr, byte[] buf, IntPtr size, out IntPtr read);
    [DllImport("kernel32.dll")] static extern bool WriteProcessMemory(IntPtr h, IntPtr addr, byte[] buf, IntPtr size, out IntPtr written);
    [DllImport("kernel32.dll")] static extern bool VirtualFreeEx(IntPtr h, IntPtr addr, IntPtr size, uint type);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    [StructLayout(LayoutKind.Sequential)]
    struct LVITEM
    {
        public uint mask; public int iItem; public int iSubItem; public uint state; public uint stateMask;
        public IntPtr pszText; public int cchTextMax; public int iImage; public IntPtr lParam;
        public int iIndent; public int iGroupId; public uint cColumns; public IntPtr puColumns; public IntPtr piColFmt;
    }

    const uint LVM_GETITEMCOUNT = 0x1004;
    const uint LVM_SETITEMPOSITION = 0x100F;
    const uint LVM_GETITEMPOSITION = 0x1010;
    const uint LVM_GETITEMSPACING = 0x1033;
    const uint LVM_GETITEMTEXTW = 0x1073;
    const uint LVIF_TEXT = 1;

    static IntPtr FindListView()
    {
        IntPtr def = IntPtr.Zero;
        EnumWindows((h, l) =>
        {
            if (FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) { def = FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null); return false; }
            return true;
        }, IntPtr.Zero);
        if (def == IntPtr.Zero) return IntPtr.Zero;
        return FindWindowEx(def, IntPtr.Zero, "SysListView32", null);
    }

    static byte[] StructBytes(LVITEM it)
    {
        int sz = Marshal.SizeOf(typeof(LVITEM));
        IntPtr p = Marshal.AllocHGlobal(sz);
        Marshal.StructureToPtr(it, p, false);
        byte[] b = new byte[sz];
        Marshal.Copy(p, b, 0, sz);
        Marshal.FreeHGlobal(p);
        return b;
    }

    public static void Main(string[] args)
    {
        string outFile = args[0];
        string mode = args.Length > 1 ? args[1] : "list";
        var sb = new StringBuilder();
        IntPtr lv = FindListView();
        sb.AppendLine("listview=" + lv);
        if (lv == IntPtr.Zero) { File.WriteAllText(outFile, sb.ToString()); return; }
        uint pid; GetWindowThreadProcessId(lv, out pid);
        IntPtr hp = OpenProcess(0x1F0FFF, false, pid);
        sb.AppendLine("pid=" + pid + " hp=" + hp);
        int count = (int)SendMessage(lv, LVM_GETITEMCOUNT, IntPtr.Zero, IntPtr.Zero);
        long sp = (long)SendMessage(lv, LVM_GETITEMSPACING, IntPtr.Zero, IntPtr.Zero);
        int spx = (int)(sp & 0xFFFF), spy = (int)((sp >> 16) & 0xFFFF);
        sb.AppendLine("count=" + count + " spacing=" + spx + "x" + spy);

        IntPtr buf = VirtualAllocEx(hp, IntPtr.Zero, (IntPtr)256, 0x3000, 0x04);
        IntPtr txt = VirtualAllocEx(hp, IntPtr.Zero, (IntPtr)1024, 0x3000, 0x04);
        IntPtr pt = VirtualAllocEx(hp, IntPtr.Zero, (IntPtr)16, 0x3000, 0x04);

        var names = new Dictionary<int, string>();
        for (int i = 0; i < count; i++)
        {
            var it = new LVITEM();
            it.mask = LVIF_TEXT; it.iSubItem = 0; it.pszText = txt; it.cchTextMax = 260;
            byte[] ib = StructBytes(it);
            IntPtr n;
            WriteProcessMemory(hp, buf, ib, (IntPtr)ib.Length, out n);
            SendMessage(lv, LVM_GETITEMTEXTW, (IntPtr)i, buf);
            byte[] tb = new byte[520];
            ReadProcessMemory(hp, txt, tb, (IntPtr)520, out n);
            string name = Encoding.Unicode.GetString(tb);
            int z = name.IndexOf('\0'); if (z >= 0) name = name.Substring(0, z);
            names[i] = name;
            byte[] pb = new byte[8];
            SendMessage(lv, LVM_GETITEMPOSITION, (IntPtr)i, pt);
            ReadProcessMemory(hp, pt, pb, (IntPtr)8, out n);
            int x = BitConverter.ToInt32(pb, 0), y = BitConverter.ToInt32(pb, 4);
            sb.AppendLine(i + "|" + name + "|" + x + "|" + y);
        }

        if (mode == "set")
        {
            // args[2] = "index:x:y,index:x:y,..."
            foreach (var part in args[2].Split(','))
            {
                var f = part.Split(':');
                int idx = int.Parse(f[0]), sx = int.Parse(f[1]), sy = int.Parse(f[2]);
                IntPtr lp = (IntPtr)((sy & 0xFFFF) << 16 | (sx & 0xFFFF));
                SendMessage(lv, LVM_SETITEMPOSITION, (IntPtr)idx, lp);
                sb.AppendLine("set " + idx + " " + (names.ContainsKey(idx) ? names[idx] : "?") + " -> " + sx + "," + sy);
                System.Threading.Thread.Sleep(300);
            }
        }

        if (mode == "apply")
        {
            // target map: name -> column,row (1-based grid, col1/row1 = This PC's current cell)
            var map = new Dictionary<string, int[]>();
            Action<string, int, int> A = (n2, c, r) => map[n2] = new[] { c, r };
            A("This PC", 1, 1); A("Dynadrive", 1, 2); A("Recycle Bin", 1, 3); A("TheiaIDE", 1, 4);
            A("Zed", 1, 5); A("cmd", 1, 6); A("Obsidian", 1, 7); A("TN629208", 1, 8);
            A("Tastrics Emails", 1, 9); A("Apps", 1, 10);
            A("Control Panel", 2, 1); A("ASTRAPEDES", 2, 2); A("ActivityWatch", 2, 3); A("Hermes", 2, 4);
            A("Voxaris", 2, 5); A("Thunderbird", 2, 6); A("design", 2, 7); A("Voxaris.ip", 2, 8);
            A("Tastrics-leg", 2, 9); A("Desktop", 2, 10);
            A("Google Chrome", 3, 1); A("Companion", 3, 2);
            A("Insta360 Link Controller", 25, 1); A("OBS Studio", 25, 2); A("PowerToys", 25, 3); A("Elgato Stream Deck", 25, 4);

            // find origin = This PC position
            int ox = -1, oy = -1;
            for (int i = 0; i < count; i++)
                if (names[i] == "This PC")
                {
                    byte[] pb = new byte[8]; IntPtr n;
                    SendMessage(lv, LVM_GETITEMPOSITION, (IntPtr)i, pt);
                    ReadProcessMemory(hp, pt, pb, (IntPtr)8, out n);
                    ox = BitConverter.ToInt32(pb, 0); oy = BitConverter.ToInt32(pb, 4);
                }
            sb.AppendLine("origin This PC=" + ox + "," + oy);
            if (ox >= 0)
            {
                var used = new HashSet<string>();
                for (int i = 0; i < count; i++)
                {
                    string nm = names[i];
                    int col = -1, row = -1;
                    if (nm == "Voxaris")
                    {
                        // two Voxaris items: shortcut currently far right (col>10) -> row5, ipa -> row8
                        byte[] pb = new byte[8]; IntPtr n;
                        SendMessage(lv, LVM_GETITEMPOSITION, (IntPtr)i, pt);
                        ReadProcessMemory(hp, pt, pb, (IntPtr)8, out n);
                        if (i < 15) { col = 2; row = 8; } else { col = 2; row = 5; }
                    }
                    else
                    {
                        foreach (var kv in map)
                        {
                            if (nm.StartsWith(kv.Key)) { col = kv.Value[0]; row = kv.Value[1]; break; }
                        }
                    }
                    if (col < 0) { sb.AppendLine("nomap " + nm); continue; }
                    int x = ox + (col - 1) * spx;
                    int y = oy + (row - 1) * spy;
                    IntPtr lp = (IntPtr)((y & 0xFFFF) << 16 | (x & 0xFFFF));
                    SendMessage(lv, LVM_SETITEMPOSITION, (IntPtr)i, lp);
                    sb.AppendLine("set " + nm + " -> " + col + "," + row + " (" + x + "," + y + ")");
                }
            }
        }
        VirtualFreeEx(hp, buf, IntPtr.Zero, 0x8000);
        VirtualFreeEx(hp, txt, IntPtr.Zero, 0x8000);
        VirtualFreeEx(hp, pt, IntPtr.Zero, 0x8000);
        CloseHandle(hp);
        File.WriteAllText(outFile, sb.ToString());
    }
}
