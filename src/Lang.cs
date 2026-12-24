// Interface em inglês: traduz o texto na altura de o mostrar (ecrã, relatórios, e-mails), a partir do dicionário em LangEn.cs.
// A lógica da aplicação continua em português; só muda o que se vê. Desenvolvido por eletropix.pt
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace HardTest
{
    public static partial class Lang
    {
        public static readonly bool En = Settings.Get("lang", "pt") == "en";
        static Dictionary<string, string> D;
        static Dictionary<string, List<string>> Idx;   // primeira palavra (ou primeiro carácter) → chaves, da mais comprida para a mais curta
        static readonly Dictionary<string, string> Cache = new Dictionary<string, string>(StringComparer.Ordinal);
        static readonly HashSet<string> Outs = new HashSet<string>(StringComparer.Ordinal);   // textos já traduzidos: não voltar a traduzir
        static readonly object L = new object();
        static readonly Regex PathRx = new Regex(@"[A-Za-z]:\\[^\r\n""·|;<>]*|\\\\[^\s""<>]+|https?://[^\s""<>]+", RegexOptions.Compiled);

        static bool W(char c) { return char.IsLetterOrDigit(c); }
        static string Cap(string s) { return s.Length > 0 && char.IsLower(s[0]) ? char.ToUpper(s[0]) + s.Substring(1) : s; }
        static string Low(string s) { return s.Length > 1 && char.IsUpper(s[0]) && !char.IsUpper(s[1]) ? char.ToLower(s[0]) + s.Substring(1) : s; }

        static void Init()
        {
            D = new Dictionary<string, string>(StringComparer.Ordinal);
            Action<string, string> add = (k, v) => { if (k.Length > 0 && !D.ContainsKey(k)) D[k] = v; };
            foreach (var line in Data.Split('\n'))
            {
                int i = line.IndexOf('\t'); if (i < 1) continue;
                string k = line.Substring(0, i), v = line.Substring(i + 1).TrimEnd('\r');
                add(k, v); if (k.Length < 3) continue;   // «e», «de», «em»: só em minúsculas (não mexer na letra E: de um disco)
                add(Cap(k), Cap(v)); add(Low(k), Low(v)); if (k.Length <= 40) add(k.ToUpperInvariant(), v.ToUpperInvariant());
            }
            Idx = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var k in D.Keys)
            {
                string first = W(k[0]) ? new string(k.TakeWhile(W).ToArray()) : "\u0001" + k[0];
                List<string> l; if (!Idx.TryGetValue(first, out l)) Idx[first] = l = new List<string>(); l.Add(k);
            }
            foreach (var l in Idx.Values) l.Sort((a, b) => b.Length.CompareTo(a.Length));
        }

        /// <summary>Texto em inglês, quando a interface está em inglês.</summary>
        public static string T(string s)
        {
            if (!En || string.IsNullOrEmpty(s) || s.Length < 2) return s;
            lock (L)
            {
                if (D == null) Init();
                string r; if (Cache.TryGetValue(s, out r)) return r;
                if (Outs.Contains(s)) return s;
                var sb = new StringBuilder(s.Length + 16); int pos = 0;
                foreach (Match m in PathRx.Matches(s)) { Seg(s, pos, m.Index, sb); sb.Append(m.Value); pos = m.Index + m.Length; }
                Seg(s, pos, s.Length, sb);
                r = sb.ToString();
                if (Cache.Count > 20000) { Cache.Clear(); Outs.Clear(); }
                Cache[s] = r; if (r != s) Outs.Add(r); return r;
            }
        }

        // Troca as frases conhecidas, da mais comprida para a mais curta, só em palavras inteiras.
        static void Seg(string s, int a, int b, StringBuilder o)
        {
            int i = a;
            while (i < b)
            {
                char c = s[i]; bool start = (i == a || !W(s[i - 1]) || !W(c)) && !(i > a + 1 && s[i - 1] == '.' && W(s[i - 2]));   // não mexe em domínios (…test.com)
                if (start)
                {
                    string key = W(c) ? Word(s, i, b) : "\u0001" + c; List<string> cand;
                    if (Idx.TryGetValue(key, out cand))
                        foreach (var k in cand)
                        {
                            int e = i + k.Length;
                            if (e > b || string.CompareOrdinal(s, i, k, 0, k.Length) != 0) continue;
                            if (e < b && W(s[e]) && W(k[k.Length - 1])) continue;
                            o.Append(D[k]); i = e; goto next;
                        }
                    if (W(c)) { int j = i; while (j < b && W(s[j])) j++; o.Append(s, i, j - i); i = j; continue; }
                }
                o.Append(c); i++;
            next:;
            }
        }

        static string Word(string s, int i, int b) { int j = i; while (j < b && W(s[j])) j++; return s.Substring(i, j - i); }

        /// <summary>Traduz o texto de uma página HTML (fora de style e script).</summary>
        public static string Html(string h)
        {
            if (!En || h == null) return h;
            h = h.Replace("lang=\"pt-PT\"", "lang=\"en\"");
            var parts = Regex.Split(h, @"(<style[\s\S]*?</style>|<script[\s\S]*?</script>|<[^>]*>)");
            var sb = new StringBuilder(h.Length + 1024);
            foreach (var p in parts)
            {
                if (p.StartsWith("<")) { sb.Append(Regex.Replace(p, @"(title|alt|placeholder)=""([^""]*)""", m => m.Groups[1].Value + "=\"" + T(System.Net.WebUtility.HtmlDecode(m.Groups[2].Value)).Replace("\"", "&quot;") + "\"")); continue; }
                if (p.Trim().Length < 2) { sb.Append(p); continue; }
                var t = System.Net.WebUtility.HtmlDecode(p); var tr = T(t);
                sb.Append(tr == t ? p : System.Net.WebUtility.HtmlEncode(tr));
            }
            return sb.ToString();
        }

        // ------------------------------------------------------------------ controlos normais do Windows
        [ThreadStatic] static bool busy;
        static readonly HashSet<Control> hooked = new HashSet<Control>();

        static void Fix(Control c)
        {
            if (busy) return;
            var t = T(c.Text); if (t == c.Text) return;
            busy = true; try { c.Text = t; } finally { busy = false; }
        }

        /// <summary>Liga a tradução a um formulário e a tudo o que lhe for acrescentado.</summary>
        public static void Hook(Control c)
        {
            if (!En || c == null || !hooked.Add(c)) return;
            c.Disposed += (o, e) => hooked.Remove(c);
            if (c is Label || c is CheckBox || c is RadioButton || c is GroupBox || c is Form || c is Button || c is TabPage) { Fix(c); c.TextChanged += (o, e) => Fix(c); }
            var cb = c as ComboBox; if (cb != null) { cb.FormattingEnabled = true; cb.Format += (o, e) => { var s = e.Value as string; if (s != null) e.Value = T(s); }; }
            var lb = c as ListBox; if (lb != null) { lb.FormattingEnabled = true; lb.Format += (o, e) => { var s = e.Value as string; if (s != null) e.Value = T(s); }; }
            foreach (Control k in c.Controls) Hook(k);
            c.ControlAdded += (o, e) => Hook(e.Control);
        }

        static bool idle;
        /// <summary>Apanha também as janelas abertas mais tarde (diálogos).</summary>
        public static void Start(Form main)
        {
            if (!En) return;
            Hook(main);
            if (idle) return; idle = true;
            Application.Idle += (o, e) => { foreach (Form f in Application.OpenForms) if (!hooked.Contains(f)) Hook(f); };
        }
    }

    /// <summary>TextRenderer com tradução.</summary>
    public static class Tr
    {
        public static void DrawText(IDeviceContext g, string s, Font f, Rectangle r, Color c, TextFormatFlags fl) { TextRenderer.DrawText(g, Lang.T(s), f, r, c, fl); }
        public static void DrawText(IDeviceContext g, string s, Font f, Rectangle r, Color c) { TextRenderer.DrawText(g, Lang.T(s), f, r, c); }
        public static void DrawText(IDeviceContext g, string s, Font f, Point p, Color c, TextFormatFlags fl) { TextRenderer.DrawText(g, Lang.T(s), f, p, c, fl); }
        public static void DrawText(IDeviceContext g, string s, Font f, Point p, Color c) { TextRenderer.DrawText(g, Lang.T(s), f, p, c); }
        public static Size MeasureText(string s, Font f) { return TextRenderer.MeasureText(Lang.T(s), f); }
        public static Size MeasureText(string s, Font f, Size z, TextFormatFlags fl) { return TextRenderer.MeasureText(Lang.T(s), f, z, fl); }
        public static Size MeasureText(IDeviceContext g, string s, Font f) { return TextRenderer.MeasureText(g, Lang.T(s), f); }
        public static Size MeasureText(IDeviceContext g, string s, Font f, Size z, TextFormatFlags fl) { return TextRenderer.MeasureText(g, Lang.T(s), f, z, fl); }
    }
}
