// Modo Linpack do teste de CPU (resolver sistemas Ax = b com verificação) e pontuação do arrefecimento.
// Desenvolvido por eletropix.pt
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace HardTest
{
    /// <summary>
    /// Sistema linear denso Ax = b resolvido por fatorização LU com pivotagem parcial (como o Linpack/HPL),
    /// com vetores SIMD. Cada resultado é verificado duas vezes: pelo resíduo (o critério do HPL) e por comparação
    /// bit a bit com a primeira solução da mesma matriz. Um CPU instável falha uma das duas.
    /// </summary>
    public sealed class Linpack
    {
        public readonly int N;
        readonly double[] a, b, x, row;
        public double Residual;
        public ulong Hash;

        public Linpack(int n) { N = n; a = new double[n * n]; b = new double[n]; x = new double[n]; row = new double[n]; }

        public static double Flops(int n) { return 2.0 / 3 * n * (double)n * n + 2.0 * n * n; }

        static ulong Next(ref ulong s) { s ^= s << 13; s ^= s >> 7; s ^= s << 17; return s; }
        static double Val(ref ulong s) { return (Next(ref s) >> 11) * (1.0 / (1UL << 53)) - 0.5; }

        /// <summary>Gera a matriz; b é a soma de cada linha, por isso a solução exata é x = 1.</summary>
        void Gen(ulong seed)
        {
            ulong s = seed * 0x9E3779B97F4A7C15UL + 0x1234567UL;
            for (int i = 0; i < N; i++)
            {
                double sum = 0;
                for (int j = 0; j < N; j++) { double v = Val(ref s); a[i * N + j] = v; sum += v; }
                b[i] = sum;
            }
        }

        /// <summary>Resolve; devolve false se a matriz ficou singular (só acontece com erro de cálculo).
        /// LU por blocos (como o HPL): painel de 32 colunas, depois a atualização do resto da matriz em blocos de 4 linhas × 2 vetores nos registos.</summary>
        public unsafe bool Solve(ulong seed, bool inject = false)
        {
            int n = N, vs = Vector<double>.Count, w = 2 * vs;
            const int NB = 32;
            Gen(seed);
            fixed (double* A = a)
            {
                for (int kb = 0; kb < n; kb += NB)
                {
                    int ke = Math.Min(n, kb + NB);
                    // painel: pivotagem parcial e eliminação só nas colunas do painel
                    for (int k = kb; k < ke; k++)
                    {
                        int p = k; double best = Math.Abs(A[k * n + k]);
                        for (int i = k + 1; i < n; i++) { double v = Math.Abs(A[i * n + k]); if (v > best) { best = v; p = i; } }
                        if (best == 0) return false;
                        if (p != k)
                        {
                            double* rk = A + k * n, rp = A + p * n;
                            int j = 0;
                            for (; j + vs <= n; j += vs) { var t = Unsafe.Read<Vector<double>>(rk + j); Unsafe.Write(rk + j, Unsafe.Read<Vector<double>>(rp + j)); Unsafe.Write(rp + j, t); }
                            for (; j < n; j++) { double t = rk[j]; rk[j] = rp[j]; rp[j] = t; }
                            double tb = b[k]; b[k] = b[p]; b[p] = tb;
                        }
                        double inv = 1.0 / A[k * n + k];
                        double* kr = A + k * n;
                        for (int i = k + 1; i < n; i++)
                        {
                            double* ir = A + i * n;
                            double l = ir[k] * inv;
                            ir[k] = l;
                            b[i] -= l * b[k];
                            for (int j = k + 1; j < ke; j++) ir[j] -= l * kr[j];
                        }
                    }
                    if (ke >= n) break;
                    // U12 = L11^-1 · A12 (linhas do painel, colunas à direita)
                    for (int r = kb + 1; r < ke; r++)
                    {
                        double* rr = A + r * n;
                        for (int q = kb; q < r; q++)
                        {
                            double l = rr[q]; if (l == 0) continue;
                            double* qr = A + q * n; var lv = new Vector<double>(l);
                            int j = ke;
                            for (; j + vs <= n; j += vs) Unsafe.Write(rr + j, Unsafe.Read<Vector<double>>(rr + j) - lv * Unsafe.Read<Vector<double>>(qr + j));
                            for (; j < n; j++) rr[j] -= l * qr[j];
                        }
                    }
                    // A22 -= L21 · U12: o grosso das contas (e do calor)
                    int nb = ke - kb, i0 = ke;
                    for (; i0 + 4 <= n; i0 += 4)
                    {
                        double* c0 = A + i0 * n, c1 = c0 + n, c2 = c1 + n, c3 = c2 + n;
                        int j = ke;
                        for (; j + w <= n; j += w)
                        {
                            var x00 = Unsafe.Read<Vector<double>>(c0 + j); var x01 = Unsafe.Read<Vector<double>>(c0 + j + vs);
                            var x10 = Unsafe.Read<Vector<double>>(c1 + j); var x11 = Unsafe.Read<Vector<double>>(c1 + j + vs);
                            var x20 = Unsafe.Read<Vector<double>>(c2 + j); var x21 = Unsafe.Read<Vector<double>>(c2 + j + vs);
                            var x30 = Unsafe.Read<Vector<double>>(c3 + j); var x31 = Unsafe.Read<Vector<double>>(c3 + j + vs);
                            double* u = A + kb * n + j;
                            for (int q = 0; q < nb; q++, u += n)
                            {
                                var b0 = Unsafe.Read<Vector<double>>(u); var b1 = Unsafe.Read<Vector<double>>(u + vs);
                                var l = new Vector<double>(c0[kb + q]); x00 -= l * b0; x01 -= l * b1;
                                l = new Vector<double>(c1[kb + q]); x10 -= l * b0; x11 -= l * b1;
                                l = new Vector<double>(c2[kb + q]); x20 -= l * b0; x21 -= l * b1;
                                l = new Vector<double>(c3[kb + q]); x30 -= l * b0; x31 -= l * b1;
                            }
                            Unsafe.Write(c0 + j, x00); Unsafe.Write(c0 + j + vs, x01); Unsafe.Write(c1 + j, x10); Unsafe.Write(c1 + j + vs, x11);
                            Unsafe.Write(c2 + j, x20); Unsafe.Write(c2 + j + vs, x21); Unsafe.Write(c3 + j, x30); Unsafe.Write(c3 + j + vs, x31);
                        }
                        for (; j < n; j++) for (int q = 0; q < nb; q++) { double ub = A[(kb + q) * n + j]; c0[j] -= c0[kb + q] * ub; c1[j] -= c1[kb + q] * ub; c2[j] -= c2[kb + q] * ub; c3[j] -= c3[kb + q] * ub; }
                    }
                    for (; i0 < n; i0++) { double* c = A + i0 * n; for (int q = 0; q < nb; q++) { double l = c[kb + q]; double* u = A + (kb + q) * n; for (int j = ke; j < n; j++) c[j] -= l * u[j]; } }
                }
            }
            for (int i = n - 1; i >= 0; i--)
            {
                double s = b[i]; int ir = i * n;
                for (int j = i + 1; j < n; j++) s -= a[ir + j] * x[j];
                x[i] = s / a[ir + i];
            }
            if (inject) x[n / 2] += 1e-3;
            // resíduo ||Ax - b|| / (||A|| ||x|| n eps), com a matriz original gerada outra vez
            ulong sd = seed * 0x9E3779B97F4A7C15UL + 0x1234567UL;
            double rmax = 0, amax = 0, xmax = 0;
            for (int j = 0; j < n; j++) xmax = Math.Max(xmax, Math.Abs(x[j]));
            for (int i = 0; i < n; i++)
            {
                double sum = 0, ax = 0, an = 0;
                for (int j = 0; j < n; j++) { double v = Val(ref sd); row[j] = v; sum += v; }
                for (int j = 0; j < n; j++) { ax += row[j] * x[j]; an += Math.Abs(row[j]); }
                rmax = Math.Max(rmax, Math.Abs(ax - sum));
                amax = Math.Max(amax, an);
            }
            Residual = rmax / (amax * xmax * n * 2.220446049250313e-16);
            ulong h = 14695981039346656037UL;
            for (int i = 0; i < n; i++) { h ^= (ulong)BitConverter.DoubleToInt64Bits(x[i]); h *= 1099511628211UL; }
            Hash = h;
            return !double.IsNaN(Residual);
        }
    }

    /// <summary>Pontuação do arrefecimento do CPU: temperatura em repouso, subida no 1.º minuto, tempo até limitar, temperatura estável e °C/W.</summary>
    public class Cooling
    {
        public double Idle = double.NaN, Rise60 = double.NaN, ThrottleS = double.NaN, Steady = double.NaN, Power = double.NaN, CperW = double.NaN, Minutes;
        public int Score = -1;
        public string Grade = "", Thr = "";
        readonly List<double[]> pts = new List<double[]>();   // segundos, °C, W

        public void Add(double sec, double t, double p) { if (!double.IsNaN(t)) lock (pts) pts.Add(new[] { sec, t, p }); }

        public bool Done { get { return Score >= 0; } }

        /// <summary>Calcula no fim do teste. thermalStop: o teste parou pelo limite de temperatura.</summary>
        public void Finish(double idle, string throttle, double throttleAt, bool thermalStop)
        {
            List<double[]> l; lock (pts) l = pts.ToList();
            Idle = idle;
            if (l.Count < 30 || double.IsNaN(idle)) { Score = -1; return; }
            double end = l[l.Count - 1][0];
            Minutes = end / 60;
            var w60 = l.Where(x => x[0] >= 50 && x[0] <= 70).Select(x => x[1]).ToList();
            Rise60 = (w60.Count > 0 ? w60.Max() : l.Where(x => x[0] <= 60).Max(x => x[1])) - idle;
            double from = Math.Max(end * .7, end - 120);
            var st = l.Where(x => x[0] >= from).ToList();
            Steady = st.Average(x => x[1]);
            var ps = st.Select(x => x[2]).Where(x => !double.IsNaN(x) && x > 1).ToList();
            Power = ps.Count > 0 ? ps.Average() : double.NaN;
            CperW = Power > 1 ? (Steady - idle) / Power : double.NaN;
            ThrottleS = throttle != "" ? throttleAt : double.NaN;
            Thr = throttle;
            int s = 100;
            s -= Steady >= 95 ? 45 : Steady >= 90 ? 30 : Steady >= 85 ? 18 : Steady >= 80 ? 8 : 0;
            bool thermal = throttle.Contains("térmica");
            if (throttle != "") s -= (thermal ? 10 : 0) + (throttleAt <= 60 ? 25 : throttleAt <= 300 ? 15 : 8);
            s -= Rise60 >= 45 ? 10 : Rise60 >= 35 ? 5 : 0;
            if (idle >= 60) s -= 5;
            if (thermalStop) s = Math.Min(s, 15);
            Score = Math.Max(0, Math.Min(100, s));
            Grade = Score >= 85 ? "Excelente" : Score >= 70 ? "Bom" : Score >= 50 ? "Razoável" : "Fraco";
        }

        public string Text
        {
            get
            {
                if (!Done) return "—";
                var pt = App.Pt;
                return Score + "/100 (" + Grade + "): repouso " + Idle.ToString("0", pt) + " °C, +" + Rise60.ToString("0", pt) + " °C no 1.º minuto, estável a " + Steady.ToString("0", pt) + " °C"
                    + (double.IsNaN(Power) ? "" : " com " + Power.ToString("0", pt) + " W (" + CperW.ToString("0.00", pt) + " °C/W)")
                    + (double.IsNaN(ThrottleS) ? ", sem limitação" : ", limitou aos " + Fmt.Time(TimeSpan.FromSeconds(ThrottleS)));
            }
        }

        public string Advice { get { return !Done ? "" : Score >= 70 ? "" : Score >= 50 ? "Arrefecimento no limite: limpar o pó e confirmar as ventoinhas." : "Arrefecimento fraco: limpeza, pasta térmica nova e verificar as ventoinhas."; } }
    }
}
