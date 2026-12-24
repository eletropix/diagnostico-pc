// Burn-in de várias horas (CPU+GPU, memória e VRAM em ciclo, com e-mail de hora a hora)
// e teste de pens e cartões falsificados (escreve todo o espaço livre e confirma, como o H2testw).
// Desenvolvido por eletropix.pt
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace HardTest
{
    public class BurnTest : HwTest
    {
        public Func<string, HwTest> Get;
        class Part { public string K; public int M; public Action<HwTest> Cfg; }
        class Ph { public string N; public int Min; public Part[] Parts; }
        readonly List<string[]> rows = new List<string[]>();
        int cycles, fails; DateTime lastMail; string now = "";
        static readonly int[] Hours = { 1, 2, 4, 8, 0 };

        public BurnTest()
        {
            Key = "burn"; Name = "Burn-in"; Icon = "burn";
            Modes = new[] { "1 hora", "2 horas", "4 horas", "8 horas", "Sem limite" }; Mode = 3;
            Opts.Add(new Opt("comp", "Componentes", 190).Add("CPU, memória e GPU", 0, true).Add("CPU e memória", 1).Add("Só CPU", 2).Add("Só GPU", 3).Add("Só memória", 4));
            Opts.Add(new Opt("fail", "Se houver falha", 165).Add("Continuar", 0, true).Add("Parar", 1));
            Opts.Add(new Opt("end", "No fim", 150).Add("Não fazer nada", 0, true).Add("Desligar o PC", 1).Add("Hibernar", 2));
            Opts.Add(new Opt("mail", "E-mail", 150).Add("De hora a hora", 1, true).Add("Só no fim", 0));
            Tables.Add(new Tbl("Ciclos", "Ciclo#50", "Hora#50", "Etapa#140", "Estado#60", "Erros#50", "CPU máx#65", "GPU máx#65", "Resultado#200"));
            Help = "Para deixar a correr de noite. Repete em ciclo: CPU e GPU ao mesmo tempo (calor e fonte no máximo, 15 min), memória (15 min) e VRAM (10 min), até acabar o tempo. «Só GPU» alterna GPU (15 min) e VRAM (10 min); «Só memória» testa a RAM sem parar. Apanha as falhas que só aparecem com horas de carga. A paragem por temperatura e a caixa-preta continuam ativas. Com o aviso por e-mail ligado (Definições), envia o estado de hora a hora e o relatório no fim.";
        }

        static void SetO(HwTest t, string k, Func<object, bool> f) { var o = t.Opts.FirstOrDefault(x => x.Key == k); if (o == null) return; int i = o.Vals.FindIndex(x => f(x)); if (i >= 0) o.Idx = i; }
        static void SetD(HwTest t, int m) { var o = t.Opts.FirstOrDefault(x => x.Key == "dur"); if (o == null) return; int i = o.Vals.IndexOf(m); if (i < 0) { o.Add(m + " min", m); i = o.Vals.Count - 1; } o.Idx = i; }

        protected override void Run()
        {
            rows.Clear(); cycles = 0; fails = 0; lastMail = DateTime.Now; now = "";
            bool dev = App.Dev != "";
            int hours = Hours[Mode]; double totalMin = hours * (dev ? 1 : 60);
            int comp = I("comp");
            bool gpuOk = comp == 0 || comp == 3;
            var cpu = new Part { K = "cpu", M = 0, Cfg = t => SetO(t, "calc", v => (int)v == -1) };
            var gpu = new Part { K = "gpu", M = 2 };
            var ram = new Part { K = "ram", M = 1, Cfg = t => SetO(t, "pass", v => (int)v == 0) };
            var vram = new Part { K = "gpu", M = 1, Cfg = t => SetO(t, "prof", v => (int)v == 1) };
            while (!cancel)
            {
                cycles++;
                var ph = new List<Ph>();
                if (comp == 3)
                {
                    if (!gpuOk) { Stop("A GPU não pode ser testada neste PC"); break; }
                    ph.Add(new Ph { N = "GPU", Min = 15, Parts = new[] { gpu } });
                    ph.Add(new Ph { N = "VRAM", Min = 10, Parts = new[] { vram } });
                }
                else if (comp == 4) ph.Add(new Ph { N = "Memória", Min = 30, Parts = new[] { ram } });
                else
                {
                    if (comp == 0 && gpuOk) ph.Add(new Ph { N = "CPU e GPU ao mesmo tempo", Min = 15, Parts = new[] { cpu, gpu } });
                    else ph.Add(new Ph { N = "CPU", Min = comp == 2 ? 30 : 15, Parts = new[] { cpu } });
                    if (comp <= 1) ph.Add(new Ph { N = "Memória", Min = 15, Parts = new[] { ram } });
                    if (comp == 0 && gpuOk) ph.Add(new Ph { N = "VRAM", Min = 10, Parts = new[] { vram } });
                }
                foreach (var p in ph)
                {
                    if (cancel) break;
                    double left = totalMin > 0 ? totalMin - Elapsed.TotalMinutes : double.MaxValue;
                    if (left < (dev ? .3 : 3)) break;
                    int min = dev ? 1 : (int)Math.Max(1, Math.Min(p.Min, Math.Floor(left)));
                    St st; string v; long e; double tc, tg;
                    RunPhase(p, min, totalMin, out st, out v, out e, out tc, out tg);
                    if (p.Parts.Any(x => x == gpu || x == vram) && st == St.Omitido) { gpuOk = false; Warn("GPU não testada no burn-in: " + v); }
                    lock (rows) { rows.Add(new[] { cycles.ToString(), DateTime.Now.ToString("HH:mm"), p.N, StN(st), e.ToString(), Fmt.N(tc, "0", " °C"), Fmt.N(tg, "0", " °C"), v }); if (rows.Count > 300) rows.RemoveAt(0); }
                    SetRows(0, rows.AsEnumerable().Reverse().ToList());
                    if (st == St.Falhou) { fails++; AddErr(Math.Max(1, e)); Log.Add("ERRO", Name, "Ciclo " + cycles + ", " + p.N + ": " + v); if (I("fail") == 1) { Stop("Parado na primeira falha (" + p.N + ")"); break; } }
                    else if (st == St.Aviso) Warn("Ciclo " + cycles + ", " + p.N + ": " + v);
                    Mail(totalMin, false);
                    if (!cancel) Sleep(2000);
                }
                if (totalMin > 0 && totalMin - Elapsed.TotalMinutes < (dev ? .3 : 3)) break;
            }
            Verdict = fails > 0 ? fails + " falha(s) em " + cycles + " ciclo(s) de " + Fmt.Time(Elapsed) : cycles + " ciclo(s) em " + Fmt.Time(Elapsed) + " sem erros";
        }

        void RunPhase(Ph p, int min, double totalMin, out St st, out string verdict, out long errors, out double tc, out double tg)
        {
            var ts = p.Parts.Select(x => Get(x.K)).ToList();
            var saved = ts.Select(t => new { t, m = t.Mode, o = t.Opts.Select(o => o.Idx).ToArray() }).ToList();
            var th = new List<Thread>();
            for (int i = 0; i < ts.Count; i++)
            {
                var t = ts[i]; var part = p.Parts[i];
                t.Mode = part.M; SetD(t, min); if (part.Cfg != null) part.Cfg(t); t.Parent = this;
                var x = new Thread(() => t.Execute()) { IsBackground = true, Name = "burn " + t.Key }; th.Add(x);
            }
            Child = ts[0];
            foreach (var x in th) x.Start();
            while (th.Any(x => x.IsAlive))
            {
                th.First(x => x.IsAlive).Join(300);
                if (cancel) foreach (var t in ts) t.Stop("Burn-in parado");
                Phase = "Ciclo " + cycles + " · " + p.N; now = string.Join(" · ", ts.Select(t => t.Phase).ToArray());
                PhaseInfo = now + (totalMin > 0 ? " · faltam " + Fmt.Time(TimeSpan.FromMinutes(Math.Max(0, totalMin - Elapsed.TotalMinutes))) : "");
                Progress = totalMin > 0 ? Math.Min(.99, Elapsed.TotalMinutes / totalMin) : (Elapsed.TotalMinutes % 60) / 60;
                Mail(totalMin, false);
            }
            Child = null;
            foreach (var s in saved) { s.t.Parent = null; s.t.Mode = s.m; for (int i = 0; i < s.o.Length; i++) s.t.Opts[i].Idx = s.o[i]; }
            St worst = St.Passou;
            foreach (var t in ts) if (Rank(t.State) > Rank(worst)) worst = t.State;
            st = worst; errors = ts.Sum(t => t.Errors);
            verdict = string.Join(" · ", ts.Select(t => t.Verdict).Where(v => v != "").Distinct().ToArray());
            tc = ts.Select(t => t.MaxCpuT).Where(v => !double.IsNaN(v)).DefaultIfEmpty(double.NaN).Max();
            tg = ts.Select(t => t.MaxGpuT).Where(v => !double.IsNaN(v)).DefaultIfEmpty(double.NaN).Max();
            if (ts.Any(t => t.Thermal)) { st = St.Falhou; errors = Math.Max(1, errors); }
        }

        static int Rank(St s) { return s == St.Falhou ? 4 : s == St.Interrompido ? 3 : s == St.Aviso ? 2 : s == St.Omitido ? 1 : 0; }

        void Mail(double totalMin, bool force)
        {
            if (!Mailer.Enabled || I("mail") != 1) return;
            if (!force && (DateTime.Now - lastMail).TotalMinutes < (App.Dev != "" ? 2 : 60)) return;
            lastMail = DateTime.Now;
            var s = Sensors.Now; var b = new StringBuilder();
            b.AppendLine(App.Name + " · Burn-in em curso");
            b.AppendLine("Computador: " + Environment.MachineName + (SysInfo.Get("Equipamento") == "" ? "" : " · " + SysInfo.Get("Equipamento")));
            if (Settings.Get("cliente") != "") b.AppendLine("Cliente: " + Settings.Get("cliente") + (Settings.Get("processo") == "" ? "" : " · processo " + Settings.Get("processo")));
            b.AppendLine();
            b.AppendLine("Tempo: " + Fmt.Time(Elapsed) + (totalMin > 0 ? " de " + Fmt.Time(TimeSpan.FromMinutes(totalMin)) : " (sem limite)"));
            b.AppendLine("Ciclo: " + cycles + " · falhas: " + fails + " · " + Phase);
            b.AppendLine("Agora: CPU " + Fmt.N(s.CpuT, "0", " °C") + ", GPU " + Fmt.N(s.GpuT, "0", " °C") + " · máximos CPU " + Fmt.N(MaxOf(t => t.MaxCpuT), "0", " °C") + ", GPU " + Fmt.N(MaxOf(t => t.MaxGpuT), "0", " °C"));
            List<string[]> r; lock (rows) r = rows.Where(x => x[3] != "Passou").ToList();
            if (r.Count > 0) { b.AppendLine(); b.AppendLine("Falhas e avisos:"); foreach (var x in r.Take(15)) b.AppendLine("• ciclo " + x[0] + ", " + x[1] + ", " + x[2] + ": " + x[3] + " · " + x[7]); }
            b.AppendLine(); b.AppendLine(DateTime.Now.ToString("dd/MM/yyyy HH:mm") + " · Desenvolvido por eletropix.pt");
            Mailer.Send("[" + App.Name + "] Burn-in: " + Fmt.Time(Elapsed) + (totalMin > 0 ? " de " + Fmt.Time(TimeSpan.FromMinutes(totalMin)) : "") + " · " + (fails == 0 ? "sem falhas" : fails + " falha(s)") + (Settings.Get("cliente") == "" ? "" : " · " + Settings.Get("cliente")), b.ToString(), null, null);
        }

        double MaxOf(Func<HwTest, double> f)
        {
            var l = new List<double>();
            foreach (var k in new[] { "cpu", "ram", "gpu" }) { var t = Get(k); if (t != null) l.Add(f(t)); }
            l.Add(f(this));
            return l.Where(v => !double.IsNaN(v)).DefaultIfEmpty(double.NaN).Max();
        }

        public override List<CardV> Cards()
        {
            var s = Sensors.Now;
            return new List<CardV> { new CardV("CICLOS", cycles.ToString()), new CardV("FALHAS", fails.ToString(), fails > 0 ? 2 : 0), new CardV("TEMPO", Fmt.Time(Elapsed)),
                new CardV("TEMP. CPU", Fmt.N(s.CpuT, "0", " °C")), new CardV("TEMP. GPU", Fmt.N(s.GpuT, "0", " °C")), new CardV("POTÊNCIA CPU", Fmt.N(s.CpuP, "0", " W")), new CardV("POTÊNCIA GPU", Fmt.N(s.GpuP, "0", " W")) };
        }

        public override List<string[]> Details()
        {
            return new List<string[]> { new[] { "Duração", Modes[Mode] }, new[] { "Componentes", O("comp").Items[O("comp").Idx] }, new[] { "E-mail", Mailer.Enabled ? O("mail").Items[O("mail").Idx] : "desligado (Definições)" },
                new[] { "CPU máx.", Fmt.N(MaxOf(t => t.MaxCpuT), "0", " °C") }, new[] { "GPU máx.", Fmt.N(MaxOf(t => t.MaxGpuT), "0", " °C") } };
        }

        public List<string[]> ReportRows() { lock (rows) return rows.ToList(); }
    }

    /// <summary>Pens, cartões e discos USB: confirma a capacidade real (deteta os falsificados) e mede a velocidade.</summary>
    public unsafe class FakeTest : HwTest
    {
        const long FileSz = 1L << 30, Ch = 4L << 20;
        public double Speed = double.NaN;
        double wSpeed = double.NaN, rSpeed = double.NaN;
        long target, written, verified, bad, firstBad = -1, over, total, used;
        string drv = "", model = "", fs = "";
        readonly List<string[]> blocks = new List<string[]>();

        public FakeTest()
        {
            Key = "fake"; Name = "Pens e cartões"; Icon = "pen";
            Modes = new[] { "Capacidade total", "Rápido (1 GB)" };
            Opts.Add(new Opt("drv", "Unidade", 470));
            Acts.Add(new KeyValuePair<string, Action>("Atualizar unidades", () => Fill()));
            Tables.Add(new Tbl("Blocos de 1 GB", "Bloco#90", "Escrita#70", "Verificação#70", "Detalhe#260"));
            Help = "Escreve o espaço livre da pen, cartão ou disco USB com dados de controlo e lê-os de volta, como o H2testw. Uma pen falsificada (\"1 TB\" que só tem 32 GB) devolve dados errados a partir da capacidade real. Os ficheiros que já lá estão não são tocados e os ficheiros do teste são apagados no fim. Capacidade total: o único modo que apanha as falsificadas. Rápido: só 1 GB, para ver a velocidade.";
            Fill();
        }

        public override void Init() { Fill(); }

        static string AppDrive { get { try { return Path.GetPathRoot(System.Windows.Forms.Application.ExecutablePath).Substring(0, 2).ToUpperInvariant(); } catch { return ""; } } }

        public void Fill()
        {
            if (State == St.Corre) return;
            var o = O("drv"); var prev = o.Val as string;
            var items = new List<KeyValuePair<string, string>>();
            var bus = new Dictionary<string, string[]>();
            try
            {
                var disks = Wmi.Q(@"root\Microsoft\Windows\Storage", "SELECT Number,BusType,FriendlyName FROM MSFT_Disk").ToDictionary(d => d.S("Number"), d => d);
                foreach (var p in Wmi.Q(@"root\Microsoft\Windows\Storage", "SELECT DriveLetter,DiskNumber FROM MSFT_Partition"))
                {
                    var l = p.S("DriveLetter"); Dictionary<string, object> d;
                    if (l != "" && l != "\0" && disks.TryGetValue(p.S("DiskNumber"), out d)) bus[l.ToUpperInvariant() + ":"] = new[] { d.S("BusType"), d.S("FriendlyName") };
                }
            }
            catch { }
            string sys = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").ToUpperInvariant(), app = AppDrive;
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    var l = d.Name.Substring(0, 2).ToUpperInvariant();
                    if (l == sys || l == app || !d.IsReady) continue;
                    string[] b; bus.TryGetValue(l, out b);
                    bool usb = d.DriveType == DriveType.Removable || b != null && (b[0] == "7" || b[0] == "12" || b[0] == "13");
                    if (!usb && !(App.Dev != "" && d.DriveType == DriveType.Fixed)) continue;
                    string nm = b != null && b[1] != "" ? b[1] : d.VolumeLabel;
                    items.Add(new KeyValuePair<string, string>(l + "  " + (nm == "" ? "" : nm + " · ") + Fmt.DiskBytes(d.TotalSize) + " · " + Fmt.DiskBytes(d.AvailableFreeSpace) + " livres", l));
                }
                catch { }
            }
            o.Items.Clear(); o.Vals.Clear(); o.Idx = 0;
            if (items.Count == 0) o.Add("Nenhuma pen ou cartão: ligue e carregue em Atualizar unidades", "");
            foreach (var x in items) o.Add(x.Key, x.Value, x.Value == prev);
        }

        static ulong Mix(ulong z) { z += 0x9E3779B97F4A7C15UL; z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL; z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL; return z ^ (z >> 31); }

        /// <summary>Cada setor de 512 bytes leva o seu número (para reconhecer dados de outra posição) e 504 bytes pseudoaleatórios.</summary>
        static void FillBuf(IntPtr p, long off, long n, ulong seed)
        {
            var w = (ulong*)p;
            for (long s = 0; s < n / 512; s++)
            {
                ulong sec = (ulong)(off / 512 + s); ulong* q = w + s * 64;
                q[0] = sec ^ seed; ulong b = seed + sec * 64;
                for (int k = 1; k < 64; k++) q[k] = Mix(b + (ulong)k);
            }
        }

        /// <summary>Setores errados no bloco; "moved" conta os que têm dados de outra posição (sinal de pen falsificada).</summary>
        static long Check(IntPtr p, long off, long n, ulong seed, long totalSec, out long firstBadSec, out long moved)
        {
            var w = (ulong*)p; long badS = 0; firstBadSec = -1; moved = 0;
            for (long s = 0; s < n / 512; s++)
            {
                ulong sec = (ulong)(off / 512 + s); ulong* q = w + s * 64; ulong b = seed + sec * 64;
                bool ok = q[0] == (sec ^ seed);
                for (int k = 1; ok && k < 64; k++) if (q[k] != Mix(b + (ulong)k)) ok = false;
                if (ok) continue;
                badS++; if (firstBadSec < 0) firstBadSec = (long)sec;
                ulong other = q[0] ^ seed;
                if (other != sec && other < (ulong)totalSec && q[1] == Mix(seed + other * 64 + 1)) moved++;
            }
            return badS;
        }

        protected override void Run()
        {
            blocks.Clear(); written = verified = bad = over = 0; firstBad = -1; wSpeed = rSpeed = Speed = double.NaN;
            drv = O("drv").Val as string ?? "";
            if (drv == "") throw new Skip("Não há pen nem cartão escolhido: ligue um e carregue em Atualizar unidades.");
            var di = new DriveInfo(drv);
            if (!di.IsReady) throw new Skip("A unidade " + drv + " não está pronta.");
            total = di.TotalSize; long free = di.AvailableFreeSpace; used = total - free; fs = di.DriveFormat; model = O("drv").Items[O("drv").Idx];
            target = Mode == 1 ? Math.Min(1L << 30, free - (32L << 20)) : free - (16L << 20);
            target = target / (1L << 20) * (1L << 20);
            if (target < (64L << 20)) throw new Skip("Pouco espaço livre em " + drv + " (" + Fmt.Bytes(free) + "): apague ficheiros ou formate a pen e repita.");
            var dir = Path.Combine(drv + "\\", ".EletroPixHWTest_cap");
            IntPtr wb = W32.Alloc(Ch), rb = W32.Alloc(Ch);
            if (wb == IntPtr.Zero || rb == IntPtr.Zero) throw new Exception("sem memória para os blocos de teste");
            ulong seed = (ulong)DateTime.Now.Ticks * 0x9E3779B97F4A7C15UL;
            long totalSec = total / 512;
            int nf = (int)((target + FileSz - 1) / FileSz);
            var fState = new string[nf, 3];
            Action rowsUp = () => SetRows(0, Enumerable.Range(0, nf).Select(i => new[] { Fmt.DiskBytes(i * (double)FileSz) + " – " + Fmt.DiskBytes(Math.Min(target, (i + 1) * FileSz)), fState[i, 0] ?? "", fState[i, 1] ?? "", fState[i, 2] ?? "" }).ToList());
            try
            {
                Directory.CreateDirectory(dir);
                try { File.SetAttributes(dir, FileAttributes.Hidden); } catch { }
                Log.Add("INFO", Name, drv + " (" + fs + ", " + Fmt.DiskBytes(total) + "): a testar " + Fmt.Bytes(target));
                // ---------------- escrita
                Phase = "A escrever"; var sw = Stopwatch.StartNew(); bool full = false, wfail = false;
                for (int f = 0; f < nf && !cancel && !full && !wfail; f++)
                {
                    long fsz = Math.Min(FileSz, target - f * FileSz);
                    using (var h = W32.CreateFile(Path.Combine(dir, "bloco" + (f + 1).ToString("0000") + ".dat"), 0x40000000, 0, IntPtr.Zero, 2, 0x20000000 | 0x80000000, IntPtr.Zero))
                    {
                        if (h.IsInvalid) { Err("Não foi possível criar o ficheiro de teste " + (f + 1) + " (erro " + Marshal.GetLastWin32Error() + ")"); wfail = true; fState[f, 0] = "Erro"; break; }
                        for (long o = 0; o < fsz && !cancel; o += Ch)
                        {
                            long n = Math.Min(Ch, fsz - o), g = f * FileSz + o;
                            FillBuf(wb, g, n, seed);
                            var t0 = sw.Elapsed.TotalSeconds; int w;
                            if (!W32.WriteFile(h, wb, (int)n, out w, IntPtr.Zero) || w != n)
                            {
                                int e = Marshal.GetLastWin32Error();
                                if (e == 112) { full = true; target = written; fState[f, 0] = "Cheio"; fState[f, 2] = "o disco ficou cheio antes do esperado"; break; }
                                Err("Erro de escrita aos " + Fmt.Bytes(g) + " (erro " + e + "): a pen deixou de aceitar dados"); fState[f, 0] = "Erro"; fState[f, 2] = "erro de escrita " + e; wfail = true; if (firstBad < 0) firstBad = g; break;
                            }
                            written += n; double dt = sw.Elapsed.TotalSeconds - t0;
                            if (dt > 0) Speed = double.IsNaN(Speed) ? n / dt / 1e6 : Speed * .8 + n / dt / 1e6 * .2;
                            Progress = .5 * written / target; PhaseInfo = Fmt.Bytes(written) + " de " + Fmt.Bytes(target) + " · " + Fmt.N(Speed, "0.0", " MB/s");
                        }
                        if (fState[f, 0] == null) fState[f, 0] = cancel ? "Parado" : "OK";
                    }
                    rowsUp();
                }
                wSpeed = sw.Elapsed.TotalSeconds > 0 ? written / sw.Elapsed.TotalSeconds / 1e6 : double.NaN;
                // ---------------- verificação
                Phase = "A verificar"; sw.Restart(); Speed = double.NaN;
                for (int f = 0; f < nf && !cancel; f++)
                {
                    long fsz = Math.Min(FileSz, written - f * FileSz); if (fsz <= 0) break;
                    long fb = 0, fm = 0; string why = "";
                    using (var h = W32.CreateFile(Path.Combine(dir, "bloco" + (f + 1).ToString("0000") + ".dat"), 0x80000000, 1, IntPtr.Zero, 3, 0x20000000, IntPtr.Zero))
                    {
                        if (h.IsInvalid) { fb = fsz / 512; why = "não abre (erro " + Marshal.GetLastWin32Error() + ")"; if (firstBad < 0) firstBad = f * FileSz; }
                        else for (long o = 0; o < fsz && !cancel; o += Ch)
                            {
                                long n = Math.Min(Ch, fsz - o), g = f * FileSz + o; int r;
                                var t0 = sw.Elapsed.TotalSeconds;
                                if (!W32.ReadFile(h, rb, (int)n, out r, IntPtr.Zero) || r != n) { fb += (fsz - o) / 512; why = "erro de leitura " + Marshal.GetLastWin32Error(); if (firstBad < 0) firstBad = g; break; }
                                if (App.Inject && f == 0 && o == 2 * Ch) ((ulong*)rb)[100] ^= 0xFF;
                                long fbs, mv; long b = Check(rb, g, n, seed, totalSec, out fbs, out mv);
                                if (b > 0) { fb += b; fm += mv; if (firstBad < 0) firstBad = fbs * 512; }
                                verified += n; double dt = sw.Elapsed.TotalSeconds - t0;
                                if (dt > 0) Speed = double.IsNaN(Speed) ? n / dt / 1e6 : Speed * .8 + n / dt / 1e6 * .2;
                                Progress = .5 + .5 * verified / Math.Max(1, written); PhaseInfo = Fmt.Bytes(verified) + " de " + Fmt.Bytes(written) + " · " + Fmt.N(Speed, "0.0", " MB/s");
                            }
                    }
                    bad += fb * 512; over += fm;
                    fState[f, 1] = fb == 0 ? (cancel ? "Parado" : "OK") : "Erro";
                    if (fb > 0) { fState[f, 2] = why != "" ? why : Fmt.Bytes(fb * 512) + " com dados errados" + (fm > 0 ? ", " + fm + " setores com dados de outra posição" : ""); Err("Bloco " + (f + 1) + ": " + fState[f, 2]); }
                    rowsUp();
                }
                rSpeed = sw.Elapsed.TotalSeconds > 0 ? verified / sw.Elapsed.TotalSeconds / 1e6 : double.NaN;
                Speed = double.NaN;
                if (bad > 0 || wfail)
                {
                    long real = used + Math.Max(0, firstBad);
                    Verdict = "Capacidade real ≈ " + Fmt.DiskBytes(real) + " de " + Fmt.DiskBytes(total) + " anunciados" + (over > 0 ? ": pen falsificada (dados sobrepostos)" : ": falsificada ou com defeito") + " · " + Fmt.Bytes(bad) + " errados";
                }
                else if (!cancel)
                {
                    if (!double.IsNaN(wSpeed) && wSpeed < 3) Warn("Escrita muito lenta (" + wSpeed.ToString("0.0", App.Pt) + " MB/s): pen ou cartão de má qualidade ou a falhar");
                    Verdict = "Sem erros · " + Fmt.Bytes(verified) + " verificados · escrita " + Fmt.N(wSpeed, "0.0", " MB/s") + " · leitura " + Fmt.N(rSpeed, "0.0", " MB/s") + (Mode == 1 ? " · teste rápido: só a capacidade total apanha pens falsificadas" : "");
                }
            }
            finally
            {
                W32.Free(wb); W32.Free(rb);
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (Exception e) { Log.Add("AVISO", Name, "Não foi possível apagar " + dir + ": " + e.Message); }
            }
        }

        public override List<CardV> Cards()
        {
            return new List<CardV> { new CardV("ESCRITO", written == 0 ? "—" : Fmt.Bytes(written)), new CardV("VERIFICADO", verified == 0 ? "—" : Fmt.Bytes(verified)), new CardV("COM ERRO", bad == 0 ? (verified > 0 ? "0" : "—") : Fmt.Bytes(bad), bad > 0 ? 2 : verified > 0 ? 1 : 0),
                new CardV("ESCRITA", Fmt.N(wSpeed, "0.0", " MB/s")), new CardV("LEITURA", Fmt.N(rSpeed, "0.0", " MB/s")), new CardV("CAPACIDADE REAL", firstBad >= 0 ? "≈ " + Fmt.DiskBytes(used + firstBad) : verified > 0 && State != St.Corre ? "OK" : "—", firstBad >= 0 ? 2 : 0) };
        }

        public override List<string[]> Details()
        {
            return new List<string[]> { new[] { "Unidade", drv == "" ? "—" : model }, new[] { "Sistema", fs == "" ? "—" : fs }, new[] { "Anunciado", total == 0 ? "—" : Fmt.DiskBytes(total) }, new[] { "Já ocupado", total == 0 ? "—" : Fmt.DiskBytes(used) }, new[] { "A testar", target == 0 ? "—" : Fmt.Bytes(target) } };
        }
    }
}
