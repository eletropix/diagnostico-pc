// Arranque do Windows (tempo da BIOS e do Windows, o que atrasa), fiabilidade (Monitor de fiabilidade do Windows),
// verificações dos discos (TRIM, AHCI, alinhamento, ligação PCIe/SATA) e vida restante estimada do SSD.
using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml;
using Microsoft.Win32;

namespace HardTest
{
    // ================================================================== arranque
    public static class BootInfo
    {
        public class Boot { public DateTime T; public int Type = -1; public double Fw = double.NaN, Main = double.NaN, Total = double.NaN, Post = double.NaN; public int Slow; }
        public class Slow { public string Kind, Name; public int Count; public double Ms; public DateTime Last; }
        public static List<Boot> Boots = new List<Boot>();
        public static List<Slow> Slows = new List<Slow>();
        /// <summary>true quando o registo de desempenho do arranque foi lido (precisa de administrador).</summary>
        public static bool Full;
        public static string Err = "";
        public static volatile bool Loaded;

        static Dictionary<string, string> Data(EventRecord e)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var x = new XmlDocument(); x.LoadXml(e.ToXml());
                foreach (XmlNode n in x.GetElementsByTagName("Data")) { var a = n.Attributes == null ? null : n.Attributes["Name"]; if (a != null) d[a.Value] = n.InnerText; }
            }
            catch { }
            return d;
        }
        static double Num(Dictionary<string, string> d, string k) { string v; double r; return d.TryGetValue(k, out v) && double.TryParse(v, NumberStyles.Any, CultureInfo.InvariantCulture, out r) ? r : double.NaN; }
        static string Str(Dictionary<string, string> d, params string[] ks) { foreach (var k in ks) { string v; if (d.TryGetValue(k, out v) && !string.IsNullOrWhiteSpace(v)) return v.Trim(); } return ""; }

        static IEnumerable<EventRecord> Events(string log, string xpath)
        {
            var q = new EventLogQuery(log, PathType.LogName, xpath) { ReverseDirection = true };
            using (var r = new EventLogReader(q))
                for (EventRecord e = r.ReadEvent(); e != null; e = r.ReadEvent()) yield return e;
        }

        public static void Load()
        {
            var boots = new List<Boot>(); var slows = new Dictionary<string, Slow>(); bool full = false; string err = "";
            const string T30 = "TimeCreated[timediff(@SystemTime)<=2592000000]";
            // BIOS e tipo de arranque: registo Sistema (qualquer utilizador)
            try
            {
                var types = new List<KeyValuePair<DateTime, int>>();
                foreach (var e in Events("System", "*[System[Provider[@Name='Microsoft-Windows-Kernel-Boot'] and (EventID=27 or EventID=30) and " + T30 + "]]"))
                    using (e)
                    {
                        var t = e.TimeCreated ?? DateTime.MinValue; var d = Data(e);
                        if (e.Id == 27) types.Add(new KeyValuePair<DateTime, int>(t, (int)(double.IsNaN(Num(d, "BootType")) ? -1 : Num(d, "BootType"))));
                        else { var fw = Num(d, "StartOSImageStart"); if (double.IsNaN(fw) || fw <= 0 || fw > 600000) fw = double.NaN; boots.Add(new Boot { T = t, Fw = fw }); }
                    }
                foreach (var b in boots) { var m = types.Where(x => Math.Abs((x.Key - b.T).TotalSeconds) < 30).Select(x => x.Value).DefaultIfEmpty(-1).First(); b.Type = m; }
            }
            catch (Exception x) { err = x.Message; }
            // tempo do Windows e o que atrasou: registo de desempenho do arranque (administrador)
            try
            {
                foreach (var e in Events("Microsoft-Windows-Diagnostics-Performance/Operational", "*[System[(EventID>=100 and EventID<=110) and " + T30 + "]]"))
                    using (e)
                    {
                        full = true;
                        var t = e.TimeCreated ?? DateTime.MinValue; var d = Data(e);
                        if (e.Id == 100)
                        {
                            DateTime st; var s = Str(d, "BootStartTime");
                            if (!DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out st)) st = t; else st = st.ToLocalTime();
                            var b = boots.Where(x => Math.Abs((x.T - st).TotalMinutes) < 5).OrderBy(x => Math.Abs((x.T - st).TotalSeconds)).FirstOrDefault();
                            if (b == null) { b = new Boot { T = st }; boots.Add(b); }
                            b.Main = Num(d, "MainPathBootTime"); b.Total = Num(d, "BootTime"); b.Post = Num(d, "BootPostBootTime");
                        }
                        else
                        {
                            var name = Str(d, "FriendlyName", "Name", "FileName", "Path");
                            if (name == "") continue;
                            var ms = Num(d, "DegradationTime"); if (double.IsNaN(ms)) ms = Num(d, "TotalTime");
                            var kind = Kind(e.Id); var key = kind + "|" + name;
                            Slow s; if (!slows.TryGetValue(key, out s)) slows[key] = s = new Slow { Kind = kind, Name = name, Last = t };
                            s.Count++; if (!double.IsNaN(ms)) s.Ms += ms; if (t > s.Last) s.Last = t;
                            var b = boots.Where(x => x.T <= t && (t - x.T).TotalMinutes < 30).OrderByDescending(x => x.T).FirstOrDefault(); if (b != null) b.Slow++;
                        }
                    }
            }
            catch (UnauthorizedAccessException) { }
            catch (EventLogException x) { if (!x.Message.ToLowerInvariant().Contains("autoriz") && !x.Message.ToLowerInvariant().Contains("access")) err = x.Message; }
            catch (Exception x) { err = x.Message; }
            lock (Boots) { Boots = boots.OrderByDescending(x => x.T).ToList(); Slows = slows.Values.OrderByDescending(x => x.Count == 0 ? 0 : x.Ms / x.Count).ToList(); Full = full; Err = err; }
            Loaded = true;
        }

        static string Kind(int id)
        {
            switch (id) { case 101: case 107: return "Programa"; case 102: return "Driver"; case 103: return "Serviço"; case 104: case 105: return "Cache do disco"; case 106: return "Em segundo plano"; case 109: return "Dispositivo"; case 110: return "Sessão"; default: return "Sistema"; }
        }
        public static string TypeName(int t) { return t == 0 ? "normal (a frio)" : t == 1 ? "arranque rápido" : t == 2 ? "retomar da hibernação" : "—"; }
        static string Sec(double ms) { return double.IsNaN(ms) ? "—" : (ms / 1000).ToString(ms < 60000 ? "0.0" : "0", App.Pt) + " s"; }

        /// <summary>Linha do Estado do Windows: item, valor, estado.</summary>
        public static string[] Row()
        {
            if (!Loaded) try { Load(); } catch { }
            Boot b; lock (Boots) b = Boots.FirstOrDefault(x => !double.IsNaN(x.Main)) ?? Boots.FirstOrDefault();
            if (b == null) return new[] { "Arranque", Err != "" ? "não lido: " + Err : "sem registo de arranques nos últimos 30 dias", "" };
            var p = new List<string>(); string st = "OK";
            if (!double.IsNaN(b.Fw)) { p.Add("BIOS " + Sec(b.Fw)); if (b.Fw > 20000) { st = "Aviso"; p.Add("BIOS lenta: desligue na BIOS o arranque pela rede e o CSM, e confirme a ordem de arranque"); } }
            if (!double.IsNaN(b.Main)) { p.Add("Windows " + Sec(b.Main) + " até ao ambiente de trabalho" + (double.IsNaN(b.Total) ? "" : ", " + Sec(b.Total) + " até ficar pronto")); if (b.Main > 60000 || b.Total > 120000) { st = "Aviso"; p.Add("arranque lento: veja Arranque e fiabilidade > O que atrasa"); } }
            else if (!Full) p.Add("o tempo do Windows precisa de administrador");
            if (b.Type >= 0) p.Add(TypeName(b.Type));
            return new[] { "Arranque", string.Join(" · ", p.ToArray()) + " (" + b.T.ToString("dd/MM HH:mm") + ")", st };
        }

        public static List<string[]> BootRows()
        {
            lock (Boots) return Boots.Select(b => new[] { b.T.ToString("dd/MM/yyyy HH:mm"), TypeName(b.Type), Sec(b.Fw), Sec(b.Main), Sec(b.Total), Sec(b.Post), b.Slow > 0 ? b.Slow.ToString() : Full ? "0" : "—" }).ToList();
        }
        public static List<string[]> SlowRows()
        {
            lock (Boots) return Slows.Select(s => new[] { s.Kind, s.Name, s.Count.ToString(), s.Count == 0 || s.Ms <= 0 ? "—" : Sec(s.Ms / s.Count), s.Last.ToString("dd/MM/yyyy") }).ToList();
        }
    }

    // ================================================================== fiabilidade
    public static class Reliab
    {
        public class Day { public DateTime D; public double Index = double.NaN; public int Apps, Win, Upd, Other; public List<string> What = new List<string>(); }
        public static List<Day> Days = new List<Day>();
        public static double Now = double.NaN;
        public static int Apps, Win, Upd;
        public static volatile bool Loaded;
        public static string Err = "";

        static DateTime Dt(object o) { try { return ManagementDateTimeConverter.ToDateTime("" + o); } catch { return DateTime.MinValue; } }

        public static void Load()
        {
            var since = DateTime.Today.AddDays(-29); var dm = ManagementDateTimeConverter.ToDmtfDateTime(since);
            var days = Enumerable.Range(0, 30).Select(i => new Day { D = DateTime.Today.AddDays(-i) }).ToDictionary(x => x.D);
            double now = double.NaN; DateTime last = DateTime.MinValue; string err = ""; var lastOf = new Dictionary<DateTime, DateTime>();
            try
            {
                foreach (var m in Wmi.Q(@"root\cimv2", "SELECT SystemStabilityIndex,TimeGenerated FROM Win32_ReliabilityStabilityMetrics WHERE TimeGenerated > '" + dm + "'"))
                {
                    var t = Dt(m["TimeGenerated"]); var v = m.N("SystemStabilityIndex"); if (t == DateTime.MinValue || double.IsNaN(v)) continue;
                    Day d; DateTime lt; if (days.TryGetValue(t.Date, out d) && (!lastOf.TryGetValue(t.Date, out lt) || t > lt)) { lastOf[t.Date] = t; d.Index = v; }
                    if (t > last) { last = t; now = v; }
                }
                foreach (var r in Wmi.Q(@"root\cimv2", "SELECT SourceName,EventIdentifier,ProductName,TimeGenerated FROM Win32_ReliabilityRecords WHERE TimeGenerated > '" + dm + "'"))
                {
                    var t = Dt(r["TimeGenerated"]); Day d; if (!days.TryGetValue(t.Date, out d)) continue;
                    var src = r.S("SourceName"); var id = (int)(double.IsNaN(r.N("EventIdentifier")) ? 0 : r.N("EventIdentifier")); var prod = r.S("ProductName");
                    if (src == "Application Error" || src == "Application Hang") { d.Apps++; d.What.Add((src == "Application Hang" ? "parou de responder: " : "falhou: ") + (prod == "" ? "programa" : prod)); }
                    else if (src.Contains("WER-SystemErrorReporting") || src == "EventLog" && id == 6008 || src.Contains("Kernel-Power") && id == 41) { d.Win++; d.What.Add(src.Contains("WER") ? "ecrã azul" : "encerramento inesperado"); }
                    else if (src.Contains("WindowsUpdateClient") && id == 20) { d.Upd++; d.What.Add("atualização falhada: " + Short(prod)); }
                    else if (src == "MsiInstaller" && id == 11708) { d.Other++; d.What.Add("instalação falhada: " + Short(prod)); }
                }
            }
            catch (Exception x) { err = x.Message; }
            // os dias sem medição ficam com o índice do dia anterior (o Windows só recalcula de hora a hora com o PC ligado)
            var l = days.Values.OrderBy(x => x.D).ToList(); double prev = double.NaN; foreach (var d in l) { if (double.IsNaN(d.Index)) d.Index = prev; else prev = d.Index; }
            lock (Days) { Days = l.OrderByDescending(x => x.D).ToList(); Now = now; Apps = l.Sum(x => x.Apps); Win = l.Sum(x => x.Win); Upd = l.Sum(x => x.Upd); Err = err; }
            Loaded = true;
        }
        static string Short(string s) { s = (s ?? "").Trim(); return s.Length > 70 ? s.Substring(0, 67) + "…" : s == "" ? "—" : s; }

        public static string[] Row()
        {
            if (!Loaded) try { Load(); } catch { }
            var cnt = Apps + " falha(s) de programas, " + Win + " do Windows (ecrã azul ou encerramento inesperado), " + Upd + " atualização(ões) falhada(s)";
            if (double.IsNaN(Now)) return new[] { "Fiabilidade", (Err != "" ? "não lida: " + Err : "o Monitor de fiabilidade do Windows não tem dados (tarefa RacTask desligada)") + " · 30 dias: " + cnt, Win > 0 ? "Aviso" : "" };
            return new[] { "Fiabilidade", "índice " + Now.ToString("0.0", App.Pt) + "/10 · 30 dias: " + cnt, Now < 3 ? "Erro" : Now < 6 || Win > 0 ? "Aviso" : "OK" };
        }

        public static List<string[]> DayRows()
        {
            lock (Days) return Days.Select(d => new[] { d.D.ToString("dd/MM/yyyy"), double.IsNaN(d.Index) ? "—" : d.Index.ToString("0.0", App.Pt), d.Apps.ToString(), d.Win.ToString(), d.Upd.ToString(), string.Join("; ", d.What.GroupBy(x => x).Select(g => g.Key + (g.Count() > 1 ? " (" + g.Count() + ")" : "")).ToArray()) }).ToList();
        }
    }

    // ================================================================== discos: TRIM, AHCI, alinhamento, ligação
    public static class StoreCheck
    {
        [StructLayout(LayoutKind.Sequential)] struct DEVPROPKEY { public Guid fmtid; public uint pid; }
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNodeW(out uint dev, string id, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_DevNode_PropertyW(uint dev, ref DEVPROPKEY key, out uint type, byte[] buf, ref uint size, uint flags);
        static readonly Guid PciKey = new Guid("3ab22e31-8264-4b4e-9af5-a8d2d8e33e62");

        static uint Prop(uint dev, uint pid)
        {
            var k = new DEVPROPKEY { fmtid = PciKey, pid = pid }; var b = new byte[8]; uint sz = (uint)b.Length, t;
            return CM_Get_DevNode_PropertyW(dev, ref k, out t, b, ref sz, 0) == 0 && sz >= 4 ? BitConverter.ToUInt32(b, 0) : 0;
        }
        /// <summary>Ligação PCIe negociada e máxima de um dispositivo PCI: velocidade (1 = 1.0 … 5 = 5.0) e n.º de linhas.</summary>
        public static uint[] Link(string pnp)
        {
            uint dev; if (CM_Locate_DevNodeW(out dev, pnp, 0) != 0) return null;
            var r = new[] { Prop(dev, 9), Prop(dev, 10), Prop(dev, 7), Prop(dev, 8) };   // atual: velocidade, linhas; máxima: velocidade, linhas
            return r[0] == 0 && r[1] == 0 ? null : r;
        }
        static string Gen(uint s) { return s >= 1 && s <= 6 ? "PCIe " + s + ".0" : "PCIe"; }

        public class Info { public int N; public string Name = "", Type = "", Value = "", State = ""; public bool Ssd; }

        public static List<Info> Read(bool life = true)
        {
            var r = new List<Info>(); var cl = CultureInfo.InvariantCulture;
            var trimOff = false; try { using (var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(@"SYSTEM\CurrentControlSet\Control\FileSystem")) { var v = k == null ? null : k.GetValue("DisableDeleteNotification"); trimOff = v != null && Convert.ToInt32(v) == 1; } } catch { }
            var parts = new Dictionary<int, List<long>>();
            foreach (var p in Wmi.C("Win32_DiskPartition", "DiskIndex,StartingOffset")) { var n = (int)p.N("DiskIndex"); var o = p.N("StartingOffset"); if (double.IsNaN(o)) continue; List<long> l; if (!parts.TryGetValue(n, out l)) parts[n] = l = new List<long>(); l.Add((long)o); }
            var nvmeCtl = Wmi.Q(@"root\cimv2", "SELECT Name,PNPDeviceID FROM Win32_PnPEntity WHERE PNPClass='SCSIAdapter'").Where(x => x.S("PNPDeviceID").StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase) && (x.S("Name").IndexOf("NVM", StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
            var disks = new List<Dictionary<string, object>>();
            try { disks = Wmi.Q(@"root\Microsoft\Windows\Storage", "SELECT DeviceId,FriendlyName,BusType,MediaType,PhysicalSectorSize FROM MSFT_PhysicalDisk"); } catch { }
            int nvmeDisks = disks.Count(d => (int)d.N("BusType") == 17);
            foreach (var d in disks.OrderBy(x => x.S("DeviceId")))
            {
                int n; if (!int.TryParse(d.S("DeviceId"), out n)) continue;
                int bus = (int)d.N("BusType"), media = (int)d.N("MediaType"); double pss = d.N("PhysicalSectorSize");
                if (bus == 7 || bus == 12 || bus == 14) continue;   // USB, SD, virtual: não interessam aqui
                var i = new Info { N = n, Name = d.S("FriendlyName"), Ssd = media == 4 || bus == 17 };
                string b = bus == 17 ? "NVMe" : bus == 11 ? "SATA" : bus == 3 ? "ATA" : bus == 8 ? "RAID" : bus == 10 ? "SAS" : "";
                i.Type = (i.Ssd ? "SSD" : media == 3 ? "disco rígido" : "disco") + (b == "" ? "" : " " + b);
                var p = new List<string> { i.Type }; int worst = 0;
                if (i.Ssd) { if (trimOff) { p.Add("TRIM DESLIGADO: ligue com \"fsutil behavior set DisableDeleteNotify 0\""); worst = Math.Max(worst, 1); } else p.Add("TRIM ligado"); }
                List<long> po; parts.TryGetValue(n, out po);
                if (po != null && po.Count > 0)
                {
                    var bad = po.Where(o => o % 4096 != 0).ToList();
                    bool matters = i.Ssd || pss >= 4096;
                    if (bad.Count == 0) p.Add("partições alinhadas a 4K");
                    else if (matters) { p.Add(bad.Count + " partição(ões) desalinhada(s) (começa em " + (bad[0] / 1024.0).ToString("0.#", App.Pt) + " KB): o disco perde desempenho" + (i.Ssd ? " e gasta-se mais" : "") + "; ao reinstalar, crie as partições de novo"); worst = Math.Max(worst, 1); }
                    else p.Add("partição antiga não alinhada a 4K (sem efeito neste disco de setores de 512 bytes)");
                }
                // ligação: NVMe pela PCIe; SATA pelo smartctl (administrador)
                if (bus == 17)
                {
                    var c = nvmeDisks == 1 && nvmeCtl.Count == 1 ? nvmeCtl[0] : null; uint[] lk = null;
                    try { if (c != null) lk = Link(c.S("PNPDeviceID")); } catch { }
                    if (lk != null)
                    {
                        p.Add("ligação " + Gen(lk[0]) + " x" + lk[1] + (lk[2] > 0 ? " (suporta " + Gen(lk[2]) + " x" + lk[3] + ")" : ""));
                        if (lk[3] > 0 && lk[1] < lk[3]) { p.Add("a funcionar com menos linhas PCIe do que suporta: ranhura M.2 partilhada ou limitada pela motherboard (veja o manual)"); worst = Math.Max(worst, 1); }
                        else if (lk[2] > 0 && lk[0] < lk[2]) p.Add("a velocidade PCIe pode baixar em repouso para poupar energia; se o teste de leitura der pouco, confirme a ranhura");
                    }
                }
                var si = SmartCtl.Last(n);
                if (si != null && si.J != null)
                {
                    var cur = SmartCtl.N(si.J, "interface_speed.current.units_per_second"); var max = SmartCtl.N(si.J, "interface_speed.max.units_per_second");
                    var cs = SmartCtl.S(si.J, "interface_speed.current.string"); var ms = SmartCtl.S(si.J, "interface_speed.max.string");
                    if (cs != "")
                    {
                        p.Add("SATA a " + cs + (ms != "" && ms != cs ? " (o disco suporta " + ms + ")" : ""));
                        if (cur > 0 && max > 0 && cur < max) { p.Add("ligado abaixo da velocidade do disco: troque o cabo SATA ou ligue a uma porta SATA 3 (6 Gb/s)"); worst = Math.Max(worst, 1); }
                    }
                    if (life && si.Life != "") { p.Add("vida restante " + si.Life); if (si.LifeWarn) worst = Math.Max(worst, 1); }
                }
                i.Value = string.Join(" · ", p.ToArray()); i.State = worst == 1 ? "Aviso" : "OK";
                r.Add(i);
            }
            return r;
        }

        /// <summary>Controlador SATA: AHCI (bom) ou IDE (modo antigo, mais lento e sem TRIM).</summary>
        public static string[] Controller()
        {
            var names = Wmi.C("Win32_IDEController", "Name").Select(x => x.S("Name")).Concat(Wmi.C("Win32_SCSIController", "Name").Select(x => x.S("Name"))).Where(x => x != "").ToList();
            if (names.Count == 0) return null;
            if (names.Any(x => x.IndexOf("AHCI", StringComparison.OrdinalIgnoreCase) >= 0)) return new[] { "Controlador SATA", "modo AHCI", "OK" };
            if (names.Any(x => System.Text.RegularExpressions.Regex.IsMatch(x, "(?i)RAID|RST|Rapid Storage|Optane|VMD"))) return new[] { "Controlador SATA", "Intel RST / RAID (" + names.First(x => System.Text.RegularExpressions.Regex.IsMatch(x, "(?i)RAID|RST|Rapid Storage|Optane|VMD")) + ")", "" };
            if (names.Any(x => System.Text.RegularExpressions.Regex.IsMatch(x, @"(?i)\bIDE\b|PATA|ATA Channel"))) return new[] { "Controlador SATA", "modo IDE (antigo, mais lento e sem TRIM): mude para AHCI na BIOS só depois de preparar o Windows (arranque em modo de segurança uma vez), ou o Windows não arranca", "Aviso" };
            return null;
        }
    }

    // ================================================================== vida restante do SSD
    public static class SsdLife
    {
        /// <summary>Percentagem de vida gasta pelo SMART (null se o disco não a dá). Só SSD.</summary>
        public static double Used(Dictionary<string, object> j, string proto)
        {
            // várias fontes; fica a pior (há discos que dizem 0% num sítio e o valor real noutro, como o Kingston A400 no atributo 231)
            var c = new List<double>();
            Action<double> add = v => { if (!double.IsNaN(v) && v >= 0 && v <= 255) c.Add(v); };
            add(SmartCtl.N(j, "endurance_used.current_percent"));
            if (proto == "NVMe") { add(SmartCtl.N(j, "nvme_smart_health_information_log.percentage_used")); return c.Count == 0 ? double.NaN : c.Max(); }
            if (SmartCtl.N(j, "rotation_rate") > 0) return double.NaN;   // disco rígido
            var tb = SmartCtl.G(j, "ata_smart_attributes.table") as System.Collections.IList;
            bool attr = false;
            if (tb != null)
                foreach (var a in tb)
                {
                    var id = (int)SmartCtl.N(a, "id"); var nm = SmartCtl.S(a, "name");
                    if (Array.IndexOf(new[] { 231, 233, 202, 169, 177 }, id) < 0) continue;
                    if (!System.Text.RegularExpressions.Regex.IsMatch(nm, "(?i)Life|Wear|Endurance|Remain|Percent")) continue;   // p.ex. o Kingston usa o 233 para "Flash_Writes_GiB"
                    var v = SmartCtl.N(a, "value"); var raw = SmartCtl.N(a, "raw.value");
                    if (double.IsNaN(v) || v < 0) continue;
                    attr = true;
                    if (id == 231 && v >= 100 && raw >= 0 && raw < 100) add(100 - raw);   // SSD_Life_Left: alguns (Phison/Kingston) só põem a percentagem no valor bruto
                    else if (v <= 100) add(100 - v);
                }
            if (!attr && c.Count > 0 && SmartCtl.N(j, "rotation_rate") != 0) return double.NaN;   // sem sinais de SSD
            return c.Count == 0 ? double.NaN : c.Max();
        }

        /// <summary>Dados escritos (TB), se o disco os dá.</summary>
        public static double Written(Dictionary<string, object> j, string proto)
        {
            if (proto == "NVMe") { var w = SmartCtl.N(j, "nvme_smart_health_information_log.data_units_written"); return double.IsNaN(w) ? w : w * 512000 / 1e12; }
            var tb = SmartCtl.G(j, "ata_smart_attributes.table") as System.Collections.IList; if (tb == null) return double.NaN;
            foreach (var a in tb)
            {
                var id = (int)SmartCtl.N(a, "id"); var nm = SmartCtl.S(a, "name"); if (id != 241 && id != 246) continue;
                var raw = SmartCtl.N(a, "raw.value"); if (double.IsNaN(raw)) continue;
                if (nm.IndexOf("GiB", StringComparison.OrdinalIgnoreCase) >= 0 || nm.EndsWith("_GB")) return raw * 1073741824 / 1e12;
                if (nm.IndexOf("32MiB", StringComparison.OrdinalIgnoreCase) >= 0) return raw * 33554432 / 1e12;
                if (nm.IndexOf("LBA", StringComparison.OrdinalIgnoreCase) >= 0) return raw * 512 / 1e12;
            }
            return double.NaN;
        }

        /// <summary>Estimativa da vida restante, a 8 horas ligado por dia. Devolve "" quando não há dados.</summary>
        public static string Calc(Dictionary<string, object> j, string proto, out bool warn)
        {
            warn = false;
            var used = Used(j, proto); if (double.IsNaN(used)) return "";
            var poh = SmartCtl.N(j, "power_on_time.hours"); var tb = Written(j, proto);
            var w = double.IsNaN(tb) ? "" : ", " + tb.ToString(tb < 10 ? "0.0" : "0", App.Pt) + " TB escritos";
            if (used >= 100) { warn = true; return "esgotada (" + used.ToString("0") + "% gasto" + w + "): funciona, mas troque-o em breve"; }
            if (used < 1 || double.IsNaN(poh) || poh < 200) return "sem desgaste medível (" + used.ToString("0") + "% gasto" + (double.IsNaN(poh) ? "" : " em " + poh.ToString("N0", App.Pt) + " h") + w + ")";
            var years = poh * (100 - used) / used / 8 / 365;
            if (used >= 90 || years < 1) warn = true;
            var y = years > 10 ? "mais de 10 anos" : years < 1 ? "menos de 1 ano" : "cerca de " + years.ToString("0") + " ano(s)";
            return y + " (estimativa a 8 h por dia; " + used.ToString("0") + "% gasto em " + poh.ToString("N0", App.Pt) + " h" + w + ")";
        }
    }
}
