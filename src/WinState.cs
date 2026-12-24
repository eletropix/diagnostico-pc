// Estado do Windows (versão, ativação, drivers em falta, atualizações pendentes, arranque, antivírus, espaço)
// e relatório de bateria do Windows (powercfg /batteryreport) para o relatório.
// Desenvolvido por eletropix.pt
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Xml;
using Microsoft.Win32;

namespace HardTest
{
    public static class WinState
    {
        static List<string[]> rows = new List<string[]>(), upd = new List<string[]>();   // área, item, valor, estado (OK / Aviso / Erro / "")
        static int started, updStarted;
        public static volatile int Ver;
        public static volatile bool Done, UpdDone;
        public static string Updates = "a verificar…";

        public static List<string[]> Rows { get { List<string[]> r; lock (rows) r = rows.Concat(upd).ToList(); var md = MemDiag.Row(); if (md != null) r.Add(md); r.AddRange(Maint.StateRows()); return r; } }
        /// <summary>Leitura rápida (segundos). Corre ao abrir a aplicação.</summary>
        public static void Ensure() { if (Interlocked.Exchange(ref started, 1) == 0) new Thread(Load) { IsBackground = true, Name = "estado do Windows" }.Start(); }
        /// <summary>Também procura atualizações no Windows Update (pesado: só quando se abre a página ou o diagnóstico de entrada).</summary>
        public static void EnsureUpdates() { Ensure(); if (Interlocked.Exchange(ref updStarted, 1) == 0) new Thread(LoadUpdates) { IsBackground = true, Name = "Windows Update" }.Start(); }
        public static void Reload() { if (!Done || updStarted == 1 && !UpdDone) return; Done = UpdDone = false; started = updStarted = 0; BootInfo.Loaded = Reliab.Loaded = false; EnsureUpdates(); }

        static void Put(List<string[]> l) { lock (rows) rows = l; Ver++; }
        static void PutU(List<string[]> l) { lock (rows) upd = l; Ver++; }

        static RegistryKey Lm(string p) { try { return RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(p); } catch { return null; } }
        static object RV(RegistryKey k, string n) { try { return k == null ? null : k.GetValue(n); } catch { return null; } }

        static void Load()
        {
            var l = new List<string[]>();
            Action<string, string, string, string> A = (a, i, v, s) => { lock (l) l.Add(new[] { a, i, v ?? "", s ?? "" }); };
            Try(() => Windows(A));
            Try(() => Activation(A));
            Try(() => License.Load(A));
            Try(() => Office(A));
            Try(() => Cmos(A));
            Try(() => Security(A));
            Put(l.ToList());
            Try(() => Devices(A));
            Try(() => Reboot(A));
            Try(() => Disks(A));
            Try(() => Startup(A));
            Try(() => { var pl = Programs.List(); int u = pl.Count(x => x.Flag == "Indesejado"), r = pl.Count(x => x.Flag == "Rever"); A("Software", "Programas indesejados ou a rever", u + r == 0 ? "nenhum" : u + " indesejado(s), " + r + " a rever (ver Programas instalados)", u > 0 ? "Erro" : r > 0 ? "Aviso" : "OK"); });
            Try(() => LastUpdate(A));
            Try(() => MemDiag.Load());
            Try(() => { var b = BootInfo.Row(); A("Windows", b[0], b[1], b[2]); });
            Try(() => { var b = Reliab.Row(); A("Windows", b[0], b[1], b[2]); });
            Try(() => { var c = StoreCheck.Controller(); if (c != null) A("Discos", c[0], c[1], c[2]); foreach (var i in StoreCheck.Read()) A("Discos", "Disco " + i.N + ": " + i.Name, i.Value, i.State); });
            Put(l.ToList());
            Done = true;
        }

        static void LoadUpdates()
        {
            var ul = new List<string[]>();
            Action<string, string, string, string> U = (a, i, v, s) => ul.Add(new[] { a, i, v ?? "", s ?? "" });
            PutU(new List<string[]> { new[] { "Atualizações", "Atualizações pendentes", "a procurar no Windows Update…", "" } });
            Try(() => PendingUpdates(U));
            UpdDone = true;
            PutU(ul);
        }

        static void Try(Action a) { try { a(); } catch (Exception e) { Log.Add("AVISO", "Windows", e.Message); } }

