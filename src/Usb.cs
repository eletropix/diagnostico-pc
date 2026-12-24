// Velocidade real de uma pen em cada porta USB (escrita e leitura de 256 MB sem cache do Windows)
// e ligação entre a letra da unidade e o dispositivo USB (VID/PID) para saber em que porta está.
// Desenvolvido por eletropix.pt
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace HardTest
{
    public static class PenSpeed
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] inB, int inN, byte[] outB, int outN, out int ret, IntPtr ov);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNodeW(out uint dev, string id, uint flags);
        [DllImport("cfgmgr32.dll")] static extern int CM_Get_Parent(out uint parent, uint dev, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_IDW(uint dev, StringBuilder buf, int len, uint flags);

        public class Res { public string Drive = "", Name = ""; public int Vid, Pid; public double W = double.NaN, R = double.NaN; public string Err = ""; }
        public static volatile bool Busy;
        public static string Phase = "";

        /// <summary>Unidades amovíveis USB prontas (letra, nome), sem a do sistema nem a da própria aplicação.</summary>
        public static List<string[]> Drives()
        {
            var l = new List<string[]>();
            string sys = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").ToUpperInvariant(), app = "";
            try { app = Path.GetPathRoot(System.Windows.Forms.Application.ExecutablePath).Substring(0, 2).ToUpperInvariant(); } catch { }
            foreach (var d in DriveInfo.GetDrives())
                try
                {
                    var k = d.Name.Substring(0, 2).ToUpperInvariant();
                    if (d.DriveType != DriveType.Removable || !d.IsReady || k == sys || k == app) continue;
                    l.Add(new[] { k, (d.VolumeLabel == "" ? "" : d.VolumeLabel + " · ") + Fmt.DiskBytes(d.TotalSize) });
                }
                catch { }
            return l;
        }

        /// <summary>VID/PID do dispositivo USB da unidade (sobe na árvore de dispositivos a partir do disco).</summary>
        public static bool VidPid(string drive, out int vid, out int pid)
        {
            vid = pid = 0;
            int n = -1;
            using (var h = W32.CreateFile(@"\\.\" + drive.Substring(0, 2), 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (h.IsInvalid) return false;
                var o = new byte[12]; int r;
                if (DeviceIoControl(h, 0x2D1080, null, 0, o, o.Length, out r, IntPtr.Zero)) n = BitConverter.ToInt32(o, 4);
            }
            if (n < 0) return false;
            string pnp = "";
            foreach (var d in Wmi.Q(@"root\cimv2", "SELECT PNPDeviceID FROM Win32_DiskDrive WHERE Index=" + n)) pnp = d.S("PNPDeviceID");
            uint dev; if (pnp == "" || CM_Locate_DevNodeW(out dev, pnp, 0) != 0) return false;
            for (int i = 0; i < 8; i++)
            {
                var sb = new StringBuilder(400); CM_Get_Device_IDW(dev, sb, sb.Capacity, 0); var id = sb.ToString();
                var m = System.Text.RegularExpressions.Regex.Match(id, @"^USB\\VID_([0-9A-F]{4})&PID_([0-9A-F]{4})(?!.*&MI_)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (m.Success) { vid = Convert.ToInt32(m.Groups[1].Value, 16); pid = Convert.ToInt32(m.Groups[2].Value, 16); return true; }
                uint p; if (CM_Get_Parent(out p, dev, 0) != 0) return false; dev = p;
            }
            return false;
        }

        /// <summary>Escreve e lê 256 MB (sem cache) num ficheiro oculto da pen e apaga-o.</summary>
        public static Res Measure(string drive, string name)
        {
            const long Size = 256L << 20, Ch = 4L << 20;
            var r = new Res { Drive = drive, Name = name };
            VidPid(drive, out r.Vid, out r.Pid);
            var di = new DriveInfo(drive);
            if (di.AvailableFreeSpace < Size + (16L << 20)) { r.Err = "pouco espaço livre (são precisos 272 MB)"; return r; }
            var f = Path.Combine(drive + "\\", ".EletroPixHWTest_vel.dat");
            IntPtr b = W32.VirtualAlloc(IntPtr.Zero, (UIntPtr)Ch, 0x3000, 4);
            if (b == IntPtr.Zero) { r.Err = "sem memória"; return r; }
            try
            {
                var rnd = new Random(); var tmp = new byte[Ch]; rnd.NextBytes(tmp); Marshal.Copy(tmp, 0, b, (int)Ch);
                var sw = Stopwatch.StartNew();
                using (var h = W32.CreateFile(f, 0x40000000, 0, IntPtr.Zero, 2, 0x20000000 | 0x80000000 | 2, IntPtr.Zero))
                {
                    if (h.IsInvalid) { r.Err = "não foi possível escrever na pen (erro " + Marshal.GetLastWin32Error() + ")"; return r; }
                    for (long o = 0; o < Size; o += Ch)
                    {
                        int w; if (!W32.WriteFile(h, b, (int)Ch, out w, IntPtr.Zero) || w != Ch) { r.Err = "erro de escrita " + Marshal.GetLastWin32Error(); return r; }
                        Phase = drive + " a escrever " + (o + Ch) * 100 / Size + "%";
                    }
                }
                r.W = Size / sw.Elapsed.TotalSeconds / 1e6;
                sw.Restart();
                using (var h = W32.CreateFile(f, 0x80000000, 1, IntPtr.Zero, 3, 0x20000000, IntPtr.Zero))
                {
                    if (h.IsInvalid) { r.Err = "não foi possível ler o ficheiro de teste"; return r; }
                    for (long o = 0; o < Size; o += Ch)
                    {
                        int n; if (!W32.ReadFile(h, b, (int)Ch, out n, IntPtr.Zero) || n != Ch) { r.Err = "erro de leitura " + Marshal.GetLastWin32Error(); return r; }
                        Phase = drive + " a ler " + (o + Ch) * 100 / Size + "%";
                    }
                }
                r.R = Size / sw.Elapsed.TotalSeconds / 1e6;
            }
            catch (Exception e) { r.Err = e.Message; }
            finally
            {
                W32.VirtualFree(b, UIntPtr.Zero, 0x8000);
                try { File.Delete(f); } catch { }
                Phase = "";
            }
            return r;
        }
    }
}
