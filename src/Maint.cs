// Manutenção do Windows: os passos do manutencao_windows.bat da loja (SMART, reinício pendente, ponto de restauro,
// DISM, SFC, limpeza de componentes, chkdsk online, TRIM/desfragmentação, temporários) e mais alguns
// (cache do Windows Update, DNS, Microsoft Defender), com modo "só verificar" que não altera nada.
// Também o teste de memória do Windows ao arranque (mdsched) e a leitura do resultado.
// Desenvolvido por eletropix.pt
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace HardTest
{
    public static class Maint
    {
        public class Job
        {
            public string Key, Name, Desc; public bool RepairOnly, Fixed, DefOff;
            public St S = St.Parado; public string Res = "", Time = "";
            public bool On { get { return Fixed || Settings.Get("maint." + Key, DefOff ? "0" : "1") == "1"; } set { Settings.Set("maint." + Key, value ? "1" : "0"); } }
        }

        public static readonly List<Job> Jobs = new List<Job>
        {
            new Job { Key = "pre", Name = "Verificação prévia", Desc = "Saúde dos discos (SMART) e reinício pendente: o DISM e o SFC podem falhar se houver um.", Fixed = true },
            new Job { Key = "rp", Name = "Ponto de restauro", Desc = "Cria um ponto de restauro antes de mexer no sistema.", RepairOnly = true },
            new Job { Key = "dism", Name = "Imagem do Windows (DISM)", Desc = "Verifica a imagem do Windows; no modo reparar, repara-a pelo Windows Update (precisa de Internet)." },
            new Job { Key = "sfc", Name = "Ficheiros do sistema (SFC)", Desc = "Verifica os ficheiros do Windows; no modo reparar, substitui os danificados." },
            new Job { Key = "comp", Name = "Componentes antigos", Desc = "Remove versões antigas de atualizações (DISM StartComponentCleanup).", RepairOnly = true },
            new Job { Key = "wu", Name = "Cache do Windows Update", Desc = "Apaga as transferências do Windows Update: resolve atualizações presas ou com erro.", RepairOnly = true, DefOff = true },
            new Job { Key = "chk", Name = "Disco do sistema (chkdsk)", Desc = "Verificação online, sem reiniciar; com erros, o modo reparar agenda a reparação para o arranque." },
            new Job { Key = "opt", Name = "Otimizar disco", Desc = "Analisa o disco; no modo reparar, faz TRIM no SSD ou desfragmenta o disco mecânico." },
            new Job { Key = "tmp", Name = "Ficheiros temporários", Desc = "Mede os temporários; no modo reparar, apaga-os (menos os das últimas 2 horas)." },
            new Job { Key = "dns", Name = "Cache de DNS", Desc = "Limpa a cache de nomes da rede (ipconfig /flushdns).", RepairOnly = true },
            new Job { Key = "av", Name = "Antivírus (Microsoft Defender)", Desc = "Atualiza as definições e faz uma verificação rápida (no modo verificar, sem remover nada)." },
        };

        public static volatile bool Running, Cancel;
        public static bool Repair, RebootNeeded, DiskFix;
        public static volatile int Ver;
        public static double Progress;
        public static string Cur = "", Dir = "", Summary = "";
        public static DateTime T0 = DateTime.MinValue, T1;
        public static Func<string, bool> Ask;   // pergunta na janela (sim / não)
        static readonly List<string> lines = new List<string>();
        static string live = "";
        static Process proc; static bool killable;

        public static string Console2 { get { lock (lines) return string.Join("\r\n", lines.Skip(Math.Max(0, lines.Count - 700)).ToArray()) + (live == "" ? "" : "\r\n" + live); } }
        public static bool Done { get { return !Running && T0 != DateTime.MinValue; } }

        static void Out(string s) { lock (lines) { if (s.Trim() == "" && lines.Count > 0 && lines[lines.Count - 1].Trim() == "") return; lines.Add(s); if (lines.Count > 5000) lines.RemoveRange(0, 1000); } Ver++; }
        static void Head(string s) { Out(""); Out("=== " + s + " ==="); }

        public static void Start(bool repair)
        {
            if (Running) return;
            Running = true; Cancel = false; Repair = repair; RebootNeeded = DiskFix = false; Progress = 0; Summary = "";
            lock (lines) lines.Clear(); live = "";
            foreach (var j in Jobs) { j.S = St.Parado; j.Res = ""; j.Time = ""; }
            T0 = DateTime.Now;
            new Thread(Run) { IsBackground = true, Name = "manutenção" }.Start();
        }

        public static void Stop()
        {
            if (!Running) return;
            Cancel = true; Out("» A parar: as tarefas que faltam não vão correr.");
            var p = proc;
            if (p != null && killable) try { p.Kill(); } catch { }
        }

        public static bool Killable { get { return killable; } }

        static void Run()
        {
            try
            {
                Dir = Path.Combine(App.Docs, "Manutenção", Environment.MachineName + "_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm"));
                Directory.CreateDirectory(Dir);
            }
            catch { Dir = ""; }
            Log.Add("INFO", "Manutenção", "Início — " + (Repair ? "verificar e reparar" : "só verificar"));
            Out(App.Name + " · Manutenção do Windows · " + (Repair ? "verificar e reparar" : "só verificar") + " · " + DateTime.Now.ToString("dd/MM/yyyy HH:mm"));
            var todo = Jobs.Where(j => j.On && (Repair || !j.RepairOnly)).ToList();
            foreach (var j in Jobs.Except(todo)) j.S = St.Omitido;
            int n = 0;
            foreach (var j in todo)
            {
                if (Cancel) { j.S = St.Interrompido; j.Res = "não feito (parado)"; continue; }
                Cur = j.Name; j.S = St.Corre; Ver++;
                var sw = Stopwatch.StartNew();
                Head((n + 1) + ". " + j.Name);
                string res; St st;
                try { st = Do(j.Key, out res); }
                catch (Exception e) { st = St.Falhou; res = e.Message; }
                if (Cancel && st == St.Falhou) { st = St.Interrompido; res = "parado pelo utilizador"; }
                j.S = st; j.Res = res; j.Time = Fmt.Time(sw.Elapsed);
                Out("» " + HwTest.StN(st) + ": " + res);
                Log.Add(st == St.Falhou ? "ERRO" : st == St.Aviso ? "AVISO" : "INFO", "Manutenção", j.Name + ": " + res);
                n++; Progress = (double)n / todo.Count; Ver++;
                if (j.Key == "pre" && st == St.Interrompido) Cancel = true;
            }
            T1 = DateTime.Now; Cur = "";
            int bad = Jobs.Count(j => j.S == St.Falhou), warn = Jobs.Count(j => j.S == St.Aviso);
            Summary = (Cancel ? "Interrompida. " : "Concluída. ") + bad + " falha(s), " + warn + " aviso(s)." + (DiskFix ? " Reinicie o PC para reparar o disco: a reparação corre antes do Windows arrancar (não desligar)." : RebootNeeded || Repair ? " Recomenda-se reiniciar o computador." : "");
            Out(""); Out("=== " + Summary + " ===");
            if (Dir != "") try { File.WriteAllText(Path.Combine(Dir, "manutencao.txt"), Console2, new UTF8Encoding(true)); Out("Registo guardado em " + Dir); } catch { }
            Log.Add(bad > 0 ? "AVISO" : "INFO", "Manutenção", Summary);
            Running = false; Progress = 1; Ver++; WinState.Ver++;
            if (Mailer.Enabled && !(Mailer.OnlyFail && bad == 0))
            {
                var b = new StringBuilder();
                b.AppendLine(App.Name + " · Manutenção do Windows (" + (Repair ? "verificar e reparar" : "só verificar") + ")");
                b.AppendLine("Computador: " + Environment.MachineName + (SysInfo.Get("Equipamento") == "" ? "" : " · " + SysInfo.Get("Equipamento")));
                if (Settings.Get("cliente") != "") b.AppendLine("Cliente: " + Settings.Get("cliente"));
                b.AppendLine();
                foreach (var j in Jobs.Where(x => x.S != St.Omitido)) b.AppendLine("• " + j.Name + ": " + HwTest.StN(j.S) + " · " + j.Res);
                b.AppendLine(); b.AppendLine(Summary); b.AppendLine(DateTime.Now.ToString("dd/MM/yyyy HH:mm") + " · Desenvolvido por eletropix.pt");
                Mailer.Send("[" + App.Name + "] Manutenção do Windows: " + (bad > 0 ? bad + " falha(s)" : "concluída") + (Settings.Get("cliente") == "" ? "" : " · " + Settings.Get("cliente")), b.ToString(), null, null);
            }
        }

        static string Sys32(string exe) { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), exe); }
        static string SysDrive { get { return (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").TrimEnd('\\'); } }

        static St Do(string k, out string res)
        {
            string txt; int ec;
            switch (k)
            {
                case "pre": return Pre(out res);
                case "rp":
                    {
                        var ps = "$k='HKLM:\\Software\\Microsoft\\Windows NT\\CurrentVersion\\SystemRestore'; $old=(Get-ItemProperty $k -Name SystemRestorePointCreationFrequency -ErrorAction SilentlyContinue).SystemRestorePointCreationFrequency; Set-ItemProperty $k -Name SystemRestorePointCreationFrequency -Value 0 -Type DWord; "
                               + "try { Checkpoint-Computer -Description 'Antes da manutencao EletroPix' -RestorePointType MODIFY_SETTINGS -ErrorAction Stop -WarningAction Stop; 'RP-OK' } catch { 'RP-FAIL ' + $_.Exception.Message } "
                               + "finally { if ($null -eq $old) { Remove-ItemProperty $k -Name SystemRestorePointCreationFrequency -ErrorAction SilentlyContinue } else { Set-ItemProperty $k -Name SystemRestorePointCreationFrequency -Value $old -Type DWord } }";
                        Exec("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(ps)), true, out txt);
                        if (txt.Contains("RP-OK")) { res = "ponto de restauro criado"; return St.Passou; }
                        res = "não foi possível criar: a proteção do sistema pode estar desligada"; return St.Aviso;
                    }
                case "dism":
                    ec = Exec(Sys32("dism.exe"), "/Online /Cleanup-Image " + (Repair ? "/RestoreHealth" : "/ScanHealth"), false, out txt);
                    {
                        var t = txt.ToLowerInvariant();
                        if (ec != 0 && Denied(ec, txt)) { res = NoAdmin; return St.Aviso; }
                        if (Repair)
                        {
                            if (ec == 0) { res = Has(t, "foi reparada", "was repaired") ? "corrupção encontrada e reparada" : "imagem sem problemas"; return St.Passou; }
                            res = (Has(t, "0x800f081f", "0x800f0906", "origem", "source files") ? "não encontrou os ficheiros para reparar (sem Internet ou Windows Update bloqueado)" : "falhou") + " (código " + Hex(ec) + ")"; return St.Falhou;
                        }
                        if (Has(t, "não pode ser reparad", "cannot be repaired", "não é reparável")) { res = "imagem do Windows danificada e não reparável: reinstalar ou atualizar no local"; return St.Falhou; }
                        if (Has(t, "reparável", "reparavel", "repairable")) { res = "imagem do Windows com corrupção reparável: correr no modo reparar"; return St.Aviso; }
                        if (ec != 0) { res = "não foi possível verificar (código " + Hex(ec) + ")"; return St.Aviso; }
                        res = "sem corrupção"; return St.Passou;
                    }
                case "sfc":
                    {
                        long cbs0 = CbsLen();
                        ec = Exec(Sys32("sfc.exe"), Repair ? "/scannow" : "/verifyonly", !Repair, out txt);
                        var t = txt.ToLowerInvariant();
                        SaveCbs(cbs0);
                        if (txt.Trim() == "" || Denied(ec, txt) && !Has(t, "viola", "integrity")) { res = App.IsAdmin() ? "o SFC não devolveu resultado (código " + ec + "): ver o registo" : NoAdmin; return St.Aviso; }
                        if (Has(t, "não conseguiu corrigir", "não conseguiu reparar", "unable to fix")) { res = "há ficheiros danificados que o SFC não conseguiu reparar (ver sfc_detalhes.txt): correr o DISM em modo reparar e repetir"; return St.Falhou; }
                        if (Has(t, "reparou-os", "reparou", "successfully repaired")) { res = "ficheiros danificados encontrados e reparados"; RebootNeeded = true; return St.Passou; }
                        if (Has(t, "não encontrou nenhuma viola", "não encontrou quaisquer viola", "did not find any integrity")) { res = "sem violações de integridade"; return St.Passou; }
                        if (Has(t, "encontrou viola", "found integrity violations")) { res = "há ficheiros do sistema danificados: correr no modo reparar"; return St.Aviso; }
                        if (Has(t, "não foi possível efetuar", "não foi possível executar", "could not perform", "reinício pendente", "pending")) { res = "o SFC não conseguiu correr (reinício pendente?): reinicie e repita"; return St.Aviso; }
                        res = "terminado (código " + ec + "), sem resultado reconhecido: ver o registo"; return St.Aviso;
                    }
                case "comp":
                    ec = Exec(Sys32("dism.exe"), "/Online /Cleanup-Image /StartComponentCleanup", false, out txt);
                    if (ec != 0 && Denied(ec, txt)) { res = NoAdmin; return St.Aviso; }
                    res = ec == 0 ? "componentes antigos removidos" : "não terminou (código " + Hex(ec) + ")"; return ec == 0 ? St.Passou : St.Aviso;
                case "wu":
                    {
                        Exec(Sys32("net.exe"), "stop wuauserv /y", false, out txt);
                        Exec(Sys32("net.exe"), "stop bits /y", false, out txt);
                        long freed; int left;
                        Wipe(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"SoftwareDistribution\Download"), TimeSpan.Zero, true, out freed, out left);
                        Exec(Sys32("net.exe"), "start bits", false, out txt);
                        Exec(Sys32("net.exe"), "start wuauserv", false, out txt);
                        res = Fmt.Bytes(freed) + " libertados" + (left > 0 ? " (" + left + " ficheiro(s) em uso ficaram)" : ""); return St.Passou;
                    }
                case "chk":
                    {
                        ec = Exec(Sys32("chkdsk.exe"), SysDrive + " /scan", true, out txt);
                        if (Denied(ec, txt)) { res = NoAdmin; return St.Aviso; }
                        bool err = txt.IndexOf("spotfix", StringComparison.OrdinalIgnoreCase) >= 0 || ec >= 3;
                        if (Dir != "") try { File.WriteAllText(Path.Combine(Dir, "chkdsk.txt"), txt, new UTF8Encoding(true)); } catch { }
                        if (!err) { res = "sem erros no disco " + SysDrive; return St.Passou; }
                        if (Repair)
                        {
                            Exec(Sys32("fsutil.exe"), "dirty set " + SysDrive, false, out txt);
                            DiskFix = RebootNeeded = true;
                            res = "erros no sistema de ficheiros: reparação agendada para o próximo arranque"; return St.Aviso;
                        }
                        res = "erros no sistema de ficheiros: correr no modo reparar (agenda a reparação no arranque)"; return St.Aviso;
                    }
                case "opt":
                    ec = Exec(Sys32("defrag.exe"), SysDrive + (Repair ? " /O /U" : " /A /U"), true, out txt);
                    if (Denied(ec, txt)) { res = NoAdmin; return St.Aviso; }
                    res = ec == 0 ? (Repair ? "disco otimizado" : "análise feita (ver o registo)") : "não terminou (código " + Hex(ec) + ")"; return ec == 0 ? St.Passou : St.Aviso;
                case "tmp":
                    {
                        long freed = 0, f; int left = 0, l;
                        foreach (var d in new[] { Path.GetTempPath(), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp") })
                        {
                            Wipe(d, TimeSpan.FromHours(2), Repair, out f, out l); freed += f; left += l;
                            Out(d + ": " + Fmt.Bytes(f) + (Repair ? " apagados" : ""));
                        }
                        res = Repair ? Fmt.Bytes(freed) + " libertados" + (left > 0 ? " (" + left + " em uso ou recentes ficaram)" : "") : Fmt.Bytes(freed) + " em ficheiros temporários (o modo reparar apaga-os)";
                        return St.Passou;
                    }
                case "dns":
                    ec = Exec(Sys32("ipconfig.exe"), "/flushdns", true, out txt);
                    res = ec == 0 ? "cache de DNS limpa" : "falhou (código " + ec + ")"; return ec == 0 ? St.Passou : St.Aviso;
                case "av":
                    {
                        var mp = MpCmd();
                        if (mp == null) { res = "o Microsoft Defender não está instalado"; return St.Omitido; }
                        int u = Exec(mp, "-SignatureUpdate", true, out txt);
                        if (Cancel) { res = "parado"; return St.Interrompido; }
                        ec = Exec(mp, "-Scan -ScanType 1" + (Repair ? "" : " -DisableRemediation"), true, out txt);
                        var t = txt.ToLowerInvariant();
                        if (ec == 2 || Regex.IsMatch(t, @"found\s+[1-9]\d*\s+threat")) { res = "foram encontradas ameaças" + (Repair ? " (tratadas pelo Defender: ver Segurança do Windows)" : ": correr no modo reparar ou ver Segurança do Windows"); return St.Falhou; }
                        if (ec != 0) { res = Has(t, "0x800106ba", "disabled", "desativad") ? "o Defender está desligado (outro antivírus ativo?)" : "não foi possível verificar (código " + Hex(ec) + ")"; return St.Omitido; }
                        res = "sem ameaças" + (u == 0 ? " · definições atualizadas" : " · definições não atualizadas (sem Internet?)"); return St.Passou;
                    }
            }
            res = ""; return St.Omitido;
        }

        static bool Has(string t, params string[] w) { return w.Any(x => t.Contains(x)); }
        /// <summary>O comando recusou correr por falta de administrador.</summary>
        static bool Denied(int ec, string txt) { var t = txt.ToLowerInvariant(); return ec == 740 || ec == 5 || Has(t, "elevated", "elevad", "access denied", "acesso negado", "privilégios suficientes", "sufficient privileges", "0x89000024", "administrador", "administrator"); }
        const string NoAdmin = "não correu: precisa de administrador";
        static string Hex(int c) { return c < 0 || c > 0xFFFF ? "0x" + c.ToString("X8") : c.ToString(); }

        static St Pre(out string res)
        {
            var notes = new List<string>(); bool diskBad = false;
            foreach (var d in Wmi.Q(@"root\Microsoft\Windows\Storage", "SELECT FriendlyName,HealthStatus,MediaType,Size FROM MSFT_PhysicalDisk"))
            {
                int h = (int)d.N("HealthStatus");
                string hs = h == 0 ? "saudável" : h == 1 ? "com aviso" : h == 2 ? "com falha" : "desconhecido";
                Out(d.S("FriendlyName") + " · " + Fmt.DiskBytes(d.N("Size")) + " · " + hs);
                if (h == 1 || h == 2) { diskBad = true; notes.Add(d.S("FriendlyName") + " " + hs); }
            }
            var why = new List<string>();
            Func<string, bool> K = p => { try { using (var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(p)) return k != null; } catch { return false; } };
            if (K(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending")) why.Add("componentes do Windows");
            if (K(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired")) why.Add("Windows Update");
            Out("Reinício pendente: " + (why.Count == 0 ? "não" : "sim (" + string.Join(", ", why.ToArray()) + ")"));
            var ask = Ask;
            if (diskBad && Repair && ask != null && !ask("Há pelo menos um disco que não está saudável (" + string.Join(", ", notes.ToArray()) + ").\n\nO DISM, o SFC e a otimização escrevem muito no disco. Faça primeiro uma cópia dos dados do cliente.\n\nContinuar mesmo assim?"))
            { res = "parado: disco com problemas (" + string.Join(", ", notes.ToArray()) + ")"; return St.Interrompido; }
            if (why.Count > 0 && ask != null && !ask("O Windows tem um reinício pendente (" + string.Join(", ", why.ToArray()) + ").\n\nO ideal é reiniciar primeiro e correr a manutenção depois: o DISM e o SFC podem falhar.\n\nContinuar mesmo assim?"))
            { res = "parado: reinício pendente"; return St.Interrompido; }
            if (diskBad) { res = "disco com problemas: " + string.Join(", ", notes.ToArray()) + " (fazer cópia dos dados)"; return St.Aviso; }
            if (why.Count > 0) { res = "reinício pendente (" + string.Join(", ", why.ToArray()) + ")"; return St.Aviso; }
            res = "discos saudáveis, sem reinício pendente"; return St.Passou;
        }

        static string MpCmd()
        {
            try
            {
                var pd = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Windows Defender\Platform");
                if (Directory.Exists(pd))
                {
                    var f = Directory.GetDirectories(pd).OrderByDescending(x => x).Select(x => Path.Combine(x, "MpCmdRun.exe")).FirstOrDefault(File.Exists);
                    if (f != null) return f;
                }
            }
            catch { }
            var p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Windows Defender\MpCmdRun.exe");
            return File.Exists(p) ? p : null;
        }

        static string Cbs { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Logs\CBS\CBS.log"); } }
        static long CbsLen() { try { return new FileInfo(Cbs).Length; } catch { return 0; } }
        /// <summary>Linhas [SR] do CBS.log escritas por esta execução do SFC (como o findstr do .bat).</summary>
        static void SaveCbs(long from)
        {
            if (Dir == "") return;
            try
            {
                var sr = new List<string>();
                using (var s = new FileStream(Cbs, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (from > 0 && from <= s.Length) s.Seek(from, SeekOrigin.Begin);
                    using (var r = new StreamReader(s, Encoding.UTF8)) { string l; while ((l = r.ReadLine()) != null) if (l.Contains("[SR]")) sr.Add(l); }
                }
                File.WriteAllLines(Path.Combine(Dir, "sfc_detalhes.txt"), sr.ToArray(), new UTF8Encoding(true));
                Out(sr.Count + " linha(s) [SR] guardadas em sfc_detalhes.txt");
            }
            catch (Exception e) { Out("Não foi possível ler o CBS.log: " + e.Message); }
        }

        /// <summary>Apaga (ou só mede) os ficheiros de uma pasta mais antigos que "keep"; os que estão em uso ficam.</summary>
        static void Wipe(string dir, TimeSpan keep, bool delete, out long bytes, out int left)
        {
            bytes = 0; left = 0;
            if (!Directory.Exists(dir)) return;
            var lim = DateTime.Now - keep;
            var stack = new Stack<string>(); stack.Push(dir);
            var dirs = new List<string>();
            while (stack.Count > 0)
            {
                var d = stack.Pop();
                try { foreach (var s in Directory.GetDirectories(d)) { try { if ((new DirectoryInfo(s).Attributes & FileAttributes.ReparsePoint) != 0) continue; } catch { continue; } stack.Push(s); dirs.Add(s); } } catch { }
                string[] fs; try { fs = Directory.GetFiles(d); } catch { continue; }
                foreach (var f in fs)
                {
                    if (Cancel) return;
                    try
                    {
                        var fi = new FileInfo(f);
                        if (fi.LastWriteTime > lim) { left++; continue; }
                        if (!delete) { bytes += fi.Length; continue; }
                        long len = fi.Length;
                        if ((fi.Attributes & FileAttributes.ReadOnly) != 0) fi.Attributes = FileAttributes.Normal;
                        fi.Delete(); bytes += len;
                    }
                    catch { left++; }
                }
            }
            if (delete) foreach (var d in dirs.OrderByDescending(x => x.Length)) try { if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d); } catch { }
        }

        [DllImport("kernel32")] static extern uint GetOEMCP();

        /// <summary>Corre um comando sem janela e mostra a saída em direto (o SFC escreve em UTF-16; os outros na página de código OEM).</summary>
        static int Exec(string exe, string args, bool canKill, out string text)
        {
            Out("> " + Path.GetFileName(exe) + " " + (args.Contains("-EncodedCommand") ? "(script)" : args));
            var all = new StringBuilder();
            var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System) };
            int code;
            using (var p = Process.Start(psi))
            {
                proc = p; killable = canKill;
                var et = new Thread(() => Pump(p.StandardError.BaseStream, all)) { IsBackground = true };
                et.Start();
                Pump(p.StandardOutput.BaseStream, all);
                et.Join(5000);
                p.WaitForExit();
                code = p.ExitCode;
                proc = null; killable = false;
            }
            live = ""; Ver++;
            text = all.ToString();
            return code;
        }

        static readonly Regex Pct = new Regex(@"(\d{1,3}(?:[.,]\d+)?)\s*%");
        static void Pump(Stream s, StringBuilder all)
        {
            var buf = new byte[4096];
            Decoder dec = null;
            var cur = new StringBuilder();
            bool cr = false;
            int n;
            while ((n = s.Read(buf, 0, buf.Length)) > 0)
            {
                if (dec == null)
                {
                    int z = 0; for (int i = 1; i < n; i += 2) if (buf[i] == 0) z++;
                    dec = (n >= 4 && z * 4 >= n) ? Encoding.Unicode.GetDecoder() : Encoding.GetEncoding((int)GetOEMCP()).GetDecoder();
                }
                var ch = new char[dec.GetCharCount(buf, 0, n)];
                dec.GetChars(buf, 0, n, ch, 0);
                foreach (var c in ch)
                {
                    if (c == '\0' || c == '\uFEFF') continue;
                    if (cr && c != '\n') { Prog(cur.ToString()); cur.Clear(); }
                    cr = false;
                    if (c == '\r') { cr = true; continue; }
                    if (c == '\n') { var l = cur.ToString(); lock (all) all.AppendLine(l); Out(l); cur.Clear(); live = ""; continue; }
                    cur.Append(c);
                }
                if (cur.Length > 0) Prog(cur.ToString());
            }
            if (cur.Length > 0) { lock (all) all.AppendLine(cur.ToString()); Out(cur.ToString()); }
        }
        static void Prog(string l)
        {
            if (l.Trim() == "") return;
            live = l.Trim(); Ver++;
            var m = Pct.Matches(l);
            if (m.Count > 0) { double v; if (double.TryParse(m[m.Count - 1].Groups[1].Value.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) SubPct = Math.Min(100, v); }
        }
        public static double SubPct;

        /// <summary>Linhas para o "Estado do Windows" e para o relatório (só as tarefas de verificação feitas nesta sessão).</summary>
        public static List<string[]> StateRows()
        {
            var l = new List<string[]>();
            if (!Done) return l;
            foreach (var j in Jobs.Where(x => (x.Key == "dism" || x.Key == "sfc" || x.Key == "chk") && x.S != St.Omitido && x.S != St.Parado))
                l.Add(new[] { "Sistema", j.Name, j.Res, j.S == St.Passou ? "OK" : j.S == St.Falhou ? "Erro" : j.S == St.Aviso ? "Aviso" : "" });
            return l;
        }

        public static List<string[]> ReportRows()
        {
            return Jobs.Where(j => j.S != St.Omitido && j.S != St.Parado).Select(j => new[] { j.Name, HwTest.StN(j.S), j.Res }).ToList();
        }
    }

    /// <summary>Teste de memória do próprio Windows, que corre antes do Windows arrancar (testa também a memória que o Windows usa).</summary>
    public static class MemDiag
    {
        public static volatile bool Read;
        public static DateTime When = DateTime.MinValue;
        public static int Code = -1;   // 0 sem erros, 1 com erros, 2 outro
        public static string Text = "";

        public static void Schedule(IWin32Window owner)
        {
            var exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "MdSched.exe");
            if (!File.Exists(exe)) { Msg.Show(owner, "Este Windows não tem o Diagnóstico de Memória (MdSched.exe).", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            if (Msg.Show(owner, "O Windows vai testar a memória antes de arrancar: cerca de 15 a 30 minutos, com 2 passagens, sem o Windows a ocupar memória.\n\nNa janela seguinte escolha \"Reiniciar agora e procurar problemas\" (guarde antes o trabalho aberto) ou deixe para o próximo arranque.\n\nDepois de o Windows arrancar, abra o " + App.Name + ": o resultado aparece no Estado do Windows e no relatório.", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            Settings.Set("memdiag.at", DateTime.Now.ToString("o"));
            Log.Add("INFO", "Memória", "Teste de memória do Windows agendado (MdSched)");
            App.Open(exe);
        }

        /// <summary>Lê o último resultado (registo Sistema, origem MemoryDiagnostics-Results), dos últimos 90 dias.</summary>
        public static void Load()
        {
            try
            {
                var q = new EventLogQuery("System", PathType.LogName, "*[System[Provider[@Name='Microsoft-Windows-MemoryDiagnostics-Results'] and TimeCreated[timediff(@SystemTime)<=7776000000]]]") { ReverseDirection = true };
                using (var r = new EventLogReader(q))
                using (var e = r.ReadEvent())
                    if (e != null)
                    {
                        When = e.TimeCreated ?? DateTime.MinValue;
                        string m = ""; try { m = e.FormatDescription() ?? ""; } catch { }
                        var ml = m.ToLowerInvariant();
                        Code = e.Id == 1101 || e.Id == 1201 ? 0 : e.Id == 1102 || e.Id == 1202 ? 1 : ml.Contains("no errors") || ml.Contains("não detetou") || ml.Contains("não detectou") ? 0 : ml.Contains("error") || ml.Contains("erro") ? 1 : 2;
                        Text = m.Replace("\r", " ").Replace("\n", " ").Trim();
                    }
            }
            catch (Exception x) { Log.Add("AVISO", "Memória", "Resultado do teste do Windows: " + x.Message); }
            Read = true;
        }

        public static bool Bad { get { return Code == 1; } }
        public static bool Pending { get { DateTime d; return DateTime.TryParse(Settings.Get("memdiag.at"), null, System.Globalization.DateTimeStyles.RoundtripKind, out d) && d > When && (DateTime.Now - d).TotalDays < 7; } }

        /// <summary>Linha para o Estado do Windows / relatório: item, valor, estado.</summary>
        public static string[] Row()
        {
            if (Pending) return new[] { "Memória", "Teste do Windows ao arranque", "agendado: reinicie o PC para o fazer", "Aviso" };
            if (Code < 0) return null;
            return new[] { "Memória", "Teste do Windows ao arranque", (Code == 0 ? "sem erros" : Code == 1 ? "ERROS DETETADOS na memória" : Text) + " (" + When.ToString("dd/MM/yyyy HH:mm") + ")", Code == 0 ? "OK" : Code == 1 ? "Erro" : "" };
        }
    }

    /// <summary>Página "Manutenção do Windows".</summary>
    public class MaintPage : Page
    {
        readonly Btn mV, mR, go, folder, mem, reboot;
        readonly Note nt = new Note { Visible = true };
        readonly BoxP left = new BoxP("Tarefas"), right = new BoxP(), con = new BoxP("Saída dos comandos");
        readonly Grid grid = new Grid();
        readonly TextBox tx = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, WordWrap = true, BorderStyle = BorderStyle.None, Font = new Font("Consolas", 9f) };
        readonly List<CheckBox> cbs = new List<CheckBox>();
        readonly List<Label> ds = new List<Label>();
        readonly Bar bar = new Bar();
        bool repair, wasRun; int ver = -1;

        public MaintPage()
        {
            Key = "maint"; Title = "Manutenção do Windows"; Icon = "maint";
            repair = Settings.Get("maint.mode") == "r";
            mV = new Btn("Só verificar", (o, e) => SetMode(false));
            mR = new Btn("Verificar e reparar", (o, e) => SetMode(true));
            mem = new Btn("Teste de memória ao arranque", (o, e) => MemDiag.Schedule(FindForm()));
            folder = new Btn("Abrir pasta", (o, e) => { var d = Maint.Dir != "" && Directory.Exists(Maint.Dir) ? Maint.Dir : Path.Combine(App.Docs, "Manutenção"); Directory.CreateDirectory(d); App.Open(d); });
            go = new Btn("Iniciar", (o, e) => Go()).Primary();
            reboot = new Btn("Reiniciar o PC", (o, e) => { if (Msg.Show(FindForm(), "Reiniciar o computador agora? Guarde antes o trabalho aberto.", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) try { Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 5") { UseShellExecute = false, CreateNoWindow = true }); } catch (Exception x) { Msg.Show(FindForm(), x.Message); } }) { Visible = false };
            Controls.AddRange(new Control[] { mV, mR, mem, folder, go, reboot, nt, left, right, con });
            foreach (var j in Maint.Jobs)
            {
                var jj = j;
                var c = new CheckBox { Text = j.Name, AutoSize = true, Font = UI.F(9.25f, true), ForeColor = UI.Ink, BackColor = UI.Card, FlatStyle = FlatStyle.Flat, Checked = j.On, AutoCheck = !j.Fixed };
                c.CheckedChanged += (o, e) => { if (!jj.Fixed) jj.On = c.Checked; };
                var d = new Label { Text = j.Desc, Font = UI.F(8.25f), ForeColor = UI.Mut, BackColor = UI.Card, AutoEllipsis = true };
                cbs.Add(c); ds.Add(d); left.Controls.Add(c); left.Controls.Add(d);
            }
            left.Controls.Add(bar);
            right.Controls.Add(grid);
            tx.BackColor = UI.Card; tx.ForeColor = UI.Ink;
            con.Controls.Add(tx);
            Maint.Ask = s => { bool r = false; try { Invoke(new Action(() => r = Msg.Show(FindForm(), s, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)); } catch { } return r; };
            SetMode(repair);
        }

        void SetMode(bool r)
        {
            if (Maint.Running) return;
            if (repair != r) Settings.Set("maint.mode", r ? "r" : "v");
            repair = r;
            mV.Selected = !r; mR.Selected = r; mV.Invalidate(); mR.Invalidate();
            for (int i = 0; i < cbs.Count; i++) { var j = Maint.Jobs[i]; bool av = !j.Fixed && (r || !j.RepairOnly); cbs[i].AutoCheck = av; cbs[i].Cursor = av ? Cursors.Hand : Cursors.Default; cbs[i].ForeColor = av || j.Fixed ? UI.Ink : UI.Mut; ds[i].Text = j.RepairOnly && !r ? "Só no modo reparar. " + j.Desc : j.Desc; }
            ver = -1; Tick();
        }

        void Go()
        {
            if (Maint.Running) { Maint.Stop(); Tick(); return; }
            if (!App.IsAdmin()) { Msg.Show(FindForm(), "A manutenção precisa de administrador: abra o " + App.Name + " com \"Executar como administrador\".", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            if (repair && Msg.Show(FindForm(), "O modo reparar altera o sistema: cria um ponto de restauro, repara a imagem e os ficheiros do Windows, limpa temporários e otimiza o disco. Pode demorar 20 a 60 minutos.\n\nComeçar?", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Maint.Start(repair);
            Tick();
        }

        /// <summary>Arranque automático (verificação da aplicação: --maint v).</summary>
        public void Auto(bool r) { SetMode(r); Maint.Start(r); Tick(); }

        protected override void Lay()
        {
            int m = UI.S(18), g = UI.S(10), x = Width - m;
            foreach (var b in new[] { go, folder, mem })
            { x -= b.Width; b.Location = new Point(x, UI.S(12)); x -= UI.S(6); }
            x -= UI.S(14);
            foreach (var b in new[] { mR, mV }) { x -= b.Width; b.Location = new Point(x, UI.S(12)); x -= UI.S(6); }
            int w = Width - 2 * m, y = UI.S(54);
            int rbw = reboot.Visible ? reboot.Width + g : 0;
            nt.SetBounds(m, y, w - rbw, UI.S(48)); reboot.Location = new Point(Width - m - reboot.Width, y + UI.S(7));
            y += UI.S(48) + g;
            int h = Height - y - UI.S(14), lw = Math.Min(UI.S(420), (int)(w * .4));
            left.SetBounds(m, y, lw, h);
            int yy = UI.S(36), step = Math.Max(UI.S(34), Math.Min(UI.S(50), (h - UI.S(60)) / Math.Max(1, cbs.Count)));
            for (int i = 0; i < cbs.Count; i++)
            {
                cbs[i].Location = new Point(UI.S(14), yy);
                ds[i].SetBounds(UI.S(32), yy + UI.S(19), lw - UI.S(44), Math.Max(UI.S(14), step - UI.S(21)));
                yy += step;
            }
            bar.SetBounds(UI.S(14), h - UI.S(18), lw - UI.S(28), UI.S(7));
            int rx = m + lw + g, rw = w - lw - g, gh = Math.Max(UI.S(150), (int)(h * .45));
            right.SetBounds(rx, y, rw, gh);
            grid.SetBounds(UI.S(8), UI.S(8), rw - UI.S(16), gh - UI.S(16));
            con.SetBounds(rx, y + gh + g, rw, h - gh - g);
            tx.SetBounds(UI.S(14), UI.S(32), rw - UI.S(24), con.Height - UI.S(42));
        }

        public override void Tick()
        {
            bool run = Maint.Running;
            var t = run ? (Maint.Killable ? "Parar" : "Parar no fim desta tarefa") : "Iniciar";
            if (Maint.Running && Maint.Cancel) t = "A parar…";
            if (go.Text != t) { go.Text = t; go.IsPrimary = !run; go.Danger = run; go.Fit(); Lay(); go.Invalidate(); }
            foreach (var b in new Control[] { mV, mR }) b.Enabled = !run;
            if (run) foreach (var c in cbs) c.AutoCheck = false;
            bool was = wasRun; wasRun = run;
            if (!run && was) SetMode(repair);
            string s; bool fin = false;
            if (!App.IsAdmin() && !Maint.Done) s = "A aplicação não está em modo de administrador: a manutenção precisa dele.";
            else if (run) s = "A correr: " + Maint.Cur + (Maint.SubPct > 0 ? " (" + Maint.SubPct.ToString("0") + "%)" : "") + ". Não desligue o computador.";
            else if (Maint.Done) { fin = true; s = (App.IsAdmin() ? "" : "Sem administrador: vários passos não correram. ") + "Manutenção " + Maint.Summary.Substring(0, 1).ToLower() + Maint.Summary.Substring(1) + (Maint.Dir != "" ? " Registos em " + Maint.Dir + "." : ""); }
            else s = (repair ? "Verificar e reparar: corre os passos do .bat da loja (DISM e SFC a reparar, limpezas, chkdsk e otimização). Demora 20 a 60 minutos." : "Só verificar: nada é alterado. Mostra se a imagem e os ficheiros do Windows, o disco e o antivírus estão bem. O resultado vai para o Estado do Windows e para o relatório.");
            if (nt.Text != s) nt.Text = s;
            bool anyBad = Maint.Jobs.Any(j => j.S == St.Falhou), anyWarn = Maint.Jobs.Any(j => j.S == St.Aviso);
            nt.F1 = !App.IsAdmin() ? UI.AmbL : fin && anyBad ? UI.RedL : fin && anyWarn ? UI.AmbL : fin ? UI.GrnL : UI.P2; nt.F2 = !App.IsAdmin() ? UI.Amb : fin && anyBad ? UI.Red : fin && anyWarn ? UI.Amb : fin ? UI.Grn : UI.Acc; nt.Invalidate();
            bool rb = Maint.Done && (Maint.RebootNeeded || Maint.Repair);
            if (reboot.Visible != rb) { reboot.Visible = rb; Lay(); }
            bar.Visible = run || Maint.Done; bar.Col = Maint.Jobs.Any(j => j.S == St.Falhou) ? UI.Red : UI.Acc;
            int cnt = Math.Max(1, Maint.Jobs.Count(j => j.S != St.Omitido));
            bar.Value = run ? Math.Min(1, Maint.Progress + Maint.SubPct / 100.0 / cnt) : Maint.Progress;
            if (ver == Maint.Ver) return;
            ver = Maint.Ver;
            grid.Fill(new[] { "Tarefa#130", "Estado#60", "Duração#50", "Resultado#300" }, Maint.Jobs.Where(j => repair || !j.RepairOnly || j.S != St.Parado && j.S != St.Omitido)
                .Select(j => new[] { j.Name, j.S == St.Parado ? (j.On ? "Por fazer" : "Não escolhido") : j.S == St.Omitido ? (j.On && (Maint.Repair || !j.RepairOnly) ? "Não testado" : "Não escolhido") : HwTest.StN(j.S), j.Time, j.Res }).ToList());
            var c2 = Maint.Console2;
            if (tx.Text != c2) { tx.Text = c2; tx.SelectionStart = tx.TextLength; tx.ScrollToCaret(); }
        }

        public override void Shown2() { ver = -1; Tick(); }
    }
}
