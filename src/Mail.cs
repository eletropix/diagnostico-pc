// Aviso por e-mail no fim dos testes (com o relatório em anexo) e página de definições.
// A palavra-passe do SMTP fica cifrada com a proteção de dados do Windows (DPAPI) da conta atual.
// No modo pendrive a DPAPI não serve (a pen muda de PC), por isso fica só ofuscada: a página avisa.
// Desenvolvido por eletropix.pt
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace HardTest
{
    public static class Mailer
    {
        static readonly byte[] Ent = Encoding.UTF8.GetBytes("EletroPix HW Test · SMTP");   // não mudar com o nome da aplicação: a palavra-passe guardada deixava de se ler
        static readonly byte[] Ob = Encoding.UTF8.GetBytes("eletropix.pt/hwtest");

        public static bool Enabled { get { return Settings.Get("mail.on") == "1" && Settings.Get("mail.host") != "" && Settings.Get("mail.to") != ""; } }
        public static bool OnlyFail { get { return Settings.Get("mail.when") == "fail"; } }

        public static string Protect(string p)
        {
            if (p == "") return "";
            var b = Encoding.UTF8.GetBytes(p);
            if (!Portable.On) return "dpapi:" + Convert.ToBase64String(ProtectedData.Protect(b, Ent, DataProtectionScope.CurrentUser));
            for (int i = 0; i < b.Length; i++) b[i] ^= Ob[i % Ob.Length];
            return "obf:" + Convert.ToBase64String(b);
        }

        public static string Unprotect(string s)
        {
            try
            {
                if (s.StartsWith("dpapi:")) return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(s.Substring(6)), Ent, DataProtectionScope.CurrentUser));
                if (s.StartsWith("obf:")) { var b = Convert.FromBase64String(s.Substring(4)); for (int i = 0; i < b.Length; i++) b[i] ^= Ob[i % Ob.Length]; return Encoding.UTF8.GetString(b); }
            }
            catch { }
            return "";
        }

        /// <summary>Envia numa thread à parte; done recebe "" se correu bem ou a mensagem de erro.</summary>
        public static void Send(string subject, string body, string attach, Action<string> done)
        {
            string host = Settings.Get("mail.host"), user = Settings.Get("mail.user"), pass = Unprotect(Settings.Get("mail.pass")), from = Settings.Get("mail.from"), to = Settings.Get("mail.to");
            int port = Settings.Int("mail.port", 587);
            bool tls = Settings.Get("mail.tls", "1") == "1";
            new Thread(() =>
            {
                string err = "";
                try
                {
                    if (host == "") throw new Exception("falta o servidor SMTP");
                    if (to == "") throw new Exception("falta o destinatário");
                    if (port == 465) throw new Exception("a porta 465 (SSL direto) não é suportada: use a 587 com STARTTLS");
                    ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;   // TLS 1.2
                    using (var m = new MailMessage())
                    using (var c = new SmtpClient(host, port))
                    {
                        m.From = new MailAddress(from != "" ? from : user, App.Name);
                        foreach (var a in to.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries)) m.To.Add(a.Trim());
                        m.Subject = Lang.T(subject);
                        m.SubjectEncoding = m.BodyEncoding = Encoding.UTF8;
                        m.Body = Lang.T(body);
                        if (attach != null && File.Exists(attach)) m.Attachments.Add(new Attachment(attach, "text/html"));
                        if (attach != null && attach.EndsWith(".html", StringComparison.OrdinalIgnoreCase) && File.Exists(attach) && Pdf.On) { var pf = Pdf.Make(attach); if (pf != null) m.Attachments.Add(new Attachment(pf, "application/pdf")); }
                        c.EnableSsl = tls;
                        c.Timeout = 40000;
                        c.DeliveryMethod = SmtpDeliveryMethod.Network;
                        if (user != "") c.Credentials = new NetworkCredential(user, pass);
                        c.Send(m);
                    }
                    Log.Add("INFO", "E-mail", "Enviado para " + to + ": " + subject);
                }
                catch (Exception e)
                {
                    err = e.Message + (e.InnerException != null ? " (" + e.InnerException.Message + ")" : "");
                    Log.Add("AVISO", "E-mail", "Não foi possível enviar: " + err);
                }
                if (done != null) try { done(err); } catch { }
            }) { IsBackground = true, Name = "e-mail" }.Start();
        }

        /// <summary>Texto do e-mail: equipamento, cliente, resultado de cada teste e periféricos com defeito.</summary>
        public static string Body(IEnumerable<HwTest> tests, string result)
        {
            var b = new StringBuilder();
            b.AppendLine(App.Name + " · " + result);
            b.AppendLine(new string('-', 50));
            foreach (var k in new[] { "Equipamento", "N.º de série", "Processador" }) if (SysInfo.Get(k) != "") b.AppendLine(k + ": " + SysInfo.Get(k));
            b.AppendLine("Computador: " + Environment.MachineName);
            foreach (var k in new[] { new[] { "cliente", "Cliente" }, new[] { "processo", "Processo" }, new[] { "avaria", "Avaria indicada" } }) if (Settings.Get(k[0]) != "") b.AppendLine(k[1] + ": " + Settings.Get(k[0]).Replace("\n", " "));
            b.AppendLine();
            foreach (var t in tests.Where(t => t.State != St.Parado && t.State != St.Corre && !t.ByFull))
                b.AppendLine("• " + t.Name + " (" + t.Modes[t.RunMode] + "): " + HwTest.StN(t.State) + " · " + Fmt.Time(t.Elapsed) + " · " + t.Verdict);
            var cpu = tests.OfType<CpuTest>().FirstOrDefault();
            if (cpu != null && cpu.Cool.Done) b.AppendLine("• Arrefecimento do CPU: " + cpu.Cool.Text);
            var dg = Diagnosis.Make(tests);
            if (dg.Count > 0) { b.AppendLine(); b.AppendLine("Suspeita principal: " + dg[0].Title); b.AppendLine(dg[0].Text); }
            var bad = Perif.Items.Where(x => x.State == 2).ToList();
            if (bad.Count > 0) { b.AppendLine(); b.AppendLine("Periféricos com defeito:"); foreach (var x in bad) b.AppendLine("• " + x.Name + (x.Detail == "" ? "" : ": " + x.Detail)); }
            b.AppendLine();
            b.AppendLine("O relatório completo vai em anexo" + (Pdf.On ? " (PDF e HTML)." : " (abrir no browser para imprimir ou guardar em PDF).") + "");
            b.AppendLine(DateTime.Now.ToString("dd/MM/yyyy HH:mm") + " · Desenvolvido por eletropix.pt");
            return b.ToString();
        }
    }

    /// <summary>Definições: aviso por e-mail no fim dos testes.</summary>
    public class SettingsPage : Page, IWheel
    {
        readonly BoxP mail = new BoxP("Aviso por e-mail no fim dos testes");
        readonly BoxP info = new BoxP("Como funciona");
        readonly BoxP tools = new BoxP("Ferramentas");
        readonly Btn drv, pack;
        readonly Label toolTxt = new Label();
        readonly Dictionary<string, TextBox> tb = new Dictionary<string, TextBox>();
        readonly List<Label> lbs = new List<Label>();
        readonly CheckBox on = new CheckBox(), tls = new CheckBox(), fail = new CheckBox(), pdf = new CheckBox();
        // empresa que usa a aplicação: nome, contacto e logótipo no cabeçalho dos relatórios
        readonly BoxP emp = new BoxP("Empresa (no cabeçalho dos relatórios)");
        readonly Label enL = new Label(), ecL = new Label(), elL = new Label(), eHelp = new Label();
        readonly TextBox enT = new TextBox(), ecT = new TextBox();
        readonly PictureBox elP = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom, BackColor = System.Drawing.Color.White };
        readonly Btn elB, elX;
        readonly Btn save, test;
        readonly Label st = new Label(), help = new Label();
        static readonly string[][] F = { new[] { "mail.host", "Servidor SMTP" }, new[] { "mail.port", "Porta" }, new[] { "mail.user", "Utilizador" }, new[] { "mail.pass", "Palavra-passe" }, new[] { "mail.from", "Remetente (opcional)" }, new[] { "mail.to", "Enviar para (separe com vírgulas)" } };

        public SettingsPage()
        {
            Key = "cfg"; Title = "Definições"; Icon = "cfg";
            foreach (var f in F)
            {
                var l = new Label { Text = f[1], AutoSize = true, Font = UI.F(8.5f), ForeColor = UI.Mut, BackColor = UI.Card };
                var t = new TextBox { Font = UI.F(9.5f), BorderStyle = BorderStyle.FixedSingle, UseSystemPasswordChar = f[0] == "mail.pass" };
                t.Text = f[0] == "mail.pass" ? (Settings.Get(f[0]) != "" ? "••••••••" : "") : f[0] == "mail.port" ? Settings.Int("mail.port", 587).ToString() : Settings.Get(f[0]);
                tb[f[0]] = t; lbs.Add(l);
                mail.Controls.Add(l); mail.Controls.Add(t);
            }
            Action<CheckBox, string> C = (c, s) => { c.Text = s; c.AutoSize = true; c.Font = UI.F(9f); c.ForeColor = UI.Ink; c.BackColor = UI.Card; c.FlatStyle = FlatStyle.Flat; mail.Controls.Add(c); };
            C(on, "Enviar e-mail quando um teste termina (com o relatório em anexo)");
            C(tls, "Ligação segura (STARTTLS)");
            C(fail, "Só quando há falhas");
            C(pdf, "Criar também o relatório em PDF (vai em anexo no e-mail)");
            pdf.Checked = Pdf.On;
            pdf.CheckedChanged += (o, e) => Settings.Set("rel.pdf", pdf.Checked ? "1" : "0");
            on.Checked = Settings.Get("mail.on") == "1"; tls.Checked = Settings.Get("mail.tls", "1") == "1"; fail.Checked = Mailer.OnlyFail;
            save = new Btn("Guardar", (o, e) => Save(true)).Primary();
            test = new Btn("Enviar e-mail de teste", (o, e) => Test());
            st.Font = UI.F(9f); st.ForeColor = UI.Mut; st.BackColor = UI.Card;
            mail.Controls.AddRange(new Control[] { save, test, st });
            help.Font = UI.F(8.75f); help.ForeColor = UI.Mut; help.BackColor = UI.Card;
            help.Text = "Quando um teste (ou o teste completo, ou o diagnóstico de entrada) termina, é criado o relatório e enviado para os endereços indicados, com o resultado no corpo do e-mail.\n\n"
                + "Gmail e Outlook/Microsoft 365: servidor smtp.gmail.com ou smtp.office365.com, porta 587, STARTTLS. No Gmail é preciso uma \"palavra-passe de aplicação\" (conta Google > Segurança > Verificação em 2 passos > Palavras-passe de apps).\n\n"
                + "A porta 465 (SSL direto) não é suportada: use a 587.\n\n"
                + (Portable.On ? "Modo pendrive: a palavra-passe fica na pen só ofuscada, não cifrada. Use uma palavra-passe de aplicação que possa revogar." : "A palavra-passe fica cifrada com a proteção de dados do Windows desta conta; noutro computador tem de a escrever outra vez.");
            info.Controls.Add(help);
            drv = new Btn("Instalar driver térmico", (o, e) => TempGate.InstallDriver(FindForm()));
            pack = new Btn("Pacote de diagnóstico", (o, e) => Pack());
            toolTxt.Font = UI.F(8.75f); toolTxt.ForeColor = UI.Mut; toolTxt.BackColor = UI.Card;
            toolTxt.Text = "Driver térmico: sem ele não há temperatura do CPU nem tensões da motherboard (alguns portáteis ASUS, Acer, Lenovo, Dell e HP dão a temperatura pelo fabricante).\n\nPacote de diagnóstico: junta num zip as leituras dos sensores, as interfaces do fabricante e o registo de hoje, para analisar um equipamento que a aplicação não lê bem.";
            tools.Controls.AddRange(new Control[] { drv, pack, toolTxt });
            foreach (var l in new[] { enL, ecL, elL }) { l.AutoSize = true; l.Font = UI.F(8.5f); l.ForeColor = UI.Mut; l.BackColor = UI.Card; }
            enL.Text = "Nome da empresa"; ecL.Text = "Contacto (telefone, e-mail ou site)"; elL.Text = "Logótipo";
            foreach (var t in new[] { enT, ecT }) { t.Font = UI.F(9.5f); t.BorderStyle = BorderStyle.FixedSingle; }
            enT.Text = Settings.Get("emp.nome"); ecT.Text = Settings.Get("emp.contacto");
            enT.TextChanged += (o, e) => Settings.Set("emp.nome", enT.Text.Trim());
            ecT.TextChanged += (o, e) => Settings.Set("emp.contacto", ecT.Text.Trim());
            elB = new Btn("Escolher logótipo…", (o, e) => PickLogo());
            elX = new Btn("Remover", (o, e) => { Company.ClearLogo(); ShowLogo(); });
            eHelp.Font = UI.F(8.5f); eHelp.ForeColor = UI.Mut; eHelp.BackColor = UI.Card;
            eHelp.Text = "Sem nome nem logótipo, o relatório sai só com o nome da aplicação. Em baixo fica sempre \"Desenvolvido por EletroPix.pt\".";
            emp.Controls.AddRange(new Control[] { enL, enT, ecL, ecT, elL, elP, elB, elX, eHelp });
            ShowLogo();
            body.Controls.Add(mail); body.Controls.Add(emp); body.Controls.Add(info); body.Controls.Add(tools);
            Controls.Add(body); vs.BackColor = UI.Bg; vs.Moved = v => { off = v; Lay(); }; Controls.Add(vs); vs.BringToFront();
        }

        // numa janela baixa, o conteúdo desliza (roda do rato ou barra fina à direita) em vez de ficar cortado
        readonly Panel body = new Panel { BackColor = UI.Bg };
        readonly SideScroll vs = new SideScroll();
        int off, offMax;
        public bool Wheel(int d, Point scr)
        {
            if (offMax == 0 || !body.IsHandleCreated) return false;
            if (!body.ClientRectangle.Contains(body.PointToClient(scr)) && !vs.Bounds.Contains(PointToClient(scr))) return false;
            off -= d * UI.S(60) / 120; Lay(); return true;
        }

        void Save(bool msg)
        {
            foreach (var f in F)
            {
                var v = tb[f[0]].Text.Trim();
                if (f[0] == "mail.pass") { if (v != "••••••••") Settings.Set(f[0], Mailer.Protect(tb[f[0]].Text)); continue; }
                if (f[0] == "mail.port") { int p; v = int.TryParse(v, out p) && p > 0 && p < 65536 ? p.ToString() : "587"; tb[f[0]].Text = v; }
                Settings.Set(f[0], v);
            }
            Settings.Set("mail.on", on.Checked ? "1" : "0");
            Settings.Set("mail.tls", tls.Checked ? "1" : "0");
            Settings.Set("mail.when", fail.Checked ? "fail" : "all");
            if (tb["mail.pass"].Text != "") tb["mail.pass"].Text = "••••••••";
            if (msg) St(on.Checked && !Mailer.Enabled ? "Guardado, mas falta o servidor ou o destinatário." : "Guardado.", false);
        }

        void ShowLogo()
        {
            var old = elP.Image; elP.Image = null; if (old != null) old.Dispose();
            var b = Company.Logo();
            if (b != null) try { using (var ms = new MemoryStream(b)) elP.Image = new System.Drawing.Bitmap(System.Drawing.Image.FromStream(ms)); } catch { }
            elX.Enabled = b != null;
        }

        void PickLogo()
        {
            using (var d = new OpenFileDialog { Filter = Lang.T("Imagens") + " (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif", Title = Lang.T("Logótipo da empresa") })
            {
                if (d.ShowDialog(FindForm()) != DialogResult.OK) return;
                try { Company.SetLogo(d.FileName); ShowLogo(); }
                catch (Exception e) { Msg.Show(FindForm(), "Não foi possível usar essa imagem: " + e.Message, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        }

        void St(string s, bool bad) { st.Text = s; st.ForeColor = bad ? UI.Red : UI.Mut; }

        void Pack()
        {
            pack.Enabled = false; toolTxt.Text = "A criar o pacote de diagnóstico…";
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                string f = null, err = null;
                try { f = DiagPack.Make(); } catch (Exception e) { err = e.Message; }
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        pack.Enabled = true;
                        toolTxt.Text = err != null ? "Não foi possível criar o pacote: " + err : "Pacote criado:\n" + f;
                        if (f != null) try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + f + "\""); } catch { }
                    }));
                }
                catch { }
            });
        }

        void Test()
        {
            Save(false);
            St("A enviar…", false);
            test.Enabled = false;
            Mailer.Send("[" + App.Name + "] E-mail de teste", "Se recebeu esta mensagem, o aviso por e-mail do " + App.Name + " está a funcionar.\n\nComputador: " + Environment.MachineName + "\n" + DateTime.Now.ToString("dd/MM/yyyy HH:mm") + "\nDesenvolvido por eletropix.pt", null,
                err => { try { BeginInvoke(new Action(() => { test.Enabled = true; St(err == "" ? "E-mail de teste enviado. Veja a caixa de entrada (e o spam)." : "Falhou: " + err, err != ""); })); } catch { } });
        }

        protected override void Lay()
        {
            int m = UI.S(18), g = UI.S(10), w = Width - 2 * m, lw = Math.Min(UI.S(620), (int)(w * .6));
            body.SetBounds(0, UI.S(54), Width - UI.S(14), Math.Max(1, Height - UI.S(54)));
            // altura mínima: e-mail (cerca de 430) + empresa (196); abaixo disso desliza
            int need = UI.S(432 + 196) + g, h = Math.Max(body.Height - UI.S(14), need);
            offMax = Math.Max(0, h + UI.S(14) - body.Height); off = Math.Max(0, Math.Min(off, offMax));
            int y = -off;
            vs.Visible = offMax > 0;
            if (offMax > 0) { vs.SetBounds(Width - UI.S(13), body.Top, UI.S(9), body.Height); vs.Max = offMax; vs.Off = off; vs.View = body.Height; vs.Invalidate(); }
            mail.SetBounds(m, y, lw, h);
            int th = Math.Min(UI.S(330), h * 55 / 100);
            info.SetBounds(m + lw + g, y, w - lw - g, h - th - g);
            help.SetBounds(UI.S(14), UI.S(36), info.Width - UI.S(28), info.Height - UI.S(46));
            tools.SetBounds(info.Left, info.Bottom + g, info.Width, th);
            drv.Location = new Point(UI.S(14), UI.S(38)); pack.Location = new Point(drv.Right + UI.S(8), UI.S(38));
            if (pack.Right > tools.Width - UI.S(14)) pack.Location = new Point(UI.S(14), drv.Bottom + UI.S(6));   // coluna estreita: um por baixo do outro
            toolTxt.SetBounds(UI.S(14), pack.Bottom + UI.S(12), tools.Width - UI.S(28), Math.Max(0, tools.Height - pack.Bottom - UI.S(20)));
            int x = UI.S(14), cw = lw - UI.S(28), yy = UI.S(40), half = (cw - UI.S(12)) / 2;
            on.Location = new Point(x, yy); yy += UI.S(32);
            for (int i = 0; i < F.Length; i++)
            {
                bool left = i % 2 == 0;
                int cx = left ? x : x + half + UI.S(12), ww = half;
                lbs[i].Location = new Point(cx, yy);
                tb[F[i][0]].SetBounds(cx, yy + UI.S(19), ww, UI.S(24));
                if (!left) yy += UI.S(54);
            }
            tls.Location = new Point(x, yy); fail.Location = new Point(x + half + UI.S(12), yy); yy += UI.S(30);
            pdf.Location = new Point(x, yy); yy += UI.S(36);
            save.Location = new Point(x, yy); test.Location = new Point(save.Right + UI.S(8), yy); yy += UI.S(44);
            st.SetBounds(x, yy, cw, UI.S(40)); yy += UI.S(44);
            // a caixa do e-mail fica só com a altura do conteúdo; por baixo, a da empresa
            if (yy + g + UI.S(196) > h) yy = h - UI.S(196) - g;
            mail.Height = yy; emp.SetBounds(m, y + yy + g, lw, h - yy - g);
            int ex = UI.S(14), ew = lw - UI.S(28), eh2 = (ew - UI.S(12)) / 2, ey = UI.S(38);
            enL.Location = new Point(ex, ey); enT.SetBounds(ex, ey + UI.S(19), eh2, UI.S(24));
            ecL.Location = new Point(ex + eh2 + UI.S(12), ey); ecT.SetBounds(ex + eh2 + UI.S(12), ey + UI.S(19), eh2, UI.S(24));
            ey += UI.S(54); elL.Location = new Point(ex, ey);
            elP.SetBounds(ex, ey + UI.S(19), UI.S(150), UI.S(56));
            elB.Location = new Point(elP.Right + UI.S(12), ey + UI.S(19)); elX.Location = new Point(elB.Right + UI.S(8), ey + UI.S(19));
            eHelp.SetBounds(elP.Right + UI.S(12), elB.Bottom + UI.S(6), ew - UI.S(162), UI.S(40));
        }
    }
}
