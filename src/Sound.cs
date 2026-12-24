// Teste automático de som: toca um tom na coluna esquerda e outro na direita e procura-os no microfone (algoritmo de Goertzel).
// Desenvolvido por eletropix.pt
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Media;
using System.Threading;

namespace HardTest
{
    public static class SoundCheck
    {
        const double FL = 1000, FR = 1800;   // frequências diferentes: com um microfone só, é a frequência que diz qual coluna tocou
        const int Rate = MicIn.Rate;

        public class Result { public int Code; public double Left = double.NaN, Right = double.NaN; public string Text = ""; }   // Code: 2 as duas, 1 só uma, 0 nenhuma, -1 sem microfone

        /// <summary>Corre o teste (cerca de 6 s). Não usar com o separador Microfone aberto.</summary>
        public static Result Run()
        {
            var r = new Result();
            var all = new List<short>();
            int baseEnd;
            try
            {
                using (var mic = new MicIn(-1))
                {
                    Collect(mic, all, 1100);
                    baseEnd = all.Count;
                    using (var sp = new SoundPlayer(new MemoryStream(MicIn.Wav(Tones(), 2, Rate))))
                    {
                        sp.Play();
                        Collect(mic, all, 4300);
                        sp.Stop();
                    }
                }
            }
            catch (Exception e) { r.Code = -1; r.Text = "Não foi possível abrir o microfone: " + e.Message; return r; }
            var s = all.ToArray();
            if (s.Length < Rate * 3 || s.Skip(Rate / 3).All(x => Math.Abs((int)x) < 3)) { r.Code = -1; r.Text = "O microfone só deu silêncio absoluto: está desativado, bloqueado na privacidade do Windows ou avariado."; return r; }
            int from = Math.Min(baseEnd, Rate / 3);   // ignora o estalido de abrir o microfone
            double bl = Peak(s, from, baseEnd, FL), br = Peak(s, from, baseEnd, FR);
            double pl = Peak(s, baseEnd, s.Length, FL), pr = Peak(s, baseEnd, s.Length, FR);
            r.Left = pl - bl; r.Right = pr - br;
            bool okL = r.Left >= 12 && pl > -75, okR = r.Right >= 12 && pr > -75;
            r.Code = okL && okR ? 2 : okL || okR ? 1 : 0;
            Func<bool, double, string> T = (ok, d) => ok ? "ouvida (+" + d.ToString("0", App.Pt) + " dB acima do ruído)" : "não ouvida";
            r.Text = "Esquerda: " + T(okL, r.Left) + " · Direita: " + T(okR, r.Right) + ".";
            if (r.Code < 2) r.Text += " Confirme o volume do Windows, se o som não está silenciado e se não há auscultadores ligados; num desktop, as colunas têm de estar perto do microfone.";
            Log.Add("INFO", "Som", "Teste automático: " + r.Text);
            return r;
        }

        static void Collect(MicIn m, List<short> l, int ms)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < ms) { var s = m.Read(); if (s.Length > 0) l.AddRange(s); Thread.Sleep(20); }
            var t = m.Read(); if (t.Length > 0) l.AddRange(t);
        }

        /// <summary>1,5 s de 1 kHz só à esquerda, pausa, 1,5 s de 1,8 kHz só à direita.</summary>
        static short[] Tones()
        {
            int n = (int)(Rate * 3.4);
            var s = new short[n * 2];
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)Rate;
                bool left = t < 1.5, right = t >= 1.8 && t < 3.3;
                if (!left && !right) continue;
                double t0 = left ? 0 : 1.8, env = Math.Min(1, Math.Min(t - t0, t0 + 1.5 - t) / 0.01);
                var v = (short)(Math.Sin(2 * Math.PI * (left ? FL : FR) * t) * 15000 * env);
                s[i * 2 + (left ? 0 : 1)] = v;
            }
            return s;
        }

        /// <summary>Maior amplitude da frequência f (dBFS) em blocos de 2048 amostras.</summary>
        static double Peak(short[] s, int a, int b, double f)
        {
            const int N = 2048;
            double best = -200, coeff = 2 * Math.Cos(2 * Math.PI * f / Rate);
            for (int st = a; st + N <= b; st += N / 2)
            {
                double s1 = 0, s2 = 0;
                for (int i = 0; i < N; i++)
                {
                    double w = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (N - 1));   // janela de Hann
                    double s0 = s[st + i] / 32768.0 * w + coeff * s1 - s2;
                    s2 = s1; s1 = s0;
                }
                double p = s1 * s1 + s2 * s2 - coeff * s1 * s2;
                double amp = Math.Sqrt(Math.Max(p, 0)) * 4 / N;   // ×2 da janela de Hann
                best = Math.Max(best, 20 * Math.Log10(amp + 1e-12));
            }
            return best;
        }
    }
}
