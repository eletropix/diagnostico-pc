// Periféricos: acesso ao hardware (áudio, microfone, câmara, Wi-Fi, rede, Bluetooth, USB, monitores, inventário).
// Só APIs do Windows (Core Audio, waveIn, Media Foundation, WLAN, Bluetooth, IOCTL USB, WMI): sem bibliotecas externas.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace HardTest
{
    // ------------------------------------------------------------------ áudio (Core Audio)
    public class AudioDev
    {
        public string Name = "", Id = "";
        public bool Input, Default;
        public int State;
        public string StateText { get { return State == 1 ? "Ativo" : State == 8 ? "Nada ligado à ficha" : State == 2 ? "Desativado" : "Não presente"; } }
    }

    public static class AudioEp
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IMMDeviceCollection col);
            [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice dev);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceCollection
        {
            [PreserveSig] int GetCount(out int n);
            [PreserveSig] int Item(int i, out IMMDevice dev);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr par, [MarshalAs(UnmanagedType.IUnknown)] out object o);
            [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetState(out int state);
        }

        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            [PreserveSig] int GetCount(out int n);
            [PreserveSig] int GetAt(int i, out PropKey key);
            [PreserveSig] int GetValue(ref PropKey key, out PropVar v);
        }

        [StructLayout(LayoutKind.Sequential)] struct PropKey { public Guid Fmt; public int Pid; }
        [StructLayout(LayoutKind.Explicit, Size = 24)] struct PropVar { [FieldOffset(0)] public short Vt; [FieldOffset(8)] public IntPtr P; }
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVar v);

        /// <summary>Saídas (Input=false) e entradas de som, com o estado da ficha (ativo / nada ligado).</summary>
        public static List<AudioDev> List()
        {
            var l = new List<AudioDev>();
            var en = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            try
            {
                for (int flow = 0; flow < 2; flow++)
                {
                    string def = "";
                    IMMDevice d0;
                    if (en.GetDefaultAudioEndpoint(flow, 0, out d0) == 0 && d0 != null) { d0.GetId(out def); Marshal.ReleaseComObject(d0); }
                    IMMDeviceCollection col;
                    if (en.EnumAudioEndpoints(flow, 1 | 2 | 8, out col) != 0 || col == null) continue;
                    int n;
                    col.GetCount(out n);
                    for (int i = 0; i < n; i++)
                    {
                        IMMDevice d;
                        if (col.Item(i, out d) != 0 || d == null) continue;
                        var a = new AudioDev { Input = flow == 1 };
                        string id;
                        d.GetId(out id);
                        a.Id = id ?? "";
                        a.Default = a.Id != "" && a.Id == def;
                        d.GetState(out a.State);
                        IPropertyStore ps;
                        if (d.OpenPropertyStore(0, out ps) == 0 && ps != null)
                        {
                            var k = new PropKey { Fmt = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Pid = 14 };
                            PropVar v;
                            if (ps.GetValue(ref k, out v) == 0)
                            {
                                if (v.Vt == 31) a.Name = Marshal.PtrToStringUni(v.P);
                                PropVariantClear(ref v);
                            }
                            Marshal.ReleaseComObject(ps);
                        }
                        Marshal.ReleaseComObject(d);
                        l.Add(a);
                    }
                    Marshal.ReleaseComObject(col);
                }
            }
            finally { Marshal.ReleaseComObject(en); }
            return l;
        }
    }

    // ------------------------------------------------------------------ microfone (waveIn)
    public sealed class MicIn : IDisposable
    {
        [StructLayout(LayoutKind.Sequential, Pack = 2)] struct WaveFormat { public short Tag, Ch; public int Rate, Bps; public short Align, Bits, Cb; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct WaveInCaps { public short Mid, Pid; public int Ver; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; public int Formats; public short Ch, Res; }
        [DllImport("winmm.dll")] static extern int waveInGetNumDevs();
        [DllImport("winmm.dll", CharSet = CharSet.Unicode, EntryPoint = "waveInGetDevCapsW")] static extern int waveInGetDevCaps(IntPtr id, ref WaveInCaps c, int size);
        [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr h, int dev, ref WaveFormat f, IntPtr cb, IntPtr inst, int flags);
        [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveInStart(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInReset(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInClose(IntPtr h);

        public const int Rate = 44100;
        const int N = 8, Len = 2205;   // 8 blocos de 50 ms
        static readonly int P = IntPtr.Size, HdrSize = 4 * IntPtr.Size + 16, FlagsOff = 2 * IntPtr.Size + 8;
        IntPtr h;
        readonly IntPtr[] hdr = new IntPtr[N], buf = new IntPtr[N];
        int next;

        public static List<string> Devices()
        {
            var l = new List<string>();
            int n = waveInGetNumDevs();
            for (int i = 0; i < n; i++)
            {
                var c = new WaveInCaps();
                if (waveInGetDevCaps((IntPtr)i, ref c, Marshal.SizeOf(typeof(WaveInCaps))) == 0) l.Add(c.Name);
            }
            return l;
        }

        /// <param name="dev">-1 = microfone predefinido do Windows</param>
        public MicIn(int dev)
        {
            var f = new WaveFormat { Tag = 1, Ch = 1, Rate = Rate, Bps = Rate * 2, Align = 2, Bits = 16 };
            int r = waveInOpen(out h, dev, ref f, IntPtr.Zero, IntPtr.Zero, 0);
            if (r != 0) { h = IntPtr.Zero; throw new Exception("o microfone não abriu (código " + r + ")"); }
            for (int i = 0; i < N; i++)
            {
                buf[i] = Marshal.AllocHGlobal(Len * 2);
                hdr[i] = Marshal.AllocHGlobal(HdrSize);
                for (int k = 0; k < HdrSize; k++) Marshal.WriteByte(hdr[i], k, 0);
                Marshal.WriteIntPtr(hdr[i], 0, buf[i]);
                Marshal.WriteInt32(hdr[i], P, Len * 2);
                waveInPrepareHeader(h, hdr[i], HdrSize);
                waveInAddBuffer(h, hdr[i], HdrSize);
            }
            waveInStart(h);
        }

        /// <summary>Amostras gravadas desde a última leitura (16 bits, mono, 44,1 kHz).</summary>
        public short[] Read()
        {
            var l = new List<short>();
            if (h == IntPtr.Zero) return l.ToArray();
            for (int k = 0; k < N; k++)
            {
                var x = hdr[next];
                int fl = Marshal.ReadInt32(x, FlagsOff);
                if ((fl & 1) == 0) break;   // WHDR_DONE
                int n = Marshal.ReadInt32(x, P + 4) / 2;
                if (n > 0) { var s = new short[n]; Marshal.Copy(buf[next], s, 0, n); l.AddRange(s); }
                Marshal.WriteInt32(x, FlagsOff, fl & ~1);
                Marshal.WriteInt32(x, P + 4, 0);
                waveInAddBuffer(h, x, HdrSize);
                next = (next + 1) % N;
            }
            return l.ToArray();
        }

        public void Dispose()
        {
            if (h == IntPtr.Zero) return;
            waveInReset(h);
            for (int i = 0; i < N; i++)
            {
                waveInUnprepareHeader(h, hdr[i], HdrSize);
                Marshal.FreeHGlobal(hdr[i]);
                Marshal.FreeHGlobal(buf[i]);
            }
            waveInClose(h);
            h = IntPtr.Zero;
        }

        /// <summary>Ficheiro WAV em memória (16 bits).</summary>
        public static byte[] Wav(short[] s, int ch, int rate)
        {
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + s.Length * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16); w.Write((short)1); w.Write((short)ch); w.Write(rate); w.Write(rate * ch * 2); w.Write((short)(ch * 2)); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(s.Length * 2);
            foreach (var v in s) w.Write(v);
            return ms.ToArray();
        }
    }

    // ------------------------------------------------------------------ câmara (Media Foundation)
    public sealed class Camera
    {
        [ComImport, Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFAttributes
        {
            void GetItem(); void GetItemType(); void CompareItem(); void Compare();
            [PreserveSig] int GetUINT32(ref Guid k, out int v);
            [PreserveSig] int GetUINT64(ref Guid k, out long v);
            void GetDouble(); void GetGUID(); void GetStringLength(); void GetString();
            [PreserveSig] int GetAllocatedString(ref Guid k, out IntPtr s, out int len);
            void GetBlobSize(); void GetBlob(); void GetAllocatedBlob(); void GetUnknown(); void SetItem(); void DeleteItem(); void DeleteAllItems();
            [PreserveSig] int SetUINT32(ref Guid k, int v);
            void SetUINT64(); void SetDouble();
            [PreserveSig] int SetGUID(ref Guid k, ref Guid v);
            void SetString(); void SetBlob(); void SetUnknown(); void LockStore(); void UnlockStore(); void GetCount(); void GetItemByIndex(); void CopyAllItems();
        }

        // As interfaces seguintes herdam de IMFAttributes: os 30 lugares a0..a29 só reservam a posição na tabela de métodos.
        [ComImport, Guid("7FEE9E9A-4A89-47a6-899C-B6A53A70FB67"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFActivate
        {
            void a0(); void a1(); void a2(); void a3(); void a4(); void a5(); void a6(); void a7(); void a8(); void a9();
            void a10(); void a11(); void a12(); void a13(); void a14(); void a15(); void a16(); void a17(); void a18(); void a19();
            void a20(); void a21(); void a22(); void a23(); void a24(); void a25(); void a26(); void a27(); void a28(); void a29();
            [PreserveSig] int ActivateObject(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
            [PreserveSig] int ShutdownObject();
            void DetachObject();
        }

        [ComImport, Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFMediaType
        {
            void a0(); void a1(); void a2(); void a3(); void a4(); void a5(); void a6(); void a7(); void a8(); void a9();
            void a10(); void a11(); void a12(); void a13(); void a14(); void a15(); void a16(); void a17(); void a18(); void a19();
            void a20(); void a21(); void a22(); void a23(); void a24(); void a25(); void a26(); void a27(); void a28(); void a29();
        }

        [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFSample
        {
            void a0(); void a1(); void a2(); void a3(); void a4(); void a5(); void a6(); void a7(); void a8(); void a9();
            void a10(); void a11(); void a12(); void a13(); void a14(); void a15(); void a16(); void a17(); void a18(); void a19();
            void a20(); void a21(); void a22(); void a23(); void a24(); void a25(); void a26(); void a27(); void a28(); void a29();
            void GetSampleFlags(); void SetSampleFlags(); void GetSampleTime(); void SetSampleTime(); void GetSampleDuration(); void SetSampleDuration(); void GetBufferCount();
            [PreserveSig] int GetBufferByIndex(int i, out IMFMediaBuffer b);
            [PreserveSig] int ConvertToContiguousBuffer(out IMFMediaBuffer b);
        }

        [ComImport, Guid("279a808d-aec7-40c8-9c6b-a6b492c78a66"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFMediaSource
        {
            void e0(); void e1(); void e2(); void e3();
            void GetCharacteristics(); void CreatePresentationDescriptor(); void Start(); void Stop(); void Pause();
            [PreserveSig] int Shutdown();
        }

        [ComImport, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFSourceReader
        {
            void GetStreamSelection(); void SetStreamSelection(); void GetNativeMediaType();
            [PreserveSig] int GetCurrentMediaType(int stream, out IMFMediaType type);
            [PreserveSig] int SetCurrentMediaType(int stream, IntPtr reserved, IMFMediaType type);
            void SetCurrentPosition();
            [PreserveSig] int ReadSample(int stream, int flags, out int actual, out int sflags, out long ts, out IMFSample sample);
        }

        [ComImport, Guid("045FA593-8799-42b8-BC8D-8968C6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFMediaBuffer
        {
            [PreserveSig] int Lock(out IntPtr p, out int max, out int cur);
            [PreserveSig] int Unlock();
        }

        [ComImport, Guid("7DC9D5F9-9ED9-44ec-9BBF-0600BB589FBB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMF2DBuffer
        {
            [PreserveSig] int Lock2D(out IntPtr scan0, out int pitch);
            [PreserveSig] int Unlock2D();
        }

        [DllImport("mfplat.dll")] static extern int MFStartup(int ver, int flags);
        [DllImport("mfplat.dll")] static extern int MFShutdown();
        [DllImport("mfplat.dll")] static extern int MFCreateAttributes(out IMFAttributes a, int size);
        [DllImport("mfplat.dll")] static extern int MFCreateMediaType(out IMFMediaType t);
        [DllImport("mf.dll")] static extern int MFEnumDeviceSources(IMFAttributes a, out IntPtr arr, out int n);
        [DllImport("mfreadwrite.dll")] static extern int MFCreateSourceReaderFromMediaSource([MarshalAs(UnmanagedType.IUnknown)] object src, IMFAttributes a, out IMFSourceReader r);

        static readonly Guid SrcType = new Guid("c60ac5fe-252a-478f-a0ef-bc8fa5f7cad3"), VidCap = new Guid("8ac3587a-4ae7-42d8-99e0-0a6013eef90f"),
            FriendlyKey = new Guid("60d0e559-52f8-4fa2-bbce-acdb34a8ec01"), EnableVp = new Guid("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d"),
            MtMajor = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), MtSub = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"),
            FrameSize = new Guid("1652c33d-d6b2-4012-b834-72030849a37d"), StrideKey = new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6"),
            Video = new Guid("73646976-0000-0010-8000-00AA00389B71"), Rgb32 = new Guid("00000016-0000-0010-8000-00AA00389B71");
        const int FirstVideo = -4, MfVersion = 0x20070;

        public volatile bool Run;
        public int W, H;
        public double Fps;
        public string Error = "", Name = "";
        /// <summary>Chamado na thread da câmara com cada imagem; quem recebe fica com o Bitmap.</summary>
        public Action<Bitmap> Frame;
        Thread th;

        static void Hr(int hr) { if (hr < 0) throw new Exception(Marshal.GetExceptionForHR(hr).Message.Trim() + " (0x" + hr.ToString("X8") + ")"); }

        /// <summary>Nomes das câmaras ligadas.</summary>
        public static List<string> Names()
        {
            var l = new List<string>();
            string err = null;
            var t = new Thread(() =>
            {
                try
                {
                    Hr(MFStartup(MfVersion, 0));
                    try { foreach (var a in Enum()) { l.Add(FriendlyName(a)); Marshal.ReleaseComObject(a); } }
                    finally { MFShutdown(); }
                }
                catch (Exception e) { err = e.Message; }
            }) { IsBackground = true };
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
            t.Join(15000);
            if (err != null) throw new Exception(err);
            return l;
        }

        static List<IMFActivate> Enum()
        {
            IMFAttributes a;
            Hr(MFCreateAttributes(out a, 1));
            var k = SrcType; var v = VidCap;
            Hr(a.SetGUID(ref k, ref v));
            IntPtr arr; int n;
            Hr(MFEnumDeviceSources(a, out arr, out n));
            Marshal.ReleaseComObject(a);
            var l = new List<IMFActivate>();
            for (int i = 0; i < n; i++)
            {
                var p = Marshal.ReadIntPtr(arr, i * IntPtr.Size);
                l.Add((IMFActivate)Marshal.GetObjectForIUnknown(p));
                Marshal.Release(p);
            }
            if (arr != IntPtr.Zero) Marshal.FreeCoTaskMem(arr);
            return l;
        }

        static string FriendlyName(IMFActivate a)
        {
            var at = (IMFAttributes)a;
            var k = FriendlyKey;
            IntPtr s; int len;
            if (at.GetAllocatedString(ref k, out s, out len) != 0) return "Câmara";
            var r = Marshal.PtrToStringUni(s, len);
            Marshal.FreeCoTaskMem(s);
            return r;
        }

        public void Start(int idx)
        {
            Run = true; Error = ""; Fps = 0; W = H = 0;
            th = new Thread(() => Loop(idx)) { IsBackground = true, Name = "Câmara" };
            th.SetApartmentState(ApartmentState.MTA);
            th.Start();
        }

        public void Stop()
        {
            Run = false;
            var t = th;
            if (t != null) t.Join(3000);
            th = null;
        }

        void Loop(int idx)
        {
            IMFSourceReader rd = null;
            IMFMediaSource src = null;
            List<IMFActivate> devs = null;
            bool started = false;
            try
            {
                Hr(MFStartup(MfVersion, 0));
                started = true;
                devs = Enum();
                if (idx < 0 || idx >= devs.Count) throw new Exception("câmara não encontrada");
                Name = FriendlyName(devs[idx]);
                object o;
                var iid = typeof(IMFMediaSource).GUID;
                int hr = devs[idx].ActivateObject(ref iid, out o);
                if (hr == unchecked((int)0x80070005)) throw new Exception("o Windows bloqueou o acesso à câmara. Veja Definições > Privacidade > Câmara (permitir apps de ambiente de trabalho).");
                if (hr == unchecked((int)0xC00D3704) || hr == unchecked((int)0x800700AA)) throw new Exception("a câmara está a ser usada por outra aplicação.");
                Hr(hr);
                src = (IMFMediaSource)o;
                IMFAttributes ra;
                Hr(MFCreateAttributes(out ra, 1));
                var kv = EnableVp;
                Hr(ra.SetUINT32(ref kv, 1));
                Hr(MFCreateSourceReaderFromMediaSource(src, ra, out rd));
                Marshal.ReleaseComObject(ra);
                IMFMediaType mt;
                Hr(MFCreateMediaType(out mt));
                var am = (IMFAttributes)mt;
                var k1 = MtMajor; var v1 = Video; var k2 = MtSub; var v2 = Rgb32;
                Hr(am.SetGUID(ref k1, ref v1));
                Hr(am.SetGUID(ref k2, ref v2));
                Hr(rd.SetCurrentMediaType(FirstVideo, IntPtr.Zero, mt));
                Marshal.ReleaseComObject(mt);
                IMFMediaType cur;
                Hr(rd.GetCurrentMediaType(FirstVideo, out cur));
                var ac = (IMFAttributes)cur;
                var kf = FrameSize; long fs;
                Hr(ac.GetUINT64(ref kf, out fs));
                W = (int)(fs >> 32); H = (int)(fs & 0xFFFFFFFF);
                int stride; var ks = StrideKey;
                if (ac.GetUINT32(ref ks, out stride) != 0 || stride == 0) stride = W * 4;
                Marshal.ReleaseComObject(cur);
                if (W <= 0 || H <= 0 || W > 10000 || H > 10000) throw new Exception("tamanho de imagem inválido (" + W + "×" + H + ")");
                var sw = Stopwatch.StartNew();
                int frames = 0;
                while (Run)
                {
                    int ai, fl; long ts; IMFSample s;
                    Hr(rd.ReadSample(FirstVideo, 0, out ai, out fl, out ts, out s));
                    if ((fl & 3) != 0) throw new Exception("a câmara deixou de enviar imagem.");
                    if (s == null) continue;
                    try
                    {
                        var bm = Copy(s, stride);
                        frames++;
                        if (sw.ElapsedMilliseconds >= 1000) { Fps = frames * 1000.0 / sw.ElapsedMilliseconds; frames = 0; sw.Restart(); }
                        var f = Frame;
                        if (f != null) f(bm); else bm.Dispose();
                    }
                    finally { Marshal.ReleaseComObject(s); }
                }
            }
            catch (Exception e) { Error = e.Message; }
            finally
            {
                if (rd != null) Marshal.ReleaseComObject(rd);
                if (src != null) { try { src.Shutdown(); } catch { } Marshal.ReleaseComObject(src); }
                if (devs != null) foreach (var d in devs) { try { d.ShutdownObject(); } catch { } Marshal.ReleaseComObject(d); }
                if (started) MFShutdown();
                Run = false;
            }
        }

        Bitmap Copy(IMFSample s, int stride)
        {
            IMFMediaBuffer b;
            Hr(s.GetBufferByIndex(0, out b));
            var bm = new Bitmap(W, H, PixelFormat.Format32bppRgb);
            var bd = bm.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            try
            {
                var b2 = b as IMF2DBuffer;
                IntPtr p = IntPtr.Zero; int pitch = 0;
                bool two = b2 != null && b2.Lock2D(out p, out pitch) == 0;
                if (!two)
                {
                    int max, len;
                    Hr(b.Lock(out p, out max, out len));
                    pitch = stride;
                    if (pitch < 0) p = p + (H - 1) * -pitch;   // imagem guardada de baixo para cima
                    if (len < Math.Abs(pitch) * H) { b.Unlock(); throw new Exception("imagem incompleta"); }
                }
                var row = new byte[W * 4];
                for (int y = 0; y < H; y++)
                {
                    Marshal.Copy(p + y * pitch, row, 0, row.Length);
                    Marshal.Copy(row, 0, bd.Scan0 + y * bd.Stride, row.Length);
                }
                if (two) b2.Unlock2D(); else b.Unlock();
            }
            catch { bm.UnlockBits(bd); bm.Dispose(); Marshal.ReleaseComObject(b); throw; }
            bm.UnlockBits(bd);
            Marshal.ReleaseComObject(b);
            return bm;
        }
    }

    // ------------------------------------------------------------------ Wi-Fi (WLAN API)
    public class WifiNet
    {
        public string Ssid = "", Band = "", Sec = "";
        public int Rssi = -100, Quality, Channel;
        public bool Connected;
    }

    public static class Wifi
    {
        [DllImport("wlanapi.dll")] static extern int WlanOpenHandle(int ver, IntPtr r, out int neg, out IntPtr h);
        [DllImport("wlanapi.dll")] static extern int WlanCloseHandle(IntPtr h, IntPtr r);
        [DllImport("wlanapi.dll")] static extern int WlanEnumInterfaces(IntPtr h, IntPtr r, out IntPtr list);
        [DllImport("wlanapi.dll")] static extern int WlanScan(IntPtr h, ref Guid g, IntPtr ssid, IntPtr ie, IntPtr r);
        [DllImport("wlanapi.dll")] static extern int WlanGetAvailableNetworkList(IntPtr h, ref Guid g, int flags, IntPtr r, out IntPtr list);
        [DllImport("wlanapi.dll")] static extern int WlanGetNetworkBssList(IntPtr h, ref Guid g, IntPtr ssid, int type, bool sec, IntPtr r, out IntPtr list);
        [DllImport("wlanapi.dll")] static extern int WlanQueryInterface(IntPtr h, ref Guid g, int op, IntPtr r, out int size, out IntPtr data, IntPtr type);
        [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr p);

        public class Result
        {
            public bool Has;
            public string Adapter = "", Radio = "", State = "", Error = "";
            public List<WifiNet> Nets = new List<WifiNet>();
        }

        static readonly string[] States = { "Não está pronta", "Ligada", "Rede ad hoc", "A desligar", "Desligada", "A associar", "A procurar", "A autenticar" };

        public static Result Scan(bool scan)
        {
            var r = new Result();
            IntPtr h; int neg;
            int e;
            try { e = WlanOpenHandle(2, IntPtr.Zero, out neg, out h); }
            catch (DllNotFoundException) { r.Error = "O Windows não tem o serviço de Wi-Fi instalado."; return r; }
            if (e != 0) { r.Error = e == 1062 ? "O serviço WLAN não está a correr: este PC não tem Wi-Fi ou o serviço está desativado." : "Wi-Fi indisponível (erro " + e + ")."; return r; }
            try
            {
                IntPtr il;
                if (WlanEnumInterfaces(h, IntPtr.Zero, out il) != 0) { r.Error = "Não foi possível ler as placas Wi-Fi."; return r; }
                int n = Marshal.ReadInt32(il);
                if (n == 0) { WlanFreeMemory(il); r.Error = "Não há placa Wi-Fi ativa (sem placa, desativada no Gestor de dispositivos ou sem driver)."; return r; }
                var g = (Guid)Marshal.PtrToStructure(il + 8, typeof(Guid));
                r.Has = true;
                r.Adapter = Marshal.PtrToStringUni(il + 8 + 16);
                int st = Marshal.ReadInt32(il, 8 + 16 + 512);
                r.State = st >= 0 && st < States.Length ? States[st] : st.ToString();
                WlanFreeMemory(il);

                int sz; IntPtr rd;
                if (WlanQueryInterface(h, ref g, 4, IntPtr.Zero, out sz, out rd, IntPtr.Zero) == 0)
                {
                    if (Marshal.ReadInt32(rd) > 0)
                    {
                        int sw = Marshal.ReadInt32(rd, 8), hw = Marshal.ReadInt32(rd, 12);
                        r.Radio = hw == 2 ? "Desligado no interruptor ou na tecla do portátil" : sw == 2 ? "Desligado no Windows (modo de avião ou definições)" : "Ligado";
                    }
                    WlanFreeMemory(rd);
                }
                if (scan) { WlanScan(h, ref g, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); Thread.Sleep(4000); }

                var con = new HashSet<string>();
                var sec = new Dictionary<string, bool>();
                IntPtr al;
                int ea = WlanGetAvailableNetworkList(h, ref g, 0, IntPtr.Zero, out al);
                if (ea == 0)
                {
                    int m = Marshal.ReadInt32(al);
                    for (int i = 0; i < m; i++)
                    {
                        var b = al + 8 + i * 628;
                        var ss = Ssid(b + 512);
                        if ((Marshal.ReadInt32(b, 620) & 1) != 0) con.Add(ss);
                        sec[ss] = Marshal.ReadInt32(b, 608) != 0;
                    }
                    WlanFreeMemory(al);
                }
                else if (ea == 5) r.Error = "O Windows só mostra as redes Wi-Fi a aplicações com acesso à localização: Definições > Privacidade > Localização > permitir apps de ambiente de trabalho.";

                IntPtr bl;
                if (WlanGetNetworkBssList(h, ref g, IntPtr.Zero, 3, false, IntPtr.Zero, out bl) == 0)
                {
                    int m = Marshal.ReadInt32(bl, 4);
                    for (int i = 0; i < m; i++)
                    {
                        var b = bl + 8 + i * 360;
                        var w = new WifiNet { Ssid = Ssid(b), Rssi = Marshal.ReadInt32(b, 56), Quality = Marshal.ReadInt32(b, 60) };
                        int f = Marshal.ReadInt32(b, 92) / 1000;
                        if (f < 3000) { w.Band = "2,4 GHz"; w.Channel = f == 2484 ? 14 : (f - 2407) / 5; }
                        else if (f < 5925) { w.Band = "5 GHz"; w.Channel = (f - 5000) / 5; }
                        else { w.Band = "6 GHz"; w.Channel = (f - 5950) / 5; }
                        w.Connected = con.Contains(w.Ssid);
                        bool s;
                        w.Sec = sec.TryGetValue(w.Ssid, out s) ? (s ? "Protegida" : "Aberta") : "";
                        r.Nets.Add(w);
                    }
                    WlanFreeMemory(bl);
                }
            }
            finally { WlanCloseHandle(h, IntPtr.Zero); }
            r.Nets = r.Nets.GroupBy(x => x.Ssid + "|" + x.Band).Select(x => x.OrderByDescending(y => y.Rssi).First())
                .OrderByDescending(x => x.Connected).ThenByDescending(x => x.Rssi).ToList();
            return r;
        }

        static string Ssid(IntPtr p)
        {
            int n = Math.Max(0, Math.Min(32, Marshal.ReadInt32(p)));
            var b = new byte[n];
            Marshal.Copy(p + 4, b, 0, n);
            var s = Encoding.UTF8.GetString(b);
            return s == "" ? "(rede oculta)" : s;
        }
    }

    // ------------------------------------------------------------------ rede e internet
    public static class NetTest
    {
        static readonly string[] Virt = { "virtual", "hyper-v", "vmware", "virtualbox", "tap-", "tap ", "wan miniport", "loopback", "teredo", "isatap", "kernel debug", "bluetooth", "vpn", "wireguard", "tunnel", "npcap", "pseudo", "wi-fi direct" };

        public static bool Physical(NetworkInterface n)
        {
            if (n.NetworkInterfaceType == NetworkInterfaceType.Loopback || n.NetworkInterfaceType == NetworkInterfaceType.Tunnel) return false;
            var d = (n.Description + " " + n.Name).ToLowerInvariant();
            return !Virt.Any(d.Contains);
        }

        public static bool IsWifi(NetworkInterface n) { return n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211; }
        public static bool IsWired(NetworkInterface n) { return n.NetworkInterfaceType == NetworkInterfaceType.Ethernet || n.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet || n.NetworkInterfaceType == NetworkInterfaceType.FastEthernetT || n.NetworkInterfaceType == NetworkInterfaceType.FastEthernetFx; }

        public static string Speed(long bps)
        {
            if (bps <= 0) return "—";
            if (bps >= 1000000000) return (bps / 1e9).ToString(bps % 1000000000 == 0 ? "0" : "0.#", App.Pt) + " Gb/s";
            return (bps / 1e6).ToString("0", App.Pt) + " Mb/s";
        }

        public static List<NetworkInterface> Adapters()
        {
            try { return NetworkInterface.GetAllNetworkInterfaces().Where(Physical).Where(n => IsWifi(n) || IsWired(n)).ToList(); }
            catch { return new List<NetworkInterface>(); }
        }

        static string Ping(string host, int n, out bool ok)
        {
            ok = false;
            var t = new List<long>(); int lost = 0;
            using (var p = new Ping())
                for (int i = 0; i < n; i++)
                {
                    try { var r = p.Send(host, 1500); if (r.Status == IPStatus.Success) t.Add(r.RoundtripTime); else lost++; }
                    catch { lost++; }
                }
            if (t.Count == 0) return "sem resposta";
            ok = true;
            return t.Average().ToString("0", App.Pt) + " ms (mín. " + t.Min() + ", máx. " + t.Max() + ")" + (lost > 0 ? ", " + lost + " de " + n + " perdidos" : "");
        }

        /// <summary>Gateway, ping, DNS e acesso à internet. Linhas: verificação, resultado, estado.</summary>
        public static List<string[]> Internet(out bool ok, out string summary)
        {
            var l = new List<string[]>();
            bool g, p1, p2, dns = false, http = false;
            string gw = "";
            foreach (var n in Adapters().Where(x => x.OperationalStatus == OperationalStatus.Up))
            {
                try { var a = n.GetIPProperties().GatewayAddresses.FirstOrDefault(x => x.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork); if (a != null) { gw = a.Address.ToString(); break; } } catch { }
            }
            if (gw == "") { l.Add(new[] { "Router (gateway)", "sem gateway: o PC não está ligado a nenhuma rede", "Erro" }); g = false; }
            else { var s = Ping(gw, 4, out g); l.Add(new[] { "Router " + gw, s, g ? "OK" : "Erro" }); }
            var s1 = Ping("1.1.1.1", 4, out p1); l.Add(new[] { "Internet (1.1.1.1)", s1, p1 ? "OK" : "Erro" });
            var s2 = Ping("8.8.8.8", 2, out p2); l.Add(new[] { "Internet (8.8.8.8)", s2, p2 ? "OK" : "Erro" });
            var sw = Stopwatch.StartNew();
            try { var a = Dns.GetHostAddresses("www.microsoft.com"); dns = a.Length > 0; l.Add(new[] { "DNS (microsoft.com)", sw.ElapsedMilliseconds + " ms", "OK" }); }
            catch (Exception e) { l.Add(new[] { "DNS (microsoft.com)", e.Message, "Erro" }); }
            try
            {
                var rq = (HttpWebRequest)WebRequest.Create("http://www.msftconnecttest.com/connecttest.txt");
                rq.Timeout = 6000; rq.UserAgent = "Mozilla/5.0";
                using (var rs = (HttpWebResponse)rq.GetResponse()) using (var sr = new StreamReader(rs.GetResponseStream()))
                    http = sr.ReadToEnd().Contains("Microsoft Connect Test");
                l.Add(new[] { "Acesso à internet (HTTP)", http ? "OK" : "resposta inesperada (portal de autenticação?)", http ? "OK" : "Aviso" });
            }
            catch (Exception e) { l.Add(new[] { "Acesso à internet (HTTP)", e.Message, "Erro" }); }
            ok = http || (p1 && dns);
            summary = ok ? "internet OK, ping " + s1.Split(' ')[0] + " ms" : gw == "" ? "sem ligação à rede" : !g ? "o router não responde" : "sem internet (o router responde)";
            return l;
        }

        /// <summary>Velocidade de transferência em Mb/s (25 MB da Cloudflare; se falhar, 100 MB da OVH, no máximo 20 s).</summary>
        public static double Download(Action<double> prog)
        {
            // o HTTPS de speed.cloudflare.com não aceita o TLS do .NET Framework: por isso HTTP (o ficheiro é só zeros)
            try { return Download("http://speed.cloudflare.com/__down?bytes=25000000", prog); }
            catch { return Download("https://proof.ovh.net/files/100Mb.dat", prog); }
        }

        static double Download(string url, Action<double> prog)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
            var rq = (HttpWebRequest)WebRequest.Create(url);
            rq.Timeout = 10000; rq.ReadWriteTimeout = 10000; rq.UserAgent = "Mozilla/5.0";
            var sw = Stopwatch.StartNew(); long tot = 0;
            using (var rs = rq.GetResponse()) using (var s = rs.GetResponseStream())
            {
                var b = new byte[65536]; int n;
                while ((n = s.Read(b, 0, b.Length)) > 0)
                {
                    tot += n;
                    if (prog != null && sw.ElapsedMilliseconds > 0) prog(tot * 8 / 1e6 / sw.Elapsed.TotalSeconds);
                    if (sw.Elapsed.TotalSeconds > 20) break;
                }
            }
            return tot * 8 / 1e6 / Math.Max(0.001, sw.Elapsed.TotalSeconds);
        }
    }

    // ------------------------------------------------------------------ Bluetooth (bthprops)
    public static class Bt
    {
        [StructLayout(LayoutKind.Sequential)] struct FindRadioParams { public int Size; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct RadioInfo { public int Size; public long Addr; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)] public string Name; public uint Cod; public ushort LmpSub; public ushort Maker; }
        [StructLayout(LayoutKind.Sequential)] struct SysTime { public short Y, Mo, Dw, D, H, Mi, S, Ms; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DevInfo { public int Size; public long Addr; public uint Cod; public int Connected, Remembered, Authenticated; public SysTime Seen, Used; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)] public string Name; }
        [StructLayout(LayoutKind.Sequential)]
        struct SearchParams { public int Size, Auth, Remembered, Unknown, Connected, Inquiry; public byte Timeout; public IntPtr Radio; }

        [DllImport("bthprops.cpl", SetLastError = true)] static extern IntPtr BluetoothFindFirstRadio(ref FindRadioParams p, out IntPtr radio);
        [DllImport("bthprops.cpl", SetLastError = true)] static extern bool BluetoothFindRadioClose(IntPtr f);
        [DllImport("bthprops.cpl", SetLastError = true)] static extern int BluetoothGetRadioInfo(IntPtr radio, ref RadioInfo info);
        [DllImport("bthprops.cpl", SetLastError = true)] static extern bool BluetoothIsDiscoverable(IntPtr radio);
        [DllImport("bthprops.cpl", SetLastError = true)] static extern bool BluetoothIsConnectable(IntPtr radio);
        [DllImport("bthprops.cpl", SetLastError = true)] static extern IntPtr BluetoothFindFirstDevice(ref SearchParams p, ref DevInfo d);
        [DllImport("bthprops.cpl", SetLastError = true)] static extern bool BluetoothFindNextDevice(IntPtr f, ref DevInfo d);
        [DllImport("bthprops.cpl", SetLastError = true)] static extern bool BluetoothFindDeviceClose(IntPtr f);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        public class Radio { public string Name = "", Addr = "", Maker = "", State = ""; }
        public class Dev { public string Name = "", Addr = "", Kind = ""; public bool Connected, Paired; }

        static string Addr(long a) { var b = BitConverter.GetBytes(a); return string.Join(":", Enumerable.Range(0, 6).Reverse().Select(i => b[i].ToString("X2")).ToArray()); }

        static string Maker(int m)
        {
            switch (m)
            {
                case 2: return "Intel"; case 10: return "Qualcomm (CSR)"; case 13: return "Texas Instruments"; case 15: return "Broadcom"; case 29: return "Qualcomm";
                case 69: return "Qualcomm Atheros"; case 70: return "MediaTek"; case 72: return "Marvell"; case 93: return "Realtek"; case 305: return "Cypress";
                default: return "fabricante n.º " + m;
            }
        }

        static string Kind(uint cod)
        {
            switch ((cod >> 8) & 0x1F)
            {
                case 1: return "Computador"; case 2: return "Telemóvel"; case 3: return "Rede"; case 4: return "Áudio (colunas, auscultadores)";
                case 5: return "Periférico (rato, teclado, comando)"; case 6: return "Imagem (impressora, câmara)"; case 7: return "Relógio / pulseira"; case 8: return "Brinquedo"; case 9: return "Saúde";
                default: return "Outro";
            }
        }

        /// <summary>Rádio Bluetooth ativo, ou null.</summary>
        public static Radio GetRadio()
        {
            var p = new FindRadioParams { Size = Marshal.SizeOf(typeof(FindRadioParams)) };
            IntPtr r;
            var f = BluetoothFindFirstRadio(ref p, out r);
            if (f == IntPtr.Zero) return null;
            try
            {
                var i = new RadioInfo { Size = Marshal.SizeOf(typeof(RadioInfo)) };
                var x = new Radio();
                if (BluetoothGetRadioInfo(r, ref i) == 0) { x.Name = i.Name; x.Addr = Addr(i.Addr); x.Maker = Maker(i.Maker); }
                x.State = BluetoothIsConnectable(r) ? (BluetoothIsDiscoverable(r) ? "Ligado e visível" : "Ligado") : "Ligado, não aceita ligações";
                CloseHandle(r);
                return x;
            }
            finally { BluetoothFindRadioClose(f); }
        }

        /// <summary>Procura dispositivos (mult × 1,28 s) e devolve também os emparelhados.</summary>
        public static List<Dev> Scan(int mult)
        {
            var l = new List<Dev>();
            var p = new SearchParams { Size = Marshal.SizeOf(typeof(SearchParams)), Auth = 1, Remembered = 1, Unknown = 1, Connected = 1, Inquiry = 1, Timeout = (byte)mult };
            var d = new DevInfo { Size = Marshal.SizeOf(typeof(DevInfo)) };
            var f = BluetoothFindFirstDevice(ref p, ref d);
            if (f == IntPtr.Zero) return l;
            try
            {
                do
                {
                    l.Add(new Dev { Name = string.IsNullOrEmpty(d.Name) ? "(sem nome)" : d.Name, Addr = Addr(d.Addr), Kind = Kind(d.Cod), Connected = d.Connected != 0, Paired = d.Remembered != 0 || d.Authenticated != 0 });
                    d = new DevInfo { Size = Marshal.SizeOf(typeof(DevInfo)) };
                } while (BluetoothFindNextDevice(f, ref d));
            }
            finally { BluetoothFindDeviceClose(f); }
            return l;
        }
    }

    // ------------------------------------------------------------------ portas USB (IOCTL dos hubs)
    public class UsbPort
    {
        public string Hub = "", Key = "", Label = "", Name = "";
        public int Num, Speed = -1, Vid, Pid, Comp;
        public bool Connectable = true, TypeC, Usb3, Usb2, SsPlus, Connected, IsHub, Hidden;

        public string Type { get { return TypeC ? "USB-C" + (Usb3 ? " (USB 3)" : "") : !Connectable ? "Interna" : Usb3 ? "USB 3.x" : "USB 2.0"; } }

        public static string SpeedText(int s, bool plus)
        {
            switch (s)
            {
                case 0: return "1,5 Mb/s (USB 1.0)";
                case 1: return "12 Mb/s (USB 1.1)";
                case 2: return "480 Mb/s (USB 2.0)";
                case 3: return plus ? "10 Gb/s ou mais (USB 3.x)" : "5 Gb/s (USB 3.x)";
                default: return "—";
            }
        }
    }

    public static class Usb
    {
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr en, IntPtr hwnd, int flags);
        [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiEnumDeviceInterfaces(IntPtr h, IntPtr di, ref Guid g, int i, ref SpIfData d);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr h, ref SpIfData d, IntPtr det, int size, out int req, ref SpDevInfo di);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceRegistryProperty(IntPtr h, ref SpDevInfo di, int prop, out int type, byte[] buf, int size, out int req);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string p, uint acc, int share, IntPtr sec, int disp, int flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle h, int code, byte[] inb, int ins, byte[] outb, int outs, out int ret, IntPtr ov);
        [StructLayout(LayoutKind.Sequential)] struct SpIfData { public int Size; public Guid Cls; public int Flags; public IntPtr Res; }
        [StructLayout(LayoutKind.Sequential)] struct SpDevInfo { public int Size; public Guid Cls; public int Inst; public IntPtr Res; }

        static readonly Guid HostCtrl = new Guid("3abf6f2d-71c4-462a-8a92-1e6861e6af27");
        const int RootHubName = 0x220408, NodeInfo = 0x220408, ConnInfoEx = 0x220448, ConnName = 0x220414, PortProps = 0x220458, ConnInfoV2 = 0x22045C;
        public static string Error = "";

        static SafeFileHandle Open(string p) { return CreateFile(p, 0x40000000, 2, IntPtr.Zero, 3, 0, IntPtr.Zero); }

        static string Name(SafeFileHandle h, int code, int index)
        {
            var b = new byte[1024];
            int off = 4;
            if (index > 0) { BitConverter.GetBytes(index).CopyTo(b, 0); off = 8; }
            int ret;
            if (!DeviceIoControl(h, code, b, b.Length, b, b.Length, out ret, IntPtr.Zero) || ret <= off) return "";
            var s = Encoding.Unicode.GetString(b, off, Math.Min(ret, b.Length) - off);
            int z = s.IndexOf('\0');
            return z >= 0 ? s.Substring(0, z) : s;
        }

        static string Prop(IntPtr h, ref SpDevInfo di, int prop)
        {
            var b = new byte[1024]; int t, req;
            if (!SetupDiGetDeviceRegistryProperty(h, ref di, prop, out t, b, b.Length, out req)) return "";
            var s = Encoding.Unicode.GetString(b, 0, Math.Min(req, b.Length));
            int z = s.IndexOf('\0');
            return z >= 0 ? s.Substring(0, z) : s;
        }

        /// <summary>Todas as portas dos controladores USB (e dos hubs internos), com o que está ligado.</summary>
        public static List<UsbPort> Read()
        {
            var l = new List<UsbPort>();
            Error = "";
            var g = HostCtrl;
            IntPtr h = SetupDiGetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, 0x12);
            if (h == new IntPtr(-1)) { Error = "Não foi possível listar os controladores USB."; return l; }
            try
            {
                for (int i = 0; i < 32; i++)
                {
                    var d = new SpIfData { Size = Marshal.SizeOf(typeof(SpIfData)) };
                    if (!SetupDiEnumDeviceInterfaces(h, IntPtr.Zero, ref g, i, ref d)) break;
                    var di = new SpDevInfo { Size = Marshal.SizeOf(typeof(SpDevInfo)) };
                    var det = Marshal.AllocHGlobal(2048);
                    try
                    {
                        Marshal.WriteInt32(det, IntPtr.Size == 8 ? 8 : 6);
                        int req;
                        if (!SetupDiGetDeviceInterfaceDetail(h, ref d, det, 2048, out req, ref di)) continue;
                        var path = Marshal.PtrToStringUni(det + 4);
                        var desc = Prop(h, ref di, 0);
                        string label = "Controlador " + (i + 1) + (desc.IndexOf("3.", StringComparison.Ordinal) >= 0 || desc.IndexOf("xHCI", StringComparison.OrdinalIgnoreCase) >= 0 || desc.IndexOf("eXtensible", StringComparison.OrdinalIgnoreCase) >= 0 ? " (USB 3)" : "");
                        using (var hc = Open(path))
                        {
                            if (hc.IsInvalid) { Error = "Sem acesso ao controlador USB (erro " + Marshal.GetLastWin32Error() + ")."; continue; }
                            var root = Name(hc, RootHubName, 0);
                            if (root != "") Hub(@"\\.\" + root, label, l, 0);
                        }
                    }
                    finally { Marshal.FreeHGlobal(det); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(h); }
            return l;
        }

        static void Hub(string path, string label, List<UsbPort> l, int depth)
        {
            if (depth > 4) return;
            using (var h = Open(path))
            {
                if (h.IsInvalid) return;
                var ni = new byte[76]; int ret;
                if (!DeviceIoControl(h, NodeInfo, ni, ni.Length, ni, ni.Length, out ret, IntPtr.Zero)) return;
                int n = ni[6];
                var ports = new List<UsbPort>();
                for (int p = 1; p <= n; p++)
                {
                    var u = new UsbPort { Hub = label, Num = p, Key = path + "#" + p };
                    var c = new byte[512];
                    BitConverter.GetBytes(p).CopyTo(c, 0);
                    if (DeviceIoControl(h, ConnInfoEx, c, c.Length, c, c.Length, out ret, IntPtr.Zero))
                    {
                        u.Connected = BitConverter.ToInt32(c, 31) == 1;
                        if (u.Connected) { u.Speed = c[23]; u.IsHub = c[24] != 0; u.Vid = BitConverter.ToUInt16(c, 12); u.Pid = BitConverter.ToUInt16(c, 14); }
                    }
                    var v = new byte[16];
                    BitConverter.GetBytes(p).CopyTo(v, 0); BitConverter.GetBytes(16).CopyTo(v, 4); BitConverter.GetBytes(7).CopyTo(v, 8);
                    if (DeviceIoControl(h, ConnInfoV2, v, 16, v, 16, out ret, IntPtr.Zero))
                    {
                        int pr = BitConverter.ToInt32(v, 8), fl = BitConverter.ToInt32(v, 12);
                        u.Usb3 = (pr & 4) != 0; u.Usb2 = (pr & 3) != 0;
                        if (u.Connected && (fl & 1) != 0) u.Speed = 3;
                        if (u.Connected && (fl & 4) != 0) u.SsPlus = true;
                    }
                    else u.Usb2 = true;
                    var q = new byte[512];
                    BitConverter.GetBytes(p).CopyTo(q, 0);
                    if (DeviceIoControl(h, PortProps, q, q.Length, q, q.Length, out ret, IntPtr.Zero))
                    {
                        int pp = BitConverter.ToInt32(q, 8);
                        u.Connectable = (pp & 1) != 0; u.TypeC = (pp & 8) != 0; u.Comp = BitConverter.ToUInt16(q, 14);
                    }
                    if (u.Connected && u.IsHub && !u.Connectable)
                    {
                        var hn = Name(h, ConnName, p);
                        if (hn != "") Hub(@"\\.\" + hn, label + " › hub interno", l, depth + 1);
                    }
                    ports.Add(u);
                }
                // a parte USB 2 e a parte USB 3 da mesma porta física aparecem como duas portas: juntar
                foreach (var u in ports)
                {
                    if (u.Hidden || u.Comp <= 0) continue;
                    var o = ports.FirstOrDefault(x => x != u && !x.Hidden && x.Num == u.Comp);
                    if (o == null) continue;
                    var keep = u.Usb2 || !o.Usb2 ? u : o;
                    var drop = keep == u ? o : u;
                    keep.Usb3 |= drop.Usb3; keep.TypeC |= drop.TypeC; keep.Connectable |= drop.Connectable;
                    if (drop.Connected && (!keep.Connected || drop.Speed > keep.Speed)) { keep.Connected = true; keep.Speed = drop.Speed; keep.SsPlus = drop.SsPlus; keep.IsHub = drop.IsHub; keep.Vid = drop.Vid; keep.Pid = drop.Pid; }
                    keep.Label = Math.Min(keep.Num, drop.Num) + "/" + Math.Max(keep.Num, drop.Num);
                    drop.Hidden = true;
                }
                foreach (var u in ports) if (u.Label == "") u.Label = u.Num.ToString();
                l.AddRange(ports);
            }
        }

        // nomes dos dispositivos (WMI), por VID/PID
        static Dictionary<string, string> names = new Dictionary<string, string>();
        static DateTime namesAt = DateTime.MinValue;
        static readonly string[] Generic = { "composite", "composto", "input device", "entrada usb", "dispositivo de entrada", "root hub", "hub usb", "usb hub", "generic usb", "mass storage", "armazenamento em massa", "hid-compliant vendor", "compatível com hid definido" };

        public static string DevName(int vid, int pid, bool refresh)
        {
            var k = "VID_" + vid.ToString("X4") + "&PID_" + pid.ToString("X4");
            string n;
            lock (names) if (names.TryGetValue(k, out n)) return n;
            if (refresh && (DateTime.Now - namesAt).TotalSeconds > 5) { LoadNames(); lock (names) if (names.TryGetValue(k, out n)) return n; }
            return "Dispositivo " + vid.ToString("X4") + ":" + pid.ToString("X4");
        }

        static void LoadNames()
        {
            namesAt = DateTime.Now;
            var all = new Dictionary<string, List<string>>();
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name,DeviceID FROM Win32_PnPEntity WHERE DeviceID LIKE '%VID[_]%'"))
                    foreach (ManagementObject o in s.Get())
                    {
                        var id = ("" + o["DeviceID"]).ToUpperInvariant(); var nm = "" + o["Name"];
                        int i = id.IndexOf("VID_", StringComparison.Ordinal);
                        if (i < 0 || id.Length < i + 17 || nm == "") continue;
                        var k = id.Substring(i, 17);
                        if (!all.ContainsKey(k)) all[k] = new List<string>();
                        all[k].Add(nm);
                    }
            }
            catch { }
            lock (names)
                foreach (var kv in all)
                {
                    var best = kv.Value.FirstOrDefault(x => !Generic.Any(g => x.ToLowerInvariant().Contains(g))) ?? kv.Value[0];
                    names[kv.Key] = best;
                }
        }
    }

    // ------------------------------------------------------------------ monitores e brilho (WMI)
    public static class Monitors
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string dev, int mode, ref DevMode dm);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DevMode
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            public short SpecVersion, DriverVersion, Size, DriverExtra; public int Fields, PosX, PosY, Orientation, FixedOutput;
            public short Color, Duplex, YRes, TTOption, Collate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName;
            public short LogPixels; public int Bits, Width, Height, Flags, Freq, IcmMethod, IcmIntent, MediaType, Dither, Res1, Res2, PanW, PanH;
        }

        public static string Conn(long t)
        {
            switch (t)
            {
                case 0: return "VGA"; case 4: return "DVI"; case 5: return "HDMI"; case 6: return "LVDS (interno)"; case 10: return "DisplayPort";
                case 11: return "DisplayPort interno (eDP)"; case 15: return "Miracast (sem fios)"; case 16: return "Indireta (USB ou dock)";
                case 0x80000000: return "Interno (ecrã do portátil)"; default: return "Outra (" + t + ")";
            }
        }

        static string Str(object o)
        {
            var a = o as ushort[];
            if (a == null) return "";
            return new string(a.TakeWhile(c => c != 0).Select(c => (char)c).ToArray()).Trim();
        }

        /// <summary>Monitores ligados (nome, ligação, tamanho, ano) e ecrãs do Windows (resolução e frequência).</summary>
        public static List<string[]> Rows(out List<string> conns, out string summary)
        {
            var l = new List<string[]>();
            conns = new List<string>();
            var con = new Dictionary<string, long>(); var size = new Dictionary<string, string>();
            try
            {
                var sc = new ManagementScope(@"\\.\root\wmi");
                using (var s = new ManagementObjectSearcher(sc, new ObjectQuery("SELECT InstanceName,VideoOutputTechnology FROM WmiMonitorConnectionParams")))
                    foreach (ManagementObject o in s.Get()) con["" + o["InstanceName"]] = Convert.ToInt64(o["VideoOutputTechnology"]);
                using (var s = new ManagementObjectSearcher(sc, new ObjectQuery("SELECT InstanceName,MaxHorizontalImageSize,MaxVerticalImageSize FROM WmiMonitorBasicDisplayParams")))
                    foreach (ManagementObject o in s.Get())
                    {
                        double w = Convert.ToDouble(o["MaxHorizontalImageSize"]), hh = Convert.ToDouble(o["MaxVerticalImageSize"]);
                        if (w > 0 && hh > 0) size["" + o["InstanceName"]] = (Math.Sqrt(w * w + hh * hh) / 2.54).ToString("0.#", App.Pt) + "\"";
                    }
                using (var s = new ManagementObjectSearcher(sc, new ObjectQuery("SELECT InstanceName,UserFriendlyName,ManufacturerName,YearOfManufacture,Active FROM WmiMonitorID")))
                    foreach (ManagementObject o in s.Get())
                    {
                        var id = "" + o["InstanceName"];
                        var nm = Str(o["UserFriendlyName"]); if (nm == "") nm = Str(o["ManufacturerName"]); if (nm == "") nm = "Monitor";
                        long t; string c = con.TryGetValue(id, out t) ? Conn(t) : "—";
                        if (c != "—") conns.Add(c);
                        string sz; size.TryGetValue(id, out sz);
                        l.Add(new[] { nm, c, sz ?? "—", "" + o["YearOfManufacture"] });
                    }
            }
            catch (Exception e) { l.Add(new[] { "Monitores", "não foi possível ler (" + e.Message + ")", "", "" }); }
            var sm = new List<string>();
            foreach (var s in System.Windows.Forms.Screen.AllScreens)
            {
                var dm = new DevMode { Size = (short)Marshal.SizeOf(typeof(DevMode)) };
                string hz = "";
                if (EnumDisplaySettings(s.DeviceName, -1, ref dm))
                {
                    int max = dm.Freq;
                    var m = new DevMode { Size = dm.Size };
                    for (int i = 0; i < 400 && EnumDisplaySettings(s.DeviceName, i, ref m); i++) if (m.Width == dm.Width && m.Height == dm.Height && m.Freq > max) max = m.Freq;
                    hz = dm.Width + "×" + dm.Height + " a " + dm.Freq + " Hz" + (max > dm.Freq ? " (suporta " + max + " Hz)" : "");
                    sm.Add(dm.Width + "×" + dm.Height + " " + dm.Freq + " Hz");
                }
                l.Add(new[] { "Ecrã do Windows " + s.DeviceName.Replace(@"\\.\DISPLAY", "") + (s.Primary ? " (principal)" : ""), "", "", hz });
            }
            summary = sm.Count + " ecrã(s): " + string.Join(", ", sm.ToArray());
            return l;
        }

        public static int Brightness()
        {
            try
            {
                using (var s = new ManagementObjectSearcher(new ManagementScope(@"\\.\root\wmi"), new ObjectQuery("SELECT CurrentBrightness FROM WmiMonitorBrightness")))
                    foreach (ManagementObject o in s.Get()) return Convert.ToInt32(o["CurrentBrightness"]);
            }
            catch { }
            return -1;
        }

        public static void SetBrightness(int v)
        {
            using (var s = new ManagementObjectSearcher(new ManagementScope(@"\\.\root\wmi"), new ObjectQuery("SELECT * FROM WmiMonitorBrightnessMethods")))
                foreach (ManagementObject o in s.Get()) o.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)v });
        }
    }

    // ------------------------------------------------------------------ inventário (impressões digitais, leitor ótico, leitor de cartões, ...)
    public static class Inventory
    {
        static readonly string[] BtSkip = { "enumera", "rfcomm", "perfil", "profile", "serviço", "service", "protoc", "transport", "device (", "dispositivo (", "avrcp", "gatt", "atributo", "attribute", "le generic", "hands-free", "mãos livres" };
        /// <summary>Nomes por classe: Biometric, CDROM, Card, Camera, Bluetooth, Touch.</summary>
        public static Dictionary<string, List<string>> Load()
        {
            var d = new Dictionary<string, List<string>>();
            Action<string, string> add = (k, n) => { if (!d.ContainsKey(k)) d[k] = new List<string>(); if (!d[k].Contains(n)) d[k].Add(n); };
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name,PNPClass FROM Win32_PnPEntity WHERE PNPClass='Biometric' OR PNPClass='CDROM' OR PNPClass='SDHost' OR PNPClass='MTD' OR PNPClass='SmartCardReader' OR PNPClass='Camera' OR PNPClass='Image' OR PNPClass='Bluetooth' OR PNPClass='HIDClass'"))
                    foreach (ManagementObject o in s.Get())
                    {
                        string c = "" + o["PNPClass"], n = "" + o["Name"];
                        if (n == "") continue;
                        var nl = n.ToLowerInvariant();
                        if (c == "Biometric") add("Biometric", n);
                        else if (c == "CDROM") add("CDROM", n);
                        else if (c == "SDHost" || c == "MTD" || nl.Contains("card reader") || nl.Contains("leitor de cart")) add("Card", n);
                        else if (c == "SmartCardReader") add("SmartCard", n);
                        else if (c == "Camera" || (c == "Image" && (nl.Contains("cam") || nl.Contains("webcam")))) add("Camera", n);
                        else if (c == "Bluetooth" && !BtSkip.Any(nl.Contains)) add("Bluetooth", n);
                        else if (c == "HIDClass" && (nl.Contains("touch screen") || nl.Contains("ecrã tátil") || nl.Contains("ecrã táctil"))) add("Touch", n);
                    }
            }
            catch { }
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Model FROM Win32_DiskDrive WHERE MediaType LIKE '%Removable%' OR InterfaceType='USB'"))
                    foreach (ManagementObject o in s.Get()) { var m = "" + o["Model"]; if (m.ToLowerInvariant().Contains("sd") || m.ToLowerInvariant().Contains("card") || m.ToLowerInvariant().Contains("reader")) add("Card", m); }
            }
            catch { }
            List<string> bl;
            if (d.TryGetValue("Bluetooth", out bl))   // o adaptador primeiro; depois os dispositivos emparelhados
                d["Bluetooth"] = bl.OrderBy(x => { var l = x.ToLowerInvariant(); return l.Contains("adapt") || l.Contains("dongle") || l.Contains("radio") || l.Contains("rádio") || l.Contains("wireless bluetooth") || l.Contains("bluetooth(r)") ? 0 : l.Contains("bluetooth") ? 1 : 2; }).ToList();
            return d;
        }
    }
}
