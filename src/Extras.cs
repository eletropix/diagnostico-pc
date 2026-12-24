// Peças de apoio da versão 1.2: modo pendrive, contadores de desempenho do CPU, nvidia-smi, smartctl, BitLocker,
// deteção de limitação de frequência e padrões extra de memória (perfil Caça).
// Desenvolvido por eletropix.pt
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace HardTest
{
    /// <summary>Modo pendrive: com a aplicação numa pen (ou com "portatil.txt" ao lado do .exe), os dados ficam na pen e nada fica no PC do cliente.</summary>
    public static class Portable
    {
        public static bool On;
        public static string Root = "", Drive = "";
        public const string TmpName = ".EletroPixHWTest_tmp";

        public static void Init()
        {
            try
            {
                string dir = Path.GetDirectoryName(System.Windows.Forms.Application.ExecutablePath);
                string root = Path.GetPathRoot(dir);
                bool removable = new DriveInfo(root).DriveType == DriveType.Removable;
                bool forced = File.Exists(Path.Combine(dir, "portatil.txt"));
                if (!removable && !forced) return;
                string r = App.Folder(dir, "Dados " + App.Name, "Dados HW Test");
                Directory.CreateDirectory(r);
                File.WriteAllText(Path.Combine(r, ".teste"), "");   // a pen pode estar protegida contra escrita
                File.Delete(Path.Combine(r, ".teste"));
                Root = r; Drive = root.TrimEnd('\\'); On = true;
            }
            catch { On = false; }
        }

        /// <summary>Pasta temporária para o teste de escrita num volume (nunca na pen, se a aplicação estiver numa).</summary>
        public static string TmpDir(string letter) { return Path.Combine(letter + "\\", TmpName); }

        /// <summary>Apaga ficheiros temporários que tenham ficado de um teste interrompido (em todos os discos fixos).</summary>
        public static void Clean()
        {
            foreach (var d in DriveInfo.GetDrives())
                try
                {
                    if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                    var p = Path.Combine(d.RootDirectory.FullName, TmpName);
                    if (Directory.Exists(p)) Directory.Delete(p, true);
                }
                catch { }
        }
    }

    /// <summary>Frequência efetiva e limitação do CPU pelos contadores do Windows (PDH, nomes em inglês: funcionam em Windows português).</summary>
    public static class CpuPerf
    {
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhOpenQuery(string src, IntPtr user, out IntPtr q);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhAddEnglishCounter(IntPtr q, string path, IntPtr user, out IntPtr c);
        [DllImport("pdh.dll")] static extern int PdhCollectQueryData(IntPtr q);
        [DllImport("pdh.dll")] static extern int PdhGetFormattedCounterValue(IntPtr c, uint fmt, IntPtr type, out Val v);
        [StructLayout(LayoutKind.Explicit)] struct Val { [FieldOffset(0)] public uint Status; [FieldOffset(8)] public double D; }

        static IntPtr q, cPerf, cLim;
        static bool ok, tried;
        public static double BaseMhz = double.NaN;

        static void Open()
        {
            tried = true;
            try
            {
                foreach (var p in Wmi.C("Win32_Processor", "MaxClockSpeed")) { BaseMhz = p.N("MaxClockSpeed"); break; }
                if (PdhOpenQuery(null, IntPtr.Zero, out q) != 0) return;
                if (PdhAddEnglishCounter(q, @"\Processor Information(_Total)\% Processor Performance", IntPtr.Zero, out cPerf) != 0) return;
                if (PdhAddEnglishCounter(q, @"\Processor Information(_Total)\% Performance Limit", IntPtr.Zero, out cLim) != 0) cLim = IntPtr.Zero;
                PdhCollectQueryData(q);
                ok = true;
            }
            catch { ok = false; }
        }

        /// <summary>Lê uma amostra (chamar uma vez por segundo): frequência efetiva em MHz e limitação em %.</summary>
        public static void Sample(out double mhz, out double limit)
        {
            mhz = limit = double.NaN;
            if (!tried) Open();
            if (!ok) return;
            try
            {
                if (PdhCollectQueryData(q) != 0) return;
                Val v;
                if (PdhGetFormattedCounterValue(cPerf, 0x200, IntPtr.Zero, out v) == 0 && v.Status <= 1 && BaseMhz > 0) mhz = BaseMhz * v.D / 100.0;
                if (cLim != IntPtr.Zero && PdhGetFormattedCounterValue(cLim, 0x200, IntPtr.Zero, out v) == 0 && v.Status <= 1) limit = v.D;
            }
            catch { }
        }
    }

    /// <summary>Leitura da placa NVIDIA pelo nvidia-smi (frequência, motivos de limitação, potência).</summary>
    public class NvSample { public double Clock = double.NaN, MaxClock = double.NaN, Power = double.NaN, Limit = double.NaN, Temp = double.NaN, MemUsed = double.NaN; public long Reasons = -1; public string Name = ""; }
    public static class NvSmi
    {
        static string exe; static bool searched; static int fields;   // 1 = nomes novos (clocks_event_reasons), 2 = antigos
        public static string Exe
        {
            get
            {
                if (!searched)
                {
                    searched = true;
                    foreach (var p in new[] { Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"NVIDIA Corporation\NVSMI\nvidia-smi.exe") })
                        if (File.Exists(p)) { exe = p; break; }
                }
                return exe;
            }
        }

        public static NvSample Read()
        {
            if (Exe == null) return null;
            string common = "name,clocks.gr,clocks.max.gr,power.draw,power.limit,temperature.gpu,memory.used";
            for (int f = fields == 0 ? 1 : fields; f <= 2; f++)
            {
                string q = common + (f == 1 ? ",clocks_event_reasons.active" : ",clocks_throttle_reasons.active");
                string o = Proc.Run(Exe, "--query-gpu=" + q + " --format=csv,noheader,nounits", 8000);
                if (o == null || o.IndexOf(',') < 0 || o.Contains("not a valid field") || o.Contains("Invalid")) { if (fields != 0) return null; continue; }
                fields = f;
                var p = o.Split('\n')[0].Split(',').Select(x => x.Trim()).ToArray();
                if (p.Length < 8) return null;
                Func<string, double> d = s => { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; };
                var r = new NvSample { Name = p[0], Clock = d(p[1]), MaxClock = d(p[2]), Power = d(p[3]), Limit = d(p[4]), Temp = d(p[5]), MemUsed = d(p[6]) };
                string h = p[7].Replace("0x", "");
                long rs; if (long.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rs)) r.Reasons = rs;
                return r;
            }
            return null;
        }

        /// <summary>Motivos de limitação que indicam problema (a limitação por potência sob carga máxima é normal).</summary>
        public static string Bad(long r)
        {
            if (r <= 0) return "";
            var l = new List<string>();
            if ((r & 0x40) != 0) l.Add("térmica por hardware");
            if ((r & 0x20) != 0) l.Add("térmica");
            if ((r & 0x80) != 0) l.Add("travão de potência (fonte/cabo)");
            if ((r & 0x08) != 0 && (r & 0xC0) == 0) l.Add("abrandamento por hardware");
            return string.Join(", ", l.ToArray());
        }
        public static string All(long r)
        {
            if (r < 0) return "—";
            if (r == 0 || r == 1) return "nenhuma";
            var b = Bad(r);
            if ((r & 0x04) != 0) b = b == "" ? "limite de potência (normal sob carga)" : b + ", limite de potência";
            return b == "" ? "0x" + r.ToString("X") : b;
        }
    }

    /// <summary>Corre um programa escondido e devolve o que escreveu (ou null).</summary>
    public static class Proc
    {
        public static string Run(string exe, string args, int timeoutMs)
        {
            try
            {
                using (var p = new Process { StartInfo = new ProcessStartInfo(exe, args) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 } })
                {
                    p.Start();
                    var t = p.StandardOutput.ReadToEndAsync();
                    if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } return null; }
                    return t.Result;
                }
            }
            catch { return null; }
        }
    }

    /// <summary>Deteta limitação de frequência: queda sustentada em relação à frequência que o componente atingiu no início da carga.</summary>
    public class Throttle
    {
        readonly string what;
        readonly List<double> start = new List<double>();
        double baseF = double.NaN; int low, lim, n;
        public double Min = double.NaN, Max = double.NaN;
        public string Text = "—", Found = "";

        public Throttle(string what) { this.what = what; }

        /// <param name="limitPct">% Performance Limit do Windows (CPU) ou NaN</param>
        /// <param name="nvBad">motivos NVIDIA que indicam problema, ou ""</param>
        public void Feed(double f, double load, double temp, double limitPct, string nvBad, bool onBattery)
        {
            n++;
            if (!double.IsNaN(f) && f > 0) { Min = double.IsNaN(Min) ? f : Math.Min(Min, f); Max = double.IsNaN(Max) ? f : Math.Max(Max, f); }
            if (nvBad != "") { Report("limitação " + nvBad + " (nvidia-smi)"); return; }
            if (!(load >= 85) || double.IsNaN(f) || f <= 0) { low = lim = 0; return; }
            if (n >= 4 && n <= 20) start.Add(f);
            if (n == 21 && start.Count > 3) { var s = start.OrderBy(x => x).ToList(); baseF = s[s.Count / 2]; }
            if (!double.IsNaN(limitPct) && limitPct > 0 && limitPct < 95) lim++; else lim = 0;   // 100% = sem limite
            if (!double.IsNaN(baseF) && f < baseF * .8) low++; else low = 0;
            string cause = temp >= 90 ? "causa térmica (" + temp.ToString("0") + " °C)" : onBattery ? "causa de energia: está na bateria" : Charger.WeakSecs >= 10 ? "causa de energia: o carregador não chega para o consumo" : double.IsNaN(temp) ? "causa indeterminada (sem temperatura do CPU)" : "limite de potência do CPU ou da motherboard (VRM), sem aquecer";
            if (low >= 12) Report("frequência caiu de " + baseF.ToString("0") + " para " + f.ToString("0") + " MHz sob carga, " + cause);
            else if (lim >= 15) Report("o Windows limitou o CPU a " + limitPct.ToString("0") + "% do desempenho sob carga, " + cause);
            if (Found == "") Text = double.IsNaN(baseF) ? "a medir" : "nenhuma";
        }

        void Report(string s) { if (Found != "") return; Found = what + ": " + s; Text = "Sim"; }
    }

    /// <summary>Saúde do disco pelo smartctl (smartmontools, embutido): atributos críticos, registos de erros e autoteste.</summary>
    public class SmartInfo
    {
        public string Dev = "", Model = "", Protocol = "", Raw = "";
        public bool Ok, Passed = true, HasSelfTest;
        public List<string[]> Rows = new List<string[]>();      // atributo, valor, estado
        public List<string[]> Logs = new List<string[]>();      // tipo, horas, resultado
        public List<string> Errors = new List<string>(), Warns = new List<string>();
        public Dictionary<string, object> J;
        /// <summary>Vida restante estimada do SSD ("" se não se sabe).</summary>
        public string Life = ""; public bool LifeWarn;
    }

    public static class SmartCtl
    {
        static string exe; static bool done;
        public static string Exe
        {
            get
            {
                if (done) return exe;
                done = true;
                try
                {
                    var b = Embedded.Bytes("smartctl.exe");
                    if (b == null) return null;
                    var d = Path.Combine(App.Data, "bin"); Directory.CreateDirectory(d);
                    var f = Path.Combine(d, "smartctl-7.5.exe");
                    if (!File.Exists(f) || new FileInfo(f).Length != b.Length) File.WriteAllBytes(f, b);
                    exe = f;
                }
                catch (Exception e) { Log.Add("AVISO", "SMART", "smartctl indisponível: " + e.Message); }
                return exe;
            }
        }

        /// <summary>Nome do disco físico N para o smartctl (PhysicalDrive0 = /dev/sda).</summary>
        public static string DevName(int n)
        {
            string s = "";
            n++;
            while (n > 0) { n--; s = (char)('a' + n % 26) + s; n /= 26; }
            return "/dev/sd" + s;
        }

        static readonly System.Web.Script.Serialization.JavaScriptSerializer js = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = 1 << 24 };
        public static Dictionary<string, object> Json(string args, int timeout = 30000)
        {
            if (Exe == null) return null;
            var o = Proc.Run(Exe, args + " -j", timeout);
            if (string.IsNullOrEmpty(o)) return null;
            try { return js.DeserializeObject(o) as Dictionary<string, object>; } catch { return null; }
        }

        /// <summary>Valor num caminho "a.b.c" (números de lista permitidos: "table.0.id").</summary>
        public static object G(object j, string path)
        {
            foreach (var k in path.Split('.'))
            {
                if (j == null) return null;
                var d = j as Dictionary<string, object>;
                if (d != null) { object v; j = d.TryGetValue(k, out v) ? v : null; continue; }
                var a = j as IList; int i;
                if (a != null && int.TryParse(k, out i) && i < a.Count) { j = a[i]; continue; }
                return null;
            }
            return j;
        }
        public static double N(object j, string p) { var v = G(j, p); if (v == null) return double.NaN; try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); } catch { return double.NaN; } }
        public static string S(object j, string p) { var v = G(j, p); return v == null ? "" : Convert.ToString(v, CultureInfo.InvariantCulture); }
        static IList L(object j, string p) { return G(j, p) as IList ?? new object[0]; }

        /// <summary>Lê tudo o que o smartctl sabe do disco físico N e aplica as regras de bancada.</summary>
        static readonly Dictionary<int, SmartInfo> last = new Dictionary<int, SmartInfo>();
        /// <summary>Última leitura do disco físico N (para o Estado do Windows), ou null.</summary>
        public static SmartInfo Last(int n) { lock (last) { SmartInfo r; return last.TryGetValue(n, out r) ? r : null; } }

        public static SmartInfo Read(int n)
        {
            var r = Read0(n);
            if (r.Ok) lock (last) last[n] = r;
            return r;
        }

        static SmartInfo Read0(int n)
        {
            var r = new SmartInfo { Dev = DevName(n) };
            Dictionary<string, object> j = null;
            foreach (var t in new[] { "", " -d sat", " -d nvme" })
            {
                j = Json("-x" + t + " " + r.Dev);
                if (j != null && G(j, "device.protocol") != null && (j.ContainsKey("smart_status") || j.ContainsKey("nvme_smart_health_information_log") || j.ContainsKey("ata_smart_attributes"))) break;
            }
            if (j == null || G(j, "device.protocol") == null) return r;
            r.J = j; r.Ok = true;
            r.Model = S(j, "model_name"); r.Protocol = S(j, "device.protocol");
            if (G(j, "smart_status.passed") is bool) r.Passed = (bool)G(j, "smart_status.passed");
            if (!r.Passed) r.Errors.Add("O próprio disco declara falha SMART");
            Func<double, string> I = v => double.IsNaN(v) ? "—" : v.ToString("N0", App.Pt);
            var poh = N(j, "power_on_time.hours"); if (!double.IsNaN(poh)) r.Rows.Add(new[] { "Horas ligado", I(poh) + " h", "" });

            if (r.Protocol == "NVMe")
            {
                var h = G(j, "nvme_smart_health_information_log");
                double cw = N(h, "critical_warning"), used = N(h, "percentage_used"), spare = N(h, "available_spare"), spth = N(h, "available_spare_threshold"),
                       media = N(h, "media_errors"), elog = N(h, "num_err_log_entries"), unsafeS = N(h, "unsafe_shutdowns"), tbw = N(h, "data_units_written");
                string cws = cw > 0 ? CritText((int)cw) : "nenhum";
                r.Rows.Add(new[] { "Aviso crítico", cws, cw > 0 ? ((int)cw == 2 ? "Aviso" : "Erro") : "OK" });
                if (cw > 0) { if ((int)cw == 2) r.Warns.Add("NVMe: aviso de temperatura"); else r.Errors.Add("NVMe: " + cws); }
                r.Rows.Add(new[] { "Vida usada", double.IsNaN(used) ? "—" : used.ToString("0") + "%", used >= 100 ? "Aviso" : "OK" });
                if (used >= 100) r.Warns.Add("NVMe: vida útil nominal esgotada (" + used.ToString("0") + "%); funciona, mas está no fim da garantia");   // desgaste ≠ avaria
                r.Rows.Add(new[] { "Reserva disponível", double.IsNaN(spare) ? "—" : spare.ToString("0") + "% (mín. " + spth.ToString("0") + "%)", spare < spth ? "Erro" : "OK" });
                r.Rows.Add(new[] { "Erros de media", I(media), media > 0 ? "Erro" : "OK" });
                if (media > 0) r.Errors.Add("NVMe: " + I(media) + " erro(s) de media (dados ilegíveis)");
                r.Rows.Add(new[] { "Registo de erros", I(elog) + " entrada(s)", "" });   // sem erros de media não é avaria (o Windows também escreve aqui)
                r.Rows.Add(new[] { "Desligar sem encerrar", I(unsafeS), "" });
                if (!double.IsNaN(tbw)) r.Rows.Add(new[] { "Dados escritos", (tbw * 512000 / 1e12).ToString("0.0", App.Pt) + " TB", "" });
                r.HasSelfTest = G(j, "nvme_self_test_log") != null || (N(j, "nvme_controller_capabilities.self_test") == 1) || S(j, "nvme_optional_admin_commands.self_test") == "True";
                foreach (var e in L(j, "nvme_self_test_log.table").Cast<object>().Take(10))
                    r.Logs.Add(new[] { "Autoteste " + S(e, "self_test_code.string"), I(N(e, "power_on_hours")), S(e, "self_test_result.string") });
                var last = L(j, "nvme_self_test_log.table").Cast<object>().FirstOrDefault();
                if (last != null) { var v = N(last, "self_test_result.value"); r.Rows.Add(new[] { "Último autoteste", S(last, "self_test_result.string"), v == 0 ? "OK" : v == 1 || v == 2 ? "" : "Erro" }); if (v >= 3 && v <= 7) r.Errors.Add("O último autoteste do disco falhou: " + S(last, "self_test_result.string")); }
            }
            else
            {
                Func<int, double> A = id => { foreach (var a in L(j, "ata_smart_attributes.table")) if ((int)N(a, "id") == id) return N(a, "raw.value"); return double.NaN; };
                foreach (var a in L(j, "ata_smart_attributes.table"))
                    if (S(a, "when_failed") == "now") r.Errors.Add("Atributo SMART " + S(a, "name") + " abaixo do limite do fabricante");
                Action<int, string, string, bool> chk = (id, name, msg, err) =>
                {
                    var v = A(id); if (double.IsNaN(v)) return;
                    r.Rows.Add(new[] { name, I(v), v > 0 ? (err ? "Erro" : "Aviso") : "OK" });
                    if (v > 0) (err ? r.Errors : r.Warns).Add(msg.Replace("{0}", I(v)));
                };
                chk(5, "Setores realocados", "{0} setor(es) realocado(s): o disco já substituiu zonas danificadas", false);
                chk(196, "Eventos de realocação", "{0} evento(s) de realocação", false);
                chk(197, "Setores pendentes", "{0} setor(es) pendente(s): zonas ilegíveis à espera de realocação", true);
                chk(198, "Incorrigíveis offline", "{0} setor(es) incorrigível(is)", true);
                chk(187, "Erros não corrigidos", "{0} erro(s) não corrigido(s) comunicado(s)", false);
                chk(199, "Erros CRC (cabo)", "{0} erro(s) de comunicação: verifique o cabo SATA ou a ficha", false);
                var wear = A(231); var wl = A(177);
                double ec = N(j, "ata_smart_error_log.extended.count"); if (double.IsNaN(ec)) ec = N(j, "ata_smart_error_log.summary.count");
                if (!double.IsNaN(ec)) { r.Rows.Add(new[] { "Registo de erros", I(ec) + " erro(s)", ec > 0 ? "Aviso" : "OK" }); if (ec > 0) r.Warns.Add("O disco guardou " + I(ec) + " erro(s) no histórico (podem ser antigos)"); }
                r.HasSelfTest = !double.IsNaN(N(j, "ata_smart_data.self_test.polling_minutes.short"));
                var tbl = L(j, "ata_smart_self_test_log.extended.table"); if (tbl.Count == 0) tbl = L(j, "ata_smart_self_test_log.standard.table");
                foreach (var e in tbl.Cast<object>().Take(10))
                    r.Logs.Add(new[] { "Autoteste " + S(e, "type.string"), I(N(e, "lifetime_hours")), S(e, "status.string") });
                if (tbl.Count > 0)
                {
                    var e = tbl[0]; bool ok2 = !(G(e, "status.passed") is bool) || (bool)G(e, "status.passed");
                    r.Rows.Add(new[] { "Último autoteste", S(e, "status.string"), ok2 ? "OK" : "Erro" });
                    if (!ok2) r.Errors.Add("O último autoteste do disco falhou: " + S(e, "status.string"));
                }
                foreach (var e in L(j, "ata_smart_error_log.extended.table").Cast<object>().Take(5))
                    r.Logs.Add(new[] { "Erro " + S(e, "error_description"), I(N(e, "lifetime_hours")), S(e, "error_description") });
            }
            var tc = N(j, "temperature.current"); if (!double.IsNaN(tc)) r.Rows.Add(new[] { "Temperatura (SMART)", tc.ToString("0") + " °C", tc >= 70 ? "Aviso" : "" });
            try { bool lw; r.Life = SsdLife.Calc(j, r.Protocol, out lw); r.LifeWarn = lw; if (r.Life != "") { r.Rows.Add(new[] { "Vida restante", r.Life, lw ? "Aviso" : "OK" }); if (lw) r.Warns.Add("SSD: vida restante " + r.Life); } } catch { }
            r.Rows.Insert(0, new[] { "Resultado SMART", r.Passed ? "Passou" : "Falhou", r.Passed ? "OK" : "Erro" });
            return r;
        }

        static string CritText(int c)
        {
            var l = new List<string>();
            if ((c & 1) != 0) l.Add("reserva abaixo do mínimo");
            if ((c & 2) != 0) l.Add("temperatura");
            if ((c & 4) != 0) l.Add("fiabilidade degradada");
            if ((c & 8) != 0) l.Add("só de leitura");
            if ((c & 16) != 0) l.Add("cópia de segurança volátil falhou");
            return string.Join(", ", l.ToArray());
        }

        /// <summary>Estado do autoteste em curso: % restante (ou -1 se terminou) e texto.</summary>
        public static int SelfTestProgress(int n, string type, out string status, out bool passed)
        {
            status = ""; passed = true;
            var j = Json("-c -l selftest" + type + " " + DevName(n), 20000);
            if (j == null) { status = "sem resposta"; return -1; }
            if (S(j, "device.protocol") == "NVMe")
            {
                var op = N(j, "nvme_self_test_log.current_self_test_operation.value");
                if (op > 0) { var pc = N(j, "nvme_self_test_log.current_self_test_completion_percent"); status = "a decorrer"; return double.IsNaN(pc) ? 50 : (int)(100 - pc); }
                var last = G(j, "nvme_self_test_log.table.0");
                status = S(last, "self_test_result.string"); var v = N(last, "self_test_result.value"); passed = !(v >= 3 && v <= 7); return -1;
            }
            var sv = N(j, "ata_smart_data.self_test.status.value");
            if (sv >= 240 && sv <= 255) { var rp = N(j, "ata_smart_data.self_test.status.remaining_percent"); status = "a decorrer"; return double.IsNaN(rp) ? (int)((sv - 240) * 10) : (int)rp; }
            var t0 = G(j, "ata_smart_self_test_log.standard.table.0") ?? G(j, "ata_smart_self_test_log.extended.table.0");
            status = S(t0, "status.string"); passed = !(G(t0, "status.passed") is bool) || (bool)G(t0, "status.passed");
            return -1;
        }
    }

    /// <summary>Estado do BitLocker por letra (C: → "Ativo"...). Precisa de administrador.</summary>
    public static class BitLocker
    {
        public static Dictionary<string, string> Read()
        {
            var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var v in Wmi.Q(@"root\CIMV2\Security\MicrosoftVolumeEncryption", "SELECT DriveLetter,ProtectionStatus,ConversionStatus FROM Win32_EncryptableVolume"))
            {
                string l = v.S("DriveLetter"); if (l == "") continue;
                int p = (int)(double.IsNaN(v.N("ProtectionStatus")) ? -1 : v.N("ProtectionStatus")), c = (int)(double.IsNaN(v.N("ConversionStatus")) ? -1 : v.N("ConversionStatus"));
                r[l] = p == 1 ? "Ativo" : c == 1 || c == 2 ? "Encriptado, proteção suspensa" : c == 0 ? "Desligado" : p == 2 ? "Desconhecido (volume bloqueado?)" : "Desligado";
            }
            return r;
        }

        static Dictionary<string, string> cache;
        /// <summary>Estado lido uma vez (vazio sem administrador).</summary>
        public static Dictionary<string, string> State { get { if (cache == null) { try { cache = App.IsAdmin() ? Read() : new Dictionary<string, string>(); } catch { cache = new Dictionary<string, string>(); } } return cache; } }
        public static bool AnyOn { get { return State.Any(x => x.Value != "Desligado"); } }

        /// <summary>Frase a juntar às sugestões que mexem na BIOS (XMP, Secure Boot, TPM, pilha).</summary>
        public static string BiosNote()
        {
            if (!AnyOn) return "";
            return " Atenção: BitLocker ativo em " + string.Join(", ", State.Where(x => x.Value != "Desligado").Select(x => x.Key).ToArray()) + ": antes de mexer na BIOS guarde a chave de recuperação (Estado do Windows > Chave do BitLocker) ou o Windows pode pedi-la no arranque.";
        }

        /// <summary>Chaves de recuperação (48 dígitos) por volume: letra, ID do protetor, chave. Só leitura; precisa de administrador.</summary>
        public static List<string[]> Keys()
        {
            var r = new List<string[]>();
            var sc = new System.Management.ManagementScope(@"root\CIMV2\Security\MicrosoftVolumeEncryption");
            using (var s = new System.Management.ManagementObjectSearcher(sc, new System.Management.ObjectQuery("SELECT * FROM Win32_EncryptableVolume")))
                foreach (System.Management.ManagementObject v in s.Get())
                {
                    var l = "" + v["DriveLetter"]; if (l == "") continue;
                    var ip = v.GetMethodParameters("GetKeyProtectors"); ip["KeyProtectorType"] = 3;
                    var op = v.InvokeMethod("GetKeyProtectors", ip, null);
                    var ids = op == null ? null : op["VolumeKeyProtectorID"] as string[];
                    if (ids == null) continue;
                    foreach (var id in ids)
                    {
                        var p2 = v.GetMethodParameters("GetKeyProtectorNumericalPassword"); p2["VolumeKeyProtectorID"] = id;
                        var o2 = v.InvokeMethod("GetKeyProtectorNumericalPassword", p2, null);
                        var pw = o2 == null ? "" : "" + o2["NumericalPassword"];
                        if (pw != "") r.Add(new[] { l, id, pw });
                    }
                }
            return r;
        }

        /// <summary>Texto com as chaves, para copiar ou guardar.</summary>
        public static string KeysText(List<string[]> k)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Chaves de recuperação do BitLocker · " + Environment.MachineName + " · " + DateTime.Now.ToString("dd/MM/yyyy HH:mm"));
            sb.AppendLine();
            foreach (var x in k) { sb.AppendLine("Volume " + x[0]); sb.AppendLine("  ID da chave: " + x[1]); sb.AppendLine("  Chave de recuperação: " + x[2]); sb.AppendLine(); }
            sb.AppendLine("Se o Windows pedir a chave no arranque, confirme que o ID mostrado no ecrã é igual ao ID acima e escreva a chave de recuperação.");
            sb.AppendLine("Guarde este ficheiro em segurança e apague-o depois de entregar o equipamento.");
            return sb.ToString();
        }
    }

    /// <summary>Padrões de memória em C# para o perfil Caça (além dos padrões do motor nativo).</summary>
    public static unsafe class MemExtra
    {
        /// <summary>Movimento de blocos (como o teste 7 do MemTest86): enche, troca as metades em blocos de 64 KB e confirma.</summary>
        public static long BlockMove(IntPtr p, long bytes, ulong seed, Action<long, ulong, ulong> bad)
        {
            ulong* m = (ulong*)p; long n = bytes / 8, half = n / 2, blk = 8192, errs = 0, sw = half / blk * blk;   // só blocos inteiros são trocados
            for (long i = 0; i < n; i++) m[i] = Pat(seed, i);
            for (long b = 0; b < sw; b += blk)
                for (long i = 0; i < blk; i++) { ulong t = m[b + i]; m[b + i] = m[half + b + i]; m[half + b + i] = t; }
            for (long i = 0; i < n; i++)
            {
                long src = i < sw ? half + i : i >= half && i < half + sw ? i - half : i;
                ulong e = Pat(seed, src), v = m[i];
                if (v != e) { errs++; if (errs <= 64) bad(i * 8, e, v); }
            }
            return errs;
        }

        /// <summary>Inversões móveis com um padrão de 32 bits que roda a cada passagem (apanha bits colados e vizinhos que interferem).</summary>
        public static long MovingInv(IntPtr p, long bytes, int shift, Action<long, ulong, ulong> bad)
        {
            ulong* m = (ulong*)p; long n = bytes / 8, errs = 0;
            ulong w = 1ul << (shift & 31), pat = w | (w << 32);   // "um a andar" de 32 bits, repetido nas duas metades
            for (long i = 0; i < n; i++) m[i] = pat;
            for (long i = 0; i < n; i++) { ulong v = m[i]; if (v != pat) { errs++; if (errs <= 64) bad(i * 8, pat, v); } m[i] = ~pat; }
            for (long i = n - 1; i >= 0; i--) { ulong v = m[i]; if (v != ~pat) { errs++; if (errs <= 64) bad(i * 8, ~pat, v); } m[i] = pat; }
            return errs;
        }

        static ulong Pat(ulong s, long i) { ulong x = ((ulong)i + s) * 0x9E3779B97F4A7C15ul; x ^= x >> 31; return x * 0xBF58476D1CE4E5B9ul; }
    }
}