        static void Windows(Action<string, string, string, string> A)
        {
            string cap = "", arch = "";
            foreach (var o in Wmi.C("Win32_OperatingSystem", "Caption,OSArchitecture,LastBootUpTime"))
            {
                cap = o.S("Caption").Replace("Microsoft ", ""); arch = o.S("OSArchitecture");
                try
                {
                    var up = DateTime.Now - System.Management.ManagementDateTimeConverter.ToDateTime(o.S("LastBootUpTime"));
                    A("Windows", "Ligado há", (int)up.TotalDays + " dia(s) e " + up.Hours + " h", up.TotalDays > 14 ? "Aviso" : "OK");
                }
                catch { }
            }
            var k = Lm(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            string dv = "" + RV(k, "DisplayVersion"), cb = "" + RV(k, "CurrentBuild"), ubr = "" + RV(k, "UBR");
            int b; int.TryParse(cb, out b);
            string st = "OK", note = "";
            if (b > 0 && b < 22000) { st = "Aviso"; note = " · o Windows 10 deixou de ter atualizações em 14/10/2025 (salvo ESU)"; }
            else if (b >= 22000 && b < 26100) { st = "Aviso"; note = " · versão do Windows 11 já sem atualizações: atualizar"; }
            A("Windows", "Versão", cap + (dv == "" ? "" : " " + dv) + " (build " + cb + (ubr == "" ? "" : "." + ubr) + ", " + arch + ")" + note, st);
            var p = Proc.Run("powercfg", "/getactivescheme", 8000) ?? "";
            int i = p.IndexOf('('), j = p.LastIndexOf(')');
            if (i > 0 && j > i) A("Windows", "Plano de energia", p.Substring(i + 1, j - i - 1), "");
            var fs = RV(Lm(@"SYSTEM\CurrentControlSet\Control\Session Manager\Power"), "HiberbootEnabled");
            if (fs != null) A("Windows", "Arranque rápido", Convert.ToInt32(fs) == 1 ? "ligado (o PC não reinicia de facto ao desligar)" : "desligado", "");
        }

        static void Activation(Action<string, string, string, string> A)
        {
            var l = Wmi.Q(@"root\cimv2", "SELECT Name,Description,LicenseStatus FROM SoftwareLicensingProduct WHERE ApplicationID='55c92734-d682-4d71-983e-d6ec3f16059f' AND PartialProductKey IS NOT NULL");
            if (l.Count == 0) { A("Windows", "Ativação", "sem licença instalada", "Erro"); return; }
            foreach (var o in l)
            {
                int s = (int)o.N("LicenseStatus");
                string[] n = { "Não ativado", "Ativado", "Período inicial (por ativar)", "Período adicional", "Licença não original", "Não ativado (notificação)", "Período prolongado" };
                var d = o.S("Description");
                string ch = d.Contains("OEM") ? "OEM" : d.Contains("RETAIL") ? "Retail" : d.Contains("VOLUME_KMS") ? "Volume (KMS)" : d.Contains("VOLUME_MAK") ? "Volume (MAK)" : "";
                A("Windows", "Ativação", (s >= 0 && s < n.Length ? n[s] : "estado " + s) + (ch == "" ? "" : " · licença " + ch), s == 1 ? "OK" : s == 0 || s == 5 || s == 4 ? "Erro" : "Aviso");
            }
        }

        /// <summary>Office: produtos com chave no SPP (2013 em diante; 2010 no OSPP) e Microsoft 365 por conta (Click-to-Run).</summary>
        static void Office(Action<string, string, string, string> A)
        {
            var l = new List<string[]>();   // nome, canal, estado
            Action<string, string> Q = (ns, q) => { try { foreach (var o in Wmi.Q(ns, q)) l.Add(new[] { o.S("Name"), o.S("Description"), ((int)o.N("LicenseStatus")).ToString() }); } catch { } };
            Q(@"root\cimv2", "SELECT Name,Description,LicenseStatus FROM SoftwareLicensingProduct WHERE ApplicationID='0ff1ce15-a989-479d-af46-f275c6370663' AND PartialProductKey IS NOT NULL");
            if (l.Count == 0) Q(@"root\cimv2", "SELECT Name,Description,LicenseStatus FROM OfficeSoftwareProtectionProduct WHERE ApplicationID='59a52881-a989-479d-af46-f275c6370663' AND PartialProductKey IS NOT NULL");
            string c2r = "" + RV(Lm(@"SOFTWARE\Microsoft\Office\ClickToRun\Configuration"), "ProductReleaseIds");
            OfficeName = "";
            var ok = l.Where(x => x[2] == "1").ToList();
            if (ok.Count > 0)
            {
                OfficeName = string.Join(", ", ok.Select(x => OfName(x[0])).Distinct().ToArray());
                A("Licença", "Office", "Ativado · " + OfficeName + string.Join("", ok.Select(x => OfCh(x[1])).Distinct().Where(x => x != "").Take(1).Select(x => " · licença " + x).ToArray()), "OK");
                return;
            }
            bool sub = c2r.IndexOf("O365", StringComparison.OrdinalIgnoreCase) >= 0;
            if (sub && OfAccount()) { OfficeName = "Microsoft 365"; A("Licença", "Office", "Microsoft 365 · subscrição ligada a uma conta Microsoft neste utilizador", "OK"); return; }
            if (l.Count == 0 && c2r == "") { A("Licença", "Office", "não instalado", ""); return; }
            OfficeName = l.Count > 0 ? OfName(l[0][0]) : c2r.Split(',')[0];
            A("Licença", "Office", "Não ativado · " + OfficeName + (sub ? " (inicie sessão com a conta da subscrição)" : " (introduza a chave ou inicie sessão no Word)"), "Aviso");
        }
        public static string OfficeName = "";
        static bool OfAccount()
        {
            try { var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Office\Licenses"); if (Directory.Exists(d) && Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).Any()) return true; } catch { }
            try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Office\16.0\Common\Licensing\LicensingNext")) if (k != null && k.GetValueNames().Any(n => n.IndexOf("o365", StringComparison.OrdinalIgnoreCase) >= 0)) return true; } catch { }
            return false;
        }
        /// <summary>"Office 21, Office21ProPlus2021MSDNR_Retail edition" → "Office 2021 Professional Plus".</summary>
        static string OfName(string n)
        {
            int c = n.IndexOf(','); var s = (c >= 0 ? n.Substring(c + 1) : n).Trim();
            if (s.EndsWith(" edition")) s = s.Substring(0, s.Length - 8);
            int u = s.IndexOf('_'); if (u > 0) s = s.Substring(0, u);
            var m = System.Text.RegularExpressions.Regex.Match(s, @"^Office(\d\d)(.*)$"); string ver = m.Success ? m.Groups[1].Value : ""; if (m.Success) s = m.Groups[2].Value;
            var y = System.Text.RegularExpressions.Regex.Match(s, @"20\d\d"); string year = y.Success ? y.Value : ver == "16" ? "2016" : ver == "15" ? "2013" : ver == "14" ? "2010" : "";
            if (y.Success) s = s.Substring(0, y.Index);
            if (s.StartsWith("O365")) return s.Contains("ProPlus") ? "Microsoft 365 Apps" : s.Contains("Business") ? "Microsoft 365 Business" : "Microsoft 365";
            string[][] map = { new[] { "ProPlus", "Professional Plus" }, new[] { "HomeBusiness", "Home & Business" }, new[] { "HomeStudent", "Home & Student" }, new[] { "Professional", "Professional" }, new[] { "Standard", "Standard" }, new[] { "Personal", "Personal" } };
            string ed = s; foreach (var p in map) if (s.StartsWith(p[0])) { ed = p[1]; break; }
            return ("Office " + year + " " + ed).Replace("  ", " ").Trim();
        }
        static string OfCh(string d)
        {
            return d.Contains("TIMEBASED_SUB") ? "subscrição" : d.Contains("OEM") ? "OEM" : d.Contains("RETAIL") ? "Retail" : d.Contains("KMS") ? "Volume (KMS)" : d.Contains("MAK") ? "Volume (MAK)" : "";
        }

        static void Security(Action<string, string, string, string> A)
        {
            var sb = Lm(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State");
            var v = RV(sb, "UEFISecureBootEnabled");
            // com o modo do Windows (UEFI/legado) e a tabela do disco (GPT/MBR) diz se dá para ligar já ou o que fazer antes
            int fw = Win11.Firmware(); string ds = Win11.SysDiskStyle();
            bool sbOn = sb != null && v != null && Convert.ToInt32(v) == 1;
            string mode = (fw == 2 ? "Windows em UEFI" : fw == 1 ? "Windows em modo legado (CSM)" : "modo de arranque desconhecido") + (ds == "" ? "" : ", disco " + ds);
            string sbv, sbs;
            if (sbOn) { sbv = "ligado (" + mode + ")"; sbs = "OK"; }
            else if (fw == 2 && ds != "MBR") { sbv = "desligado · " + mode + ": pode ligá-lo já na BIOS (Arranque Seguro / Secure Boot, com as chaves de fábrica), sem reinstalar" + (BitLocker.AnyOn ? "; guarde antes a chave do BitLocker" : ""); sbs = "Aviso"; }
            else if (fw == 1 && ds == "MBR") { sbv = "desligado · " + mode + ": primeiro converta o disco para GPT sem perder dados (mbr2gpt /convert /allowFullOS, como administrador), depois na BIOS mude para UEFI, desligue o CSM e ligue o Arranque Seguro" + (BitLocker.AnyOn ? "; suspenda antes o BitLocker e guarde a chave" : ""); sbs = "Aviso"; }
            else if (fw == 1) { sbv = "desligado · " + mode + ": na BIOS mude para UEFI, desligue o CSM e ligue o Arranque Seguro"; sbs = "Aviso"; }
            else { sbv = sb == null ? "BIOS legado ou sem informação (" + mode + ")" : "desligado (" + mode + ")"; sbs = sb == null ? "" : "Aviso"; }
            A("Segurança", "Secure Boot", sbv, sbs);
            var tpm = Wmi.Q(@"root\CIMV2\Security\MicrosoftTpm", "SELECT * FROM Win32_Tpm");
            if (tpm.Count > 0) { var t = tpm[0]; A("Segurança", "TPM", (t.S("IsEnabled_InitialValue") == "True" ? "ativo" : "desativado") + ", versão " + t.S("SpecVersion").Split(',')[0], t.S("IsEnabled_InitialValue") == "True" ? "OK" : "Aviso"); }
            else A("Segurança", "TPM", App.IsAdmin() ? "não encontrado" : "sem acesso (precisa de administrador)", App.IsAdmin() ? "Aviso" : "");
            var av = Antivirus();
            if (!App.IsAdmin()) A("Segurança", "BitLocker", "sem acesso (precisa de administrador)", "");
            else
            {
                var bl = BitLocker.State;
                if (!bl.Any(x => x.Value != "Desligado")) A("Segurança", "BitLocker", "desligado (discos sem encriptação)", "");
                foreach (var x in bl.Where(x => x.Value != "Desligado"))
                    A("Segurança", "BitLocker " + x.Key, x.Value == "Ativo" ? "ativo (disco encriptado) · antes de mexer na BIOS, TPM ou placa tenha a chave de recuperação (botão Chave do BitLocker; a cópia de segurança também a guarda)" : x.Value.ToLowerInvariant() + " · a chave está acessível sem proteção: retome a proteção no Painel de Controlo > BitLocker", x.Value == "Ativo" ? "" : "Aviso");
            }
            if (av.Count(x => !x.Stale) == 0) A("Segurança", "Antivírus", "nenhum registado", "Aviso");
            foreach (var a in av)
            {
                if (a.Stale) { A("Segurança", "Antivírus", a.Name + " · registo antigo: o programa já não está instalado (o Windows ainda o lista)", ""); continue; }
                int s = a.State;
                bool on = ((s >> 12) & 0xF) == 1, upd = ((s >> 4) & 0xF) == 0;
                A("Segurança", "Antivírus", a.Name + " · " + (on ? "ativo" : "desligado") + (on ? upd ? ", atualizado" : ", desatualizado" : ""), on && upd ? "OK" : on ? "Aviso" : "");
            }
        }

        /// <summary>Pilha da BIOS (CR2032): com ela gasta, o relógio volta a uma data antiga em cada arranque com o PC desligado da tomada
        /// e o Windows regista a mudança de hora (Kernel-General 1) de uma data anterior à BIOS para a atual. Com sensores, lê também a tensão VBAT.</summary>
        static void Cmos(Action<string, string, string, string> A)
        {
            DateTime bios = DateTime.MinValue;
            foreach (var b in Wmi.C("Win32_BIOS", "ReleaseDate")) { var d = b.S("ReleaseDate"); DateTime x; if (d.Length >= 8 && DateTime.TryParseExact(d.Substring(0, 8), "yyyyMMdd", null, DateTimeStyles.None, out x)) bios = x; }
            DateTime lim = bios == DateTime.MinValue ? new DateTime(2012, 1, 1) : (bios.AddDays(2) > new DateTime(2012, 1, 1) ? bios.AddDays(2) : new DateTime(2012, 1, 1));
            int n = 0; DateTime last = DateTime.MinValue, lastOld = DateTime.MinValue;
            try
            {
                var q = new System.Diagnostics.Eventing.Reader.EventLogQuery("System", System.Diagnostics.Eventing.Reader.PathType.LogName,
                    "*[System[Provider[@Name='Microsoft-Windows-Kernel-General'] and EventID=1 and TimeCreated[timediff(@SystemTime) <= 15552000000]]]");
                using (var r = new System.Diagnostics.Eventing.Reader.EventLogReader(q))
                    for (var e = r.ReadEvent(); e != null; e = r.ReadEvent())
                        using (e)
                        {
                            var xml = e.ToXml();
                            var mo = System.Text.RegularExpressions.Regex.Match(xml, "Name='OldTime'>([^<]+)<"); var mn = System.Text.RegularExpressions.Regex.Match(xml, "Name='NewTime'>([^<]+)<");
                            DateTime o, nw;
                            if (!mo.Success || !mn.Success || !DateTime.TryParse(mo.Groups[1].Value, null, DateTimeStyles.RoundtripKind, out o) || !DateTime.TryParse(mn.Groups[1].Value, null, DateTimeStyles.RoundtripKind, out nw)) continue;
                            if (o < lim && (nw - o).TotalDays > 30) { n++; if (e.TimeCreated.HasValue && e.TimeCreated.Value > last) { last = e.TimeCreated.Value; lastOld = o; } }
                        }
            }
            catch (Exception x) { A("Placa", "Pilha da BIOS (CMOS)", "registo de eventos não lido: " + x.Message, ""); return; }
            string vb = ""; bool low = false;
            foreach (var s in Sensors.Now.Rows.Where(x => x.Type == "Tensão" && (x.Name.IndexOf("VBAT", StringComparison.OrdinalIgnoreCase) >= 0 || x.Name.IndexOf("CMOS", StringComparison.OrdinalIgnoreCase) >= 0) && x.V > 1 && x.V < 4))
            { vb = " · tensão " + s.V.ToString("0.00", App.Pt) + " V"; low = s.V < 2.7; }
            if (n > 0) A("Placa", "Pilha da BIOS (CMOS)", "provavelmente gasta: o relógio voltou para " + lastOld.ToLocalTime().ToString("dd/MM/yyyy") + " no arranque (" + n + " vez(es) em 6 meses, a última em " + last.ToString("dd/MM/yyyy") + ")" + vb + ". Trocar a pilha CR2032 e acertar a data na BIOS." + BitLocker.BiosNote(), "Aviso");
            else if (low) A("Placa", "Pilha da BIOS (CMOS)", "tensão baixa" + vb + ": trocar a pilha CR2032 em breve", "Aviso");
            else A("Placa", "Pilha da BIOS (CMOS)", "sem sinais de pilha gasta (o relógio não voltou atrás nos arranques dos últimos 6 meses" + (vb == "" ? "" : ";" + vb.Substring(2)) + ")", "OK");
        }

        public class Av { public string Name; public int State; public bool Stale; }
        /// <summary>Antivírus registados no Centro de Segurança. Stale = o programa foi desinstalado mas o registo ficou (acontece com o Avast, AVG, McAfee…).</summary>
        public static List<Av> Antivirus()
        {
            var l = new List<Av>();
            foreach (var a in Wmi.Q(@"root\SecurityCenter2", "SELECT displayName,productState,pathToSignedProductExe,pathToSignedReportingExe FROM AntiVirusProduct"))
            {
                Func<string, bool> gone = p => { p = Environment.ExpandEnvironmentVariables((p ?? "").Trim().Trim('"')); return p.Length > 3 && p[1] == ':' && !File.Exists(p); };
                string pe = a.S("pathToSignedProductExe"), re = a.S("pathToSignedReportingExe");
                l.Add(new Av { Name = a.S("displayName"), State = (int)a.N("productState"), Stale = gone(pe) && (re == "" || gone(re)) });
            }
            return l;
        }

        static void Devices(Action<string, string, string, string> A)
        {
            var pn = Wmi.C("Win32_PnPEntity", "Name,PNPClass,ConfigManagerErrorCode,DeviceID", "ConfigManagerErrorCode<>0").Where(x => (int)x.N("ConfigManagerErrorCode") != 45).ToList();
            int miss = 0;
            foreach (var x in pn)
            {
                int c = (int)x.N("ConfigManagerErrorCode");
                if (c == 28) miss++;
                var n = x.S("Name"); if (n == "") n = x.S("DeviceID");
                A("Drivers", n, BoardTest.PnpE(c) + " (código " + c + ")", c == 22 ? "" : c == 28 ? "Erro" : "Aviso");
            }
            if (pn.Count == 0) A("Drivers", "Dispositivos", "todos a funcionar, sem drivers em falta", "OK");
            else if (miss > 0) A("Drivers", "Drivers em falta", miss + " dispositivo(s)", "Erro");
        }

        static void Reboot(Action<string, string, string, string> A)
        {
            var why = new List<string>();
            if (Lm(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending") != null) why.Add("componentes do Windows");
            if (Lm(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired") != null) why.Add("Windows Update");
            var pf = RV(Lm(@"SYSTEM\CurrentControlSet\Control\Session Manager"), "PendingFileRenameOperations") as string[];
            if (pf != null && pf.Length > 0) why.Add("ficheiros por substituir");
            A("Atualizações", "Reinício pendente", why.Count == 0 ? "não" : "sim (" + string.Join(", ", why.ToArray()) + ")", why.Count == 0 ? "OK" : "Aviso");
        }

        static void Disks(Action<string, string, string, string> A)
        {
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                    double free = d.AvailableFreeSpace, tot = d.TotalSize, pct = 100 * free / tot;
                    A("Espaço", "Disco " + d.Name.TrimEnd('\\'), Fmt.DiskBytes(free) + " livres de " + Fmt.DiskBytes(tot) + " (" + pct.ToString("0", App.Pt) + "%)", pct < 5 || free < 5e9 ? "Erro" : pct < 12 || free < 15e9 ? "Aviso" : "OK");
                }
                catch { }
            }
        }

        static void Startup(Action<string, string, string, string> A)
        {
            var items = new List<string[]>();   // nome, comando, ativo
            Action<RegistryKey, string, string> Run = (root, path, appr) =>
            {
                try
                {
                    using (var k = root.OpenSubKey(path))
                    using (var ap = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\" + appr))
                        if (k != null) foreach (var n in k.GetValueNames()) { if (n == "") continue; var b = ap == null ? null : ap.GetValue(n) as byte[]; items.Add(new[] { n, "" + k.GetValue(n), b != null && b.Length > 0 && (b[0] & 1) == 1 ? "0" : "1" }); }
                }
                catch { }
            };
            var cu = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
            var lm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            Run(cu, @"Software\Microsoft\Windows\CurrentVersion\Run", "Run");
            Run(lm, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "Run");
            Run(lm, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", "Run32");
            foreach (var dir in new[] { Environment.GetFolderPath(Environment.SpecialFolder.Startup), Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup) })
                try
                {
                    using (var ap = (dir.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)) ? cu : lm).OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder"))
                        foreach (var f in Directory.GetFiles(dir).Where(x => !x.EndsWith("desktop.ini", StringComparison.OrdinalIgnoreCase)))
                        { var b = ap == null ? null : ap.GetValue(Path.GetFileName(f)) as byte[]; items.Add(new[] { Path.GetFileNameWithoutExtension(f), f, b != null && b.Length > 0 && (b[0] & 1) == 1 ? "0" : "1" }); }
                }
                catch { }
            int on = items.Count(x => x[2] == "1");
            A("Arranque", "Programas no arranque", on + " ativo(s), " + (items.Count - on) + " desativado(s)", on > 12 ? "Aviso" : "OK");
            foreach (var x in items.OrderBy(x => x[2] == "1" ? 0 : 1).ThenBy(x => x[0]))
            {
                var c = x[1].Trim('"');
                A("Arranque", x[0], (x[2] == "1" ? "ativo" : "desativado") + (c.Trim() == "" ? "" : " · " + (c.Length > 110 ? c.Substring(0, 110) + "…" : c)), "");
            }
        }

        static void LastUpdate(Action<string, string, string, string> A)
        {
            DateTime best = DateTime.MinValue; string kb = "";
            foreach (var q in Wmi.C("Win32_QuickFixEngineering", "HotFixID,InstalledOn"))
            {
                DateTime d;
                if (DateTime.TryParse(q.S("InstalledOn"), CultureInfo.InvariantCulture, DateTimeStyles.None, out d) || DateTime.TryParse(q.S("InstalledOn"), out d))
                    if (d > best && d <= DateTime.Now.AddDays(1)) { best = d; kb = q.S("HotFixID"); }
            }
            if (best > DateTime.MinValue) A("Atualizações", "Última atualização instalada", best.ToString("dd/MM/yyyy") + " (" + kb + ")", (DateTime.Now - best).TotalDays > 60 ? "Aviso" : "OK");
        }

        /// <summary>Atualizações por instalar (Windows Update), pela API do próprio Windows. Pode demorar um ou dois minutos.</summary>
        static void PendingUpdates(Action<string, string, string, string> A)
        {
            object res = null; Exception ex = null;
            var th = new Thread(() =>
            {
                try
                {
                    var t = Type.GetTypeFromProgID("Microsoft.Update.Session");
                    var s = Activator.CreateInstance(t);
                    var se = Inv(s, "CreateUpdateSearcher");
                    res = Inv(se, "Search", "IsInstalled=0 and IsHidden=0");
                }
                catch (Exception e) { ex = e.InnerException ?? e; }
            }) { IsBackground = true };
            th.SetApartmentState(ApartmentState.STA);
            th.Start();
            if (!th.Join(150000)) { Updates = "sem resposta do Windows Update"; A("Atualizações", "Atualizações pendentes", "o Windows Update não respondeu em 2 min 30 s", "Aviso"); return; }
            if (ex != null || res == null) { Updates = "não verificado"; A("Atualizações", "Atualizações pendentes", "não foi possível verificar (" + (ex == null ? "sem resultado" : ex.Message) + ")", "Aviso"); return; }
            var ups = Prop(res, "Updates");
            int n = Convert.ToInt32(Prop(ups, "Count"));
            Updates = n == 0 ? "nenhuma" : n + " por instalar";
            A("Atualizações", "Atualizações pendentes", n == 0 ? "nenhuma" : n + " por instalar", n == 0 ? "OK" : "Aviso");
            for (int i = 0; i < n && i < 25; i++)
            {
                var u = ups.GetType().InvokeMember("Item", BindingFlags.GetProperty, null, ups, new object[] { i });
                A("Atualizações", "   " + Prop(u, "Title"), "por instalar", "");
            }
        }

        static object Inv(object o, string m, params object[] a) { return o.GetType().InvokeMember(m, BindingFlags.InvokeMethod, null, o, a); }
        static object Prop(object o, string p) { return o.GetType().InvokeMember(p, BindingFlags.GetProperty, null, o, null); }

        /// <summary>Métricas para o histórico.</summary>
        public static List<string[]> Summary()
        {
            var l = new List<string[]>();
            var r = Rows;
            Func<string, string> V = i => { var x = r.FirstOrDefault(y => y[1] == i); return x == null ? null : x[2]; };
            if (V("Ativação") != null) l.Add(new[] { "Ativação do Windows", V("Ativação"), "", "" });
            if (V("Office") != null && V("Office") != "não instalado") l.Add(new[] { "Office", V("Office"), "", "" });
            int drv = r.Count(x => x[0] == "Drivers" && (x[3] == "Erro" || x[3] == "Aviso") && x[1] != "Drivers em falta");
            l.Add(new[] { "Dispositivos com erro", drv.ToString(), drv.ToString(), "-" });
            if (UpdDone) l.Add(new[] { "Atualizações pendentes", Updates, "", "" });
            return l;
        }

        /// <summary>Linhas para o relatório: tudo menos a lista de programas e de atualizações (só o resumo).</summary>
        public static List<string[]> ReportRows()
        {
            return Rows.Where(x => !(x[0] == "Arranque" && x[1] != "Programas no arranque") && !x[1].StartsWith("   ") && !(x[0] == "Windows" && x[1] == "Plano de energia") && !x[2].Contains("registo antigo"))
                .Select(x => new[] { x[1], x[1] == "Chave do Windows na BIOS" ? License.Masked(x[2]) : x[2], x[3] == "OK" ? "Passou" : x[3] == "Erro" ? "Falhou" : x[3] }).ToList();
        }
    }

    /// <summary>Relatório de bateria do Windows (powercfg /batteryreport): fabricante, química, ciclos, autonomia estimada e histórico da capacidade.</summary>
    public static class BatReport
    {
        public static volatile bool Done;
        public static bool Has;
        public static string Maker = "", Serial = "", Chem = "", Name = "", Error = "";
        public static double Design = double.NaN, Full = double.NaN, Cycles = double.NaN;
        public static TimeSpan RunNow, RunDesign;
        public static readonly List<string[]> Hist = new List<string[]>();   // período, capacidade total (mWh), original (mWh)

        public static void Load()
        {
            var f = Path.Combine(Path.GetTempPath(), "ep-bateria-" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                var o = Proc.Run("powercfg", "/batteryreport /xml /output \"" + f + "\"", 30000) ?? "";
                if (!File.Exists(f)) { Error = o.Trim(); Done = true; return; }
                var x = new XmlDocument();
                x.Load(f);
                var bs = x.GetElementsByTagName("Battery");
                if (bs.Count == 0) { Done = true; return; }
                Has = true;
                var b = (XmlElement)bs[0];
                Func<XmlElement, string, string> T = (e, n) => { var c = e.GetElementsByTagName(n); return c.Count > 0 ? c[0].InnerText.Trim() : e.HasAttribute(n) ? e.GetAttribute(n) : ""; };
                Func<string, double> D = s => { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; };
                Name = T(b, "Id"); Maker = T(b, "Manufacturer"); Serial = T(b, "SerialNumber"); Chem = T(b, "Chemistry");
                Design = D(T(b, "DesignCapacity")); Full = D(T(b, "FullChargeCapacity")); Cycles = D(T(b, "CycleCount"));
                var re = x.GetElementsByTagName("RuntimeEstimates");
                if (re.Count > 0)
                {
                    var r = (XmlElement)re[0];
                    Func<string, TimeSpan> R = n => { var c = r.GetElementsByTagName(n); if (c.Count == 0) return TimeSpan.Zero; var a = T((XmlElement)c[0], "ActiveRuntime"); try { return a == "" ? TimeSpan.Zero : XmlConvert.ToTimeSpan(a); } catch { return TimeSpan.Zero; } };
                    RunNow = R("FullChargeCapacity"); RunDesign = R("DesignCapacity");
                }
                lock (Hist)
                {
                    Hist.Clear();
                    foreach (XmlElement h in x.GetElementsByTagName("HistoryEntry"))
                    {
                        string d = T(h, "LocalStartDate"); if (d == "") d = T(h, "StartDate");
                        DateTime dt; string ds = DateTime.TryParse(d, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt) ? dt.ToString("dd/MM/yyyy") : d;
                        double fc = D(T(h, "FullChargeCapacity")), dc = D(T(h, "DesignCapacity"));
                        if (fc > 0) Hist.Add(new[] { ds, fc.ToString(CultureInfo.InvariantCulture), (dc > 0 ? dc : Design).ToString(CultureInfo.InvariantCulture) });
                    }
                }
            }
            catch (Exception e) { Error = e.Message; Log.Add("AVISO", "Bateria", "powercfg /batteryreport: " + e.Message); }
            finally { try { File.Delete(f); } catch { } Done = true; }
        }

        /// <summary>Até n pontos do histórico, espalhados do mais antigo ao mais recente.</summary>
        public static List<string[]> Sample(int n)
        {
            List<string[]> h; lock (Hist) h = Hist.ToList();
            if (h.Count <= n) return h;
            var l = new List<string[]>();
            for (int i = 0; i < n; i++) l.Add(h[(int)Math.Round(i * (h.Count - 1) / (double)(n - 1))]);
            return l;
        }

        /// <summary>Cria a versão HTML do relatório do Windows e devolve o caminho.</summary>
        public static string Html()
        {
            var f = Path.Combine(App.Docs, "Relatório da bateria (Windows).html");
            var o = Proc.Run("powercfg", "/batteryreport /output \"" + f + "\"", 30000) ?? "";
            if (!File.Exists(f)) throw new Exception(o.Trim() == "" ? "o powercfg não criou o relatório" : o.Trim());
            return f;
        }
    }
}
