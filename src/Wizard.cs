// Diagnóstico de entrada: passos guiados para a receção de um equipamento (ficha, estado do PC, stress rápido, periféricos e relatório).
// Desenvolvido por eletropix.pt
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HardTest
{
    public class WizPage : Page
    {
        static readonly string[][] S = { new[] { "Ficha do cliente", "1 min" }, new[] { "Estado do PC", "1–2 min" }, new[] { "Stress rápido", "12 min" }, new[] { "Periféricos", "5 min" }, new[] { "Relatório", "1 min" } };
        readonly StepList list;
        readonly BoxP box = new BoxP();
        readonly Panel[] pn = new Panel[5];
        readonly Btn next, back;
        readonly Func<string, HwTest> test;
        readonly Action<string> show;
        readonly Func<string> report;
        readonly Action<HwTest, int> start;
        int cur;
        readonly int[] done = new int[5];   // 0 por fazer, 1 feito, 2 saltado

        // passo 1
        readonly Dictionary<string, TextBox> tb = new Dictionary<string, TextBox>();
        // passo 2
        readonly Grid g2 = new Grid();
        // passo 3
        readonly Btn go3;
        readonly Bar bar3 = new Bar();
        readonly Label ph3 = new Label();
        readonly Grid g3 = new Grid();
        // passo 4
        readonly Grid g4 = new Grid();
        readonly Btn open4, snd4;
        readonly Label t4 = new Label();
        bool sndRun;
        // passo 5
        readonly Btn rep5, mail5, cfg5;
        readonly Label t5 = new Label();
        readonly Grid g5 = new Grid();
        string lastRep;

        public WizPage(Func<string, HwTest> test, Action<string> show, Func<string> report, Action<HwTest, int> start)
        {
            Key = "wiz"; Title = "Diagnóstico de entrada"; Icon = "wiz";
            this.test = test; this.show = show; this.report = report; this.start = start;
            list = new StepList(this);
            next = new Btn("Seguinte", (o, e) => Go(cur + 1)).Primary();
            back = new Btn("Anterior", (o, e) => Go(cur - 1));
            Controls.AddRange(new Control[] { list, box, next, back });
            for (int i = 0; i < 5; i++) { pn[i] = new Panel { BackColor = UI.Card, Visible = i == 0 }; box.Controls.Add(pn[i]); }

            // 1 · ficha
            int y = 0;
            foreach (var x in new[] { new[] { "cliente", "Cliente" }, new[] { "contacto", "Contacto" }, new[] { "processo", "N.º do processo" }, new[] { "avaria", "Avaria indicada pelo cliente" }, new[] { "notas", "Estado à chegada (riscos, peças em falta, acessórios entregues)" } })
            {
                var k = x[0];
                var l = new Label { Text = x[1], AutoSize = true, Font = UI.F(8.5f), ForeColor = UI.Mut, BackColor = UI.Card, Tag = "l" };
                var t = new TextBox { Font = UI.F(9.5f), BorderStyle = BorderStyle.FixedSingle, Multiline = k == "avaria" || k == "notas", Text = Settings.Get(k).Replace("\n", "\r\n") };
                t.TextChanged += (o, e) => Settings.Set(k, t.Text.Replace("\r", ""));
                tb[k] = t;
                pn[0].Controls.Add(l); pn[0].Controls.Add(t);
                y++;
            }

            // 2 · estado do PC
            pn[1].Controls.Add(Hint("Leitura automática: equipamento, Windows, drivers, atualizações, discos e bateria. As atualizações pendentes podem demorar um ou dois minutos: pode seguir sem esperar."));
            pn[1].Controls.Add(g2);

            // 3 · stress rápido
            go3 = new Btn("Iniciar o teste rápido", (o, e) => Stress()).Primary().WithIcon("play");
            ph3.Font = UI.Semi(10f); ph3.ForeColor = UI.Ink; ph3.BackColor = UI.Card; ph3.AutoEllipsis = true;
            pn[2].Controls.Add(Hint("Teste completo no perfil Rápido (cerca de 12 min): motherboard, bateria, CPU, memória, GPU, VRAM e leitura do disco. Pode continuar a preencher a ficha ou testar periféricos enquanto corre, menos teclado e rato."));
            pn[2].Controls.AddRange(new Control[] { go3, bar3, ph3, g3 });

            // 4 · periféricos
            open4 = new Btn("Abrir Periféricos", (o, e) => show("io")).Primary();
            snd4 = new Btn("Teste automático de som", (o, e) => Sound());
            t4.Font = UI.F(8.75f); t4.ForeColor = UI.Mut; t4.BackColor = UI.Card;
            pn[3].Controls.Add(Hint("Em Periféricos, teste teclado e rato, ecrã (píxeis), colunas, microfone, câmara, Wi-Fi, Bluetooth e portas, e marque cada item como Funciona, Com defeito ou Não tem. A lista abaixo é a que entra no relatório."));
            pn[3].Controls.AddRange(new Control[] { open4, snd4, t4, g4 });

            // 5 · relatório
            rep5 = new Btn("Criar e abrir o relatório", (o, e) => Rep(true)).Primary().WithIcon("rep");
            mail5 = new Btn("Enviar por e-mail", (o, e) => Mail());
            cfg5 = new Btn("Configurar e-mail", (o, e) => show("cfg"));
            t5.Font = UI.F(9f); t5.ForeColor = UI.Mut; t5.BackColor = UI.Card;
            pn[4].Controls.Add(Hint("O relatório fica em Relatórios e um registo desta visita fica no Histórico da máquina (pelo número de série). Se a máquina já cá esteve, a tabela compara com a visita anterior."));
            pn[4].Controls.AddRange(new Control[] { rep5, mail5, cfg5, t5, g5 });
            Go(0);
        }

        static Label Hint(string s) { return new Label { Text = s, Font = UI.F(8.75f), ForeColor = UI.Mut, BackColor = UI.Card, Tag = "hint" }; }

        public string StepName(int i) { return S[i][0]; }
        public string StepTime(int i) { return S[i][1]; }
        public int StepState(int i) { return i == cur ? 3 : done[i]; }
        public int Cur { get { return cur; } }

        public void Go(int k)
        {
            if (k < 0) return;
            if (k > 4) { show("home"); return; }
            if (k > cur && done[cur] == 0) done[cur] = cur == 2 && test("full").State == St.Parado ? 2 : 1;
            cur = k;
            for (int i = 0; i < 5; i++) pn[i].Visible = i == k;
            box.Title = (k + 1) + ". " + S[k][0];
            next.Text = k == 4 ? "Concluir" : k == 2 && test("full").State == St.Parado ? "Saltar" : "Seguinte"; next.Fit();
            back.Visible = k > 0;
            if (k == 1) { WinState.EnsureUpdates(); if (test("bat") is BatTest && ((BatTest)test("bat")).Has && !BatReport.Done) System.Threading.ThreadPool.QueueUserWorkItem(_ => BatReport.Load()); }
            if (k == 4) Compare();
            if (Width > 100) Lay();
            box.Invalidate(); list.Invalidate();
            Tick();
        }

        protected override void Lay()
        {
            int m = UI.S(18), g = UI.S(10), y = UI.S(54), w = Width - 2 * m, h = Height - y - UI.S(14), lw = UI.S(230);
            next.Location = new Point(Width - m - next.Width, UI.S(12));
            back.Location = new Point(next.Left - UI.S(8) - back.Width, UI.S(12));
            list.SetBounds(m, y, lw, h);
            box.SetBounds(m + lw + g, y, w - lw - g, h);
            var r = new Rectangle(UI.S(14), UI.S(38), box.Width - UI.S(28), box.Height - UI.S(48));
            foreach (var p in pn) p.Bounds = r;
            int cw = r.Width;
            // 1
            int half = (cw - UI.S(12)) / 2;
            var cs = pn[0].Controls.Cast<Control>().ToList();
            Action<int, int, int, int, bool> P = (i, x, ww, yv, tall) => { cs[i * 2].Location = new Point(x, yv); cs[i * 2 + 1].SetBounds(x, yv + UI.S(19), ww, tall ? UI.S(90) : UI.S(24)); };
            P(0, 0, half, 0, false); P(1, half + UI.S(12), half, 0, false); P(2, 0, half, UI.S(53), false); P(3, 0, cw, UI.S(106), true); P(4, 0, cw, UI.S(225), true);
            // 2..5: dica no topo, conteúdos por baixo
            foreach (var p in pn.Skip(1)) { var hn = p.Controls.Cast<Control>().FirstOrDefault(c => "hint".Equals(c.Tag)); if (hn != null) hn.SetBounds(0, 0, cw, UI.S(40)); }
            g2.SetBounds(0, UI.S(46), cw, r.Height - UI.S(46));
            go3.Location = new Point(0, UI.S(46)); ph3.SetBounds(go3.Right + UI.S(14), UI.S(46), cw - go3.Width - UI.S(14), UI.S(22)); bar3.SetBounds(go3.Right + UI.S(14), UI.S(72), cw - go3.Width - UI.S(14), UI.S(7));
            g3.SetBounds(0, UI.S(92), cw, r.Height - UI.S(92));
            open4.Location = new Point(0, UI.S(46)); snd4.Location = new Point(open4.Right + UI.S(8), UI.S(46)); t4.SetBounds(snd4.Right + UI.S(14), UI.S(46), cw - snd4.Right - UI.S(14), UI.S(40));
            g4.SetBounds(0, UI.S(92), cw, r.Height - UI.S(92));
            rep5.Location = new Point(0, UI.S(46)); mail5.Location = new Point(rep5.Right + UI.S(8), UI.S(46)); cfg5.Location = new Point(mail5.Right + UI.S(8), UI.S(46));
            t5.SetBounds(0, UI.S(88), cw, UI.S(40));
            g5.SetBounds(0, UI.S(132), cw, r.Height - UI.S(132));
        }

        public override void Shown2() { foreach (var kv in tb) if (!kv.Value.Focused) { var v = Settings.Get(kv.Key).Replace("\n", "\r\n"); if (kv.Value.Text != v) kv.Value.Text = v; } Tick(); }

        int tk;
        public override void Tick()
        {
            tk++;
            if (cur == 1 && tk % 2 == 0) g2.Fill(new[] { "Item#120", "Valor#330", "Estado#60" }, State());
            if (cur == 2)
            {
                var f = test("full");
                bool run = f.State == St.Corre;
                var t = run ? "Parar o teste" : f.State == St.Parado ? "Iniciar o teste rápido" : "Repetir o teste rápido";
                if (go3.Text != t) { go3.Text = t; go3.IsPrimary = !run; go3.Danger = run; go3.Ico = run ? "stop" : "play"; go3.Fit(); Lay(); go3.Invalidate(); }
                var p = f.State == St.Parado ? "Por iniciar" : f.Phase + (f.PhaseInfo == "" ? "" : " · " + f.PhaseInfo);
                if (ph3.Text != p) ph3.Text = p;
                ph3.ForeColor = f.State == St.Falhou ? UI.Red : f.State == St.Passou ? UI.Grn : f.State == St.Aviso ? UI.Amb : UI.Ink;
                bar3.Col = f.State == St.Falhou ? UI.Red : f.State == St.Aviso ? UI.Amb : f.State == St.Passou ? UI.Grn : UI.Acc;
                bar3.Value = f.State == St.Parado ? 0 : f.Progress;
                g3.Fill(f.Tables[0].Cols, f.Tables[0].Rows);
                var nx = f.State == St.Parado ? "Saltar" : "Seguinte";
                if (next.Text != nx) { next.Text = nx; next.Fit(); Lay(); }
                if (f.State != St.Parado && f.State != St.Corre) done[2] = 1;
            }
            if (cur == 3) g4.Fill(new[] { "Item#150", "Estado#70", "Detalhe#300" }, Perif.Items.Select(x => new[] { x.Name, Perif.StName(x.State), x.Detail }).ToList());
            if (cur == 4)
            {
                mail5.Enabled = Mailer.Enabled && !mailBusy;
                cfg5.Visible = !Mailer.Enabled;
            }
            list.Invalidate();
        }

        List<string[]> State()
        {
            var l = new List<string[]>();
            foreach (var k in new[] { "Equipamento", "N.º de série", "Processador", "Memória", "Placa gráfica" }) if (SysInfo.Get(k) != "") l.Add(new[] { k, SysInfo.Get(k), "" });
            var w = WinState.Rows;
            if (w.Count == 0) l.Add(new[] { "Windows", "a ler…", "" });
            foreach (var r in w.Where(x => x[0] != "Arranque" || x[1] == "Programas no arranque").Where(x => !x[1].StartsWith("   ")))
                l.Add(new[] { r[1], r[2], r[3] == "OK" ? "OK" : r[3] == "Erro" ? "ERRO" : r[3] == "Aviso" ? "Aviso" : "" });
            foreach (var d in ((DiskTest)test("disk")).Health().Where(x => x[1] == "Estado de saúde" || x[1] == "Desgaste" || x[1] == "Previsão de falha SMART"))
                l.Add(new[] { "Disco " + d[0], d[1] + ": " + d[2], d[2] == "Saudável" || d[2] == "OK" ? "OK" : d[2] == "Crítico" || d[2] == "Alerta" ? "ERRO" : "" });
            var bt = (BatTest)test("bat");
            if (bt.Has) l.Add(new[] { "Bateria", "capacidade " + Fmt.N(bt.Health, "0", "%") + (bt.Cycles > 0 ? ", " + bt.Cycles.ToString("0") + " ciclos" : "") + (BatReport.Done && BatReport.RunNow > TimeSpan.Zero ? ", autonomia estimada " + Fmt.Time(BatReport.RunNow) : ""), bt.Health < 60 ? "ERRO" : bt.Health < 80 ? "Aviso" : "OK" });
            else l.Add(new[] { "Bateria", "sem bateria (desktop)", "" });
            var s = Sensors.Now;
            l.Add(new[] { "Temperatura do CPU agora", Fmt.N(s.CpuT, "0", " °C"), s.CpuT >= 80 ? "Aviso" : "" });
            return l;
        }

        void Stress()
        {
            var f = test("full");
            if (f.State == St.Corre) { f.Stop(); return; }
            start(f, 0);
        }

        void Sound()
        {
            if (sndRun) return;
            sndRun = true; snd4.Enabled = false; t4.Text = "A tocar os tons… silêncio, por favor (6 s).";
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                SoundCheck.Result r;
                try { r = SoundCheck.Run(); } catch (Exception e) { r = new SoundCheck.Result { Code = -1, Text = e.Message }; }
                SpkSub.Apply(r);
                try { BeginInvoke(new Action(() => { sndRun = false; snd4.Enabled = true; t4.Text = r.Text; t4.ForeColor = r.Code == 2 ? UI.Grn : UI.Amb; })); } catch { }
            });
        }

        void Compare()
        {
            var p = History.Previous();
            if (p == null) { t5.Text = "Primeira visita desta máquina (" + History.MachineId + "): ainda não há registo anterior para comparar."; g5.Fill(new[] { "Teste#200", "Resultado#80", "Detalhe#300" }, new List<string[]>()); return; }
            t5.Text = "Visita anterior: " + p.When.ToString("dd/MM/yyyy HH:mm") + (p.Client == "" ? "" : " · " + p.Client) + (p.Process == "" ? "" : " · processo " + p.Process) + ". Crie o relatório para ver a comparação atualizada.";
            g5.Fill(new[] { "Medição#150", "Antes#150", "Agora#150", "Evolução#60" }, p.Metrics.Select(m => new[] { m[0], m[1], "—", "" }).ToList());
        }

        void Rep(bool open)
        {
            lastRep = report();
            if (lastRep == null) return;
            var p = History.Previous();
            var now = History.Load().OrderByDescending(x => x.When).FirstOrDefault();
            if (p != null && now != null) g5.Fill(new[] { "Medição#150", "Antes#150", "Agora#150", "Evolução#60" }, History.Compare(p, now));
            t5.Text = "Relatório criado: " + System.IO.Path.GetFileName(lastRep) + (p != null ? " · comparação com " + p.When.ToString("dd/MM/yyyy") : "");
            done[4] = 1;
            if (open) App.Open(lastRep);
        }

        bool mailBusy;
        void Mail()
        {
            if (lastRep == null) Rep(false);
            if (lastRep == null) return;
            mailBusy = true; mail5.Enabled = false; t5.Text = "A enviar…";
            var res = Report.LastResult;
            Mailer.Send("[" + App.Name + "] Diagnóstico de entrada · " + res + (Settings.Get("cliente") == "" ? "" : " · " + Settings.Get("cliente")), Mailer.Body(new[] { "cpu", "ram", "gpu", "disk", "board", "bat", "full" }.Select(test), res), lastRep,
                err => { try { BeginInvoke(new Action(() => { mailBusy = false; t5.Text = err == "" ? "E-mail enviado." : "Falhou: " + err; t5.ForeColor = err == "" ? UI.Grn : UI.Red; })); } catch { } });
        }

        /// <summary>Lista dos passos à esquerda.</summary>
        public class StepList : BoxP
        {
            readonly WizPage w;
            public StepList(WizPage w) : base("Passos") { this.w = w; Cursor = Cursors.Hand; }
            protected override void OnMouseClick(MouseEventArgs e) { int i = (e.Y - UI.S(40)) / UI.S(58); if (i >= 0 && i < 5) w.Go(i); base.OnMouseClick(e); }
            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                var g = e.Graphics;
                for (int i = 0; i < 5; i++)
                {
                    int y = UI.S(40) + i * UI.S(58), st = w.StepState(i);
                    var r = new Rectangle(UI.S(8), y, Width - UI.S(16), UI.S(52));
                    if (st == 3) UI.Box(g, r, UI.P3, UI.Hover, 8);
                    var c = st == 1 ? UI.Grn : st == 2 ? UI.Mut : st == 3 ? UI.Acc : UI.P3;
                    var cr = new Rectangle(UI.S(18), y + UI.S(13), UI.S(26), UI.S(26));
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    using (var b = new SolidBrush(c)) g.FillEllipse(b, cr);
                    UI.Center(g, st == 1 ? "✓" : (i + 1).ToString(), UI.F(9.5f, true), st == 0 ? UI.Ink : st == 3 ? UI.OnAcc : Color.White, cr);
                    UI.T(g, w.StepName(i), UI.F(9.5f, st == 3), st == 3 ? UI.Ink : UI.Ink, new Rectangle(UI.S(54), y + UI.S(6), r.Width - UI.S(50), UI.S(22)));
                    UI.T(g, st == 1 ? "feito" : st == 2 ? "saltado" : st == 3 ? "em curso · " + w.StepTime(i) : w.StepTime(i), UI.F(8f), UI.Mut, new Rectangle(UI.S(54), y + UI.S(27), r.Width - UI.S(50), UI.S(18)));
                }
                int yb = UI.S(40) + 5 * UI.S(58) + UI.S(10);
                Tr.DrawText(g, "Total: cerca de 20 minutos, a maior parte à espera do teste rápido.", UI.F(8.25f), new Rectangle(UI.S(14), yb, Width - UI.S(28), Height - yb - UI.S(8)), UI.Mut, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            }
        }
    }
}
