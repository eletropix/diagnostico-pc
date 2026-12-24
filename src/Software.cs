// Software: chave do Windows gravada na BIOS, programas instalados (com os indesejados e as extensões dos browsers)
// e histórico de atualizações do Windows, com as datas de instalação.
// Desenvolvido por eletropix.pt
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace HardTest
{
    // ======================================================================= licença do Windows
    public static class License
    {
        public static string BiosKey = "", BiosEdition = "", Installed = "", InstalledId = "", Partial = "";

        [DllImport("kernel32", SetLastError = true)] static extern uint GetSystemFirmwareTable(uint provider, uint id, byte[] buf, uint size);

        /// <summary>Chave da tabela ACPI MSDM (portáteis e PCs de marca com Windows 8 ou mais recente).</summary>
        static string Msdm()
        {
            try
            {
                const uint ACPI = 0x41435049, MSDM = 0x4D44534D;
                uint n = GetSystemFirmwareTable(ACPI, MSDM, null, 0); if (n < 85) return "";
                var b = new byte[n]; if (GetSystemFirmwareTable(ACPI, MSDM, b, n) < 85) return "";
                var k = Encoding.ASCII.GetString(b, 56, 29);
                return Regex.IsMatch(k, @"^[A-Z0-9]{5}(-[A-Z0-9]{5}){4}$") ? k : "";
            }
            catch { return ""; }
        }

        static string Edition(string s)
        {
            s = (s ?? "").ToLowerInvariant();
            if (s.Contains("coresinglelanguage")) return "Home Single Language";
            if (s.Contains("corecountryspecific")) return "Home (China)";
            if (s.Contains("core")) return "Home";
            if (s.Contains("professionaleducation")) return "Pro Education";
            if (s.Contains("professionalworkstation")) return "Pro for Workstations";
            if (s.Contains("professional")) return "Pro";
            if (s.Contains("education")) return "Education";
            if (s.Contains("enterprise")) return "Enterprise";
            return "";
        }

        public static void Load(Action<string, string, string, string> A)
        {
            foreach (var o in Wmi.Q(@"root\cimv2", "SELECT OA3xOriginalProductKey,OA3xOriginalProductKeyDescription FROM SoftwareLicensingService"))
            { BiosKey = o.S("OA3xOriginalProductKey"); BiosEdition = Edition(o.S("OA3xOriginalProductKeyDescription")); }
            if (BiosKey == "") BiosKey = Msdm();
            try
            {
                using (var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                { InstalledId = "" + k.GetValue("EditionID"); Installed = Edition(InstalledId); if (Installed == "") Installed = InstalledId; }
            }
            catch { }
            foreach (var o in Wmi.Q(@"root\cimv2", "SELECT PartialProductKey FROM SoftwareLicensingProduct WHERE ApplicationID='55c92734-d682-4d71-983e-d6ec3f16059f' AND PartialProductKey IS NOT NULL"))
                Partial = o.S("PartialProductKey");
            if (BiosKey == "") { A("Licença", "Chave do Windows na BIOS", "não tem (licença digital, retail ou volume)", ""); }
            else
            {
                A("Licença", "Chave do Windows na BIOS", BiosKey + (BiosEdition == "" ? "" : " (Windows " + BiosEdition + ")"), "OK");
                bool same = Partial != "" && BiosKey.EndsWith(Partial, StringComparison.OrdinalIgnoreCase);
                bool fam = BiosEdition == "" || Installed == "" || BiosEdition.Split(' ')[0] == Installed.Split(' ')[0];
                if (!fam) A("Licença", "Edição instalada", "Windows " + Installed + ", mas a licença da BIOS é " + BiosEdition + ": ao reinstalar, instale a edição " + BiosEdition + " (ativa sozinha) ou é precisa uma licença " + Installed, "Aviso");
                else A("Licença", "Chave instalada", (Partial == "" ? "—" : "termina em " + Partial) + (same ? " · é a chave da BIOS" : Partial == "" ? "" : " · não é a da BIOS (outra licença)"), "");
            }
        }

        /// <summary>Chave mascarada para o relatório do cliente.</summary>
        public static string Masked(string v) { return Regex.Replace(v ?? "", @"^([A-Z0-9]{5}-){4}", "XXXXX-XXXXX-XXXXX-XXXXX-"); }
    }

    // ======================================================================= programas instalados
    public class Prog
    {
        public string Name = "", Ver = "", Pub = "", Date = "", Uninst = "", Type = "", Flag = "", Why = "";
        public long Size; public DateTime When = DateTime.MinValue;
    }

    public static class Programs
    {
        static HashSet<string> first;
        static readonly JavaScriptSerializer Js = new JavaScriptSerializer { MaxJsonLength = 64 << 20 };

        // Famílias conhecidas de programas indesejados (barras de pesquisa, adware, "reparadores" que pedem pagamento).
        static readonly string[] Pup = { "toolbar", "babylon", "conduit", "mywebsearch", "mindspark", "search protect", "snap.do", "sweetim", "wajam", "segurazo", "santivirus", "reimage", "restoro", "onesafe", "pc accelerate", "bytefence", "web companion", "browsefox", "yac ", "searchbar", "shopper", "coupon", "pricegong", "hola ", "opencandy", "installcore" };
        // Otimizadores, limpadores de registo e atualizadores de drivers: raramente úteis e muitas vezes insistentes.
        static readonly string[] Review = { "booster", "optimizer", "optimiser", "pc cleaner", "registry", "speedup", "speed up", "tuneup", "tune-up", "systemcare", "driver updater", "driverupdate", "driver easy", "driverfix", "driver support", "driver genius", "driver reviver", "fixer", "mechanic", "cleanmaster", "clean master" };
        static readonly string[] Av = { "antivirus", "anti-virus", "internet security", "total security", "mcafee", "norton", "avast", "avg ", "kaspersky", "bitdefender", "eset", "panda dome", "avira", "trend micro", "sophos", "f-secure", "totalav", "malwarebytes" };
        static readonly string[] ExtReview = { "search", "coupon", "shopping", "deal", "price", "weather", "new tab", "newtab", "converter", "savefrom", "video downloader", "pdf ", "games" };

        public static List<Prog> List()
        {
            var l = new List<Prog>();
            foreach (var src in new[] { new { H = RegistryHive.LocalMachine, P = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", T = "Programa" }, new { H = RegistryHive.LocalMachine, P = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall", T = "Programa (32 bits)" }, new { H = RegistryHive.CurrentUser, P = @"Software\Microsoft\Windows\CurrentVersion\Uninstall", T = "Programa (utilizador)" } })
                try
                {
                    using (var root = RegistryKey.OpenBaseKey(src.H, RegistryView.Registry64))
                    using (var k = root.OpenSubKey(src.P))
                        if (k != null) foreach (var n in k.GetSubKeyNames())
                                try
                                {
                                    using (var s = k.OpenSubKey(n))
                                    {
                                        var name = ("" + s.GetValue("DisplayName")).Trim();
                                        if (name == "" || "" + s.GetValue("SystemComponent") == "1" || s.GetValue("ParentKeyName") != null) continue;
                                        var rt = "" + s.GetValue("ReleaseType"); if (rt == "Update" || rt == "Hotfix" || rt == "Security Update") continue;
                                        var p = new Prog { Name = name, Ver = ("" + s.GetValue("DisplayVersion")).Trim(), Pub = ("" + s.GetValue("Publisher")).Trim(), Type = src.T, Uninst = ("" + (s.GetValue("UninstallString") ?? "")).Trim() };
                                        var d = "" + s.GetValue("InstallDate"); DateTime dt;
                                        if (DateTime.TryParseExact(d, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt)) { p.When = dt; p.Date = dt.ToString("dd/MM/yyyy"); }
                                        object es = s.GetValue("EstimatedSize"); if (es is int) p.Size = (long)(int)es * 1024;
                                        if (p.Uninst == "" && n.StartsWith("{")) p.Uninst = "MsiExec.exe /X" + n;
                                        l.Add(p);
                                    }
                                }
                                catch { }
                }
                catch { }
            l = l.GroupBy(x => x.Name + "|" + x.Ver).Select(g => g.First()).ToList();
            foreach (var p in l)
            {
                var s = (" " + p.Name + " " + p.Pub + " ").ToLowerInvariant();
                if (Pup.Any(s.Contains)) { p.Flag = "Indesejado"; p.Why = "programa conhecido por publicidade ou pesquisa forçada: desinstalar"; }
                else if (Review.Any(s.Contains)) { p.Flag = "Rever"; p.Why = "otimizador ou atualizador de drivers: normalmente desnecessário"; }
            }
            var avs = l.Where(p => Av.Any((" " + p.Name + " ").ToLowerInvariant().Contains) && !p.Name.ToLowerInvariant().Contains("vpn")).ToList();
            if (avs.Select(p => p.Pub).Distinct().Count() > 1) foreach (var p in avs) if (p.Flag == "") { p.Flag = "Rever"; p.Why = "há mais do que um antivírus instalado: deixar só um"; }
            try { l.AddRange(Extensions()); } catch { }
            lock (Js) if (first == null) first = new HashSet<string>(l.Where(x => !x.Type.StartsWith("Extensão")).Select(x => x.Name));
            return l.OrderBy(x => x.Flag == "Indesejado" ? 0 : x.Flag == "Rever" ? 1 : 2).ThenByDescending(x => x.When).ThenBy(x => x.Name).ToList();
        }

        /// <summary>Extensões dos browsers do utilizador atual (Chrome, Edge, Brave, Firefox).</summary>
        static List<Prog> Extensions()
        {
            var l = new List<Prog>();
            var la = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); var ra = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            foreach (var b in new[] { new[] { "Chrome", @"Google\Chrome\User Data" }, new[] { "Edge", @"Microsoft\Edge\User Data" }, new[] { "Brave", @"BraveSoftware\Brave-Browser\User Data" } })
            {
                var ud = Path.Combine(la, b[1]); if (!Directory.Exists(ud)) continue;
                foreach (var pd in Directory.GetDirectories(ud).Where(x => { var n = Path.GetFileName(x); return n == "Default" || n.StartsWith("Profile "); }))
                {
                    var ed = Path.Combine(pd, "Extensions"); if (!Directory.Exists(ed)) continue;
                    foreach (var id in Directory.GetDirectories(ed))
                        try
                        {
                            var vd = Directory.GetDirectories(id).OrderByDescending(x => x).FirstOrDefault(); if (vd == null) continue;
                            var mf = Path.Combine(vd, "manifest.json"); if (!File.Exists(mf)) continue;
                            var m = Js.Deserialize<Dictionary<string, object>>(File.ReadAllText(mf));
                            var name = "" + (m.ContainsKey("name") ? m["name"] : "");
                            if (name.StartsWith("__MSG_")) name = Msg(vd, name.Substring(6).TrimEnd('_'), "" + (m.ContainsKey("default_locale") ? m["default_locale"] : "en"));
                            if (name == "" || (m.ContainsKey("theme"))) continue;
                            l.Add(Ext(name, "" + (m.ContainsKey("version") ? m["version"] : ""), b[0] + (Path.GetFileName(pd) == "Default" ? "" : " · " + Path.GetFileName(pd)), Directory.GetCreationTime(id)));
                        }
                        catch { }
                }
            }
            var ff = Path.Combine(ra, @"Mozilla\Firefox\Profiles");
            if (Directory.Exists(ff)) foreach (var pd in Directory.GetDirectories(ff))
                    try
                    {
                        var f = Path.Combine(pd, "extensions.json"); if (!File.Exists(f)) continue;
                        var j = Js.Deserialize<Dictionary<string, object>>(File.ReadAllText(f));
                        foreach (Dictionary<string, object> a in (ArrayList)j["addons"])
                        {
                            if ("" + a["type"] != "extension") continue;
                            var loc = "" + (a.ContainsKey("location") ? a["location"] : ""); if (loc.StartsWith("app-")) continue;
                            var dl = a.ContainsKey("defaultLocale") ? a["defaultLocale"] as Dictionary<string, object> : null;
                            var name = dl != null && dl.ContainsKey("name") ? "" + dl["name"] : "" + a["id"];
                            DateTime w = DateTime.MinValue; object it; if (a.TryGetValue("installDate", out it) && it != null) try { w = new DateTime(1970, 1, 1).AddMilliseconds(Convert.ToDouble(it)).ToLocalTime(); } catch { }
                            l.Add(Ext(name, "" + (a.ContainsKey("version") ? a["version"] : ""), "Firefox", w));
                        }
                    }
                    catch { }
            return l;
        }

        static Prog Ext(string name, string ver, string browser, DateTime when)
        {
            var p = new Prog { Name = name, Ver = ver, Pub = browser, Type = "Extensão do browser", When = when, Date = when == DateTime.MinValue ? "" : when.ToString("dd/MM/yyyy") };
            var s = (" " + name + " ").ToLowerInvariant();
            if (Pup.Any(s.Contains)) { p.Flag = "Indesejado"; p.Why = "extensão de publicidade ou pesquisa: remover no browser"; }
            else if (ExtReview.Any(s.Contains)) { p.Flag = "Rever"; p.Why = "tipo de extensão que costuma mudar a pesquisa ou mostrar publicidade: confirmar com o cliente"; }
            return p;
        }

        static string Msg(string dir, string key, string loc)
        {
            foreach (var l in new[] { loc, "pt_PT", "pt_BR", "en", "en_US" })
                try
                {
                    var f = Path.Combine(dir, "_locales", l, "messages.json"); if (!File.Exists(f)) continue;
                    var m = Js.Deserialize<Dictionary<string, object>>(File.ReadAllText(f));
                    foreach (var kv in m) if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)) { var d = kv.Value as Dictionary<string, object>; if (d != null && d.ContainsKey("message")) return "" + d["message"]; }
                }
                catch { }
            return "";
        }

        /// <summary>Abre o desinstalador do próprio programa.</summary>
        public static string Uninstall(Prog p)
        {
            if (p.Type.StartsWith("Extensão")) return "As extensões removem-se no próprio browser (menu Extensões).";
            var c = Environment.ExpandEnvironmentVariables(p.Uninst ?? "").Trim();
            if (c == "") return "Este programa não indica desinstalador: use Programas e Funcionalidades.";
            var m = Regex.Match(c, @"^msiexec(\.exe)?\s+/[IX]\s*(\{[^}]+\})", RegexOptions.IgnoreCase);
            string exe, args;
            if (m.Success) { exe = "msiexec.exe"; args = "/X" + m.Groups[2].Value; }
            else if (c.StartsWith("\"")) { int j = c.IndexOf('"', 1); exe = c.Substring(1, j - 1); args = c.Substring(j + 1).Trim(); }
            else { int i = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase); exe = i > 0 ? c.Substring(0, i + 4) : c; args = i > 0 ? c.Substring(i + 4).Trim() : ""; }
            try { Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true }); Log.Add("INFO", "Programas", "Desinstalar: " + p.Name); return "Aberto o desinstalador de " + p.Name + ". Siga os passos dele e depois carregue em Atualizar."; }
            catch (Exception e) { return "Não foi possível abrir o desinstalador: " + e.Message; }
        }

        /// <summary>Programas que desapareceram desde que a lista foi lida pela primeira vez (relatório de entrega).</summary>
        public static string Changes()
        {
            if (first == null) return "";
            HashSet<string> now; try { now = new HashSet<string>(List().Where(x => !x.Type.StartsWith("Extensão")).Select(x => x.Name)); } catch { return ""; }
            var gone = first.Where(x => !now.Contains(x)).OrderBy(x => x).ToArray();
            return gone.Length == 0 ? "" : "Programas desinstalados: " + string.Join(", ", gone);
        }

        public static List<string[]> Rows(List<Prog> l) { return l.Select(p => new[] { p.Name, p.Ver == "" ? "—" : p.Ver, p.Pub == "" ? "—" : p.Pub, p.Date == "" ? "—" : p.Date, p.Size > 0 ? Fmt.Bytes(p.Size) : "—", p.Flag == "" ? "—" : p.Flag, p.Why == "" ? p.Type : p.Why }).ToList(); }
    }

    // ======================================================================= histórico de atualizações
    public static class UpdHistory
    {
        public static string Err = "";

        static object Inv(object o, string m, params object[] a) { return o.GetType().InvokeMember(m, BindingFlags.InvokeMethod, null, o, a); }
        static object Prop(object o, string p) { return o.GetType().InvokeMember(p, BindingFlags.GetProperty, null, o, null); }

        public static string Kind(string t)
        {
            var s = (t ?? "").ToLowerInvariant();
            if (s.Contains("security intelligence") || s.Contains("definition update") || s.Contains("informações de segurança") || s.Contains("definição") || s.Contains("kb2267602") || s.Contains("kb2461484") || s.Contains("kb4052623")) return "Antivírus (definições)";
            if (s.Contains("antimalware") || s.Contains("defender antivirus") || s.Contains("kb4052623")) return "Antivírus (programa)";
            if (s.Contains("malicious software") || s.Contains("software malicioso") || s.Contains("kb890830")) return "Ferramenta de remoção de malware";
            if (s.Contains("feature update") || s.Contains("atualização de funcionalidades") || s.Contains("atualização de recursos")) return "Nova versão do Windows";
            if (s.Contains("cumulative") || s.Contains("cumulativa")) return s.Contains(".net") ? ".NET (cumulativa)" : "Cumulativa do Windows";
            if (s.Contains(".net")) return ".NET";
            if (s.Contains("servicing stack") || s.Contains("pilha de manutenção") || s.Contains("pilha de serviço")) return "Pilha de manutenção";
            if (s.Contains("office") || s.Contains("microsoft 365")) return "Office";
            if (!Regex.IsMatch(s, @"kb\d{6,}|\d{6,}\s*kb") && (Regex.IsMatch(t ?? "", @" - .+ - ") || s.Contains("driver"))) return "Driver";
            if (s.Contains("security") || s.Contains("segurança")) return "Segurança";
            return "Atualização";
        }

        /// <summary>Data, atualização, KB, tipo, resultado (da mais recente para a mais antiga).</summary>
        public static List<string[]> Load()
        {
            Err = "";
            var l = new List<Tuple<DateTime, string[]>>(); var kbs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Exception ex = null;
            var th = new Thread(() =>
            {
                try
                {
                    var s = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session"));
                    var se = Inv(s, "CreateUpdateSearcher");
                    int n = Convert.ToInt32(Inv(se, "GetTotalHistoryCount"));
                    if (n <= 0) return;
                    var h = Inv(se, "QueryHistory", 0, Math.Min(n, 2000));
                    int c = Convert.ToInt32(Prop(h, "Count"));
                    for (int i = 0; i < c; i++)
                    {
                        var e = h.GetType().InvokeMember("Item", BindingFlags.GetProperty, null, h, new object[] { i });
                        var t = ("" + Prop(e, "Title")).Trim(); if (t == "") continue;
                        var d = ((DateTime)Prop(e, "Date")).ToLocalTime();
                        int op = Convert.ToInt32(Prop(e, "Operation")), rc = Convert.ToInt32(Prop(e, "ResultCode")), hr = Convert.ToInt32(Prop(e, "HResult"));
                        var km = Regex.Match(t, @"KB\s?(\d{6,})|(\d{6,})\s?KB", RegexOptions.IgnoreCase); var kb = km.Success ? "KB" + (km.Groups[1].Success ? km.Groups[1].Value : km.Groups[2].Value) : ""; if (kb != "" && rc == 2) kbs.Add(kb);
                        string res = rc == 2 ? (op == 2 ? "Desinstalada" : "Instalada") : rc == 3 ? "Instalada com erros" : rc == 4 ? "Falhou (0x" + hr.ToString("X8") + ")" : rc == 5 ? "Cancelada" : "Em curso";
                        l.Add(Tuple.Create(d, new[] { d.ToString("dd/MM/yyyy HH:mm"), t, kb == "" ? "—" : kb, Kind(t), res }));
                    }
                }
                catch (Exception e) { ex = e.InnerException ?? e; }
            }) { IsBackground = true };
            th.SetApartmentState(ApartmentState.STA); th.Start();
            if (!th.Join(90000)) Err = "O Windows Update não respondeu.";
            else if (ex != null) Err = "Não foi possível ler o histórico do Windows Update: " + ex.Message;
            // atualizações instaladas que o Windows Update não lista (instaladas à mão, por WSUS ou antes de uma atualização de versão)
            foreach (var q in Wmi.C("Win32_QuickFixEngineering", "HotFixID,InstalledOn,Description"))
            {
                var kb = q.S("HotFixID").ToUpperInvariant(); if (kb == "" || kbs.Contains(kb)) continue;
                DateTime d; bool ok = DateTime.TryParse(q.S("InstalledOn"), CultureInfo.InvariantCulture, DateTimeStyles.None, out d) || DateTime.TryParse(q.S("InstalledOn"), out d);
                var desc = q.S("Description");
                l.Add(Tuple.Create(ok ? d : DateTime.MinValue, new[] { ok ? d.ToString("dd/MM/yyyy") : "—", (desc == "Security Update" ? "Atualização de segurança " : desc == "Hotfix" ? "Correção " : "Atualização ") + kb + " (lista do sistema)", kb, desc == "Security Update" ? "Segurança" : "Atualização", "Instalada" }));
            }
            return l.OrderByDescending(x => x.Item1).Select(x => x.Item2).ToList();
        }
    }
}
