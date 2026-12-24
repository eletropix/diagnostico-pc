// Teclado e rato: o mesmo desenho e a mesma forma de testar do "Teste de Teclado e Rato" da EletroPix (projeto teste-teclado),
// feitos de raiz em WinForms (sem página web): teclado PT-PT com AltGr, LEDs, teclas premidas/testadas/com falha, toque duplo, tecla presa,
// teclas em simultâneo; rato com botões, roda, desenho do movimento, saltos do sensor e polling. Os resultados vão para a lista e para o relatório.
// Desenvolvido por eletropix.pt
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace HardTest
{
    /// <summary>Separador "Teclado e rato" da página Periféricos.</summary>
    public class KbmSub : PSub
    {
        readonly KbmView view = new KbmView();

        public KbmSub() : base("Teclado e rato", "kbd", "mouse")
        {
            Controls.Add(view);
            Perif.Cleared += view.Reset;
        }

        protected override void Lay(Rectangle r) { view.Bounds = r; }
        public override void OnShow() { view.Active(true); }
        public override void OnHide() { view.Active(false); }
    }

    /// <summary>Uma tecla do desenho: posição em unidades (1 = tecla normal), etiquetas de cima, principal e AltGr.</summary>
    public class KKey
    {
        public string Code, T, B, R, Name;
        public int Sc;
        public float X, Y, W, H;
        public bool C, Small, Enter, Np, Npk;
    }

    public class KbmView : Dbl
    {
        // ------------------------------------------------------------ desenho do teclado (igual ao da página)
        const float RowM = 1.5f;   // y da primeira linha principal
        static readonly List<KKey> Keys = Build();
        static readonly Dictionary<int, KKey> BySc = Keys.ToDictionary(k => k.Sc);

        static void Add(List<KKey> l, string code, int sc, float x, float y, float w, float h, string t, string b, string r, string f, string name = "")
        {
            var fl = " " + f + " ";
            var k = new KKey { Code = code, Sc = sc, X = x, Y = y, W = w, H = h, T = t, B = b, R = r, C = fl.Contains(" c "), Small = fl.Contains(" small "), Enter = fl.Contains(" enter "), Np = fl.Contains(" np "), Npk = fl.Contains(" npk ") };
            k.Name = name != "" ? name : k.Np ? t : b != "" ? b : code;
            l.Add(k);
        }

        static List<KKey> Build()
        {
            var l = new List<KKey>();
            float R = RowM;
            Add(l, "Escape", 0x01, 0, 0, 1, 1, "", "Esc", "", "c");
            for (int i = 0; i < 12; i++)
            {
                float x = i < 4 ? 2 + i : i < 8 ? 6.5f + (i - 4) : 11 + (i - 8);
                Add(l, "F" + (i + 1), i < 10 ? 0x3B + i : 0x57 + (i - 10), x, 0, 1, 1, "", "F" + (i + 1), "", "c");
            }
            Add(l, "PrintScreen", 0x137, 15.25f, 0, 1, 1, "", "Prt Sc", "", "c small", "Print Screen");
            Add(l, "ScrollLock", 0x46, 16.25f, 0, 1, 1, "", "Scr Lk", "", "c small", "Scroll Lock");
            Add(l, "Pause", 0x45, 17.25f, 0, 1, 1, "", "Pause", "", "c small");

            var r1 = new[] { new[] { "Backquote", "|", "\\", "" }, new[] { "Digit1", "!", "1", "" }, new[] { "Digit2", "\"", "2", "@" }, new[] { "Digit3", "#", "3", "£" },
                new[] { "Digit4", "$", "4", "§" }, new[] { "Digit5", "%", "5", "€" }, new[] { "Digit6", "&", "6", "" }, new[] { "Digit7", "/", "7", "{" },
                new[] { "Digit8", "(", "8", "[" }, new[] { "Digit9", ")", "9", "]" }, new[] { "Digit0", "=", "0", "}" }, new[] { "Minus", "?", "'", "" }, new[] { "Equal", "»", "«", "" } };
            for (int i = 0; i < r1.Length; i++) Add(l, r1[i][0], i == 0 ? 0x29 : 0x01 + i, i, R, 1, 1, r1[i][1], r1[i][2], r1[i][3], "");
            Add(l, "Backspace", 0x0E, 13, R, 2, 1, "", "⟵ Backspace", "", "c", "Backspace");

            Add(l, "Tab", 0x0F, 0, R + 1, 1.5f, 1, "", "Tab ⇆", "", "c", "Tab");
            const string q = "QWERTYUIOP";
            for (int i = 0; i < q.Length; i++) Add(l, "Key" + q[i], 0x10 + i, 1.5f + i, R + 1, 1, 1, "", q[i].ToString(), q[i] == 'E' ? "€" : "", "c");
            Add(l, "BracketLeft", 0x1A, 11.5f, R + 1, 1, 1, "*", "+", "¨", "");
            Add(l, "BracketRight", 0x1B, 12.5f, R + 1, 1, 1, "`", "´", "", "");
            Add(l, "Enter", 0x1C, 13.5f, R + 1, 1.5f, 2, "", "Enter ↵", "", "enter", "Enter");

            Add(l, "CapsLock", 0x3A, 0, R + 2, 1.75f, 1, "", "Caps Lock", "", "c small");
            const string a = "ASDFGHJKL";
            for (int i = 0; i < a.Length; i++) Add(l, "Key" + a[i], 0x1E + i, 1.75f + i, R + 2, 1, 1, "", a[i].ToString(), "", "c");
            Add(l, "Semicolon", 0x27, 10.75f, R + 2, 1, 1, "", "Ç", "", "c");
            Add(l, "Quote", 0x28, 11.75f, R + 2, 1, 1, "ª", "º", "", "");
            Add(l, "Backslash", 0x2B, 12.75f, R + 2, 1, 1, "^", "~", "", "");

            Add(l, "ShiftLeft", 0x2A, 0, R + 3, 1.25f, 1, "", "⇧ Shift", "", "c small", "Shift esq.");
            Add(l, "IntlBackslash", 0x56, 1.25f, R + 3, 1, 1, ">", "<", "", "");
            const string z = "ZXCVBNM";
            for (int i = 0; i < z.Length; i++) Add(l, "Key" + z[i], 0x2C + i, 2.25f + i, R + 3, 1, 1, "", z[i].ToString(), "", "c");
            Add(l, "Comma", 0x33, 9.25f, R + 3, 1, 1, ";", ",", "", "");
            Add(l, "Period", 0x34, 10.25f, R + 3, 1, 1, ":", ".", "", "");
            Add(l, "Slash", 0x35, 11.25f, R + 3, 1, 1, "_", "-", "", "");
            Add(l, "ShiftRight", 0x36, 12.25f, R + 3, 2.75f, 1, "", "⇧ Shift", "", "c", "Shift dir.");

            Add(l, "ControlLeft", 0x1D, 0, R + 4, 1.25f, 1, "", "Ctrl", "", "c small", "Ctrl esq.");
            Add(l, "MetaLeft", 0x15B, 1.25f, R + 4, 1.25f, 1, "", "Win", "", "c small", "Win esq.");
            Add(l, "AltLeft", 0x38, 2.5f, R + 4, 1.25f, 1, "", "Alt", "", "c small");
            Add(l, "Space", 0x39, 3.75f, R + 4, 6.25f, 1, "", "Espaço", "", "c");
            Add(l, "AltRight", 0x138, 10, R + 4, 1.25f, 1, "", "Alt Gr", "", "c small");
            Add(l, "MetaRight", 0x15C, 11.25f, R + 4, 1.25f, 1, "", "Win", "", "c small", "Win dir.");
            Add(l, "ContextMenu", 0x15D, 12.5f, R + 4, 1.25f, 1, "", "Menu", "", "c small");
            Add(l, "ControlRight", 0x11D, 13.75f, R + 4, 1.25f, 1, "", "Ctrl", "", "c small", "Ctrl dir.");

            Add(l, "Insert", 0x152, 15.25f, R, 1, 1, "", "Insert", "", "c small");
            Add(l, "Home", 0x147, 16.25f, R, 1, 1, "", "Home", "", "c small");
            Add(l, "PageUp", 0x149, 17.25f, R, 1, 1, "", "Pg Up", "", "c small", "Page Up");
            Add(l, "Delete", 0x153, 15.25f, R + 1, 1, 1, "", "Delete", "", "c small");
            Add(l, "End", 0x14F, 16.25f, R + 1, 1, 1, "", "End", "", "c small");
            Add(l, "PageDown", 0x151, 17.25f, R + 1, 1, 1, "", "Pg Dn", "", "c small", "Page Down");
            Add(l, "ArrowUp", 0x148, 16.25f, R + 3, 1, 1, "", "▲", "", "c", "Seta ▲");
            Add(l, "ArrowLeft", 0x14B, 15.25f, R + 4, 1, 1, "", "◀", "", "c", "Seta ◀");
            Add(l, "ArrowDown", 0x150, 16.25f, R + 4, 1, 1, "", "▼", "", "c", "Seta ▼");
            Add(l, "ArrowRight", 0x14D, 17.25f, R + 4, 1, 1, "", "▶", "", "c", "Seta ▶");

            const float N = 18.5f;
            Add(l, "NumLock", 0x145, N, R, 1, 1, "", "Num Lock", "", "c small npk");
            Add(l, "NumpadDivide", 0x135, N + 1, R, 1, 1, "", "/", "", "c npk", "Num /");
            Add(l, "NumpadMultiply", 0x37, N + 2, R, 1, 1, "", "*", "", "c npk", "Num *");
            Add(l, "NumpadSubtract", 0x4A, N + 3, R, 1, 1, "", "-", "", "c npk", "Num -");
            Add(l, "Numpad7", 0x47, N, R + 1, 1, 1, "7", "Home", "", "np npk", "Num 7");
            Add(l, "Numpad8", 0x48, N + 1, R + 1, 1, 1, "8", "▲", "", "np npk", "Num 8");
            Add(l, "Numpad9", 0x49, N + 2, R + 1, 1, 1, "9", "Pg Up", "", "np npk", "Num 9");
            Add(l, "NumpadAdd", 0x4E, N + 3, R + 1, 1, 2, "", "+", "", "c npk", "Num +");
            Add(l, "Numpad4", 0x4B, N, R + 2, 1, 1, "4", "◀", "", "np npk", "Num 4");
            Add(l, "Numpad5", 0x4C, N + 1, R + 2, 1, 1, "5", "", "", "np npk", "Num 5");
            Add(l, "Numpad6", 0x4D, N + 2, R + 2, 1, 1, "6", "▶", "", "np npk", "Num 6");
            Add(l, "Numpad1", 0x4F, N, R + 3, 1, 1, "1", "End", "", "np npk", "Num 1");
            Add(l, "Numpad2", 0x50, N + 1, R + 3, 1, 1, "2", "▼", "", "np npk", "Num 2");
            Add(l, "Numpad3", 0x51, N + 2, R + 3, 1, 1, "3", "Pg Dn", "", "np npk", "Num 3");
            Add(l, "NumpadEnter", 0x11C, N + 3, R + 3, 1, 2, "", "Enter", "", "c small npk", "Num Enter");
            Add(l, "Numpad0", 0x52, N, R + 4, 2, 1, "0", "Ins", "", "np npk", "Num 0");
            Add(l, "NumpadDecimal", 0x53, N + 2, R + 4, 1, 1, ".", "Del", "", "np npk", "Num .");
            return l;
        }

        // ------------------------------------------------------------ cores da página (logótipo)
        static readonly Color Tested = UI.Verde, TestedEdge = UI.VerdeEdge, Down = UI.Amarelo, DownEdge = UI.AmareloHover, DownTxt = UI.AmareloTxt, DownSub = UI.C(0x2A2022), Fault = UI.Vermelho;
        const int KbChatterMs = 50, MouseChatterMs = 80, StuckMs = 3000, JumpPx = 100;

        // ------------------------------------------------------------ estado
        bool compact;
        readonly HashSet<int> tested = new HashSet<int>(), downNow = new HashSet<int>(), stuck = new HashSet<int>();
        readonly Dictionary<int, int> faults = new Dictionary<int, int>();
        readonly Dictionary<int, uint> lastDown = new Dictionary<int, uint>();
        readonly Dictionary<int, long> downAt = new Dictionary<int, long>();
        readonly List<int> order = new List<int>();   // ordem em que as teclas foram premidas (para "Premidas agora")
        readonly SortedSet<string> extras = new SortedSet<string>();
        int maxSim;
        string iKey = "–", iCode = "–", iKC = "–", iMLast = "–", extraLine = "";

        static readonly string[] MN = { "left", "mid", "right", "up", "down" };
        static readonly string[] MName = { "Botão esquerdo", "Botão do meio", "Botão direito", "Scroll para cima", "Scroll para baixo" };
        static readonly string[] MList = { "Botão esquerdo", "Botão do meio (roda)", "Botão direito", "Scroll para cima", "Scroll para baixo" };
        readonly bool[] mTested = new bool[5], mDown = new bool[5];
        readonly int[] mCount = new int[5], mFault = new int[5];
        readonly long[] mLast = { -1, -1, -1, -1, -1 }, wheelAt = new long[5];

        int jumps, hzNow, hzMax;
        bool moved;
        Point? lastPt;
        long lastPtT;
        Bitmap padBmp;
        readonly Queue<long> samples = new Queue<long>();

        readonly Stopwatch sw = Stopwatch.StartNew();
        readonly Timer timer = new Timer { Interval = 250 };
        bool active, ledNum, ledCaps, ledScr;

        readonly Btn bTkl, bReset, bRep, bClr;

        // ------------------------------------------------------------ geometria (calculada em Relayout)
        Rectangle rCards, rBoard, rLegend, rStatus, rMouse, rZone, rList, rPad, rBar;
        float u, kx, ky;
        bool side;

        public KbmView()
        {
            BackColor = UI.Bg;
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            bTkl = new Btn("Compacto (TKL)", (o, e) => { SetCompact(!compact); Focus(); }) { Height = UI.S(34) };
            bReset = new Btn("Reiniciar", (o, e) => { Reset(); Focus(); }) { Height = UI.S(34) };
            bRep = new Btn("Ver relatório", (o, e) => ShowReport()) { Height = UI.S(34), IsPrimary = true };
            bClr = new Btn("Limpar", (o, e) => { ClearPad(); Focus(); }) { Height = UI.S(28) };
            Controls.AddRange(new Control[] { bTkl, bReset, bRep, bClr });
            compact = Settings.Get("perif.tkl") == "1";
            bTkl.Text = compact ? "Completo" : "Compacto (TKL)";
            timer.Tick += (o, e) => Tick250();
        }

        IEnumerable<KKey> Vis { get { return compact ? Keys.Where(k => !k.Npk) : Keys; } }
        float KbW { get { return compact ? 18.5f : 22.5f; } }

        public void Active(bool on)
        {
            active = on;
            Hook(on);
            Raw(on);
            timer.Enabled = on;
            if (on) { Focus(); Report(); }
            else { downNow.Clear(); downAt.Clear(); order.Clear(); Array.Clear(mDown, 0, 5); }
            Invalidate();
        }

        void SetCompact(bool v)
        {
            compact = v;
            Settings.Set("perif.tkl", v ? "1" : "");
            bTkl.Text = v ? "Completo" : "Compacto (TKL)";
            Relayout();
            Report();
            Invalidate();
        }

        public void Reset()
        {
            tested.Clear(); downNow.Clear(); stuck.Clear(); faults.Clear(); lastDown.Clear(); downAt.Clear(); order.Clear(); extras.Clear();
            maxSim = 0; iKey = iCode = iKC = iMLast = "–"; extraLine = "";
            Array.Clear(mTested, 0, 5); Array.Clear(mDown, 0, 5); Array.Clear(mCount, 0, 5); Array.Clear(mFault, 0, 5);
            for (int i = 0; i < 5; i++) mLast[i] = -1;
            jumps = hzNow = hzMax = 0; moved = false; samples.Clear();
            ClearPad();
            Report();
            Invalidate();
        }

        // ------------------------------------------------------------ disposição
        protected override void OnResize(EventArgs e) { base.OnResize(e); Relayout(); }

        void Relayout()
        {
            if (Width < 100 || Height < 100) return;
            int W = Width, H = Height, gap = UI.S(8);
            rCards = new Rectangle(0, 0, W, UI.S(48));
            int lgH = UI.S(36), stH = UI.S(38), bp = UI.S(12), top = rCards.Bottom + gap, ledH = compact ? UI.S(24) : 0;
            int below = UI.S(4) + lgH + stH;   // legenda com os botões e 2 linhas de estado
            // 1) como na página: rato por baixo do teclado
            int mh = Math.Min(UI.S(190), Math.Max(UI.S(136), (int)(H * .3)));
            float uS = Math.Min((W - 2 * bp) / KbW, (H - mh - gap - below - top - 2 * bp - ledH) / 6.5f);
            // 2) janela baixa: rato numa coluna à direita, para o teclado ficar maior
            int wm = Math.Min(UI.S(360), Math.Max(UI.S(300), W / 4));
            float uC = Math.Min((W - wm - UI.S(16) - 2 * bp) / KbW, (H - below - top - 2 * bp - ledH) / 6.5f);
            side = uS < UI.S(40) && uC > uS * 1.2f;
            int kw = side ? W - wm - UI.S(16) : W;
            u = Math.Max(12, Math.Min(UI.S(54), side ? uC : uS));
            int bw = (int)(KbW * u) + 2 * bp, bh = (int)(6.5f * u) + 2 * bp + ledH;
            rBoard = new Rectangle((kw - bw) / 2, top, bw, bh);
            kx = rBoard.X + bp; ky = rBoard.Y + bp;
            rLegend = new Rectangle(0, rBoard.Bottom + UI.S(4), kw, lgH);
            rStatus = new Rectangle(0, rLegend.Bottom, kw, stH);
            int bx = kw;
            foreach (var btn in new[] { bRep, bReset, bTkl }) { btn.Height = UI.S(30); bx -= btn.Width; btn.Location = new Point(bx, rLegend.Y + (lgH - btn.Height) / 2); bx -= UI.S(8); }
            int p = UI.S(14);
            if (!side)
            {
                rMouse = new Rectangle(0, H - mh, W, mh);
                int ih = mh - 2 * p;
                rZone = new Rectangle(p, rMouse.Y + p, Math.Min(UI.S(260), W / 4), ih);
                rList = new Rectangle(rZone.Right + UI.S(24), rMouse.Y + p, Math.Min(UI.S(270), W / 4), ih);
                int px = rList.Right + UI.S(24);
                rBar = new Rectangle(px, rMouse.Bottom - p - UI.S(28), W - p - px, UI.S(28));
                rPad = new Rectangle(px, rMouse.Y + p, W - p - px, rBar.Top - UI.S(8) - (rMouse.Y + p));
            }
            else
            {
                rMouse = new Rectangle(W - wm, top, wm, H - top);
                int zh = Math.Min(UI.S(170), (rMouse.Height - 2 * p) / 2), zw = (wm - 2 * p) * 2 / 5;
                rZone = new Rectangle(rMouse.X + p, rMouse.Y + p, zw, zh);
                rList = new Rectangle(rZone.Right + UI.S(12), rMouse.Y + p, rMouse.Right - p - rZone.Right - UI.S(12), zh);
                rBar = new Rectangle(rMouse.X + p, rMouse.Bottom - p - UI.S(28), wm - 2 * p, UI.S(28));
                rPad = new Rectangle(rMouse.X + p, rZone.Bottom + UI.S(12), wm - 2 * p, rBar.Top - UI.S(8) - rZone.Bottom - UI.S(12));
            }
            bClr.Location = new Point(rBar.Right - bClr.Width, rBar.Y);
            ClearPad();
        }

        void ClearPad()
        {
            lastPt = null;
            if (rPad.Width < 4 || rPad.Height < 4) return;
            if (padBmp == null || padBmp.Width != rPad.Width || padBmp.Height != rPad.Height) { if (padBmp != null) padBmp.Dispose(); padBmp = new Bitmap(rPad.Width, rPad.Height); }
            using (var g = Graphics.FromImage(padBmp)) g.Clear(Color.Transparent);
            Invalidate(rPad);
        }

        RectangleF Cell(KKey k) { return new RectangleF(kx + k.X * u, ky + k.Y * u, k.W * u, k.H * u); }

        // ------------------------------------------------------------ teclado: hook de baixo nível (apanha também Windows, Alt+Tab, Alt+F4, Print Screen)
        delegate IntPtr LLProc(int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, LLProc p, IntPtr mod, int tid);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        LLProc proc;
        IntPtr hook;
        bool hookFail;
        static readonly bool DevKeys = App.Dev.Contains("K");   // autoteste: aceita teclas simuladas e não exige a janela à frente

        void Hook(bool on)
        {
            if (on && hook == IntPtr.Zero) { proc = Proc; hook = SetWindowsHookEx(13, proc, GetModuleHandle(null), 0); hookFail = hook == IntPtr.Zero; }
            else if (!on && hook != IntPtr.Zero) { UnhookWindowsHookEx(hook); hook = IntPtr.Zero; }
        }

        bool Front { get { return TopLevelControl != null && (DevKeys || GetForegroundWindow() == TopLevelControl.Handle); } }

        IntPtr Proc(int code, IntPtr w, IntPtr l)
        {
            try
            {
                if (code >= 0 && active && IsHandleCreated && Visible && Front)
                {
                    int vk = Marshal.ReadInt32(l), sc = Marshal.ReadInt32(l, 4), fl = Marshal.ReadInt32(l, 8), t = Marshal.ReadInt32(l, 12);
                    if ((fl & 0x10) == 0 || DevKeys) OnKey(vk, sc, (fl & 1) != 0, (fl & 0x80) != 0, (uint)t);   // ignora teclas injetadas por programas
                    if (vk != 0x14 && vk != 0x90 && vk != 0x91) return (IntPtr)1;   // Caps, Num e Scroll Lock passam, para os LEDs acenderem
                }
            }
            catch { }
            return CallNextHookEx(hook, code, w, l);
        }

        static string ExtraName(int vk)
        {
            switch (vk)
            {
                case 0xAD: return "Silenciar"; case 0xAE: return "Volume −"; case 0xAF: return "Volume +"; case 0xB0: return "Faixa seguinte"; case 0xB1: return "Faixa anterior";
                case 0xB2: return "Parar"; case 0xB3: return "Reproduzir/pausa"; case 0xB4: return "Correio"; case 0xB5: return "Multimédia"; case 0xB6: return "App 1"; case 0xB7: return "Calculadora";
                case 0xA6: return "Retroceder"; case 0xA7: return "Avançar"; case 0xA8: return "Atualizar"; case 0xA9: return "Parar (browser)"; case 0xAA: return "Pesquisar"; case 0xAB: return "Favoritos"; case 0xAC: return "Página inicial";
                case 0x5F: return "Suspender";
                default: return vk >= 0x7C && vk <= 0x87 ? "F" + (vk - 0x6F) : "tecla 0x" + vk.ToString("X2");
            }
        }

        void OnKey(int vk, int sc, bool ext, bool up, uint t)
        {
            int k = sc | (ext ? 0x100 : 0);
            if (vk == 0x13) k = 0x45;          // Pause
            else if (vk == 0x90) k = 0x145;    // Num Lock
            else if (vk == 0x2C) k = 0x137;    // Print Screen
            else if (k == 0x136) k = 0x36;     // Shift direito com a flag estendida
            KKey key;
            if (!BySc.TryGetValue(k, out key))
            {
                if (sc > 0xFF || k == 0x12A || vk == 0xFF || vk == 0) return;   // teclas falsas do Windows (AltGr, Shift do Num Lock)
                if (!up)
                {
                    var n = ExtraName(vk);
                    extras.Add(n);
                    extraLine = "Tecla extra detetada: " + n + " (keyCode " + vk + ")";
                    iKey = n; iCode = "0x" + sc.ToString("X2"); iKC = vk.ToString();
                    Report(); Invalidate();
                }
                return;
            }
            iKey = key.Name; iCode = key.Code; iKC = vk.ToString();
            if (!up)
            {
                if (!downNow.Contains(k))   // toque novo (as repetições automáticas não contam)
                {
                    uint p;
                    if (lastDown.TryGetValue(k, out p) && t - p < KbChatterMs) { int c; faults.TryGetValue(k, out c); faults[k] = c + 1; }
                    lastDown[k] = t;
                    downAt[k] = sw.ElapsedMilliseconds;
                    downNow.Add(k);
                    order.Add(k);
                    maxSim = Math.Max(maxSim, downNow.Count);
                }
                tested.Add(k);
                if (compact && key.Npk) extraLine = "Tecla do teclado numérico detetada: " + key.Name + " (oculta no modo compacto)";
            }
            else
            {
                Release(k);
                if (k == 0x2A || k == 0x36) { Release(0x2A); Release(0x36); }   // largar um Shift pode "engolir" o largar do outro
                tested.Add(k);   // Print Screen às vezes só envia o largar
            }
            Report();
            Invalidate();
        }

        void Release(int k) { downNow.Remove(k); downAt.Remove(k); order.Remove(k); }

        // ------------------------------------------------------------ rato
        [StructLayout(LayoutKind.Sequential)] struct RawDev { public ushort Page, Usage; public int Flags; public IntPtr Target; }
        [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(RawDev[] d, int n, int size);
        bool rawOn;

        void Raw(bool on)
        {
            if (!IsHandleCreated || on == rawOn) return;
            var d = new[] { new RawDev { Page = 1, Usage = 2, Flags = on ? 0 : 1, Target = on ? Handle : IntPtr.Zero } };
            RegisterRawInputDevices(d, 1, Marshal.SizeOf(typeof(RawDev)));
            rawOn = on;
            samples.Clear();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0xFF) { samples.Enqueue(sw.ElapsedMilliseconds); if (samples.Count > 20000) samples.Dequeue(); }   // WM_INPUT: cada leitura do rato
            else if (m.Msg == 0x20E && active)   // roda horizontal: botão extra
            {
                bool right = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF) > 0;
                iMLast = right ? "Scroll ▶" : "Scroll ◀";
                extraLine = "Botão extra do rato detetado: roda horizontal (" + (right ? "direita" : "esquerda") + ")";
                Invalidate();
            }
            base.WndProc(ref m);
        }

        static int Idx(MouseButtons b) { return b == MouseButtons.Left ? 0 : b == MouseButtons.Middle ? 1 : b == MouseButtons.Right ? 2 : -1; }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); if (active && Front) Focus(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (!active) return;
            iMLast = e.Button == MouseButtons.Left ? "Esquerdo" : e.Button == MouseButtons.Middle ? "Meio" : e.Button == MouseButtons.Right ? "Direito"
                : e.Button == MouseButtons.XButton1 ? "Lateral (Retroceder)" : e.Button == MouseButtons.XButton2 ? "Lateral (Avançar)" : "Botão " + e.Button;
            int i = Idx(e.Button);
            if (i < 0) { extraLine = "Botão extra do rato detetado: " + iMLast; extras.Add("rato: " + iMLast); Report(); Invalidate(); return; }
            long t = sw.ElapsedMilliseconds;
            if (mLast[i] >= 0 && t - mLast[i] < MouseChatterMs) mFault[i]++;   // dois cliques em menos de 80 ms: o botão está a "duplicar"
            mLast[i] = t;
            mDown[i] = true;
            Hit(i);
        }

        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); int i = Idx(e.Button); if (i >= 0) { mDown[i] = false; Invalidate(); } }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!active || e.Delta == 0) return;
            int i = e.Delta > 0 ? 3 : 4;
            iMLast = i == 3 ? "Scroll ▲" : "Scroll ▼";
            wheelAt[i] = sw.ElapsedMilliseconds;
            Hit(i);
        }

        void Hit(int i) { mTested[i] = true; mCount[i]++; Report(); Invalidate(); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!active || padBmp == null) return;
            if (!rPad.Contains(e.Location)) { lastPt = null; return; }
            var pt = new Point(e.X - rPad.X, e.Y - rPad.Y);
            long t = sw.ElapsedMilliseconds;
            using (var g = Graphics.FromImage(padBmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (lastPt.HasValue)
                {
                    var lp = lastPt.Value;
                    double d = Math.Sqrt((pt.X - lp.X) * (pt.X - lp.X) + (pt.Y - lp.Y) * (pt.Y - lp.Y));
                    if (d > UI.S(JumpPx) && t - lastPtT < 50)
                    {
                        jumps++;
                        int r = UI.S(5);
                        using (var b = new SolidBrush(Fault)) g.FillEllipse(b, pt.X - r, pt.Y - r, 2 * r, 2 * r);
                        Report();
                        Invalidate(rCards);
                    }
                    else using (var p = new Pen(UI.Blu, UI.S(2)) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(p, lp, pt);
                }
            }
            lastPt = pt; lastPtT = t;
            if (!moved) { moved = true; Report(); }
            Invalidate(rPad);
            Invalidate(rBar);
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); lastPt = null; }

        static int Nominal(int hz) { return new[] { 125, 250, 500, 1000, 2000, 4000, 8000 }.OrderBy(b => Math.Abs(b - hz)).First(); }

        // ------------------------------------------------------------ a cada 250 ms: teclas presas, polling, LEDs, roda
        void Tick250()
        {
            long now = sw.ElapsedMilliseconds;
            bool rep = false;
            if (!Front && downNow.Count > 0) { downNow.Clear(); downAt.Clear(); order.Clear(); }   // a janela perdeu o foco
            foreach (var kv in downAt.ToList())
                if (now - kv.Value > StuckMs && stuck.Add(kv.Key)) rep = true;
            // polling: leituras reais do rato numa janela deslizante de 500 ms
            while (samples.Count > 0 && now - samples.Peek() > 500) samples.Dequeue();
            if (samples.Count >= 15)
            {
                long span = samples.Last() - samples.Peek();
                if (span > 150)
                {
                    hzNow = (int)Math.Round((samples.Count - 1) * 1000.0 / span);
                    if (hzNow > hzMax) { hzMax = hzNow; rep = true; }
                }
            }
            else if (samples.Count == 0) hzNow = 0;
            bool n = Control.IsKeyLocked(System.Windows.Forms.Keys.NumLock), c = Control.IsKeyLocked(System.Windows.Forms.Keys.CapsLock), s = Control.IsKeyLocked(System.Windows.Forms.Keys.Scroll);
            ledNum = n; ledCaps = c; ledScr = s;
            if (rep) Report();
            Invalidate();
        }

        // ------------------------------------------------------------ resultados para a lista e o relatório
        int Faults
        {
            get
            {
                var vis = new HashSet<int>(Vis.Select(k => k.Sc));
                int keysBad = faults.Keys.Concat(stuck).Where(vis.Contains).Distinct().Count();
                return keysBad + mFault.Count(x => x > 0) + (jumps > 0 ? 1 : 0);
            }
        }

        void Report()
        {
            var vis = Vis.ToList();
            int n = vis.Count(k => tested.Contains(k.Sc));
            string s = "";
            if (n > 0)
            {
                s = n + " de " + vis.Count + " teclas" + (compact ? " (sem teclado numérico)" : "");
                var miss = vis.Where(k => !tested.Contains(k.Sc)).Select(k => k.Name).ToList();
                if (miss.Count > 0 && miss.Count <= 10) s += " (faltam: " + string.Join(", ", miss) + ")";
                if (maxSim > 1) s += "; até " + maxSim + " em simultâneo";
                var dbl = vis.Where(k => faults.ContainsKey(k.Sc)).Select(k => k.Name + " (" + faults[k.Sc] + "x)").ToList();
                if (dbl.Count > 0) s += "; toque duplo: " + string.Join(", ", dbl);
                var st = vis.Where(k => stuck.Contains(k.Sc)).Select(k => k.Name).ToList();
                if (st.Count > 0) s += "; tecla presa: " + string.Join(", ", st);
                var ex = extras.Where(x => !x.StartsWith("rato: ")).ToList();
                if (ex.Count > 0) s += "; outras teclas: " + string.Join(", ", ex);
            }
            Perif.Info("kbd", s);

            string m = "";
            var ok = Enumerable.Range(0, 5).Where(i => mTested[i]).Select(i => MName[i]).ToList();
            if (ok.Count > 0 || moved)
            {
                m = ok.Count > 0 ? "testado: " + string.Join(", ", ok) : "só movimento";
                var miss = Enumerable.Range(0, 5).Where(i => !mTested[i]).Select(i => MName[i]).ToList();
                if (miss.Count > 0 && ok.Count > 0) m += " (falta: " + string.Join(", ", miss) + ")";
                if (moved) m += jumps > 0 ? "; " + jumps + " salto(s) do cursor" : "; movimento sem saltos";
                if (hzMax > 0) m += "; polling máx. " + hzMax + " Hz" + (hzMax >= 100 ? " (≈ " + Nominal(hzMax) + " Hz)" : "");
                var bad = Enumerable.Range(0, 5).Where(i => mFault[i] > 0).Select(i => MName[i] + " (" + mFault[i] + "x)").ToList();
                if (bad.Count > 0) m += "; duplo-clique involuntário: " + string.Join(", ", bad);
                var ex = extras.Where(x => x.StartsWith("rato: ")).Select(x => x.Substring(6)).ToList();
                if (ex.Count > 0) m += "; botões extra: " + string.Join(", ", ex);
            }
            Perif.Info("mouse", m);
        }

        /// <summary>Relatório em texto, com o mesmo formato da página.</summary>
        string BuildReport()
        {
            var vis = Vis.ToList();
            var okK = vis.Where(k => tested.Contains(k.Sc) && !faults.ContainsKey(k.Sc)).ToList();
            var bad = vis.Where(k => faults.ContainsKey(k.Sc)).ToList();
            var un = vis.Where(k => !tested.Contains(k.Sc)).ToList();
            var st = vis.Where(k => stuck.Contains(k.Sc)).ToList();
            string ind = new string(' ', 22);
            Func<string, string, string> L = (r, v) => "  " + r.PadRight(20) + v;
            Func<IEnumerable<string>, string> Wrap = items =>
            {
                var sb = new StringBuilder(); int col = 0;
                foreach (var x in items)
                {
                    var piece = (col > 0 ? ", " : "") + x;
                    if (col > 0 && col + piece.Length > 50) { sb.Append(",\n" + ind); col = 0; piece = x; }
                    sb.Append(piece); col += piece.Length;
                }
                return sb.ToString();
            };
            var pr = new List<string>();
            if (st.Count > 0) pr.Add(st.Count + " tecla(s) presa(s)");
            if (jumps > 0) pr.Add("sensor do rato com " + jumps + " salto(s)");
            if (bad.Count > 0) pr.Add(bad.Count + " tecla(s) com possível toque duplo");
            if (un.Count > 0) pr.Add(un.Count + " tecla(s) não testada(s)");
            if (mFault.Any(x => x > 0)) pr.Add("rato com possível duplo-clique");
            int mUn = mTested.Count(x => !x);
            if (mUn > 0) pr.Add(mUn + " função(ões) do rato não testada(s)");

            var lines = new List<string>
            {
                "RELATÓRIO DE TESTE – TECLADO E RATO",
                new string('═', 44),
                "Data:".PadRight(20) + DateTime.Now.ToString("dd/MM/yyyy HH:mm"),
                "Programa:".PadRight(20) + App.Name + " " + App.Version,
                "Layout:".PadRight(20) + "Português (PT) – " + (compact ? "Compacto TKL" : "Completo") + " (" + vis.Count + " teclas)",
                "",
                "TECLADO",
                L("Testadas:", (vis.Count - un.Count) + " de " + vis.Count),
                L("OK:", okK.Count.ToString()),
                L("Máx. simultâneas:", maxSim.ToString()),
                L("Toque duplo:", bad.Count > 0 ? Wrap(bad.Select(k => k.Name + " (" + faults[k.Sc] + "x)")) : "Nenhum"),
                L("Tecla presa:", st.Count > 0 ? Wrap(st.Select(k => k.Name)) : "Nenhuma"),
                L("Não testadas:", un.Count > 0 ? Wrap(un.Select(k => k.Name)) : "Nenhuma"),
            };
            if (extras.Count > 0) lines.Add(L("Outras teclas:", Wrap(extras)));
            lines.Add("");
            lines.Add("RATO");
            for (int i = 0; i < 5; i++)
                lines.Add(L(MName[i] + ":", mFault[i] > 0 ? "POSSÍVEL FALHA – duplo-clique (" + mFault[i] + "x em " + mCount[i] + ")" : mTested[i] ? "OK" : "Não testado"));
            lines.Add(L("Movimento:", !moved ? "Não testado" : jumps > 0 ? "POSSÍVEL FALHA – " + jumps + " salto(s) do sensor" : "OK (sem saltos)"));
            lines.Add(L("Polling (máx.):", hzMax > 0 ? (hzMax >= 100 ? hzMax + " Hz (≈ " + Nominal(hzMax) + " Hz)" : hzMax + " Hz") : "Não medido"));
            lines.Add("");
            lines.Add(new string('─', 44));
            lines.Add("RESULTADO: " + (pr.Count > 0 ? "Verificar – " + string.Join("; ", pr) : "Sem problemas detetados"));
            return string.Join("\r\n", lines);
        }

        void ShowReport()
        {
            using (var f = new Form { Text = "Relatório do teste", StartPosition = FormStartPosition.CenterParent, Size = new Size(UI.S(660), UI.S(620)), MinimizeBox = false, ShowInTaskbar = false, BackColor = Color.White, KeyPreview = true })
            {
                var tb = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Font = new Font("Consolas", 10f), Text = BuildReport(), Dock = DockStyle.Fill, BackColor = Color.White, ForeColor = UI.C(0x15181B), BorderStyle = BorderStyle.None, WordWrap = false };
                var bar = new Panel { Dock = DockStyle.Bottom, Height = UI.S(52), BackColor = UI.C(0xEEF2F5) };
                var msg = new Label { AutoSize = false, Location = new Point(UI.S(16), UI.S(16)), Size = new Size(UI.S(300), UI.S(22)), ForeColor = UI.C(0x59626B), Text = "O resultado também entra no relatório do cliente." };
                var close = new Button { Text = "Fechar", Size = new Size(UI.S(90), UI.S(32)), Anchor = AnchorStyles.Right | AnchorStyles.Top, FlatStyle = FlatStyle.System };
                var copy = new Button { Text = "Copiar", Size = new Size(UI.S(90), UI.S(32)), Anchor = AnchorStyles.Right | AnchorStyles.Top, FlatStyle = FlatStyle.System };
                close.Click += (o, e) => f.Close();
                copy.Click += (o, e) => { try { Clipboard.SetText(tb.Text); msg.Text = "Copiado!"; msg.ForeColor = UI.VerdeEdge; } catch { msg.Text = "Selecione o texto e use Ctrl+C"; } };
                bar.Controls.AddRange(new Control[] { msg, copy, close });
                bar.Resize += (o, e) => { close.Location = new Point(bar.Width - close.Width - UI.S(16), UI.S(10)); copy.Location = new Point(close.Left - copy.Width - UI.S(8), UI.S(10)); };
                var wrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(UI.S(18)), BackColor = Color.White };
                wrap.Controls.Add(tb);
                f.Controls.Add(wrap);
                f.Controls.Add(bar);
                f.CancelButton = close;
                f.Shown += (o, e) => { tb.SelectionLength = 0; close.Focus(); };
                f.ShowDialog(FindForm());
            }
            Focus();
        }

        // ------------------------------------------------------------ pintura
        static readonly Dictionary<float, Font> pxFonts = new Dictionary<float, Font>();
        static Font Px(float px, bool bold = false)
        {
            float k = (float)Math.Round(px * 2) / 2 + (bold ? 1000 : 0);
            Font f;
            if (!pxFonts.TryGetValue(k, out f)) pxFonts[k] = f = new Font("Segoe UI", Math.Max(5f, (float)Math.Round(px * 2) / 2), bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
            return f;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            if (u <= 0) return;
            var clip = e.ClipRectangle;
            if (clip.IntersectsWith(rCards)) PaintCards(g);
            if (clip.IntersectsWith(rBoard)) PaintBoard(g);
            if (clip.IntersectsWith(rLegend) || clip.IntersectsWith(rStatus)) PaintStatus(g);
            if (clip.IntersectsWith(rMouse)) PaintMouse(g);
        }

        void PaintCards(Graphics g)
        {
            var vis = Vis.ToList();
            var items = new[]
            {
                new[] { "TECLA", iKey }, new[] { "CÓDIGO", iCode }, new[] { "KEYCODE", iKC },
                new[] { "TECLAS", vis.Count(k => tested.Contains(k.Sc)) + " / " + vis.Count },
                new[] { "SIMULTÂNEAS", downNow.Count + "  (máx. " + maxSim + ")" },
                new[] { "FALHAS", Faults.ToString() },
                new[] { "RATO", mTested.Count(b => b) + " / 5" },
                new[] { "ÚLTIMO RATO", iMLast },
            };
            int gap = UI.S(8), n = items.Length, x0;
            int cw = Math.Min(UI.S(150), (rCards.Width - gap * (n - 1)) / n), ch = rCards.Height;
            x0 = rCards.X + (rCards.Width - (cw * n + gap * (n - 1))) / 2;
            int x = x0, y = rCards.Y;
            for (int i = 0; i < n; i++)
            {
                var r = new Rectangle(x, y, cw, ch);
                UI.Box(g, r, UI.Card, UI.Line, 8);
                UI.T(g, items[i][0], UI.F(7f), UI.Mut, new Rectangle(r.X + 4, r.Y + UI.S(6), r.Width - 8, UI.S(14)), TextFormatFlags.HorizontalCenter);
                var c = i == 5 && items[i][1] != "0" ? Fault : UI.Ink;
                UI.T(g, items[i][1], UI.F(10.5f, true), c, new Rectangle(r.X + 4, r.Y + UI.S(20), r.Width - 8, r.Height - UI.S(22)), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                x += cw + gap;
            }
        }

        void PaintBoard(Graphics g)
        {
            UI.Box(g, rBoard, UI.Card, UI.Line, 14);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            bool blink = sw.ElapsedMilliseconds / 600 % 2 == 0;
            float gp = Math.Max(1.5f, u * .055f);
            foreach (var k in Vis)
            {
                var c = Cell(k);
                var rc = RectangleF.FromLTRB(c.Left + gp, c.Top + gp, c.Right - gp, c.Bottom - gp);
                bool d = downNow.Contains(k.Sc), t = tested.Contains(k.Sc), f = faults.ContainsKey(k.Sc) || stuck.Contains(k.Sc);
                Color fill = UI.P2, edge = UI.P3, tc = UI.Ink, sub = UI.Mut, rc2 = UI.Blu;
                if (t) { fill = Tested; edge = TestedEdge; tc = Color.White; sub = UI.C(0xEEF2F5); rc2 = UI.C(0xEEF2F5); }
                if (f) { fill = Fault; edge = Fault; tc = Color.White; sub = UI.C(0xEEF2F5); rc2 = UI.C(0xEEF2F5); }
                if (d) { fill = Down; edge = DownEdge; tc = DownTxt; sub = DownSub; rc2 = DownSub; rc.Offset(0, Math.Max(1, u * .04f)); }
                float rad = Math.Max(2, u * .12f);
                using (var path = k.Enter ? EnterPath(rc, c, gp) : RR(rc, rad))
                using (var inner = k.Enter ? EnterPath(RectangleF.FromLTRB(rc.Left + 1, rc.Top + 1, rc.Right - 1, rc.Bottom - Math.Max(2, u * .06f)), c, gp, 1) : RR(RectangleF.FromLTRB(rc.Left + 1, rc.Top + 1, rc.Right - 1, rc.Bottom - Math.Max(2, u * .06f)), rad - 1))
                {
                    using (var b = new SolidBrush(edge)) g.FillPath(b, path);
                    using (var b = new SolidBrush(fill)) g.FillPath(b, inner);
                    if (stuck.Contains(k.Sc) && downNow.Contains(k.Sc) && blink) using (var p = new Pen(Fault, Math.Max(2, u * .05f))) { var o = RectangleF.Inflate(rc, 2, 2); using (var op = RR(o, rad + 2)) g.DrawPath(p, op); }
                }
                float fs = Math.Max(k.Small ? UI.K * 8.5f : UI.K * 10f, u * (k.Small ? .2f : .26f));
                var ir = Rectangle.Round(RectangleF.FromLTRB(rc.Left + u * .1f, rc.Top + u * .05f, rc.Right - u * .1f, rc.Bottom - u * .08f));
                if (k.C || k.Enter) fs = FitPx(g, k.B, fs, ir.Width - (k.Enter ? (int)(u * .12f) : 0), true);
                else fs = FitPx(g, k.T.Length > k.B.Length ? k.T : k.B, fs, ir.Width - (k.R != "" ? (int)(fs * .8f) : 0), !k.Np);
                if (k.Enter)
                    UI.T(g, Tr.MeasureText(g, k.B, Px(fs, true), Size.Empty, TextFormatFlags.NoPadding).Width <= ir.Width - (int)(u * .12f) ? k.B : "Enter", Px(fs, true), tc, new Rectangle(ir.X + (int)(u * .12f), ir.Y, ir.Width - (int)(u * .12f), (int)(u * .9f)), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                else if (k.C)
                {
                    Tr.DrawText(g, k.B, Px(fs, true), ir, tc, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                    if (k.R != "") UI.T(g, k.R, Px(fs * .85f), rc2, ir, TextFormatFlags.Right | TextFormatFlags.Bottom);
                }
                else
                {
                    // etiqueta de cima (Shift) em cima à esquerda, principal em baixo à esquerda, AltGr em baixo à direita (azul)
                    UI.T(g, k.T, Px(fs, k.Np), k.Np ? tc : sub, ir, TextFormatFlags.Left | TextFormatFlags.Top);
                    UI.T(g, k.B, Px(k.Np ? fs * .8f : fs, !k.Np), k.Np ? sub : tc, ir, TextFormatFlags.Left | TextFormatFlags.Bottom);
                    if (k.R != "") UI.T(g, k.R, Px(fs * .85f), rc2, ir, TextFormatFlags.Right | TextFormatFlags.Bottom);
                }
            }
            // LEDs: por cima do teclado numérico; no modo compacto, por baixo do teclado
            var leds = new[] { new KeyValuePair<string, bool>("Num\nLock", ledNum), new KeyValuePair<string, bool>("Caps\nLock", ledCaps), new KeyValuePair<string, bool>("Scroll\nLock", ledScr) };
            if (!compact)
            {
                float lx = kx + 18.5f * u, lw = 4 * u / 3;
                for (int i = 0; i < 3; i++)
                {
                    float cx = lx + lw * i + lw / 2, d = Math.Max(UI.S(8), u * .19f);
                    Led(g, cx - d / 2, ky + u * .12f, d, leds[i].Value);
                    Tr.DrawText(g, leds[i].Key, Px(u * .2f), Rectangle.Round(new RectangleF(cx - lw / 2, ky + u * .12f + d + 2, lw, u * .6f)), UI.Mut, TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.NoPrefix);
                }
            }
            else
            {
                int y = rBoard.Bottom - UI.S(14) - UI.S(20), w = UI.S(110), x = rBoard.X + (rBoard.Width - 3 * w) / 2;
                for (int i = 0; i < 3; i++)
                {
                    Led(g, x + i * w + UI.S(8), y + UI.S(6), UI.S(8), leds[i].Value);
                    UI.T(g, leds[i].Key.Replace("\n", " "), UI.F(8f), UI.Mut, new Rectangle(x + i * w + UI.S(20), y, w - UI.S(20), UI.S(20)));
                }
            }
        }

        /// <summary>Tamanho de letra (px) que cabe na largura; parte o texto em 2 linhas se ficar muito pequeno.</summary>
        static float FitPx(Graphics g, string t, float px, int w, bool bold)
        {
            if (string.IsNullOrEmpty(t) || w <= 4) return px;
            var longest = t.Contains(" ") && px > 0 ? t.Split(' ').OrderByDescending(x => x.Length).First() : t;
            float min = Math.Min(px, 6.5f * UI.K);
            for (float f = px; f >= min; f -= .5f)
            {
                if (Tr.MeasureText(g, t, Px(f, bold), Size.Empty, TextFormatFlags.NoPadding).Width <= w) return f;
                if (Tr.MeasureText(g, longest, Px(f, bold), Size.Empty, TextFormatFlags.NoPadding).Width <= w && f <= px * .8f) return f;   // cabe em 2 linhas
            }
            return min;
        }

        static void Led(Graphics g, float x, float y, float d, bool on)
        {
            if (on) using (var b = new SolidBrush(Color.FromArgb(70, UI.Blu))) g.FillEllipse(b, x - d * .4f, y - d * .4f, d * 1.8f, d * 1.8f);
            using (var b = new SolidBrush(on ? UI.Blu : UI.P3)) g.FillEllipse(b, x, y, d, d);
        }

        static GraphicsPath RR(RectangleF r, float rad) { return UI.RR(r, Math.Max(1, rad) * 2); }

        /// <summary>Enter ISO: a parte de cima ocupa a largura toda, a de baixo começa 0,25 tecla para dentro.</summary>
        GraphicsPath EnterPath(RectangleF r, RectangleF cell, float gp, float inset = 0)
        {
            float mid = cell.Top + cell.Height / 2 - gp + inset, x2 = cell.Left + u * .25f + gp + inset;
            var p = new GraphicsPath();
            p.AddPolygon(new[] { new PointF(r.Left, r.Top), new PointF(r.Right, r.Top), new PointF(r.Right, r.Bottom), new PointF(x2, r.Bottom), new PointF(x2, mid), new PointF(r.Left, mid) });
            return p;
        }

        void PaintStatus(Graphics g)
        {
            // legenda
            var f = UI.F(8.5f);
            int total = 0;
            KeyValuePair<string, Color>[] leg = null;
            foreach (var fl in new[] { "Possível falha (toque duplo ou tecla presa)", "Possível falha" })
            {
                leg = new[] { new KeyValuePair<string, Color>("Por testar", UI.P2), new KeyValuePair<string, Color>("OK", Tested), new KeyValuePair<string, Color>("Premida", Down), new KeyValuePair<string, Color>(fl, Fault) };
                total = leg.Sum(l => UI.S(18) + Tr.MeasureText(l.Key, f).Width) + UI.S(16) * (leg.Length - 1);
                if (total <= bTkl.Left - UI.S(20)) break;
            }
            int x = Math.Max(UI.S(4), Math.Min((Width - total) / 2, bTkl.Left - UI.S(16) - total)), y = rLegend.Y;
            foreach (var l in leg)
            {
                UI.Box(g, new Rectangle(x, y + (rLegend.Height - UI.S(12)) / 2, UI.S(12), UI.S(12)), l.Value, UI.P3, 2);
                int tw = Tr.MeasureText(l.Key, f).Width;
                UI.T(g, l.Key, f, UI.Mut, new Rectangle(x + UI.S(18), y, tw + 2, rLegend.Height));
                x += UI.S(18) + tw + UI.S(16);
            }
            // estado: premidas agora · falhas · extra
            var rows = new List<KeyValuePair<string, Color>>();
            if (order.Count > 0) rows.Add(new KeyValuePair<string, Color>("Premidas agora: " + string.Join(" + ", order.Where(BySc.ContainsKey).Select(k => BySc[k].Name)), UI.Dark ? UI.Amarelo : UI.Ink));
            else if (hookFail) rows.Add(new KeyValuePair<string, Color>("Não foi possível capturar o teclado: as teclas Windows e Alt podem não ser detetadas.", UI.Amb));
            else rows.Add(new KeyValuePair<string, Color>("Prima todas as teclas, uma a uma; para o ghosting, prima várias ao mesmo tempo (ex.: Q W E A S D). A tecla Fn não chega ao Windows: teste-a com as combinações.", UI.Mut));
            var vis = Vis.ToList();
            var dbl = vis.Where(k => faults.ContainsKey(k.Sc)).Select(k => k.Name + " (" + faults[k.Sc] + "x)").ToList();
            var st = vis.Where(k => stuck.Contains(k.Sc)).Select(k => k.Name).ToList();
            var w = new List<string>();
            if (dbl.Count > 0) w.Add("Possível toque duplo em: " + string.Join(", ", dbl));
            if (st.Count > 0) w.Add("Tecla presa (> 3 s): " + string.Join(", ", st));
            if (w.Count > 0) rows.Add(new KeyValuePair<string, Color>("⚠ " + string.Join(" · ", w) + (extraLine != "" ? "   ·   " + extraLine : ""), Fault));
            else if (extraLine != "") rows.Add(new KeyValuePair<string, Color>(extraLine, UI.Mut));
            int ry = rStatus.Y, rh = UI.S(18);
            foreach (var r in rows.Take(2))
            {
                UI.T(g, r.Key, r.Value == Fault ? UI.F(8.75f, true) : UI.F(8.75f), r.Value, new Rectangle(UI.S(10), ry, Width - UI.S(20), rh), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                ry += rh;
            }
        }

        void PaintMouse(Graphics g)
        {
            UI.Box(g, rMouse, UI.Card, UI.Line, 14);
            long now = sw.ElapsedMilliseconds;
            // zona com o desenho do rato
            using (var p = new Pen(UI.Line, UI.S(2)) { DashStyle = DashStyle.Dash })
            using (var zp = UI.RR(new RectangleF(rZone.X + 1, rZone.Y + 1, rZone.Width - 2, rZone.Height - 2), UI.S(24)))
            { g.SmoothingMode = SmoothingMode.AntiAlias; g.DrawPath(p, zp); }
            float s = Math.Min(1f, Math.Min((rZone.Height - UI.S(side ? 48 : 34)) / (float)UI.S(170), (rZone.Width - UI.S(16)) / (float)UI.S(110)));
            int bw = (int)(UI.S(110) * s), bh = (int)(UI.S(170) * s);
            var body = new Rectangle(rZone.X + (rZone.Width - bw) / 2, rZone.Y + UI.S(8), bw, bh);
            Func<int, Color> col = i =>
            {
                bool dn = i < 3 ? mDown[i] : now - wheelAt[i] < 150;
                return dn ? Down : mFault[i] > 0 ? Fault : mTested[i] ? Tested : UI.P2;
            };
            using (var bp = new GraphicsPath())
            {
                float rt = bw / 2f, rb = bw * .45f;
                bp.AddArc(body.X, body.Y, 2 * rt, 2 * rt, 180, 180);
                bp.AddArc(body.Right - 2 * rb, body.Bottom - 2 * rb, 2 * rb, 2 * rb, 0, 90);
                bp.AddArc(body.X, body.Bottom - 2 * rb, 2 * rb, 2 * rb, 90, 90);
                bp.CloseFigure();
                using (var b = new SolidBrush(UI.P2)) g.FillPath(b, bp);
                var st = g.Save();
                g.SetClip(bp);
                int bth = (int)(UI.S(72) * s);
                using (var b = new SolidBrush(col(0))) g.FillRectangle(b, body.X, body.Y, bw / 2, bth);
                using (var b = new SolidBrush(col(2))) g.FillRectangle(b, body.X + bw / 2, body.Y, bw - bw / 2, bth);
                using (var p = new Pen(UI.P3, UI.S(2))) { g.DrawLine(p, body.X, body.Y + bth, body.Right, body.Y + bth); g.DrawLine(p, body.X + bw / 2, body.Y, body.X + bw / 2, body.Y + bth); }
                g.Restore(st);
                using (var p = new Pen(UI.P3, UI.S(2))) g.DrawPath(p, bp);
                // roda: ▲, meio, ▼
                int ww = (int)(UI.S(20) * s), wh = (int)(UI.S(44) * s);
                var wr = new Rectangle(body.X + (bw - ww) / 2, body.Y + (int)(UI.S(14) * s), ww, wh);
                using (var wp = UI.RR(wr, ww))
                {
                    var st2 = g.Save();
                    g.SetClip(wp);
                    float h1 = wh / 2.7f, hm = wh - 2 * h1;
                    using (var b = new SolidBrush(now - wheelAt[3] < 150 ? Down : mTested[3] ? Tested : UI.P3)) g.FillRectangle(b, wr.X, wr.Y, ww, h1);
                    using (var b = new SolidBrush(mDown[1] ? Down : mFault[1] > 0 ? Fault : mTested[1] ? Tested : UI.P3)) g.FillRectangle(b, wr.X, wr.Y + h1, ww, hm);
                    using (var b = new SolidBrush(now - wheelAt[4] < 150 ? Down : mTested[4] ? Tested : UI.P3)) g.FillRectangle(b, wr.X, wr.Y + h1 + hm, ww, h1);
                    using (var p = new Pen(UI.P2)) { g.DrawLine(p, wr.X, wr.Y + h1, wr.Right, wr.Y + h1); g.DrawLine(p, wr.X, wr.Y + h1 + hm, wr.Right, wr.Y + h1 + hm); }
                    g.Restore(st2);
                    var af = Px(Math.Max(7, 8 * s * UI.K));
                    UI.T(g, "▲", af, mTested[3] ? Color.White : UI.Mut, new Rectangle(wr.X - 4, wr.Y, ww + 8, (int)h1), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    UI.T(g, "▼", af, mTested[4] ? Color.White : UI.Mut, new Rectangle(wr.X - 4, (int)(wr.Y + h1 + hm), ww + 8, (int)h1), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    using (var p = new Pen(UI.Hover, UI.S(2))) g.DrawPath(p, wp);
                }
            }
            Tr.DrawText(g, side ? "Clique e faça scroll" : "Clique e faça scroll em qualquer lado", UI.F(8f), new Rectangle(rZone.X + 6, rZone.Bottom - UI.S(side ? 36 : 24), rZone.Width - 12, UI.S(side ? 32 : 20)), UI.Mut, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak);

            // lista com contadores
            int rh = Math.Min(UI.S(30), rList.Height / 5), y = rList.Y + (rList.Height - 5 * rh) / 2;
            for (int i = 0; i < 5; i++)
            {
                bool bad = mFault[i] > 0, ok = mTested[i] && !bad;
                Color tc = bad ? Fault : ok ? UI.Ink : UI.Mut;
                UI.Box(g, new Rectangle(rList.X, y + (rh - UI.S(12)) / 2, UI.S(12), UI.S(12)), bad ? Fault : ok ? Tested : UI.P2, bad ? Fault : ok ? TestedEdge : UI.P3, 2);
                UI.T(g, side ? MName[i] : MList[i], UI.F(side ? 8.75f : 9.25f), tc, new Rectangle(rList.X + UI.S(22), y, rList.Width - UI.S(22), rh));
                string cnt = bad ? mCount[i] + " · ⚠ duplo-clique (" + mFault[i] + "x)" : mCount[i].ToString();
                UI.T(g, cnt, UI.F(8.25f), bad ? Fault : UI.Mut, new Rectangle(rList.X, y, rList.Width, rh), TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                y += rh;
            }

            // quadro de desenho
            using (var p = new Pen(UI.Line, UI.S(2)) { DashStyle = DashStyle.Dash })
            using (var pp = UI.RR(new RectangleF(rPad.X + 1, rPad.Y + 1, rPad.Width - 2, rPad.Height - 2), UI.S(24)))
            { g.SmoothingMode = SmoothingMode.AntiAlias; g.DrawPath(p, pp); }
            if (padBmp != null) g.DrawImageUnscaled(padBmp, rPad.X, rPad.Y);
            if (!moved) UI.T(g, "Mova o rato aqui, rápido e em círculos: a linha deve sair contínua; pontos vermelhos são saltos do sensor.", UI.F(8.5f), UI.Mut, Rectangle.Inflate(rPad, -UI.S(20), 0), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            // barra: saltos e polling
            var f1 = UI.F(8.75f); var fb = UI.F(8.75f, true);
            int x = rBar.X;
            Action<string, Font, Color> seg = (t, ft, c) => { int w = Tr.MeasureText(g, t, ft, Size.Empty, TextFormatFlags.NoPadding).Width; UI.T(g, t, ft, c, new Rectangle(x, rBar.Y, w + 2, rBar.Height), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding); x += w; };
            seg("Saltos: ", f1, UI.Mut); seg(jumps.ToString(), fb, jumps > 0 ? Fault : UI.Ink);
            x += UI.S(18);
            seg("Polling: ", f1, UI.Mut); seg(hzNow > 0 ? hzNow + " Hz" : hzMax > 0 ? "parado" : "–", fb, UI.Ink);
            seg("  (máx. ", f1, UI.Mut); seg(hzMax > 0 ? (hzMax >= 100 ? hzMax + " Hz ≈ " + Nominal(hzMax) : hzMax + " Hz") : "–", fb, UI.Ink); seg(")", f1, UI.Mut);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { Hook(false); timer.Dispose(); if (padBmp != null) padBmp.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
