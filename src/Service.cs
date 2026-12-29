// Ferramentas de oficina: programas no arranque, drivers (problemas, guardar e repor), cópia de segurança dos dados do cliente
// e relatório de entrega (comparação com o teste da receção).
// Desenvolvido por eletropix.pt
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace HardTest
{
    // ======================================================================= programas no arranque
    public class StartItem
    {
        public string Name = "", Cmd = "", Src = "", File = "", Publisher = "", Advice = "", Impact = "", ApPath = "", ApName = "";
        public bool On;
        public RegistryHive Hive;
        public string Id { get { return Src + "|" + Name; } }
    }

    public static class Startup
    {
        const string Ap = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
        static readonly Dictionary<string, bool> orig = new Dictionary<string, bool>();   // estado antes de mudanças feitas na aplicação
        static readonly Dictionary<string, string> names = new Dictionary<string, string>();

        public static List<StartItem> List()
        {
            var l = new List<StartItem>();
            Action<RegistryHive, string, string, string> Run = (hive, path, appr, src) =>
            {
                try
                {
                    using (var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                    using (var k = root.OpenSubKey(path))
                    using (var ap = root.OpenSubKey(Ap + appr))
                        if (k != null) foreach (var n in k.GetValueNames())
                            {
                                if (n == "") continue;
                                var b = ap == null ? null : ap.GetValue(n) as byte[];
                                var c = "" + k.GetValue(n);
                                l.Add(new StartItem { Name = n, Cmd = c, Src = src, File = Exe(c), On = !(b != null && b.Length > 0 && (b[0] & 1) == 1), Hive = hive, ApPath = appr, ApName = n });
                            }
                }
                catch { }
            };
            Run(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run", "Run", "Registo (este utilizador)");
            Run(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "Run", "Registo (todos)");
            Run(RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", "Run32", "Registo 32 bits (todos)");
            foreach (var d in new[] { new { P = Environment.GetFolderPath(Environment.SpecialFolder.Startup), H = RegistryHive.CurrentUser, S = "Pasta Arranque (este utilizador)" }, new { P = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), H = RegistryHive.LocalMachine, S = "Pasta Arranque (todos)" } })
                try
                {
                    if (d.P == "" || !Directory.Exists(d.P)) continue;
                    using (var root = RegistryKey.OpenBaseKey(d.H, RegistryView.Registry64))
                    using (var ap = root.OpenSubKey(Ap + "StartupFolder"))
                        foreach (var f in Directory.GetFiles(d.P).Where(x => !x.EndsWith("desktop.ini", StringComparison.OrdinalIgnoreCase)))
                        {
                            var b = ap == null ? null : ap.GetValue(Path.GetFileName(f)) as byte[];
                            var t = f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? Lnk(f) : f;
                            l.Add(new StartItem { Name = Path.GetFileNameWithoutExtension(f), Cmd = f, Src = d.S, File = t, On = !(b != null && b.Length > 0 && (b[0] & 1) == 1), Hive = d.H, ApPath = "StartupFolder", ApName = Path.GetFileName(f) });
                        }
                }
                catch { }
            var slow = SlowApps();
            foreach (var x in l)
            {
                try { if (x.File != "" && System.IO.File.Exists(x.File)) { var v = FileVersionInfo.GetVersionInfo(x.File); x.Publisher = (v.CompanyName ?? "").Trim(); } } catch { }
                x.Advice = Advise(x);
                string im; if (x.File != "" && slow.TryGetValue(Path.GetFileName(x.File).ToLowerInvariant(), out im)) x.Impact = im;
                lock (orig) { if (!orig.ContainsKey(x.Id)) orig[x.Id] = x.On; names[x.Id] = x.Name; }
            }
            return l.OrderBy(x => x.On ? 0 : 1).ThenBy(x => x.Advice == "Pode desativar" ? 0 : x.Advice == "Opcional" ? 1 : 2).ThenBy(x => x.Name).ToList();
        }

        /// <summary>Ativa ou desativa como o Gestor de Tarefas (StartupApproved): é reversível e não apaga nada.</summary>
        public static void Set(StartItem it, bool on)
        {
            using (var root = RegistryKey.OpenBaseKey(it.Hive, RegistryView.Registry64))
            using (var k = root.CreateSubKey(Ap + it.ApPath))
            {
                var b = new byte[12]; b[0] = (byte)(on ? 2 : 3);
                if (!on) Array.Copy(BitConverter.GetBytes(DateTime.Now.ToFileTime()), 0, b, 4, 8);
                k.SetValue(it.ApName, b, RegistryValueKind.Binary);
            }
            it.On = on;
            Log.Add("INFO", "Arranque", (on ? "Ativado: " : "Desativado: ") + it.Name);
        }

        /// <summary>Mudanças feitas nesta sessão (para o relatório de entrega).</summary>
        public static string Changes()
        {
            List<StartItem> now; try { now = List(); } catch { return ""; }
            List<string> off = new List<string>(), on = new List<string>();
            lock (orig) foreach (var x in now) { bool o; if (orig.TryGetValue(x.Id, out o) && o != x.On) (x.On ? on : off).Add(x.Name); }
            var s = new List<string>();
            if (off.Count > 0) s.Add("Programas desativados no arranque do Windows: " + string.Join(", ", off.ToArray()));
            if (on.Count > 0) s.Add("Programas reativados no arranque: " + string.Join(", ", on.ToArray()));
            return string.Join("\n", s.ToArray());
        }

        static string Advise(StartItem x)
        {
            var s = (x.Name + " " + x.File + " " + x.Publisher).ToLowerInvariant();
            Func<string[], bool> Has = a => a.Any(s.Contains);
            if (Has(new[] { "securityhealth", "windows defender", "avast", "avg", "eset", "kaspersky", "bitdefender", "norton", "mcafee", "malwarebytes", "sophos", "panda", "trend micro", "f-secure" })) return "Manter";
            if (Has(new[] { "realtek", "synaptics", "elan", "alps", "conexant", "dolby", "waves", "maxxaudio", "touchpad", "hotkey", "igfx", "intel(r)", "amd", "radeon", "nvidia", "lenovo", "dell", "hp ", "hewlett", "asus", "acer", "msi ", "logitech", "bluetooth", "wacom" })) return "Manter";
            if (Has(new[] { "onedrive", "dropbox", "google drive", "googledrivesync", "icloud", "mega" })) return "Opcional";
            if (Has(new[] { "update", "updater", "updt", "adobe", "acrobat", "creative cloud", "spotify", "steam", "discord", "epic", "skype", "teams", "zoom", "whatsapp", "telegram", "ccleaner", "utorrent", "bittorrent", "qbittorrent", "origin", "ea desktop", "ubisoft", "battle.net", "edgeautolaunch", "msedge", "cortana", "jusched", "itunes", "quicktime", "opera", "brave", "chrome", "firefox", "vlc", "anydesk", "teamviewer", "corsair", "razer", "wallpaper", "messenger" })) return "Pode desativar";
            return "—";
        }

        static string Exe(string cmd)
        {
            cmd = Environment.ExpandEnvironmentVariables(cmd ?? "").Trim();
            if (cmd.StartsWith("\"")) { int j = cmd.IndexOf('"', 1); return j > 1 ? cmd.Substring(1, j - 1) : cmd.Trim('"'); }
            int i = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            return i > 0 ? cmd.Substring(0, i + 4) : cmd.Split(' ')[0];
        }

        static string Lnk(string f)
        {
            object sh = null, sc = null;
            try
            {
                var t = Type.GetTypeFromProgID("WScript.Shell"); sh = Activator.CreateInstance(t);
                sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { f });
                return "" + sc.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, sc, null);
            }
            catch { return ""; }
            finally { try { if (sc != null) Marshal.FinalReleaseComObject(sc); if (sh != null) Marshal.FinalReleaseComObject(sh); } catch { } }
        }

        const string PerfLog = "Microsoft-Windows-Diagnostics-Performance/Operational";

        static string Data(EventRecord e, string n) { var m = Regex.Match(e.ToXml(), "<Data Name='" + n + "'>([^<]*)<"); if (!m.Success) m = Regex.Match(e.ToXml(), "<Data Name=\"" + n + "\">([^<]*)<"); return m.Success ? m.Groups[1].Value : ""; }

        /// <summary>Programas que o Windows registou a atrasar o arranque (evento 101, últimos 90 dias; precisa de administrador).</summary>
        static Dictionary<string, string> SlowApps()
        {
            var d = new Dictionary<string, string>(); var best = new Dictionary<string, long>();
            try
            {
                var q = new EventLogQuery(PerfLog, PathType.LogName, "*[System[(EventID=101) and TimeCreated[timediff(@SystemTime)<=7776000000]]]") { ReverseDirection = true };
                using (var r = new EventLogReader(q))
                    for (EventRecord e; (e = r.ReadEvent()) != null;)
                        using (e)
                        {
                            var f = Data(e, "FileName").ToLowerInvariant(); long ms;
                            if (f == "" || !long.TryParse(Data(e, "DegradationTime"), out ms)) continue;
                            long b; if (best.TryGetValue(f, out b) && b >= ms) continue;
                            best[f] = ms; d[f] = "atrasou o arranque " + (ms / 1000.0).ToString("0.0", App.Pt) + " s (" + (e.TimeCreated ?? DateTime.Now).ToString("dd/MM") + ")";
                        }
            }
            catch { }
            return d;
        }

        /// <summary>Último arranque medido pelo Windows (evento 100): data e duração em ms.</summary>
        public static Tuple<DateTime, long> LastBoot()
        {
            try
            {
                var q = new EventLogQuery(PerfLog, PathType.LogName, "*[System[(EventID=100)]]") { ReverseDirection = true };
                using (var r = new EventLogReader(q))
                using (var e = r.ReadEvent())
                {
                    long ms;
                    if (e != null && long.TryParse(Data(e, "BootTime"), out ms) && ms > 0) return Tuple.Create(e.TimeCreated ?? DateTime.Now, ms);
                }
            }
            catch { }
            return null;
        }
    }

    // ======================================================================= drivers
    public static class Drivers
    {
        public static string Exported = "", Restored = "";
        public static volatile bool Busy;

        /// <summary>Dispositivos com problema: nome, classe, problema, ID de hardware, estado.</summary>
        public static List<string[]> Problems()
        {
            var l = new List<string[]>();
            foreach (var x in Wmi.C("Win32_PnPEntity", "Name,PNPClass,ConfigManagerErrorCode,DeviceID,HardwareID", "ConfigManagerErrorCode<>0"))
            {
                int c = (int)x.N("ConfigManagerErrorCode"); if (c == 45) continue;
                object hw; x.TryGetValue("HardwareID", out hw); var ids = hw as string[];
                var n = x.S("Name"); if (n == "") n = c == 28 ? "Dispositivo desconhecido" : x.S("DeviceID");
                l.Add(new[] { n, x.S("PNPClass") == "" ? "—" : x.S("PNPClass"), BoardTest.PnpE(c) + " (código " + c + ")", "—", ids != null && ids.Length > 0 ? ids[0] : x.S("DeviceID"), c == 22 ? "Desativado" : c == 28 ? "Erro" : "Aviso" });
            }
            return l.OrderBy(r => r[5] == "Erro" ? 0 : r[5] == "Aviso" ? 1 : 2).ToList();
        }

        /// <summary>Drivers de outros fabricantes (não Microsoft) instalados.</summary>
        public static List<string[]> ThirdParty()
        {
            var l = new List<string[]>();
            foreach (var x in Wmi.C("Win32_PnPSignedDriver", "DeviceName,DeviceClass,DriverProviderName,DriverVersion,DriverDate,InfName,HardWareID"))
            {
                var p = x.S("DriverProviderName"); if (p == "" || p.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase) || x.S("DeviceName") == "") continue;
                var dd = x.S("DriverDate"); var dt = dd.Length >= 8 ? dd.Substring(6, 2) + "/" + dd.Substring(4, 2) + "/" + dd.Substring(0, 4) : "";
                l.Add(new[] { x.S("DeviceName"), x.S("DeviceClass") == "" ? "—" : x.S("DeviceClass"), "a funcionar", p + " " + x.S("DriverVersion") + (dt == "" ? "" : " (" + dt + ")") + " · " + x.S("InfName"), x.S("HardWareID"), "OK" });
            }
            return l.GroupBy(r => r[0] + r[3]).Select(g => g.First()).OrderBy(r => r[1]).ThenBy(r => r[0]).ToList();
        }

        /// <summary>Parte útil do ID para procurar o driver no catálogo da Microsoft.</summary>
        public static string ShortId(string id)
        {
            var m = Regex.Match(id ?? "", @"(VEN_[0-9A-F]{4}&DEV_[0-9A-F]{4}|VID_[0-9A-F]{4}&PID_[0-9A-F]{4})", RegexOptions.IgnoreCase);
            return m.Success ? m.Value : (id ?? "").Split('&')[0];
        }

        public static int Run(string exe, string args, Action<string> line)
        {
            var enc = Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
            var si = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, exe), args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = enc, StandardErrorEncoding = enc };
            using (var p = Process.Start(si))
            {
                p.ErrorDataReceived += (o, e) => { if (e.Data != null) line(e.Data); };
                p.BeginErrorReadLine();
                string s; while ((s = p.StandardOutput.ReadLine()) != null) line(s);
                p.WaitForExit();
                return p.ExitCode;
            }
        }

        /// <summary>Guarda todos os drivers de terceiros numa pasta (pnputil; na falta, DISM). Devolve o resumo.</summary>
        public static string Export(string dir, Action<string> prog)
        {
            Busy = true;
            try
            {
                Directory.CreateDirectory(dir);
                var o = new StringBuilder(); int n = 0;
                int ec = Run("pnputil.exe", "/export-driver * \"" + dir + "\"", s => { o.AppendLine(s); if (s.IndexOf(".inf", StringComparison.OrdinalIgnoreCase) >= 0) prog("A guardar drivers… " + (++n)); });
                if (ec != 0 || Directory.GetDirectories(dir).Length == 0)
                    ec = Run("dism.exe", "/online /export-driver /destination:\"" + dir + "\"", s => { o.AppendLine(s); prog("A guardar drivers (DISM)… " + s.Trim()); });
                int k = Directory.GetDirectories(dir).Length;
                try
                {
                    var tp = ThirdParty();
                    File.WriteAllLines(Path.Combine(dir, "dispositivos.txt"), new[] { App.Name + " · drivers de " + Environment.MachineName + " · " + SysInfo.Get("Equipamento") + " · " + DateTime.Now.ToString("dd/MM/yyyy HH:mm"), "Para repor: " + App.Name + " > Drivers > Repor drivers, ou: pnputil /add-driver \"<pasta>\\*.inf\" /subdirs /install", "" }.Concat(tp.Select(r => r[0] + "\t" + r[1] + "\t" + r[3])).ToArray(), Encoding.UTF8);
                    File.WriteAllText(Path.Combine(dir, "pnputil.txt"), o.ToString(), Encoding.UTF8);
                }
                catch { }
                if (k == 0) { var t = o.ToString(); return "Não foi possível guardar os drivers" + (t.Contains("740") || t.ToLowerInvariant().Contains("administr") || t.ToLowerInvariant().Contains("acesso") ? ": precisa de administrador." : ". Veja " + Path.Combine(dir, "pnputil.txt")); }
                Exported = k + " drivers guardados em " + dir;
                Log.Add("INFO", "Drivers", Exported);
                return Exported + ".";
            }
            catch (Exception e) { return "Não foi possível guardar os drivers: " + e.Message; }
            finally { Busy = false; }
        }

        public static string Restore(string dir, Action<string> prog)
        {
            Busy = true;
            try
            {
                int add = 0, inst = 0; var o = new StringBuilder();
                int ec = Run("pnputil.exe", "/add-driver \"" + Path.Combine(dir, "*.inf") + "\" /subdirs /install", s =>
                {
                    o.AppendLine(s); var t = s.Trim().ToLowerInvariant();
                    if (t.EndsWith(".inf")) prog("A instalar drivers… " + (++add) + " · " + s.Trim());
                });
                var tail = o.ToString().Trim().Split('\n').Reverse().Take(4).Reverse().Select(x => x.Trim()).Where(x => x != "").ToArray();
                Restored = "drivers repostos de " + dir;
                Log.Add("INFO", "Drivers", "Repor de " + dir + ": código " + ec + " · " + string.Join(" · ", tail));
                inst = add;
                if (ec == 740 || o.ToString().ToLowerInvariant().Contains("administr")) return "Não foi possível repor: precisa de administrador.";
                return (ec == 0 || ec == 3010 ? "Drivers repostos (" + inst + " ficheiros .inf processados)." : "O pnputil terminou com o código " + ec + ".") + (ec == 3010 ? " Reinicie o PC para concluir." : "") + " " + string.Join(" · ", tail);
            }
            catch (Exception e) { return "Não foi possível repor os drivers: " + e.Message; }
            finally { Busy = false; }
        }
    }

    // ======================================================================= cópia de segurança
    static class Fs
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
        public struct FIND { public uint Attr; public long Created, Accessed, Written; public uint SizeHigh, SizeLow, R0, R1; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string Alt; }
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern IntPtr FindFirstFileEx(string name, int level, out FIND data, int op, IntPtr filter, int flags);
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool FindNextFile(IntPtr h, out FIND data);
        [DllImport("kernel32")] public static extern bool FindClose(IntPtr h);
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tpl);
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool CreateDirectory(string name, IntPtr sec);
        [DllImport("kernel32", SetLastError = true)] public static extern bool GetFileTime(SafeFileHandle h, out long c, out long a, out long w);
        [DllImport("kernel32", SetLastError = true)] public static extern bool SetFileTime(SafeFileHandle h, ref long c, ref long a, ref long w);
        [DllImport("kernel32", SetLastError = true)] public static extern unsafe bool ReadFile(SafeFileHandle h, byte* buf, int n, out int read, IntPtr ov);
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool GetDiskFreeSpaceEx(string dir, out long avail, out long total, out long free);
        public const uint Dir = 0x10, Reparse = 0x400, Offline = 0x1000, RecallOpen = 0x40000, RecallAccess = 0x400000;
        public static readonly IntPtr Bad = new IntPtr(-1);
        public static string L(string p) { return p.StartsWith(@"\\?\") ? p : p.StartsWith(@"\\") ? @"\\?\UNC\" + p.Substring(2) : @"\\?\" + p; }
        public static void MkDirs(string p)
        {
            var parts = p.TrimEnd('\\').Split('\\'); var cur = parts[0];
            int start = 1; if (p.StartsWith(@"\\")) { cur = @"\\" + parts[2] + "\\" + parts[3]; start = 4; }
            for (int i = start; i < parts.Length; i++) { cur += "\\" + parts[i]; CreateDirectory(L(cur), IntPtr.Zero); }
        }
        public static long Free(string dir) { long a, t, f; return GetDiskFreeSpaceEx(dir.EndsWith("\\") ? dir : dir + "\\", out a, out t, out f) ? a : -1; }
    }

    public class BkCat { public string User = "", Name = "", Profile = ""; public long Files, Bytes, Cloud, Done; public int Err, Bad; public string Res = ""; public St S = St.Parado; }
    class BkEnt { public string Src, Rel; public long Size; public BkCat Cat; public byte[] Hash; public bool Ok; }

    public static class Backup
    {
        public static readonly string[] Cats = { "Ambiente de trabalho", "Documentos", "Imagens", "Vídeos", "Música", "Transferências", "Favoritos dos browsers", "E-mail do Outlook (.pst)" };
        public static readonly List<BkCat> List = new List<BkCat>();
        static readonly List<BkEnt> ents = new List<BkEnt>();
        public static readonly List<string> Problems = new List<string>();
        public static volatile bool Running, Cancel, Scanned, Done;
        public static volatile string Phase = "", Cur = "";
        public static long Total, DoneB, FilesDone;
        public static string Dest = "", Root = "", Summary = "";
        public static int Ver;

        /// <summary>Perfis de utilizador do Windows (lista de perfis do registo).</summary>
        public static List<string[]> Profiles()
        {
            var l = new List<string[]>();
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList"))
                    foreach (var sid in k.GetSubKeyNames().Where(s => s.StartsWith("S-1-5-21-")))
                        using (var p = k.OpenSubKey(sid))
                        {
                            var path = Environment.ExpandEnvironmentVariables("" + p.GetValue("ProfileImagePath"));
                            if (path != "" && Directory.Exists(path)) l.Add(new[] { Path.GetFileName(path), path });
                        }
            }
            catch { }
            if (l.Count == 0) { var up = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); l.Add(new[] { Path.GetFileName(up), up }); }
            return l.OrderBy(x => x[0]).ToList();
        }

        /// <summary>Origens de uma categoria num perfil: pastas (copiadas por inteiro) ou ficheiros soltos; destino relativo.</summary>
        static List<string[]> Roots(string prof, int cat)
        {
            var l = new List<string[]>();
            Func<string, bool> D = Directory.Exists;
            var od = new List<string>(); try { od = Directory.GetDirectories(prof, "OneDrive*").ToList(); } catch { }
            Action<string[]> Dirs = names =>
            {
                foreach (var n in names) { var p = Path.Combine(prof, n); if (D(p)) l.Add(new[] { p, "" }); }
                foreach (var o in od) foreach (var n in names) { var p = Path.Combine(o, n); if (D(p)) l.Add(new[] { p, Path.GetFileName(o) }); }
            };
            switch (cat)
            {
                case 0: Dirs(new[] { "Desktop", "Ambiente de Trabalho" }); break;
                case 1: Dirs(new[] { "Documents", "Documentos" }); break;
                case 2: Dirs(new[] { "Pictures", "Imagens" }); break;
                case 3: Dirs(new[] { "Videos", "Vídeos" }); break;
                case 4: Dirs(new[] { "Music", "Música" }); break;
                case 5: Dirs(new[] { "Downloads", "Transferências" }); break;
                case 6:
                    var la = Path.Combine(prof, @"AppData\Local"); var ra = Path.Combine(prof, @"AppData\Roaming");
                    foreach (var b in new[] { new[] { "Chrome", @"Google\Chrome\User Data" }, new[] { "Edge", @"Microsoft\Edge\User Data" }, new[] { "Brave", @"BraveSoftware\Brave-Browser\User Data" } })
                    {
                        var ud = Path.Combine(la, b[1]); if (!D(ud)) continue;
                        foreach (var pd in Directory.GetDirectories(ud).Where(x => { var n = Path.GetFileName(x); return n == "Default" || n.StartsWith("Profile "); }))
                        { var f = Path.Combine(pd, "Bookmarks"); if (File.Exists(f)) l.Add(new[] { f, b[0] + " - " + Path.GetFileName(pd) + "\\Bookmarks" }); }
                    }
                    var op = Path.Combine(ra, @"Opera Software\Opera Stable\Bookmarks"); if (File.Exists(op)) l.Add(new[] { op, "Opera\\Bookmarks" });
                    var ff = Path.Combine(ra, @"Mozilla\Firefox\Profiles");
                    if (D(ff)) foreach (var pd in Directory.GetDirectories(ff)) foreach (var n in new[] { "places.sqlite", "favicons.sqlite" }) { var f = Path.Combine(pd, n); if (File.Exists(f)) l.Add(new[] { f, "Firefox - " + Path.GetFileName(pd) + "\\" + n }); }
                    var fav = Path.Combine(prof, "Favorites"); if (D(fav)) l.Add(new[] { fav, "Internet Explorer" });
                    break;
                case 7:
                    foreach (var d in new[] { Path.Combine(prof, @"AppData\Local\Microsoft\Outlook"), Path.Combine(prof, @"AppData\Roaming\Microsoft\Outlook") })
                        if (D(d)) foreach (var f in Directory.GetFiles(d, "*.pst")) l.Add(new[] { f, Path.GetFileName(f) });
                    break;
            }
            return l;
        }

        static readonly string[] Junk = { "desktop.ini", "thumbs.db" };

        static void Walk(string dir, string rel, BkCat c, List<BkEnt> into, string skip)
        {
            Fs.FIND f; var h = Fs.FindFirstFileEx(Fs.L(dir) + "\\*", 1, out f, 0, IntPtr.Zero, 2);
            if (h == Fs.Bad) { int e = Marshal.GetLastWin32Error(); if (e != 2 && e != 18) { lock (Problems) Problems.Add("Sem acesso a " + dir); c.Err++; } return; }
            try
            {
                do
                {
                    if (Cancel) return;
                    if (f.Name == "." || f.Name == "..") continue;
                    var p = dir + "\\" + f.Name;
                    if ((f.Attr & Fs.Dir) != 0)
                    {
                        if ((f.Attr & Fs.Reparse) != 0) continue;   // junções antigas ("A minha música") e pastas de outros programas
                        if (skip != "" && p.StartsWith(skip, StringComparison.OrdinalIgnoreCase)) continue;
                        Walk(p, rel + "\\" + f.Name, c, into, skip);
                        continue;
                    }
                    long sz = ((long)f.SizeHigh << 32) | f.SizeLow;
                    if ((f.Attr & (Fs.Offline | Fs.RecallOpen | Fs.RecallAccess)) != 0) { c.Cloud++; continue; }   // só na nuvem (OneDrive): já está guardado lá
                    if (Junk.Contains(f.Name.ToLowerInvariant()) || f.Name.StartsWith("~$")) continue;
                    into.Add(new BkEnt { Src = p, Rel = rel + "\\" + f.Name, Size = sz, Cat = c });
                    c.Files++; c.Bytes += sz;
                }
                while (Fs.FindNextFile(h, out f));
            }
            finally { Fs.FindClose(h); }
        }

        /// <summary>Lê o que há para copiar em todos os perfis e categorias.</summary>
        public static void Scan()
        {
            if (Running) return;
            Running = true; Cancel = false; Phase = "A calcular o tamanho das pastas…";
            try
            {
                var cats = new List<BkCat>(); var e = new List<BkEnt>();
                string skip = Dest == "" ? "" : Dest.TrimEnd('\\');
                foreach (var p in Profiles())
                    for (int i = 0; i < Cats.Length && !Cancel; i++)
                    {
                        var c = new BkCat { User = p[0], Name = Cats[i], Profile = p[1] };
                        Cur = p[0] + " · " + Cats[i];
                        foreach (var r in Roots(p[1], i))
                        {
                            if (File.Exists(r[0]))
                            {
                                try { var fi = new FileInfo(r[0]); e.Add(new BkEnt { Src = r[0], Rel = "\\" + r[1], Size = fi.Length, Cat = c }); c.Files++; c.Bytes += fi.Length; } catch { }
                            }
                            else Walk(r[0], r[1] == "" ? "" : "\\" + r[1], c, e, skip);
                        }
                        cats.Add(c);
                    }
                lock (List) { List.Clear(); List.AddRange(cats); ents.Clear(); ents.AddRange(e); }
                Scanned = true; Done = false;
            }
            catch (Exception x) { lock (Problems) Problems.Add(x.Message); }
            finally { Running = false; Phase = ""; Cur = ""; Ver++; }
        }

        public static bool Want(BkCat c) { return Settings.Get("bak.u." + c.User, "1") == "1" && Settings.Get("bak.c." + Array.IndexOf(Cats, c.Name), Array.IndexOf(Cats, c.Name) == 5 ? "0" : "1") == "1"; }

        public static long Selected() { lock (List) return List.Where(Want).Sum(c => c.Bytes); }

        static string Clean(string s) { return Regex.Replace(s ?? "", @"[^\w\-]+", "_").Trim('_'); }

        /// <summary>Copia o que está escolhido para o destino e, se pedido, confirma lendo tudo outra vez.</summary>
        public static void Copy(bool verify)
        {
            if (Running || Dest == "") return;
            Running = true; Cancel = false; Done = false;
            lock (Problems) Problems.Clear();
            var t0 = DateTime.Now;
            try
            {
                List<BkEnt> todo; List<BkCat> cs;
                lock (List) { cs = List.Where(Want).ToList(); todo = ents.Where(x => cs.Contains(x.Cat)).ToList(); }
                foreach (var c in List) { c.S = cs.Contains(c) ? St.Corre : St.Parado; c.Done = 0; c.Err = 0; c.Bad = 0; c.Res = ""; }
                foreach (var x in todo) { x.Ok = false; x.Hash = null; }
                Total = todo.Sum(x => x.Size); DoneB = 0; FilesDone = 0;
                var proc = Clean(Settings.Get("processo"));
                Root = Path.Combine(Dest, "Copia_" + Clean(Environment.MachineName) + (proc == "" ? "" : "_" + proc) + "_" + t0.ToString("yyyy-MM-dd_HH-mm"));
                Fs.MkDirs(Root);
                Log.Add("INFO", "Cópia", "Início: " + todo.Count + " ficheiros, " + Fmt.Bytes(Total) + " para " + Root);
                var buf = new byte[1 << 20];
                Phase = "A copiar";
                var made = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var x in todo)
                {
                    if (Cancel) break;
                    Cur = x.Src; Ver++;
                    var dst = Path.Combine(Root, Clean(x.Cat.User), x.Cat.Name) + x.Rel;
                    var dd = dst.Substring(0, dst.LastIndexOf('\\'));
                    if (made.Add(dd)) Fs.MkDirs(dd);
                    string err = CopyOne(x.Src, dst, buf, out x.Hash);
                    if (err != null) { x.Cat.Err++; lock (Problems) Problems.Add(x.Src + " — " + err); }
                    else x.Cat.Done += x.Size;
                    DoneB += x.Size; FilesDone++;
                }
                int bad = 0, okv = 0;
                if (verify && !Cancel)
                {
                    Phase = "A verificar a cópia"; DoneB = 0; FilesDone = 0;
                    foreach (var x in todo)
                    {
                        if (Cancel) break;
                        if (x.Hash == null) { DoneB += x.Size; continue; }
                        Cur = x.Src; Ver++;
                        var dst = Path.Combine(Root, Clean(x.Cat.User), x.Cat.Name) + x.Rel;
                        string err; var h = HashFile(dst, out err);
                        if (h != null && h.SequenceEqual(x.Hash)) { x.Ok = true; okv++; }
                        else { bad++; x.Cat.Bad++; lock (Problems) Problems.Add(dst + " — " + (err ?? "o conteúdo copiado é diferente do original")); }
                        DoneB += x.Size; FilesDone++;
                    }
                }
                foreach (var c in cs)
                {
                    var n = todo.Count(x => x.Cat == c && x.Hash != null);
                    c.S = Cancel ? St.Interrompido : c.Bad > 0 ? St.Falhou : c.Err > 0 ? St.Aviso : St.Passou;
                    c.Res = n + " de " + c.Files + " ficheiros copiados (" + Fmt.Bytes(c.Done) + ")" + (c.Err > 0 ? " · " + c.Err + " não copiados" : "") + (verify && !Cancel ? (c.Bad > 0 ? " · " + c.Bad + " DIFERENTES na verificação" : " · verificados") : "") + (c.Cloud > 0 ? " · " + c.Cloud + " só na nuvem (OneDrive), não copiados" : "");
                }
                string ex = !Cancel && Settings.Get("bak.extra", "1") == "1" ? Extras(Root) : "";
                int copied = todo.Count(x => x.Hash != null), errs = todo.Count - copied;
                Summary = (Cancel ? "Cópia interrompida: " : "Cópia de segurança: ") + copied + " ficheiros (" + Fmt.Bytes(todo.Where(x => x.Hash != null).Sum(x => x.Size)) + ")" + (verify && !Cancel ? (bad == 0 ? ", todos verificados" : ", " + bad + " diferentes na verificação") : ", sem verificação") + (errs > 0 ? ", " + errs + " não copiados (em uso ou sem acesso)" : "") + (ex == "" ? "" : " · " + ex) + " · " + Fmt.Time(DateTime.Now - t0);
                try
                {
                    var sb = new StringBuilder("Caminho original;Tamanho;MD5;Verificado\r\n");
                    foreach (var x in todo.Where(y => y.Hash != null)) sb.Append(x.Src + ";" + x.Size + ";" + BitConverter.ToString(x.Hash).Replace("-", "").ToLowerInvariant() + ";" + (x.Ok ? "sim" : verify ? "NÃO" : "—") + "\r\n");
                    File.WriteAllText(Path.Combine(Root, "lista.csv"), sb.ToString(), new UTF8Encoding(true));
                }
                catch { }
                try
                {
                    var r = new List<string> { App.Name + " " + App.Version + " · cópia de segurança", "Computador: " + Environment.MachineName + " · " + SysInfo.Get("Equipamento"), "Cliente: " + Settings.Get("cliente") + " · processo " + Settings.Get("processo"), "Data: " + t0.ToString("dd/MM/yyyy HH:mm"), "", Summary, "" };
                    r.AddRange(cs.Select(c => c.User + " · " + c.Name + ": " + c.Res));
                    lock (Problems) if (Problems.Count > 0) { r.Add(""); r.Add("Problemas:"); r.AddRange(Problems); }
                    File.WriteAllLines(Path.Combine(Root, "relatorio.txt"), r.ToArray(), new UTF8Encoding(true));
                }
                catch { }
                Log.Add(bad > 0 ? "ERRO" : errs > 0 ? "AVISO" : "INFO", "Cópia", Summary);
                Done = true;
            }
            catch (Exception e) { lock (Problems) Problems.Add("Erro: " + e.Message); Summary = "A cópia parou: " + e.Message; Log.Add("ERRO", "Cópia", e.Message); Done = true; }
            finally { Running = false; Phase = ""; Cur = ""; Ver++; }
        }

        /// <summary>Redes Wi-Fi (com palavra-passe), impressoras e lista de programas, na pasta Sistema da cópia.</summary>
        static string Extras(string root)
        {
            var parts = new List<string>();
            try
            {
                Phase = "A guardar redes Wi-Fi, impressoras e programas"; Cur = ""; Ver++;
                var sys = Path.Combine(root, "Sistema"); var wf = Path.Combine(sys, "Redes Wi-Fi"); Directory.CreateDirectory(wf);
                var o = new StringBuilder();
                try { Drivers.Run("netsh.exe", "wlan export profile key=clear folder=\"" + wf + "\"", s => o.AppendLine(s)); } catch { }
                int nw = Directory.GetFiles(wf, "*.xml").Length;
                if (nw == 0) { try { Directory.Delete(wf); } catch { } } else { parts.Add(nw + " rede(s) Wi-Fi"); File.WriteAllText(Path.Combine(wf, "LEIA-ME.txt"), "Estes ficheiros têm as palavras-passe das redes Wi-Fi em texto. Para repor: " + App.Name + " > Cópia de segurança > Repor redes Wi-Fi, ou: netsh wlan add profile filename=\"<ficheiro>.xml\" user=all\r\nApague esta pasta depois de entregar o equipamento.", new UTF8Encoding(true)); }
                try { if (App.IsAdmin()) { var bk = BitLocker.Keys(); if (bk.Count > 0) { File.WriteAllText(Path.Combine(sys, "BitLocker - chave de recuperação.txt"), BitLocker.KeysText(bk), new UTF8Encoding(true)); parts.Add("chave do BitLocker (" + string.Join(", ", bk.Select(x => x[0]).Distinct().ToArray()) + ")"); } } } catch (Exception e) { Log.Add("AVISO", "Cópia", "Chave do BitLocker: " + e.Message); }
                try { var pr = Printers.List(); if (pr.Count > 0) { File.WriteAllLines(Path.Combine(sys, "impressoras.txt"), new[] { "Impressora\tEstado\tPredefinida\tPorta\tDriver" }.Concat(pr.Select(x => x[0] + "\t" + x[1] + "\t" + x[2] + "\t" + x[4] + "\t" + x[5])).ToArray(), new UTF8Encoding(true)); parts.Add(pr.Count + " impressora(s)"); } } catch { }
                try { var pg = Programs.List(); File.WriteAllLines(Path.Combine(sys, "programas.csv"), new[] { "Nome;Versão;Fabricante;Instalado em;Tipo" }.Concat(pg.Select(x => string.Join(";", new[] { x.Name, x.Ver, x.Pub, x.Date, x.Type }.Select(v => (v ?? "").Replace(";", ",")).ToArray()))).ToArray(), new UTF8Encoding(true)); parts.Add("lista de " + pg.Count(x => !x.Type.StartsWith("Extensão")) + " programas"); } catch { }
            }
            catch (Exception e) { lock (Problems) Problems.Add("Extras: " + e.Message); }
            return parts.Count == 0 ? "" : string.Join(", ", parts.ToArray()) + " guardados";
        }

        /// <summary>Volta a instalar as redes Wi-Fi guardadas numa cópia.</summary>
        public static string RestoreWifi(string dir)
        {
            var fs = Directory.GetFiles(dir, "*.xml", SearchOption.AllDirectories); int ok = 0; var bad = new List<string>();
            foreach (var f in fs) { var o = new StringBuilder(); int ec = -1; try { ec = Drivers.Run("netsh.exe", "wlan add profile filename=\"" + f + "\" user=all", s => o.AppendLine(s)); } catch { } if (ec == 0) ok++; else bad.Add(Path.GetFileNameWithoutExtension(f)); }
            Log.Add("INFO", "Cópia", "Redes Wi-Fi repostas: " + ok + " de " + fs.Length);
            return fs.Length == 0 ? "Essa pasta não tem redes Wi-Fi guardadas (ficheiros .xml)." : ok + " de " + fs.Length + " rede(s) Wi-Fi reposta(s)." + (bad.Count > 0 ? " Falharam: " + string.Join(", ", bad.ToArray()) + " (o serviço Wi-Fi está ligado?)" : "");
        }

        static string Why(int e) { return e == 32 || e == 33 ? "está aberto noutro programa" : e == 5 ? "sem acesso" : e == 112 ? "o destino ficou sem espaço" : e == 2 || e == 3 ? "já não existe" : new System.ComponentModel.Win32Exception(e).Message; }

        internal static string CopyOne(string src, string dst, byte[] buf, out byte[] hash)
        {
            hash = null;
            using (var hs = Fs.CreateFile(Fs.L(src), 0x80000000, 7, IntPtr.Zero, 3, 0x08000000, IntPtr.Zero))
            {
                if (hs.IsInvalid) return Why(Marshal.GetLastWin32Error());
                using (var hd = Fs.CreateFile(Fs.L(dst), 0x40000000, 0, IntPtr.Zero, 2, 0x08000000, IntPtr.Zero))
                {
                    if (hd.IsInvalid) return Why(Marshal.GetLastWin32Error());
                    try
                    {
                        using (var md = Md())
                        {
                            var fs = new FileStream(hs, FileAccess.Read, 1); var fd = new FileStream(hd, FileAccess.Write, 1);
                            int n; while ((n = fs.Read(buf, 0, buf.Length)) > 0) { if (Cancel) return "interrompido"; md.TransformBlock(buf, 0, n, null, 0); fd.Write(buf, 0, n); }
                            fd.Flush();
                            md.TransformFinalBlock(buf, 0, 0); hash = md.Hash;
                            long c, a, w; if (Fs.GetFileTime(hs, out c, out a, out w)) Fs.SetFileTime(hd, ref c, ref a, ref w);
                        }
                    }
                    catch (IOException e) { hash = null; return (e.HResult & 0xFFFF) == 112 ? "o destino ficou sem espaço" : e.Message; }
                }
            }
            return null;
        }

        static HashAlgorithm Md() { try { return MD5.Create(); } catch { return SHA1.Create(); } }

        /// <summary>Lê o ficheiro copiado do disco (sem cache do Windows) e calcula o MD5.</summary>
        internal static unsafe byte[] HashFile(string f, out string err)
        {
            err = null;
            using (var h = Fs.CreateFile(Fs.L(f), 0x80000000, 1, IntPtr.Zero, 3, 0x20000000 | 0x08000000, IntPtr.Zero))
            {
                if (h.IsInvalid) { err = "não foi possível abrir a cópia (" + Why(Marshal.GetLastWin32Error()) + ")"; return null; }
                const int N = 1 << 20;
                var raw = Marshal.AllocHGlobal(N + 4096);
                try
                {
                    byte* p = (byte*)(((long)raw + 4095) & ~4095L);
                    var tmp = new byte[N];
                    using (var md = Md())
                    {
                        int n;
                        while (true)
                        {
                            if (!Fs.ReadFile(h, p, N, out n, IntPtr.Zero)) { err = "erro de leitura na cópia (" + Why(Marshal.GetLastWin32Error()) + ")"; return null; }
                            if (n == 0) break;
                            Marshal.Copy((IntPtr)p, tmp, 0, n); md.TransformBlock(tmp, 0, n, null, 0);
                            if (n < N) break;
                        }
                        md.TransformFinalBlock(tmp, 0, 0); return md.Hash;
                    }
                }
                finally { Marshal.FreeHGlobal(raw); }
            }
        }
    }

    /// <summary>Página "Cópia de segurança".</summary>
    public class BackupPage : Page
    {
        readonly Btn go, dest, open, calc, wifi;
        readonly Note nt = new Note { Visible = true };
        readonly BoxP left = new BoxP("O que copiar"), right = new BoxP(), con = new BoxP("Problemas");
        readonly Grid grid = new Grid();
        readonly TextBox tx = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, WordWrap = true, BorderStyle = BorderStyle.None, Font = new Font("Consolas", 9f) };
        readonly List<CheckBox> users = new List<CheckBox>(), cats = new List<CheckBox>();
        readonly CheckBox verify = new CheckBox { Text = "Verificar a cópia no fim (lê tudo outra vez)", AutoSize = true }, extra = new CheckBox { Text = "Redes Wi-Fi, impressoras, lista de programas e chave do BitLocker", AutoSize = false, CheckAlign = ContentAlignment.TopLeft, TextAlign = ContentAlignment.TopLeft };
        readonly Label lu = new Label { Text = "UTILIZADORES", AutoSize = true }, lc = new Label { Text = "PASTAS", AutoSize = true }, ls = new Label { Text = "DO SISTEMA", AutoSize = true }, lv = new Label { Text = "VERIFICAÇÃO", AutoSize = true }, lt = new Label { Text = "DESTINO", AutoSize = true }, ld = new Label { AutoEllipsis = true };
        readonly Bar bar = new Bar();
        int ver = -1; bool started;

        public BackupPage()
        {
            Key = "bak"; Title = "Cópia de segurança"; Icon = "bak";
            calc = new Btn("Calcular", (o, e) => Scan());
            dest = new Btn("Escolher destino…", (o, e) => Pick());
            open = new Btn("Abrir destino", (o, e) => { var d = Backup.Root != "" && Directory.Exists(Backup.Root) ? Backup.Root : Backup.Dest; if (d != "" && Directory.Exists(d)) App.Open(d); });
            go = new Btn("Iniciar cópia", (o, e) => Go()).Primary();
            wifi = new Btn("Repor redes Wi-Fi", (o, e) => { using (var d = new FolderBrowserDialog { Description = Lang.T("Pasta da cópia com as redes Wi-Fi (Copia_…\\Sistema\\Redes Wi-Fi):"), SelectedPath = Backup.Root != "" ? Backup.Root : Backup.Dest, ShowNewFolderButton = false }) if (d.ShowDialog(FindForm()) == DialogResult.OK) { var dd = d.SelectedPath; nt.Text = "A repor as redes Wi-Fi…"; ThreadPool.QueueUserWorkItem(_ => { var r = Backup.RestoreWifi(dd); try { BeginInvoke(new Action(() => Msg.Show(FindForm(), r, MessageBoxButtons.OK, MessageBoxIcon.Information))); } catch { } }); } });
            Controls.AddRange(new Control[] { calc, dest, open, wifi, go, nt, left, right, con });
            foreach (var l in new[] { lu, lc, ls, lv, lt }) { l.Font = UI.F(7.75f, true); l.ForeColor = UI.Mut; l.BackColor = UI.Card; left.Controls.Add(l); }
            ld.Font = UI.F(8.5f); ld.ForeColor = UI.Ink; ld.BackColor = UI.Card; left.Controls.Add(ld);
            foreach (var p in Backup.Profiles()) { var u = p[0]; var c = Cb(u + "   (" + p[1] + ")", Settings.Get("bak.u." + u, "1") == "1"); c.CheckedChanged += (o, e) => { Settings.Set("bak.u." + u, c.Checked ? "1" : "0"); ver = -1; }; users.Add(c); }
            for (int i = 0; i < Backup.Cats.Length; i++) { int k = i; var c = Cb(Backup.Cats[i], Settings.Get("bak.c." + i, i == 5 ? "0" : "1") == "1"); c.CheckedChanged += (o, e) => { Settings.Set("bak.c." + k, c.Checked ? "1" : "0"); ver = -1; }; cats.Add(c); }
            verify.Checked = Settings.Get("bak.verify", "1") == "1"; verify.Font = UI.F(9f); verify.ForeColor = UI.Ink; verify.BackColor = UI.Card; verify.FlatStyle = FlatStyle.Flat; verify.CheckedChanged += (o, e) => Settings.Set("bak.verify", verify.Checked ? "1" : "0"); left.Controls.Add(verify);
            extra.Checked = Settings.Get("bak.extra", "1") == "1"; extra.Font = UI.F(9f); extra.ForeColor = UI.Ink; extra.BackColor = UI.Card; extra.FlatStyle = FlatStyle.Flat; extra.CheckedChanged += (o, e) => Settings.Set("bak.extra", extra.Checked ? "1" : "0"); left.Controls.Add(extra);
            left.Controls.Add(bar);
            right.Controls.Add(grid);
            tx.BackColor = UI.Card; tx.ForeColor = UI.Ink; con.Controls.Add(tx);
            Backup.Dest = Settings.Get("bak.dest");
            if (Backup.Dest != "" && !Directory.Exists(Backup.Dest)) Backup.Dest = "";
        }

        CheckBox Cb(string t, bool on) { var c = new CheckBox { Text = t, AutoSize = true, Font = UI.F(9f), ForeColor = UI.Ink, BackColor = UI.Card, FlatStyle = FlatStyle.Flat, Checked = on, AutoEllipsis = true }; left.Controls.Add(c); return c; }

        void Scan() { if (Backup.Running) return; new Thread(Backup.Scan) { IsBackground = true, Name = "cópia: calcular" }.Start(); }

        void Pick()
        {
            if (Backup.Running) return;
            using (var d = new FolderBrowserDialog { Description = Lang.T("Onde guardar a cópia (de preferência um disco externo ou uma pen):"), ShowNewFolderButton = true, SelectedPath = Backup.Dest })
                if (d.ShowDialog(FindForm()) == DialogResult.OK) { Backup.Dest = d.SelectedPath; Settings.Set("bak.dest", Backup.Dest); ver = -1; Scan(); }
        }

        void Go()
        {
            if (Backup.Running) { Backup.Cancel = true; return; }
            if (!Backup.Scanned) { Scan(); return; }
            if (Backup.Dest == "" || !Directory.Exists(Backup.Dest)) { Pick(); if (Backup.Dest == "") return; }
            long need = Backup.Selected(), free = Fs.Free(Backup.Dest);
            if (need == 0) { Msg.Show(FindForm(), "Não há nada escolhido para copiar.", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            if (free >= 0 && free < need + (64L << 20)) { Msg.Show(FindForm(), "O destino não tem espaço: são precisos " + Fmt.Bytes(need) + " e há " + Fmt.Bytes(free) + " livres.", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            string sys = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").ToUpperInvariant(), dd = Path.GetPathRoot(Backup.Dest).TrimEnd('\\').ToUpperInvariant();
            var q = dd == sys ? "Atenção: o destino está no mesmo disco que os dados (" + sys + "). Esta cópia não protege contra uma avaria ou troca do disco.\n\n" : "";
            if (Msg.Show(FindForm(), q + "Copiar " + Fmt.Bytes(need) + " para " + Backup.Dest + "?" + (verify.Checked ? "\n\nNo fim, a cópia é lida outra vez e comparada com o original." : ""), MessageBoxButtons.YesNo, dd == sys ? MessageBoxIcon.Warning : MessageBoxIcon.Question) != DialogResult.Yes) return;
            bool v = verify.Checked;
            new Thread(() => Backup.Copy(v)) { IsBackground = true, Name = "cópia de segurança" }.Start();
        }

        protected override void Lay()
        {
            int m = UI.S(18), g = UI.S(10), x = Width - m;
            foreach (var b in new[] { go, open, dest, calc, wifi }) { x -= b.Width; b.Location = new Point(x, UI.S(12)); x -= UI.S(6); }
            int w = Width - 2 * m, y = UI.S(54);
            nt.SetBounds(m, y, w, UI.S(48)); y += UI.S(48) + g;
            int h = Height - y - UI.S(14), lw = Math.Min(UI.S(400), (int)(w * .36));
            left.SetBounds(m, y, lw, h);
            int cw = lw - UI.S(28);
            int eh = Tr.MeasureText(Lang.T(extra.Text), extra.Font, new Size(cw - UI.S(20), 0), TextFormatFlags.WordBreak).Height + UI.S(4);
            // espaço fixo (títulos, sistema, verificação, destino, barra); se as pastas não cabem numa coluna, vão para duas
            int fix = UI.S(36 + 18 + 8 + 18 + 8 + 18 + 6 + 10 + 18 + 26 + 10 + 54 + 28) + Math.Max(UI.S(22), eh);
            bool two = h - fix < (users.Count + cats.Count) * UI.S(20) && cats.Count > 1;
            int rows = users.Count + (two ? (cats.Count + 1) / 2 : cats.Count);
            int yy = UI.S(36), st = Math.Max(UI.S(20), Math.Min(UI.S(25), (h - fix) / Math.Max(1, rows)));
            lu.Location = new Point(UI.S(14), yy); yy += UI.S(18);
            foreach (var c in users) { c.Location = new Point(UI.S(14), yy); c.MaximumSize = new Size(cw, 0); yy += st; }
            yy += UI.S(8); lc.Location = new Point(UI.S(14), yy); yy += UI.S(18);
            int c1 = (cw - UI.S(8)) * 11 / 20, c2 = cw - UI.S(8) - c1, cy = yy;
            for (int i = 0; i < cats.Count; i++)
            {
                var c = cats[i];
                if (two) { int col = i % 2; c.AutoSize = false; c.MaximumSize = Size.Empty; c.SetBounds(UI.S(14) + col * (c1 + UI.S(8)), cy, col == 0 ? c1 : c2, UI.S(20)); if (col == 1 || i == cats.Count - 1) cy += st; }
                else { c.AutoSize = true; c.MaximumSize = new Size(cw, 0); c.Location = new Point(UI.S(14), cy); cy += st; }
            }
            yy = cy;
            // o que copiar (utilizadores, pastas, sistema) separado da verificação e do destino
            yy += UI.S(8); ls.Location = new Point(UI.S(14), yy); yy += UI.S(18);
            extra.SetBounds(UI.S(14), yy, cw, Math.Max(UI.S(22), eh)); yy = extra.Bottom + UI.S(6);
            yy += UI.S(10); lv.Location = new Point(UI.S(14), yy); yy += UI.S(18);
            verify.Location = new Point(UI.S(14), yy); yy += UI.S(26);
            // destino a meio do espaço que sobra até à barra
            int dh = UI.S(18) + UI.S(36), bot = h - UI.S(28), dy = Math.Max(yy + UI.S(10), yy + (bot - yy - dh) / 2);
            lt.Location = new Point(UI.S(14), dy); ld.SetBounds(UI.S(14), dy + UI.S(18), cw, UI.S(36));
            bar.SetBounds(UI.S(14), h - UI.S(20), lw - UI.S(28), UI.S(7));
            int rx = m + lw + g, rw = w - lw - g, gh = Math.Max(UI.S(150), (int)(h * .62));
            right.SetBounds(rx, y, rw, gh); grid.SetBounds(UI.S(8), UI.S(8), rw - UI.S(16), gh - UI.S(16));
            con.SetBounds(rx, y + gh + g, rw, h - gh - g); tx.SetBounds(UI.S(14), UI.S(32), rw - UI.S(24), con.Height - UI.S(42));
        }

        public override void Shown2() { if (!started) { started = true; Scan(); } ver = -1; Tick(); }

        public override void Tick()
        {
            bool run = Backup.Running, copying = run && Backup.Phase != "" && !Backup.Phase.StartsWith("A calcular");
            var t = copying ? (Backup.Cancel ? "A parar…" : "Parar") : "Iniciar cópia";
            if (go.Text != t) { go.Text = t; go.IsPrimary = !copying; go.Danger = copying; go.Fit(); Lay(); go.Invalidate(); }
            foreach (var c in users.Concat(cats).Concat(new[] { verify, extra })) c.Enabled = !copying;
            calc.Enabled = dest.Enabled = !run;
            long sel = Backup.Selected(), free = Backup.Dest == "" ? -1 : Fs.Free(Backup.Dest);
            var ds = Backup.Dest == "" ? "ainda não escolhido (botão Escolher destino…)" : Backup.Dest + (free >= 0 ? "  ·  " + Fmt.Bytes(free) + " livres" : "");
            if (ld.Text != ds) ld.Text = ds;
            ld.ForeColor = Backup.Dest != "" && free >= 0 && free < sel ? UI.Red : UI.Ink;
            string s; Color f1 = UI.P2, f2 = UI.Acc;
            if (run && !copying) s = Backup.Phase + " " + Backup.Cur;
            else if (copying)
            {
                double pc = Backup.Total > 0 ? 100.0 * Backup.DoneB / Backup.Total : 0;
                s = Backup.Phase + ": " + pc.ToString("0") + "% · " + Fmt.Bytes(Backup.DoneB) + " de " + Fmt.Bytes(Backup.Total) + " · " + Backup.Cur;
            }
            else if (Backup.Done) { s = Backup.Summary + ". Pasta: " + Backup.Root; bool bad = Backup.List.Any(c => c.S == St.Falhou), warn = Backup.List.Any(c => c.S == St.Aviso || c.S == St.Interrompido); f1 = bad ? UI.RedL : warn ? UI.AmbL : UI.GrnL; f2 = bad ? UI.Red : warn ? UI.Amb : UI.Grn; }
            else if (!App.IsAdmin()) { s = "Sem modo de administrador só é possível copiar os dados do utilizador atual. Escolha as pastas, o destino (disco externo ou pen) e carregue em Iniciar cópia."; f1 = UI.AmbL; f2 = UI.Amb; }
            else s = "Copia os dados do cliente antes de reparar, formatar ou trocar o disco: " + Fmt.Bytes(sel) + " escolhidos. Ficheiros abertos noutros programas não são copiados (feche o Outlook e os browsers). Os ficheiros que só estão na nuvem (OneDrive) ficam de fora.";
            if (nt.Text != s) nt.Text = s;
            if (nt.F1 != f1 || nt.F2 != f2) { nt.F1 = f1; nt.F2 = f2; nt.Invalidate(); }
            bar.Visible = copying || Backup.Done; bar.Value = Backup.Total > 0 ? (double)Backup.DoneB / Backup.Total : 0; bar.Col = Backup.List.Any(c => c.S == St.Falhou) ? UI.Red : UI.Acc;
            if (ver == Backup.Ver && !copying) return;
            ver = Backup.Ver;
            List<BkCat> l; lock (Backup.List) l = Backup.List.Where(Backup.Want).ToList();
            grid.Fill(new[] { "Utilizador#60", "Pasta#125", "Ficheiros#55", "Tamanho#60", "Estado#65", "Resultado#220" }, l.Select(c => new[] { c.User, c.Name, c.Files.ToString("N0", App.Pt), Fmt.Bytes(c.Bytes), c.S == St.Parado ? (c.Files == 0 ? "Vazio" : "Por copiar") : c.S == St.Corre ? "A copiar" : HwTest.StN(c.S), c.Res != "" ? c.Res : c.Cloud > 0 ? c.Cloud + " ficheiro(s) só na nuvem ficam de fora" : "" }).ToList());
            string p; lock (Backup.Problems) p = Backup.Problems.Count == 0 ? (Backup.Done ? "Sem problemas." : "") : string.Join("\r\n", Backup.Problems.Take(500).ToArray()) + (Backup.Problems.Count > 500 ? "\r\n… e mais " + (Backup.Problems.Count - 500) : "");
            if (tx.Text != p) tx.Text = p;
        }
    }

    // ======================================================================= relatório de entrega
    public static class Delivery
    {
        /// <summary>Trabalho detetado nesta sessão, para o técnico confirmar.</summary>
        public static string Auto()
        {
            var l = new List<string>();
            if (Maint.Done) l.Add(Maint.Repair ? "Manutenção do Windows: reparação da imagem e dos ficheiros do sistema (DISM e SFC), limpeza e otimização do disco." : "Verificação do Windows (imagem, ficheiros do sistema e disco).");
            var su = Startup.Changes(); if (su != "") l.Add(su);
            var pc = Programs.Changes(); if (pc != "") l.Add(pc + ".");
            if (Backup.Done && Backup.Summary.StartsWith("Cópia de segurança")) l.Add(Backup.Summary.Split('·')[0].Trim() + ".");
            if (Drivers.Exported != "") l.Add("Cópia dos drivers guardada.");
            if (Drivers.Restored != "") l.Add("Drivers repostos.");
            if (NetFix.Done != "") l.Add(NetFix.Done + ".");
            if (NetMon.Done != "") l.Add(NetMon.Done + ".");
            if (Printers.Done != "") l.Add(Printers.Done + ".");
            if (Cleaner.Done != "") l.Add(Cleaner.Done + ".");
            if (Sec.Done != "") l.Add(Sec.Done + ".");
            if (Restore.Done != "") l.Add(Restore.Done + ".");
            if (PostInst.Done != "") l.Add(PostInst.Done + ".");
            return string.Join("\n", l.ToArray());
        }

        public static string Make(IEnumerable<HwTest> tests, string work)
        {
            var ts = tests.Where(t => t.State != St.Parado && t.State != St.Corre && !(t is FakeTest)).ToList();
            var st = ts.Any(t => t.State == St.Falhou) || Perif.AnyFail ? "Falhou" : ts.Any(t => t.State == St.Aviso) ? "Aviso" : ts.Any(t => t.State == St.Interrompido || t.State == St.Omitido) ? "Interrompido" : ts.Count > 0 ? "Passou" : "";
            string res = st == "Falhou" ? "Há problemas por resolver" : st == "Aviso" ? "Sem falhas, com pontos a rever" : st == "Interrompido" ? "Há testes por concluir" : st == "Passou" ? "Testes de entrega sem erros" : "Equipamento pronto a entregar";
            Func<string, string> H = Report.H;
            string cli = Settings.Get("cliente"), proc = Settings.Get("processo");
            History.Rec now = null, rec0 = null;
            try { now = History.Make(tests, res); now.Kind = "entrega"; rec0 = History.Reception(proc); } catch (Exception e) { Log.Add("AVISO", "Histórico", e.Message); }
            var b = new StringBuilder();
            b.Append("<!DOCTYPE html><html lang=\"pt-PT\"><head><meta charset=\"utf-8\"><meta name=\"ep-cliente\" content=\"" + H(cli) + "\"><meta name=\"ep-resultado\" content=\"" + H("Entrega · " + res) + "\"><title>Relatório de entrega" + (cli == "" ? "" : " — " + H(cli)) + "</title><!-- " + App.Name + " " + App.Version + " · Desenvolvido por eletropix.pt -->");
            b.Append(Report.Css + "<style>.wk{white-space:pre-line;border:1px solid #c3ccd4;border-left:5px solid #0c7d40;border-radius:8px;padding:10px 14px;font-size:10pt}.up{color:#0c7d40;font-weight:600}.dn{color:#ff2414;font-weight:600}</style></head><body><div class=\"bar\"><button onclick=\"print()\">Imprimir ou guardar em PDF</button></div><div class=\"pg\">");
            b.Append("<div class=\"hd\">" + Company.Img() + "<div class=\"t\"><h1>Relatório de entrega</h1><div class=\"sub\">" + Company.Pre() + "Trabalho realizado e comparação com a receção · " + H(App.Name) + " " + App.Version + "</div></div><div class=\"rt\"><b>" + DateTime.Now.ToString("dd/MM/yyyy HH:mm") + "</b>" + (proc == "" ? "" : "<br>Processo <b>" + H(proc) + "</b>") + Company.Right() + "</div></div><div class=\"bd\">");
            b.Append("<div class=\"r " + (st == "" ? "Passou" : st) + "\"><span>" + res + "</span><small>" + H(SysInfo.Get("Equipamento")) + (History.Serial == "" ? "" : " · n.º de série " + H(History.Serial)) + "</small></div>");
            var cl = new List<string[]>();
            foreach (var k in new[] { new[] { "cliente", "Cliente" }, new[] { "contacto", "Contacto" }, new[] { "processo", "N.º do processo" }, new[] { "avaria", "Avaria indicada" } }) if (Settings.Get(k[0]) != "") cl.Add(new[] { k[1], Settings.Get(k[0]) });
            if (rec0 != null) cl.Add(new[] { "Receção", rec0.When.ToString("dd/MM/yyyy HH:mm") + (rec0.Result == "" ? "" : " · " + rec0.Result) });
            if (cl.Count > 0) b.Append("<h2>Cliente</h2>" + Report.Tab(new[] { "", "" }, cl, "k"));
            if (!string.IsNullOrWhiteSpace(work)) b.Append("<h2>Trabalho realizado</h2><div class=\"wk\">" + H(work.Trim()).Replace("<br>", "\n") + "</div>");
            if (rec0 != null && now != null)
            {
                var cmp = History.Compare(rec0, now).Where(x => x[0] != "Resultado" && x[1] != x[2]).ToList();
                if (cmp.Count > 0)
                    b.Append("<h2>Antes e depois</h2>" + Report.Tab(new[] { "Medição", "Na receção (" + rec0.When.ToString("dd/MM") + ")", "Na entrega", "Evolução" }, cmp.Select(x => new[] { x[0], x[1], x[2], x[3] == "" ? (x[1] == x[2] ? "Igual" : "") : x[3] }).ToList())
                        .Replace("<td>Melhor</td>", "<td class=\"up\">▲ Melhor</td>").Replace("<td>Pior</td>", "<td class=\"dn\">▼ Pior</td>"));
                else b.Append("<h2>Antes e depois</h2><p class=\"n\" style=\"margin-top:4px\">Não há medições repetidas para comparar. Corra na entrega os mesmos testes da receção.</p>");
                if (rec0.Hw.Count > 0 && now.Hw.Count > 0)
                {
                    Func<History.Rec, string, List<string>> P = (r, k) => { var x = r.Hw.FirstOrDefault(y => y[0] == k); return x == null ? new List<string>() : x[1].Split(new[] { " + " }, StringSplitOptions.RemoveEmptyEntries).Select(s => Regex.Replace(s.Trim(), @"\s{2,}", " ")).ToList(); };
                    var ch = new List<string[]>();
                    foreach (var k in now.Hw.Select(x => x[0]).Concat(rec0.Hw.Select(x => x[0])).Distinct())
                    {
                        List<string> a = P(rec0, k), c = P(now, k), out1 = a.ToList(), in1 = c.ToList();
                        foreach (var s in a) if (in1.Remove(s)) out1.Remove(s);
                        if (out1.Count > 0 || in1.Count > 0) ch.Add(new[] { k, out1.Count == 0 ? "—" : string.Join("\n", out1.ToArray()), in1.Count == 0 ? "—" : string.Join("\n", in1.ToArray()) });
                    }
                    b.Append("<h2>Componentes trocados</h2>" + (ch.Count == 0 ? "<p class=\"n\" style=\"margin-top:4px\">Nenhum componente principal foi trocado (processador, memória, discos, placa gráfica, motherboard, bateria).</p>" : Report.Tab(new[] { "Componente", "Retirado", "Instalado" }, ch)));
                }
            }
            else b.Append("<p class=\"n\">Não há um teste de receção guardado para esta máquina" + (proc == "" ? "" : " (processo " + H(proc) + ")") + ": o relatório mostra só o estado na entrega.</p>");
            if (ts.Any(t => !t.ByFull)) b.Append("<h2>Testes na entrega</h2>" + Report.Tab(new[] { "Teste", "Resultado", "Duração", "Detalhe" }, ts.Where(t => !t.ByFull).Select(t => new[] { t.Name + " (" + t.Modes[t.RunMode] + ")", HwTest.StN(t.State), Fmt.Time(t.Elapsed), t.Verdict })));
            var pr = Perif.ReportRows(); if (pr.Count > 0) b.Append("<h2>Periféricos</h2>" + Report.Tab(new[] { "Item", "Resultado", "Detalhe" }, pr));
            if (Maint.Done) b.Append("<h2>Manutenção do Windows</h2>" + Report.Tab(new[] { "Tarefa", "Resultado", "Detalhe" }, Maint.ReportRows()));
            if (Backup.Done) b.Append("<h2>Cópia de segurança dos dados</h2>" + Report.Tab(new[] { "Utilizador", "Pasta", "Resultado" }, Backup.List.Where(c => c.S != St.Parado).Select(c => new[] { c.User, c.Name, c.Res })));
            try { var up = Upgrade.Rows(tests).Where(x => x[3] == "Alta").ToList(); if (up.Count > 0) b.Append("<h2>Recomendações para o futuro</h2>" + Report.Tab(new[] { "Componente", "Situação", "Sugestão" }, up.Select(x => new[] { x[0], x[1], x[2] }))); } catch { }
            b.Append("<p class=\"n\">O cliente declara que recebeu o equipamento a funcionar, nas condições descritas neste relatório.</p><div class=\"s\"><div>Técnico</div><div>Cliente</div></div></div>");
            b.Append("<div class=\"ft\"><i></i>Desenvolvido por <a href=\"https://eletropix.pt\">EletroPix.pt</a></div></div></body></html>");
            var f = Path.Combine(Report.Dir, "Relatorio_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + "_entrega.html");
            File.WriteAllText(f, Lang.Html(b.ToString()), new UTF8Encoding(true));
            Log.Add("INFO", "Relatório", "Entrega guardada em " + f);
            if (now != null) { now.Report = Path.GetFileName(f); History.Save(now); }
            return f;
        }

        /// <summary>Janela para o técnico escrever ou confirmar o trabalho feito.</summary>
        public static string Ask(IWin32Window owner)
        {
            using (var f = new Form())
            {
                f.Text = App.Name + " · Relatório de entrega"; f.Font = UI.F(9.5f); f.BackColor = UI.Card; f.ForeColor = UI.Ink; f.FormBorderStyle = FormBorderStyle.FixedDialog; f.MaximizeBox = f.MinimizeBox = false; f.ShowInTaskbar = false; f.StartPosition = FormStartPosition.CenterParent;
                f.ClientSize = new Size(UI.S(620), UI.S(400));
                var l = new Label { Text = "Trabalho realizado (vai para o relatório; uma linha por tarefa). O que a aplicação detetou já está escrito: confirme ou acrescente.", Location = new Point(UI.S(18), UI.S(14)), Size = new Size(UI.S(584), UI.S(40)), ForeColor = UI.Ink };
                var auto = Auto(); var saved = Settings.Get("trabalho");
                var txt = saved;
                foreach (var a in auto.Split('\n').Where(x => x.Trim() != "")) if (!txt.Contains(a.Trim())) txt = (txt.Trim() + "\n" + a.Trim()).Trim();
                var t = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true, Text = txt.Replace("\n", "\r\n"), Location = new Point(UI.S(18), UI.S(58)), Size = new Size(UI.S(584), UI.S(280)), BorderStyle = BorderStyle.FixedSingle, BackColor = UI.P2, ForeColor = UI.Ink, Font = UI.F(9.5f) };
                string r = null;
                var ok = new Btn("Criar relatório", (o, e) => { r = t.Text.Replace("\r", ""); Settings.Set("trabalho", r); f.Close(); }).Primary();
                var no = new Btn("Cancelar", (o, e) => f.Close());
                no.Location = new Point(f.ClientSize.Width - UI.S(18) - no.Width, UI.S(352)); ok.Location = new Point(no.Left - UI.S(8) - ok.Width, UI.S(352));
                f.Controls.AddRange(new Control[] { l, t, ok, no });
                f.Shown += (o, e) => { t.SelectionStart = t.TextLength; t.Focus(); };
                f.ShowDialog(owner);
                return r;
            }
        }
    }
}
