// Sugestões de upgrade (RAM, disco, ranhuras livres, bateria, arrefecimento, Windows), página de garantia do fabricante,
// relatório em PDF (motor do Edge, sem nada instalar), talão de receção com QR code (gerador próprio, sem bibliotecas).
// Desenvolvido por eletropix.pt
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace HardTest
{
    public static class Upgrade
    {
        class Hw
        {
            public double Ram, MaxRam = double.NaN; public int Slots, Mods, RamRated, RamConf; public string RamType = "", RamSpeed = "", Form = "", RamPart = "", Board = "";
            public string SysDisk = "", SysBus = ""; public int SysMedia = -1;
            public List<string> FreeM2 = new List<string>();
        }
        static Hw hw;
        static readonly object lk = new object();

        static Hw Read()
        {
            var h = new Hw();
            foreach (var m in Wmi.C("Win32_PhysicalMemory", "Capacity,FormFactor,SMBIOSMemoryType,ConfiguredClockSpeed,Speed,PartNumber"))
            {
                int rated = Xmp.Rated(m.S("PartNumber")), conf = (int)(double.IsNaN(m.N("ConfiguredClockSpeed")) ? 0 : m.N("ConfiguredClockSpeed"));
                if (rated > 0 && (h.RamRated == 0 || rated < h.RamRated)) { h.RamRated = rated; h.RamPart = m.S("PartNumber"); }   // o módulo mais lento manda
                if (conf > 0 && (h.RamConf == 0 || conf < h.RamConf)) h.RamConf = conf;
                h.Mods++; if (!double.IsNaN(m.N("Capacity"))) h.Ram += m.N("Capacity");
                int t = (int)(double.IsNaN(m.N("SMBIOSMemoryType")) ? 0 : m.N("SMBIOSMemoryType"));
                h.RamType = t == 26 ? "DDR4" : t == 34 ? "DDR5" : t == 24 ? "DDR3" : t == 30 ? "LPDDR4" : t == 35 ? "LPDDR5" : h.RamType;
                var sp = m.S("Speed"); if (sp != "" && sp != "0") h.RamSpeed = sp;
                int ff = (int)(double.IsNaN(m.N("FormFactor")) ? 0 : m.N("FormFactor")); h.Form = ff == 12 ? "SODIMM (portátil)" : ff == 8 ? "DIMM (desktop)" : h.Form;
            }
            foreach (var b in Wmi.C("Win32_BaseBoard", "Product")) h.Board = System.Text.RegularExpressions.Regex.Replace(b.S("Product"), @"\s*\(.*\)\s*$", "");
            double maxKb = 0;
            foreach (var a in Wmi.C("Win32_PhysicalMemoryArray", "MaxCapacity,MaxCapacityEx,MemoryDevices,Use"))
            {
                int use = (int)(double.IsNaN(a.N("Use")) ? 3 : a.N("Use")); if (use != 3) continue;
                h.Slots += (int)(double.IsNaN(a.N("MemoryDevices")) ? 0 : a.N("MemoryDevices"));
                double mx = a.N("MaxCapacityEx"); if (double.IsNaN(mx) || mx <= 0) mx = a.N("MaxCapacity");
                if (!double.IsNaN(mx)) maxKb += mx;
            }
            if (maxKb > 0) h.MaxRam = maxKb * 1024;
            try
            {
                int sysNum = -1; var sd = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").Substring(0, 1).ToUpperInvariant();
                foreach (var p in Wmi.Q(@"root\Microsoft\Windows\Storage", "SELECT DriveLetter,DiskNumber FROM MSFT_Partition"))
                    if (p.S("DriveLetter").ToUpperInvariant() == sd) sysNum = (int)p.N("DiskNumber");
                foreach (var d in Wmi.Q(@"root\Microsoft\Windows\Storage", "SELECT DeviceId,FriendlyName,MediaType,BusType FROM MSFT_PhysicalDisk"))
                    if (d.S("DeviceId") == sysNum.ToString())
                    {
                        h.SysDisk = d.S("FriendlyName"); h.SysMedia = (int)d.N("MediaType");
                        int b = (int)d.N("BusType"); h.SysBus = b == 17 ? "NVMe" : b == 11 ? "SATA" : b == 7 ? "USB" : b == 8 ? "RAID" : "";
                    }
            }
            catch { }
            foreach (var s in Wmi.C("Win32_SystemSlot", "SlotDesignation,CurrentUsage"))
            {
                var n = s.S("SlotDesignation");
                if ((n.IndexOf("M.2", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("M2", StringComparison.OrdinalIgnoreCase) >= 0) && (int)s.N("CurrentUsage") == 3) h.FreeM2.Add(n);
            }
            return h;
        }

        public static bool Ready { get { return hw != null; } }
        public static int RamRated { get { Ensure(); return hw.RamRated; } }
        public static int RamConf { get { Ensure(); return hw.RamConf; } }
        public static void Ensure() { if (hw != null) return; lock (lk) if (hw == null) try { hw = Read(); } catch (Exception e) { Log.Add("AVISO", "Upgrade", e.Message); hw = new Hw(); } }

        /// <summary>Componente, situação, sugestão, prioridade.</summary>
        public static List<string[]> Rows(IEnumerable<HwTest> tests)
        {
            Ensure();
            var h = hw; var l = new List<string[]>();
            double gb = h.Ram / (1L << 30);
            string ramDesc = Fmt.Bytes(h.Ram) + (h.RamType == "" ? "" : " " + h.RamType) + (h.RamSpeed == "" ? "" : " " + h.RamSpeed + " MT/s") + (h.Slots > 0 ? " · " + h.Mods + " de " + h.Slots + " ranhura(s) ocupada(s)" : "") + (double.IsNaN(h.MaxRam) ? "" : " · máximo " + Fmt.Bytes(h.MaxRam) + " (segundo a BIOS)");
            int free = Math.Max(0, h.Slots - h.Mods);
            string how = free > 0 ? "há " + free + " ranhura(s) livre(s): juntar módulo(s) " + h.RamType + (h.Form == "" ? "" : " " + h.Form) + (h.RamSpeed == "" ? "" : " " + h.RamSpeed + " MT/s") : h.Slots > 0 ? "sem ranhuras livres: trocar por módulos maiores (em alguns portáteis a memória é soldada)" : "confirmar ranhuras livres";
            // memória abaixo da velocidade para que foi feita (perfil XMP/EXPO desligado na BIOS)
            if (h.RamRated > 0 && h.RamConf > 0 && h.RamConf < h.RamRated * 0.93)
            {
                string sit = "Módulos de " + h.RamRated + " MT/s (" + h.RamPart + ") a funcionar a " + h.RamConf + " MT/s";
                int pct = (int)Math.Round(100.0 * (h.RamRated - h.RamConf) / h.RamRated);
                if (Xmp.Locked(h.Board)) l.Add(new[] { "Memória", sit, "A motherboard " + h.Board + " não permite subir a memória acima da velocidade oficial do processador: é normal. Só com uma motherboard Z (ou Intel B560/H570 em diante) a memória chegaria aos " + h.RamRated + " MT/s.", "—" });
                else if (h.Form.StartsWith("SODIMM")) l.Add(new[] { "Memória", sit, "Nos portáteis o perfil XMP normalmente não existe na BIOS: é normal.", "—" });
                else l.Add(new[] { "Memória", sit, "Ativar o perfil XMP (Intel) ou EXPO/DOCP (AMD) na BIOS: a memória fica " + pct + "% mais rápida, sem custos. Faça o teste de memória a seguir." + BitLocker.BiosNote(), "Média" });
            }
            if (h.Ram > 0 && gb < 7.5) l.Add(new[] { "Memória", ramDesc, "Pouca memória para o Windows atual: passar para 16 GB (" + how + ").", "Alta" });
            else if (h.Ram > 0 && gb < 15) l.Add(new[] { "Memória", ramDesc, "16 GB tornam o PC mais fluido com browser e vários programas abertos (" + how + ").", "Média" });
            if (h.Mods == 1 && h.Slots >= 2) l.Add(new[] { "Memória", "Um só módulo: a memória trabalha em canal único", "Juntar um módulo igual ativa o dual channel: mais desempenho, sobretudo com gráfica integrada.", "Média" });
            if (h.Ram > 0 && gb >= 15 && !(h.Mods == 1 && h.Slots >= 2)) l.Add(new[] { "Memória", ramDesc, "Suficiente para uso normal.", "—" });
            if (h.SysMedia == 3) l.Add(new[] { "Disco", "O Windows está num disco mecânico (" + h.SysDisk + ")", "Trocar por um SSD: arranque e programas várias vezes mais rápidos. É o upgrade com mais efeito.", "Alta" });
            else if (h.SysMedia == 4 && h.SysBus == "SATA" && h.FreeM2.Count > 0) l.Add(new[] { "Disco", "SSD SATA (" + h.SysDisk + ")", "Há ranhura M.2 livre: um SSD NVMe é 3 a 6 vezes mais rápido que SATA.", "Baixa" });
            else if (h.SysDisk != "") l.Add(new[] { "Disco", (h.SysMedia == 4 ? "SSD " : "") + h.SysBus + " (" + h.SysDisk + ")", "Bom para uso normal.", "—" });
            foreach (var m in h.FreeM2) l.Add(new[] { "Ranhuras", "Ranhura M.2 livre: " + m + " (segundo a BIOS, confirmar)", "Dá para juntar um SSD NVMe para mais espaço, sem tirar o disco atual.", "Baixa" });
            try
            {
                var d = new DriveInfo(Environment.GetEnvironmentVariable("SystemDrive") ?? "C:");
                double pct = 100.0 * d.AvailableFreeSpace / d.TotalSize;
                if (pct < 15) l.Add(new[] { "Disco", "Pouco espaço livre no disco do Windows: " + Fmt.DiskBytes(d.AvailableFreeSpace) + " de " + Fmt.DiskBytes(d.TotalSize), "Limpar ficheiros ou passar para um disco maior: com pouco espaço o Windows fica lento e as atualizações falham.", pct < 7 ? "Alta" : "Média" });
            }
            catch { }
            var disk = tests.OfType<DiskTest>().FirstOrDefault();
            if (disk != null)
            {
                var we = disk.Health().FirstOrDefault(x => x[1] == "Desgaste" || x[1] == "Vida usada");
                double v; if (we != null && double.TryParse(new string(we[2].Where(c => char.IsDigit(c) || c == ',' || c == '.').ToArray()).Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) && v >= 80)
                    l.Add(new[] { "Disco", "SSD gasto: " + we[2] + " da vida útil usada", "Substituir o SSD antes que falhe e copiar os dados.", "Alta" });
            }
            var bt = tests.OfType<BatTest>().FirstOrDefault();
            if (bt != null && bt.Has && !double.IsNaN(bt.Health) && bt.Health < 80) l.Add(new[] { "Bateria", "Capacidade a " + bt.Health.ToString("0") + "% da original" + (bt.Cycles > 0 ? " (" + bt.Cycles.ToString("0") + " ciclos)" : ""), "Substituir a bateria" + (bt.Health < 60 ? ": a autonomia já é curta." : " quando a autonomia deixar de chegar."), bt.Health < 60 ? "Alta" : "Baixa" });
            var cpu = tests.OfType<CpuTest>().FirstOrDefault();
            if (cpu != null && cpu.Cool.Done && cpu.Cool.Score < 60) l.Add(new[] { "Arrefecimento", "Pontuação " + cpu.Cool.Score + "/100 (" + cpu.Cool.Grade + ")", "Limpeza interna e troca da pasta térmica" + (cpu.Cool.Advice == "" ? "." : ": " + cpu.Cool.Advice), cpu.Cool.Score < 40 ? "Alta" : "Média" });
            int build = 0;
            try { using (var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion")) int.TryParse("" + k.GetValue("CurrentBuild"), out build); } catch { }
            if (build > 0 && build < 22000)
            {
                var tpm = WinState.Rows.FirstOrDefault(x => x[1] == "TPM"); var sb = WinState.Rows.FirstOrDefault(x => x[1] == "Secure Boot");
                if (tpm != null && !tpm[2].StartsWith("ativo") && !tpm[2].StartsWith("desativado")) tpm = null;
                bool ok = tpm != null && tpm[2].Contains("2.0") && tpm[2].StartsWith("ativo");
                l.Add(new[] { "Windows", "Windows 10: sem atualizações de segurança desde 14/10/2025", "Atualizar para o Windows 11" + (tpm == null ? " (confirmar TPM 2.0 e processador compatível)." : ok ? " (TPM 2.0 ativo" + (sb != null && sb[2] == "ligado" ? ", Secure Boot ligado" : "") + "; confirmar o processador)." : " (o TPM 2.0 não está ativo: ativar na BIOS ou o PC pode não ser compatível).") + BitLocker.BiosNote(), "Média" });
            }
            return l;
        }
    }

    /// <summary>Página de garantia do fabricante, com o número de série copiado.</summary>
    public static class Warranty
    {
        public static void Open(IWin32Window owner)
        {
            string mk = ""; foreach (var c in Wmi.C("Win32_ComputerSystem", "Manufacturer")) mk = c.S("Manufacturer");
            string sn = History.Serial.Trim(), m = mk.ToLowerInvariant();
            if (sn == "") { Msg.Show(owner, "Este computador não tem número de série do fabricante na BIOS (\"" + mk + "\"). É normal em PCs montados à medida: a garantia é a de cada peça.", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            string url = null, name = mk;
            if (m.Contains("dell")) { url = "https://www.dell.com/support/home/pt-pt/product-support/servicetag/" + Uri.EscapeDataString(sn) + "/overview"; name = "Dell"; }
            else if (m.Contains("lenovo")) { url = "https://pcsupport.lenovo.com/pt/pt/warranty-lookup"; name = "Lenovo"; }
            else if (m.Contains("hp") || m.Contains("hewlett")) { url = "https://support.hp.com/pt-pt/check-warranty"; name = "HP"; }
            else if (m.Contains("asus")) { url = "https://www.asus.com/pt/support/warranty-status-inquiry/"; name = "ASUS"; }
            else if (m.Contains("acer")) { url = "https://www.acer.com/pt-pt/support/warranty"; name = "Acer"; }
            else if (m.Contains("micro-star") || m.Contains("msi")) { url = "https://www.msi.com/support"; name = "MSI"; }
            else if (m.Contains("microsoft")) { url = "https://mybusinessservice.surface.com/"; name = "Microsoft Surface"; }
            else if (m.Contains("samsung")) { url = "https://www.samsung.com/pt/support/warranty/"; name = "Samsung"; }
            else if (m.Contains("huawei")) { url = "https://consumer.huawei.com/pt/support/warranty-query/"; name = "Huawei"; }
            else if (m.Contains("apple")) { url = "https://checkcoverage.apple.com/"; name = "Apple"; }
            else if (m.Contains("toshiba") || m.Contains("dynabook")) { url = "https://support.dynabook.com/support/warranty"; name = "Dynabook (Toshiba)"; }
            else if (m.Contains("medion")) { url = "https://www.medion.com/pt/"; name = "Medion"; }
            try { Clipboard.SetText(sn); } catch { }
            Log.Add("INFO", "Garantia", name + " · n.º de série " + sn);
            if (url == null) { Msg.Show(owner, "Não conheço a página de garantia de \"" + mk + "\".\n\nO número de série " + sn + " foi copiado: cole-o (Ctrl+V) no site do fabricante.", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            App.Open(url);
            Msg.Show(owner, "Abri a página de garantia da " + name + ".\n\nNúmero de série: " + sn + "\nJá está copiado" + (url.Contains(Uri.EscapeDataString(sn)) ? " (e já vai na ligação)." : ": cole-o (Ctrl+V) no campo do número de série."), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    /// <summary>Relatório em PDF pelo motor do Edge (ou Chrome) em modo invisível.</summary>
    public static class Pdf
    {
        public static bool On { get { return Settings.Get("rel.pdf", "1") == "1"; } }

        public static string Browser()
        {
            foreach (var n in new[] { "msedge.exe", "chrome.exe" })
                foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
                    try { using (var k = hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + n)) { var p = k == null ? null : k.GetValue("") as string; if (p != null && File.Exists(p.Trim('"'))) return p.Trim('"'); } } catch { }
            foreach (var p in new[] { @"%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe", @"%ProgramFiles%\Microsoft\Edge\Application\msedge.exe", @"%ProgramFiles%\Google\Chrome\Application\chrome.exe" })
            { var f = Environment.ExpandEnvironmentVariables(p); if (File.Exists(f)) return f; }
            return null;
        }

        /// <summary>Cria o PDF ao lado do HTML e devolve o caminho (null se não houver browser). Demora alguns segundos: chamar fora da janela.</summary>
        public static string Make(string html)
        {
            var exe = Browser();
            if (exe == null) { Log.Add("AVISO", "PDF", "Sem Edge nem Chrome: o PDF não foi criado."); return null; }
            var pdf = Path.ChangeExtension(html, ".pdf");
            var ud = Path.Combine(Path.GetTempPath(), "ep-pdf-" + Guid.NewGuid().ToString("N"));
            try
            {
                if (File.Exists(pdf)) File.Delete(pdf);
                var a = "--headless=new --disable-gpu --no-first-run --no-default-browser-check --disable-extensions --disable-sync --user-data-dir=\"" + ud + "\" --no-pdf-header-footer --print-to-pdf-no-header --print-to-pdf=\"" + pdf + "\" \"" + new Uri(html).AbsoluteUri + "\"";
                using (var p = Process.Start(new ProcessStartInfo(exe, a) { UseShellExecute = false, CreateNoWindow = true }))
                    if (!p.WaitForExit(90000)) { try { p.Kill(); } catch { } }
                for (int i = 0; i < 20 && !(File.Exists(pdf) && new FileInfo(pdf).Length > 0); i++) Thread.Sleep(250);
                if (!File.Exists(pdf) || new FileInfo(pdf).Length == 0) { Log.Add("AVISO", "PDF", "O browser não criou o PDF."); return null; }
                Log.Add("INFO", "PDF", "Guardado em " + pdf);
                return pdf;
            }
            catch (Exception e) { Log.Add("AVISO", "PDF", e.Message); return null; }
            finally { for (int i = 0; i < 10; i++) { try { if (Directory.Exists(ud)) Directory.Delete(ud, true); break; } catch { Thread.Sleep(300); } } }
        }

        public static void Async(string html, Action<string> done = null)
        {
            ThreadPool.QueueUserWorkItem(_ => { var p = Make(html); if (done != null) try { done(p); } catch { } });
        }
    }

    /// <summary>Talão de receção: duas vias numa folha A4 (loja e cliente), com QR code.</summary>
    public static class Talao
    {
        static string H(string s) { return (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("\n", "<br>"); }

        public static string QrText()
        {
            string proc = Settings.Get("processo"), cli = Settings.Get("cliente"), sn = History.Serial, eq = SysInfo.Get("Equipamento");
            var tpl = Settings.Get("talao.qr").Trim();
            if (tpl != "") return tpl.Replace("{processo}", Uri.EscapeDataString(proc)).Replace("{serie}", Uri.EscapeDataString(sn)).Replace("{cliente}", Uri.EscapeDataString(cli));
            var b = new StringBuilder("EletroPix");
            if (proc != "") b.Append("\nProcesso: " + proc);
            if (cli != "") b.Append("\nCliente: " + cli);
            if (eq != "") b.Append("\nEquipamento: " + eq);
            if (sn != "") b.Append("\nN.º de série: " + sn);
            b.Append("\nEntrada: " + DateTime.Now.ToString("dd/MM/yyyy HH:mm"));
            return b.ToString();
        }

        public static string Make()
        {
            string proc = Settings.Get("processo"), cli = Settings.Get("cliente");
            var logo = Embedded.Bytes("logo-eletropix.png");
            var svg = Qr.Svg(QrText());
            var rows = new List<string[]>();
            Action<string, string> R = (k, v) => { if (!string.IsNullOrWhiteSpace(v)) rows.Add(new[] { k, v }); };
            R("Cliente", cli); R("Contacto", Settings.Get("contacto")); R("Equipamento", SysInfo.Get("Equipamento")); R("N.º de série", History.Serial);
            R("Processador", SysInfo.Get("Processador")); R("Avaria indicada", Settings.Get("avaria")); R("Observações", Settings.Get("notas"));
            var tab = string.Join("", rows.Select(r => "<tr><td>" + H(r[0]) + "</td><td>" + H(r[1]) + "</td></tr>").ToArray());
            Func<string, string> Via = v =>
                "<section class=\"via\"><div class=\"hd\">" + (logo == null ? "" : "<img alt=\"EletroPix\" src=\"data:image/png;base64," + Convert.ToBase64String(logo) + "\">")
                + "<div class=\"t\"><h1>Talão de receção</h1><div class=\"sub\">" + v + "</div></div><div class=\"rt\">" + (proc == "" ? "" : "Processo<br><b class=\"pn\">" + H(proc) + "</b><br>") + "<b>" + DateTime.Now.ToString("dd/MM/yyyy HH:mm") + "</b></div></div>"
                + "<div class=\"bd\"><div class=\"cols\"><table>" + tab + "</table><div class=\"qr\">" + svg + "<span>" + (proc == "" ? "Equipamento" : "Processo " + H(proc)) + "</span></div></div>"
                + "<div class=\"acc\"><b>Entregue com:</b> <span>☐ Carregador</span><span>☐ Bateria</span><span>☐ Mala ou capa</span><span>☐ Cabos</span><span>☐ Outros: ____________________</span></div>"
                + "<div class=\"acc\"><b>Estado à entrada:</b> <span>☐ Sem danos visíveis</span><span>☐ Riscos</span><span>☐ Ecrã partido</span><span>☐ Liga</span><span>☐ Não liga</span></div>"
                + "<p class=\"n\">Apresente este talão para levantar o equipamento.</p><div class=\"s\"><div>Cliente</div><div>Técnico</div></div></div>"
                + "<div class=\"ft\"><i></i>EletroPix.pt</div></section>";
            var b = new StringBuilder();
            b.Append("<!DOCTYPE html><html lang=\"pt-PT\"><head><meta charset=\"utf-8\"><title>Talão de receção" + (proc == "" ? "" : " — " + H(proc)) + "</title><!-- " + App.Name + " " + App.Version + " · Desenvolvido por eletropix.pt -->");
            b.Append("<style>@page{size:A4;margin:8mm}*{box-sizing:border-box}body{font:10pt/1.4 'Segoe UI',Arial,sans-serif;color:#15181b;background:#eef2f5;margin:0;padding:18px 10px}"
                + ".via{max-width:194mm;height:136mm;margin:0 auto;background:#fff;border:1px solid #c3ccd4;border-radius:10px;overflow:hidden;display:flex;flex-direction:column}"
                + ".hd{background:#0b1117;color:#eef2f5;display:flex;align-items:center;gap:16px;padding:10px 18px;border-bottom:4px solid #f5c02e}.hd img{height:46px}.hd .t{flex:1}.hd h1{font-size:16pt;font-weight:600;margin:0}.hd .sub{color:#8d98a3;font-size:9pt}.hd .rt{text-align:right;font-size:9pt;color:#8d98a3}.hd .rt b{color:#eef2f5}.hd .pn{font-size:15pt;color:#f5c02e}"
                + ".bd{padding:8px 18px;flex:1;display:flex;flex-direction:column}.cols{display:flex;gap:16px;align-items:flex-start}.cols table{flex:1;border-collapse:collapse;font-size:9.5pt}td{border-bottom:1px solid #e3e8ec;padding:4px 8px 4px 0;vertical-align:top;overflow-wrap:anywhere}td:first-child{color:#59626b;width:28%}"
                + ".qr{width:34mm;text-align:center;font-size:8pt;color:#59626b}.qr svg{width:34mm;height:34mm;display:block}"
                + ".acc{margin-top:7px;font-size:9pt}.acc span{margin-left:12px;white-space:nowrap}.n{font-size:8.5pt;color:#59626b;margin:8px 0 0}.s{display:flex;gap:40px;margin-top:auto;padding-top:22px;font-size:9pt;color:#59626b}.s div{flex:1;border-top:1px solid #8d98a3;padding-top:4px}"
                + ".ft{display:flex;justify-content:center;align-items:center;gap:7px;padding:6px;border-top:1px solid #c3ccd4;font-size:8.5pt;color:#ff8a00;font-weight:700}.ft i{width:7px;height:7px;border-radius:50%;background:#ff2414}"
                + ".cut{max-width:194mm;margin:10px auto;border-top:1.5px dashed #8d98a3;text-align:center;line-height:0}.cut span{background:#eef2f5;padding:0 8px;color:#8d98a3;font-size:11pt}"
                + ".bar{max-width:194mm;margin:0 auto 10px;display:flex;justify-content:flex-end}button{font:600 10pt 'Segoe UI',Arial;padding:9px 18px;border-radius:6px;border:1px solid #f5c02e;background:#f5c02e;color:#0b1117;cursor:pointer}"
                + "@media print{.bar{display:none}body{background:#fff;padding:0}.cut span{background:#fff}*{print-color-adjust:exact;-webkit-print-color-adjust:exact}}</style></head><body>");
            b.Append("<div class=\"bar\"><button onclick=\"print()\">Imprimir</button></div>" + Via("Via da loja") + "<div class=\"cut\"><span>✂</span></div>" + Via("Via do cliente") + "</body></html>");
            var dir = Path.Combine(App.Docs, "Talões"); Directory.CreateDirectory(dir);
            var safe = new string((proc == "" ? "" : proc + "_").Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_').ToArray());
            var f = Path.Combine(dir, "Talao_" + safe + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".html");
            File.WriteAllText(f, Lang.Html(b.ToString()), new UTF8Encoding(true));
            Log.Add("INFO", "Talão", "Guardado em " + f);
            return f;
        }
    }

    /// <summary>Gerador de QR code (modo byte, correção M, versões 1 a 20), segundo a norma ISO/IEC 18004.</summary>
    public static class Qr
    {
        static readonly int[] EccM = { -1, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26 };
        static readonly int[] BlkM = { -1, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16 };

        static int RawModules(int v) { int r = (16 * v + 128) * v + 64; if (v >= 2) { int na = v / 7 + 2; r -= (25 * na - 10) * na - 55; if (v >= 7) r -= 36; } return r; }
        static int DataCw(int v) { return RawModules(v) / 8 - EccM[v] * BlkM[v]; }

        public static bool[,] Encode(string text) { int m; return Encode(Encoding.UTF8.GetBytes(text), out m); }

        public static bool[,] Encode(byte[] data, out int maskUsed)
        {
            int ver = 0;
            for (int v = 1; v <= 20; v++) { int bits = 4 + (v < 10 ? 8 : 16) + data.Length * 8; if (bits <= DataCw(v) * 8) { ver = v; break; } }
            if (ver == 0) throw new ArgumentException("texto demasiado longo para o QR");
            var bb = new List<bool>();
            Action<int, int> Put = (val, n) => { for (int i = n - 1; i >= 0; i--) bb.Add(((val >> i) & 1) != 0); };
            Put(4, 4); Put(data.Length, ver < 10 ? 8 : 16); foreach (var b in data) Put(b, 8);
            int cap = DataCw(ver) * 8;
            Put(0, Math.Min(4, cap - bb.Count)); while (bb.Count % 8 != 0) bb.Add(false);
            for (int p = 0xEC; bb.Count < cap; p ^= 0xEC ^ 0x11) Put(p, 8);
            var dc = new byte[bb.Count / 8]; for (int i = 0; i < bb.Count; i++) if (bb[i]) dc[i >> 3] |= (byte)(0x80 >> (i & 7));
            var all = AddEcc(dc, ver);
            int size = ver * 4 + 17;
            var mod = new bool[size, size]; var fn = new bool[size, size];
            Func<int, int, bool, int> Set = (x, y, d) => { mod[y, x] = d; fn[y, x] = true; return 0; };
            for (int i = 0; i < size; i++) { Set(6, i, i % 2 == 0); Set(i, 6, i % 2 == 0); }
            foreach (var c in new[] { new[] { 3, 3 }, new[] { size - 4, 3 }, new[] { 3, size - 4 } })
                for (int dy = -4; dy <= 4; dy++) for (int dx = -4; dx <= 4; dx++)
                    { int x = c[0] + dx, y = c[1] + dy; if (x < 0 || y < 0 || x >= size || y >= size) continue; int d = Math.Max(Math.Abs(dx), Math.Abs(dy)); Set(x, y, d != 2 && d != 4); }
            var al = Align(ver);
            for (int i = 0; i < al.Length; i++) for (int j = 0; j < al.Length; j++)
                {
                    if (i == 0 && j == 0 || i == 0 && j == al.Length - 1 || i == al.Length - 1 && j == 0) continue;
                    for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++) Set(al[i] + dx, al[j] + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
                }
            Format(mod, fn, size, 0, true);
            if (ver >= 7)
            {
                int rem = ver; for (int i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
                long bits = (long)ver << 12 | (long)rem;
                for (int i = 0; i < 18; i++) { bool b = ((bits >> i) & 1) != 0; int a = size - 11 + i % 3, c = i / 3; Set(a, c, b); Set(c, a, b); }
            }
            int bi = 0;
            for (int right = size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int vert = 0; vert < size; vert++)
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j; bool up = ((right + 1) & 2) == 0; int y = up ? size - 1 - vert : vert;
                        if (!fn[y, x] && bi < all.Length * 8) { mod[y, x] = ((all[bi >> 3] >> (7 - (bi & 7))) & 1) != 0; bi++; }
                    }
            }
            int best = 0; long bestPen = long.MaxValue;
            for (int m = 0; m < 8; m++)
            {
                Mask(mod, fn, size, m); Format(mod, fn, size, m, false);
                long p = Penalty(mod, size);
                if (p < bestPen) { bestPen = p; best = m; }
                Mask(mod, fn, size, m);
            }
            Mask(mod, fn, size, best); Format(mod, fn, size, best, false);
            maskUsed = best;
            return mod;
        }

        static int[] Align(int v)
        {
            if (v == 1) return new int[0];
            int n = v / 7 + 2, step = (v * 4 + n * 2 + 1) / (n * 2 - 2) * 2;
            var r = new int[n]; r[0] = 6;
            for (int i = n - 1, pos = v * 4 + 10; i >= 1; i--, pos -= step) r[i] = pos;
            return r;
        }

        static void Format(bool[,] mod, bool[,] fn, int size, int mask, bool mark)
        {
            int data = (0 << 3) | mask;   // M = 00
            int rem = data; for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
            int bits = (data << 10 | rem) ^ 0x5412;
            Action<int, int, bool> S = (x, y, d) => { mod[y, x] = d; if (mark) fn[y, x] = true; };
            Func<int, bool> B = i => ((bits >> i) & 1) != 0;
            for (int i = 0; i <= 5; i++) S(8, i, B(i));
            S(8, 7, B(6)); S(8, 8, B(7)); S(7, 8, B(8));
            for (int i = 9; i < 15; i++) S(14 - i, 8, B(i));
            for (int i = 0; i < 8; i++) S(size - 1 - i, 8, B(i));
            for (int i = 8; i < 15; i++) S(8, size - 15 + i, B(i));
            S(8, size - 8, true);
        }

        static void Mask(bool[,] mod, bool[,] fn, int size, int m)
        {
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
                {
                    if (fn[y, x]) continue;
                    bool inv;
                    switch (m)
                    {
                        case 0: inv = (x + y) % 2 == 0; break;
                        case 1: inv = y % 2 == 0; break;
                        case 2: inv = x % 3 == 0; break;
                        case 3: inv = (x + y) % 3 == 0; break;
                        case 4: inv = (x / 3 + y / 2) % 2 == 0; break;
                        case 5: inv = x * y % 2 + x * y % 3 == 0; break;
                        case 6: inv = (x * y % 2 + x * y % 3) % 2 == 0; break;
                        default: inv = ((x + y) % 2 + x * y % 3) % 2 == 0; break;
                    }
                    if (inv) mod[y, x] = !mod[y, x];
                }
        }

        static long Penalty(bool[,] m, int n)
        {
            long p = 0;
            for (int pass = 0; pass < 2; pass++)
                for (int a = 0; a < n; a++)
                {
                    int run = 1;
                    for (int b = 1; b <= n; b++)
                    {
                        bool same = b < n && (pass == 0 ? m[a, b] == m[a, b - 1] : m[b, a] == m[b - 1, a]);
                        if (same) run++; else { if (run >= 5) p += 3 + run - 5; run = 1; }
                    }
                    for (int b = 0; b + 7 <= n; b++)
                    {
                        Func<int, bool> G = i => i < 0 || i >= n ? false : pass == 0 ? m[a, i] : m[i, a];
                        if (G(b) && !G(b + 1) && G(b + 2) && G(b + 3) && G(b + 4) && !G(b + 5) && G(b + 6))
                        {
                            bool before = !G(b - 1) && !G(b - 2) && !G(b - 3) && !G(b - 4), after = !G(b + 7) && !G(b + 8) && !G(b + 9) && !G(b + 10);
                            if (before || after) p += 40;
                        }
                    }
                }
            for (int y = 0; y < n - 1; y++) for (int x = 0; x < n - 1; x++) { bool c = m[y, x]; if (c == m[y, x + 1] && c == m[y + 1, x] && c == m[y + 1, x + 1]) p += 3; }
            int dark = 0; for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) if (m[y, x]) dark++;
            int total = n * n, k = (Math.Abs(dark * 20 - total * 10) + total - 1) / total - 1;
            p += Math.Max(0, k) * 10;
            return p;
        }

        static byte[] AddEcc(byte[] data, int ver)
        {
            int nb = BlkM[ver], ecl = EccM[ver], raw = RawModules(ver) / 8, nShort = nb - raw % nb, shortLen = raw / nb;
            var gen = Divisor(ecl);
            var blocks = new List<byte[]>();
            for (int i = 0, k = 0; i < nb; i++)
            {
                int dl = shortLen - ecl + (i < nShort ? 0 : 1);
                var dat = new byte[dl]; Array.Copy(data, k, dat, 0, dl); k += dl;
                var ecc = Remainder(dat, gen);
                var blk = new byte[shortLen + 1];
                Array.Copy(dat, 0, blk, 0, dl); Array.Copy(ecc, 0, blk, blk.Length - ecl, ecl);
                blocks.Add(blk);
            }
            var r = new List<byte>();
            for (int i = 0; i < shortLen + 1; i++)
                for (int j = 0; j < nb; j++)
                    if (i != shortLen - ecl || j >= nShort) r.Add(blocks[j][i]);
            return r.ToArray();
        }

        static int Mul(int x, int y) { int z = 0; for (int i = 7; i >= 0; i--) { z = (z << 1) ^ ((z >> 7) * 0x11D); z ^= ((y >> i) & 1) * x; } return z & 0xFF; }
        static byte[] Divisor(int deg)
        {
            var r = new byte[deg]; r[deg - 1] = 1; int root = 1;
            for (int i = 0; i < deg; i++)
            {
                for (int j = 0; j < deg; j++) { r[j] = (byte)Mul(r[j], root); if (j + 1 < deg) r[j] ^= r[j + 1]; }
                root = Mul(root, 0x02);
            }
            return r;
        }
        static byte[] Remainder(byte[] data, byte[] div)
        {
            var r = new byte[div.Length];
            foreach (var b in data)
            {
                int f = b ^ r[0];
                Array.Copy(r, 1, r, 0, r.Length - 1); r[r.Length - 1] = 0;
                for (int i = 0; i < r.Length; i++) r[i] ^= (byte)Mul(div[i], f);
            }
            return r;
        }

        /// <summary>SVG com margem de 4 módulos.</summary>
        public static string Svg(string text)
        {
            var m = Encode(text); int n = m.GetLength(0), q = 4;
            var b = new StringBuilder("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 " + (n + 2 * q) + " " + (n + 2 * q) + "\" shape-rendering=\"crispEdges\"><rect width=\"100%\" height=\"100%\" fill=\"#fff\"/><path fill=\"#000\" d=\"");
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) if (m[y, x]) b.Append("M" + (x + q) + "," + (y + q) + "h1v1h-1z");
            return b.Append("\"/></svg>").ToString();
        }
    }

    /// <summary>Velocidade nominal (XMP/EXPO) pelo código do módulo, que o Windows não dá (só a velocidade base JEDEC).</summary>
    public static class Xmp
    {
        static readonly string[] Pat = {
            @"^KHX(\d{4})C", @"^KF[45](\d{2})C",                                 // Kingston HyperX / Fury (KF432 = DDR4 3200, KF560 = DDR5 6000)
            @"M\d[A-Z](\d{4})C\d{2}",                                          // Corsair CMK16GX4M2B3200C16
            @"^F[345]-(\d{4})[A-Z]",                                           // G.Skill F4-3200C16
            @"^BL[S]?\d+G(\d{2})C",                                            // Crucial Ballistix BL8G32C16 (×100)
            @"G(\d{4})HC\d",                                                   // TeamGroup T-Force TLZGD416G3200HC16
            @"^PV[SBE]?\d+G(\d{3})C",                                          // Patriot Viper PVS416G320C6 (×10)
            @"^AX[45]U(\d{4})",                                                // ADATA XPG AX4U320016G16
        };
        public static int Rated(string part)
        {
            part = (part ?? "").Trim().ToUpperInvariant();
            foreach (var p in Pat)
            {
                var m = System.Text.RegularExpressions.Regex.Match(part, p); if (!m.Success) continue;
                int v = int.Parse(m.Groups[1].Value); if (v < 100) v *= 100; else if (v < 1000) v *= 10;
                if (v >= 1600 && v <= 9000) return v;
            }
            return 0;
        }
        /// <summary>Chipsets Intel B/H até à 10.ª geração: a memória fica na velocidade oficial do processador.</summary>
        public static bool Locked(string board)
        {
            return System.Text.RegularExpressions.Regex.IsMatch(board ?? "", @"\b[BH](1[15]0|170|250|270|310|360|365|370|410|460|470)(?!\d)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }
    }
}
