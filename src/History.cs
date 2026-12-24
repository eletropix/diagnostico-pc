// Histórico por máquina: cada relatório guarda um registo com o número de série, para comparar antes e depois da reparação.
// Os registos ficam em Documentos\Diagnóstico PC\Histórico (no modo pendrive, na pen: assim acompanham a máquina entre visitas).
// Desenvolvido por eletropix.pt
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace HardTest
{
    public static class History
    {
        public class Rec
        {
            public string Session = "", Date = "", Machine = "", Model = "", Serial = "", Result = "", Client = "", Process = "", Report = "";
            public List<string[]> Metrics = new List<string[]>();   // nome, valor, número (ou ""), melhor ("+" maior, "-" menor)
            public List<string[]> Tests = new List<string[]>();     // teste, resultado, detalhe
            public List<string[]> Hw = new List<string[]>();        // componente, descrição (para ver o que foi trocado)
            public string Kind = "";                                 // "" diagnóstico, "entrega"
            [ScriptIgnore] public DateTime When { get { DateTime d; return DateTime.TryParse(Date, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out d) ? d : DateTime.MinValue; } }
            public string M(string k) { var r = Metrics.FirstOrDefault(x => x[0] == k); return r == null ? "" : r[1]; }
        }

        static readonly string Session = DateTime.Now.ToString("yyyyMMddHHmmss") + "-" + Environment.MachineName;
        static readonly JavaScriptSerializer Js = new JavaScriptSerializer { MaxJsonLength = 16 << 20 };
        static string id, serial;

        public static string Dir { get { var d = Path.Combine(App.Docs, "Histórico"); Directory.CreateDirectory(d); return d; } }

        static readonly string[] Junk = { "", "to be filled by o.e.m.", "default string", "system serial number", "0", "none", "not applicable", "not specified", "123456789", "chassis serial number", "o.e.m.", "oem", "invalid", "serial", "0000000000", "na", "n/a" };

        /// <summary>Identificação da máquina: n.º de série da BIOS; se for genérico, o UUID; em último caso, uma impressão do hardware.</summary>
        public static string MachineId
        {
            get
            {
                if (id != null) return id;
                string s = "";
                foreach (var c in Wmi.C("Win32_BIOS", "SerialNumber")) s = c.S("SerialNumber");
                serial = s;
                if (!Junk.Contains(s.Trim().ToLowerInvariant()) && s.Trim('0', ' ').Length > 2) return id = "SN-" + Clean(s);
                foreach (var c in Wmi.C("Win32_ComputerSystemProduct", "UUID")) s = c.S("UUID");
                if (s != "" && s.Trim('0', 'F', 'f', '-') != "") return id = "UUID-" + Clean(s);
                var hw = new StringBuilder();
                foreach (var c in Wmi.C("Win32_BaseBoard", "SerialNumber,Product")) hw.Append(c.S("SerialNumber") + c.S("Product"));
                foreach (var c in Wmi.C("Win32_Processor", "ProcessorId")) hw.Append(c.S("ProcessorId"));
                foreach (var c in Wmi.C("Win32_NetworkAdapter", "MACAddress", "PhysicalAdapter=TRUE AND MACAddress IS NOT NULL")) { hw.Append(c.S("MACAddress")); break; }
                using (var h = SHA1.Create()) return id = "HW-" + BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(hw.ToString()))).Replace("-", "").Substring(0, 16);
            }
        }

        public static string Serial { get { var x = MachineId; return Junk.Contains((serial ?? "").Trim().ToLowerInvariant()) ? "" : serial; } }

        static string Clean(string s) { return Regex.Replace(s.Trim(), "[^A-Za-z0-9_-]", "_"); }
        static string FileOf(string machine) { return Path.Combine(Dir, machine + ".json"); }

        public static List<Rec> Load(string machine = null)
        {
            var f = FileOf(machine ?? MachineId);
            try { if (File.Exists(f)) return Js.Deserialize<List<Rec>>(File.ReadAllText(f, Encoding.UTF8)) ?? new List<Rec>(); }
            catch (Exception e) { Log.Add("AVISO", "Histórico", "Ficheiro ilegível (" + Path.GetFileName(f) + "): " + e.Message); }
            return new List<Rec>();
        }

        public static List<Rec> LoadAll()
        {
            var l = new List<Rec>();
            try { foreach (var f in Directory.GetFiles(Dir, "*.json")) l.AddRange(Load(Path.GetFileNameWithoutExtension(f))); } catch { }
            return l;
        }

        /// <summary>Último registo de uma sessão anterior (outra visita), para comparar.</summary>
        public static Rec Previous() { return Load().Where(r => r.Session != Session).OrderByDescending(r => r.When).FirstOrDefault(); }

        /// <summary>Guarda o registo desta sessão (substitui o anterior da mesma sessão: um registo por visita).</summary>
        public static void Save(Rec r)
        {
            try
            {
                var l = Load();
                l.RemoveAll(x => x.Session == Session);
                l.Add(r);
                File.WriteAllText(FileOf(MachineId), Js.Serialize(l.OrderBy(x => x.When).ToList()), new UTF8Encoding(false));
            }
            catch (Exception e) { Log.Add("AVISO", "Histórico", "Não foi possível guardar: " + e.Message); }
        }

        static string[] Mt(string n, double v, string fmt, string unit, string better) { return new[] { n, Fmt.N(v, fmt, unit), double.IsNaN(v) ? "" : v.ToString(CultureInfo.InvariantCulture), better }; }

        /// <summary>Registo com o estado atual dos testes.</summary>
        public static Rec Make(IEnumerable<HwTest> tests, string result)
        {
            var ts = tests.Where(t => t.State != St.Parado && t.State != St.Corre && !(t is FakeTest)).ToList();
            var r = new Rec { Session = Session, Date = DateTime.Now.ToString("o"), Machine = MachineId, Model = SysInfo.Get("Equipamento"), Serial = Serial, Result = result, Client = Settings.Get("cliente"), Process = Settings.Get("processo") };
            r.Metrics.Add(new[] { "Resultado", result, "", "" });
            double mc = ts.Select(t => t.MaxCpuT).Where(v => !double.IsNaN(v)).DefaultIfEmpty(double.NaN).Max(), mg = ts.Select(t => t.MaxGpuT).Where(v => !double.IsNaN(v)).DefaultIfEmpty(double.NaN).Max();
            if (!double.IsNaN(mc)) r.Metrics.Add(Mt("CPU temp. máx.", mc, "0", " °C", "-"));
            if (!double.IsNaN(mg)) r.Metrics.Add(Mt("GPU temp. máx.", mg, "0", " °C", "-"));
            var cpu = tests.OfType<CpuTest>().First();
            if (cpu.Cool.Done) { r.Metrics.Add(new[] { "Arrefecimento do CPU", cpu.Cool.Score + "/100 (" + cpu.Cool.Grade + ")", cpu.Cool.Score.ToString(), "+" }); r.Metrics.Add(Mt("CPU temp. estável", cpu.Cool.Steady, "0", " °C", "-")); }
            if (!double.IsNaN(cpu.GflopsMax)) r.Metrics.Add(Mt("Linpack (GFLOPS)", cpu.GflopsMax, "0.0", "", "+"));
            var ram = tests.OfType<RamTest>().First();
            if (ram.State != St.Parado) r.Metrics.Add(new[] { "Erros de memória", ram.Errors.ToString(), ram.Errors.ToString(), "-" });
            var bt = tests.OfType<BatTest>().First();
            if (bt.Has && !double.IsNaN(bt.Health)) { r.Metrics.Add(Mt("Saúde da bateria", bt.Health, "0", "%", "+")); if (bt.Cycles > 0) r.Metrics.Add(Mt("Ciclos da bateria", bt.Cycles, "0", "", "")); }
            var dk = tests.OfType<DiskTest>().First().Health();
            var hs = dk.FirstOrDefault(x => x[1] == "Estado de saúde");
            if (hs != null) r.Metrics.Add(new[] { "Saúde do disco", hs[2], "", "" });
            var we = dk.FirstOrDefault(x => x[1] == "Desgaste" || x[1] == "Vida usada");
            if (we != null) r.Metrics.Add(new[] { "Desgaste do disco", we[2], Num(we[2]), "-" });
            var bad = Perif.Items.Where(x => x.State == 2).Select(x => x.Name).ToList();
            if (Perif.Items.Any(x => x.State != 0)) r.Metrics.Add(new[] { "Periféricos com defeito", bad.Count == 0 ? "nenhum" : string.Join(", ", bad.ToArray()), bad.Count.ToString(), "-" });
            if (WinState.Done) foreach (var w in WinState.Summary()) r.Metrics.Add(w);
            var dt = tests.OfType<DiskTest>().First();
            if (dt.State != St.Parado && dt.RunMode == 0 && !double.IsNaN(dt.Seq)) { r.Metrics.Add(Mt("Disco: leitura sequencial", dt.Seq, "0", " MB/s", "+")); if (!double.IsNaN(dt.Rnd)) r.Metrics.Add(Mt("Disco: leitura aleatória 4K", dt.Rnd, "0.0", " MB/s", "+")); }
            try { var sd = new DriveInfo(Environment.GetEnvironmentVariable("SystemDrive") ?? "C:"); if (sd.IsReady) r.Metrics.Add(Mt("Espaço livre no disco do sistema", sd.AvailableFreeSpace / 1e9, "0", " GB", "+")); } catch { }
            try { var su = Startup.List(); r.Metrics.Add(new[] { "Programas no arranque (ativos)", su.Count(x => x.On).ToString(), su.Count(x => x.On).ToString(), "-" }); } catch { }
            try { var pl = Programs.List(); int pn = pl.Count(x => x.Flag != ""); r.Metrics.Add(new[] { "Programas indesejados ou a rever", pn.ToString(), pn.ToString(), "-" }); } catch { }
            try { var bo = Startup.LastBoot(); if (bo != null) r.Metrics.Add(Mt("Tempo do último arranque", bo.Item2 / 1000.0, "0", " s", "-")); } catch { }
            if (Maint.Done) foreach (var j in Maint.Jobs.Where(j => (j.Key == "sfc" || j.Key == "dism" || j.Key == "chk") && j.S != St.Parado && j.S != St.Omitido)) r.Metrics.Add(new[] { j.Name, HwTest.StN(j.S), "", "" });
            r.Hw = Hardware();
            foreach (var t in ts.Where(t => !t.ByFull)) r.Tests.Add(new[] { t.Name + " (" + t.Modes[t.RunMode] + ")", HwTest.StN(t.State), t.Verdict });
            return r;
        }

        /// <summary>Componentes principais (sem versões de driver, que mudam sem troca de peça).</summary>
        public static List<string[]> Hardware()
        {
            var l = new List<string[]>();
            List<string[]> si; lock (SysInfo.Rows) si = SysInfo.Rows.ToList();
            Func<string, string> J = k => string.Join(" + ", si.Where(x => x[0] == k && !(k == "Disco" && x[1].TrimEnd().EndsWith("USB"))).Select(x => { var v = x[1]; int i = v.IndexOf("  (driver", StringComparison.Ordinal); return (i > 0 ? v.Substring(0, i) : v).Trim(); }).ToArray());
            foreach (var k in new[] { new[] { "Processador", "Processador" }, new[] { "Memória", "Memória" }, new[] { "Módulo RAM", "Módulos de memória" }, new[] { "Disco", "Discos" }, new[] { "Placa gráfica", "Placa gráfica" }, new[] { "Motherboard", "Motherboard" } })
            { var v = J(k[0]); if (v != "") l.Add(new[] { k[1], v }); }
            if (BatReport.Has && (BatReport.Serial != "" || !double.IsNaN(BatReport.Design))) l.Add(new[] { "Bateria", ((BatReport.Maker + " " + BatReport.Name).Trim() + (double.IsNaN(BatReport.Design) ? "" : " " + Fmt.N(BatReport.Design / 1000, "0.0", " Wh")) + (BatReport.Serial == "" ? "" : " · n.º " + BatReport.Serial)).Trim() });
            return l;
        }

        /// <summary>Registo da receção para a entrega: o primeiro desta máquina com o mesmo n.º de processo; sem processo, a visita anterior.</summary>
        public static Rec Reception(string process)
        {
            var l = Load().Where(r => r.Session != Session).OrderBy(r => r.When).ToList();
            if (!string.IsNullOrWhiteSpace(process)) { var p = l.FirstOrDefault(r => r.Process.Trim() == process.Trim()); if (p != null) return p; }
            return l.LastOrDefault(r => r.Kind != "entrega") ?? l.LastOrDefault();
        }

        static string Num(string s) { var m = Regex.Match(s ?? "", @"-?\d+([.,]\d+)?"); return m.Success ? m.Value.Replace(',', '.') : ""; }

        /// <summary>Linhas "antes / agora / evolução" para o relatório.</summary>
        public static List<string[]> Compare(Rec before, Rec now)
        {
            var l = new List<string[]>();
            var names = now.Metrics.Select(x => x[0]).Concat(before.Metrics.Select(x => x[0])).Distinct();
            foreach (var n in names)
            {
                var a = before.Metrics.FirstOrDefault(x => x[0] == n); var b = now.Metrics.FirstOrDefault(x => x[0] == n);
                string ev = "";
                double x1, x2;
                if (a != null && b != null && a.Length > 3 && b[3] != "" && double.TryParse(a[2], NumberStyles.Float, CultureInfo.InvariantCulture, out x1) && double.TryParse(b[2], NumberStyles.Float, CultureInfo.InvariantCulture, out x2))
                    ev = Math.Abs(x2 - x1) < 1e-9 || a[1] == b[1] ? "Igual" : (x2 > x1) == (b[3] == "+") ? "Melhor" : "Pior";
                else if (n == "Resultado" && a != null && b != null) ev = a[1] == b[1] ? "Igual" : b[1].StartsWith("Todos") ? "Melhor" : a[1].StartsWith("Todos") ? "Pior" : "";
                l.Add(new[] { n, a == null ? "—" : a[1], b == null ? "—" : b[1], ev });
            }
            return l;
        }
    }
}
