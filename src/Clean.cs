// Limpeza do disco, reposição da cópia de segurança, lista de pós-formatação (com programas base pelo winget) e verificação de segurança (malware e adware).
// Desenvolvido por eletropix.pt
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace HardTest
{
    // ======================================================================= limpeza do disco
    public class CleanCat
    {
        public string Name = "", Note = ""; public bool Admin, DefOn = true, Special; public double AgeH; public string Pattern = "*";
        public Func<List<string>> Paths = () => new List<string>();
        public long Bytes, Freed; public int Files, Left; public bool Denied; public string Res = "";
    }

    public static class Cleaner
    {
        public static readonly List<CleanCat> Cats = new List<CleanCat>();
        public static volatile bool Running, Scanned; public static volatile string Cur = "";
        public static string Done = "", Summary = ""; public static int Ver;

        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct RBQ { public int cbSize; public long Size, Items; }
        [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBin(string root, ref RBQ q);
        [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr h, string root, int flags);

        static string Win { get { return Environment.GetFolderPath(Environment.SpecialFolder.Windows); } }
        static string PD { get { return Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData); } }
        /// <summary>Perfis a limpar: todos em modo de administrador, senão só o atual.</summary>
        static List<string> Profs() { var me = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); return App.IsAdmin() ? Backup.Profiles().Select(p => p[1]).ToList() : new List<string> { me }; }
        static IEnumerable<string> Sub(string d, Func<string, bool> f) { try { return Directory.GetDirectories(d).Where(f).ToList(); } catch { return new string[0]; } }

        static Cleaner()
        {
            Cats.Add(new CleanCat { Name = "Ficheiros temporários", AgeH = 2, Note = "do Windows e dos programas; os usados nas últimas 2 horas ficam", Paths = () => { var l = Profs().Select(p => Path.Combine(p, @"AppData\Local\Temp")).ToList(); l.Add(Path.Combine(Win, "Temp")); return l; } });
            Cats.Add(new CleanCat
            {
                Name = "Cache dos browsers", Note = "páginas e imagens guardadas pelo Chrome, Edge, Brave e Firefox (não apaga favoritos, palavras-passe nem sessões); feche os browsers antes",
                Paths = () =>
                {
                    var l = new List<string>();
                    foreach (var p in Profs())
                    {
                        var la = Path.Combine(p, @"AppData\Local");
                        foreach (var b in new[] { @"Google\Chrome\User Data", @"Microsoft\Edge\User Data", @"BraveSoftware\Brave-Browser\User Data" })
                            foreach (var pd in Sub(Path.Combine(la, b), x => { var n = Path.GetFileName(x); return n == "Default" || n.StartsWith("Profile "); }))
                                foreach (var c in new[] { @"Cache", @"Code Cache", @"GPUCache", @"Service Worker\CacheStorage" }) l.Add(Path.Combine(pd, c));
                        foreach (var pd in Sub(Path.Combine(la, @"Mozilla\Firefox\Profiles"), x => true)) l.Add(Path.Combine(pd, "cache2"));
                    }
                    return l;
                }
            });
            Cats.Add(new CleanCat { Name = "Transferências do Windows Update", Admin = true, AgeH = 24, Note = "instaladores de atualizações já aplicadas; o Windows volta a transferir o que precisar", Paths = () => new List<string> { Path.Combine(Win, @"SoftwareDistribution\Download") } });
            Cats.Add(new CleanCat { Name = "Otimização da entrega", Admin = true, Note = "cópias de atualizações partilhadas com outros PCs", Paths = () => new List<string> { Path.Combine(Win, @"ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache") } });
            Cats.Add(new CleanCat { Name = "Relatórios de erros", Note = "relatórios de programas que falharam, já enviados ou por enviar à Microsoft", Paths = () => { var l = new List<string> { Path.Combine(PD, @"Microsoft\Windows\WER\ReportArchive"), Path.Combine(PD, @"Microsoft\Windows\WER\ReportQueue"), Path.Combine(PD, @"Microsoft\Windows\WER\Temp") }; l.AddRange(Profs().Select(p => Path.Combine(p, @"AppData\Local\Microsoft\Windows\WER"))); return l; } });
            Cats.Add(new CleanCat { Name = "Miniaturas das imagens", Pattern = "thumbcache_*.db", Note = "o Explorador volta a criá-las; as que estão em uso ficam", Paths = () => Profs().Select(p => Path.Combine(p, @"AppData\Local\Microsoft\Windows\Explorer")).ToList() });
            Cats.Add(new CleanCat { Name = "Ficheiros de despejo (dumps)", DefOn = false, Note = "a página Dumps usa-os para saber a causa dos ecrãs azuis: apague só depois de os analisar", Paths = () => { var l = new List<string> { Path.Combine(Win, "Minidump"), Path.Combine(Win, "MEMORY.DMP"), Path.Combine(Win, "LiveKernelReports") }; l.AddRange(Profs().Select(p => Path.Combine(p, @"AppData\Local\CrashDumps"))); return l; } });
            Cats.Add(new CleanCat { Name = "Reciclagem", Special = true, DefOn = false, Note = "confirme com o cliente antes: pode ter lá ficheiros que quer" });
            Cats.Add(new CleanCat { Name = "Windows.old (instalação anterior)", Special = true, DefOn = false, Note = "só serve para voltar à versão anterior do Windows; apaga-se com a Limpeza do disco do Windows (botão em cima)" });
        }

        public static bool Want(int i) { return Settings.Get("cl." + i, Cats[i].DefOn ? "1" : "0") == "1"; }

        // Percorre (ou apaga) os ficheiros de uma pasta sem seguir junções; devolve bytes e ficheiros.
        static void Walk(string dir, CleanCat c, bool del, DateTime older, ref long bytes, ref int files, ref int left, bool top)
        {
            Fs.FIND f; var h = Fs.FindFirstFileEx(Fs.L(dir) + "\\*", 1, out f, 0, IntPtr.Zero, 2);
            if (h == Fs.Bad) { if (Marshal.GetLastWin32Error() == 5) c.Denied = true; return; }
            try
            {
                do
                {
                    if (f.Name == "." || f.Name == "..") continue;
                    var p = dir + "\\" + f.Name;
                    if ((f.Attr & Fs.Dir) != 0)
                    {
                        if ((f.Attr & Fs.Reparse) != 0) continue;
                        Walk(p, c, del, older, ref bytes, ref files, ref left, false);
                        if (del) try { Directory.Delete(Fs.L(p)); } catch { }   // só sai se ficou vazia
                        continue;
                    }
                    if (c.Pattern != "*" && !Like(f.Name, c.Pattern)) continue;
                    long sz = ((long)f.SizeHigh << 32) | f.SizeLow;
                    var wt = DateTime.FromFileTime(f.Written);
                    if (wt > older) { left++; continue; }
                    if (del)
                    {
                        try { if ((f.Attr & 1) != 0) File.SetAttributes(Fs.L(p), FileAttributes.Normal); File.Delete(Fs.L(p)); bytes += sz; files++; }
                        catch { left++; }
                    }
                    else { bytes += sz; files++; }
                }
                while (Fs.FindNextFile(h, out f));
            }
            finally { Fs.FindClose(h); }
        }

        static bool Like(string n, string pat) { return Regex.IsMatch(n, "^" + Regex.Escape(pat).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.IgnoreCase); }

        static void One(CleanCat c, bool del)
        {
            long b = 0; int n = 0, left = 0; c.Denied = false;
            var older = c.AgeH > 0 ? DateTime.Now.AddHours(-c.AgeH) : DateTime.MaxValue;
            if (c.Name == "Reciclagem")
            {
                var q = new RBQ { cbSize = Marshal.SizeOf(typeof(RBQ)) };
                if (SHQueryRecycleBin(null, ref q) == 0) { b = q.Size; n = (int)q.Items; }
                if (del && n > 0) { if (SHEmptyRecycleBin(IntPtr.Zero, null, 7) == 0) { c.Freed = b; c.Files = 0; c.Bytes = 0; c.Res = Fmt.Bytes(b) + " libertados"; } else c.Res = "não foi possível esvaziar"; return; }
            }
            else if (c.Name.StartsWith("Windows.old"))
            {
                var d = Path.Combine(Path.GetPathRoot(Win), "Windows.old");
                if (Directory.Exists(d)) { Walk(d, c, false, DateTime.MaxValue, ref b, ref n, ref left, true); if (b == 0 && c.Denied) c.Res = "existe (tamanho só com administrador)"; }
                if (del) { c.Res = "use a Limpeza do disco do Windows"; return; }
            }
            else
                foreach (var p in c.Paths())
                {
                    Cur = p;
                    if (File.Exists(p)) { try { var fi = new FileInfo(p); if (del) { fi.Delete(); } b += fi.Length; n++; } catch (UnauthorizedAccessException) { c.Denied = true; } catch { left++; } }
                    else if (Directory.Exists(p)) Walk(p, c, del, older, ref b, ref n, ref left, true);
                }
            if (del) { c.Freed = b; c.Left = left; c.Res = Fmt.Bytes(b) + " libertados" + (left > 0 ? " · " + left + " em uso ou recentes ficaram" : "") + (c.Denied && !App.IsAdmin() ? " · parte precisa de administrador" : ""); }
            else { c.Bytes = b; c.Files = n; c.Res = c.Denied && !App.IsAdmin() ? (c.Admin ? "precisa de administrador" : "parte precisa de administrador") : ""; }
        }

        public static void Scan()
        {
            if (Running) return; Running = true;
            try { foreach (var c in Cats) { c.Freed = 0; One(c, false); Ver++; } Scanned = true; long t = Cats.Where((c, i) => Want(i)).Sum(c => c.Bytes); Summary = "Pode libertar " + Fmt.Bytes(t) + " com o que está escolhido (total encontrado: " + Fmt.Bytes(Cats.Sum(c => c.Bytes)) + ")."; }
            catch (Exception e) { Summary = e.Message; }
            finally { Running = false; Cur = ""; Ver++; }
        }

        public static void Clean()
        {
            if (Running) return; Running = true;
            long free0 = Fs.Free(Path.GetPathRoot(Win));
            try
            {
                for (int i = 0; i < Cats.Count; i++) if (Want(i)) { One(Cats[i], true); Ver++; }
                long freed = Cats.Sum(c => c.Freed), gain = Fs.Free(Path.GetPathRoot(Win)) - free0;
                Summary = "Limpeza feita: " + Fmt.Bytes(freed) + " libertados" + (gain > 0 ? " (espaço livre no disco do sistema: +" + Fmt.Bytes(gain) + ")" : "") + ".";
                Done = "Limpeza do disco: " + Fmt.Bytes(freed) + " libertados (" + string.Join(", ", Cats.Where(c => c.Freed > 0).Select(c => c.Name.ToLowerInvariant()).ToArray()) + ")";
                Log.Add("INFO", "Limpeza", Summary + " " + string.Join("; ", Cats.Where(c => c.Res != "").Select(c => c.Name + ": " + c.Res).ToArray()));
                foreach (var c in Cats) One(c, false);   // tamanhos depois da limpeza
                foreach (var c in Cats) if (c.Freed > 0) c.Res = Fmt.Bytes(c.Freed) + " libertados" + (c.Left > 0 ? " · " + c.Left + " em uso ou recentes ficaram" : "");
            }
            catch (Exception e) { Summary = e.Message; }
            finally { Running = false; Cur = ""; Ver++; }
        }
    }

    public class CleanPage : Page
    {
        readonly Note nt = new Note { Visible = true };
        readonly BoxP bx = new BoxP();
        readonly Grid grid = new Grid();
        readonly Btn scan, go, cm;
        int ver = -1; bool started;

        public CleanPage()
        {
            Key = "clean"; Title = "Limpeza do disco"; Icon = "clean";
            scan = new Btn("Analisar", (o, e) => { if (!Cleaner.Running) new Thread(Cleaner.Scan) { IsBackground = true }.Start(); });
            go = new Btn("Limpar escolhidos", (o, e) => Go()).Primary();
            cm = new Btn("Limpeza do disco do Windows", (o, e) => { try { Process.Start(Path.Combine(Environment.SystemDirectory, "cleanmgr.exe"), "/d " + Path.GetPathRoot(Environment.SystemDirectory).TrimEnd('\\')); } catch (Exception x) { nt.Text = x.Message; } });
            bx.Controls.Add(grid); Controls.AddRange(new Control[] { scan, go, cm, nt, bx });
            grid.CellDoubleClick += (o, e) => { if (e.RowIndex < 0 || Cleaner.Running) return; int i = grid.Orig(e.RowIndex); if (i < 0) return; Settings.Set("cl." + i, Cleaner.Want(i) ? "0" : "1"); ver = -1; Tick(); };
            nt.Text = "Duplo clique numa linha para escolher o que limpar. Não apaga documentos, fotografias nem favoritos. Em modo de administrador limpa também as pastas do Windows e os outros utilizadores.";
        }

        void Go()
        {
            if (Cleaner.Running) return;
            if (!Cleaner.Scanned) { new Thread(Cleaner.Scan) { IsBackground = true }.Start(); return; }
            var sel = Cleaner.Cats.Where((c, i) => Cleaner.Want(i)).ToList();
            if (sel.Count == 0) { Msg.Show(FindForm(), "Não há nada escolhido. Faça duplo clique nas linhas a limpar.", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            if (Msg.Show(FindForm(), "Apagar " + Fmt.Bytes(sel.Sum(c => c.Bytes)) + "?\n\n" + string.Join("\n", sel.Select(c => "• " + c.Name + " (" + Fmt.Bytes(c.Bytes) + ")").ToArray()) + (sel.Any(c => c.Name.StartsWith("Cache dos")) ? "\n\nFeche os browsers antes de continuar." : "") + (sel.Any(c => c.Name == "Reciclagem") ? "\n\nA Reciclagem não pode ser recuperada depois." : ""), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            new Thread(Cleaner.Clean) { IsBackground = true }.Start();
        }

        protected override void Lay()
        {
            int m = UI.S(18), g = UI.S(10), x = Width - m;
            foreach (var b in new[] { go, scan, cm }) { x -= b.Width; b.Location = new Point(x, UI.S(12)); x -= UI.S(6); }
            int w = Width - 2 * m, y = UI.S(54);
            nt.SetBounds(m, y, w, UI.S(48)); y += UI.S(48) + g;
            bx.SetBounds(m, y, w, Height - y - UI.S(14)); grid.SetBounds(UI.S(8), UI.S(8), w - UI.S(16), bx.Height - UI.S(16));
        }

        public override void Shown2() { if (!started) { started = true; if (!Cleaner.Scanned) new Thread(Cleaner.Scan) { IsBackground = true }.Start(); } ver = -1; Tick(); }

        public override void Tick()
        {
            scan.Enabled = go.Enabled = !Cleaner.Running;
            if (Cleaner.Running) nt.Text = (Cleaner.Scanned ? "A limpar… " : "A analisar… ") + Cleaner.Cur;
            if (ver == Cleaner.Ver) return; ver = Cleaner.Ver;
            var l = Cleaner.Cats.Select((c, i) => new[] { Cleaner.Want(i) ? "Sim" : "—", c.Name, c.Special && c.Bytes == 0 && c.Res != "" ? "—" : Fmt.Bytes(c.Bytes), c.Files == 0 ? "—" : c.Files.ToString("N0", App.Pt), c.Res != "" ? c.Res + " · " + c.Note : c.Note }).ToList();
            grid.Fill(new[] { "Limpar#45", "O quê#170", "Tamanho#70", "Ficheiros#60", "Nota#420" }, l);
            if (!Cleaner.Running && Cleaner.Summary != "") { nt.Text = Cleaner.Summary + " Duplo clique numa linha para a escolher ou tirar."; }
        }
    }

    // ======================================================================= repor a cópia de segurança
    public static class Restore
    {
        public static volatile bool Running; public static volatile string Phase = "", Cur = "";
        public static long Total, DoneB; public static int Files, Skipped, Renamed, Errors, Bm; public static string Summary = "", Done = ""; public static int Ver;
        public static readonly List<string> Problems = new List<string>();
        class It { public string Src, Dst; public long Size; }

        /// <summary>Sobe a partir da pasta escolhida até encontrar a raiz da cópia (Copia_…).</summary>
        public static string FindRoot(string p)
        {
            for (int i = 0; i < 4 && !string.IsNullOrEmpty(p); i++, p = Path.GetDirectoryName(p))
                if (File.Exists(Path.Combine(p, "lista.csv")) || File.Exists(Path.Combine(p, "relatorio.txt")) || Users(p).Count > 0) return p;
            return null;
        }

        public static List<string> Users(string root)
        {
            try { return Directory.GetDirectories(root).Where(d => Path.GetFileName(d) != "Sistema" && Backup.Cats.Any(c => Directory.Exists(Path.Combine(d, c)))).Select(Path.GetFileName).ToList(); }
            catch { return new List<string>(); }
        }

        [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, int flags, IntPtr tok, out IntPtr path);
        static string Downloads() { IntPtr p; if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out p) == 0) { var s = Marshal.PtrToStringUni(p); Marshal.FreeCoTaskMem(p); return s; } return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"); }
        static string Desk { get { return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory); } }
        public static string OldFav { get { return Path.Combine(Desk, "Favoritos do PC antigo"); } }

        static string Target(int cat)
        {
            switch (cat)
            {
                case 0: return Desk;
                case 1: return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                case 2: return Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                case 3: return Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
                case 4: return Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
                case 5: return Downloads();
                case 7: return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Ficheiros do Outlook");
            }
            return null;
        }

        static void Files0(string dir, string rel, List<KeyValuePair<string, string>> into)
        {
            try
            {
                foreach (var f in Directory.GetFiles(dir)) into.Add(new KeyValuePair<string, string>(f, rel + Path.GetFileName(f)));
                foreach (var d in Directory.GetDirectories(dir)) if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) == 0) Files0(d, rel + Path.GetFileName(d) + "\\", into);
            }
            catch (Exception e) { lock (Problems) Problems.Add(dir + " — " + e.Message); }
        }

        /// <summary>O que vai ser reposto: ficheiros e favoritos dos browsers a converter.</summary>
        static List<It> Plan(string root, string user, List<string> bookmarks)
        {
            var l = new List<It>();
            for (int c = 0; c < Backup.Cats.Length; c++)
            {
                var src = Path.Combine(root, user, Backup.Cats[c]); if (!Directory.Exists(src)) continue;
                var fl = new List<KeyValuePair<string, string>>(); Files0(src, "", fl);
                foreach (var f in fl)
                {
                    var rel = f.Value; string dst;
                    if (c == 6)
                    {
                        if (Path.GetFileName(rel) == "Bookmarks" && rel.Contains("\\")) { bookmarks.Add(f.Key); continue; }
                        dst = rel.StartsWith("Internet Explorer\\") ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Favorites), rel.Substring(18)) : Path.Combine(OldFav, rel);
                    }
                    else
                    {
                        if (rel.StartsWith("OneDrive", StringComparison.OrdinalIgnoreCase) && rel.Contains("\\")) rel = rel.Substring(rel.IndexOf('\\') + 1);   // cópia da pasta do OneDrive: junta à pasta normal
                        dst = Path.Combine(Target(c), rel);
                    }
                    long sz = 0; try { sz = new FileInfo(f.Key).Length; } catch { }
                    l.Add(new It { Src = f.Key, Dst = dst, Size = sz });
                }
            }
            return l;
        }

        public static string Preview(string root, string user, out long bytes)
        {
            var bm = new List<string>(); var l = Plan(root, user, bm); bytes = l.Sum(x => x.Size);
            return l.Count + " ficheiros (" + Fmt.Bytes(bytes) + ")" + (bm.Count > 0 ? " e " + bm.Count + " lista(s) de favoritos" : "");
        }

        /// <summary>Converte os favoritos do Chrome/Edge/Brave/Opera (JSON) para HTML, que qualquer browser importa.</summary>
        public static string BookmarksHtml(string file)
        {
            var js = new JavaScriptSerializer { MaxJsonLength = 64 << 20 };
            var root = js.DeserializeObject(File.ReadAllText(file, Encoding.UTF8)) as Dictionary<string, object>;
            var sb = new StringBuilder("<!DOCTYPE NETSCAPE-Bookmark-file-1>\r\n<META HTTP-EQUIV=\"Content-Type\" CONTENT=\"text/html; charset=UTF-8\">\r\n<TITLE>Bookmarks</TITLE>\r\n<H1>Bookmarks</H1>\r\n<DL><p>\r\n");
            Action<Dictionary<string, object>, int> node = null;
            node = (n, d) =>
            {
                var ind = new string(' ', d * 4); string type = "" + (n.ContainsKey("type") ? n["type"] : ""), name = WebUtility.HtmlEncode("" + (n.ContainsKey("name") ? n["name"] : ""));
                if (type == "url") sb.Append(ind + "<DT><A HREF=\"" + WebUtility.HtmlEncode("" + n["url"]) + "\">" + name + "</A>\r\n");
                else if (n.ContainsKey("children"))
                {
                    sb.Append(ind + "<DT><H3>" + name + "</H3>\r\n" + ind + "<DL><p>\r\n");
                    foreach (var c in (IEnumerable)n["children"]) { var cd = c as Dictionary<string, object>; if (cd != null) node(cd, d + 1); }
                    sb.Append(ind + "</DL><p>\r\n");
                }
            };
            object roots; if (root != null && root.TryGetValue("roots", out roots) && roots is Dictionary<string, object>)
                foreach (var k in new[] { "bookmark_bar", "other", "synced" }) { object r; if (((Dictionary<string, object>)roots).TryGetValue(k, out r) && r is Dictionary<string, object>) node((Dictionary<string, object>)r, 1); }
            return sb.Append("</DL><p>\r\n").ToString();
        }

        public static void Run(string root, string user, bool wifi)
        {
            if (Running || Backup.Running) return;
            Running = true; Backup.Cancel = false; Files = Skipped = Renamed = Errors = Bm = 0; DoneB = 0; Summary = ""; lock (Problems) Problems.Clear();
            var t0 = DateTime.Now;
            try
            {
                Phase = "A preparar"; Ver++;
                var bm = new List<string>(); var l = Plan(root, user, bm); Total = l.Sum(x => x.Size);
                var buf = new byte[1 << 20]; var made = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                Phase = "A repor";
                foreach (var x in l)
                {
                    if (Backup.Cancel) break;
                    Cur = x.Dst; Ver++;
                    var dst = x.Dst;
                    if (File.Exists(dst))
                    {
                        long ex = 0; try { ex = new FileInfo(dst).Length; } catch { }
                        if (ex == x.Size) { Skipped++; DoneB += x.Size; continue; }   // já lá está
                        var b = Path.Combine(Path.GetDirectoryName(dst), Path.GetFileNameWithoutExtension(dst) + " (PC antigo)" + Path.GetExtension(dst));
                        if (File.Exists(b)) { Skipped++; DoneB += x.Size; continue; }
                        dst = b; Renamed++;
                    }
                    var dd = Path.GetDirectoryName(dst); if (made.Add(dd)) Fs.MkDirs(dd);
                    byte[] h; var err = Backup.CopyOne(x.Src, dst, buf, out h);
                    if (err == null) { string e2; var v = Backup.HashFile(dst, out e2); if (v == null || !v.SequenceEqual(h)) err = e2 ?? "a cópia ficou diferente do original"; }
                    if (err != null) { Errors++; lock (Problems) Problems.Add(x.Src + " — " + err); } else Files++;
                    DoneB += x.Size;
                }
                if (!Backup.Cancel && bm.Count > 0)
                {
                    Fs.MkDirs(OldFav);
                    foreach (var f in bm)
                        try { var name = Path.GetFileName(Path.GetDirectoryName(f)); File.WriteAllText(Path.Combine(OldFav, "Favoritos " + name + ".html"), BookmarksHtml(f), new UTF8Encoding(false)); Bm++; }
                        catch (Exception e) { lock (Problems) Problems.Add(f + " — " + e.Message); }
                    if (Bm > 0) File.WriteAllText(Path.Combine(OldFav, "LEIA-ME.txt"), "Favoritos do PC antigo. Para os pôr no browser:\r\n- Chrome / Edge / Brave: menu > Favoritos > Importar favoritos e definições > Ficheiro HTML de marcadores.\r\n- Firefox: Biblioteca (Ctrl+Shift+O) > Importar e cópia de segurança > Importar marcadores de HTML.\r\nOs ficheiros places.sqlite (Firefox) substituem-se na pasta do perfil com o Firefox fechado.", new UTF8Encoding(true));
                }
                string wf = "";
                var wd = Path.Combine(root, "Sistema", "Redes Wi-Fi");
                if (wifi && !Backup.Cancel && Directory.Exists(wd)) { Phase = "A repor as redes Wi-Fi"; Ver++; wf = Backup.RestoreWifi(wd); }
                Summary = (Backup.Cancel ? "Reposição interrompida: " : "Cópia reposta: ") + Files + " ficheiros (" + Fmt.Bytes(DoneB) + ") verificados" + (Skipped > 0 ? ", " + Skipped + " já existiam" : "") + (Renamed > 0 ? ", " + Renamed + " com outro nome «(PC antigo)» porque já havia um diferente" : "") + (Errors > 0 ? ", " + Errors + " com erro" : "") + (Bm > 0 ? ", " + Bm + " lista(s) de favoritos em «Favoritos do PC antigo» no Ambiente de trabalho" : "") + (wf != "" ? ". " + wf : "") + " · " + Fmt.Time(DateTime.Now - t0);
                if (!Backup.Cancel) Done = "Dados do cliente repostos no PC (" + Files + " ficheiros, " + Fmt.Bytes(DoneB) + ")";
                Log.Add(Errors > 0 ? "AVISO" : "INFO", "Repor cópia", Summary + " · origem " + root + " · utilizador " + user);
            }
            catch (Exception e) { Summary = "A reposição parou: " + e.Message; Log.Add("ERRO", "Repor cópia", e.Message); }
            finally { Running = false; Phase = ""; Cur = ""; Ver++; }
        }
    }

    // ======================================================================= pós-formatação
    public static class PostInst
    {
        public const string DefApps = "Google.Chrome|Google Chrome|Google Chrome;Mozilla.Firefox|Mozilla Firefox|Mozilla Firefox;7zip.7zip|7-Zip|7-Zip;VideoLAN.VLC|VLC media player|VLC;Adobe.Acrobat.Reader.64-bit|Adobe Acrobat Reader|Adobe Acrobat;AnyDesk.AnyDesk|AnyDesk (apoio remoto)|AnyDesk";
        public static volatile bool Busy; public static string Cur = "", Done = ""; public static int Ver;
        public static readonly List<string> Installed = new List<string>();
        static List<Prog> progs; static DateTime progsAt;

        /// <summary>id winget, nome, texto a procurar nos programas instalados.</summary>
        public static List<string[]> Apps() { return Settings.Get("post.apps", DefApps).Split(';').Select(x => x.Split('|')).Where(x => x[0].Trim() != "").Select(x => new[] { x[0].Trim(), x.Length > 1 ? x[1].Trim() : x[0].Trim(), x.Length > 2 && x[2].Trim() != "" ? x[2].Trim() : (x.Length > 1 ? x[1].Trim() : x[0].Trim()) }).ToList(); }
        public static bool Want(string id) { return Settings.Get("post.sel." + id, id == "Mozilla.Firefox" ? "0" : "1") == "1"; }

        public static List<Prog> Progs(bool fresh) { if (fresh || progs == null || (DateTime.Now - progsAt).TotalMinutes > 5) { try { progs = Programs.List(); } catch { progs = new List<Prog>(); } progsAt = DateTime.Now; } return progs; }
        public static bool Has(string match) { return Progs(false).Any(p => p.Name.IndexOf(match, StringComparison.OrdinalIgnoreCase) >= 0); }

        public static string Winget { get { var p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe"); return File.Exists(p) ? p : null; } }

        static int Exec(string exe, string args, StringBuilder o)
        {
            var si = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 };
            using (var p = Process.Start(si))
            {
                p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (o) o.AppendLine(e.Data); };
                p.BeginErrorReadLine();
                string s2; while ((s2 = p.StandardOutput.ReadLine()) != null) { var t = s2.Trim(); if (t.Length > 2 && !Regex.IsMatch(t, @"^[\-\\|/█▒ ]+$") && !t.Contains("█")) lock (o) o.AppendLine(t); }
                p.WaitForExit(); return p.ExitCode;
            }
        }

        /// <summary>Instala pelo winget os programas escolhidos que ainda não existem.</summary>
        public static void Install(List<string[]> apps)
        {
            if (Busy) return; Busy = true;
            var ok = new List<string>(); var bad = new List<string>();
            try
            {
                var w = Winget;
                if (w == null) { Cur = "O winget não existe neste Windows: atualize o «Instalador de Aplicações» na Microsoft Store e tente outra vez."; return; }
                foreach (var a in apps)
                {
                    Cur = "A instalar " + a[1] + "… (" + (ok.Count + bad.Count + 1) + " de " + apps.Count + ")"; Ver++;
                    var o = new StringBuilder(); int ec;
                    try { ec = Exec(w, "install --id " + a[0] + " -e --silent --accept-package-agreements --accept-source-agreements --disable-interactivity", o); }
                    catch (Exception e) { ec = -1; o.Append(e.Message); }
                    Log.Add(ec == 0 ? "INFO" : "AVISO", "Pós-formatação", a[1] + ": código 0x" + ec.ToString("X8") + " · " + o.ToString().Replace("\r", "").Replace("\n", " | ").Trim());
                    if (ec == 0 || ec == unchecked((int)0x8A15002B) || ec == unchecked((int)0x8A150061)) { ok.Add(a[1]); lock (Installed) Installed.Add(a[1]); }
                    else bad.Add(a[1] + (ec == unchecked((int)0x8A150014) ? " (não encontrado no winget)" : ec == unchecked((int)0x8A15000F) || ec == unchecked((int)0x8A150008) ? " (sem internet?)" : ""));
                }
                Progs(true);
                Cur = (ok.Count > 0 ? "Instalados: " + string.Join(", ", ok.ToArray()) + ". " : "") + (bad.Count > 0 ? "Falharam: " + string.Join(", ", bad.ToArray()) + " (veja o Log do teste)." : "");
                lock (Installed) if (Installed.Count > 0) Done = "Programas instalados: " + string.Join(", ", Installed.Distinct().ToArray());
            }
            finally { Busy = false; Ver++; }
        }

        /// <summary>Lista de verificação: item, estado, detalhe, como resolver.</summary>
        public static List<string[]> Check()
        {
            var l = new List<string[]>();
            Func<string, string[]> W = item => WinState.Rows.FirstOrDefault(r => r[1] == item);
            var a = W("Ativação"); l.Add(a == null ? new[] { "Windows ativado", "—", "a verificar…", "" } : new[] { "Windows ativado", a[3] == "OK" ? "Passou" : "Falhou", a[2], a[3] == "OK" ? "" : "Definições > Sistema > Ativação; a chave da BIOS está em Estado do Windows" });
            var u = W("Atualizações pendentes"); l.Add(u == null ? new[] { "Atualizações do Windows", "—", "a verificar…", "" } : new[] { "Atualizações do Windows", u[3] == "OK" ? "Passou" : u[3] == "" ? "—" : "Aviso", u[2], u[3] == "OK" ? "" : "instale no Windows Update e reinicie até não haver mais" });
            int dp = -1; try { dp = Drivers.Problems().Count; } catch { }
            l.Add(new[] { "Drivers", dp == 0 ? "Passou" : dp > 0 ? "Falhou" : "—", dp == 0 ? "todos os dispositivos têm driver" : dp > 0 ? dp + " dispositivo(s) sem driver ou com erro" : "não verificado", dp > 0 ? "página Drivers: repor a cópia dos drivers ou procurar no site do fabricante" : "" });
            var av = WinState.Rows.Where(r => r[1] == "Antivírus" && !r[2].Contains("registo antigo")).ToList();
            l.Add(av.Count == 0 ? new[] { "Antivírus", "—", "a verificar…", "" } : new[] { "Antivírus", av.Any(r => r[3] == "OK") ? "Passou" : "Aviso", string.Join(" · ", av.Select(r => r[2]).ToArray()), av.Any(r => r[3] == "OK") ? "" : "ligue o Windows Defender ou instale o antivírus do cliente" });
            bool rp = false; try { using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore")) rp = k != null && Convert.ToInt32(k.GetValue("RPSessionInterval", 0)) == 1; } catch { }
            l.Add(new[] { "Restauro do sistema", rp ? "Passou" : "Aviso", rp ? "ligado" : "desligado", rp ? "" : "botão Proteção do sistema > C: > Configurar > Ativar (5 a 10%)" });
            var pc = Environment.MachineName; bool auto = Regex.IsMatch(pc, @"^(DESKTOP|LAPTOP|WIN)-[A-Z0-9]{6,}$", RegexOptions.IgnoreCase);
            l.Add(new[] { "Nome do computador", auto ? "Aviso" : "Passou", pc + (auto ? " (nome automático do Windows)" : ""), auto ? "Definições > Sistema > Acerca de > Mudar o nome deste PC" : "" });
            var apps = Apps(); int have = apps.Count(x => Has(x[2]));
            l.Add(new[] { "Programas base", have == apps.Count ? "Passou" : "Aviso", have + " de " + apps.Count + " instalados" + (have < apps.Count ? " · faltam " + string.Join(", ", apps.Where(x => !Has(x[2])).Select(x => x[1]).ToArray()) : ""), have < apps.Count ? "escolha-os na lista em baixo e carregue em Instalar" : "" });
            l.Add(new[] { "Dados do cliente", Restore.Done != "" ? "Passou" : "—", Restore.Done != "" ? Restore.Done : "ainda não repostos nesta sessão", Restore.Done != "" ? "" : "botão Repor cópia de segurança" });
            int pr = -1; try { pr = Printers.List().Count(p => !Regex.IsMatch(p[0] + " " + p[5], "PDF|XPS|Fax|OneNote|Send To", RegexOptions.IgnoreCase)); } catch { }
            l.Add(new[] { "Impressora", pr > 0 ? "Passou" : "—", pr > 0 ? pr + " instalada(s)" : pr == 0 ? "nenhuma instalada" : "não verificado", pr == 0 ? "se o cliente tem impressora, instale o driver do fabricante" : "" });
            return l;
        }
    }

    public class PostPage : Page
    {
        readonly Note nt = new Note { Visible = true };
        readonly BoxP bc = new BoxP("Lista de verificação"), ba = new BoxP("Programas base (winget)");
        readonly Grid gc = new Grid(), ga = new Grid();
        readonly Btn restore, recheck, prot, install, edit;
        readonly Bar bar = new Bar();
        int verW = -1, verP = -1, verR = -1; bool started, checking; List<string[]> apps = new List<string[]>();

        public PostPage()
        {
            Key = "post"; Title = "Pós-formatação"; Icon = "post";
            restore = new Btn("Repor cópia de segurança…", (o, e) => DoRestore()).Primary();
            recheck = new Btn("Verificar de novo", (o, e) => { WinState.Reload(); PostInst.Progs(true); Check(); });
            prot = new Btn("Proteção do sistema", (o, e) => { try { Process.Start(Path.Combine(Environment.SystemDirectory, "SystemPropertiesProtection.exe")); } catch (Exception x) { nt.Text = x.Message; } });
            install = new Btn("Instalar escolhidos", (o, e) => Install()).Primary();
            edit = new Btn("Editar lista", (o, e) => Edit());
            foreach (var b in new[] { recheck, prot }) bc.Controls.Add(b);
            foreach (var b in new[] { install, edit }) ba.Controls.Add(b);
            bc.Controls.Add(gc); ba.Controls.Add(ga);
            Controls.AddRange(new Control[] { restore, nt, bc, ba, bar });
            bar.Visible = false;
            ga.CellDoubleClick += (o, e) => { if (e.RowIndex < 0 || PostInst.Busy) return; int i = ga.Orig(e.RowIndex); if (i < 0 || i >= apps.Count) return; var id = apps[i][0]; Settings.Set("post.sel." + id, PostInst.Want(id) ? "0" : "1"); FillApps(); };
            nt.Text = "Depois de instalar o Windows: confirme a lista, reponha os dados do cliente e instale os programas base. Duplo clique num programa para o escolher.";
        }

        void Check()
        {
            if (checking) return; checking = true;
            ThreadPool.QueueUserWorkItem(_ => { List<string[]> l; try { l = PostInst.Check(); } catch (Exception e) { l = new List<string[]> { new[] { "Erro", "Falhou", e.Message, "" } }; } try { BeginInvoke(new Action(() => { checking = false; gc.Fill(new[] { "Item#120", "Estado#55", "Detalhe#300", "Como resolver#300" }, l); FillApps(); })); } catch { checking = false; } });
        }

        void FillApps()
        {
            apps = PostInst.Apps();
            ga.Fill(new[] { "Instalar#50", "Programa#150", "Estado#80", "ID winget#200" }, apps.Select(a => { bool h = PostInst.Has(a[2]); return new[] { h ? "—" : PostInst.Want(a[0]) ? "Sim" : "Não", a[1], h ? "Instalado" : "Por instalar", a[0] }; }).ToList());
        }

        void Install()
        {
            if (PostInst.Busy) return;
            var todo = PostInst.Apps().Where(a => PostInst.Want(a[0]) && !PostInst.Has(a[2])).ToList();
            if (todo.Count == 0) { Msg.Show(FindForm(), "Não há programas por instalar escolhidos.", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            if (PostInst.Winget == null) { Msg.Show(FindForm(), "O winget não existe neste Windows.\n\nAbra a Microsoft Store, atualize o «Instalador de Aplicações» (App Installer) e tente outra vez.", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            if (Msg.Show(FindForm(), "Instalar pelo winget (precisa de internet)?\n\n" + string.Join("\n", todo.Select(a => "• " + a[1]).ToArray()) + "\n\nSem administrador, o Windows pode pedir autorização para cada programa.", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            new Thread(() => PostInst.Install(todo)) { IsBackground = true, Name = "winget" }.Start();
        }

        void Edit()
        {
            using (var f = new Form { Text = "Programas base", Size = new Size(UI.S(640), UI.S(420)), StartPosition = FormStartPosition.CenterParent, BackColor = UI.Card, ForeColor = UI.Ink, Font = UI.F(9f), MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.FixedDialog })
            {
                var lb = new Label { Text = "Um programa por linha: ID do winget | nome | texto a procurar nos programas instalados. Procure IDs em winget.run ou com «winget search nome».", Dock = DockStyle.Top, Height = UI.S(44), Padding = new Padding(UI.S(10), UI.S(8), UI.S(10), 0) };
                var tb = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, Font = new Font("Consolas", 9.5f), Dock = DockStyle.Fill, BackColor = UI.P2, ForeColor = UI.Ink, BorderStyle = BorderStyle.FixedSingle, WordWrap = false };
                tb.Text = string.Join("\r\n", PostInst.Apps().Select(a => a[0] + " | " + a[1] + " | " + a[2]).ToArray());
                var bp = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = UI.S(50), FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(UI.S(8)), BackColor = UI.Card };
                var cancel = new Btn("Cancelar", (o, e) => f.DialogResult = DialogResult.Cancel); var def = new Btn("Lista inicial", (o, e) => tb.Text = string.Join("\r\n", PostInst.DefApps.Split(';').Select(x => x.Replace("|", " | ")).ToArray())); var ok = new Btn("OK", (o, e) => f.DialogResult = DialogResult.OK).Primary();
                bp.Controls.AddRange(new Control[] { cancel, ok, def });
                f.Controls.Add(tb); f.Controls.Add(bp); f.Controls.Add(lb);
                if (f.ShowDialog(FindForm()) != DialogResult.OK) return;
                var v = string.Join(";", tb.Lines.Select(x => x.Replace(";", ",").Trim()).Where(x => x != "").Select(x => string.Join("|", x.Split('|').Select(y => y.Trim()).ToArray())).ToArray());
                Settings.Set("post.apps", v == "" ? PostInst.DefApps : v); FillApps();
            }
        }

        void DoRestore()
        {
            if (Restore.Running) { if (Msg.Show(FindForm(), "Parar a reposição?", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) Backup.Cancel = true; return; }
            if (Backup.Running) { Msg.Show(FindForm(), "Há uma cópia de segurança a correr.", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            string root;
            using (var d = new FolderBrowserDialog { Description = Lang.T("Escolha a pasta da cópia (Copia_<PC>_…), por exemplo no disco externo:"), ShowNewFolderButton = false, SelectedPath = Settings.Get("bak.dest") })
            { if (d.ShowDialog(FindForm()) != DialogResult.OK) return; root = Restore.FindRoot(d.SelectedPath); }
            if (root == null) { Msg.Show(FindForm(), "Essa pasta não é uma cópia feita pelo " + App.Name + " (não tem as pastas dos utilizadores nem a lista.csv).", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            var us = Restore.Users(root);
            if (us.Count == 0) { Msg.Show(FindForm(), "A cópia não tem dados de utilizadores.", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            var user = us[0];
            if (us.Count > 1)
                using (var f = new Form { Text = "Repor cópia", Size = new Size(UI.S(420), UI.S(170)), StartPosition = FormStartPosition.CenterParent, BackColor = UI.Card, ForeColor = UI.Ink, Font = UI.F(9f), MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.FixedDialog })
                {
                    var lb = new Label { Text = "A cópia tem vários utilizadores. Qual repor neste utilizador (" + Environment.UserName + ")?", Location = new Point(UI.S(12), UI.S(12)), Size = new Size(UI.S(390), UI.S(36)) };
                    var cb = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(UI.S(12), UI.S(52)), Width = UI.S(380) }; cb.Items.AddRange(us.ToArray()); cb.SelectedIndex = Math.Max(0, us.FindIndex(x => string.Equals(x, Environment.UserName, StringComparison.OrdinalIgnoreCase)));
                    var ok = new Btn("OK", (o, e) => f.DialogResult = DialogResult.OK).Primary(); ok.Location = new Point(UI.S(300), UI.S(88));
                    f.Controls.AddRange(new Control[] { lb, cb, ok });
                    if (f.ShowDialog(FindForm()) != DialogResult.OK) return; user = "" + cb.SelectedItem;
                }
            long bytes; var pv = Restore.Preview(root, user, out bytes);
            long free = Fs.Free(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            if (free >= 0 && free < bytes + (256L << 20)) { Msg.Show(FindForm(), "Não há espaço: são precisos " + Fmt.Bytes(bytes) + " e há " + Fmt.Bytes(free) + " livres.", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            bool wifi = Directory.Exists(Path.Combine(root, "Sistema", "Redes Wi-Fi"));
            if (Msg.Show(FindForm(), "Repor " + pv + " de «" + user + "» nas pastas de " + Environment.UserName + " (Ambiente de trabalho, Documentos, Imagens…)?" + (wifi ? "\n\nTambém repõe as redes Wi-Fi guardadas." : "") + "\n\nNada é apagado: ficheiros iguais são saltados e, se já existir um diferente com o mesmo nome, o da cópia fica com «(PC antigo)» no nome.", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            new Thread(() => Restore.Run(root, user, wifi)) { IsBackground = true, Name = "repor cópia" }.Start();
        }

        protected override void Lay()
        {
            int m = UI.S(18), g = UI.S(10), w = Width - 2 * m, y = UI.S(54);
            restore.Location = new Point(Width - m - restore.Width, UI.S(12));
            nt.SetBounds(m, y, w, UI.S(48)); y += UI.S(48);
            bar.SetBounds(m, y + UI.S(2), w, UI.S(6)); y += g;
            int h = Height - y - UI.S(14), ch = (int)(h * .55);
            bc.SetBounds(m, y, w, ch); ba.SetBounds(m, y + ch + g, w, h - ch - g);
            int x = w - UI.S(10); foreach (var b in new[] { recheck, prot }) { b.Height = UI.S(28); x -= b.Width; b.Location = new Point(x, UI.S(5)); x -= UI.S(6); }
            x = w - UI.S(10); foreach (var b in new[] { install, edit }) { b.Height = UI.S(28); x -= b.Width; b.Location = new Point(x, UI.S(5)); x -= UI.S(6); }
            gc.SetBounds(UI.S(8), UI.S(40), w - UI.S(16), ch - UI.S(48)); ga.SetBounds(UI.S(8), UI.S(40), w - UI.S(16), ba.Height - UI.S(48));
        }

        public override void Shown2() { WinState.EnsureUpdates(); if (!started) { started = true; FillApps(); } Check(); }

        public override void Tick()
        {
            install.Enabled = edit.Enabled = !PostInst.Busy;
            restore.Text = Restore.Running ? "Parar reposição" : "Repor cópia de segurança…";
            if (Restore.Running)
            {
                bar.Visible = true; bar.Value = Restore.Total > 0 ? (double)Restore.DoneB / Restore.Total : 0;
                nt.Text = Restore.Phase + " · " + Fmt.Bytes(Restore.DoneB) + " de " + Fmt.Bytes(Restore.Total) + " · " + Restore.Cur;
            }
            else bar.Visible = false;
            if (verR != Restore.Ver && !Restore.Running) { verR = Restore.Ver; if (Restore.Summary != "") { nt.Text = Restore.Summary + (Restore.Problems.Count > 0 ? " · problemas no Log do teste" : ""); lock (Restore.Problems) foreach (var p in Restore.Problems.Take(50)) Log.Add("AVISO", "Repor cópia", p); Check(); } }
            if (verP != PostInst.Ver) { verP = PostInst.Ver; if (PostInst.Cur != "") nt.Text = PostInst.Cur; if (!PostInst.Busy) Check(); }
            if (verW != WinState.Ver) { verW = WinState.Ver; Check(); }
        }
    }

    // ======================================================================= verificação de segurança
    public static class Sec
    {
        public static readonly List<string[]> Rows = new List<string[]>();   // verificação, resultado, detalhe, o que fazer
        public static volatile bool Busy, Scanning; public static string Verdict = "", ScanRes = ""; public static int Ver;
        public static readonly List<string> Actions = new List<string>();
        public static string Done { get { lock (Actions) return Actions.Count == 0 ? "" : string.Join("; ", Actions.ToArray()); } }

        static void A(string a, string r, string d, string f) { lock (Rows) Rows.Add(new[] { a, r, d, f }); Ver++; }
        static readonly string[] GoodHosts = { "google.", "bing.com", "duckduckgo.com", "ecosia.org", "yahoo.", "startpage.com", "qwant.com", "brave.com", "msn.com", "microsoft.com", "sapo.pt", "about:blank", "chrome://", "edge://", "chrome-search://" };
        static bool Good(string u) { u = (u ?? "").ToLowerInvariant(); return u == "" || GoodHosts.Any(g => u.Contains(g)) || u.Contains("{google:baseurl}"); }

        public static void Run()
        {
            if (Busy) return; Busy = true; lock (Rows) Rows.Clear(); Verdict = ""; Ver++;
            int bad = 0, warn = 0; Action<string, string, string, string> R = (a, r, d, f) => { if (r == "Falhou") bad++; else if (r == "Aviso") warn++; A(a, r, d, f); };
            try
            {
                // antivírus
                var avs = new List<string>(); bool avOn = false;
                try
                {
                    foreach (var a in WinState.Antivirus())
                    {
                        if (a.Stale) { avs.Add(a.Name + " (registo antigo: já não está instalado)"); continue; }
                        int st = a.State; bool on = (st & 0x1000) != 0, upd = (st & 0x10) == 0; avOn |= on;
                        avs.Add(a.Name + (on ? upd ? " (ativo, atualizado)" : " (ativo, DESATUALIZADO)" : " (desligado)"));
                    }
                }
                catch { }
                R("Antivírus", avOn ? "Passou" : "Falhou", avs.Count == 0 ? "nenhum registado no Windows" : string.Join(" · ", avs.ToArray()), avOn ? "" : "ligue o Windows Defender (Segurança do Windows) ou instale um antivírus");
                // Defender: análises e ameaças
                try
                {
                    var ms = Wmi.Q(@"root\Microsoft\Windows\Defender", "SELECT RealTimeProtectionEnabled,AntivirusSignatureAge,QuickScanAge,AMRunningMode FROM MSFT_MpComputerStatus").FirstOrDefault();
                    if (ms != null)
                    {
                        string mode = ms.S("AMRunningMode"); double qa = ms.N("QuickScanAge"), sa = ms.N("AntivirusSignatureAge");
                        bool passive = mode.IndexOf("Passive", StringComparison.OrdinalIgnoreCase) >= 0 || mode.IndexOf("EDR", StringComparison.OrdinalIgnoreCase) >= 0;
                        R("Windows Defender", passive ? "Passou" : ms.S("RealTimeProtectionEnabled") == "True" ? (sa > 7 ? "Aviso" : "Passou") : avOn ? "Passou" : "Falhou",
                          (passive ? "em modo passivo (há outro antivírus)" : ms.S("RealTimeProtectionEnabled") == "True" ? "proteção em tempo real ligada" : "proteção em tempo real desligada") + (double.IsNaN(sa) || sa > 1000 ? "" : " · assinaturas com " + sa + " dia(s)") + (double.IsNaN(qa) || qa > 1000 ? " · nunca fez análise rápida" : " · última análise rápida há " + qa + " dia(s)"),
                          sa > 7 && !passive ? "atualize as definições na Segurança do Windows" : "");
                    }
                    var th = Wmi.Q(@"root\Microsoft\Windows\Defender", "SELECT ThreatID,ThreatName,SeverityID FROM MSFT_MpThreat").ToDictionary(t => t.S("ThreatID"), t => t.S("ThreatName"));
                    var det = Wmi.Q(@"root\Microsoft\Windows\Defender", "SELECT ThreatID,InitialDetectionTime,ActionSuccess,Resources FROM MSFT_MpThreatDetection").ToList();
                    var recent = det.Where(d => { DateTime t; return TryDmtf(d.S("InitialDetectionTime"), out t) && t > DateTime.Now.AddDays(-90); }).ToList();
                    var names = recent.Select(d => { string n; return th.TryGetValue(d.S("ThreatID"), out n) ? n : "ameaça " + d.S("ThreatID"); }).Distinct().ToList();
                    R("Ameaças encontradas (90 dias)", recent.Count == 0 ? "Passou" : recent.Any(d => d.S("ActionSuccess") != "True") ? "Falhou" : "Aviso", recent.Count == 0 ? "nenhuma no histórico do Defender" : recent.Count + " deteção(ões): " + string.Join(", ", names.Take(6).ToArray()) + (names.Count > 6 ? "…" : ""), recent.Count == 0 ? "" : "veja o histórico de proteção na Segurança do Windows e faça uma análise completa");
                }
                catch (Exception e) { R("Windows Defender", "—", e.Message.IndexOf("acesso", StringComparison.OrdinalIgnoreCase) >= 0 || e.Message.IndexOf("access", StringComparison.OrdinalIgnoreCase) >= 0 ? "histórico só com administrador" : "não disponível (" + e.Message + ")", ""); }
                // UAC e SmartScreen
                int lua = 1; try { using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System")) lua = Convert.ToInt32(k.GetValue("EnableLUA", 1)); } catch { }
                R("Controlo de conta (UAC)", lua == 0 ? "Falhou" : "Passou", lua == 0 ? "desligado: qualquer programa corre com direitos totais" : "ligado", lua == 0 ? "ligue em Painel de controlo > Contas de utilizador > Alterar definições do UAC e reinicie" : "");
                string ss = ""; try { using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer")) ss = "" + k.GetValue("SmartScreenEnabled", ""); using (var p = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\System")) if (p != null && p.GetValue("EnableSmartScreen") != null && Convert.ToInt32(p.GetValue("EnableSmartScreen")) == 0) ss = "Off"; } catch { }
                R("SmartScreen", ss.Equals("Off", StringComparison.OrdinalIgnoreCase) ? "Aviso" : "Passou", ss.Equals("Off", StringComparison.OrdinalIgnoreCase) ? "desligado: o Windows não avisa sobre programas desconhecidos" : "ligado", ss.Equals("Off", StringComparison.OrdinalIgnoreCase) ? "Segurança do Windows > Controlo de aplicações e browser" : "");
                // proxy e DNS
                using (var px = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings"))
                {
                    bool on = px != null && Convert.ToInt32(px.GetValue("ProxyEnable", 0)) == 1; var pac = px == null ? "" : "" + px.GetValue("AutoConfigURL", "");
                    R("Proxy", on || pac != "" ? "Aviso" : "Passou", on ? "ligado: " + px.GetValue("ProxyServer") : pac != "" ? "script automático: " + pac : "sem proxy", on || pac != "" ? "se o cliente não o configurou (empresa), desligue com o botão Desligar proxy" : "");
                }
                var known = new[] { "1.1.1.1", "1.0.0.1", "8.8.8.8", "8.8.4.4", "9.9.9.9", "149.112.112.112", "208.67.222.222", "208.67.220.220", "94.140.14.14", "94.140.15.15", "76.76.2.0", "76.76.10.0" };
                var odd = new List<string>();
                foreach (var n in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback))
                    foreach (var d in n.GetIPProperties().DnsAddresses.Where(a => a.AddressFamily == AddressFamily.InterNetwork))
                    { var s = d.ToString(); var b = d.GetAddressBytes(); bool priv = b[0] == 10 || b[0] == 127 || (b[0] == 192 && b[1] == 168) || (b[0] == 172 && b[1] >= 16 && b[1] < 32) || (b[0] == 100 && b[1] >= 64 && b[1] < 128); if (!priv && !known.Contains(s) && !odd.Contains(s)) odd.Add(s); }
                R("Servidores DNS", odd.Count == 0 ? "Passou" : "Aviso", odd.Count == 0 ? "do router ou públicos conhecidos" : "DNS fixo pouco comum: " + string.Join(", ", odd.ToArray()), odd.Count == 0 ? "" : "pode ser do operador; se não reconhecer, ponha o DNS em automático nas definições do adaptador");
                // hosts
                try
                {
                    var ent = File.ReadAllLines(Path.Combine(Environment.SystemDirectory, @"drivers\etc\hosts")).Select(x => x.Split('#')[0].Trim()).Where(x => x != "").ToList();
                    var hit = ent.Where(x => Regex.IsMatch(x, @"\b(google|bing|microsoft|windowsupdate|facebook|youtube|kaspersky|avast|norton|mcafee|eset|bitdefender|malwarebytes|cgd|millenniumbcp|novobanco|santander|bancobpi|paypal)\b", RegexOptions.IgnoreCase) && !x.StartsWith("0.0.0.0") && !x.StartsWith("127.")).ToList();
                    R("Ficheiro hosts", hit.Count > 0 ? "Falhou" : ent.Count > 0 ? "Aviso" : "Passou", hit.Count > 0 ? "redireciona sites importantes: " + string.Join(" · ", hit.Take(3).ToArray()) : ent.Count > 0 ? ent.Count + " entrada(s), por exemplo " + ent[0] : "sem entradas", hit.Count > 0 ? "apague essas linhas (bloco de notas como administrador) — típico de malware ou burla" : ent.Count > 0 ? "normal se o cliente usa um bloqueador de publicidade" : "");
                }
                catch { }
                // políticas dos browsers
                var pol = new List<string>();
                foreach (var hv in new[] { Registry.LocalMachine, Registry.CurrentUser })
                    foreach (var b in new[] { new[] { "Chrome", @"SOFTWARE\Policies\Google\Chrome" }, new[] { "Edge", @"SOFTWARE\Policies\Microsoft\Edge" }, new[] { "Brave", @"SOFTWARE\Policies\BraveSoftware\Brave" }, new[] { "Firefox", @"SOFTWARE\Policies\Mozilla\Firefox" } })
                        try
                        {
                            using (var k = hv.OpenSubKey(b[1]))
                            {
                                if (k == null) continue;
                                var hits = k.GetValueNames().Where(v => Regex.IsMatch(v, "Homepage|RestoreOnStartup|DefaultSearchProvider|NewTabPage", RegexOptions.IgnoreCase)).ToList();
                                if (k.GetSubKeyNames().Any(s => s.Equals("ExtensionInstallForcelist", StringComparison.OrdinalIgnoreCase))) hits.Add("extensões obrigatórias");
                                if (hits.Count > 0) pol.Add(b[0] + ": " + string.Join(", ", hits.ToArray()));
                            }
                        }
                        catch { }
                R("Browsers geridos por políticas", pol.Count == 0 ? "Passou" : "Aviso", pol.Count == 0 ? "nenhuma política de página inicial, pesquisa ou extensões" : string.Join(" · ", pol.ToArray()), pol.Count == 0 ? "" : "num PC pessoal é sinal de adware: apague as chaves em HKLM/HKCU\\SOFTWARE\\Policies (administrador) e reponha o browser");
                // página inicial e pesquisa
                var odds = new List<string>(); var js = new JavaScriptSerializer { MaxJsonLength = 64 << 20 };
                var la = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                foreach (var b in new[] { new[] { "Chrome", @"Google\Chrome\User Data" }, new[] { "Edge", @"Microsoft\Edge\User Data" }, new[] { "Brave", @"BraveSoftware\Brave-Browser\User Data" } })
                {
                    var ud = Path.Combine(la, b[1]); if (!Directory.Exists(ud)) continue;
                    foreach (var pd in Directory.GetDirectories(ud).Where(x => { var n = Path.GetFileName(x); return n == "Default" || n.StartsWith("Profile "); }))
                        try
                        {
                            var f = Path.Combine(pd, "Preferences"); if (!File.Exists(f)) continue;
                            var d = js.DeserializeObject(File.ReadAllText(f, Encoding.UTF8)) as Dictionary<string, object>; if (d == null) continue;
                            var hp = "" + Get(d, "homepage"); var su = Get(d, "session", "startup_urls") as IEnumerable; var se = "" + Get(d, "default_search_provider_data", "template_url_data", "url");
                            var tag = b[0] + (Path.GetFileName(pd) == "Default" ? "" : " (" + Path.GetFileName(pd) + ")");
                            if (!Good(hp)) odds.Add(tag + " página inicial " + Host(hp));
                            if (su != null && !(su is string)) foreach (var u in su) if (!Good("" + u)) { odds.Add(tag + " abre " + Host("" + u)); break; }
                            if (!Good(se)) odds.Add(tag + " pesquisa em " + Host(se));
                        }
                        catch { }
                }
                R("Página inicial e pesquisa", odds.Count == 0 ? "Passou" : "Aviso", odds.Count == 0 ? "Google, Bing ou outros conhecidos" : string.Join(" · ", odds.Take(4).ToArray()), odds.Count == 0 ? "" : "botão Repor browser (repõe página inicial, pesquisa e desliga extensões)");
                // programas e extensões
                try
                {
                    var pl = Programs.List(); var un = pl.Where(p => p.Flag == "Indesejado").ToList(); var rv = pl.Where(p => p.Flag == "Rever").ToList();
                    R("Programas e extensões indesejados", un.Count > 0 ? "Falhou" : rv.Count > 0 ? "Aviso" : "Passou", un.Count + rv.Count == 0 ? "nenhum conhecido" : string.Join(", ", un.Concat(rv).Take(6).Select(p => p.Name).ToArray()) + (un.Count + rv.Count > 6 ? "…" : ""), un.Count + rv.Count == 0 ? "" : "desinstale na página Programas instalados");
                }
                catch { }
                // arranque
                try
                {
                    var su = Startup.List().Where(s => s.On && Sus(s.Cmd)).ToList();
                    R("Programas no arranque", su.Count > 0 ? "Falhou" : "Passou", su.Count == 0 ? "nada suspeito" : string.Join(" · ", su.Take(3).Select(s => s.Name + ": " + Short(s.Cmd)).ToArray()), su.Count == 0 ? "" : "desative na página Programas no arranque e procure o ficheiro com o antivírus");
                }
                catch { }
                // tarefas agendadas
                try
                {
                    var o = new StringBuilder(); Drivers.Run("schtasks.exe", "/query /fo csv /v /nh", s => o.AppendLine(s));
                    var tasks = new List<string>(); var seen = new HashSet<string>();
                    foreach (var line in o.ToString().Split('\n'))
                    {
                        var c = Csv(line); if (c.Count < 9) continue;
                        var name = c[1]; var cmd = c[8]; if (name.StartsWith("\\Microsoft\\", StringComparison.OrdinalIgnoreCase) || !seen.Add(name)) continue;
                        if (Sus(cmd)) tasks.Add(name.TrimStart('\\') + ": " + Short(cmd));
                    }
                    R("Tarefas agendadas", tasks.Count > 0 ? "Falhou" : "Passou", tasks.Count == 0 ? "nada suspeito" : string.Join(" · ", tasks.Take(3).ToArray()) + (tasks.Count > 3 ? " (+" + (tasks.Count - 3) + ")" : ""), tasks.Count == 0 ? "" : "apague a tarefa no Agendador de tarefas (taskschd.msc) e analise o ficheiro");
                }
                catch { }
                // atalhos dos browsers com páginas acrescentadas
                try
                {
                    var bads = new List<string>(); var sh = Type.GetTypeFromProgID("WScript.Shell"); object ws = sh == null ? null : Activator.CreateInstance(sh);
                    var dirs = new[] { Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar") };
                    if (ws != null)
                        foreach (var d in dirs.Where(Directory.Exists))
                            foreach (var f in Lnks(d, 0).Take(400))
                                try
                                {
                                    var lk = ws.GetType().InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, ws, new object[] { f });
                                    var tp = "" + lk.GetType().InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty, null, lk, null); var ar = "" + lk.GetType().InvokeMember("Arguments", System.Reflection.BindingFlags.GetProperty, null, lk, null);
                                    Marshal.ReleaseComObject(lk);
                                    if (Regex.IsMatch(Path.GetFileName(tp), @"^(chrome|msedge|firefox|brave|opera|iexplore)\.exe$", RegexOptions.IgnoreCase) && Regex.IsMatch(ar, @"https?://|www\.", RegexOptions.IgnoreCase) && !Regex.IsMatch(ar, @"--app|taskbar-tab|--launch|--profile-directory=\S+\s+--app", RegexOptions.IgnoreCase)) bads.Add(Path.GetFileNameWithoutExtension(f) + " → " + Short(ar));
                                }
                                catch { }
                    if (ws != null) Marshal.ReleaseComObject(ws);
                    R("Atalhos dos browsers", bads.Count > 0 ? "Falhou" : "Passou", bads.Count == 0 ? "sem páginas acrescentadas" : string.Join(" · ", bads.Take(3).ToArray()), bads.Count == 0 ? "" : "apague o atalho e crie outro (adware acrescenta um site ao atalho)");
                }
                catch { }
                Verdict = bad > 0 ? bad + " problema(s) de segurança e " + warn + " aviso(s): veja «O que fazer» em cada linha." : warn > 0 ? "Nada grave; " + warn + " ponto(s) a confirmar." : "Não foram encontrados sinais de malware nem de adware.";
                Log.Add(bad > 0 ? "AVISO" : "INFO", "Segurança", Verdict);
            }
            catch (Exception e) { A("Erro", "Falhou", e.Message, ""); }
            finally { Busy = false; Ver++; }
        }

        static IEnumerable<string> Lnks(string d, int depth)
        {
            string[] fs = new string[0], ds = new string[0];
            try { fs = Directory.GetFiles(d, "*.lnk"); } catch { }
            try { if (depth < 4) ds = Directory.GetDirectories(d); } catch { }
            foreach (var f in fs) yield return f;
            foreach (var s in ds) foreach (var f in Lnks(s, depth + 1)) yield return f;
        }
        static object Get(Dictionary<string, object> d, params string[] path) { object cur = d; foreach (var p in path) { var dd = cur as Dictionary<string, object>; if (dd == null || !dd.TryGetValue(p, out cur)) return null; } return cur; }
        static string Host(string u) { var m = Regex.Match(u ?? "", @"^[a-z]+://([^/]+)", RegexOptions.IgnoreCase); return m.Success ? m.Groups[1].Value : Short(u); }
        static string Short(string s) { s = (s ?? "").Trim(); return s.Length > 90 ? s.Substring(0, 87) + "…" : s; }
        static bool TryDmtf(string s, out DateTime t) { t = DateTime.MinValue; try { if (s.Length >= 14) { t = System.Management.ManagementDateTimeConverter.ToDateTime(s); return true; } return DateTime.TryParse(s, out t); } catch { return DateTime.TryParse(s, out t); } }

        /// <summary>Comando típico de malware: scripts escondidos, executáveis em pastas temporárias ou públicas.</summary>
        public static bool Sus(string c)
        {
            c = (c ?? "").ToLowerInvariant(); if (c == "") return false;
            if (Regex.IsMatch(c, @"powershell[^ ]*\s.*(-e(nc|ncodedcommand)?\s|-w(indowstyle)?\s+h(idden)?|iex|invoke-expression|downloadstring|frombase64)")) return true;
            if (Regex.IsMatch(c, @"\bmshta(\.exe)?\b.*(http|javascript|vbscript)")) return true;
            if (Regex.IsMatch(c, @"\b(wscript|cscript)(\.exe)?\b.*\\(appdata|temp|users\\public|programdata)\\")) return true;
            if (Regex.IsMatch(c, @"\brundll32(\.exe)?\b.*\\(appdata\\local\\temp|temp|users\\public)\\")) return true;
            if (Regex.IsMatch(c, @"\\(appdata\\local\\temp|windows\\temp|users\\public)\\[^""]*\.(exe|scr|bat|cmd|vbs|js|ps1)")) return true;
            if (Regex.IsMatch(c, @"^""?c:\\programdata\\[^\\""]+\.(exe|scr|vbs|js)")) return true;
            if (Regex.IsMatch(c, @"\bcmd(\.exe)?\s+/c\s+start\s+https?://")) return true;
            return false;
        }

        static List<string> Csv(string line)
        {
            var l = new List<string>(); var sb = new StringBuilder(); bool q = false;
            foreach (var ch in line.TrimEnd('\r'))
            { if (ch == '"') q = !q; else if (ch == ',' && !q) { l.Add(sb.ToString()); sb.Clear(); } else sb.Append(ch); }
            l.Add(sb.ToString()); return l;
        }

        /// <summary>Análise rápida do Windows Defender (MpCmdRun); devolve o resultado em texto.</summary>
        public static void QuickScan()
        {
            if (Scanning) return; Scanning = true; ScanRes = "A analisar com o Windows Defender (análise rápida, uns minutos)…"; Ver++;
            try
            {
                var exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Windows Defender\MpCmdRun.exe");
                if (!File.Exists(exe)) { ScanRes = "O Windows Defender não está instalado neste PC."; return; }
                var si = new ProcessStartInfo(exe, "-Scan -ScanType 1") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
                string o; int ec; using (var p = Process.Start(si)) { o = p.StandardOutput.ReadToEnd(); p.WaitForExit(); ec = p.ExitCode; }
                Log.Add("INFO", "Segurança", "Análise rápida do Defender: código " + ec + " · " + o.Replace("\r", "").Replace("\n", " ").Trim());
                ScanRes = ec == 0 ? "Análise rápida do Defender terminada: nenhuma ameaça encontrada." : ec == 2 ? "O Defender encontrou ameaças: abra a Segurança do Windows > Proteção contra vírus e ameaças para as remover." : o.IndexOf("0x800106ba", StringComparison.OrdinalIgnoreCase) >= 0 || o.IndexOf("passive", StringComparison.OrdinalIgnoreCase) >= 0 ? "O Defender está desligado ou em modo passivo (outro antivírus ativo): analise com esse antivírus." : "A análise não terminou (código " + ec + "); veja o Log do teste.";
                lock (Actions) Actions.Add(ec == 0 ? "Análise antivírus (Defender): sem ameaças" : ec == 2 ? "Análise antivírus (Defender): ameaças encontradas" : "Análise antivírus tentada");
            }
            catch (Exception e) { ScanRes = "Não foi possível: " + e.Message; }
            finally { Scanning = false; Ver++; }
        }

        public static string ProxyOff()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", true))
                { var old = "" + k.GetValue("ProxyServer", "") + " " + k.GetValue("AutoConfigURL", ""); k.SetValue("ProxyEnable", 0, RegistryValueKind.DWord); if (k.GetValue("AutoConfigURL") != null) k.DeleteValue("AutoConfigURL", false); Log.Add("INFO", "Segurança", "Proxy desligado (era " + old.Trim() + ")"); }
                lock (Actions) Actions.Add("Proxy desligado");
                return "Proxy desligado. Os browsers abertos podem precisar de ser reiniciados.";
            }
            catch (Exception e) { return "Não foi possível: " + e.Message; }
        }

        /// <summary>Abre a página de reposição de definições do Chrome, Edge e Brave instalados.</summary>
        public static string ResetBrowsers()
        {
            var opened = new List<string>();
            foreach (var b in new[] { new[] { "chrome.exe", "chrome://settings/resetProfileSettings", "Chrome" }, new[] { "msedge.exe", "edge://settings/resetProfileSettings", "Edge" }, new[] { "brave.exe", "brave://settings/resetProfileSettings", "Brave" } })
            {
                string exe = null;
                foreach (var hv in new[] { Registry.LocalMachine, Registry.CurrentUser }) try { using (var k = hv.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + b[0])) if (k != null && File.Exists("" + k.GetValue(""))) { exe = "" + k.GetValue(""); break; } } catch { }
                if (exe == null) continue;
                try { Process.Start(exe, b[1]); opened.Add(b[2]); } catch { }
            }
            if (opened.Count > 0) lock (Actions) Actions.Add("Definições do browser repostas (" + string.Join(", ", opened.ToArray()) + ")");
            return opened.Count == 0 ? "Não foi encontrado o Chrome, o Edge nem o Brave." : "Abri a página «Repor definições» no " + string.Join(", ", opened.ToArray()) + ": confirme em cada browser. Repõe a página inicial e a pesquisa e desliga as extensões (favoritos e palavras-passe ficam).";
        }
    }

    public class SecPage : Page
    {
        readonly Note nt = new Note { Visible = true };
        readonly BoxP bx = new BoxP();
        readonly Grid grid = new Grid();
        readonly Btn run, scan, proxy, reset, wsec;
        int ver = -1; bool started;

        public SecPage()
        {
            Key = "sec"; Title = "Segurança e malware"; Icon = "shield";
            run = new Btn("Verificar", (o, e) => { if (!Sec.Busy) new Thread(Sec.Run) { IsBackground = true }.Start(); }).Primary();
            scan = new Btn("Análise rápida do Defender", (o, e) => { if (Sec.Scanning) return; if (Msg.Show(FindForm(), "Fazer uma análise rápida com o Windows Defender? Demora uns minutos e o PC fica mais lento entretanto.", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) new Thread(Sec.QuickScan) { IsBackground = true }.Start(); });
            proxy = new Btn("Desligar proxy", (o, e) => { if (Msg.Show(FindForm(), "Desligar o proxy deste utilizador? Só deve fazê-lo se o cliente não o usa (por exemplo, na rede de uma empresa).", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) { nt.Text = Sec.ProxyOff(); new Thread(Sec.Run) { IsBackground = true }.Start(); } });
            reset = new Btn("Repor browser", (o, e) => nt.Text = Sec.ResetBrowsers());
            wsec = new Btn("Segurança do Windows", (o, e) => App.Open("windowsdefender:"));
            bx.Controls.Add(grid); Controls.AddRange(new Control[] { run, scan, proxy, reset, wsec, nt, bx });
            nt.Text = "Procura sinais de vírus, adware e burlas: antivírus, ameaças detetadas, proxy, DNS, ficheiro hosts, páginas iniciais, políticas dos browsers, extensões, arranque, tarefas agendadas e atalhos alterados.";
        }

        protected override void Lay()
        {
            int m = UI.S(18), g = UI.S(10), x = Width - m;
            foreach (var b in new[] { run, scan, reset, proxy, wsec }) { x -= b.Width; b.Location = new Point(x, UI.S(12)); x -= UI.S(6); }
            int w = Width - 2 * m, y = UI.S(54);
            nt.SetBounds(m, y, w, UI.S(48)); y += UI.S(48) + g;
            bx.SetBounds(m, y, w, Height - y - UI.S(14)); grid.SetBounds(UI.S(8), UI.S(8), w - UI.S(16), bx.Height - UI.S(16));
        }

        public override void Shown2() { if (!started) { started = true; new Thread(Sec.Run) { IsBackground = true }.Start(); } ver = -1; Tick(); }

        public override void Tick()
        {
            run.Enabled = !Sec.Busy; scan.Enabled = !Sec.Scanning;
            if (ver == Sec.Ver) return; ver = Sec.Ver;
            List<string[]> l; lock (Sec.Rows) l = Sec.Rows.ToList();
            grid.Fill(new[] { "Verificação#150", "Resultado#68", "Detalhe#330", "O que fazer#300" }, l);
            if (Sec.Scanning || Sec.ScanRes != "" && !Sec.Busy) nt.Text = Sec.ScanRes != "" ? Sec.ScanRes + (Sec.Verdict != "" && !Sec.Scanning ? " · " + Sec.Verdict : "") : nt.Text;
            else if (Sec.Busy) nt.Text = "A verificar…";
            else if (Sec.Verdict != "") nt.Text = Sec.Verdict;
            bool bad = !Sec.Busy && l.Any(r => r[1] == "Falhou"); bool ok = !Sec.Busy && Sec.Verdict.StartsWith("Não foram");
            nt.F1 = bad ? UI.RedL : ok ? UI.GrnL : UI.P2; nt.F2 = bad ? UI.Red : ok ? UI.Grn : UI.Acc; nt.Invalidate();
        }
    }
}
