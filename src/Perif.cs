// Periféricos: teclado, rato, ecrã, toque, colunas, microfone, câmara, rede, Bluetooth e portas,
// com uma lista de verificação (Funciona / Com defeito / Não tem) que entra no relatório.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Media;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace HardTest
{
    /// <summary>Lista de verificação dos periféricos. Fica guardada nas definições até "Novo cliente".</summary>
    public static class Perif
    {
        public class Item { public string Key, Name; public int State; public string Detail = ""; }
        public static readonly List<Item> Items = new List<Item>();
        public static int Ver;
        public static event Action Cleared;
        static readonly HashSet<string> dirty = new HashSet<string>();
        static bool loaded;

        static Perif()
        {
            foreach (var x in new[] { "kbd|Teclado", "mouse|Rato / touchpad", "screen|Ecrã", "touch|Ecrã tátil", "spk|Colunas", "hp|Saída de auscultadores", "mic|Microfone", "cam|Câmara",
                "wifi|Wi-Fi", "eth|Rede por cabo", "net|Internet", "bt|Bluetooth", "usb|Portas USB", "video|Saídas de vídeo (HDMI/DP/VGA)", "card|Leitor de cartões",
                "odd|Leitor ótico (CD/DVD)", "finger|Leitor de impressões digitais", "backlit|Retroiluminação do teclado", "power|Botão de ligar e LEDs", "charger|Carregador",
                "body|Carcaça, dobradiças e ecrã (estado físico)" })
            {
                var p = x.Split('|');
                Items.Add(new Item { Key = p[0], Name = p[1] });
            }
        }

        public static void Load()
        {
            if (loaded) return;
            loaded = true;
            foreach (var it in Items)
            {
                var v = Settings.Get("perif." + it.Key);
                int i = v.IndexOf('|');
                if (i <= 0) continue;
                int s;
                int.TryParse(v.Substring(0, i), out s);
                it.State = s;
                it.Detail = v.Substring(i + 1);
            }
        }

        public static Item Get(string k) { return Items.First(x => x.Key == k); }

        public static void Set(string k, int st)
        {
            var it = Get(k);
            if (it.State == st) return;
            it.State = st;
            lock (dirty) dirty.Add(k);
            Ver++;
            Log.Add("INFO", "Periféricos", it.Name + ": " + StName(st));
        }

        /// <summary>Atualiza o detalhe; auto marca o estado só se o técnico ainda não o escolheu.</summary>
        public static void Info(string k, string detail, int auto = 0)
        {
            var it = Get(k);
            bool ch = false;
            if (detail != null && detail != it.Detail) { it.Detail = detail; ch = true; }
            if (auto > 0 && it.State == 0) { it.State = auto; ch = true; }
            if (!ch) return;
            lock (dirty) dirty.Add(k);
            Ver++;
        }

        public static void Flush()
        {
            string[] ks;
            lock (dirty) { if (dirty.Count == 0) return; ks = dirty.ToArray(); dirty.Clear(); }
            foreach (var k in ks)
            {
                var it = Get(k);
                Settings.Set("perif." + k, it.State == 0 && it.Detail == "" ? "" : it.State + "|" + it.Detail.Replace("|", "/"));
            }
        }

        public static void Clear()
        {
            foreach (var it in Items) { it.State = 0; it.Detail = ""; lock (dirty) dirty.Add(it.Key); }
            Ver++;
            Flush();
            var c = Cleared;
            if (c != null) c();
        }

        public static string StName(int s) { return s == 1 ? "Funciona" : s == 2 ? "Com defeito" : s == 3 ? "Não tem" : "Por avaliar"; }
        public static bool AnyFail { get { return Items.Any(x => x.State == 2); } }

        public static List<string[]> ReportRows()
        {
            return Items.Where(x => x.State != 0)
                .Select(x => new[] { x.Name, x.State == 1 ? "Passou" : x.State == 2 ? "Falhou" : x.State == 3 ? "Não tem" : "Por avaliar", x.Detail == "" ? "—" : x.Detail }).ToList();
        }
    }

    // ================================================================== página e peças comuns
    public class PerifPage : Page
    {
        readonly BoxP strip = new BoxP();
        readonly List<Btn> tabs = new List<Btn>();
        readonly List<PSub> subs = new List<PSub>();
        int cur = -1;

        public PerifPage()
        {
            Key = "io"; Title = "Periféricos"; Icon = "perif";
            Perif.Load();
            subs.Add(new KbmSub());
            subs.AddRange(new PSub[] { new ScreenSub(), new TouchSub(), new SpkSub(), new MicSub(), new CamSub(), new NetSub(), new BtSub(), new PortSub(), new SumSub() });
            for (int i = 0; i < subs.Count; i++)
            {
                int k = i;
                var b = new Btn(subs[i].Label, (o, e) => Select(k)) { Height = UI.S(28) };
                tabs.Add(b);
                strip.Controls.Add(b);
                subs[i].Visible = false;
                Controls.Add(subs[i]);
            }
            Controls.Add(strip);
            Select(0);
        }

        public void Select(int k)
        {
            if (k == cur || k < 0 || k >= subs.Count) return;
            if (cur >= 0 && Visible) subs[cur].OnHide();
            cur = k;
            for (int i = 0; i < subs.Count; i++) { tabs[i].Selected = i == k; tabs[i].Invalidate(); subs[i].Visible = i == k; }
            if (Width > 100) Lay();
            if (Visible) { subs[k].OnShow(); subs[k].Tick(); }
        }

        protected override void Lay()
        {
            int m = UI.S(18), y = UI.S(52);
            strip.SetBounds(m, y, Width - 2 * m, UI.S(42));
            int x = UI.S(8);
            foreach (var b in tabs) { b.Location = new Point(x, UI.S(7)); x += b.Width + UI.S(4); }
            y += UI.S(52);
            foreach (var s in subs) s.SetBounds(m, y, Width - 2 * m, Height - y - UI.S(12));
        }

        public override void Tick() { if (cur >= 0) subs[cur].Tick(); Perif.Flush(); }
        public override void Shown2() { if (cur >= 0) subs[cur].OnShow(); }
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); if (!Visible && cur >= 0) subs[cur].OnHide(); }
    }

    /// <summary>Linha "Funciona / Com defeito / Não tem" de um item da lista.</summary>
    public class Verdict : Dbl
    {
        readonly string key;
        readonly Btn ok, bad, na;
        readonly ToolTip tip = new ToolTip();
        int ver = -1;

        public Verdict(string k)
        {
            key = k; BackColor = UI.Card;
            ok = new Btn("Funciona", (o, e) => Toggle(1)) { Height = UI.S(28) };
            bad = new Btn("Com defeito", (o, e) => Toggle(2)) { Height = UI.S(28) };
            na = new Btn("Não tem", (o, e) => Toggle(3)) { Height = UI.S(28) };
            Controls.AddRange(new Control[] { ok, bad, na });
        }

        void Toggle(int s) { var it = Perif.Get(key); Perif.Set(key, it.State == s ? 0 : s); Sync(); }

        public void Sync()
        {
            if (ver == Perif.Ver) return;
            ver = Perif.Ver;
            var it = Perif.Get(key);
            ok.Good = it.State == 1; bad.Bad = it.State == 2; na.Selected = it.State == 3;
            ok.Invalidate(); bad.Invalidate(); na.Invalidate();
            tip.SetToolTip(this, it.Detail);
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            int x = Width - UI.S(8);
            foreach (var b in new[] { na, bad, ok }) { x -= b.Width; b.Location = new Point(x, (Height - b.Height) / 2); x -= UI.S(6); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            var it = Perif.Get(key);
            var c = it.State == 1 ? UI.Grn : it.State == 2 ? UI.Red : it.State == 3 ? UI.Mut : UI.Amb;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(c)) g.FillEllipse(b, UI.S(10), Height / 2 - UI.S(5), UI.S(10), UI.S(10));
            int nw = Math.Min(UI.S(240), Tr.MeasureText(it.Name, UI.Semi(9.5f)).Width + UI.S(6));
            UI.T(g, it.Name, UI.Semi(9.5f), UI.Ink, new Rectangle(UI.S(28), 0, nw, Height));
            int x = UI.S(28) + nw + UI.S(8), r = ok.Left - UI.S(12);
            if (r > x) UI.T(g, Perif.StName(it.State) + (it.Detail == "" ? "" : "  ·  " + it.Detail), UI.F(8.5f), it.State == 2 ? UI.Red : UI.Mut, new Rectangle(x, 0, r - x, Height));
        }
    }

    /// <summary>Separador da página Periféricos, com as linhas de avaliação em baixo.</summary>
    public abstract class PSub : Panel
    {
        public string Label;
        readonly BoxP vb = new BoxP();
        protected readonly List<Verdict> Verdicts = new List<Verdict>();

        protected PSub(string label, params string[] items)
        {
            Label = label; BackColor = UI.Bg; DoubleBuffered = true;
            foreach (var k in items) { var v = new Verdict(k); Verdicts.Add(v); vb.Controls.Add(v); }
            if (items.Length > 0) Controls.Add(vb);
        }

        public virtual void OnShow() { }
        public virtual void OnHide() { }
        public virtual void Tick() { foreach (var v in Verdicts) v.Sync(); }
        protected abstract void Lay(Rectangle r);

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Width < 50 || Height < 50) return;
            int vh = Verdicts.Count == 0 ? 0 : Verdicts.Count * UI.S(40) + UI.S(12), g = vh > 0 ? UI.S(10) : 0;
            if (vh > 0)
            {
                vb.SetBounds(0, Height - vh, Width, vh);
                for (int i = 0; i < Verdicts.Count; i++) Verdicts[i].SetBounds(UI.S(6), UI.S(6) + i * UI.S(40), Width - UI.S(12), UI.S(40));
            }
            Lay(new Rectangle(0, 0, Width, Height - vh - g));
        }

        protected static Label Txt(string s, bool ink = false) { return new Label { Text = s, Font = UI.F(8.5f), ForeColor = ink ? UI.Ink : UI.Mut, BackColor = UI.Card }; }
        protected static Btn B(string t, EventHandler c) { return new Btn(t, c) { Height = UI.S(32) }; }
        protected void Ui(Action a) { try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch { } }
        protected static void Bg(Action a) { ThreadPool.QueueUserWorkItem(_ => { try { a(); } catch (Exception e) { Log.Add("AVISO", "Periféricos", e.Message); } }); }
    }

    /// <summary>Caixa com separadores pequenos e uma tabela.</summary>
    public class TabGrid : BoxP
    {
        readonly List<Btn> tabs = new List<Btn>();
        public readonly Grid Grid = new Grid();
        public int Tab;
        public Action Changed;

        public TabGrid(params string[] names)
        {
            for (int i = 0; i < names.Length; i++)
            {
                int k = i;
                var b = new Btn(names[i], (o, e) => { Tab = k; Sel(); if (Changed != null) Changed(); }) { Height = UI.S(27) };
                tabs.Add(b);
                Controls.Add(b);
            }
            Controls.Add(Grid);
            Sel();
        }

        void Sel() { for (int i = 0; i < tabs.Count; i++) { tabs[i].Selected = i == Tab; tabs[i].Invalidate(); } }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            int x = UI.S(8);
            foreach (var b in tabs) { b.Location = new Point(x, UI.S(7)); x += b.Width + UI.S(4); }
            int top = UI.S(40);
            Grid.SetBounds(UI.S(8), top, Math.Max(10, Width - UI.S(16)), Math.Max(10, Height - top - UI.S(8)));
        }
    }

    // ================================================================== ecrã
    public class ScreenSub : PSub
    {
        readonly BoxP tb = new BoxP("Testes de imagem");
        readonly TabGrid info = new TabGrid { Title = "Ecrãs ligados" };
        readonly Label txt, res;
        readonly Btn b1, b2, b3, b4;
        volatile bool busy, bright;

        public ScreenSub() : base("Ecrã", "screen")
        {
            b1 = B("Cores e píxeis mortos", (o, e) => new PixelForm(false).Show()).Primary();
            b2 = B("Gradiente e grelha", (o, e) => new PixelForm(true).Show());
            b3 = B("Teste de brilho", (o, e) => Bright());
            b4 = new Btn("Atualizar", (o, e) => Load()) { Height = UI.S(26) };
            txt = Txt("Cores: clique ou carregue numa tecla para passar à cor seguinte; Esc sai. Procure píxeis apagados ou sempre acesos, manchas, riscas e fugas de luz nos cantos (no fundo preto). Gradiente: as faixas devem passar suavemente, sem saltos. Os testes abrem no ecrã onde está o rato.");
            res = Txt("", true);
            tb.Controls.AddRange(new Control[] { b1, b2, b3, res, txt });
            info.Controls.Add(b4);
            Controls.Add(tb); Controls.Add(info);
        }

        protected override void Lay(Rectangle r)
        {
            int g = UI.S(10), lw = Math.Min(UI.S(380), r.Width * 2 / 5);
            tb.SetBounds(r.X, r.Y, lw, r.Height);
            info.SetBounds(r.X + lw + g, r.Y, r.Width - lw - g, r.Height);
            int y = UI.S(38);
            foreach (var b in new[] { b1, b2, b3 }) { b.SetBounds(UI.S(14), y, lw - UI.S(28), UI.S(34)); y += UI.S(42); }
            res.SetBounds(UI.S(14), y, lw - UI.S(28), UI.S(40));
            txt.SetBounds(UI.S(14), y + UI.S(44), lw - UI.S(28), Math.Max(10, r.Height - y - UI.S(52)));
            b4.Location = new Point(info.Width - b4.Width - UI.S(10), UI.S(6));
        }

        public override void OnShow() { Load(); }

        void Load()
        {
            if (busy) return;
            busy = true;
            Bg(() =>
            {
                List<string> c; string sum; List<string[]> rows;
                try { rows = Monitors.Rows(out c, out sum); } catch (Exception e) { rows = new List<string[]> { new[] { "Erro", e.Message, "", "" } }; sum = ""; }
                busy = false;
                Ui(() => { info.Grid.Fill(new[] { "Ecrã#150", "Ligação#110", "Tamanho#50", "Ano / resolução#160" }, rows); if (sum != "" && Perif.Get("screen").Detail == "") Perif.Info("screen", sum); });
            });
        }

        void Bright()
        {
            if (bright) return;
            bright = true;
            res.Text = "A testar o brilho…";
            Bg(() =>
            {
                string msg;
                try
                {
                    int b0 = Monitors.Brightness();
                    if (b0 < 0) msg = "Este ecrã não deixa o Windows controlar o brilho (normal em monitores externos e desktops). Use os botões do monitor.";
                    else
                    {
                        foreach (var v in new[] { 100, 70, 40, 10, 40, 70, 100 }) { Monitors.SetBrightness(v); Thread.Sleep(650); }
                        Monitors.SetBrightness(b0);
                        msg = "O brilho devia ter descido até 10% e voltado ao máximo, e agora estar nos " + b0 + "%. Teste também as teclas de brilho do portátil.";
                    }
                }
                catch (Exception e) { msg = "Brilho: " + e.Message; }
                bright = false;
                Ui(() => res.Text = msg);
            });
        }
    }

    // ================================================================== ecrã tátil
    public class TouchSub : PSub
    {
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
        readonly BoxP box = new BoxP("Ecrã tátil");
        readonly KV kv = new KV { KW = 150 };
        readonly Btn go;
        readonly Label txt;
        string last = "";

        public TouchSub() : base("Toque", "touch")
        {
            go = B("Iniciar teste de toque (ecrã inteiro)", (o, e) => Start()).Primary();
            txt = Txt("O teste abre um quadriculado no ecrã inteiro. Passe o dedo por todas as zonas até ficarem verdes; as zonas que não respondem indicam uma falha do digitalizador. Use vários dedos ao mesmo tempo para testar o multitoque. Para sair, toque em \"Concluir\" ou carregue em Esc.");
            box.Controls.AddRange(new Control[] { kv, go, txt });
            Controls.Add(box);
        }

        protected override void Lay(Rectangle r)
        {
            box.Bounds = r;
            go.Location = new Point(UI.S(14), UI.S(38));
            kv.SetBounds(UI.S(14), UI.S(84), Math.Min(UI.S(620), r.Width - UI.S(28)), UI.S(100));
            txt.SetBounds(UI.S(14), UI.S(190), Math.Min(UI.S(620), r.Width - UI.S(28)), Math.Max(10, r.Height - UI.S(200)));
        }

        public override void OnShow() { Info(); }

        void Info()
        {
            int d = GetSystemMetrics(94), n = GetSystemMetrics(95);
            bool touch = (d & 3) != 0, pen = (d & 12) != 0;
            kv.Set(new List<string[]>
            {
                new[] { "Ecrã tátil", touch ? "Detetado" + ((d & 1) != 0 ? " (integrado)" : " (externo)") + ((d & 0x80) != 0 ? ", pronto" : ", não está pronto") : "Não detetado" },
                new[] { "Toques em simultâneo", touch ? n.ToString() : "—" },
                new[] { "Caneta", pen ? "Suportada" : "Não" },
                new[] { "Último teste", last == "" ? "—" : last },
            });
            if (!touch && Perif.Get("touch").Detail == "") Perif.Info("touch", "não detetado pelo Windows");
        }

        void Start()
        {
            var f = new TouchForm();
            f.FormClosed += (o, e) => { last = f.Result; Perif.Info("touch", f.Result); Info(); };
            f.Show();
        }
    }

    /// <summary>Quadriculado de ecrã inteiro para o teste de toque (WM_POINTER: vários dedos ao mesmo tempo).</summary>
    public class TouchForm : Form
    {
        [DllImport("user32.dll")] static extern bool GetPointerType(int id, out int type);
        const int C = 16, Rw = 9;
        readonly bool[,] cell = new bool[C, Rw];
        readonly Dictionary<int, Point> act = new Dictionary<int, Point>();
        readonly Dictionary<int, List<Point>> paths = new Dictionary<int, List<Point>>();
        readonly List<List<Point>> done = new List<List<Point>>();
        List<Point> mousePath;
        int maxT, touchEv;
        Rectangle closeR;
        public string Result = "";

        public TouchForm()
        {
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual;
            Bounds = Screen.FromPoint(Cursor.Position).Bounds;
            TopMost = true; KeyPreview = true; DoubleBuffered = true; BackColor = Color.Black; ShowInTaskbar = false;
            KeyDown += (o, e) => { if (e.KeyCode == Keys.Escape) Close(); };
            FormClosing += (o, e) => Result = Summary();
        }

        int Covered { get { int n = 0; foreach (var b in cell) if (b) n++; return n; } }
        string Summary()
        {
            return Covered + " de " + (C * Rw) + " zonas tocadas" + (touchEv > 0 ? "; até " + maxT + " toques em simultâneo" : "; feito com o rato, sem toques");
        }

        void Mark(Point p)
        {
            int cx = p.X * C / Math.Max(1, ClientSize.Width), cy = p.Y * Rw / Math.Max(1, ClientSize.Height);
            if (cx >= 0 && cx < C && cy >= 0 && cy < Rw) cell[cx, cy] = true;
        }

        void Keep(List<Point> p) { done.Add(p); if (done.Count > 300) done.RemoveAt(0); }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x245 || m.Msg == 0x246 || m.Msg == 0x247)
            {
                int id = (int)(m.WParam.ToInt64() & 0xFFFF), type;
                if (GetPointerType(id, out type) && (type == 2 || type == 3))
                {
                    long lp = m.LParam.ToInt64();
                    var p = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                    List<Point> pa;
                    if (m.Msg == 0x247)
                    {
                        if (paths.TryGetValue(id, out pa)) { Keep(pa); paths.Remove(id); }
                        act.Remove(id);
                    }
                    else
                    {
                        if (m.Msg == 0x246 && closeR.Contains(p)) { Close(); return; }
                        act[id] = p;
                        if (!paths.TryGetValue(id, out pa)) paths[id] = pa = new List<Point>();
                        pa.Add(p);
                        Mark(p);
                        touchEv++;
                        maxT = Math.Max(maxT, act.Count);
                    }
                    Invalidate();
                    m.Result = IntPtr.Zero;
                    return;
                }
            }
            base.WndProc(ref m);
        }

        protected override void OnMouseDown(MouseEventArgs e) { if (closeR.Contains(e.Location)) { Close(); return; } mousePath = new List<Point> { e.Location }; Mark(e.Location); Invalidate(); }
        protected override void OnMouseMove(MouseEventArgs e) { if (mousePath == null || e.Button == MouseButtons.None) return; mousePath.Add(e.Location); Mark(e.Location); Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { if (mousePath != null) Keep(mousePath); mousePath = null; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            int W = ClientSize.Width, H = ClientSize.Height;
            g.Clear(Color.Black);
            using (var ok = new SolidBrush(Color.FromArgb(12, 125, 64))) using (var ln = new Pen(Color.FromArgb(70, 80, 90)))
                for (int x = 0; x < C; x++) for (int y = 0; y < Rw; y++)
                    {
                        var r = new Rectangle(x * W / C, y * H / Rw, (x + 1) * W / C - x * W / C, (y + 1) * H / Rw - y * H / Rw);
                        if (cell[x, y]) g.FillRectangle(ok, r);
                        g.DrawRectangle(ln, r);
                    }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = new Pen(Color.White, 3) { LineJoin = LineJoin.Round })
            {
                foreach (var pa in done.Concat(paths.Values)) if (pa.Count > 1) g.DrawLines(p, pa.ToArray());
                if (mousePath != null && mousePath.Count > 1) g.DrawLines(p, mousePath.ToArray());
            }
            using (var b = new SolidBrush(Color.FromArgb(245, 192, 46)))
                foreach (var p in act.Values) g.FillEllipse(b, p.X - 28, p.Y - 28, 56, 56);
            var f = new Font("Segoe UI", 15f, FontStyle.Bold);
            Tr.DrawText(g, Covered + " de " + (C * Rw) + " zonas  ·  toques agora: " + act.Count + "  ·  máximo: " + maxT, f, new Rectangle(0, H / 2 - 50, W, 40), Color.White, TextFormatFlags.HorizontalCenter);
            Tr.DrawText(g, "Passe o dedo por todas as zonas até ficarem verdes. Use vários dedos para o multitoque.", new Font("Segoe UI", 11f), new Rectangle(0, H / 2, W, 30), Color.FromArgb(200, 210, 220), TextFormatFlags.HorizontalCenter);
            closeR = new Rectangle(W - 230, 20, 200, 56);
            using (var b = new SolidBrush(Color.FromArgb(245, 192, 46))) g.FillRectangle(b, closeR);
            Tr.DrawText(g, "Concluir (Esc)", f, closeR, Color.FromArgb(11, 17, 23), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    // ================================================================== colunas e auscultadores
    public class SpkSub : PSub
    {
        readonly BoxP pb = new BoxP("Testar som");
        readonly TabGrid dev = new TabGrid { Title = "Saídas de som" };
        readonly Btn l, r, both, sweep, bass, auto;
        readonly Label txt, autoTxt;
        bool autoRun;
        readonly Dictionary<string, int> prev = new Dictionary<string, int>();
        readonly SortedSet<string> jack = new SortedSet<string>();
        SoundPlayer sp;
        int tick;

        public SpkSub() : base("Colunas", "spk", "hp")
        {
            l = B("Esquerda", (o, e) => Tone(1)); r = B("Direita", (o, e) => Tone(2)); both = B("Ambas", (o, e) => Tone(3));
            sweep = B("Varrimento 20 Hz – 20 kHz", (o, e) => Tone(4)); bass = B("Graves (vibrações)", (o, e) => Tone(5));
            txt = Txt("Esquerda e Direita: o som deve sair só desse lado. Varrimento: do grave ao agudo, sem ruídos, cortes ou vibrações (os extremos podem não se ouvir em colunas de portátil). Graves: zumbido ou vibração da carcaça indicam coluna solta ou rasgada.\n\nAuscultadores: ligue-os à ficha e repita os testes. O som deve passar para os auscultadores e, quando o driver o permite, a lista mostra a ficha a mudar de estado.");
            auto = B("Teste automático (colunas + microfone)", (o, e) => Auto());
            auto.IsPrimary = true;
            autoTxt = Txt("Toca um tom em cada coluna e procura-o no microfone. Faça silêncio durante 6 segundos.", true);
            pb.Controls.AddRange(new Control[] { l, r, both, sweep, bass, auto, autoTxt, txt });
            Controls.Add(pb); Controls.Add(dev);
        }

        protected override void Lay(Rectangle rc)
        {
            int g = UI.S(10), lw = Math.Min(UI.S(400), rc.Width * 2 / 5), bw = (lw - UI.S(28) - 2 * UI.S(8)) / 3;
            pb.SetBounds(rc.X, rc.Y, lw, rc.Height);
            dev.SetBounds(rc.X + lw + g, rc.Y, rc.Width - lw - g, rc.Height);
            int y = UI.S(38);
            for (int i = 0; i < 3; i++) new[] { l, r, both }[i].SetBounds(UI.S(14) + i * (bw + UI.S(8)), y, bw, UI.S(34));
            y += UI.S(42);
            sweep.SetBounds(UI.S(14), y, lw - UI.S(28), UI.S(34)); y += UI.S(42);
            bass.SetBounds(UI.S(14), y, lw - UI.S(28), UI.S(34)); y += UI.S(46);
            auto.SetBounds(UI.S(14), y, lw - UI.S(28), UI.S(34)); y += UI.S(38);
            autoTxt.SetBounds(UI.S(14), y, lw - UI.S(28), UI.S(52)); y += UI.S(56);
            txt.SetBounds(UI.S(14), y, lw - UI.S(28), Math.Max(10, rc.Height - y - UI.S(8)));
        }

        public override void OnShow() { Refresh2(); }
        public override void Tick() { base.Tick(); if (++tick % 4 == 0) Refresh2(); }

        void Refresh2()
        {
            List<AudioDev> a;
            try { a = AudioEp.List().Where(x => !x.Input).ToList(); }
            catch (Exception e) { dev.Grid.Fill(new[] { "Saída#200", "Estado#120", "Predefinida#60" }, new List<string[]> { new[] { "Erro: " + e.Message, "", "" } }); return; }
            foreach (var x in a)
            {
                int p;
                if (prev.TryGetValue(x.Id, out p) && p != x.State && (p == 8 || x.State == 8) && jack.Add(x.Name))
                    Perif.Info("hp", "a ficha reage ao ligar/desligar (" + string.Join(", ", jack.ToArray()) + ")");
                prev[x.Id] = x.State;
            }
            dev.Grid.Fill(new[] { "Saída#200", "Estado#120", "Predefinida#60" }, a.OrderByDescending(x => x.State == 1).Select(x => new[] { x.Name, x.StateText, x.Default ? "Sim" : "" }).ToList());
        }

        /// <summary>Teste automático: as duas colunas ouvidas pelo microfone marcam colunas e microfone como "Funciona".</summary>
        void Auto()
        {
            if (autoRun) return;
            autoRun = true;
            auto.Text = "A testar… silêncio, por favor"; auto.Enabled = false;
            autoTxt.Text = "A tocar o tom da esquerda (1 kHz) e o da direita (1,8 kHz)…";
            Bg(() =>
            {
                var r = SoundCheck.Run();
                Apply(r);
                Ui(() => { autoRun = false; auto.Text = "Teste automático (colunas + microfone)"; auto.Enabled = true; autoTxt.Text = r.Text; autoTxt.ForeColor = r.Code == 2 ? UI.Grn : UI.Amb; });
            });
        }

        public static void Apply(SoundCheck.Result r)
        {
            if (r.Code == 2) { Perif.Info("spk", "teste automático: as duas colunas foram ouvidas pelo microfone", 1); Perif.Info("mic", "teste automático: ouviu as duas colunas", 1); }
            else if (r.Code == 1) { Perif.Info("spk", "teste automático: " + r.Text.Split('.')[0]); Perif.Info("mic", "teste automático: ouviu uma das colunas", 1); }
            else if (r.Code == 0) Perif.Info("spk", "teste automático: o microfone não ouviu as colunas (volume?)");
            else Perif.Info("mic", "teste automático: " + r.Text);
        }

        void Tone(int m)
        {
            int rate = 44100;
            double secs = m == 4 ? 10 : m == 5 ? 6 : 2.5;
            int n = (int)(rate * secs);
            var s = new short[n * 2];
            double ph = 0;
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)n, f = m == 4 ? 20 * Math.Pow(1000, t) : m == 5 ? 30 + 90 * t : m == 3 ? 440 : 660;
                ph += 2 * Math.PI * f / rate;
                double env = Math.Min(1, Math.Min(i, n - i) / 2000.0);
                var v = (short)(Math.Sin(ph) * (m == 5 ? 14000 : 7000) * env);
                s[i * 2] = m == 2 ? (short)0 : v;
                s[i * 2 + 1] = m == 1 ? (short)0 : v;
            }
            try
            {
                if (sp != null) sp.Stop();
                sp = new SoundPlayer(new MemoryStream(MicIn.Wav(s, 2, rate)));
                sp.Play();
            }
            catch (Exception e) { Log.Add("AVISO", "Som", e.Message); }
        }
    }

    // ================================================================== microfone
    public class MicSub : PSub
    {
        readonly BoxP box = new BoxP("Microfone");
        readonly Combo dev = new Combo { Width = UI.S(320) };
        readonly Btn on, rec;
        readonly Level lvl = new Level();
        readonly Label txt;
        readonly System.Windows.Forms.Timer tm = new System.Windows.Forms.Timer { Interval = 40 };
        MicIn mic;
        List<short> recBuf;
        SoundPlayer sp;
        DateTime started, resume = DateTime.MaxValue;
        bool any, filling;
        double lastDb = -999;

        public MicSub() : base("Microfone", "mic")
        {
            on = B("Desligar", (o, e) => { if (mic != null) Stop(); else Start(); });
            rec = B("Gravar 5 s e ouvir", (o, e) => { if (mic == null) Start(); if (mic != null) { recBuf = new List<short>(); rec.Text = "A gravar…"; } });
            dev.SelectedIndexChanged += (o, e) => { if (!filling && Visible) { Stop(); Start(); } };
            txt = Txt("Fale ou bata palmas perto do microfone: a onda e o nível devem reagir. Grave 5 segundos e ouça: a voz deve ouvir-se limpa, sem chiado nem cortes. Nos portáteis, teste também o microfone dos auscultadores, se o cliente usar.");
            box.Controls.AddRange(new Control[] { dev, on, rec, lvl, txt });
            Controls.Add(box);
            tm.Tick += (o, e) => Poll();
        }

        protected override void Lay(Rectangle r)
        {
            box.Bounds = r;
            dev.Location = new Point(UI.S(14), UI.S(42));
            on.Location = new Point(dev.Right + UI.S(10), UI.S(36));
            rec.Location = new Point(on.Right + UI.S(8), UI.S(36));
            lvl.SetBounds(UI.S(14), UI.S(78), r.Width - UI.S(28), Math.Max(40, r.Height - UI.S(78) - UI.S(52)));
            txt.SetBounds(UI.S(14), r.Height - UI.S(48), r.Width - UI.S(28), UI.S(42));
        }

        public override void OnShow()
        {
            filling = true;
            var sel = dev.SelectedIndex;
            dev.Items.Clear();
            dev.Items.Add("Microfone predefinido do Windows");
            try { foreach (var n in MicIn.Devices()) dev.Items.Add(n); } catch { }
            dev.SelectedIndex = sel > 0 && sel < dev.Items.Count ? sel : 0;
            filling = false;
            Start();
        }

        public override void OnHide() { Stop(); resume = DateTime.MaxValue; }

        void Start()
        {
            Stop();
            try
            {
                mic = new MicIn(dev.SelectedIndex - 1);
                started = DateTime.Now; any = false; lvl.Msg = ""; lvl.Reset();
                tm.Start();
                on.Text = "Desligar";
            }
            catch (Exception e)
            {
                mic = null;
                lvl.Msg = "Sem microfone: " + e.Message + ". Veja se está ligado e ativo nas definições de som.";
                if (Perif.Get("mic").Detail == "") Perif.Info("mic", "não abriu: " + e.Message);
                on.Text = "Ligar";
            }
            on.Fit(); rec.Text = "Gravar 5 s e ouvir"; rec.Fit(); Lay2();
            lvl.Invalidate();
        }

        void Lay2() { on.Location = new Point(dev.Right + UI.S(10), UI.S(36)); rec.Location = new Point(on.Right + UI.S(8), UI.S(36)); }

        void Stop()
        {
            tm.Stop();
            if (mic != null) { mic.Dispose(); mic = null; }
            on.Text = "Ligar"; on.Fit(); Lay2();
        }

        void Poll()
        {
            if (mic == null) { if (DateTime.Now > resume) { resume = DateTime.MaxValue; Start(); } return; }
            var s = mic.Read();
            if (s.Length > 0)
            {
                lvl.Push(s);
                if (!any) any = s.Any(x => x != 0);
                if (recBuf != null)
                {
                    recBuf.AddRange(s);
                    if (recBuf.Count >= MicIn.Rate * 5)
                    {
                        var a = recBuf.ToArray();
                        recBuf = null;
                        Stop();
                        tm.Start();   // continua a contar para voltar a ligar depois de ouvir
                        rec.Text = "A reproduzir…"; rec.Fit();
                        try { if (sp != null) sp.Stop(); sp = new SoundPlayer(new MemoryStream(MicIn.Wav(a, 1, MicIn.Rate))); sp.Play(); } catch (Exception e) { Log.Add("AVISO", "Microfone", e.Message); }
                        resume = DateTime.Now.AddSeconds(5.3);
                        return;
                    }
                }
            }
            var t = (DateTime.Now - started).TotalSeconds;
            if (t > 4 && !any) lvl.Msg = "Só silêncio absoluto: o Windows pode estar a bloquear o microfone (Definições > Privacidade > Microfone > permitir apps de ambiente de trabalho) ou o microfone está desativado.";
            else if (t > 8 && lvl.Peak < -50) lvl.Msg = "Sinal muito fraco: fale perto do microfone. Se continuar, veja a tecla de silenciar e o volume de gravação nas definições de som.";
            else lvl.Msg = "";
            if (any && Math.Abs(lvl.Peak - lastDb) >= 1)
            {
                lastDb = lvl.Peak;
                Perif.Info("mic", (dev.SelectedIndex > 0 ? dev.Text + ": " : "") + "nível máximo " + lvl.Peak.ToString("0") + " dBFS");
            }
        }
    }

    /// <summary>Onda do microfone (últimos 6 s) e medidor de nível.</summary>
    public class Level : Dbl
    {
        const int N = 600;
        readonly float[] mn = new float[N], mx = new float[N];
        int pos, count, total;
        public double Peak = -120, Cur = -120;
        public string Msg = "";

        public Level() { BackColor = UI.Card; }
        public void Reset() { pos = count = total = 0; Peak = Cur = -120; Invalidate(); }

        public void Push(short[] s)
        {
            for (int i = 0; i < s.Length; i += 441)
            {
                int e = Math.Min(s.Length, i + 441);
                int a = short.MaxValue, b = short.MinValue;
                for (int j = i; j < e; j++) { if (s[j] < a) a = s[j]; if (s[j] > b) b = s[j]; }
                mn[pos] = a / 32768f; mx[pos] = b / 32768f;
                pos = (pos + 1) % N; count = Math.Min(count + 1, N);
                double pk = Math.Max(Math.Abs(a), Math.Abs(b)) / 32768.0;
                Cur = pk > 0 ? 20 * Math.Log10(pk) : -120;
                if (Cur > Peak && total > 50) Peak = Cur;   // o primeiro meio segundo tem o estalido de abrir
                total++;
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            int vw = UI.S(46);
            var wr = new Rectangle(0, 0, Width - vw - UI.S(10), Height - UI.S(24));
            UI.Box(g, wr, UI.P2, UI.Line, 8);
            float mid = wr.Height / 2f;
            using (var p = new Pen(UI.GridFine)) g.DrawLine(p, UI.S(6), mid, wr.Width - UI.S(6), mid);
            using (var p = new Pen(UI.Acc))
                for (int i = 0; i < count; i++)
                {
                    int k = (pos - count + i + N) % N;
                    float x = UI.S(6) + i * (wr.Width - UI.S(12)) / (float)N;
                    g.DrawLine(p, x, mid - mx[k] * (mid - UI.S(6)), x, mid - mn[k] * (mid - UI.S(6)) + 1);
                }
            // medidor de -60 a 0 dBFS
            var vr = new Rectangle(Width - vw, 0, vw, wr.Height);
            UI.Box(g, vr, UI.P2, UI.Line, 8);
            double f = Math.Max(0, Math.Min(1, (Cur + 60) / 60));
            int h = (int)((vr.Height - UI.S(8)) * f);
            if (h > 0) using (var b = new SolidBrush(Cur > -3 ? UI.Red : Cur > -12 ? UI.Amb : UI.Grn)) g.FillRectangle(b, vr.X + UI.S(8), vr.Bottom - UI.S(4) - h, vw - UI.S(16), h);
            UI.T(g, "Nível: " + (Cur > -119 ? Cur.ToString("0") + " dBFS" : "—") + "   ·   máximo: " + (Peak > -119 ? Peak.ToString("0") + " dBFS" : "—"), UI.F(9f, true), UI.Ink, new Rectangle(0, Height - UI.S(22), Width, UI.S(22)));
            if (Msg != "") Tr.DrawText(g, Msg, UI.F(9.5f, true), new Rectangle(UI.S(20), UI.S(12), wr.Width - UI.S(40), wr.Height - UI.S(24)), UI.Amb, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
    }

    // ================================================================== câmara
    public class CamSub : PSub
    {
        readonly BoxP box = new BoxP("Câmara");
        readonly Combo dev = new Combo { Width = UI.S(320) };
        readonly Btn on, app;
        readonly CamView view = new CamView();
        Camera cam;
        bool filling, listing;

        public CamSub() : base("Câmara", "cam")
        {
            on = B("Desligar", (o, e) => { if (cam != null) Stop(); else Start(); });
            app = B("Abrir a app Câmara do Windows", (o, e) => { Stop(); App.Open("microsoft.windows.camera:"); });
            dev.SelectedIndexChanged += (o, e) => { if (!filling && Visible) Start(); };
            box.Controls.AddRange(new Control[] { dev, on, app, view });
            Controls.Add(box);
        }

        protected override void Lay(Rectangle r)
        {
            box.Bounds = r;
            dev.Location = new Point(UI.S(14), UI.S(42));
            on.Location = new Point(dev.Right + UI.S(10), UI.S(36));
            app.Location = new Point(on.Right + UI.S(8), UI.S(36));
            view.SetBounds(UI.S(14), UI.S(78), r.Width - UI.S(28), Math.Max(40, r.Height - UI.S(88)));
        }

        public override void OnShow()
        {
            if (listing) return;
            listing = true;
            view.Status = "A procurar câmaras…"; view.Invalidate();
            Bg(() =>
            {
                List<string> l; string err = null;
                try { l = Camera.Names(); } catch (Exception e) { l = new List<string>(); err = e.Message; }
                Ui(() =>
                {
                    listing = false;
                    filling = true;
                    dev.Items.Clear();
                    foreach (var n in l) dev.Items.Add(n);
                    if (dev.Items.Count > 0) dev.SelectedIndex = 0;
                    filling = false;
                    if (l.Count == 0)
                    {
                        view.Status = err != null ? "Erro ao procurar câmaras: " + err : "Nenhuma câmara encontrada. Num portátil, veja se há uma tecla ou tampa de privacidade, ou se a câmara está desativada no Gestor de dispositivos.";
                        if (Perif.Get("cam").Detail == "") Perif.Info("cam", "nenhuma câmara encontrada");
                        view.Invalidate();
                    }
                    else if (Visible) Start();
                });
            });
        }

        public override void OnHide() { Stop(); }

        void Start()
        {
            Stop();
            if (dev.SelectedIndex < 0) return;
            cam = new Camera();
            var c = cam;
            c.Frame = bm => view.SetFrame(bm);
            c.Start(dev.SelectedIndex);
            view.Status = "A ligar a câmara…"; view.Info = "";
            on.Text = "Desligar"; on.Fit(); app.Location = new Point(on.Right + UI.S(8), UI.S(36));
        }

        void Stop()
        {
            if (cam != null)
            {
                var c = cam;
                cam = null;
                c.Frame = null;
                ThreadPool.QueueUserWorkItem(_ => c.Stop());
            }
            view.SetFrame(null);
            view.Status = "Câmara desligada."; view.Info = "";
            on.Text = "Ligar"; on.Fit(); app.Location = new Point(on.Right + UI.S(8), UI.S(36));
            view.Invalidate();
        }

        public override void Tick()
        {
            base.Tick();
            if (cam == null) return;
            if (cam.Error != "")
            {
                view.Status = "Erro: " + cam.Error;
                Perif.Info("cam", "erro: " + cam.Error);
                cam = null;
                on.Text = "Ligar"; on.Fit();
                view.Invalidate();
            }
            else if (cam.W > 0 && cam.Fps > 0)
            {
                view.Status = "";
                view.Info = cam.W + "×" + cam.H + "  ·  " + cam.Fps.ToString("0") + " fps";
                Perif.Info("cam", cam.Name + ": imagem " + cam.W + "×" + cam.H + " a " + Math.Round(cam.Fps / 5) * 5 + " fps");
            }
        }
    }

    public class CamView : Dbl
    {
        Bitmap bm;
        readonly object lk = new object();
        public string Status = "", Info = "";

        public CamView() { BackColor = UI.Card; }

        public void SetFrame(Bitmap b)
        {
            Bitmap old;
            lock (lk) { old = bm; bm = b; }
            if (old != null) old.Dispose();
            try { if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(Invalidate)); } catch { }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            UI.Box(g, ClientRectangle, Color.Black, UI.Line, 8);
            lock (lk)
                if (bm != null)
                {
                    double k = Math.Min((Width - 8) / (double)bm.Width, (Height - 8) / (double)bm.Height);
                    int w = (int)(bm.Width * k), h = (int)(bm.Height * k);
                    g.InterpolationMode = InterpolationMode.Bilinear;
                    g.DrawImage(bm, (Width - w) / 2, (Height - h) / 2, w, h);
                }
            if (Status != "") Tr.DrawText(g, Status, UI.F(10f, true), new Rectangle(UI.S(30), 0, Width - UI.S(60), Height), Color.FromArgb(220, 225, 230), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            if (Info != "")
            {
                var r = new Rectangle(UI.S(12), UI.S(12), Tr.MeasureText(Info, UI.F(9f, true)).Width + UI.S(20), UI.S(26));
                using (var b = new SolidBrush(Color.FromArgb(170, 0, 0, 0))) g.FillRectangle(b, r);
                UI.T(g, Info, UI.F(9f, true), Color.White, r, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }
    }

    // ================================================================== Wi-Fi, rede e internet
    public class NetSub : PSub
    {
        readonly BoxP left = new BoxP("Estado da rede");
        readonly KV kv = new KV { KW = 110 };
        readonly TabGrid tg = new TabGrid("Redes Wi-Fi", "Adaptadores", "Internet");
        readonly Btn bScan, bNet, bSpeed;
        Wifi.Result wr;
        List<string[]> inet = new List<string[]>(), adapters = new List<string[]>();
        string netSum = "", speed = "", wired = "";
        volatile bool sBusy, nBusy, spBusy;
        int tick;

        public NetSub() : base("Rede", "wifi", "eth", "net")
        {
            bScan = B("Procurar redes Wi-Fi", (o, e) => Scan());
            bNet = B("Testar internet", (o, e) => Internet());
            bSpeed = B("Testar velocidade", (o, e) => Speed());
            left.Controls.AddRange(new Control[] { bScan, bNet, bSpeed, kv });
            tg.Changed = Fill;
            Controls.Add(left); Controls.Add(tg);
        }

        protected override void Lay(Rectangle r)
        {
            int g = UI.S(10), lw = Math.Min(UI.S(380), r.Width * 2 / 5);
            left.SetBounds(r.X, r.Y, lw, r.Height);
            tg.SetBounds(r.X + lw + g, r.Y, r.Width - lw - g, r.Height);
            int y = UI.S(38);
            foreach (var b in new[] { bScan, bNet, bSpeed }) { b.SetBounds(UI.S(14), y, lw - UI.S(28), UI.S(32)); y += UI.S(38); }
            kv.SetBounds(UI.S(14), y + UI.S(4), lw - UI.S(28), Math.Max(10, r.Height - y - UI.S(12)));
        }

        public override void OnShow() { if (wr == null) Scan(); Adapters(); Fill(); }
        public override void Tick() { base.Tick(); if (++tick % 4 == 0) { Adapters(); Fill(); } }

        void Scan()
        {
            if (sBusy) return;
            sBusy = true; bScan.Text = "A procurar…"; bScan.Invalidate();
            Bg(() =>
            {
                Wifi.Result r;
                try { r = Wifi.Scan(true); } catch (Exception e) { r = new Wifi.Result { Error = e.Message }; }
                Ui(() =>
                {
                    sBusy = false; bScan.Text = "Procurar redes Wi-Fi"; bScan.Invalidate();
                    wr = r;
                    if (r.Nets.Count == 0) Perif.Info("wifi", r.Error != "" ? r.Error : r.Radio != "" && r.Radio != "Ligado" ? "rádio " + r.Radio.ToLower() : r.Has ? "nenhuma rede encontrada" : "sem placa Wi-Fi");
                    else
                    {
                        var con = r.Nets.FirstOrDefault(x => x.Connected);
                        var bands = string.Join(" e ", r.Nets.Select(x => x.Band).Distinct().OrderBy(x => x).ToArray());
                        Perif.Info("wifi", r.Nets.Count + " redes (" + bands + "), melhor sinal " + r.Nets.Max(x => x.Rssi) + " dBm" + (con != null ? "; ligado a " + con.Ssid : ""), 1);
                    }
                    Fill();
                });
            });
        }

        void Internet()
        {
            if (nBusy) return;
            nBusy = true; bNet.Text = "A testar…"; bNet.Invalidate();
            Bg(() =>
            {
                bool ok; string sum; List<string[]> rows;
                try { rows = NetTest.Internet(out ok, out sum); } catch (Exception e) { rows = new List<string[]> { new[] { "Erro", e.Message, "Erro" } }; ok = false; sum = e.Message; }
                Ui(() =>
                {
                    nBusy = false; bNet.Text = "Testar internet"; bNet.Invalidate();
                    inet = rows; netSum = sum;
                    Perif.Info("net", netSum + (speed != "" ? "; velocidade " + speed : ""), ok ? 1 : 0);
                    tg.Tab = 2; Fill();
                });
            });
        }

        void Speed()
        {
            if (spBusy) return;
            spBusy = true;
            Bg(() =>
            {
                string s;
                try { var v = NetTest.Download(x => Ui(() => { bSpeed.Text = "A medir… " + x.ToString("0") + " Mb/s"; bSpeed.Invalidate(); })); s = v.ToString("0", App.Pt) + " Mb/s"; }
                catch (Exception e) { s = "falhou (" + e.Message + ")"; }
                Ui(() =>
                {
                    spBusy = false; bSpeed.Text = "Testar velocidade"; bSpeed.Invalidate();
                    speed = s;
                    Perif.Info("net", (netSum != "" ? netSum + "; " : "") + "velocidade " + speed);
                    Fill();
                });
            });
        }

        void Adapters()
        {
            var l = NetTest.Adapters();
            adapters = l.Select(n =>
            {
                bool up = n.OperationalStatus == OperationalStatus.Up;
                string mac = "";
                try { var b = n.GetPhysicalAddress().GetAddressBytes(); mac = string.Join(":", b.Select(x => x.ToString("X2")).ToArray()); } catch { }
                return new[] { n.Description, NetTest.IsWifi(n) ? "Wi-Fi" : "Cabo", up ? "Ligada" : NetTest.IsWifi(n) ? "Desligada" : "Cabo desligado", up ? NetTest.Speed(n.Speed) : "—", mac };
            }).ToList();
            var w = l.Where(NetTest.IsWired).ToList();
            var upw = w.FirstOrDefault(x => x.OperationalStatus == OperationalStatus.Up);
            string s = upw != null ? "ligada a " + NetTest.Speed(upw.Speed) + " (" + upw.Description + ")" : w.Count > 0 ? "placa presente, cabo desligado: ligue um cabo para testar" : "sem placa de rede por cabo";
            if (s != wired) { wired = s; Perif.Info("eth", s, upw != null ? 1 : 0); }
        }

        void Fill()
        {
            var r = wr;
            kv.Set(new List<string[]>
            {
                new[] { "Placa Wi-Fi", r == null ? "a ler…" : r.Has ? r.Adapter : "—" },
                new[] { "Rádio", r == null || r.Radio == "" ? "—" : r.Radio },
                new[] { "Estado", r == null || r.State == "" ? "—" : r.State },
                new[] { "Redes visíveis", r == null ? "—" : r.Nets.Count.ToString() },
                new[] { "Rede por cabo", wired },
                new[] { "Internet", netSum == "" ? "por testar" : netSum },
                new[] { "Velocidade", speed == "" ? "por testar" : speed },
            });
            if (tg.Tab == 0)
            {
                var rows = r == null ? new List<string[]>() : r.Nets.Select(x => new[] { x.Ssid, x.Band, x.Channel.ToString(), x.Rssi + " dBm (" + x.Quality + "%)", x.Sec, x.Connected ? "Sim" : "" }).ToList();
                if (r != null && r.Nets.Count == 0) rows.Add(new[] { r.Error != "" ? r.Error : sBusy ? "a procurar…" : "Nenhuma rede encontrada.", "", "", "", "", "" });
                tg.Grid.Fill(new[] { "Rede#150", "Banda#55", "Canal#40", "Sinal#80", "Segurança#65", "Ligada#45" }, rows);
            }
            else if (tg.Tab == 1) tg.Grid.Fill(new[] { "Placa#200", "Tipo#45", "Estado#80", "Velocidade#70", "MAC#100" }, adapters);
            else tg.Grid.Fill(new[] { "Verificação#130", "Resultado#230", "Estado#50" }, inet.Count > 0 ? inet : new List<string[]> { new[] { nBusy ? "A testar…" : "Carregue em \"Testar internet\".", "", "" } });
        }
    }

    // ================================================================== Bluetooth
    public class BtSub : PSub
    {
        readonly BoxP left = new BoxP("Adaptador Bluetooth");
        readonly KV kv = new KV { KW = 100 };
        readonly TabGrid tg = new TabGrid { Title = "Dispositivos" };
        readonly Btn bScan;
        readonly Label txt;
        Bt.Radio radio;
        List<string> pnp = new List<string>();
        List<Bt.Dev> devs;
        volatile bool busy;
        bool read;

        public BtSub() : base("Bluetooth", "bt")
        {
            bScan = B("Procurar dispositivos (8 s)", (o, e) => Scan()).Primary();
            txt = Txt("Para o telemóvel aparecer, abra no telemóvel o ecrã de Bluetooth (fica visível enquanto está aberto). Auscultadores e colunas aparecem em modo de emparelhamento. Dispositivos só Bluetooth LE (relógios, alguns ratos) podem não aparecer nesta procura.");
            left.Controls.AddRange(new Control[] { bScan, kv, txt });
            Controls.Add(left); Controls.Add(tg);
        }

        protected override void Lay(Rectangle r)
        {
            int g = UI.S(10), lw = Math.Min(UI.S(380), r.Width * 2 / 5);
            left.SetBounds(r.X, r.Y, lw, r.Height);
            tg.SetBounds(r.X + lw + g, r.Y, r.Width - lw - g, r.Height);
            bScan.SetBounds(UI.S(14), UI.S(38), lw - UI.S(28), UI.S(34));
            kv.SetBounds(UI.S(14), UI.S(82), lw - UI.S(28), UI.S(110));
            txt.SetBounds(UI.S(14), UI.S(198), lw - UI.S(28), Math.Max(10, r.Height - UI.S(206)));
        }

        public override void OnShow() { if (!read) Read(); Fill(); }

        void Read()
        {
            read = true;
            Bg(() =>
            {
                Bt.Radio r = null; string err = null; List<string> p = new List<string>();
                try { r = Bt.GetRadio(); } catch (Exception e) { err = e.Message; }
                try { List<string> x; if (Inventory.Load().TryGetValue("Bluetooth", out x)) p = x; } catch { }
                Ui(() =>
                {
                    radio = r; pnp = p;
                    string d = r != null ? "adaptador " + r.Maker + ", " + r.State.ToLower() + (p.Count > 0 ? " (" + p[0] + ")" : "")
                        : p.Count > 0 ? "adaptador presente mas desligado ou sem driver (" + p[0] + ")" : err != null ? "erro: " + err : "sem adaptador Bluetooth";
                    if (Perif.Get("bt").Detail == "") Perif.Info("bt", d);
                    Fill();
                });
            });
        }

        void Scan()
        {
            if (busy) return;
            busy = true; bScan.Text = "A procurar…"; bScan.Invalidate(); Fill();
            Bg(() =>
            {
                List<Bt.Dev> l; string err = null;
                try { l = Bt.Scan(6); } catch (Exception e) { l = new List<Bt.Dev>(); err = e.Message; }
                Ui(() =>
                {
                    busy = false; bScan.Text = "Procurar dispositivos (8 s)"; bScan.Invalidate();
                    devs = l;
                    int found = l.Count(x => !x.Paired || x.Connected);
                    string head = radio != null ? "adaptador " + radio.Maker : "Bluetooth";
                    Perif.Info("bt", err != null ? head + ": erro na procura (" + err + ")" : head + ": " + found + " dispositivo(s) encontrado(s)" + (found > 0 ? " (" + string.Join(", ", l.Where(x => !x.Paired || x.Connected).Take(3).Select(x => x.Name).ToArray()) + ")" : ""), found > 0 ? 1 : 0);
                    Fill();
                });
            });
        }

        void Fill()
        {
            kv.Set(new List<string[]>
            {
                new[] { "Adaptador", radio != null ? (pnp.Count > 0 ? pnp[0] : "Encontrado") : read ? (pnp.Count > 0 ? "Desligado" : "Não encontrado") : "a ler…" },
                new[] { "Nome visível", radio != null ? radio.Name : "—" },
                new[] { "Fabricante", radio != null ? radio.Maker : "—" },
                new[] { "Endereço", radio != null ? radio.Addr : "—" },
                new[] { "Estado", radio != null ? radio.State : pnp.Count > 0 ? "Ligue o Bluetooth nas definições" : "—" },
                new[] { "Encontrados", devs == null ? "—" : devs.Count(x => !x.Paired || x.Connected).ToString() },
            });
            var rows = devs == null ? new List<string[]> { new[] { busy ? "A procurar durante 8 segundos…" : "Carregue em \"Procurar dispositivos\".", "", "", "" } }
                : devs.Count == 0 ? new List<string[]> { new[] { "Nenhum dispositivo encontrado.", "", "", "" } }
                : devs.OrderBy(x => x.Paired && !x.Connected).Select(x => new[] { x.Name, x.Kind, x.Addr, x.Connected ? "Ligado" : x.Paired ? "Emparelhado (não visto agora)" : "Encontrado" }).ToList();
            tg.Grid.Fill(new[] { "Nome#150", "Tipo#130", "Endereço#100", "Estado#110" }, rows);
        }
    }

    // ================================================================== portas
    public class PortSub : PSub
    {
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern int mciSendString(string cmd, IntPtr ret, int len, IntPtr cb);
        readonly TabGrid tg = new TabGrid("Portas USB", "Vídeo", "Áudio", "Cartões e discos");
        readonly Note note = new Note { F1 = UI.P2, F2 = UI.Acc, Visible = true };
        readonly Btn eject, speed;
        static readonly Dictionary<string, string> speeds = new Dictionary<string, string>();   // porta -> escrita/leitura medidas
        static readonly Dictionary<string, int> tested = new Dictionary<string, int>();   // porta -> melhor velocidade (x2, +1 se 10 Gb/s)
        List<UsbPort> ports = new List<UsbPort>();
        List<string[]> video = new List<string[]>(), disks = new List<string[]>(), audio = new List<string[]>();
        volatile bool busy;
        int tick;
        string err = "";

        public PortSub() : base("Portas", "usb", "video", "card")
        {
            eject = new Btn("Abrir leitor ótico", (o, e) => { mciSendString("set cdaudio door open", IntPtr.Zero, 0, IntPtr.Zero); Perif.Info("odd", "pedido para abrir o tabuleiro (confirme que abriu)"); }) { Height = UI.S(27), Visible = false };
            speed = new Btn("Medir velocidade da pen", (o, e) => Measure()) { Height = UI.S(27) };
            tg.Controls.Add(eject); tg.Controls.Add(speed);
            tg.Changed = () => { speed.Visible = tg.Tab == 0; Fill(); };
            Controls.Add(note); Controls.Add(tg);
            Perif.Cleared += () => { lock (tested) tested.Clear(); lock (speeds) speeds.Clear(); };
        }

        protected override void Lay(Rectangle r)
        {
            note.SetBounds(r.X, r.Y, r.Width, UI.S(50));
            tg.SetBounds(r.X, r.Y + UI.S(60), r.Width, r.Height - UI.S(60));
            speed.Location = new Point(tg.Width - speed.Width - UI.S(10), UI.S(7));
            eject.Location = new Point(tg.Width - eject.Width - UI.S(10), UI.S(7));
        }

        public override void OnShow() { Refresh2(true); }

        /// <summary>Escreve e lê 256 MB em cada pen ligada e guarda o resultado na porta onde está.</summary>
        void Measure()
        {
            if (PenSpeed.Busy) return;
            var ds = PenSpeed.Drives();
            if (ds.Count == 0) { note.Text = "Ligue uma pen a uma porta e carregue outra vez em Medir velocidade da pen."; return; }
            PenSpeed.Busy = true; speed.Enabled = false;
            Bg(() =>
            {
                var res = new List<PenSpeed.Res>();
                foreach (var d in ds) res.Add(PenSpeed.Measure(d[0], d[1]));
                PenSpeed.Busy = false;
                Ui(() =>
                {
                    speed.Enabled = true;
                    var msg = new List<string>();
                    foreach (var r in res)
                    {
                        var p = ports.FirstOrDefault(x => x.Connected && x.Vid == r.Vid && x.Pid == r.Pid && r.Vid != 0);
                        string where = p == null ? r.Drive : p.Hub + " · porta " + p.Label;
                        if (r.Err != "") { msg.Add(r.Drive + ": " + r.Err); continue; }
                        string t = "escrita " + r.W.ToString("0", App.Pt) + " · leitura " + r.R.ToString("0", App.Pt) + " MB/s";
                        bool slow3 = p != null && p.Speed >= 3 && r.R < 60;
                        string c = p == null ? "" : p.Speed >= 3 ? (slow3 ? " (ligada a USB 3, mas lenta: a pen é que é lenta?)" : " (velocidade de USB 3)") : p.Usb3 ? " (porta USB 3 a funcionar só a USB 2)" : " (velocidade de USB 2)";
                        if (p != null) lock (speeds) speeds[p.Key] = r.W.ToString("0", App.Pt) + " / " + r.R.ToString("0", App.Pt) + " MB/s";
                        msg.Add(where + " (" + r.Drive + " " + r.Name + "): " + t + c);
                        Log.Add("INFO", "Periféricos", "Velocidade da pen em " + where + ": " + t + c);
                    }
                    note.Text = string.Join("\n", msg.ToArray()) + (msg.Count > 0 ? "\nMude a pen para outra porta e meça de novo." : "");
                    Fill();
                });
            });
        }
        public override void Tick() { base.Tick(); if (PenSpeed.Busy && PenSpeed.Phase != "") note.Text = "A medir a velocidade: " + PenSpeed.Phase + "…"; if (++tick % 3 == 0) Refresh2(tick % 12 == 0); }

        void Refresh2(bool all)
        {
            if (busy) return;
            busy = true;
            Bg(() =>
            {
                List<UsbPort> p = new List<UsbPort>(); string e = "";
                try { p = Usb.Read(); e = Usb.Error; } catch (Exception x) { e = x.Message; }
                foreach (var u in p) if (u.Connected) u.Name = u.IsHub ? "Hub USB" : Usb.DevName(u.Vid, u.Pid, true);
                List<string[]> v = null, d = null; List<string> conns = null; bool cd = false;
                if (all)
                {
                    try { string s; v = Monitors.Rows(out conns, out s).Where(x => x[1] != "").ToList(); } catch { }
                    d = new List<string[]>();
                    try
                    {
                        foreach (var di in DriveInfo.GetDrives())
                        {
                            if (di.DriveType != DriveType.Removable && di.DriveType != DriveType.CDRom) continue;
                            if (di.DriveType == DriveType.CDRom) cd = true;
                            string lb = "", sz = "";
                            try { if (di.IsReady) { lb = di.VolumeLabel; sz = Fmt.Bytes(di.TotalSize); } } catch { }
                            d.Add(new[] { di.Name.TrimEnd('\\'), di.DriveType == DriveType.CDRom ? "Leitor ótico" : "Amovível (pen ou cartão)", lb == "" ? (di.IsReady ? "—" : "sem disco") : lb, sz == "" ? "—" : sz });
                        }
                        List<string> cr;
                        if (Inventory.Load().TryGetValue("Card", out cr)) foreach (var c in cr) d.Add(new[] { "—", "Leitor de cartões", c, "" });
                    }
                    catch { }
                }
                busy = false;
                Ui(() => Apply(p, e, v, conns, d, cd));
            });
        }

        void Apply(List<UsbPort> p, string e, List<string[]> v, List<string> conns, List<string[]> d, bool cd)
        {
            ports = p; err = e;
            lock (tested)
                foreach (var u in p.Where(x => !x.Hidden && x.Connectable && x.Connected))
                {
                    int sp = u.Speed * 2 + (u.SsPlus ? 1 : 0), old;
                    if (!tested.TryGetValue(u.Key, out old) || sp > old) tested[u.Key] = sp;
                }
            var ext = p.Where(x => !x.Hidden && x.Connectable).ToList();
            if (ext.Count > 0)
            {
                int nt; string sum;
                lock (tested)
                {
                    nt = ext.Count(x => tested.ContainsKey(x.Key));
                    sum = string.Join(", ", ext.Where(x => tested.ContainsKey(x.Key)).GroupBy(x => UsbPort.SpeedText(tested[x.Key] / 2, tested[x.Key] % 2 == 1).Split(' ')[0] + " " + UsbPort.SpeedText(tested[x.Key] / 2, tested[x.Key] % 2 == 1).Split(' ')[1])
                        .Select(g => g.Count() + " a " + g.Key).ToArray());
                }
                string spd; lock (speeds) spd = string.Join(", ", ext.Where(x => speeds.ContainsKey(x.Key)).Select(x => "porta " + x.Label + " " + speeds[x.Key]).ToArray());
                if (nt > 0) Perif.Info("usb", nt + " de " + ext.Count + " portas testadas" + (sum != "" ? " (" + sum + ")" : "") + (spd != "" ? " · escrita/leitura: " + spd : ""));
            }
            if (v != null) { video = v; if (conns != null && conns.Count > 0) Perif.Info("video", "ligado: " + string.Join(", ", conns.Distinct().ToArray())); }
            if (d != null)
            {
                disks = d;
                var rem = d.Where(x => x[1].StartsWith("Amovível") && x[3] != "—").ToList();
                if (rem.Count > 0) Perif.Info("card", "lido: " + string.Join(", ", rem.Select(x => x[0] + " (" + x[3] + ")").ToArray()) + " — confirme que é o cartão e não uma pen");
                eject.Visible = cd;
            }
            try { audio = AudioEp.List().OrderBy(x => x.Input).Select(x => new[] { x.Name, x.Input ? "Entrada" : "Saída", x.StateText, x.Default ? "Sim" : "" }).ToList(); } catch { }
            if (!PenSpeed.Busy && !note.Text.Contains("MB/s")) note.Text = "Ligue uma pen (de preferência USB 3) a cada porta, uma de cada vez: a porta fica marcada como testada e mostra a velocidade. Uma porta USB 3 que só chega a 480 Mb/s com uma pen USB 3 tem a parte USB 3 avariada (ou o cabo/pen é USB 2). Ligue também um monitor a cada saída de vídeo. \"Medir velocidade da pen\" escreve e lê 256 MB para ver os MB/s reais da porta." + (err != "" ? "  " + err : "");
            Fill();
        }

        void Fill()
        {
            if (tg.Tab == 0)
            {
                var rows = new List<string[]>();
                lock (tested)
                {
                    foreach (var u in ports.Where(x => !x.Hidden && x.Connectable))
                    {
                        int t;
                        bool ok = tested.TryGetValue(u.Key, out t);
                        string ms; lock (speeds) speeds.TryGetValue(u.Key, out ms);
                        rows.Add(new[] { u.Hub + " · porta " + u.Label, u.Type, u.Connected ? u.Name : "vazia", u.Connected ? UsbPort.SpeedText(u.Speed, u.SsPlus) : "—", ok ? "OK · " + UsbPort.SpeedText(t / 2, t % 2 == 1) : "Não", ms ?? "—" });
                    }
                }
                foreach (var u in ports.Where(x => !x.Hidden && !x.Connectable && x.Connected))
                    rows.Add(new[] { u.Hub + " · porta " + u.Label, "Interna", u.Name, UsbPort.SpeedText(u.Speed, u.SsPlus), "—", "—" });
                if (rows.Count == 0) rows.Add(new[] { err != "" ? err : busy ? "A ler as portas…" : "Nenhuma porta USB encontrada.", "", "", "", "", "" });
                tg.Grid.Fill(new[] { "Porta#150", "Tipo#70", "Ligado agora#170", "Velocidade#110", "Testada#120", "Escrita / leitura#110" }, rows);
            }
            else if (tg.Tab == 1) tg.Grid.Fill(new[] { "Monitor#150", "Ligação#120", "Tamanho#50", "Ano#50" }, video.Count > 0 ? video : new List<string[]> { new[] { "Nenhum monitor identificado.", "", "", "" } });
            else if (tg.Tab == 2) tg.Grid.Fill(new[] { "Dispositivo#200", "Tipo#60", "Estado#120", "Predefinido#60" }, audio);
            else tg.Grid.Fill(new[] { "Unidade#50", "Tipo#120", "Nome#180", "Tamanho#70" }, disks.Count > 0 ? disks : new List<string[]> { new[] { "—", "Insira um cartão SD ou um disco no leitor ótico.", "", "" } });
        }
    }

    // ================================================================== resumo
    public class SumSub : PSub
    {
        readonly TabGrid tg = new TabGrid { Title = "Resumo dos periféricos" };
        readonly Btn ok, bad, na, clr;
        readonly Label txt;
        Dictionary<string, List<string>> inv;
        int ver = -1;
        bool loading;

        static readonly Dictionary<string, string> InvKey = new Dictionary<string, string> { { "finger", "Biometric" }, { "odd", "CDROM" }, { "card", "Card" }, { "cam", "Camera" }, { "bt", "Bluetooth" }, { "touch", "Touch" } };

        public SumSub() : base("Resumo")
        {
            ok = new Btn("Funciona", (o, e) => Mark(1)) { Height = UI.S(27) };
            bad = new Btn("Com defeito", (o, e) => Mark(2)) { Height = UI.S(27) };
            na = new Btn("Não tem", (o, e) => Mark(3)) { Height = UI.S(27) };
            clr = new Btn("Limpar", (o, e) => Mark(0)) { Height = UI.S(27) };
            tg.Controls.AddRange(new Control[] { ok, bad, na, clr });
            txt = Txt("Selecione uma linha e escolha o resultado. Os itens sem teste automático (carregador, botão de ligar, retroiluminação, estado físico) avaliam-se aqui. Só os itens avaliados entram no relatório; \"Novo cliente\", no Início, limpa esta lista.");
            txt.BackColor = UI.Bg;
            Controls.Add(tg); Controls.Add(txt);
        }

        protected override void Lay(Rectangle r)
        {
            tg.SetBounds(r.X, r.Y, r.Width, r.Height - UI.S(44));
            txt.SetBounds(r.X + UI.S(4), r.Bottom - UI.S(38), r.Width - UI.S(8), UI.S(38));
            int x = tg.Width - UI.S(10);
            foreach (var b in new[] { clr, na, bad, ok }) { x -= b.Width; b.Location = new Point(x, UI.S(6)); x -= UI.S(6); }
        }

        void Mark(int s)
        {
            var row = tg.Grid.CurrentRow;
            int ri = row == null ? -1 : tg.Grid.Orig(row.Index);
            if (ri < 0 || ri >= Perif.Items.Count) return;
            Perif.Set(Perif.Items[ri].Key, s);
            Fill();
        }

        public override void OnShow()
        {
            if (inv != null || loading) return;
            loading = true;
            Bg(() =>
            {
                var d = Inventory.Load();
                Ui(() =>
                {
                    inv = d; loading = false;
                    List<string> l;
                    if (Perif.Get("finger").Detail == "") Perif.Info("finger", d.TryGetValue("Biometric", out l) ? "detetado: " + l[0] : "não detetado pelo Windows");
                    if (Perif.Get("odd").Detail == "") Perif.Info("odd", d.TryGetValue("CDROM", out l) ? "detetado: " + l[0] : "não detetado");
                    ver = -1; Fill();
                });
            });
        }

        public override void Tick() { base.Tick(); if (ver != Perif.Ver) Fill(); }

        void Fill()
        {
            ver = Perif.Ver;
            tg.Grid.Fill(new[] { "Item#150", "Resultado#70", "Detalhe#280", "Detetado#130" }, Perif.Items.Select(x =>
            {
                string k, det = "";
                List<string> l;
                if (inv != null && InvKey.TryGetValue(x.Key, out k)) det = inv.TryGetValue(k, out l) ? string.Join(", ", l.ToArray()) : "não";
                return new[] { x.Name, Perif.StName(x.State), x.Detail, det };
            }).ToList());
        }
    }
}
