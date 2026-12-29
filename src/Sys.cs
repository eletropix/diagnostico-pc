using System;using System.Collections.Generic;using System.Diagnostics;using System.Globalization;using System.IO;using System.Linq;using System.Management;using System.Reflection;using System.Runtime.InteropServices;using System.Text;using System.Threading;
namespace HardTest{
public static class App{
  public const string Name="Diagnóstico PC",Version="1.0";
  /// <summary>Nome antigo (até à mudança para "Diagnóstico PC"): as pastas com esse nome passam para o novo na primeira abertura.</summary>
  public const string OldName="EletroPix HW Test";
  static int bat=-1;
  /// <summary>O equipamento tem bateria (portátil, tablet)? Num PC fixo a página e a etapa da bateria ficam escondidas.</summary>
  public static bool HasBattery(){if(bat<0){bool r;try{if(Wmi.C("Win32_Battery").Count>0)r=true;else{var s=System.Windows.Forms.SystemInformation.PowerStatus.BatteryChargeStatus;r=(s&System.Windows.Forms.BatteryChargeStatus.NoSystemBattery)==0&&s!=System.Windows.Forms.BatteryChargeStatus.Unknown;}}catch{r=true;}bat=r?1:0;}return bat==1;}
  /// <summary>Pasta "base\Name"; se só existir a do nome antigo, muda-lhe o nome (se estiver em uso, continua a usar a antiga).</summary>
  public static string Folder(string b,string name,string old){var n=Path.Combine(b,name);var o=Path.Combine(b,old);if(!Directory.Exists(n)&&Directory.Exists(o)){try{Directory.Move(o,n);}catch{}if(!Directory.Exists(n))return o;}return n;}
  /* autoteste: HT_DEMO=F injeta erros para confirmar que sao detetados */
  public static readonly string Dev=""+Environment.GetEnvironmentVariable("HT_DEMO");public static readonly bool Inject=Dev.Contains("F");
  public static readonly CultureInfo Pt=new CultureInfo("pt-PT");
  /* desenvolvimento: HT_DATA=pasta isola dados e relatórios (testes com a aplicação já aberta) */
  public static readonly string DevData=""+Environment.GetEnvironmentVariable("HT_DATA");
  public static string Data{get{if(DevData!="")return Path.Combine(DevData,"sistema");return Portable.On?Path.Combine(Portable.Root,"sistema"):Folder(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Name,OldName);}}
  public static string Docs{get{var d=DevData!=""?Path.Combine(DevData,"docs"):Portable.On?Portable.Root:Folder(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),Name,OldName);Directory.CreateDirectory(d);return d;}}
  static int adm=-1;public static bool IsAdmin(){if(adm<0)try{adm=new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent()).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator)?1:0;}catch{adm=0;}return adm==1;}
  /// <summary>Reabre a aplicação como administrador (pedido do UAC). Devolve false se o utilizador recusar.</summary>
  public static bool Elevate(string args){try{Process.Start(new ProcessStartInfo(System.Windows.Forms.Application.ExecutablePath,args){UseShellExecute=true,Verb="runas"});Log.Add("INFO","App","A reabrir como administrador");return true;}catch(System.ComponentModel.Win32Exception e){Log.Add("AVISO","App",e.NativeErrorCode==1223?"O pedido de administrador foi recusado: continua sem administrador.":"Não foi possível reabrir como administrador: "+e.Message);return false;}}
  public static void Open(string p){try{Process.Start(new ProcessStartInfo(p){UseShellExecute=true});}catch(Exception e){Log.Add("AVISO","App","Não foi possível abrir "+p+": "+e.Message);}}
}
public class LogLine{public DateTime T;public string Lvl,Src,Msg;}
public static class Log{
  static readonly List<LogLine> L=new List<LogLine>();public static int Ver;static string file;
  public static void Init(){try{var d=Path.Combine(App.Data,"logs");Directory.CreateDirectory(d);file=Path.Combine(d,DateTime.Now.ToString("yyyy-MM-dd")+".log");}catch{}}
  public static void Add(string lvl,string src,string msg){lock(L){var l=new LogLine{T=DateTime.Now,Lvl=lvl,Src=src,Msg=msg};L.Add(l);if(L.Count>5000)L.RemoveAt(0);Ver++;
    if(file!=null)try{File.AppendAllText(file,string.Format("{0:yyyy-MM-dd HH:mm:ss}\t{1}\t{2}\t{3}\r\n",l.T,lvl,src,msg),Encoding.UTF8);}catch{}}}
  public static LogLine[] All(){lock(L)return L.ToArray();}
  public static LogLine Last(){lock(L)return L.Count==0?null:L[L.Count-1];}
}
/// <summary>Dados da empresa que usa a aplicação (Definições > Empresa): aparecem no cabeçalho dos relatórios. Sem eles, o relatório sai só com o nome da aplicação.</summary>
public static class Company{
  public static string Name{get{return Settings.Get("emp.nome").Trim();}}
  public static string Contact{get{return Settings.Get("emp.contacto").Trim();}}
  public static string LogoFile{get{return Path.Combine(App.Data,"logotipo.png");}}
  public static byte[] Logo(){try{return File.Exists(LogoFile)?File.ReadAllBytes(LogoFile):null;}catch{return null;}}
  /// <summary>Copia a imagem escolhida para a pasta da aplicação, em PNG, com no máximo 480 × 200 píxeis.</summary>
  public static void SetLogo(string src){using(var im=System.Drawing.Image.FromFile(src)){double k=Math.Min(1.0,Math.Min(480.0/im.Width,200.0/im.Height));int w=Math.Max(1,(int)(im.Width*k)),h=Math.Max(1,(int)(im.Height*k));using(var b=new System.Drawing.Bitmap(w,h))using(var g=System.Drawing.Graphics.FromImage(b)){g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;g.DrawImage(im,0,0,w,h);Directory.CreateDirectory(App.Data);b.Save(LogoFile,System.Drawing.Imaging.ImageFormat.Png);}}}
  public static void ClearLogo(){try{if(File.Exists(LogoFile))File.Delete(LogoFile);}catch{}}
  static string H(string s){return System.Net.WebUtility.HtmlEncode(s??"");}
  /// <summary>Logótipo para o cabeçalho escuro dos relatórios (num fundo claro, para se ver qualquer logótipo).</summary>
  public static string Img(){var l=Logo();return l==null?"":"<img class=\"lg\" alt=\""+H(Name)+"\" src=\"data:image/png;base64,"+Convert.ToBase64String(l)+"\">";}
  /// <summary>Nome da empresa antes do subtítulo ("Loja X · ").</summary>
  public static string Pre(){return Name==""?"":"<b class=\"co\">"+H(Name)+"</b> · ";}
  /// <summary>Contacto, por baixo da data, à direita.</summary>
  public static string Right(){return Contact==""?"":"<br>"+H(Contact);}
  public const string Css=".hd img.lg{background:#fff;border-radius:8px;padding:5px 8px;max-height:64px;max-width:230px}.hd .co{color:#eef2f5;font-weight:600}";
}
public static class Settings{
  static readonly Dictionary<string,string> D=new Dictionary<string,string>();static string F{get{return Path.Combine(App.Data,"definicoes.txt");}}
  public static void Load(){try{Directory.CreateDirectory(App.Data);if(File.Exists(F))foreach(var l in File.ReadAllLines(F)){int i=l.IndexOf('=');if(i>0)D[l.Substring(0,i)]=l.Substring(i+1).Replace("\\n","\n");}}catch{}}
  public static string Get(string k,string d=""){string v;lock(D)return D.TryGetValue(k,out v)?v:d;}
  public static int Int(string k,int d){int v;return int.TryParse(Get(k),out v)?v:d;}
  public static void Set(string k,string v){lock(D){D[k]=v;try{File.WriteAllLines(F,D.Select(x=>x.Key+"="+x.Value.Replace("\r","").Replace("\n","\\n")).ToArray());}catch{}}}
}
public static class Embedded{
  static readonly Dictionary<string,Assembly> C=new Dictionary<string,Assembly>(StringComparer.OrdinalIgnoreCase);
  public static byte[] Bytes(string n){using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream(n)){if(s==null)return null;var b=new byte[s.Length];int o=0,r;while(o<b.Length&&(r=s.Read(b,o,b.Length-o))>0)o+=r;return b;}}
  public static void Hook(){AppDomain.CurrentDomain.AssemblyResolve+=(o,a)=>{var n=new AssemblyName(a.Name).Name;lock(C){Assembly x;if(C.TryGetValue(n,out x))return x;var b=Bytes(n+".dll");if(b==null)return null;return C[n]=Assembly.Load(b);}};}
  [DllImport("kernel32",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr LoadLibrary(string f);
  public static string NativeError;
  public static bool Native(){try{var d=Path.Combine(App.Data,"bin");Directory.CreateDirectory(d);var f=Path.Combine(d,"pixcore-"+App.Version+".dll");var b=Bytes("pixcore.dll");
      bool same=false;try{same=File.Exists(f)&&File.ReadAllBytes(f).SequenceEqual(b);}catch{}
      if(!same)File.WriteAllBytes(f,b);
      if(LoadLibrary(f)==IntPtr.Zero){NativeError="erro "+Marshal.GetLastWin32Error();return false;}
      Core.File=f;Core.Bind(f);return true;}catch(Exception e){NativeError=e.Message;return false;}}
}
[StructLayout(LayoutKind.Sequential)]public struct Rec{public ulong idx,exp,got,again;}
public static unsafe class Core{
  public static string File;
  [DllImport("kernel32",CharSet=CharSet.Unicode)]static extern IntPtr GetModuleHandle(string n);
  [DllImport("kernel32",CharSet=CharSet.Ansi)]static extern IntPtr GetProcAddress(IntPtr h,string n);
  [UnmanagedFunctionPointer(CallingConvention.Cdecl)]public delegate int DIsa();
  [UnmanagedFunctionPointer(CallingConvention.Cdecl)]public delegate ulong DCpu(int mode,int isa,ulong it,IntPtr buf);
  [UnmanagedFunctionPointer(CallingConvention.Cdecl)]public delegate ulong DRef(int mode,int isa);
  [UnmanagedFunctionPointer(CallingConvention.Cdecl)]public delegate ulong DIt(int mode);
  [UnmanagedFunctionPointer(CallingConvention.Cdecl)]public delegate void DFill(IntPtr p,ulong n,int t,ulong s,ulong b,ulong inv);
  [UnmanagedFunctionPointer(CallingConvention.Cdecl)]public delegate ulong DCheck(IntPtr p,ulong n,int t,ulong s,ulong b,ulong inv,int wr,int down,[Out]Rec[] r,ulong max);
  public static DIsa Isa;public static DCpu Cpu;public static DRef Ref;public static DIt Iters;public static DFill Fill;public static DCheck Check;
  static T G<T>(IntPtr h,string n)where T:class{return Marshal.GetDelegateForFunctionPointer(GetProcAddress(h,n),typeof(T)) as T;}
  public static void Bind(string f){var h=GetModuleHandle(f);Isa=G<DIsa>(h,"px_isa");Cpu=G<DCpu>(h,"px_cpu");Ref=G<DRef>(h,"px_ref");Iters=G<DIt>(h,"px_iters");Fill=G<DFill>(h,"px_fill");Check=G<DCheck>(h,"px_check");}
  public static bool Ok{get{return Check!=null;}}
}
public static class W32{
  [DllImport("kernel32")]public static extern IntPtr GetCurrentThread();
  [DllImport("kernel32")]public static extern UIntPtr SetThreadAffinityMask(IntPtr t,UIntPtr m);
  [DllImport("kernel32",SetLastError=true)]public static extern IntPtr VirtualAlloc(IntPtr a,UIntPtr s,uint t,uint p);
  [DllImport("kernel32")]public static extern bool VirtualFree(IntPtr a,UIntPtr s,uint t);
  [DllImport("kernel32")]public static extern bool VirtualLock(IntPtr a,UIntPtr s);
  [DllImport("kernel32")]public static extern bool SetProcessWorkingSetSize(IntPtr p,IntPtr a,IntPtr b);
  [DllImport("kernel32")]public static extern uint SetThreadExecutionState(uint f);
  [StructLayout(LayoutKind.Sequential)]public class MemStat{public uint len=64,load;public ulong total,avail,tp,ap,tv,av,ae;}
  [DllImport("kernel32")]public static extern bool GlobalMemoryStatusEx([In,Out]MemStat m);
  [DllImport("kernel32")]public static extern bool GetSystemTimes(out long i,out long k,out long u);
  [StructLayout(LayoutKind.Sequential)]public struct Power{public byte ac,flag,pct,save;public int life,full;}
  [DllImport("kernel32")]public static extern bool GetSystemPowerStatus(out Power p);
  [DllImport("kernel32",CharSet=CharSet.Unicode,SetLastError=true)]public static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string n,uint a,uint s,IntPtr sec,uint c,uint f,IntPtr t);
  [DllImport("kernel32",SetLastError=true)]public static extern bool ReadFile(Microsoft.Win32.SafeHandles.SafeFileHandle h,IntPtr b,int n,out int r,IntPtr o);
  [DllImport("kernel32",SetLastError=true)]public static extern bool WriteFile(Microsoft.Win32.SafeHandles.SafeFileHandle h,IntPtr b,int n,out int r,IntPtr o);
  [DllImport("kernel32",SetLastError=true)]public static extern bool SetFilePointerEx(Microsoft.Win32.SafeHandles.SafeFileHandle h,long d,out long n,uint m);
  [DllImport("kernel32",SetLastError=true)]public static extern bool FlushFileBuffers(Microsoft.Win32.SafeHandles.SafeFileHandle h);
  [DllImport("kernel32",SetLastError=true)]public static extern bool DeviceIoControl(Microsoft.Win32.SafeHandles.SafeFileHandle h,uint c,IntPtr i,int il,out long o,int ol,out int r,IntPtr ov);
  public static IntPtr Alloc(long n){return VirtualAlloc(IntPtr.Zero,(UIntPtr)(ulong)n,0x3000,4);}
  public static void Free(IntPtr p){if(p!=IntPtr.Zero)VirtualFree(p,UIntPtr.Zero,0x8000);}
  public static MemStat Mem(){var m=new MemStat();GlobalMemoryStatusEx(m);return m;}
}
public static class Wmi{
  public static List<Dictionary<string,object>> Q(string scope,string q){var r=new List<Dictionary<string,object>>();
    try{using(var s=new ManagementObjectSearcher(new ManagementScope(scope),new ObjectQuery(q),new System.Management.EnumerationOptions{Timeout=TimeSpan.FromSeconds(20),ReturnImmediately=true}))using(var c=s.Get())foreach(ManagementObject o in c)using(o)r.Add(D(o));}catch{}
    return r;}
  public static Dictionary<string,object> D(ManagementBaseObject o){var d=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);foreach(PropertyData p in o.Properties)d[p.Name]=p.Value;return d;}
  public static List<Dictionary<string,object>> C(string cls,string cols="*",string where=""){return Q(@"root\cimv2","SELECT "+cols+" FROM "+cls+(where==""?"":" WHERE "+where));}
  public static string S(this Dictionary<string,object> d,string k){object v;return d.TryGetValue(k,out v)&&v!=null?v.ToString().Trim():"";}
  public static double N(this Dictionary<string,object> d,string k){object v;double r;if(!d.TryGetValue(k,out v)||v==null)return double.NaN;try{r=Convert.ToDouble(v,CultureInfo.InvariantCulture);return r;}catch{return double.NaN;}}
}
public static class Fmt{
  public static string Bytes(double b){if(double.IsNaN(b))return "—";string[] u={"B","KB","MB","GB","TB"};int i=0;while(b>=1024&&i<4){b/=1024;i++;}return b.ToString(i<2?"0":b<100?"0.##":"0",App.Pt)+" "+u[i];}
  public static string DiskBytes(double b){if(double.IsNaN(b))return "—";return b>=1e12?(b/1e12).ToString("0.##",App.Pt)+" TB":(b/1e9).ToString("0",App.Pt)+" GB";}
  public static string N(double v,string f,string u){return double.IsNaN(v)?"—":v.ToString(f,App.Pt)+u;}
  public static string Time(TimeSpan t){return ((int)t.TotalHours>0?((int)t.TotalHours).ToString("00")+":":"")+t.Minutes.ToString("00")+":"+t.Seconds.ToString("00");}
}
public static class SysInfo{
  public static List<string[]> Rows=new List<string[]>();public static volatile int Ver;
  public static string Get(string k){lock(Rows){var r=Rows.FirstOrDefault(x=>x[0]==k);return r==null?"":r[1];}}
  static void A(string k,string v){if(!string.IsNullOrWhiteSpace(v)){lock(Rows)Rows.Add(new[]{k,v});Ver++;}}
  static string MemType(int t){switch(t){case 20:return "DDR";case 21:return "DDR2";case 24:return "DDR3";case 26:return "DDR4";case 30:return "LPDDR4";case 34:return "DDR5";case 35:return "LPDDR5";default:return "";}}
  public static List<string[]> Slots=new List<string[]>();
  public static void Load(){
    foreach(var c in Wmi.C("Win32_ComputerSystem")){A("Equipamento",(c.S("Manufacturer")+" "+c.S("Model")).Trim());}
    foreach(var c in Wmi.C("Win32_BIOS")){A("N.º de série",c.S("SerialNumber"));A("BIOS",(c.S("Manufacturer")+" "+c.S("SMBIOSBIOSVersion")+" "+WDate(c.S("ReleaseDate"))).Trim());}
    foreach(var c in Wmi.C("Win32_BaseBoard"))A("Motherboard",(c.S("Manufacturer")+" "+c.S("Product")+" "+c.S("Version")).Trim());
    foreach(var c in Wmi.C("Win32_Processor","Name,NumberOfCores,NumberOfLogicalProcessors,SocketDesignation"))A("Processador",c.S("Name")+" ("+c.S("NumberOfCores")+" núcleos / "+c.S("NumberOfLogicalProcessors")+" threads)");
    var m=W32.Mem();A("Memória",Fmt.Bytes(m.total)+" utilizáveis pelo Windows");
    foreach(var c in Wmi.C("Win32_PhysicalMemory")){var s=new[]{(c.S("DeviceLocator")+" "+c.S("BankLabel")).Trim(),Fmt.Bytes(c.N("Capacity")),MemType((int)(double.IsNaN(c.N("SMBIOSMemoryType"))?0:c.N("SMBIOSMemoryType"))),c.S("ConfiguredClockSpeed")+" MT/s",c.S("Manufacturer"),c.S("PartNumber")};lock(Slots)Slots.Add(s);A("Módulo RAM",string.Join("  ",new[]{s[0],s[1],s[2],s[3],s[4],s[5]}));}
    var mx=MixedRam();if(mx!="")A("Aviso RAM",mx);
    foreach(var c in Wmi.C("Win32_VideoController","Name,DriverVersion,DriverDate"))A("Placa gráfica",c.S("Name")+"  (driver "+c.S("DriverVersion")+", "+WDate(c.S("DriverDate"))+")");
    {int rd=0;foreach(var c in Wmi.C("Win32_DiskDrive")){double sz=c.N("Size");if(double.IsNaN(sz)||sz<=0){rd++;continue;}A("Disco",c.S("Model")+"  "+Fmt.DiskBytes(sz)+"  "+c.S("InterfaceType"));}   // ranhuras vazias do leitor de cartões: uma linha só
      if(rd>0)A("Leitor de cartões",rd+" ranhura(s) sem cartão");}
    foreach(var c in Wmi.C("Win32_OperatingSystem")){A("Windows",c.S("Caption")+" ("+c.S("Version")+")");A("Instalado em",WDate(c.S("InstallDate")));A("Ligado desde",WDate(c.S("LastBootUpTime"),true));}
  }
  /// <summary>Módulos de RAM diferentes (capacidade, velocidade ou referência): não é avaria, mas explica instabilidade e dual channel desligado.</summary>
  public static string MixedRam(){List<string[]> s;lock(Slots)s=Slots.ToList();if(s.Count<2)return "";var d=new List<string>();if(s.Select(x=>x[1]).Distinct().Count()>1)d.Add("capacidades diferentes ("+string.Join(" + ",s.Select(x=>x[1]).ToArray())+")");if(s.Select(x=>x[3]).Distinct().Count()>1)d.Add("velocidades diferentes");if(s.Select(x=>x[5].Trim()).Distinct().Count()>1)d.Add("referências diferentes");return d.Count==0?"":"Módulos mistos: "+string.Join(", ",d.ToArray())+". Pode desligar o dual channel ou causar instabilidade.";}
  public static string WDate(string s,bool h=false){try{return s==""?"":ManagementDateTimeConverter.ToDateTime(s).ToString(h?"dd/MM/yyyy HH:mm":"dd/MM/yyyy");}catch{return "";}}
}
}
