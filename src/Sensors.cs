using System;using System.Collections.Generic;using System.IO;using System.Linq;using System.Text;using System.Threading;using System.Runtime.CompilerServices;
using LibreHardwareMonitor.Hardware;
namespace HardTest{
public class SRow{public string Hw,Name,Unit,Type,HwType;public double V,Min,Max;}
public class Snap{public DateTime T;public double CpuEff=double.NaN,CpuLim=double.NaN,CpuT=double.NaN,CpuL=double.NaN,CpuP=double.NaN,CpuC=double.NaN,GpuT=double.NaN,GpuHot=double.NaN,GpuL=double.NaN,GpuP=double.NaN,GpuC=double.NaN,GpuMem=double.NaN,GpuFan=double.NaN,Ram=double.NaN,Bat=double.NaN,BatW=double.NaN,DiskT=double.NaN;public bool Ac=true;public List<SRow> Rows=new List<SRow>();}
public static class Sensors{
  public static volatile Snap Now=new Snap();public static volatile string Status="A iniciar os sensores…";public static string GpuHint="";
  public static event Action<Snap> Tick;static volatile bool stop;static Thread th;public static volatile bool LhmOk,PawnIo=true;
  static readonly Dictionary<string,double[]> mm=new Dictionary<string,double[]>();
  public static void ResetMinMax(){lock(mm)mm.Clear();}
  public static void Start(){OemSensors.Start();th=new Thread(Loop){IsBackground=true,Name="sensores"};th.Start();}
  public static void Stop(){stop=true;try{th.Join(3000);}catch{}}
  static void Loop(){
    LhmReader rd=null;try{if((""+Environment.GetEnvironmentVariable("HT_DEMO")).Contains("L"))throw new Exception("desligado");rd=Mk();LhmOk=true;PawnIo=rd.Pawn();Status=PawnIo?"Sensores ativos":"Sem PawnIO: faltam temperaturas do CPU e tensões da placa";}catch(Exception e){Status="Biblioteca de sensores indisponível";Log.Add("AVISO","Sensores",Status+": "+(e.InnerException??e).Message);}
    if(LhmOk&&!PawnIo)Log.Add("AVISO","Sensores","O driver PawnIO não está instalado. Sem ele não há temperatura do CPU nem tensões da motherboard.");
    long pi=0,pk=0,pu=0;int n=0,fails=0;
    while(!stop){var t0=Environment.TickCount;var s=new Snap{T=DateTime.Now};
      if(rd!=null)try{Rd(rd,s,n%30==0);fails=0;}catch(Exception e){if(++fails==1)Log.Add("AVISO","Sensores","Leitura falhou: "+e.Message);if(fails>10){rd=null;LhmOk=false;Status="Sensores desligados após erros repetidos";}}
      try{long i,k,u;if(W32.GetSystemTimes(out i,out k,out u)){long tot=(k-pk)+(u-pu);if(pk!=0&&tot>0)s.CpuL=Math.Max(0,Math.Min(100,100.0*(tot-(i-pi))/tot));pi=i;pk=k;pu=u;}
        double ef,lm;CpuPerf.Sample(out ef,out lm);s.CpuEff=ef;s.CpuLim=lm;if(double.IsNaN(s.CpuC))s.CpuC=ef;var m=W32.Mem();if(m.total>0)s.Ram=100.0*(m.total-m.avail)/m.total;W32.Power p;if(W32.GetSystemPowerStatus(out p)){s.Ac=p.ac!=0;if(p.pct<=100&&(p.flag&128)==0)s.Bat=p.pct;}}catch{}
      try{OemSensors.Merge(s);}catch{}
      lock(mm)foreach(var r in s.Rows){var key=r.Hw+"|"+r.Type+"|"+r.Name;double[] v;if(!mm.TryGetValue(key,out v))mm[key]=v=new[]{r.V,r.V};if(r.V<v[0])v[0]=r.V;if(r.V>v[1])v[1]=r.V;r.Min=v[0];r.Max=v[1];}
      Now=s;var h=Tick;if(h!=null)foreach(Action<Snap> a in h.GetInvocationList())try{a(s);}catch(Exception e){Log.Add("AVISO","Sensores",e.Message);}
      n++;int w=1000-(Environment.TickCount-t0);if(w>0)Thread.Sleep(w);}
    if(rd!=null)try{Cl(rd);}catch{}}
  [MethodImpl(MethodImplOptions.NoInlining)]static LhmReader Mk(){return new LhmReader();}
  [MethodImpl(MethodImplOptions.NoInlining)]static void Rd(LhmReader r,Snap s,bool d){r.Read(s,d);}
  [MethodImpl(MethodImplOptions.NoInlining)]static void Cl(LhmReader r){r.Close();}
}
class LhmReader{
  readonly Computer c;
  public LhmReader(){c=new Computer{IsCpuEnabled=true,IsGpuEnabled=true,IsMemoryEnabled=true,IsMotherboardEnabled=true,IsStorageEnabled=true,IsBatteryEnabled=true};c.Open();}
  public bool Pawn(){try{return LibreHardwareMonitor.PawnIo.PawnIo.IsInstalled;}catch{return false;}}
  public void Close(){c.Close();}
  static string Unit(SensorType t){switch(t){case SensorType.Temperature:return "°C";case SensorType.Voltage:return "V";case SensorType.Power:return "W";case SensorType.Clock:return "MHz";case SensorType.Load:case SensorType.Level:case SensorType.Control:return "%";case SensorType.Fan:return "RPM";case SensorType.Data:return "GB";case SensorType.SmallData:return "MB";case SensorType.Current:return "A";case SensorType.Throughput:return "B/s";case SensorType.Energy:return "mWh";case SensorType.TimeSpan:return "s";default:return "";}}
  static string PtT(SensorType t){switch(t){case SensorType.Temperature:return "Temperatura";case SensorType.Voltage:return "Tensão";case SensorType.Power:return "Potência";case SensorType.Clock:return "Frequência";case SensorType.Load:return "Carga";case SensorType.Level:return "Nível";case SensorType.Control:return "Controlo";case SensorType.Fan:return "Ventoinha";case SensorType.Current:return "Corrente";case SensorType.Data:case SensorType.SmallData:return "Dados";case SensorType.Throughput:return "Débito";case SensorType.Energy:return "Energia";default:return t.ToString();}}
  void Add(IHardware h,string root,Snap s){foreach(var x in h.Sensors)if(x.Value.HasValue&&!float.IsNaN(x.Value.Value))s.Rows.Add(new SRow{Hw=root==null?h.Name:h.Name,HwType=(root??h.HardwareType.ToString()),Name=x.Name,Type=PtT(x.SensorType),Unit=Unit(x.SensorType),V=x.Value.Value});foreach(var q in h.SubHardware)Add(q,root??h.HardwareType.ToString(),s);}
  static void Up(IHardware h){h.Update();foreach(var q in h.SubHardware)Up(q);}
  static double F(IEnumerable<SRow> r,string type,params string[] pref){var l=r.Where(x=>x.Type==type).ToList();foreach(var p in pref){var y=l.FirstOrDefault(x=>x.Name.IndexOf(p,StringComparison.OrdinalIgnoreCase)>=0&&x.V>0);if(y!=null)return y.V;}return double.NaN;}
  static double Mx(IEnumerable<SRow> r,string type,string has){var l=r.Where(x=>x.Type==type&&x.Name.IndexOf(has,StringComparison.OrdinalIgnoreCase)>=0&&x.V>0).ToList();return l.Count==0?double.NaN:l.Max(x=>x.V);}
  public void Read(Snap s,bool disks){
    foreach(var h in c.Hardware){if(h.HardwareType!=HardwareType.Storage||disks)try{Up(h);}catch{}Add(h,null,s);}
    var cpu=s.Rows.Where(x=>x.HwType=="Cpu").ToList();s.CpuT=F(cpu,"Temperatura","Package","Tctl","Tdie","Core Max","Core Average","Core");s.CpuP=F(cpu,"Potência","Package");s.CpuC=Mx(cpu,"Frequência","Core");
    var gs=s.Rows.Where(x=>x.HwType.StartsWith("Gpu")).GroupBy(x=>x.Hw).ToList();
    if(gs.Count>0){var hint=Sensors.GpuHint.ToLowerInvariant();var g=gs.FirstOrDefault(x=>hint!=""&&(hint.Contains(x.Key.ToLowerInvariant())||x.Key.ToLowerInvariant().Contains(hint)))??gs.FirstOrDefault(x=>hint!=""&&hint.Contains(x.First().HwType.Substring(3).ToLowerInvariant()))??gs.OrderByDescending(x=>x.First().HwType=="GpuNvidia"?2:x.First().HwType=="GpuAmd"?1:0).First();
      s.GpuT=F(g,"Temperatura","GPU Core","GPU");s.GpuHot=F(g,"Temperatura","Hot Spot");s.GpuL=g.Where(x=>x.Type=="Carga"&&(x.Name=="GPU Core"||x.Name=="D3D 3D")).Select(x=>x.V).DefaultIfEmpty(double.NaN).Max();s.GpuP=F(g,"Potência","Package","GPU");s.GpuC=F(g,"Frequência","GPU Core","GPU");s.GpuMem=F(g,"Dados","GPU Memory Used","Memory Used");s.GpuFan=F(g,"Ventoinha","GPU","Fan");}
    s.DiskT=s.Rows.Where(x=>x.HwType=="Storage"&&x.Type=="Temperatura"&&x.V>0&&x.V<120&&x.Name.IndexOf("Warn",StringComparison.OrdinalIgnoreCase)<0&&x.Name.IndexOf("Crit",StringComparison.OrdinalIgnoreCase)<0).Select(x=>x.V).DefaultIfEmpty(double.NaN).Max();
    s.BatW=F(s.Rows.Where(x=>x.HwType=="Battery"),"Potência","");
  }
}
/* Caixa-preta: grava os sensores em disco a cada segundo, com escrita forçada */
public static class BlackBox{
  public static string Dir{get{return Path.Combine(App.Data,"caixa-preta");}}static string Lock{get{return Path.Combine(Dir,"sessao.lock");}}
  static FileStream fs;public static string Cur;public static string CrashFile;public static volatile bool On;public static Func<string> Ctx=()=>"";
  public const string Head="Hora;Teste;CPU °C;CPU %;CPU MHz;CPU W;GPU °C;GPU %;GPU MHz;GPU W;RAM %;Bat. %;Tomada;Tensões";
  public static void Start(){try{Directory.CreateDirectory(Dir);if(File.Exists(Lock)){CrashFile=File.ReadAllText(Lock).Trim();if(!File.Exists(CrashFile))CrashFile=null;else Log.Add("ERRO","Caixa-preta","A sessão anterior terminou sem fechar a aplicação (possível bloqueio ou corte de energia). Ver "+Path.GetFileName(CrashFile));}
      foreach(var f in new DirectoryInfo(Dir).GetFiles("*.csv").OrderByDescending(x=>x.Name).Skip(50))f.Delete();
      Cur=Path.Combine(Dir,DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss")+".csv");fs=new FileStream(Cur,FileMode.Create,FileAccess.Write,FileShare.Read);W("\uFEFF"+Head);File.WriteAllText(Lock,Cur);On=true;Sensors.Tick+=T;}catch(Exception e){Log.Add("AVISO","Caixa-preta","Não foi possível gravar: "+e.Message);}}
  static void W(string l){var b=Encoding.UTF8.GetBytes(l+"\r\n");fs.Write(b,0,b.Length);fs.Flush(true);}
  static string F(double v){return double.IsNaN(v)?"":v.ToString("0.#",App.Pt);}static string F0(double v){return double.IsNaN(v)?"":v.ToString("0",App.Pt);}   // MHz sem casas decimais
  static void T(Snap s){if(!On||fs==null)return;var v=string.Join(" | ",s.Rows.Where(x=>x.HwType=="Motherboard"&&x.Type=="Tensão").Take(12).Select(x=>x.Name+"="+x.V.ToString("0.00",App.Pt)).ToArray());
    lock(fs)W(string.Join(";",new[]{s.T.ToString("HH:mm:ss"),Ctx(),F(s.CpuT),F(s.CpuL),F0(s.CpuC),F(s.CpuP),F(s.GpuT),F(s.GpuL),F0(s.GpuC),F(s.GpuP),F(s.Ram),F(s.Bat),s.Ac?"sim":"não",v}));}
  public static void Stop(){On=false;try{if(fs!=null)lock(fs)fs.Dispose();File.Delete(Lock);}catch{}}
}
}
