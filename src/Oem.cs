// Leituras dos fabricantes, carregador, suspeita principal, aviso de temperatura e pacote de diagnóstico.
// - OemSensors: temperatura e ventoinhas de portáteis pela interface WMI do fabricante (ASUS, Acer, Dell, HP, Lenovo, MSI…)
//   e pelas zonas térmicas ACPI do Windows, para quando não há driver de sensores (PawnIO) ou administrador.
// - Charger: estado do carregador e potência de carga; deteta carregador que não chega para o consumo.
// - Diagnosis: cruza os resultados de todos os testes e indica a suspeita principal e o passo seguinte.
// - TempGate: avisa antes de um teste de stress quando não há temperatura do CPU e instala o driver térmico.
// - DiagPack: junta numa pasta zip as leituras de sensores e WMI de um equipamento, para análise.
// Desenvolvido por eletropix.pt
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Management;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace HardTest
{
    /// <summary>Uma leitura de um fabricante: nome, valor, unidade (°C, RPM ou %) e origem.</summary>
    public class OemRead
    {
        public string Name, Unit, Src;
        public double V;
        public bool Cpu, Gpu;
    }

    public static class OemSensors
    {
        static volatile List<OemRead> last = new List<OemRead>();
        public static readonly List<string> Sources = new List<string>();
        static readonly StringBuilder dump = new StringBuilder();
        static readonly Dictionary<string, double[]> zoneRange = new Dictionary<string, double[]>();
        static Thread th;
        static volatile bool probed;
        public static string Maker = "", Model = "";

        /// <summary>De onde vem a temperatura do CPU quando não é da biblioteca de sensores ("" = biblioteca).</summary>
        public static volatile string CpuSrc = "";

        public static void Start()
        {
            if (th != null) return;
            th = new Thread(Loop) { IsBackground = true, Name = "sensores-fabricante", Priority = ThreadPriority.BelowNormal };
            th.Start();
        }

        public static List<OemRead> Now { get { return last; } }
        public static bool Probed { get { return probed; } }

        static void Loop()
        {
            try
            {
                foreach (var d in Wmi.C("Win32_ComputerSystem", "Manufacturer,Model")) { Maker = d.S("Manufacturer"); Model = d.S("Model"); }
            }
            catch { }
            int n = 0;
            while (true)
            {
                var sw = Stopwatch.StartNew();
                List<OemRead> r;
                try { r = Read(n == 0); } catch (Exception e) { r = new List<OemRead>(); if (n == 0) Log.Add("AVISO", "Sensores", "Leitura dos sensores do fabricante: " + e.Message); }
                last = r;
                if (n == 0)
                {
                    probed = true;
                    if (Sources.Count > 0) Log.Add("INFO", "Sensores", "Sensores do fabricante: " + string.Join(", ", Sources) + " (" + r.Count + " leitura(s)).");
                }
                n++;
                Charger.Poll();
                // sem nada para ler, volta a tentar só de vez em quando (o carregador continua a ser lido)
                int wait = (Sources.Count == 0 ? 10000 : 2500) - (int)sw.ElapsedMilliseconds;
                Thread.Sleep(Math.Max(500, wait));
            }
        }

        // ------------------------------------------------------------ WMI
        static ManagementObject First(string ns, string cls)
        {
            try
            {
                using (var s = new ManagementObjectSearcher(new ManagementScope(ns), new ObjectQuery("SELECT * FROM " + cls), new EnumerationOptions { Timeout = TimeSpan.FromSeconds(8), ReturnImmediately = true }))
                    foreach (ManagementObject o in s.Get()) return o;
            }
            catch { }
            return null;
        }

        static List<ManagementObject> All(string ns, string cls)
        {
            var l = new List<ManagementObject>();
            try
            {
                using (var s = new ManagementObjectSearcher(new ManagementScope(ns), new ObjectQuery("SELECT * FROM " + cls), new EnumerationOptions { Timeout = TimeSpan.FromSeconds(8), ReturnImmediately = true }))
                    foreach (ManagementObject o in s.Get()) l.Add(o);
            }
            catch { }
            return l;
        }

        static object Cast(object v, CimType t)
        {
            switch (t)
            {
                case CimType.UInt8: return Convert.ToByte(v);
                case CimType.UInt16: return Convert.ToUInt16(v);
                case CimType.UInt32: return Convert.ToUInt32(v);
                case CimType.UInt64: return Convert.ToUInt64(v);
                case CimType.SInt8: return Convert.ToSByte(v);
                case CimType.SInt16: return Convert.ToInt16(v);
                case CimType.SInt32: return Convert.ToInt32(v);
                case CimType.SInt64: return Convert.ToInt64(v);
                default: return v;
            }
        }

        static bool HasMethod(ManagementObject o, string m)
        {
            try { foreach (MethodData d in ((ManagementClass)new ManagementClass(o.Scope, new ManagementPath(o.ClassPath.ClassName), null)).Methods) if (d.Name == m) return true; }
            catch { }
            return false;
        }

        /// <summary>Chama um método WMI com um argumento numérico (o primeiro dos nomes que existir) e devolve o primeiro valor de saída numérico.</summary>
        static double Call(ManagementObject o, string method, object arg, params string[] argNames)
        {
            try
            {
                ManagementBaseObject inp = null;
                try { inp = o.GetMethodParameters(method); } catch { }
                if (inp != null && arg != null)
                {
                    PropertyData pd = null;
                    foreach (PropertyData p in inp.Properties) if (argNames.Length == 0 || argNames.Any(a => string.Equals(a, p.Name, StringComparison.OrdinalIgnoreCase))) { pd = p; break; }
                    if (pd == null) return double.NaN;
                    inp[pd.Name] = Cast(arg, pd.Type);
                }
                var outp = o.InvokeMethod(method, inp, null);
                if (outp == null) return double.NaN;
                foreach (var nm in new[] { "device_status", "gmOutput", "Data", "Temperature", "ReturnValue" })
                    foreach (PropertyData p in outp.Properties)
                        if (string.Equals(p.Name, nm, StringComparison.OrdinalIgnoreCase) && p.Value != null)
                            return Convert.ToDouble(p.Value, CultureInfo.InvariantCulture);
            }
            catch { }
            return double.NaN;
        }

        static void D(string s) { lock (dump) if (dump.Length < 200000) dump.AppendLine(s); }

        static void Src(string s) { lock (Sources) if (!Sources.Contains(s)) Sources.Add(s); }

        static bool OkT(double c) { return c >= 18 && c <= 115; }

        static void T(List<OemRead> l, string name, double c, string src, bool cpu = false, bool gpu = false)
        {
            if (!OkT(c)) return;
            l.Add(new OemRead { Name = name, V = Math.Round(c, 1), Unit = "°C", Src = src, Cpu = cpu, Gpu = gpu });
        }

        static void F(List<OemRead> l, string name, double rpm, string src)
        {
            if (double.IsNaN(rpm) || rpm <= 0) return;
            if (rpm <= 100) { l.Add(new OemRead { Name = name, V = rpm, Unit = "%", Src = src }); return; }
            if (rpm <= 200) rpm *= 100;
            if (rpm > 200 && rpm <= 12000) l.Add(new OemRead { Name = name, V = Math.Round(rpm), Unit = "RPM", Src = src });
        }

        // fontes encontradas na primeira leitura; nas seguintes só estas são lidas
        static ManagementObject asus, acer;
        static readonly List<KeyValuePair<ManagementObject, string>> lenovo = new List<KeyValuePair<ManagementObject, string>>();
        static bool dell, hp, msi, zonesWmi, zonesPerf;

        static List<OemRead> Read(bool probe)
        {
            var l = new List<OemRead>();
            if (probe)
            {
                D("Fabricante: " + Maker + " · Modelo: " + Model);
                asus = First(@"root\wmi", "AsusAtkWmi_WMNB"); D("ASUS ATK (AsusAtkWmi_WMNB): " + (asus != null ? "presente" : "não"));
                acer = First(@"root\wmi", "AcerGamingFunction"); D("Acer (AcerGamingFunction): " + (acer != null ? "presente" : "não"));
                foreach (var cn in new[] { "LENOVO_GAMEZONE_DATA", "LENOVO_UTILITY_DATA", "LENOVO_SUPERKEY_DATA", "Lenovo_FanMethod", "Lenovo_ThermalSensor" })
                {
                    var o = First(@"root\wmi", cn); D("Lenovo (" + cn + "): " + (o != null ? "presente" : "não"));
                    if (o != null) lenovo.Add(new KeyValuePair<ManagementObject, string>(o, cn));
                }
                dell = All(@"root\wmi", "Dell_Fan").Count > 0 || All(@"root\wmi", "Dell_TempSensor").Count > 0; D("Dell (Dell_Fan / Dell_TempSensor): " + (dell ? "presente" : "não"));
                hp = All(@"root\HP\InstrumentedBIOS", "HP_BIOSNumericSensor").Count > 0 || All(@"root\wmi", "HP_BIOSNumericSensor").Count > 0; D("HP (HP_BIOSNumericSensor): " + (hp ? "presente" : "não"));
                msi = new[] { "MSI_Fan", "MSI_ACPI", "SGBM_WMI", "SAMSUNG_System", "GB_WMIACPI_Function" }.Any(c => All(@"root\wmi", c).Count > 0); D("MSI / Samsung / Gigabyte: " + (msi ? "presente" : "não"));
                zonesWmi = All(@"root\wmi", "MSAcpi_ThermalZoneTemperature").Count > 0; D("Zonas térmicas ACPI (MSAcpi_ThermalZoneTemperature): " + (zonesWmi ? "presente" : "não (precisa de administrador)"));
                zonesPerf = Wmi.C("Win32_PerfFormattedData_Counters_ThermalZoneInformation").Count > 0; D("Zonas térmicas (contadores do Windows): " + (zonesPerf ? "presente" : "não"));
            }

            // ASUS: método DSTS do controlador (como o G-Helper); ventoinhas em centenas de RPM, temperaturas nos 16 bits de baixo
            if (asus != null)
            {
                int n0 = l.Count;
                foreach (var f in new[] { new object[] { "Ventoinha CPU", 0x00110013u }, new object[] { "Ventoinha GPU", 0x00110014u }, new object[] { "Ventoinha sistema", 0x00110031u } })
                {
                    var v = Call(asus, "DSTS", f[1], "Device_ID");
                    if (probe) D("  DSTS 0x" + ((uint)f[1]).ToString("X8") + " = " + v);
                    if (!double.IsNaN(v)) { int u = (int)((long)v & 0xFFFF); if (u > 0 && u <= 120) F(l, (string)f[0], u * 100, "ASUS (WMI)"); }
                }
                if (!l.Skip(n0).Any())
                    foreach (var f in new[] { new object[] { "Ventoinha CPU", 0x00110022u }, new object[] { "Ventoinha GPU", 0x00110023u } })
                    {
                        var v = Call(asus, "DSTS", f[1], "Device_ID");
                        if (!double.IsNaN(v)) { int u = (int)((long)v & 0xFFFF); if (u > 0 && u <= 120) F(l, (string)f[0], u * 100, "ASUS (WMI)"); }
                    }
                foreach (var t in new[] { new object[] { "CPU", 0x00120094u, true }, new object[] { "GPU", 0x00120097u, false }, new object[] { "CPU", 0x00120013u, true }, new object[] { "GPU", 0x00120014u, false } })
                {
                    bool cpu = (bool)t[2];
                    if (l.Any(x => x.Unit == "°C" && (cpu ? x.Cpu : x.Gpu))) continue;
                    var v = Call(asus, "DSTS", t[1], "Device_ID");
                    if (probe) D("  DSTS 0x" + ((uint)t[1]).ToString("X8") + " = " + v);
                    if (double.IsNaN(v)) continue;
                    int lo = (int)((long)v & 0xFFFF);
                    double c = OkT(lo) ? lo : lo > 200 && lo < 4000 ? lo / 10.0 - 273.15 : double.NaN;
                    T(l, (string)t[0], c, "ASUS (WMI)", cpu, !cpu);
                }
                if (l.Count > n0) Src("ASUS");
            }

            // Acer Nitro / Predator: GetGamingSysInfo (comando = 1 | sensor << 8); resposta: estado no byte de baixo, valor a seguir
            if (acer != null)
            {
                int n0 = l.Count;
                foreach (var f in new[] { new object[] { "Ventoinha CPU", 0x0201UL }, new object[] { "Ventoinha GPU", 0x0601UL } })
                {
                    var v = Call(acer, "GetGamingSysInfo", f[1], "gmInput", "Data");
                    if (probe) D("  GetGamingSysInfo 0x" + ((ulong)f[1]).ToString("X4") + " = " + v);
                    if (double.IsNaN(v) || v == 0) continue;
                    long o = (long)v; int rpm = (int)((o >> 8) & 0xFFFF);
                    if (rpm < 200) rpm = (int)(o & 0xFFFF);
                    if (rpm > 200) F(l, (string)f[0], rpm, "Acer (WMI)");
                }
                foreach (var t in new[] { new object[] { "CPU", 0x0101UL, 1 }, new object[] { "GPU", 0x0A01UL, 2 }, new object[] { "Placa", 0x0301UL, 0 } })
                {
                    var v = Call(acer, "GetGamingSysInfo", t[1], "gmInput", "Data");
                    if (probe) D("  GetGamingSysInfo 0x" + ((ulong)t[1]).ToString("X4") + " = " + v);
                    if (double.IsNaN(v) || v == 0) continue;
                    long o = (long)v; double c = (o >> 8) & 0xFF;
                    if (!OkT(c)) c = o & 0xFF;
                    T(l, (string)t[0], c, "Acer (WMI)", (int)t[2] == 1, (int)t[2] == 2);
                }
                if (l.Count > n0) Src("Acer");
            }

            // Lenovo (IdeaPad / Legion): métodos GetCPUTemp, GetFan1Speed…
            foreach (var kv in lenovo)
            {
                int n0 = l.Count; var o = kv.Key;
                foreach (var m in new[] { new object[] { "GetCPUTemp", "CPU", 1 }, new object[] { "GetIRTemp", "CPU", 1 }, new object[] { "GetCPUTemperature", "CPU", 1 }, new object[] { "GetGPUTemp", "GPU", 2 }, new object[] { "GetGPUTemperature", "GPU", 2 } })
                {
                    int k = (int)m[2];
                    if (l.Any(x => x.Unit == "°C" && (k == 1 ? x.Cpu : x.Gpu))) continue;
                    if (probe && !HasMethod(o, (string)m[0])) continue;
                    var v = Call(o, (string)m[0], null);
                    if (probe) D("  " + kv.Value + "." + m[0] + " = " + v);
                    if (double.IsNaN(v)) continue;
                    if (v > 200 && v < 4000) v = v / 10.0 - 273.15;
                    else if (v > 115 && v <= 65535) { int lo = (int)v & 0xFF, hi = ((int)v >> 8) & 0xFF; v = lo > 0 && lo <= 115 ? lo : hi > 0 && hi <= 115 ? hi : double.NaN; }
                    T(l, (string)m[1], v, "Lenovo (WMI)", k == 1, k == 2);
                }
                foreach (var m in new[] { new[] { "GetFan1Speed", "Ventoinha 1" }, new[] { "GetFan2Speed", "Ventoinha 2" } })
                {
                    if (probe && !HasMethod(o, m[0])) continue;
                    var v = Call(o, m[0], null);
                    if (probe) D("  " + kv.Value + "." + m[0] + " = " + v);
                    F(l, m[1], v, "Lenovo (WMI)");
                }
                if (l.Count > n0) Src("Lenovo");
            }

            // Dell, HP, MSI/Samsung/Gigabyte: propriedades das classes
            if (dell)
            {
                int n0 = l.Count;
                foreach (var o in All(@"root\wmi", "Dell_Fan")) { var d = Wmi.D(o); F(l, "Dell " + d.S("InstanceName"), new[] { "FanSpeed", "CurrentFanSpeed", "Speed", "RPM" }.Select(d.N).FirstOrDefault(x => !double.IsNaN(x)), "Dell (WMI)"); }
                foreach (var o in All(@"root\wmi", "Dell_TempSensor")) { var d = Wmi.D(o); var nm = d.S("InstanceName"); T(l, "Dell " + nm, new[] { "Temperature", "CurrentTemperature", "Temp" }.Select(d.N).FirstOrDefault(x => !double.IsNaN(x)), "Dell (WMI)", nm.IndexOf("CPU", StringComparison.OrdinalIgnoreCase) >= 0); }
                if (l.Count > n0) Src("Dell");
            }
            if (hp)
            {
                int n0 = l.Count;
                foreach (var ns in new[] { @"root\HP\InstrumentedBIOS", @"root\wmi" })
                    foreach (var o in All(ns, "HP_BIOSNumericSensor"))
                    {
                        var d = Wmi.D(o); var nm = d.S("Name"); var v = d.N("CurrentReading");
                        if (probe) D("  HP " + nm + " = " + v);
                        if (nm.IndexOf("Temp", StringComparison.OrdinalIgnoreCase) >= 0) T(l, "HP " + nm, v, "HP (WMI)", nm.IndexOf("CPU", StringComparison.OrdinalIgnoreCase) >= 0);
                        else if (nm.IndexOf("Fan", StringComparison.OrdinalIgnoreCase) >= 0) F(l, "HP " + nm, v, "HP (WMI)");
                    }
                if (l.Count > n0) Src("HP");
            }
            if (msi)
            {
                int n0 = l.Count;
                foreach (var cn in new[] { "MSI_Fan", "MSI_ACPI", "SGBM_WMI", "SAMSUNG_System", "GB_WMIACPI_Function" })
                    foreach (var o in All(@"root\wmi", cn))
                        foreach (PropertyData p in o.Properties)
                        {
                            if (p.Value == null || !(p.Value is int || p.Value is uint || p.Value is long || p.Value is ulong || p.Value is ushort || p.Value is double)) continue;
                            double v = Convert.ToDouble(p.Value, CultureInfo.InvariantCulture);
                            if (probe) D("  " + cn + "." + p.Name + " = " + v);
                            if (System.Text.RegularExpressions.Regex.IsMatch(p.Name, "Fan|Speed|RPM", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) F(l, cn + " " + p.Name, v, "OEM (WMI)");
                            else if (System.Text.RegularExpressions.Regex.IsMatch(p.Name, "Temp|Thermal", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) T(l, cn + " " + p.Name, v, "OEM (WMI)");
                        }
                if (l.Count > n0) Src("MSI/Samsung/Gigabyte");
            }

            // zonas térmicas ACPI: décimas de Kelvin. Muitas são fixas (valor falso), por isso só contam como CPU depois de variarem.
            int z0 = l.Count;
            if (zonesWmi)
                foreach (var o in All(@"root\wmi", "MSAcpi_ThermalZoneTemperature"))
                {
                    var d = Wmi.D(o); var nm = d.S("InstanceName"); var c = d.N("CurrentTemperature") / 10.0 - 273.15;
                    nm = nm.Contains("\\") ? nm.Substring(nm.LastIndexOf('\\') + 1) : nm;
                    T(l, "Zona térmica " + nm.Replace("_0", ""), c, "ACPI");
                }
            if (zonesPerf && l.Count == z0)
                foreach (var d in Wmi.C("Win32_PerfFormattedData_Counters_ThermalZoneInformation"))
                {
                    var raw = d.N("HighPrecisionTemperature"); if (!(raw > 0)) raw = d.N("Temperature") * 10;
                    var nm = d.S("Name"); nm = nm.Contains(".") ? nm.Substring(nm.LastIndexOf('.') + 1) : nm;
                    T(l, "Zona térmica " + nm, raw / 10.0 - 273.15, "ACPI");
                }
            foreach (var z in l.Skip(z0))
                lock (zoneRange) { double[] r; if (!zoneRange.TryGetValue(z.Name, out r)) zoneRange[z.Name] = r = new[] { z.V, z.V }; r[0] = Math.Min(r[0], z.V); r[1] = Math.Max(r[1], z.V); }
            if (l.Count > z0) Src("ACPI");
            if (probe) foreach (var x in l) D("  → " + x.Name + " = " + x.V + " " + x.Unit + " (" + x.Src + ")");
            return l;
        }

        /// <summary>Junta as leituras ao instantâneo dos sensores e preenche a temperatura do CPU quando a biblioteca não a dá.</summary>
        public static void Merge(Snap s)
        {
            var l = last;
            if (l.Count == 0) { if (double.IsNaN(s.CpuT)) CpuSrc = ""; return; }
            bool lhmFans = s.Rows.Any(r => r.Type == "Ventoinha");
            foreach (var x in l)
            {
                if (x.Unit != "°C" && lhmFans) continue;
                s.Rows.Add(new SRow { Hw = x.Src == "ACPI" ? "Zonas térmicas (Windows)" : "Fabricante — " + x.Src, HwType = "Oem", Name = x.Name, Type = x.Unit == "°C" ? "Temperatura" : x.Unit == "%" ? "Controlo" : "Ventoinha", Unit = x.Unit, V = x.V });
            }
            if (!double.IsNaN(s.CpuT)) { CpuSrc = ""; return; }
            var cpu = l.FirstOrDefault(x => x.Cpu && x.Unit == "°C");
            if (cpu != null) { s.CpuT = cpu.V; CpuSrc = cpu.Src; }
            else
            {
                OemRead best = null;
                lock (zoneRange)
                    foreach (var z in l.Where(x => x.Src == "ACPI"))
                    {
                        double[] r;
                        if (zoneRange.TryGetValue(z.Name, out r) && r[1] - r[0] >= 1 && (best == null || z.V > best.V)) best = z;
                    }
                if (best != null) { s.CpuT = best.V; CpuSrc = "zona térmica ACPI (aproximada)"; } else CpuSrc = "";
            }
            if (double.IsNaN(s.GpuT)) { var g = l.FirstOrDefault(x => x.Gpu && x.Unit == "°C"); if (g != null) s.GpuT = g.V; }
        }

        public static string Dump() { lock (dump) return dump.ToString(); }
    }

    // ================================================================== carregador
    public static class Charger
    {
        public static volatile bool Online, Charging, Present;
        public static double ChargeW = double.NaN, DischargeW = double.NaN, MaxChargeW = double.NaN, AdapterW = double.NaN;
        public static string AdapterSrc = "", Raw = "";
        /// <summary>Segundos seguidos com o carregador ligado e a bateria a descarregar (o carregador não chega para o consumo).</summary>
        public static volatile int WeakSecs;
        public static volatile int WeakMax;
        public static double WeakW = double.NaN;
        /// <summary>Capacidade original e atual (mWh), nível atual (%) e avaliação da velocidade de carga.</summary>
        public static double DesignMWh = double.NaN, FullMWh = double.NaN, Pct = double.NaN;
        public static volatile int SlowSecs, SlowMax, NoChgSecs, NoChgMax;
        public static double SlowW = double.NaN, NoChgPct = double.NaN, BestC = double.NaN;
        static bool scanned, capRead;
        /// <summary>Taxa de carga em "C" (potência de carga / capacidade original): 0,3–1 C é normal; abaixo de 0,1 C é lenta.</summary>
        public static double CRate { get { var cap = DesignMWh > 0 ? DesignMWh : FullMWh; return ChargeW > 0 && cap > 1000 ? ChargeW / (cap / 1000) : double.NaN; } }
        static DateTime lastPoll;

        public static void Poll()
        {
            var now = DateTime.Now;
            double dt = lastPoll == DateTime.MinValue ? 0 : (now - lastPoll).TotalSeconds;
            lastPoll = now;
            bool any = false;
            foreach (var d in Wmi.Q(@"root\wmi", "SELECT * FROM BatteryStatus"))
            {
                any = true;
                Online = d.S("PowerOnline") == "True"; Charging = d.S("Charging") == "True";
                var c = d.N("ChargeRate") / 1000; var dc = d.N("DischargeRate") / 1000;
                ChargeW = c >= 0 && c < 500 ? c : double.NaN; DischargeW = dc >= 0 && dc < 500 ? dc : double.NaN;
                if (Charging && ChargeW > 0) MaxChargeW = double.IsNaN(MaxChargeW) ? ChargeW : Math.Max(MaxChargeW, ChargeW);
                if (!capRead) { capRead = true; foreach (var s in Wmi.Q(@"root\wmi", "SELECT * FROM BatteryStaticData")) DesignMWh = s.N("DesignedCapacity"); foreach (var s in Wmi.Q(@"root\wmi", "SELECT * FROM BatteryFullChargedCapacity")) FullMWh = s.N("FullChargedCapacity"); }
                var rem = d.N("RemainingCapacity");
                Pct = FullMWh > 0 && rem >= 0 ? Math.Min(100, 100 * rem / FullMWh) : Sensors.Now.Bat;
                var cr = CRate;
                if (Charging && cr > 0 && Pct < 80) BestC = double.IsNaN(BestC) ? cr : Math.Max(BestC, cr);
                // carga lenta: a carregar abaixo de 80% (fase de corrente constante) a menos de 0,1 C
                bool slow = Online && Charging && Pct < 80 && cr > 0 && cr < 0.1;
                if (slow) { SlowSecs += (int)Math.Max(1, dt); SlowMax = Math.Max(SlowMax, SlowSecs); SlowW = ChargeW; } else SlowSecs = 0;
                // ligado e sem carregar, sem descarregar, com a bateria longe de cheia
                bool noChg = Online && !Charging && !(DischargeW > 1) && Pct < 75;
                if (noChg) { NoChgSecs += (int)Math.Max(1, dt); NoChgMax = Math.Max(NoChgMax, NoChgSecs); NoChgPct = Pct; } else NoChgSecs = 0;
                bool weak = Online && !Charging && DischargeW > 1;
                if (weak) { WeakSecs += (int)Math.Max(1, dt); WeakMax = Math.Max(WeakMax, WeakSecs); WeakW = double.IsNaN(WeakW) ? DischargeW : Math.Max(WeakW, DischargeW); } else WeakSecs = 0;
                break;
            }
            Present = any;
            if (any && !scanned) { scanned = true; try { Scan(); } catch { } }
        }

        /// <summary>Potência nominal do carregador: só alguns fabricantes a publicam (Dell Command | Monitor e classes com "Adapter/Watt").</summary>
        static void Scan()
        {
            var sb = new StringBuilder();
            foreach (var ns in new[] { @"root\dcim\sysman", @"root\wmi" })
            {
                List<string> classes = new List<string>();
                try
                {
                    using (var s = new ManagementObjectSearcher(new ManagementScope(ns), new ObjectQuery("SELECT * FROM meta_class"), new EnumerationOptions { Timeout = TimeSpan.FromSeconds(10), ReturnImmediately = true }))
                        foreach (ManagementClass c in s.Get())
                        {
                            var nm = c.ClassPath.ClassName;
                            if (nm.StartsWith("__") || nm.StartsWith("MSFT_") || nm.StartsWith("CIM_") && ns != @"root\dcim\sysman") continue;
                            bool hit = false;
                            foreach (PropertyData p in c.Properties) if (System.Text.RegularExpressions.Regex.IsMatch(p.Name, @"(?i)Adapter|Watt|Power.?Supply|(^|_)AC($|_)")) { hit = true; break; }
                            if (hit && (ns == @"root\dcim\sysman" || System.Text.RegularExpressions.Regex.IsMatch(nm, "(?i)Dell|DCIM|Lenovo|HP|Asus|Acer|Adapter|Charger|AC"))) classes.Add(nm);
                        }
                }
                catch { continue; }
                foreach (var cn in classes.Take(20))
                    foreach (var d in Wmi.Q(ns, "SELECT * FROM " + cn))
                        foreach (var kv in d)
                        {
                            if (kv.Value == null || !System.Text.RegularExpressions.Regex.IsMatch(kv.Key, @"(?i)Adapter|Watt|Power.?Supply|(^|_)AC($|_)")) continue;
                            sb.AppendLine(ns + " " + cn + "." + kv.Key + " = " + kv.Value);
                            double w;
                            if (double.IsNaN(AdapterW) && System.Text.RegularExpressions.Regex.IsMatch(kv.Key, "(?i)Watt|Rating|Output") && double.TryParse("" + kv.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out w) && w >= 15 && w <= 400) { AdapterW = w; AdapterSrc = cn; }
                        }
            }
            Raw = sb.ToString();
        }

        /// <summary>Texto para o relatório e para os detalhes da bateria.</summary>
        public static string Text()
        {
            if (!Present) return "";
            var s = Online ? (Charging ? "ligado, a carregar" + (ChargeW > 0 ? " a " + ChargeW.ToString("0.0", App.Pt) + " W" : "") : "ligado" + (DischargeW > 1 ? ", mas a bateria está a descarregar (" + DischargeW.ToString("0.0", App.Pt) + " W)" : ", sem carregar (bateria cheia)")) : "desligado";
            if (!double.IsNaN(AdapterW)) s += " · carregador de " + AdapterW.ToString("0") + " W";
            if (MaxChargeW > 0) s += " · carga máxima vista " + MaxChargeW.ToString("0.0", App.Pt) + " W";
            if (BestC > 0) s += " · velocidade de carga " + BestC.ToString("0.00", App.Pt) + " C (" + (BestC < 0.1 ? "lenta" : BestC < 0.25 ? "moderada" : "normal") + ")";
            return s;
        }

        /// <summary>Aviso quando o carregador ligado não chegou para o consumo durante pelo menos 30 s.</summary>
        public static string Warning()
        {
            if (WeakMax < 30)
            {
                if (SlowMax >= 120 && !(BestC >= 0.15)) return "A bateria carrega muito devagar (" + SlowW.ToString("0.0", App.Pt) + " W, " + (SlowW / ((DesignMWh > 0 ? DesignMWh : FullMWh) / 1000)).ToString("0.00", App.Pt) + " C): carregador fraco ou não original, cabo USB-C sem potência suficiente ou bateria a limitar a carga";
                if (NoChgMax >= 120) return "Carregador ligado mas a bateria não carrega (parada nos " + NoChgPct.ToString("0") + "%): confirme se está ativo um modo de conservação/limite de carga do fabricante; se não, carregador, ficha ou bateria com problema";
                return "";
            }
            return "Com o carregador ligado, a bateria descarregou durante " + Fmt.Time(TimeSpan.FromSeconds(WeakMax)) + (WeakW > 0 ? " (até " + WeakW.ToString("0.0", App.Pt) + " W)" : "") + ": carregador fraco, não original, cabo ou ficha com mau contacto";
        }
    }

    // ================================================================== suspeita principal
    public static class Diagnosis
    {
        public class Item { public string Title, Text; public int Sev; }   // Sev: 2 falha, 1 aviso

        static bool Has(HwTest t, params string[] words)
        {
            var all = new List<string> { t.Verdict ?? "" };
            lock (t.Warns) all.AddRange(t.Warns);
            return all.Any(s => words.Any(w => s.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0));
        }

        public static List<Item> Make(IEnumerable<HwTest> tests)
        {
            var ts = tests.Where(t => t.State != St.Parado && t.State != St.Corre && t.Key != "full" && t.Key != "burn" && t.Key != "fake").ToList();
            var r = new List<Item>();
            Func<string, HwTest> T = k => ts.FirstOrDefault(t => t.Key == k);
            var cpu = T("cpu"); var ram = T("ram"); var gpu = T("gpu"); var disk = T("disk"); var bat = T("bat") as BatTest; var board = T("board");
            bool thermal = ts.Any(t => t.Thermal);
            bool ramBad = ram != null && ram.State == St.Falhou && ram.Errors > 0;
            bool tdr = ts.Any(t => Has(t, "nvlddmkm", "amdkmdag", "amdwddmg", "Display 4101", "reinício do driver", "TDR"));
            bool gpuBad = gpu != null && gpu.State == St.Falhou && gpu.Errors > 0 && !gpu.Thermal;
            bool whea = ts.Any(t => Has(t, "WHEA"));
            bool cpuBad = cpu != null && cpu.State == St.Falhou && cpu.Errors > 0 && !cpu.Thermal;
            bool diskBad = disk != null && disk.State == St.Falhou && disk.Errors > 0;
            int subsys = (ramBad ? 1 : 0) + (gpuBad ? 1 : 0) + (cpuBad ? 1 : 0) + (diskBad ? 1 : 0);

            if (thermal)
                r.Add(new Item { Sev = 2, Title = "Arrefecimento", Text = "O teste parou por temperatura" + (ts.Where(t => t.Thermal).Select(t => " (" + t.Name + ")").FirstOrDefault() ?? "") + ". Limpe o pó, troque a pasta térmica, confirme que as ventoinhas rodam e que o dissipador está bem apertado. Só depois repita o teste; os outros erros podem ser consequência do calor." });
            if (subsys >= 2 && !thermal)
                r.Add(new Item { Sev = 2, Title = "Vários componentes com erros", Text = "Houve erros em " + string.Join(", ", new[] { ramBad ? "memória" : null, gpuBad ? "GPU/VRAM" : null, cpuBad ? "CPU" : null, diskBad ? "disco" : null }.Where(x => x != null)) + ". Quando falham várias peças ao mesmo tempo, a causa costuma ser comum: fonte de alimentação, motherboard, perfil XMP/EXPO ou overclock. Retire overclock e XMP, e repita cada teste sozinho: o que falhar isolado é o foco." });
            if (ramBad && subsys < 2)
                r.Add(new Item { Sev = 2, Title = "Memória RAM", Text = "A memória devolveu dados diferentes dos escritos (" + ram.Errors + " erro(s)). Desligue o XMP/EXPO, limpe os contactos, teste um módulo de cada vez e troque de ranhura. O módulo que falhar sozinho deve ser substituído." + (SysInfo.MixedRam() != "" ? " Os módulos são diferentes (" + SysInfo.MixedRam() + "): se só falha com os dois, suspeite do par ou do controlador de memória." : "") });
            if (MemDiag.Bad && !ramBad)
                r.Add(new Item { Sev = 2, Title = "Memória RAM (teste do Windows)", Text = "O teste de memória do Windows, feito ao arranque em " + MemDiag.When.ToString("dd/MM/yyyy") + ", encontrou erros. Teste um módulo de cada vez (e troque de ranhura); o módulo que falhar sozinho é o defeituoso." });
            if (gpuBad && subsys < 2)
                r.Add(new Item { Sev = 2, Title = tdr ? "GPU instável (VRAM e driver)" : "GPU / VRAM", Text = tdr ? "Erros na memória da gráfica e reinícios do driver de vídeo durante o teste. Trate como avaria da gráfica ou da alimentação dela (cabos PCIe, fonte), não como RAM do sistema. Repita o teste da VRAM com a gráfica fria; se voltar a falhar, a gráfica está suspeita." : "A memória da gráfica (VRAM) ou o núcleo devolveu resultados errados. Confirme que a gráfica não tem overclock, limpe-a e repita o teste da VRAM. Se os erros se repetirem, a gráfica está suspeita." });
            else if (tdr && !gpuBad)
                r.Add(new Item { Sev = 1, Title = "Driver de vídeo / alimentação da GPU", Text = "O driver de vídeo reiniciou durante os testes, mas a VRAM não mostrou erros. Reinstale o driver da gráfica (de preferência com o DDU), confirme os cabos de alimentação PCIe e a fonte. Não troque a RAM do sistema por causa disto." });
            if (cpuBad && subsys < 2)
                r.Add(new Item { Sev = 2, Title = "CPU / estabilidade", Text = "O processador calculou resultados errados sob carga. Retire overclock ou undervolt, reponha a BIOS nas predefinições e atualize-a. Se continuar, suspeite da alimentação do CPU (VRM da motherboard) ou do próprio CPU." });
            if (whea && !ramBad && !cpuBad)
                r.Add(new Item { Sev = 1, Title = "Erros de hardware (WHEA)", Text = "O Windows registou erros de hardware durante os testes. Um erro corrigido isolado não é avaria; se repetir sob carga, suspeite da memória, do controlador de memória do CPU ou do PCIe. Desligue o XMP e repita o teste da memória." });
            if (diskBad && subsys < 2)
                r.Add(new Item { Sev = 2, Title = "Disco", Text = "O disco teve erros de leitura ou SMART com falha. Faça já uma cópia dos dados do cliente e substitua o disco; troque também o cabo ou a ranhura se for SATA." });
            else if (disk != null && Has(disk, "SMART piorou", "engasga"))
                r.Add(new Item { Sev = 1, Title = "Disco sob carga", Text = "O disco não deu erros de leitura, mas piorou ou respondeu muito devagar durante o teste. Guarde os dados e vigie-o; se o SMART continuar a subir, troque-o." });
            if (bat != null && bat.Health > 0 && bat.Health < 60)
                r.Add(new Item { Sev = 1, Title = "Bateria", Text = "A bateria tem só " + bat.Health.ToString("0") + "% da capacidade original. Proponha a substituição ao cliente." });
            var cw = Charger.Warning();
            if (cw != "")
                r.Add(new Item { Sev = 1, Title = "Carregador", Text = cw + ". Experimente um carregador original com a potência certa." });
            var thr = ts.Select(t => t.CpuThr).FirstOrDefault(x => x != null && x.Found != "");
            if (thr != null && !thermal && thr.Found.Contains("energia"))
                r.Add(new Item { Sev = 1, Title = "Desempenho limitado pela energia", Text = "O CPU baixou a frequência por causa da alimentação (" + thr.Found.Replace("CPU: ", "") + "). Confirme o carregador e o plano de energia." });
            else if (thr != null && !thermal && thr.Found.Contains("térmic"))
                r.Add(new Item { Sev = 1, Title = "Desempenho limitado pela temperatura", Text = "O CPU baixou a frequência por aquecer, sem chegar a parar o teste. Limpeza e pasta térmica devem resolver." });
            if (r.Count == 0 && ts.Any(t => t.State == St.Falhou))
                r.Add(new Item { Sev = 2, Title = "Falha sem padrão claro", Text = "Houve falhas, mas o padrão não aponta para uma peça em concreto. Repita os testes de CPU, memória e GPU, um de cada vez." });
            return r;
        }
    }

    // ================================================================== aviso de temperatura antes do stress
    public static class TempGate
    {
        static bool askedThisSession;

        static bool Needs(HwTest t) { return t.Key == "cpu" || t.Key == "gpu" || t.Key == "full" || t.Key == "board" || t.Key == "ram" || t.Key == "burn"; }

        /// <summary>true = pode começar. Pergunta uma vez por sessão quando não há temperatura do CPU.</summary>
        public static bool Check(IWin32Window owner, HwTest t)
        {
            if (!Needs(t) || askedThisSession || App.Dev.Contains("R")) return true;   // R: autoteste sem janelas
            if (!double.IsNaN(Sensors.Now.CpuT)) return true;
            if (!OemSensors.Probed) return true;   // ainda a ler: não incomoda
            askedThisSession = true;
            using (var f = new Form { Text = "Temperatura do CPU indisponível", FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent, BackColor = UI.Card, ForeColor = UI.Ink, Font = UI.F(9.5f), ClientSize = new Size(UI.S(520), UI.S(210)) })
            {
                var l = new Label { Location = new Point(UI.S(18), UI.S(16)), Size = new Size(UI.S(484), UI.S(124)), ForeColor = UI.Ink, BackColor = UI.Card,
                    Text = "Não há leitura da temperatura do CPU neste computador" + (!Sensors.PawnIo ? " (falta o driver térmico PawnIO)." : !App.IsAdmin() ? " (a aplicação não está a correr como administrador)." : ".") + "\n\nSem ela, o teste não consegue parar sozinho se o CPU aquecer demais, nem dar a pontuação do arrefecimento.\n\nPode instalar o driver agora (depois é preciso reabrir a aplicação) ou continuar sem temperatura." };
                var go = new Btn("Continuar mesmo assim", (o, e) => { f.DialogResult = DialogResult.OK; }) { Height = UI.S(32) };
                var inst = new Btn("Instalar driver térmico", (o, e) => { f.DialogResult = DialogResult.Retry; }) { Height = UI.S(32) }.Primary();
                var no = new Btn("Cancelar", (o, e) => { f.DialogResult = DialogResult.Cancel; }) { Height = UI.S(32) };
                int x = f.ClientSize.Width - UI.S(18);
                foreach (var b in new[] { no, go, inst }) { x -= b.Width; b.Location = new Point(x, f.ClientSize.Height - UI.S(48)); x -= UI.S(8); }
                f.Controls.AddRange(new Control[] { l, go, inst, no });
                var r = f.ShowDialog(owner);
                if (r == DialogResult.Retry) { InstallDriver(owner); return false; }
                return r == DialogResult.OK;
            }
        }

        /// <summary>Instala o PawnIO pelo winget (janela visível); sem winget, abre a página oficial.</summary>
        public static void InstallDriver(IWin32Window owner)
        {
            if (Sensors.PawnIo && Sensors.LhmOk) { Msg.Show(owner, "O driver térmico (PawnIO) já está instalado.", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            string wg = null;
            try
            {
                var p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe");
                if (File.Exists(p)) wg = p;
            }
            catch { }
            if (wg == null) { App.Open("https://pawnio.eu"); Msg.Show(owner, "Abri a página do PawnIO. Descarregue e instale o driver, e depois reabra a aplicação.", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            if (Msg.Show(owner, "Vai ser instalado o driver PawnIO (gratuito, usado por LibreHardwareMonitor e FanControl) através do winget do Windows.\n\nNo fim, feche e volte a abrir a aplicação. Continuar?", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try
            {
                Log.Add("INFO", "Sensores", "A instalar o driver térmico PawnIO pelo winget.");
                Process.Start(new ProcessStartInfo("cmd.exe", "/c \"\"" + wg + "\" install --id namazso.PawnIO -e --accept-source-agreements --accept-package-agreements & echo. & echo Feche esta janela e reabra o Diagnostico PC. & pause\"") { UseShellExecute = true });
            }
            catch (Exception e) { Log.Add("AVISO", "Sensores", "winget: " + e.Message); App.Open("https://pawnio.eu"); }
        }
    }

    // ================================================================== pacote de diagnóstico
    public static class DiagPack
    {
        public static string Make()
        {
            var dir = Path.Combine(App.Docs, "Diagnóstico");
            Directory.CreateDirectory(dir);
            var safe = new string((Environment.MachineName ?? "PC").Where(char.IsLetterOrDigit).ToArray());
            var zip = Path.Combine(dir, "Diagnostico_" + safe + "_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".zip");
            var files = new Dictionary<string, string>();
            var sb = new StringBuilder();
            sb.AppendLine(App.Name + " " + App.Version + " · " + DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss"));
            sb.AppendLine("Windows " + Environment.OSVersion.Version + " · " + (Environment.Is64BitOperatingSystem ? "64 bits" : "32 bits") + " · administrador: " + App.IsAdmin());
            sb.AppendLine("Sensores: " + Sensors.Status + " · PawnIO: " + Sensors.PawnIo + " · fonte da temperatura do CPU: " + (OemSensors.CpuSrc == "" ? "biblioteca de sensores" : OemSensors.CpuSrc));
            sb.AppendLine();
            List<string[]> si; lock (SysInfo.Rows) si = SysInfo.Rows.ToList();
            foreach (var r in si) sb.AppendLine(r[0] + ": " + r[1]);
            files["sistema.txt"] = sb.ToString();

            sb.Clear();
            foreach (var r in Sensors.Now.Rows) sb.AppendLine(r.HwType + " | " + r.Hw + " | " + r.Type + " | " + r.Name + " = " + r.V.ToString("0.###", CultureInfo.InvariantCulture) + " " + r.Unit + " (mín. " + r.Min.ToString("0.#", CultureInfo.InvariantCulture) + ", máx. " + r.Max.ToString("0.#", CultureInfo.InvariantCulture) + ")");
            files["sensores.txt"] = sb.ToString();

            files["fabricante.txt"] = "Fontes encontradas: " + string.Join(", ", OemSensors.Sources) + "\r\n\r\n" + OemSensors.Dump() + "\r\nCarregador: " + Charger.Text() + "\r\n" + Charger.Raw;

            sb.Clear();
            foreach (var q in new[] { new[] { @"root\cimv2", "Win32_ComputerSystem" }, new[] { @"root\cimv2", "Win32_BaseBoard" }, new[] { @"root\cimv2", "Win32_BIOS" }, new[] { @"root\cimv2", "Win32_Processor" }, new[] { @"root\cimv2", "Win32_Battery" }, new[] { @"root\cimv2", "Win32_Fan" }, new[] { @"root\cimv2", "Win32_TemperatureProbe" }, new[] { @"root\cimv2", "Win32_PerfFormattedData_Counters_ThermalZoneInformation" }, new[] { @"root\wmi", "BatteryStatus" }, new[] { @"root\wmi", "BatteryStaticData" }, new[] { @"root\wmi", "BatteryFullChargedCapacity" }, new[] { @"root\wmi", "MSAcpi_ThermalZoneTemperature" } })
            {
                sb.AppendLine("== " + q[0] + " " + q[1]);
                foreach (var d in Wmi.Q(q[0], "SELECT * FROM " + q[1]))
                {
                    foreach (var kv in d) if (kv.Value != null && !(kv.Value is Array)) sb.AppendLine("  " + kv.Key + " = " + kv.Value);
                    sb.AppendLine();
                }
            }
            sb.AppendLine("== Classes de fabricante em root\\wmi");
            try
            {
                using (var s = new ManagementObjectSearcher(new ManagementScope(@"root\wmi"), new ObjectQuery("SELECT * FROM meta_class"), new EnumerationOptions { Timeout = TimeSpan.FromSeconds(15), ReturnImmediately = true }))
                    foreach (ManagementClass c in s.Get())
                        if (System.Text.RegularExpressions.Regex.IsMatch(c.ClassPath.ClassName, "(?i)asus|acer|dell|hp_|lenovo|msi|samsung|gb_|gigabyte|fan|therm|temp|battery|charger|adapter"))
                            sb.AppendLine("  " + c.ClassPath.ClassName + " (" + string.Join(", ", c.Methods.Cast<MethodData>().Select(m => m.Name + "()")) + ")");
            }
            catch (Exception e) { sb.AppendLine("  erro: " + e.Message); }
            files["wmi.txt"] = sb.ToString();

            try { var lg = Path.Combine(App.Data, "logs", DateTime.Now.ToString("yyyy-MM-dd") + ".log"); if (File.Exists(lg)) files["log.txt"] = File.ReadAllText(lg, Encoding.UTF8); } catch { }

            using (var fs = new FileStream(zip, FileMode.Create))
            using (var a = new ZipArchive(fs, ZipArchiveMode.Create))
                foreach (var kv in files)
                {
                    var e = a.CreateEntry(kv.Key, CompressionLevel.Optimal);
                    using (var w = new StreamWriter(e.Open(), new UTF8Encoding(true))) w.Write(kv.Value.Replace("\r\n", "\n").Replace("\n", "\r\n"));
                }
            Log.Add("INFO", "Diagnóstico", "Pacote de diagnóstico criado: " + zip);
            return zip;
        }
    }
}
