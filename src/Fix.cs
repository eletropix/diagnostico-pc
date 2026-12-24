// Reparações rápidas: diagnóstico e reposição da rede, impressoras (fila presa, página de teste) e compatibilidade com o Windows 11.
// Desenvolvido por eletropix.pt
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace HardTest
{
    // ======================================================================= rede
    public static class NetFix
    {
        public static readonly List<string[]> Steps = new List<string[]>();   // passo, estado, detalhe
        public static readonly List<string[]> Adapters = new List<string[]>();
        public static volatile bool Busy; public static string Verdict = "", Done = "";
        public static int Ver;

        static void S(string a, string st, string d) { lock (Steps) Steps.Add(new[] { a, st, d }); Ver++; }

        public static void Diagnose()
        {
            if (Busy) return; Busy = true;
            lock (Steps) { Steps.Clear(); Adapters.Clear(); } Verdict = ""; Ver++;
            try
            {
                var up = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.NetworkInterfaceType != NetworkInterfaceType.Tunnel && !n.Description.ToLowerInvariant().Contains("virtual") && !n.Description.ToLowerInvariant().Contains("hyper-v")).ToList();
                foreach (var n in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.NetworkInterfaceType == NetworkInterfaceType.Ethernet || n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 || n.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet))
                {
                    var ip = n.GetIPProperties();
                    var v4 = ip.UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork).Select(a => a.Address.ToString()).ToArray();
                    var gw = ip.GatewayAddresses.Where(g => g.Address.AddressFamily == AddressFamily.InterNetwork).Select(g => g.Address.ToString()).ToArray();
                    var dns = ip.DnsAddresses.Where(g => g.AddressFamily == AddressFamily.InterNetwork).Select(g => g.ToString()).ToArray();
                    lock (Steps) Adapters.Add(new[] { n.Name + " · " + n.Description, n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "Wi-Fi" : "Cabo", n.OperationalStatus == OperationalStatus.Up ? "Ligado" + (n.Speed > 0 ? " · " + (n.Speed >= 1000000000 ? (n.Speed / 1e9).ToString("0.#", App.Pt) + " Gb/s" : (n.Speed / 1e6).ToString("0", App.Pt) + " Mb/s") : "") : "Desligado", string.Join(", ", v4), string.Join(", ", gw), string.Join(", ", dns) });
                }
                Ver++;
                if (up.Count == 0) { S("Adaptador de rede", "Falhou", "nenhum adaptador ligado: cabo desligado, Wi-Fi desligado ou sem driver"); Verdict = "Sem ligação física: ligue o cabo ou o Wi-Fi (veja também a página Drivers)."; return; }
                S("Adaptador de rede", "Passou", string.Join("; ", up.Select(n => n.Name).ToArray()));
                var ips = up.SelectMany(n => n.GetIPProperties().UnicastAddresses).Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork).Select(a => a.Address.ToString()).ToList();
                var gws = up.SelectMany(n => n.GetIPProperties().GatewayAddresses).Where(g => g.Address.AddressFamily == AddressFamily.InterNetwork && g.Address.ToString() != "0.0.0.0").Select(g => g.Address).ToList();
                if (ips.Count == 0 || ips.All(a => a.StartsWith("169.254."))) { S("Endereço IP", "Falhou", ips.Count == 0 ? "sem endereço" : ips[0] + ": o router não respondeu (DHCP)"); Verdict = "O PC não recebeu endereço do router: reinicie o router, confirme o cabo ou a palavra-passe do Wi-Fi, ou use Repor rede."; return; }
                S("Endereço IP", "Passou", string.Join(", ", ips.Where(a => !a.StartsWith("169.254.")).ToArray()));
                bool gwOk = false;
                if (gws.Count == 0) S("Router", "Falhou", "sem gateway configurado");
                else using (var p = new Ping()) foreach (var g in gws) { try { var r = p.Send(g, 1500); if (r.Status == IPStatus.Success) { gwOk = true; S("Router", "Passou", g + " responde em " + r.RoundtripTime + " ms"); break; } } catch { } }
                if (gws.Count > 0 && !gwOk) S("Router", "Aviso", gws[0] + " não responde ao ping (alguns routers não respondem)");
                bool netOk = false;
                using (var p = new Ping()) foreach (var a in new[] { "1.1.1.1", "8.8.8.8" }) { try { var r = p.Send(a, 2000); if (r.Status == IPStatus.Success) { netOk = true; S("Internet (por IP)", "Passou", a + " responde em " + r.RoundtripTime + " ms"); break; } } catch { } }
                if (!netOk) S("Internet (por IP)", "Falhou", "sem resposta de servidores na internet");
                bool dnsOk = false;
                try { var h = Dns.GetHostAddresses("www.msftconnecttest.com"); dnsOk = h.Length > 0; S("DNS (nomes)", dnsOk ? "Passou" : "Falhou", dnsOk ? "www.msftconnecttest.com → " + h[0] : "sem resposta"); }
                catch (Exception e) { S("DNS (nomes)", "Falhou", e.Message); }
                bool webOk = false;
                try
                {
                    var rq = (HttpWebRequest)WebRequest.Create("http://www.msftconnecttest.com/connecttest.txt"); rq.Timeout = 6000; rq.UserAgent = App.Name;
                    using (var rs = rq.GetResponse()) using (var sr = new StreamReader(rs.GetResponseStream())) { var t = sr.ReadToEnd(); webOk = t.StartsWith("Microsoft Connect Test"); S("Páginas web", webOk ? "Passou" : "Aviso", webOk ? "o teste de ligação do Windows responde" : "resposta diferente: rede com página de login (hotel, café) ou proxy"); }
                }
                catch (Exception e) { S("Páginas web", "Falhou", e.Message); }
                var px = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings");
                bool pOn = px != null && Convert.ToInt32(px.GetValue("ProxyEnable", 0)) == 1;
                S("Proxy", pOn ? "Aviso" : "Passou", pOn ? "proxy ligado: " + px.GetValue("ProxyServer") + " (se o cliente não o configurou, pode ser malware)" : "sem proxy");
                try
                {
                    var hf = Path.Combine(Environment.SystemDirectory, @"drivers\etc\hosts");
                    var ent = File.ReadAllLines(hf).Select(x => x.Trim()).Where(x => x != "" && !x.StartsWith("#")).ToList();
                    S("Ficheiro hosts", ent.Count == 0 ? "Passou" : "Aviso", ent.Count == 0 ? "sem entradas" : ent.Count + " entrada(s), por exemplo " + ent[0] + " (bloqueadores de publicidade ou malware usam este ficheiro)");
                }
                catch { }
                Verdict = !netOk && gwOk ? "O router responde mas não há internet: problema do router ou do operador." : !netOk ? "Sem internet: confirme o router; se outros aparelhos têm internet, use Repor rede." : !dnsOk ? "Há internet mas os nomes não resolvem (DNS): use Repor rede ou mude o DNS." : !webOk ? "As páginas web falham: veja o proxy, o antivírus ou a rede com página de login." : pOn ? "A rede funciona, mas há um proxy ligado: confirme se é do cliente." : "A rede está a funcionar.";
            }
            catch (Exception e) { S("Erro", "Falhou", e.Message); }
            finally { Busy = false; Ver++; }
        }

        /// <summary>Repõe Winsock, TCP/IP e DNS e pede novo endereço ao router (precisa de administrador; reiniciar no fim).</summary>
        public static string Reset(Action<string> prog)
        {
            if (Busy) return ""; Busy = true;
            try
            {
                var o = new StringBuilder(); int bad = 0;
                foreach (var c in new[] { new[] { "netsh.exe", "winsock reset" }, new[] { "netsh.exe", "int ip reset" }, new[] { "ipconfig.exe", "/flushdns" }, new[] { "ipconfig.exe", "/release" }, new[] { "ipconfig.exe", "/renew" } })
                {
                    prog("A correr " + c[0].Replace(".exe", "") + " " + c[1] + "…");
                    int ec = Drivers.Run(c[0], c[1], s => o.AppendLine(s));
                    if (ec != 0 && c[1] != "/release" && c[1] != "/renew") bad++;
                }
                Log.Add("INFO", "Rede", "Repor rede: " + o.ToString().Replace("\r", "").Replace("\n", " ").Trim());
                if (o.ToString().ToLowerInvariant().Contains("administr") || o.ToString().Contains("740")) return "Repor rede precisa de administrador.";
                Done = "Rede reposta (Winsock, TCP/IP e DNS)";
                return (bad == 0 ? "Rede reposta. " : "Alguns comandos deram erro (veja o Log). ") + "Reinicie o PC para concluir.";
            }
            catch (Exception e) { return "Não foi possível: " + e.Message; }
            finally { Busy = false; Ver++; }
        }
    }

    // ======================================================================= impressoras
    public static class Printers
    {
        public static string Done = "";
        static readonly string[] Err = { "desconhecido", "outro", "", "pouco papel", "sem papel", "pouco toner", "sem toner", "porta aberta", "papel encravado", "offline", "precisa de assistência", "bandeja cheia" };

        /// <summary>Nome, estado, predefinida, trabalhos na fila, porta, driver.</summary>
        public static List<string[]> List()
        {
            var jobs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); var stuck = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var j in Wmi.C("Win32_PrintJob", "Name,JobStatus,Status"))
            {
                var n = j.S("Name"); int i = n.LastIndexOf(','); if (i > 0) n = n.Substring(0, i);
                int c; jobs.TryGetValue(n, out c); jobs[n] = c + 1;
                var st = (j.S("JobStatus") + " " + j.S("Status")).ToLowerInvariant(); if (st.Contains("error") || st.Contains("erro") || st.Contains("blocked")) stuck.Add(n);
            }
            var l = new List<string[]>();
            foreach (var p in Wmi.C("Win32_Printer", "Name,Default,WorkOffline,PrinterStatus,DetectedErrorState,PortName,DriverName,Network"))
            {
                var n = p.S("Name"); int ps = (int)(double.IsNaN(p.N("PrinterStatus")) ? 0 : p.N("PrinterStatus")), de = (int)(double.IsNaN(p.N("DetectedErrorState")) ? 0 : p.N("DetectedErrorState"));
                bool off = p.S("WorkOffline") == "True" || ps == 7 || de == 9;
                int jn; jobs.TryGetValue(n, out jn);
                string st = off ? "Offline" : de > 2 && de < Err.Length ? "Erro: " + Err[de] : ps == 4 ? "A imprimir" : ps == 5 ? "A aquecer" : "Pronta";
                if (stuck.Contains(n)) st = "Fila com erro";
                l.Add(new[] { n, st, p.S("Default") == "True" ? "Sim" : "", jn == 0 ? "—" : jn.ToString(), p.S("PortName"), p.S("DriverName") });
            }
            return l.OrderByDescending(x => x[2]).ThenBy(x => x[0]).ToList();
        }

        /// <summary>Para o spooler, apaga os trabalhos presos e volta a arrancar (precisa de administrador).</summary>
        public static string Unblock()
        {
            try
            {
                var o = new StringBuilder();
                Drivers.Run("net.exe", "stop spooler /y", s => o.AppendLine(s));
                int n = 0; var d = Path.Combine(Environment.SystemDirectory, @"spool\PRINTERS");
                try { foreach (var f in Directory.GetFiles(d)) try { File.Delete(f); n++; } catch { } } catch (UnauthorizedAccessException) { }
                int ec = Drivers.Run("net.exe", "start spooler", s => o.AppendLine(s));
                Log.Add("INFO", "Impressoras", "Fila desbloqueada: " + n + " ficheiro(s) apagado(s) · " + o.ToString().Replace("\r", "").Replace("\n", " ").Trim());
                var t = o.ToString().ToLowerInvariant();
                if (t.Contains("acesso") || t.Contains("access") || t.Contains("administr")) return "Desbloquear a fila precisa de administrador.";
                Done = "Fila de impressão desbloqueada";
                return "Fila de impressão desbloqueada: " + n + " trabalho(s) preso(s) apagado(s); o serviço de impressão foi reiniciado.";
            }
            catch (Exception e) { return "Não foi possível: " + e.Message; }
        }

        static ManagementObject Obj(string name) { return new ManagementObject("Win32_Printer.DeviceID='" + name.Replace("\\", "\\\\").Replace("'", "\\'") + "'"); }
        public static string TestPage(string name) { try { using (var m = Obj(name)) { var r = m.InvokeMethod("PrintTestPage", null); return Convert.ToInt32(r) == 0 ? "Página de teste enviada para " + name + "." : "A impressora recusou a página de teste (código " + r + ")."; } } catch (Exception e) { return "Não foi possível: " + e.Message; } }
        public static string SetDefault(string name) { try { using (var m = Obj(name)) { var r = m.InvokeMethod("SetDefaultPrinter", null); return Convert.ToInt32(r) == 0 ? name + " é agora a impressora predefinida." : "Não foi possível (código " + r + ")."; } } catch (Exception e) { return "Não foi possível: " + e.Message; } }
    }

    /// <summary>Página "Rede e impressoras".</summary>
    public class FixPage : Page
    {
        readonly Note nt = new Note { Visible = true };
        readonly BoxP net = new BoxP("Rede"), prn = new BoxP("Impressoras");
        readonly Grid gs = new Grid(), ga = new Grid(), gp = new Grid();
        readonly Btn diag, reset, unblock, test, def, refresh, settings, stab, go, back;
        readonly Combo dur = new Combo { Width = UI.S(110) };
        readonly Chart c1 = new Chart("Router", " ms", UI.Grn), c2 = new Chart("Internet", " ms", UI.Acc);
        bool mon; int mver = -1, cpts;
        int ver = -1; List<string[]> pl = new List<string[]>(); bool started;

        public FixPage()
        {
            Key = "fix"; Title = "Rede e impressoras"; Icon = "net";
            diag = new Btn("Diagnosticar rede", (o, e) => Diag()).Primary();
            reset = new Btn("Repor rede", (o, e) => Reset());
            unblock = new Btn("Desbloquear fila", (o, e) => Unblock());
            test = new Btn("Página de teste", (o, e) => { var n = SelP(); if (n != null) Say(Printers.TestPage(n)); });
            def = new Btn("Predefinir", (o, e) => { var n = SelP(); if (n != null) { Say(Printers.SetDefault(n)); LoadP(); } });
            refresh = new Btn("Atualizar", (o, e) => LoadP());
            settings = new Btn("Impressoras do Windows", (o, e) => App.Open("ms-settings:printers"));
            stab = new Btn("Teste de estabilidade", (o, e) => { mon = true; Mode(); });
            back = new Btn("Diagnóstico", (o, e) => { mon = false; Mode(); });
            go = new Btn("Iniciar teste", (o, e) => { if (NetMon.Busy) NetMon.Stop(); else { NetMon.Start(new[] { 5, 10, 30, 60 }[Math.Max(0, dur.SelectedIndex)]); cpts = 0; c1.Clear(); c2.Clear(); } }).Primary();
            dur.Items.AddRange(new object[] { "5 minutos", "10 minutos", "30 minutos", "60 minutos" }); dur.SelectedIndex = 1;
            foreach (var b in new[] { diag, reset, stab, back, go }) net.Controls.Add(b);
            net.Controls.Add(dur); net.Controls.Add(c1); net.Controls.Add(c2);
            foreach (var b in new[] { unblock, test, def, refresh, settings }) prn.Controls.Add(b);
            net.Controls.Add(gs); net.Controls.Add(ga); prn.Controls.Add(gp);
            Controls.AddRange(new Control[] { nt, net, prn });
            nt.Text = "Diagnosticar rede segue o caminho da ligação (adaptador, endereço, router, internet, DNS, páginas web, proxy, hosts) e diz onde falha. Repor rede e Desbloquear fila precisam de administrador.";
        }

        void Say(string s) { nt.Text = s; }
        void Mode()
        {
            foreach (Control c in new Control[] { diag, reset, stab }) c.Visible = !mon;
            foreach (Control c in new Control[] { back, go, dur, c1, c2 }) c.Visible = mon;
            net.Title = mon ? "Estabilidade da rede" : "Rede"; net.Invalidate(); ver = mver = -1;
            if (mon) Say(NetMon.Verdict != "" ? NetMon.Verdict : "Faz ping ao router e à internet uma vez por segundo e testa os nomes (DNS) a cada 10 s. Mostra perdas, latência, jitter e quedas, e diz se o problema está no PC/Wi-Fi, no router ou no operador. Deixe correr enquanto o problema costuma acontecer.");
            Lay(); Tick();
        }
        string SelP() { if (gp.CurrentRow == null) { Say("Escolha uma impressora na lista."); return null; } int i = gp.Orig(gp.CurrentRow.Index); return i >= 0 && i < pl.Count ? pl[i][0] : null; }
        void Diag() { if (NetFix.Busy) return; Say("A diagnosticar a rede…"); new Thread(NetFix.Diagnose) { IsBackground = true }.Start(); }
        void Reset()
        {
            if (NetFix.Busy) return;
            if (!App.IsAdmin()) { Msg.Show(FindForm(), "Repor rede precisa de administrador.", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            if (Msg.Show(FindForm(), "Repor a rede? Repõe o Winsock, o TCP/IP e o DNS e pede novo endereço ao router. A ligação cai uns segundos e no fim é preciso reiniciar o PC.\n\nAs definições de IP fixo (se houver) perdem-se.", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            ThreadPool.QueueUserWorkItem(_ => { var r = NetFix.Reset(s => { try { BeginInvoke(new Action(() => Say(s))); } catch { } }); try { BeginInvoke(new Action(() => Say(r))); } catch { } });
        }
        void Unblock()
        {
            if (!App.IsAdmin()) { Msg.Show(FindForm(), "Desbloquear a fila precisa de administrador.", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            if (Msg.Show(FindForm(), "Desbloquear a fila de impressão? Apaga todos os trabalhos à espera (de todas as impressoras) e reinicia o serviço de impressão.", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Say("A desbloquear a fila…");
            ThreadPool.QueueUserWorkItem(_ => { var r = Printers.Unblock(); try { BeginInvoke(new Action(() => { Say(r); LoadP(); })); } catch { } });
        }
        void LoadP() { ThreadPool.QueueUserWorkItem(_ => { List<string[]> l; try { l = Printers.List(); } catch { l = new List<string[]>(); } try { BeginInvoke(new Action(() => { pl = l; gp.Fill(new[] { "Impressora#170", "Estado#90", "Predefinida#55", "Na fila#45", "Porta#110", "Driver#160" }, l); })); } catch { } }); }

        protected override void Lay()
        {
            int m = UI.S(18), g = UI.S(10), w = Width - 2 * m, y = UI.S(54);
            nt.SetBounds(m, y, w, UI.S(44)); y += UI.S(44) + g;
            int h = Height - y - UI.S(14), nh = (int)(h * .58);
            net.SetBounds(m, y, w, nh); prn.SetBounds(m, y + nh + g, w, h - nh - g);
            int x = w - UI.S(10); foreach (var b in mon ? new Control[] { go, dur, back } : new Control[] { stab, reset, diag }) { b.Height = UI.S(28); x -= b.Width; b.Location = new Point(x, UI.S(5)); x -= UI.S(6); }
            x = w - UI.S(10); foreach (var b in new[] { settings, refresh, def, test, unblock }) { b.Height = UI.S(28); x -= b.Width; b.Location = new Point(x, UI.S(5)); x -= UI.S(6); }
            dur.Top = UI.S(8);
            int gh = (nh - UI.S(48)) * 55 / 100;
            if (mon)
            {
                int ch = (nh - UI.S(48)) * 45 / 100, hw = (w - UI.S(22)) / 2, ry = UI.S(40) + ch + UI.S(6), rh = nh - ry - UI.S(8);
                c1.SetBounds(UI.S(8), UI.S(40), hw, ch); c2.SetBounds(UI.S(14) + hw, UI.S(40), hw, ch);
                gs.SetBounds(UI.S(8), ry, (w - UI.S(22)) * 62 / 100, rh); ga.SetBounds(gs.Right + UI.S(6), ry, w - UI.S(8) - gs.Right - UI.S(6), rh);
            }
            else { gs.SetBounds(UI.S(8), UI.S(40), w - UI.S(16), gh); ga.SetBounds(UI.S(8), UI.S(40) + gh + UI.S(6), w - UI.S(16), nh - UI.S(54) - gh); }
            gp.SetBounds(UI.S(8), UI.S(40), w - UI.S(16), prn.Height - UI.S(48));
        }

        public override void Shown2() { if (!started) { started = true; Mode(); Diag(); } LoadP(); ver = -1; Tick(); }
        void MonTick()
        {
            var gt = NetMon.Busy ? "Parar" : "Iniciar teste"; if (go.Text != gt) { go.Text = gt; go.Fit(); Lay(); }
            dur.Enabled = !NetMon.Busy;
            if (mver == NetMon.Ver) return; mver = NetMon.Ver;
            List<NetMon.Tg> ts; lock (NetMon.T) ts = NetMon.T.ToList();
            // gráficos: um ponto por segundo (router e melhor destino da internet)
            var r = ts.FirstOrDefault(x => x.N == "Router"); var i1 = ts.FirstOrDefault(x => x.N == "Internet");
            int n; lock (NetMon.T) n = i1 == null ? 0 : i1.Sent;
            if (n < cpts) { c1.Clear(); c2.Clear(); cpts = 0; }
            lock (NetMon.T)
                while (cpts < n)
                {
                    cpts++;
                    if (r != null) { var a = r.Pts.ToArray(); int k = a.Length - (r.Sent - cpts) - 1; c1.Add(k >= 0 && k < a.Length ? a[k] : double.NaN); }
                    var b = i1.Pts.ToArray(); int j = b.Length - (i1.Sent - cpts) - 1; c2.Add(j >= 0 && j < b.Length ? b[j] : double.NaN);
                }
            c1.Title = r == null ? "Router (não encontrado)" : "Router " + r.Ip; c2.Title = "Internet 1.1.1.1";
            var rows = new List<string[]>();
            lock (NetMon.T)
                foreach (var t in ts)
                {
                    double l = NetMon.Loss(t);
                    rows.Add(new[] { t.N + " (" + t.Ip + ")", t.Sent.ToString(), t.Lost + " (" + l.ToString("0.#", App.Pt) + "%)", Fmt.N(NetMon.Avg(t), "0", " ms"), t.Sent - t.Lost > 0 ? t.Max.ToString("0") + " ms" : "—", Fmt.N(NetMon.Jitter(t), "0", " ms"), t.Sent == 0 ? "—" : l >= 1 ? "Falhou" : l > 0 ? "Aviso" : "Passou" });
                }
            if (NetMon.DnsOk + NetMon.DnsFail > 0) rows.Add(new[] { "Nomes (DNS)", (NetMon.DnsOk + NetMon.DnsFail).ToString(), NetMon.DnsFail.ToString(), "", "", "", NetMon.DnsFail == 0 ? "Passou" : "Aviso" });
            if (NetMon.Wifi != "") rows.Add(new[] { "Wi-Fi", "", "", NetMon.Wifi, "", "", "" });
            gs.Fill(new[] { "Destino#130", "Enviados#55", "Perdidos#70", "Latência#55", "Máx.#50", "Jitter#50", "Estado#55" }, rows);
            List<string[]> ev; lock (NetMon.Ev) ev = NetMon.Ev.Select(x => (string[])x.Clone()).Reverse().ToList();
            ga.Fill(new[] { "Hora#55", "Destino#70", "Ocorrência#150" }, ev);
            if (NetMon.Busy) { var el = TimeSpan.FromSeconds(NetMon.Elapsed); Say("A testar a ligação: " + Fmt.Time(el) + " de " + NetMon.Min + " min. " + (ev.Count == 0 ? "Sem quedas até agora." : ev.Count + " ocorrência(s).")); nt.F1 = UI.P2; nt.F2 = UI.Acc; nt.Invalidate(); }
            else if (NetMon.Verdict != "") { Say(NetMon.Verdict); bool ok = NetMon.Verdict.StartsWith("A ligação esteve estável"); nt.F1 = ok ? UI.GrnL : UI.AmbL; nt.F2 = ok ? UI.Grn : UI.Amb; nt.Invalidate(); }
        }
        public void ShotMon(int min) { mon = true; Mode(); NetMon.Start(min); }

        public override void Tick()
        {
            diag.Enabled = reset.Enabled = !NetFix.Busy;
            if (mon) { MonTick(); return; }
            if (ver == NetFix.Ver) return; ver = NetFix.Ver;
            List<string[]> s, a; lock (NetFix.Steps) { s = NetFix.Steps.ToList(); a = NetFix.Adapters.ToList(); }
            gs.Fill(new[] { "Passo#90", "Resultado#55", "Detalhe#400" }, s);
            ga.Fill(new[] { "Adaptador#200", "Tipo#40", "Estado#80", "IPv4#90", "Router#80", "DNS#110" }, a);
            if (!NetFix.Busy && NetFix.Verdict != "") { Say(NetFix.Verdict); bool ok = NetFix.Verdict.StartsWith("A rede está"); nt.F1 = ok ? UI.GrnL : UI.AmbL; nt.F2 = ok ? UI.Grn : UI.Amb; nt.Invalidate(); }
        }
    }

    // ======================================================================= estabilidade da rede
    /// <summary>Ping contínuo ao router e à internet (1 por segundo) e resolução de nomes a cada 10 s, durante N minutos:
    /// perdas, latência, jitter e quedas (3 ou mais perdas seguidas), para as queixas de "a internet vai abaixo".</summary>
    public static class NetMon
    {
        public class Tg { public string N, Ip; public int Sent, Lost, Run; public double Sum, Max, Jit, Last = double.NaN; public DateTime RunT; public bool Done; public readonly Queue<double> Pts = new Queue<double>(); }
        public static readonly List<Tg> T = new List<Tg>();
        public static readonly List<string[]> Ev = new List<string[]>();   // hora, destino, o quê
        public static volatile bool Busy; static volatile bool stop;
        public static int Ver, DnsOk, DnsFail; public static string Verdict = "", Done = "", Wifi = ""; public static DateTime T0; public static int Min;
        public static double Elapsed { get { return Busy ? (DateTime.Now - T0).TotalSeconds : 0; } }

        public static void Start(int min)
        {
            if (Busy) return; Busy = true; stop = false; Min = min; T0 = DateTime.Now; Verdict = ""; DnsOk = DnsFail = 0; Wifi = "";
            lock (T) { T.Clear(); lock (Ev) Ev.Clear(); string gw = Gw(); if (gw != "") T.Add(new Tg { N = "Router", Ip = gw }); T.Add(new Tg { N = "Internet", Ip = "1.1.1.1" }); T.Add(new Tg { N = "Internet (2)", Ip = "8.8.8.8" }); }
            Ver++;
            foreach (var t in T.ToList()) new Thread(() => Loop(t)) { IsBackground = true }.Start();
            new Thread(Side) { IsBackground = true }.Start();
        }
        public static void Stop() { stop = true; }
        static string Gw()
        {
            try
            {
                return NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                    .SelectMany(n => n.GetIPProperties().GatewayAddresses).Select(g => g.Address).Where(a => a.AddressFamily == AddressFamily.InterNetwork && a.ToString() != "0.0.0.0").Select(a => a.ToString()).FirstOrDefault() ?? "";
            }
            catch { return ""; }
        }
        static bool End { get { return stop || (DateTime.Now - T0).TotalMinutes >= Min; } }
        static void Loop(Tg t)
        {
            using (var p = new Ping())
                while (!End)
                {
                    var t1 = DateTime.Now; double ms = double.NaN;
                    try { var r = p.Send(t.Ip, 1000); if (r.Status == IPStatus.Success) ms = Math.Max(r.RoundtripTime, .5); } catch { }
                    lock (T)
                    {
                        t.Sent++;
                        if (double.IsNaN(ms))
                        {
                            t.Lost++; if (t.Run == 0) t.RunT = t1; t.Run++;
                            if (t.Run == 3) lock (Ev) Ev.Add(new[] { t.RunT.ToString("HH:mm:ss"), t.N, "queda: sem resposta" });
                        }
                        else
                        {
                            if (t.Run >= 3) lock (Ev) { var e = Ev.LastOrDefault(x => x[1] == t.N); if (e != null) e[2] = "queda de " + t.Run + " s"; }
                            t.Run = 0; if (!double.IsNaN(t.Last)) t.Jit += Math.Abs(ms - t.Last); t.Sum += ms; t.Max = Math.Max(t.Max, ms);
                        }
                        t.Last = ms; t.Pts.Enqueue(ms); if (t.Pts.Count > 300) t.Pts.Dequeue();
                    }
                    Ver++;
                    int w = 1000 - (int)(DateTime.Now - t1).TotalMilliseconds; if (w > 0) Thread.Sleep(w);
                }
            lock (T) { if (T.All(x => x == t || x.Done)) Finish(); t.Done = true; }
        }
        static void Side()
        {
            string[] names = { "www.google.com", "www.microsoft.com", "www.cloudflare.com", "www.wikipedia.org" }; int i = 0, sig = -1, sMin = 101;
            while (!End)
            {
                try { var a = Dns.GetHostAddresses(names[i++ % names.Length]); if (a.Length > 0) DnsOk++; else DnsFail++; }
                catch { DnsFail++; lock (Ev) Ev.Add(new[] { DateTime.Now.ToString("HH:mm:ss"), "DNS", "falhou a resolver " + names[(i - 1) % names.Length] }); }
                try
                {
                    var o = Proc.Run("netsh", "wlan show interfaces", 5000) ?? "";
                    var m = Regex.Match(o, @"(?:Signal|Sinal)\s*:\s*(\d+)\s*%"); if (m.Success) { sig = int.Parse(m.Groups[1].Value); sMin = Math.Min(sMin, sig); Wifi = "sinal Wi-Fi " + sig + "% (mín. " + sMin + "%)"; }
                }
                catch { }
                Ver++;
                for (int k = 0; k < 20 && !End; k++) Thread.Sleep(500);
            }
        }
        public static double Loss(Tg t) { return t.Sent == 0 ? 0 : 100.0 * t.Lost / t.Sent; }
        public static double Avg(Tg t) { int ok = t.Sent - t.Lost; return ok == 0 ? double.NaN : t.Sum / ok; }
        public static double Jitter(Tg t) { int ok = t.Sent - t.Lost; return ok < 2 ? double.NaN : t.Jit / (ok - 1); }
        static void Finish()
        {
            var r = T.FirstOrDefault(x => x.N == "Router"); var net = T.Where(x => x.N.StartsWith("Internet")).ToList();
            int drops; lock (Ev) drops = Ev.Count(x => x[2].StartsWith("queda"));
            double rl = r == null ? 0 : Loss(r), il = net.Count == 0 ? 0 : net.Min(x => Loss(x)), ij = net.Count == 0 ? double.NaN : net.Min(x => double.IsNaN(Jitter(x)) ? 999 : Jitter(x));
            double ia = net.Count == 0 ? double.NaN : net.Where(x => !double.IsNaN(Avg(x))).Select(Avg).DefaultIfEmpty(double.NaN).Min();
            string mins = Math.Round((DateTime.Now - T0).TotalMinutes).ToString("0") + " min";
            if (r != null && rl >= 1) Verdict = "Perdas até ao router (" + rl.ToString("0.#", App.Pt) + "%): o problema está dentro de casa ou no PC (Wi-Fi fraco, cabo, placa de rede ou driver). " + (Wifi != "" ? Wifi + "." : "");
            else if (il >= 1 || drops > 0) Verdict = "O router responde bem, mas há perdas ou quedas na internet (" + il.ToString("0.#", App.Pt) + "%, " + drops + " queda(s)): o problema é do router/modem ou do operador.";
            else if (DnsFail > 0 && DnsFail * 5 > DnsOk) Verdict = "A ligação é estável, mas a resolução de nomes falha às vezes (" + DnsFail + "x): mude o DNS (por exemplo 1.1.1.1) ou reinicie o router.";
            else if (!double.IsNaN(ij) && ij > 30) Verdict = "Sem perdas, mas com latência irregular (jitter " + ij.ToString("0") + " ms): chamadas e jogos podem falhar. Verifique o Wi-Fi ou outros equipamentos a usar a ligação.";
            else Verdict = "A ligação esteve estável durante " + mins + ": sem perdas" + (double.IsNaN(ia) ? "" : ", latência média " + ia.ToString("0") + " ms") + ".";
            Done = "Teste de estabilidade da rede (" + mins + "): " + (r == null ? "" : "router " + rl.ToString("0.#", App.Pt) + "% perdas, ") + "internet " + il.ToString("0.#", App.Pt) + "% perdas, " + drops + " queda(s)";
            Log.Add(Verdict.StartsWith("A ligação esteve estável") ? "INFO" : "AVISO", "Rede", Done + ". " + Verdict);
            Busy = false; Ver++;
        }
    }

    // ======================================================================= fabricante (drivers e BIOS)
    public static class Vendor
    {
        static string man, model, board, boardMan, sn, bios; static DateTime biosDate; static bool read;
        static void Read()
        {
            if (read) return; read = true; man = model = board = boardMan = sn = bios = "";
            try { foreach (var c in Wmi.C("Win32_ComputerSystem")) { man = c.S("Manufacturer").Trim(); model = c.S("Model").Trim(); } } catch { }
            try { foreach (var c in Wmi.C("Win32_BaseBoard")) { boardMan = c.S("Manufacturer").Trim(); board = Regex.Replace(c.S("Product"), @"\s*\(.*\)\s*$", "").Trim(); } } catch { }
            try
            {
                foreach (var c in Wmi.C("Win32_BIOS"))
                {
                    sn = c.S("SerialNumber").Trim(); bios = c.S("SMBIOSBIOSVersion").Trim(); var d = c.S("ReleaseDate");
                    DateTime dt; if (d.Length >= 8 && DateTime.TryParseExact(d.Substring(0, 8), "yyyyMMdd", null, System.Globalization.DateTimeStyles.None, out dt)) biosDate = dt;
                }
            }
            catch { }
        }
        static bool Bad(string s) { var l = (s ?? "").ToLowerInvariant(); return l.Length < 3 || l.Contains("default") || l.Contains("to be filled") || l.Contains("system serial") || l.Contains("system product") || l.Contains("system manufacturer") || l.Contains("o.e.m") || l == "none" || Regex.IsMatch(l, @"^[0\s]+$"); }
        public static string Serial { get { Read(); return Bad(sn) ? "" : sn; } }
        /// <summary>PC montado (sem marca) ou marca de motherboard: procura-se pelo modelo da motherboard.</summary>
        static bool Diy { get { return Bad(man) || Bad(model) || Regex.IsMatch(model, @"^MS-\d") || model.Equals(board, StringComparison.OrdinalIgnoreCase); } }
        public static string Name { get { Read(); return Diy ? (boardMan + " " + board).Trim() : (man + " " + model).Trim(); } }
        /// <summary>Página de drivers do fabricante; copy = mostrar que o n.º de série foi copiado para colar na pesquisa.</summary>
        public static string Url(out bool copy)
        {
            Read(); copy = false;
            string m = (Diy ? boardMan : man).ToLowerInvariant(), q = Uri.EscapeDataString(Diy ? board : model), s = Serial;
            if (m.Contains("dell")) return s != "" ? "https://www.dell.com/support/home/pt-pt/product-support/servicetag/" + Uri.EscapeDataString(s) + "/drivers" : "https://www.dell.com/support/home/pt-pt";
            copy = s != "";
            if (m.Contains("hp") || m.Contains("hewlett")) return "https://support.hp.com/pt-pt/drivers";
            if (m.Contains("lenovo")) return "https://pcsupport.lenovo.com/pt/pt";
            if (m.Contains("acer")) return "https://www.acer.com/pt-pt/support/drivers-and-manuals";
            if (m.Contains("toshiba") || m.Contains("dynabook")) return "https://support.dynabook.com/drivers";
            if (m.Contains("samsung")) return "https://www.samsung.com/pt/support/";
            if (m.Contains("microsoft")) return "https://support.microsoft.com/surface/download-drivers-and-firmware-for-surface";
            copy = false;
            if (m.Contains("asus")) return "https://www.asus.com/pt/searchresult?searchType=support&searchKey=" + q;
            if (m.Contains("micro-star") || m.Contains("msi")) return "https://www.msi.com/search/" + q;
            if (m.Contains("gigabyte")) return "https://www.gigabyte.com/pt/Search?kw=" + q;
            if (m.Contains("asrock")) return "https://www.asrock.com/support/index.asp";
            return "https://www.google.com/search?q=" + Uri.EscapeDataString(Name + " drivers");
        }
        public static string Bios
        {
            get
            {
                Read(); if (bios == "") return "";
                var s = "BIOS " + bios + (biosDate == DateTime.MinValue ? "" : " de " + biosDate.ToString("dd/MM/yyyy"));
                if (biosDate != DateTime.MinValue) { int y = (int)((DateTime.Now - biosDate).TotalDays / 365.25); if (y >= 3) s += " (" + y + " anos: veja no site do fabricante se há versão mais recente)"; }
                return s;
            }
        }
        public static string Open()
        {
            bool copy; var u = Url(out copy);
            if (copy) try { Clipboard.SetText(Serial); } catch { copy = false; }
            App.Open(u);
            return "Aberta a página de suporte de " + Name + (copy ? ". O n.º de série " + Serial + " foi copiado: cole-o (Ctrl+V) na pesquisa do site." : ".") + (Bios != "" ? " " + Bios + "." : "");
        }
    }

    // ======================================================================= Windows 11
    public static class Win11
    {
        [DllImport("kernel32")] static extern bool GetFirmwareType(out int t);
        [DllImport("kernel32")] static extern bool IsProcessorFeaturePresent(int f);
        /// <summary>Modo em que o Windows arrancou: 2 = UEFI, 1 = BIOS legado (CSM), 0 = desconhecido.</summary>
        public static int Firmware() { int ft = 0; try { GetFirmwareType(out ft); } catch { } return ft; }
        /// <summary>Tabela de partições do disco onde está o Windows: "GPT", "MBR" ou "".</summary>
        public static string SysDiskStyle()
        {
            try { foreach (var d in Wmi.Q(@"root\Microsoft\Windows\Storage", "SELECT PartitionStyle,IsBoot,IsSystem FROM MSFT_Disk")) if (d.S("IsBoot") == "True" || d.S("IsSystem") == "True") return d.S("PartitionStyle") == "2" ? "GPT" : d.S("PartitionStyle") == "1" ? "MBR" : ""; } catch { }
            return "";
        }
        public const string IntelList = "https://learn.microsoft.com/windows-hardware/design/minimum/supported/windows-11-supported-intel-processors", AmdList = "https://learn.microsoft.com/windows-hardware/design/minimum/supported/windows-11-supported-amd-processors";
        public static string Summary = "";
        public static string CpuList() { string m = ""; try { foreach (var c in Wmi.C("Win32_Processor", "Manufacturer")) m = c.S("Manufacturer"); } catch { } return m.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0 ? AmdList : IntelList; }

        /// <summary>0 sim, 1 não, 2 por confirmar; e o texto.</summary>
        static int Cpu(string name, out string why)
        {
            var n = Regex.Replace(name ?? "", @"\s+", " ");
            if (Regex.IsMatch(n, @"Core\(TM\) Ultra|Core Ultra", RegexOptions.IgnoreCase)) { why = "Intel Core Ultra"; return 0; }
            var m = Regex.Match(n, @"\bi[3579]-(\d{4,5})([A-Z]*)", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                var d = m.Groups[1].Value; int gen = d.Length == 5 || d[0] == '1' ? int.Parse(d.Substring(0, 2)) : d[0] - '0';
                if (gen >= 8) { why = "Intel Core de " + gen + ".ª geração"; return 0; }
                if (d == "7820" && m.Groups[2].Value.ToUpperInvariant() == "HQ") { why = "i7-7820HQ (exceção da Microsoft)"; return 0; }
                why = "Intel Core de " + gen + ".ª geração: o mínimo é a 8.ª"; return 1;
            }
            m = Regex.Match(n, @"Ryzen(?: Threadripper)?(?: PRO)? ?\d? (\d)(\d{3})([A-Z]*)", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                int s = m.Groups[1].Value[0] - '0'; var suf = m.Groups[3].Value.ToUpperInvariant();
                if (s >= 3) { why = "AMD Ryzen série " + s + "000"; return 0; }
                if (s == 2 && !(suf.Contains("G") || suf.Contains("U") || suf.Contains("H"))) { why = "AMD Ryzen série 2000 (Zen+)"; return 0; }
                why = "AMD Ryzen série " + s + "000" + (s == 2 ? " com gráfica integrada (Zen 1)" : "") + ": o mínimo é Zen+ (Ryzen 2000 de secretária ou 3000)"; return 1;
            }
            if (Regex.IsMatch(n, @"Core\(TM\)2|Core 2|Pentium\(R\) (D|4)|Athlon(\(tm\))? (II|64)|Phenom|\bFX-|\bA\d{1,2}-\d{4}|Celeron\(R\) (CPU )?[NJ][23]\d{3}|Atom", RegexOptions.IgnoreCase)) { why = "processador antigo, não suportado"; return 1; }
            why = "confirme na lista da Microsoft (Pentium, Celeron, Athlon e Xeon variam por modelo)"; return 2;
        }

        /// <summary>Requisito, este PC, resultado, como resolver.</summary>
        public static List<string[]> Rows()
        {
            var l = new List<string[]>(); int fail = 0, unk = 0;
            Action<string, string, int, string> A = (a, b, r, c) => { l.Add(new[] { a, b, r == 0 ? "Passou" : r == 1 ? "Falhou" : "Aviso", c }); if (r == 1) fail++; else if (r == 2) unk++; };
            int build = 0; try { using (var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion")) int.TryParse("" + k.GetValue("CurrentBuildNumber"), out build); } catch { }
            if (build >= 22000) l.Add(new[] { "Windows", "já tem o Windows 11 (build " + build + ")", "Passou", "" });
            string cpu = ""; double ghz = 0; int cores = 0; string maker = "";
            foreach (var c in Wmi.C("Win32_Processor", "Name,MaxClockSpeed,NumberOfCores,Manufacturer")) { cpu = c.S("Name"); ghz = c.N("MaxClockSpeed") / 1000; cores = (int)c.N("NumberOfCores"); maker = c.S("Manufacturer"); }
            string why; int rc = Cpu(cpu, out why);
            A("Processador", cpu, rc, rc == 0 ? why : rc == 1 ? why + ". Só se resolve trocando o processador (ou o PC)." : why);
            A("Núcleos e frequência", cores + " núcleos · " + ghz.ToString("0.0#", App.Pt) + " GHz · " + (Environment.Is64BitOperatingSystem ? "64 bits" : "32 bits"), cores >= 2 && ghz >= 1 && Environment.Is64BitOperatingSystem ? 0 : 1, Environment.Is64BitOperatingSystem ? "mínimo 2 núcleos a 1 GHz" : "o Windows 11 só existe em 64 bits: é preciso instalar de raiz");
            bool sse = IsProcessorFeaturePresent(38);
            A("Instruções SSE4.2 / POPCNT", sse ? "sim" : "não", sse ? 0 : 1, sse ? "obrigatórias desde o Windows 11 24H2" : "sem elas o Windows 11 24H2 não arranca");
            double ram = 0; foreach (var c in Wmi.C("Win32_ComputerSystem", "TotalPhysicalMemory")) ram = c.N("TotalPhysicalMemory");
            A("Memória", Fmt.Bytes(ram), ram >= 3.8 * (1L << 30) ? 0 : 1, ram >= 3.8 * (1L << 30) ? "mínimo 4 GB (recomendado 8 GB)" : "mínimo 4 GB: acrescentar memória");
            int ft = 0; try { GetFirmwareType(out ft); } catch { }
            A("Arranque UEFI", ft == 2 ? "UEFI" : ft == 1 ? "BIOS legado (CSM)" : "desconhecido", ft == 2 ? 0 : ft == 1 ? 1 : 2, ft == 1 ? "converter o disco para GPT (mbr2gpt /convert /allowFullOS) e mudar a BIOS para UEFI, sem CSM" : "");
            object sb = null; try { using (var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State")) sb = k == null ? null : k.GetValue("UEFISecureBootEnabled"); } catch { }
            bool sbOn = sb != null && Convert.ToInt32(sb) == 1;
            A("Secure Boot", ft != 2 ? "indisponível sem UEFI" : sbOn ? "ligado" : "desligado (o PC suporta)", ft == 2 ? 0 : 1, ft == 2 && !sbOn ? "basta ser suportado; recomenda-se ligar na BIOS" : ft != 2 ? "precisa de arranque UEFI" : "");
            var tpm = Wmi.Q(@"root\CIMV2\Security\MicrosoftTpm", "SELECT IsEnabled_InitialValue,SpecVersion FROM Win32_Tpm");
            if (tpm.Count > 0) { var v = tpm[0].S("SpecVersion").Split(',')[0].Trim(); bool on = tpm[0].S("IsEnabled_InitialValue") == "True"; bool v2 = v.StartsWith("2"); A("TPM 2.0", "versão " + v + (on ? ", ativo" : ", desativado"), v2 && on ? 0 : 1, !v2 ? "TPM " + v + ": é preciso o 2.0 (alguns PCs atualizam o TPM pela BIOS)" : !on ? "ativar na BIOS" : ""); }
            else A("TPM 2.0", App.IsAdmin() ? "não encontrado" : "sem acesso", App.IsAdmin() ? 1 : 2, App.IsAdmin() ? "ativar na BIOS: " + (maker.Contains("AMD") ? "AMD fTPM" : "Intel PTT / Platform Trust Technology") : "abra a aplicação como administrador para verificar");
            string style = ""; double sz = 0;
            try { foreach (var d in Wmi.Q(@"root\Microsoft\Windows\Storage", "SELECT PartitionStyle,Size,IsBoot,IsSystem FROM MSFT_Disk")) if (d.S("IsBoot") == "True" || d.S("IsSystem") == "True") { style = d.S("PartitionStyle") == "2" ? "GPT" : d.S("PartitionStyle") == "1" ? "MBR" : ""; sz = d.N("Size"); break; } } catch { }
            if (style != "") A("Disco do sistema", style + " · " + Fmt.DiskBytes(sz), style == "GPT" && sz >= 64e9 ? 0 : 1, style != "GPT" ? "converter para GPT com mbr2gpt (sem perder dados) antes de ligar o UEFI" : sz < 64e9 ? "mínimo 64 GB" : "");
            string gpu = ""; foreach (var c in Wmi.C("Win32_VideoController", "Name")) { if (!c.S("Name").Contains("Basic") && !c.S("Name").Contains("Remote")) { gpu = c.S("Name"); break; } }
            A("Placa gráfica (DirectX 12)", gpu == "" ? "sem driver" : gpu, rc == 0 && gpu != "" ? 0 : gpu == "" ? 1 : 2, gpu == "" ? "instalar o driver da gráfica" : rc == 0 ? "a gráfica integrada dos processadores suportados é compatível" : "confirme que tem DirectX 12 / WDDM 2");
            Summary = build >= 22000 ? "Já tem o Windows 11" : fail == 0 && unk == 0 ? "Compatível com o Windows 11" : fail == 0 ? "Provavelmente compatível: " + unk + " ponto(s) por confirmar" : "Não compatível: " + string.Join(", ", l.Where(x => x[2] == "Falhou").Select(x => x[0]).ToArray());
            return l;
        }
    }
}
