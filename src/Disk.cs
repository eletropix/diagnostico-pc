// Espaço em disco: árvore das pastas com o tamanho de cada uma, ficheiros maiores e espaço por tipo de ficheiro.
// Desenvolvido por eletropix.pt
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace HardTest
{
    public class DNode
    {
        public string Name; public DNode Parent; public List<DNode> Kids;
        public long Size, Files; public int Dirs; public DateTime Mod; public bool Denied, Open;
        public string Path { get { var l = new List<string>(); for (var n = this; n != null; n = n.Parent) l.Add(n.Name); l.Reverse(); var p = string.Join("\\", l.ToArray()); return p.Replace(":\\\\", ":\\"); } }
    }

    public static class DiskScan
    {
        public static DNode Root;
        public static volatile bool Running, Cancel;
        public static long Files, Denied; public static string Cur = "", Drive = "";
        public static int Ver;
        public static readonly List<KeyValuePair<long, string>> Big = new List<KeyValuePair<long, string>>();   // tamanho, caminho
        public static readonly Dictionary<string, long[]> Ext = new Dictionary<string, long[]>(StringComparer.OrdinalIgnoreCase);   // bytes, ficheiros
        public static DateTime T0, T1;
        const int TopN = 300;
        static long minBig;

        public static void Start(string drive)
        {
            if (Running) return;
            Running = true; Cancel = false; Drive = drive; Files = 0; Denied = 0; T0 = DateTime.Now;
            lock (Big) { Big.Clear(); Ext.Clear(); minBig = 0; }
            new Thread(() =>
            {
                try
                {
                    var r = new DNode { Name = drive.TrimEnd('\\') + "\\", Kids = new List<DNode>(), Open = true };
                    Walk(r, drive.TrimEnd('\\'));
                    Sort(r);
                    Root = r;
                    Log.Add("INFO", "Espaço", drive + " · " + Fmt.Bytes(r.Size) + " em " + Files.ToString("N0", App.Pt) + " ficheiros" + (Denied > 0 ? ", " + Denied + " pasta(s) sem acesso" : ""));
                }
                catch (Exception e) { Log.Add("AVISO", "Espaço", e.Message); }
                finally { T1 = DateTime.Now; Running = false; Cur = ""; Ver++; }
            }) { IsBackground = true, Name = "espaço em disco" }.Start();
        }

        static void Walk(DNode n, string path)
        {
            if (Cancel) return;
            Cur = path;
            Fs.FIND f; var h = Fs.FindFirstFileEx(Fs.L(path) + "\\*", 1, out f, 0, IntPtr.Zero, 2);
            if (h == Fs.Bad) { int e = Marshal.GetLastWin32Error(); if (e == 5) { n.Denied = true; Denied++; } return; }
            try
            {
                do
                {
                    if (f.Name == "." || f.Name == "..") continue;
                    var w = DateTime.FromFileTime(f.Written);
                    if ((f.Attr & Fs.Dir) != 0)
                    {
                        if ((f.Attr & Fs.Reparse) != 0) continue;   // junções e ligações: já contadas no destino
                        var k = new DNode { Name = f.Name, Parent = n, Kids = new List<DNode>(), Mod = w };
                        n.Kids.Add(k); Walk(k, path + "\\" + f.Name);
                        n.Size += k.Size; n.Files += k.Files; n.Dirs += 1 + k.Dirs; if (k.Mod > n.Mod) n.Mod = k.Mod;
                        if (Cancel) return;
                        continue;
                    }
                    long sz = ((long)f.SizeHigh << 32) | f.SizeLow;
                    n.Size += sz; n.Files++; Files++; if (w > n.Mod) n.Mod = w;
                    var ext = System.IO.Path.GetExtension(f.Name); if (ext == "") ext = "(sem extensão)";
                    lock (Big)
                    {
                        long[] e; if (!Ext.TryGetValue(ext, out e)) Ext[ext] = e = new long[2]; e[0] += sz; e[1]++;
                        if (Big.Count < TopN || sz > minBig)
                        {
                            Big.Add(new KeyValuePair<long, string>(sz, path + "\\" + f.Name));
                            if (Big.Count > TopN * 2) { Big.Sort((a, b) => b.Key.CompareTo(a.Key)); Big.RemoveRange(TopN, Big.Count - TopN); minBig = Big[Big.Count - 1].Key; }
                        }
                    }
                }
                while (Fs.FindNextFile(h, out f));
            }
            finally { Fs.FindClose(h); }
        }

        static void Sort(DNode n) { if (n.Kids == null) return; n.Kids.Sort((a, b) => b.Size.CompareTo(a.Size)); foreach (var k in n.Kids) Sort(k); }

        public static List<KeyValuePair<long, string>> Largest() { lock (Big) return Big.OrderByDescending(x => x.Key).Take(TopN).ToList(); }

        /// <summary>Pastas que não se apagam por aqui (sistema e raízes de perfis).</summary>
        public static string Protected(string p)
        {
            var full = p.TrimEnd('\\').ToLowerInvariant();
            var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows).ToLowerInvariant();
            var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles).ToLowerInvariant();
            var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86).ToLowerInvariant();
            var pd = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData).ToLowerInvariant();
            var users = System.IO.Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)).ToLowerInvariant();
            if (full.Length <= 3) return "a raiz do disco";
            if (full == win || full.StartsWith(win + "\\")) return "a pasta do Windows";
            if (full == pf || full == pf86 || full == pd) return "uma pasta do sistema";
            if (full == users || System.IO.Path.GetDirectoryName(full) == users) return "a pasta de um utilizador inteiro";
            if (full.EndsWith("\\system volume information") || full.EndsWith("\\$recycle.bin") || full.EndsWith("pagefile.sys") || full.EndsWith("hiberfil.sys") || full.EndsWith("swapfile.sys")) return "um ficheiro ou pasta do sistema";
            return null;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEOP { public IntPtr hwnd; public uint wFunc; public string pFrom; public string pTo; public ushort fFlags; public bool fAnyOperationsAborted; public IntPtr hNameMappings; public string lpszProgressTitle; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperation(ref SHFILEOP op);

        /// <summary>Envia para a Reciclagem (dá para recuperar).</summary>
        public static string Recycle(IntPtr owner, string path)
        {
            var op = new SHFILEOP { hwnd = owner, wFunc = 3, pFrom = path + "\0\0", fFlags = 0x40 | 0x10 };   // FOF_ALLOWUNDO | FOF_NOCONFIRMATION
            int r = SHFileOperation(ref op);
            if (r != 0 || op.fAnyOperationsAborted) return r == 0 ? "cancelado" : "não foi possível apagar (código " + r + "): pode estar aberto ou precisar de administrador";
            Log.Add("INFO", "Espaço", "Enviado para a Reciclagem: " + path);
            return null;
        }

        /// <summary>Tira um nó apagado da árvore e acerta os totais.</summary>
        public static void Remove(DNode n)
        {
            if (n == null || n.Parent == null) return;
            n.Parent.Kids.Remove(n);
            for (var p = n.Parent; p != null; p = p.Parent) { p.Size -= n.Size; p.Files -= n.Files; p.Dirs -= 1 + n.Dirs; }
            Ver++;
        }
        public static void RemoveFile(string path, long size)
        {
            lock (Big) Big.RemoveAll(x => x.Value == path);
            var r = Root; if (r == null || !path.StartsWith(r.Name, StringComparison.OrdinalIgnoreCase)) { Ver++; return; }
            var parts = path.Substring(r.Name.Length).Split('\\'); var n = r; var chain = new List<DNode> { r };
            for (int i = 0; i < parts.Length - 1 && n != null; i++) { n = n.Kids == null ? null : n.Kids.FirstOrDefault(k => string.Equals(k.Name, parts[i], StringComparison.OrdinalIgnoreCase)); if (n != null) chain.Add(n); }
            foreach (var c in chain) { c.Size -= size; c.Files--; }
            Ver++;
        }
    }

    /// <summary>Página "Espaço em disco" (no género do TreeSize).</summary>
    public class DiskPage : Page
    {
        readonly Combo drv = new Combo { Width = UI.S(230) };
        readonly Btn scan, open, del, vTree, vBig, vExt;
        readonly Note nt = new Note { Visible = true };
        readonly BoxP bx = new BoxP();
        readonly Grid grid = new Grid();
        int view, ver = -1; readonly List<DNode> rows = new List<DNode>(); List<KeyValuePair<long, string>> big = new List<KeyValuePair<long, string>>();

        public DiskPage()
        {
            Key = "space"; Title = "Espaço em disco"; Icon = "space";
            scan = new Btn("Analisar", (o, e) => Go()).Primary();
            open = new Btn("Abrir no Explorador", (o, e) => { var p = Sel(); if (p != null) try { Process.Start("explorer.exe", Directory.Exists(p) ? "\"" + p + "\"" : "/select,\"" + p + "\""); } catch { } });
            del = new Btn("Apagar", (o, e) => Del());
            vTree = new Btn("Pastas", (o, e) => SetView(0)); vBig = new Btn("Ficheiros maiores", (o, e) => SetView(1)); vExt = new Btn("Por tipo", (o, e) => SetView(2));
            Controls.AddRange(new Control[] { drv, scan, open, del, vTree, vBig, vExt, nt, bx });
            bx.Controls.Add(grid);
            grid.CellMouseClick += (o, e) => { if (view == 0 && e.ColumnIndex == 0 && e.RowIndex >= 0) { var n = Node(e.RowIndex); if (n != null && e.X < UI.S(16) + Depth(n) * UI.S(16) + UI.S(18)) Toggle(n); } };
            grid.CellDoubleClick += (o, e) => { if (view == 0 && e.RowIndex >= 0) { var n = Node(e.RowIndex); if (n != null) Toggle(n); } };
            grid.KeyDown += (o, e) => { if (view != 0 || grid.CurrentRow == null) return; var n = Node(grid.CurrentRow.Index); if (n == null) return; if (e.KeyCode == Keys.Right && !n.Open || e.KeyCode == Keys.Left && n.Open || e.KeyCode == Keys.Enter) { Toggle(n); e.Handled = true; } };
            grid.CellPainting += PaintBar;
            Fill(); SetView(0);
        }

        void Fill()
        {
            drv.Items.Clear(); int sel = 0; var sys = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").ToUpperInvariant();
            foreach (var d in DriveInfo.GetDrives())
                try
                {
                    if (!d.IsReady || d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable) continue;
                    if (d.Name.StartsWith(sys, StringComparison.OrdinalIgnoreCase)) sel = drv.Items.Count;
                    drv.Items.Add(d.Name.TrimEnd('\\') + "  " + (d.VolumeLabel == "" ? "" : d.VolumeLabel + "  ") + "(" + Fmt.Bytes(d.TotalSize - d.TotalFreeSpace) + " de " + Fmt.Bytes(d.TotalSize) + ")");
                }
                catch { }
            if (drv.Items.Count > 0) drv.SelectedIndex = sel;
        }

        void Go()
        {
            if (DiskScan.Running) { DiskScan.Cancel = true; return; }
            if (drv.SelectedItem == null) return;
            DiskScan.Start(("" + drv.SelectedItem).Substring(0, 2));
            Tick();
        }

        /// <summary>Só para capturas de ecrã: analisa o disco n.º m da lista.</summary>
        public void Shot(int m)
        {
            if (m < drv.Items.Count) drv.SelectedIndex = m;
            Go();
        }

        void SetView(int v)
        {
            view = v; foreach (var b in new[] { vTree, vBig, vExt }) { b.Selected = b == (v == 0 ? vTree : v == 1 ? vBig : vExt); b.Invalidate(); }
            grid.NoSort = v == 0; ver = -1; Tick();
        }

        static int Depth(DNode n) { int d = 0; for (var p = n.Parent; p != null; p = p.Parent) d++; return d; }
        DNode Node(int row) { int i = grid.Orig(row); return i >= 0 && i < rows.Count ? rows[i] : null; }
        void Toggle(DNode n) { if (n.Kids == null || n.Kids.Count == 0) return; n.Open = !n.Open; ver = -1; Tick(); }

        string Sel()
        {
            if (grid.CurrentRow == null) return null; int i = grid.Orig(grid.CurrentRow.Index);
            if (view == 0) return i >= 0 && i < rows.Count ? rows[i].Path : null;
            if (view == 1) return i >= 0 && i < big.Count ? big[i].Value : null;
            return null;
        }

        void Del()
        {
            if (DiskScan.Running || view == 2) return;
            var p = Sel(); if (p == null) { nt.Text = "Escolha uma pasta ou ficheiro na lista."; return; }
            var why = DiskScan.Protected(p);
            if (why != null) { Msg.Show(FindForm(), "Não é possível apagar " + why + " por aqui:\n" + p, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            long sz = view == 0 ? rows[grid.Orig(grid.CurrentRow.Index)].Size : big[grid.Orig(grid.CurrentRow.Index)].Key;
            if (Msg.Show(FindForm(), "Enviar para a Reciclagem?\n\n" + p + "\n" + Fmt.Bytes(sz) + "\n\nConfirme com o cliente que não precisa disto. O espaço só fica livre depois de esvaziar a Reciclagem.", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            var err = DiskScan.Recycle(FindForm().Handle, p);
            if (err != null) { nt.Text = "Não apagado: " + err + "."; return; }
            if (view == 0) DiskScan.Remove(rows[grid.Orig(grid.CurrentRow.Index)]); else DiskScan.RemoveFile(p, sz);
            nt.Text = "Enviado para a Reciclagem: " + p + " (" + Fmt.Bytes(sz) + ").";
        }

        void PaintBar(object o, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex != 2) return;
            var s = e.Value as string; double v;
            if (s == null || !double.TryParse(s.Replace("%", "").Trim(), System.Globalization.NumberStyles.Float, App.Pt, out v)) return;
            e.PaintBackground(e.ClipBounds, true);
            var r = new Rectangle(e.CellBounds.X + UI.S(4), e.CellBounds.Y + UI.S(6), e.CellBounds.Width - UI.S(58), e.CellBounds.Height - UI.S(12));
            if (r.Width > 10)
            {
                using (var b = new SolidBrush(UI.P3)) e.Graphics.FillRectangle(b, r);
                using (var b = new SolidBrush(v >= 50 ? UI.Red : v >= 20 ? UI.Amb : UI.Acc)) e.Graphics.FillRectangle(b, r.X, r.Y, (int)(r.Width * Math.Min(100, v) / 100), r.Height);
            }
            Tr.DrawText(e.Graphics, s, grid.DefaultCellStyle.Font, new Rectangle(e.CellBounds.Right - UI.S(52), e.CellBounds.Y, UI.S(50), e.CellBounds.Height), UI.Ink, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            e.Handled = true;
        }

        protected override void Lay()
        {
            int m = UI.S(18), x = Width - m;
            foreach (var b in new Control[] { del, open, scan }) { x -= b.Width; b.Location = new Point(x, UI.S(12)); x -= UI.S(6); }
            x -= UI.S(4); x -= drv.Width; drv.Location = new Point(x, UI.S(17));
            nt.SetBounds(m, UI.S(54), Width - 2 * m - UI.S(380), UI.S(44));
            int vx = Width - m; foreach (var b in new[] { vExt, vBig, vTree }) { vx -= b.Width; b.Location = new Point(vx, UI.S(59)); vx -= UI.S(6); }
            nt.Width = Math.Max(UI.S(200), vx - m - UI.S(8));
            bx.SetBounds(m, UI.S(108), Width - 2 * m, Height - UI.S(120)); grid.SetBounds(UI.S(8), UI.S(8), bx.Width - UI.S(16), bx.Height - UI.S(16));
        }

        public override void Shown2() { if (!DiskScan.Running) Fill(); ver = -1; Tick(); }

        public override void Tick()
        {
            var t = DiskScan.Running ? (DiskScan.Cancel ? "A parar…" : "Parar") : "Analisar";
            if (scan.Text != t) { scan.Text = t; scan.IsPrimary = !DiskScan.Running; scan.Danger = DiskScan.Running; scan.Fit(); Lay(); scan.Invalidate(); }
            drv.Enabled = !DiskScan.Running; del.Enabled = open.Enabled = !DiskScan.Running;
            var r = DiskScan.Root; string s;
            if (DiskScan.Running) s = "A analisar " + DiskScan.Drive + " · " + DiskScan.Files.ToString("N0", App.Pt) + " ficheiros · " + DiskScan.Cur;
            else if (r == null) s = "Escolha o disco e carregue em Analisar. Mostra que pastas e ficheiros ocupam mais espaço; clique na seta (ou duplo clique) para abrir uma pasta." + (App.IsAdmin() ? "" : " Sem administrador, algumas pastas ficam por contar.");
            else
            {
                long free = -1, tot = -1; try { var d = new DriveInfo(DiskScan.Drive); free = d.TotalFreeSpace; tot = d.TotalSize; } catch { }
                s = DiskScan.Drive + " · " + Fmt.Bytes(r.Size) + " em " + r.Files.ToString("N0", App.Pt) + " ficheiros e " + r.Dirs.ToString("N0", App.Pt) + " pastas" + (tot > 0 ? " · " + Fmt.Bytes(free) + " livres de " + Fmt.Bytes(tot) : "") + " · análise em " + Fmt.Time(DiskScan.T1 - DiskScan.T0) + (DiskScan.Denied > 0 ? " · " + DiskScan.Denied + " pasta(s) sem acesso" + (App.IsAdmin() ? "" : " (abra como administrador)") : "") + ". A WinSxS parece maior do que ocupa (ficheiros partilhados com o Windows).";
            }
            if (nt.Text != s && !(nt.Text.StartsWith("Enviado") || nt.Text.StartsWith("Não apagado") || nt.Text.StartsWith("Escolha uma")) || DiskScan.Running) nt.Text = s;
            nt.F1 = UI.P2; nt.F2 = UI.Acc;
            if (ver == DiskScan.Ver) return; ver = DiskScan.Ver;
            if (r == null) { grid.Fill(new[] { "Pasta#300", "Tamanho#70", "% da pasta acima#120", "Ficheiros#60", "Pastas#55", "Alterado#75" }, new List<string[]>()); return; }
            if (view == 0)
            {
                rows.Clear(); var l = new List<string[]>();
                Action<DNode, int> add = null;
                add = (n, d) =>
                {
                    rows.Add(n);
                    bool kids = n.Kids != null && n.Kids.Count > 0;
                    double pc = n.Parent == null ? 100 : n.Parent.Size > 0 ? 100.0 * n.Size / n.Parent.Size : 0;
                    l.Add(new[] { new string(' ', d * 4) + (kids ? (n.Open ? "▾ " : "▸ ") : "   ") + n.Name + (n.Denied ? "  (sem acesso)" : ""), Fmt.Bytes(n.Size), pc.ToString("0.0", App.Pt) + " %", n.Files.ToString("N0", App.Pt), n.Dirs.ToString("N0", App.Pt), n.Mod == DateTime.MinValue ? "—" : n.Mod.ToString("dd/MM/yyyy") });
                    if (n.Open && kids) foreach (var k in n.Kids) add(k, d + 1);
                };
                add(r, 0);
                grid.Fill(new[] { "Pasta#300", "Tamanho#70", "% da pasta acima#120", "Ficheiros#60", "Pastas#55", "Alterado#75" }, l);
            }
            else if (view == 1)
            {
                big = DiskScan.Largest();
                grid.Fill(new[] { "Ficheiro#170", "Tamanho#60", "Pasta#300", "Tipo#50" }, big.Select(x => new[] { Path.GetFileName(x.Value), Fmt.Bytes(x.Key), Path.GetDirectoryName(x.Value), Path.GetExtension(x.Value) }).ToList());
            }
            else
            {
                List<KeyValuePair<string, long[]>> ex; lock (DiskScan.Big) ex = DiskScan.Ext.OrderByDescending(x => x.Value[0]).Take(200).ToList();
                double tot = Math.Max(1, r.Size);
                grid.Fill(new[] { "Tipo#80", "Tamanho#70", "% do disco analisado#140", "Ficheiros#60" }, ex.Select(x => new[] { x.Key, Fmt.Bytes(x.Value[0]), (100.0 * x.Value[0] / tot).ToString("0.0", App.Pt) + " %", x.Value[1].ToString("N0", App.Pt) }).ToList());
            }
        }
    }
}
