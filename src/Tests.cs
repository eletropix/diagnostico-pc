using System;using System.Collections.Generic;using System.Diagnostics;using System.IO;using System.Linq;using System.Management;using System.Runtime.InteropServices;using System.Threading;using System.Windows.Forms;
namespace HardTest{
public class Skip:Exception{public Skip(string m):base(m){}}
public enum St{Parado,Corre,Passou,Aviso,Falhou,Interrompido,Omitido}
public class CardV{public string T,V;public int C;public CardV(string t,string v,int c=0){T=t;V=v;C=c;}} // C: 0 normal 1 bom 2 mau 3 aviso
public class Tbl{public string Title;public string[] Cols;public volatile List<string[]> Rows=new List<string[]>();public Tbl(string t,params string[] c){Title=t;Cols=c;}}
public class Opt{public int[] Only;public bool On(int mode){return Only==null||Only.Contains(mode);}public Opt For(params int[] m){Only=m;return this;}public string Key,Label;public List<string> Items=new List<string>();public List<object> Vals=new List<object>();public int Idx;public int W=130;public Opt(string k,string l,int w=130){Key=k;Label=l;W=w;}public Opt Add(string s,object v,bool def=false){Items.Add(s);Vals.Add(v);if(def)Idx=Items.Count-1;return this;}public object Val{get{return Idx>=0&&Idx<Vals.Count?Vals[Idx]:null;}}}
public abstract class HwTest{
  public string Key,Name,Icon,Help="";public string[] Modes={"Completo"};public int Mode;public List<Opt> Opts=new List<Opt>();public List<KeyValuePair<string,Action>> Acts=new List<KeyValuePair<string,Action>>();public List<Tbl> Tables=new List<Tbl>();
  public volatile St State=St.Parado;public volatile string Phase="Pronto",PhaseInfo="";public double Progress;protected long errs;public long Errors{get{return Interlocked.Read(ref errs);}}
  public string Verdict="";public DateTime T0,T1;protected volatile bool cancel;string cancelWhy;public List<string> Warns=new List<string>();
  public double MaxCpuT=double.NaN,MaxGpuT=double.NaN,MaxCpuP=double.NaN,MaxGpuP=double.NaN;public bool Cancelled{get{return cancel;}}
  public HwTest Parent;public int RunMode;public bool ByFull;
  public Throttle CpuThr,GpuThr;protected volatile NvSample Nv;protected virtual bool WatchCpu{get{return false;}}protected virtual bool WatchGpu{get{return false;}}protected virtual bool WatchEvents{get{return true;}}
  public string ThrText(Throttle t){return t==null?"—":t.Found!=""?t.Found:t.Text;}
  public virtual void Init(){} public abstract List<CardV> Cards();public abstract List<string[]> Details();protected abstract void Run();
  public Opt O(string k){return Opts.First(x=>x.Key==k);}
  protected int I(string k){return Convert.ToInt32(O(k).Val);}
  protected static Opt Dur(params int[] m){var o=new Opt("dur","Duração",95);foreach(var x in m)o.Add(x<0?"Sem limite":x+" min",x,x==m[Math.Min(1,m.Length-1)]);return o;}
  public TimeSpan Elapsed{get{return T0==DateTime.MinValue?TimeSpan.Zero:(State==St.Corre?DateTime.Now:T1)-T0;}}
  protected void Warn(string s){lock(Warns)Warns.Add(s);Log.Add("AVISO",Name,s);}
  protected void Err(string s){Interlocked.Increment(ref errs);Log.Add("ERRO",Name,s);}
  protected void AddErr(long n){Interlocked.Add(ref errs,n);}
  protected void SetRows(int t,IEnumerable<string[]> r){Tables[t].Rows=r.ToList();}
  public void Stop(string why="Parado pelo utilizador"){if(State!=St.Corre)return;if(!cancel){cancelWhy=why;cancel=true;Log.Add("INFO",Name,why);}var c=Child;if(c!=null)c.Stop(why);}
  protected volatile HwTest Child;public bool Thermal;
  public void Start(){if(State==St.Corre)return;State=St.Corre;new Thread(()=>Execute()){IsBackground=true,Name="teste "+Key}.Start();}
  public void Execute(){
    RunMode=Mode;ByFull=Parent!=null;cancel=false;cancelWhy="";Thermal=false;errs=0;Progress=0;Verdict="";lock(Warns)Warns.Clear();foreach(var t in Tables)t.Rows=new List<string[]>();MaxCpuT=MaxGpuT=MaxCpuP=MaxGpuP=double.NaN;T0=DateTime.Now;State=St.Corre;Phase="A preparar";PhaseInfo="";
    Log.Add("INFO",Name,"Início — modo "+Modes[Mode]);hot=0;Sensors.Tick+=Guard;St r;
    CpuThr=WatchCpu?new Throttle("CPU"):null;GpuThr=WatchGpu?new Throttle("GPU"):null;Nv=null;
    if(WatchGpu&&NvSmi.Exe!=null)new Thread(()=>{while(State==St.Corre){var n=NvSmi.Read();if(n!=null)Nv=n;Thread.Sleep(2000);}}){IsBackground=true,Name="nvidia-smi"}.Start();
    try{W32.SetThreadExecutionState(0x80000003);Run();Post();
      if(Errors>0){r=St.Falhou;Verdict=Verdict==""?Errors+" erro(s) detetado(s)":Verdict;}else if(Thermal){r=St.Falhou;Verdict=cancelWhy;}else if(cancel){r=St.Interrompido;Verdict=cancelWhy;}else if(Warns.Count>0){r=St.Aviso;var wd=Warns.Distinct().ToList();Verdict=wd.Count==1?wd[0]:wd.Count+" avisos: "+string.Join("; ",wd.ToArray());}else{r=St.Passou;if(Verdict=="")Verdict="Sem erros";}
    }catch(Skip e){r=St.Omitido;Verdict=e.Message;}catch(Exception e){r=St.Falhou;Interlocked.Increment(ref errs);Verdict=e.Message;Log.Add("ERRO",Name,e.Message);}
    finally{Sensors.Tick-=Guard;W32.SetThreadExecutionState(0x80000000);}
    T1=DateTime.Now;if(r!=St.Interrompido&&r!=St.Omitido)Progress=1;Phase=r==St.Passou?"Concluído":StN(r);PhaseInfo=Verdict;State=r;Log.Add(r==St.Falhou?"ERRO":r==St.Aviso||r==St.Omitido?"AVISO":"INFO",Name,"Fim — "+StN(r)+": "+Verdict);
  }
  public static string StN(St s){return s==St.Corre?"A correr":s==St.Parado?"Por fazer":s==St.Omitido?"Não testado":s.ToString();}
  /// <summary>Depois do teste: limitação de frequência e eventos do Windows ocorridos durante o teste.</summary>
  void Post(){foreach(var th in new[]{CpuThr,GpuThr})if(th!=null&&th.Found!="")Warn("Limitação de frequência — "+th.Found);
    if(!WatchEvents)return;foreach(var e in Events.Since(T0.AddSeconds(-5))){var s=(e.Src??"").ToLowerInvariant();bool gpu=s=="display"||s=="nvlddmkm"||s.StartsWith("amdkmdag")||s.StartsWith("amdwddmg"),disk=s=="disk"||s=="ntfs"||s.Contains("stor"),whea=s.Contains("whea");string m="Durante o teste: "+e.Hint+" ("+e.Src+" "+e.Id+", "+e.T.ToString("HH:mm:ss")+")";
      if(whea&&(e.Id==1||e.Id==18||e.Id==20||e.Id==46)||gpu&&Key=="gpu"||disk&&Key=="disk"){Err(m);Verdict=m;}else if(whea||gpu||disk)Warn(m);}}
  int hot;static double Mx(double a,double b){return double.IsNaN(a)?b:double.IsNaN(b)?a:Math.Max(a,b);}
  void Guard(Snap s){var ct=CpuThr;if(ct!=null)ct.Feed(double.IsNaN(s.CpuEff)?s.CpuC:s.CpuEff,s.CpuL,s.CpuT,s.CpuLim,"",!s.Ac);var gt=GpuThr;if(gt!=null){var n=Nv;bool nv=n!=null;gt.Feed(nv&&!double.IsNaN(n.Clock)?n.Clock:s.GpuC,s.GpuL,nv&&!double.IsNaN(n.Temp)?n.Temp:s.GpuT,double.NaN,nv?NvSmi.Bad(n.Reasons):"",!s.Ac);}
    MaxCpuT=Mx(MaxCpuT,s.CpuT);MaxGpuT=Mx(MaxGpuT,s.GpuT);MaxCpuP=Mx(MaxCpuP,s.CpuP);MaxGpuP=Mx(MaxGpuP,s.GpuP);
    int lc=Settings.Int("limCpu",100),lg=Settings.Int("limGpu",92);bool h=s.CpuT>=lc||s.GpuT>=lg;hot=h?hot+1:0;
    if(hot>=8&&!cancel){Thermal=true;Stop("Parado por temperatura: "+(s.CpuT>=lc?"CPU a "+s.CpuT.ToString("0")+" °C (limite "+lc+")":"GPU a "+s.GpuT.ToString("0")+" °C (limite "+lg+")"));}}
  protected bool Sleep(int ms){var e=Environment.TickCount+ms;while(!cancel&&Environment.TickCount-e<0)Thread.Sleep(Math.Min(100,Math.Max(1,e-Environment.TickCount)));return !cancel;}
  public static string Num(double v){return v>=1e9?(v/1e9).ToString("0.0",App.Pt)+" G":v>=1e6?(v/1e6).ToString("0.0",App.Pt)+" M":v>=1e4?(v/1e3).ToString("0",App.Pt)+" k":v.ToString("0",App.Pt);}
}
/* ================= CPU ================= */
public class CpuTest:HwTest{
  public class Wk{public int Id;public long N,E;public double Ms,Gf;public volatile bool Busy;public string Last="";}
  public Wk[] W=new Wk[0];int isa;readonly string[] MN={"FP/AVX","Inteiros","Cache"};
  /// <summary>Pontuação do arrefecimento da última passagem (todos os núcleos ou Linpack).</summary>
  public Cooling Cool=new Cooling();public double Gflops=double.NaN,GflopsMax=double.NaN;public int LinN;
  readonly Dictionary<ulong,ulong> refs=new Dictionary<ulong,ulong>();
  public CpuTest(){Key="cpu";Name="CPU";Icon="cpu";Modes=new[]{"Todos os núcleos","Núcleo a núcleo","Linpack"};Opts.Add(new Opt("calc","Cálculo",185).Add("Misto (recomendado)",-1).Add("FP/AVX (mais calor)",0).Add("Inteiros",1).Add("Cache L1/L2",2).For(0,1));
    Opts.Add(new Opt("lin","Matriz",205).Add("1024 (recomendado)",1024,true).Add("256 (só cache)",256).Add("2048 (mais memória)",2048).For(2));Opts.Add(Dur(1,5,15,30,60));
    Tables.Add(new Tbl("Threads","Thread#50","Ciclos verificados","Tempo por ciclo","Erros#60","Último erro#170","Estado#90"));Tables.Add(new Tbl("Arrefecimento","Medição#150","Valor#220"));
    Help="Cada thread faz contas com resultado conhecido. Um resultado diferente é um erro de cálculo. O modo núcleo a núcleo ajuda a encontrar um núcleo instável. Linpack resolve sistemas de equações e confirma cada solução pelo resíduo e pela comparação com a primeira. Com todos os núcleos ou Linpack, a partir de 1 minuto, é dada a pontuação do arrefecimento.";}
  protected override bool WatchCpu{get{return true;}}
  protected override void Run(){
    bool lin=Mode==2,one=Mode==1;
    if(!lin&&!Core.Ok)throw new Skip("Motor de testes não carregado ("+Embedded.NativeError+"). O antivírus pode ter bloqueado a pixcore.dll.");
    isa=Core.Ok?Core.Isa():0;int n=Math.Min(64,Environment.ProcessorCount);W=Enumerable.Range(0,n).Select(i=>new Wk{Id=i}).ToArray();double tot=I("dur")*60.0;int calc=lin?0:I("calc");
    Cool=new Cooling();Gflops=GflopsMax=double.NaN;lock(refs)refs.Clear();SetRows(1,new string[0][]);
    if(double.IsNaN(Sensors.Now.CpuT))Log.Add("AVISO",Name,"Sem leitura de temperatura do CPU: o limite de temperatura não protege este teste.");
    int size=lin?I("lin"):0;if(lin){var fr=W32.Mem().avail;while(size>256&&(double)size*size*8*n>fr*.5)size/=2;if(size!=I("lin"))Log.Add("AVISO",Name,"Pouca memória livre: matriz reduzida para "+size+".");LinN=size;Log.Add("INFO",Name,"Linpack "+size+"×"+size+", SIMD "+(System.Numerics.Vector.IsHardwareAccelerated?System.Numerics.Vector<double>.Count*64+" bits":"desligado"));}
    double idle=double.NaN;if(!one){Phase="Temperatura em repouso";var tl=new List<double>();for(int i=0;i<6&&!cancel;i++){var t=Sensors.Now.CpuT;if(!double.IsNaN(t))tl.Add(t);Sleep(500);}if(tl.Count>0)idle=tl.Average();}
    var sw=Stopwatch.StartNew();int cur=-1;var th=new List<Thread>();
    foreach(var w in W){var k=w;var t=new Thread(()=>{IntPtr b=lin?IntPtr.Zero:W32.Alloc(1<<20);try{W32.SetThreadAffinityMask(W32.GetCurrentThread(),(UIntPtr)(1ul<<k.Id));if(lin){LinWork(k,sw,tot,size);return;}while(!cancel&&sw.Elapsed.TotalSeconds<tot){
        if(one&&Volatile.Read(ref cur)!=k.Id){k.Busy=false;Thread.Sleep(20);continue;}k.Busy=true;int m=calc>=0?calc:(int)(sw.Elapsed.TotalSeconds/20)%3;var s=Stopwatch.GetTimestamp();
        ulong h=Core.Cpu(m,isa,Core.Iters(m),b);if(App.Inject&&k.Id==1&&k.N%50==49)h^=1;k.Ms=(Stopwatch.GetTimestamp()-s)*1000.0/Stopwatch.Frequency;k.N++;
        if(h!=Core.Ref(m,isa)){k.E++;k.Last=DateTime.Now.ToString("HH:mm:ss")+" "+MN[m];if(k.E<=20)Err("Thread "+k.Id+": resultado errado em "+MN[m]);else AddErr(1);}}}catch(OutOfMemoryException){Err("Thread "+k.Id+": sem memória para a matriz");}finally{k.Busy=false;W32.Free(b);}}){IsBackground=true,Priority=ThreadPriority.BelowNormal};th.Add(t);t.Start();}
    double thrAt=double.NaN,lastS=-1;
    while(!cancel&&sw.Elapsed.TotalSeconds<tot){double e=sw.Elapsed.TotalSeconds;Progress=e/tot;if(one)Volatile.Write(ref cur,Math.Min(n-1,(int)(e/tot*n)));int m=calc>=0?calc:(int)(e/20)%3;
      Phase=one?"Thread "+cur+" de "+(n-1):lin?"Linpack em "+n+" threads":"Carga em "+n+" threads";if(lin){Gflops=W.Sum(x=>x.Gf);if(!(GflopsMax>=Gflops))GflopsMax=Gflops;PhaseInfo="matriz "+size+"×"+size+" · "+Gflops.ToString("0.0",App.Pt)+" GFLOPS";}else PhaseInfo=MN[m]+(isa==1&&m==0?" (AVX2+FMA)":"");
      if(!one&&e-lastS>=1){lastS=e;var s=Sensors.Now;Cool.Add(e,s.CpuT,s.CpuP);if(double.IsNaN(thrAt)&&CpuThr!=null&&CpuThr.Found!="")thrAt=e;}
      Rows();Thread.Sleep(400);}
    foreach(var t in th)t.Join(8000);Rows();
    var bad=W.Where(x=>x.E>0).Select(x=>x.Id.ToString()).ToArray();if(bad.Length>0)Verdict=(lin?"Soluções erradas nas threads ":"Erros de cálculo nas threads ")+string.Join(", ",bad);else if(lin&&!cancel)Verdict="Sem erros · "+Fmt.N(GflopsMax,"0.0"," GFLOPS")+" (matriz "+size+")";
    if(!one){Cool.Finish(idle,CpuThr==null?"":CpuThr.Found,thrAt,Thermal);CoolRows();if(Cool.Done){Log.Add("INFO",Name,"Arrefecimento: "+Cool.Text);if(Cool.Advice!="")Warn(Cool.Advice+" Pontuação "+Cool.Score+"/100.");}else if(!cancel&&!double.IsNaN(idle)&&tot<60)Log.Add("INFO",Name,"Pontuação do arrefecimento só a partir de 1 minuto de teste.");}
  }
  /// <summary>Uma thread do modo Linpack: resolve, confirma o resíduo e compara com a primeira solução da mesma matriz.</summary>
  void LinWork(Wk k,Stopwatch sw,double tot,int size){var lp=new Linpack(size);ulong it=(ulong)k.Id;
    while(!cancel&&sw.Elapsed.TotalSeconds<tot){k.Busy=true;ulong seed=(ulong)size*1000+it++%8;var s=Stopwatch.GetTimestamp();bool ok=lp.Solve(seed,App.Inject&&k.Id==1&&k.N%10==9);double ms=(Stopwatch.GetTimestamp()-s)*1000.0/Stopwatch.Frequency;
      k.Ms=ms;k.Gf=Linpack.Flops(size)/(ms/1000)/1e9;k.N++;string bad=null;
      if(!ok||lp.Residual>16)bad="resíduo "+(double.IsNaN(lp.Residual)?"inválido":lp.Residual.ToString("0.0",App.Pt))+" (limite 16)";else{ulong r;lock(refs){if(!refs.TryGetValue(seed,out r))refs[seed]=r=lp.Hash;}if(r!=lp.Hash)bad="solução diferente da primeira (mesma matriz)";}
      if(bad!=null){k.E++;k.Last=DateTime.Now.ToString("HH:mm:ss")+" "+bad;if(k.E<=20)Err("Thread "+k.Id+": "+bad);else AddErr(1);}}}
  void CoolRows(){var c=Cool;if(!c.Done){SetRows(1,new[]{new[]{"Pontuação","sem dados (é preciso a temperatura do CPU e pelo menos 1 minuto)"}});return;}var pt=App.Pt;
    SetRows(1,new[]{new[]{"Pontuação",c.Score+"/100 · "+c.Grade},new[]{"Em repouso",c.Idle.ToString("0",pt)+" °C"},new[]{"Subida no 1.º minuto","+"+c.Rise60.ToString("0",pt)+" °C"},new[]{"Temperatura estável",c.Steady.ToString("0",pt)+" °C"},new[]{"Potência estável",Fmt.N(c.Power,"0"," W")},new[]{"Resistência térmica",Fmt.N(c.CperW,"0.00"," °C/W")},new[]{"Limitação",double.IsNaN(c.ThrottleS)?"nenhuma":"aos "+Fmt.Time(TimeSpan.FromSeconds(c.ThrottleS))+" · "+c.Thr},new[]{"Conselho",c.Advice==""?"nada a fazer":c.Advice}});}
  void Rows(){bool lin=RunMode==2;SetRows(0,W.Select(k=>new[]{k.Id.ToString(),k.N.ToString("N0",App.Pt),k.N==0?"—":k.Ms.ToString("0",App.Pt)+" ms",k.E.ToString(),k.Last,k.E>0?"ERRO":k.Busy?(lin&&k.Gf>0?"OK · "+k.Gf.ToString("0.0",App.Pt)+" GFLOPS":"Em teste"):k.N>0?"OK":"Em espera"}));}
  public override List<CardV> Cards(){var s=Sensors.Now;bool lin=Mode==2||State==St.Corre&&RunMode==2;return new List<CardV>{new CardV("THREADS",W.Length==0?Environment.ProcessorCount.ToString():W.Count(x=>x.Busy)+" / "+W.Length),lin?new CardV("GFLOPS",Fmt.N(Gflops,"0.0","")):new CardV("CICLOS VERIFICADOS",Num(W.Sum(x=>(double)x.N))),new CardV("ERROS",Errors.ToString(),Errors>0?2:State==St.Parado?0:1),new CardV("CARGA",Fmt.N(s.CpuL,"0","%")),new CardV("TEMPERATURA",Fmt.N(s.CpuT,"0"," °C"),s.CpuT>=95?2:s.CpuT>=85?3:0),new CardV("POTÊNCIA",Fmt.N(s.CpuP,"0"," W")),new CardV(CpuThr!=null&&CpuThr.Found!=""?"FREQ. (LIMITADA)":"FREQUÊNCIA",Fmt.N(double.IsNaN(s.CpuEff)?s.CpuC:s.CpuEff,"0"," MHz"),CpuThr!=null&&CpuThr.Found!=""?3:0)};}
  /// <summary>"Intel(R) Core(TM) i7-7700 CPU @ 3.60GHz (4 núcleos / 8 threads)" → "Intel Core i7-7700" (a frequência base e os núcleos aparecem noutras linhas).</summary>
  public static string CpuShort(string s){s=System.Text.RegularExpressions.Regex.Replace(s??"",@"\((R|TM|tm)\)|\s*@.*$|\s+CPU\b|\s+Processor\b|\s+\d+-Core\b","").Trim();return System.Text.RegularExpressions.Regex.Replace(s,@"\s{2,}"," ");}
  public override List<string[]> Details(){var t=CpuThr;return new List<string[]>{new[]{"Modelo",CpuShort(SysInfo.Get("Processador"))},new[]{"Instruções",Core.Ok?(Core.Isa()==1?"AVX2 + FMA":"SSE2"):"motor não carregado"},new[]{"Temp. máx",Fmt.N(MaxCpuT,"0"," °C")},new[]{"Pot. máx",Fmt.N(MaxCpuP,"0"," W")},new[]{"Freq. base",Fmt.N(CpuPerf.BaseMhz,"0"," MHz")},new[]{"Freq. mín/máx",t==null||double.IsNaN(t.Max)?"—":t.Min.ToString("0")+" / "+t.Max.ToString("0")+" MHz"},new[]{"Limitação",ThrText(t)},new[]{"Arrefecimento",Cool.Done?Cool.Score+"/100 ("+Cool.Grade+")":"—"},new[]{"Linpack",double.IsNaN(GflopsMax)?"—":GflopsMax.ToString("0.0",App.Pt)+" GFLOPS"}};}
}
/* ================= RAM =================
   Perfis: Rápido (triagem, 3 padrões), Completo (8 padrões) e Caça (todos + movimento de blocos, inversões móveis
   de 32 bits e retenção de 5 + 5 min com o CPU em carga: para erros que só aparecem quente ou ao fim de tempo). */
public class RamTest:HwTest{
  const long BL=256L<<20;readonly List<IntPtr> bl=new List<IntPtr>();long[] be=new long[0];readonly object lk=new object();List<string[]> recs=new List<string[]>();long[] bits=new long[64];double done,passN;long alloc;double speed;bool locked;long readE,writeE;int np;string mixed="";
  class P{public string N;public int T;public ulong S;public bool Mi;public long E;public int Runs;public int Hold;public Func<IntPtr,int,int,long> Fn;}
  List<P> ps;
  public RamTest(){Key="ram";Name="Memória";Icon="ram";Modes=new[]{"Rápido","Completo","Caça"};Mode=1;Opts.Add(new Opt("amt","Quantidade",165).Add("50% da livre",50).Add("75% da livre",75,true).Add("90% da livre",90).Add("Máximo possível",97));
    Opts.Add(new Opt("pass","Passagens",120).Add("Pelo tempo",0,true).Add("1 passagem",1).Add("2 passagens",2).Add("4 passagens",4).Add("8 passagens",8));Opts.Add(Dur(3,10,30,60,240));Acts.Add(new KeyValuePair<string,Action>("Teste ao arranque",()=>MemDiag.Schedule(Form.ActiveForm)));
    Tables.Add(new Tbl("Blocos","Bloco#60","Intervalo#150","Erros","Estado"));Tables.Add(new Tbl("Padrões","Padrão#170","Passagens","Erros","Estado"));Tables.Add(new Tbl("Erros","Hora#60","Bloco#45","Deslocamento","Esperado#130","Lido#130","Bits errados#110","Tipo#70"));Tables.Add(new Tbl("Linhas de dados","Bit","Erros"));
    Help="Rápido: triagem com 3 padrões. Completo: 8 padrões. Caça: todos, mais movimento de blocos, inversões móveis e retenção de 5+5 min com o CPU em carga (pelo menos 90% da memória livre). A memória ocupada pelo Windows não é testada: para a testar, use o botão Teste ao arranque (diagnóstico de memória do Windows) ou o MemTest86 a partir de uma pen.";}
  protected override void Run(){
    if(!Core.Ok)throw new Skip("Motor de testes não carregado ("+Embedded.NativeError+").");
    mixed=SysInfo.MixedRam();if(mixed!="")Log.Add("AVISO",Name,mixed);
    var m=W32.Mem();int amt=I("amt");if(Mode==2)amt=Math.Max(amt,90);long want=(long)(m.avail*(amt/100.0));long keep=(amt>=97?700L:1200L)<<20;if(App.Dev!="")want=Math.Min(want,2L<<30);want=Math.Min(want,(long)m.avail-keep);int nb=(int)Math.Max(1,want/BL);
    recs=new List<string[]>();bits=new long[64];readE=writeE=0;done=passN=0;alloc=0;speed=0;np=I("pass");if(Mode==0&&np==0)np=1;
    var hp=Process.GetCurrentProcess().Handle;W32.SetProcessWorkingSetSize(hp,(IntPtr)(nb*BL+(300L<<20)),(IntPtr)(nb*BL+(600L<<20)));locked=true;
    try{Phase="A reservar memória";
      for(int i=0;i<nb&&!cancel;i++){var p=W32.Alloc(BL);if(p==IntPtr.Zero)break;if(!W32.VirtualLock(p,(UIntPtr)(ulong)BL))locked=false;bl.Add(p);alloc+=BL;Progress=0;PhaseInfo=Fmt.Bytes(alloc);}
      if(bl.Count==0)throw new Skip("O Windows não cedeu memória para o teste. Feche outros programas.");be=new long[bl.Count];
      if(!locked)Log.Add("AVISO",Name,"Não foi possível fixar toda a memória; parte pode passar pelo ficheiro de paginação.");
      ps=new List<P>{new P{N="Endereço próprio",T=1,S=0},new P{N="Tudo a 0 / 1",T=0,S=0,Mi=true},new P{N="Aleatório",T=2,S=1}};
      if(Mode>=1)ps.AddRange(new[]{new P{N="Xadrez 55/AA",T=0,S=0x5555555555555555,Mi=true},new P{N="Alternado por palavra",T=4,S=0,Mi=true},new P{N="Bit a andar",T=3,S=0,Mi=true},new P{N="Aleatório invertido",T=2,S=7,Mi=true},new P{N="Retenção (espera 10 s)",T=2,S=99,Hold=10}});
      if(Mode==2)ps.AddRange(new[]{new P{N="Movimento de blocos",Fn=(p,b,ps2)=>MemExtra.BlockMove(p,BL,0xC0FFEEul+(ulong)ps2,(o,e,g)=>XErr(b,o,e,g))},new P{N="Inversões móveis 32 bits",Fn=(p,b,ps2)=>{long n=0;for(int k=0;k<4&&!cancel;k++)n+=MemExtra.MovingInv(p,BL,ps2*4+k,(o,e,g)=>XErr(b,o,e,g));return n;}},
        new P{N="Retenção tudo a 1 (5 min, CPU em carga)",T=0,S=ulong.MaxValue,Hold=300},new P{N="Retenção tudo a 0 (5 min, CPU em carga)",T=0,S=0,Hold=300}});
      var sw=Stopwatch.StartNew();double tot=I("dur")*60.0;int pass=0;double steps=ps.Count;
      Func<bool> more=()=>np>0?pass<np:pass==0||sw.Elapsed.TotalSeconds<tot;
      while(!cancel&&more()){int k=0;
        foreach(var q in ps){if(cancel||np==0&&pass>0&&sw.Elapsed.TotalSeconds>=tot)break;Phase="Passagem "+(pass+1)+(np>0?" de "+np:"")+": "+q.N;ulong s=q.T==2||q.T==3?q.S+(ulong)pass*0x1357:q.S;
          Action<double> pr=f=>{double inPass=(k+f)/steps;passN=pass+inPass;Progress=np>0?Math.Min(.999,passN/np):pass==0?Math.Min(.99,Math.Max(sw.Elapsed.TotalSeconds/tot,inPass*.9)):Math.Min(1,sw.Elapsed.TotalSeconds/tot);};
          if(q.Fn!=null){var qq=q;int pz=pass;Sweep("a testar",(p,b)=>{long e=qq.Fn(p,b,pz);if(e>0)lock(lk){be[b]+=e;qq.E+=e;AddErr(e);Log.Add("ERRO",Name,e+" erro(s) no bloco "+b+" com o padrão "+qq.N);}},pr);}
          else{double part=q.Mi?1/3.0:.5;
            Sweep("a escrever",(p,b)=>Core.Fill(p,(ulong)BL/8,q.T,s,(ulong)b*(ulong)(BL/8),0),f=>pr(f*part));
            if(q.Hold>0)Hold(q.Hold,q.Hold>=60);
            Sweep("a verificar",(p,b)=>Chk(q,p,b,s,0,q.Mi?1:0,0),f=>pr(part+f*part));
            if(q.Mi)Sweep("a verificar o inverso",(p,b)=>Chk(q,p,b,s,ulong.MaxValue,0,1),f=>pr(2*part+f*part));}
          if(!cancel)q.Runs++;k++;Rows();}
        if(!cancel)pass++;}
      if(Errors>0)Verdict=Errors+" erro(s) de memória. Teste um módulo de cada vez para isolar.";else if(!cancel)Verdict="Sem erros em "+Fmt.Bytes(alloc)+", "+Math.Max(1,pass)+" passagem(ns) ("+Modes[Mode]+")"+(Mode==0?". Triagem rápida: não certifica a memória":"");
    }finally{foreach(var p in bl)W32.Free(p);bl.Clear();W32.SetProcessWorkingSetSize(hp,(IntPtr)(-1),(IntPtr)(-1));Rows();}
  }
  /// <summary>Espera com os dados guardados; nas retenções longas põe o CPU em carga para aquecer a memória e o controlador.</summary>
  void Hold(int sec,bool load){bool run=true;var th=new List<Thread>();if(load&&Core.Ok)for(int i=0;i<Environment.ProcessorCount;i++){var t=new Thread(()=>{while(run&&!cancel)Core.Cpu(0,Core.Isa(),Core.Iters(0),IntPtr.Zero);}){IsBackground=true,Priority=ThreadPriority.Lowest};th.Add(t);t.Start();}
    try{var e=Stopwatch.StartNew();while(!cancel&&e.Elapsed.TotalSeconds<sec){PhaseInfo="a manter os dados: faltam "+Fmt.Time(TimeSpan.FromSeconds(sec-e.Elapsed.TotalSeconds))+(load?" (CPU em carga)":"");Sleep(500);}}finally{run=false;th.ForEach(t=>t.Join(3000));}}
  void XErr(int b,long off,ulong e,ulong g){lock(lk){ulong x=e^g;for(int j=0;j<64;j++)if((x>>j&1)!=0)bits[j]++;writeE++;if(recs.Count<500)recs.Add(new[]{DateTime.Now.ToString("HH:mm:ss"),b.ToString(),"0x"+off.ToString("X"),e.ToString("X16"),g.ToString("X16"),x.ToString("X16"),"Escrita"});}}
  void Sweep(string info,Action<IntPtr,int> f,Action<double> pr){PhaseInfo=info;int next=-1,fin=0;var sw=Stopwatch.StartNew();int n=Math.Max(1,Math.Min(Environment.ProcessorCount,16));Exception ex=null;
    var ts=Enumerable.Range(0,n).Select(i=>new Thread(()=>{try{int b;while(!cancel&&(b=Interlocked.Increment(ref next))<bl.Count){f(bl[b],b);Interlocked.Increment(ref fin);}}catch(Exception e){ex=e;}}){IsBackground=true,Priority=ThreadPriority.BelowNormal}).ToList();ts.ForEach(t=>t.Start());
    while(ts.Any(t=>t.IsAlive)){Thread.Sleep(60);pr(fin/(double)bl.Count);if(sw.ElapsedMilliseconds>300)speed=fin*(double)BL/sw.Elapsed.TotalSeconds;Rows();}ts.ForEach(t=>t.Join());done+=fin*(double)BL;if(ex!=null)throw ex;}
  void Chk(P q,IntPtr p,int b,ulong s,ulong inv,int wr,int down){if(App.Inject&&b==2)Marshal.WriteInt64(p,0x12340,Marshal.ReadInt64(p,0x12340)^0x20);var r=new Rec[64];ulong bs=(ulong)b*(ulong)(BL/8);ulong c=Core.Check(p,(ulong)BL/8,q.T,s,bs,inv,wr,down,r,64);if(c==0)return;
    lock(lk){be[b]+=(long)c;q.E+=(long)c;AddErr((long)c);for(int i=0;i<(int)Math.Min(c,64);i++){ulong x=r[i].exp^r[i].got;for(int j=0;j<64;j++)if((x>>j&1)!=0)bits[j]++;bool rd=r[i].again==r[i].exp;if(rd)readE++;else writeE++;if(recs.Count<500)recs.Add(new[]{DateTime.Now.ToString("HH:mm:ss"),b.ToString(),"0x"+((r[i].idx-bs)*8).ToString("X"),r[i].exp.ToString("X16"),r[i].got.ToString("X16"),x.ToString("X16"),rd?"Leitura":"Escrita"});}}
    Log.Add("ERRO",Name,c+" erro(s) no bloco "+b+" com o padrão "+q.N);}
  void Rows(){lock(lk){SetRows(0,be.Select((e,i)=>new[]{i.ToString(),Fmt.Bytes(i*(double)BL)+" – "+Fmt.Bytes((i+1)*(double)BL),e.ToString(),e>0?"ERRO":passN>0?"OK":"Em teste"}));if(ps!=null)SetRows(1,ps.Select(q=>new[]{q.N,q.Runs.ToString(),q.E.ToString(),q.E>0?"ERRO":q.Runs>0?"OK":"Por fazer"}));SetRows(2,recs);SetRows(3,bits.Select((v,i)=>new{v,i}).Where(x=>x.v>0).Select(x=>new[]{"D"+x.i,x.v.ToString()}));}}
  public override List<CardV> Cards(){var s=Sensors.Now;return new List<CardV>{new CardV("RESERVADO",alloc==0?"—":Fmt.Bytes(alloc)),new CardV("VERIFICADO",Fmt.Bytes(done)),new CardV("PASSAGENS",passN.ToString("0.0",App.Pt)+(np>0&&State==St.Corre?" / "+np:"")),new CardV("ERROS",Errors.ToString(),Errors>0?2:State==St.Parado?0:1),new CardV("VELOCIDADE",speed==0?"—":Fmt.Bytes(speed)+"/s"),new CardV("RAM OCUPADA",Fmt.N(s.Ram,"0","%")),new CardV("TEMP. CPU",Fmt.N(s.CpuT,"0"," °C"))};}
  public override List<string[]> Details(){var l=new List<string[]>{new[]{"Total",SysInfo.Get("Memória")},new[]{"Fixada",alloc==0?"—":locked?"Sim":"Parcialmente"}};lock(SysInfo.Slots)foreach(var s in SysInfo.Slots)l.Add(new[]{s[0],s[1]+" "+s[2]+" "+s[3]});var mx=mixed!=""?mixed:SysInfo.MixedRam();if(mx!="")l.Add(new[]{"Aviso",mx});if(Errors>0)l.Add(new[]{"Leitura/escrita",readE+" / "+writeE});if(!MemDiag.Read)try{MemDiag.Load();}catch{}var md=MemDiag.Row();if(md!=null)l.Add(new[]{md[1],md[2]});return l;}
}
/* ================= Discos ================= */
public class DiskTest:HwTest{
  public class Dk{public int N;public string Model,Letters="";public long Size;}
  public double Seq{get{return seq;}}public double Rnd{get{return rnd;}}public string DiskName{get{return model;}}
  double seq,rnd,spdNow,lat,p99=double.NaN,p50=double.NaN;string p99What="";readonly List<double> lats=new List<double>();string smartDiff="";long slow,rdDone,readErr;string smart="—";string model="",stStatus="",bitl="";int stRem=-1;readonly Dictionary<int,SmartInfo> si=new Dictionary<int,SmartInfo>();
  public DiskTest(){Key="disk";Name="Armazenamento";Icon="disk";Modes=new[]{"Rápido","Superfície","Escrita","Autoteste SMART"};Opts.Add(new Opt("disk","Disco",330));
    Tables.Add(new Tbl("Resultados","Medição#150","Valor","Estado#60"));Tables.Add(new Tbl("Saúde (SMART)","Disco#130","Atributo#150","Valor#110","Estado#50"));Tables.Add(new Tbl("Registos SMART","Disco#130","Registo#160","Horas#50","Resultado#160"));Tables.Add(new Tbl("Blocos lentos ou com erro","Posição","Tempo","Estado"));
    Help="Rápido e Superfície só leem o disco. Escrita cria um ficheiro temporário de 1 GB, confirma-o e apaga-o (com a aplicação numa pen, escreve no disco interno). O Autoteste SMART pede ao próprio disco um teste curto (cerca de 2 min). Em todos os modos são lidos os atributos críticos, os registos de erros e o BitLocker.";}
  /// <summary>Letras de cada disco físico pela classe de ligação Win32_LogicalDiskToPartition (os pedidos ASSOCIATORS OF falham em alguns PCs com "Not found").</summary>
  public static Dictionary<int,string> DiskLetters(){var r=new Dictionary<int,string>();
    foreach(var x in Wmi.Q(@"root\cimv2","SELECT Antecedent,Dependent FROM Win32_LogicalDiskToPartition")){var a=System.Text.RegularExpressions.Regex.Match(x.S("Antecedent"),@"Disk #(\d+),");var b=System.Text.RegularExpressions.Regex.Match(x.S("Dependent"),@"DeviceID=""([A-Za-z]:)""");
      if(!a.Success||!b.Success)continue;int n=int.Parse(a.Groups[1].Value);string v;r.TryGetValue(n,out v);r[n]=(v==null?"":v+" ")+b.Groups[1].Value.ToUpperInvariant();}
    return r;}
  public override void Init(){var l=new List<Dk>();var lt=DiskLetters();foreach(var d in Wmi.C("Win32_DiskDrive")){var k=new Dk{N=(int)d.N("Index"),Model=d.S("Model"),Size=double.IsNaN(d.N("Size"))?0:(long)d.N("Size")};
      string ls;if(lt.TryGetValue(k.N,out ls))k.Letters=ls;if(k.Size<=0&&k.Letters=="")continue;l.Add(k);}
    if(l.All(x=>x.Letters==""))foreach(var v in DriveInfo.GetDrives())if(v.DriveType==DriveType.Fixed)try{l.Add(new Dk{N=-1,Model="Volume",Letters=v.Name.TrimEnd('\\'),Size=v.TotalSize});}catch{}
    var o=O("disk");foreach(var k in l.OrderBy(x=>x.N))o.Add((k.N>=0?k.N+": ":"")+k.Model+" "+Fmt.DiskBytes(k.Size)+" "+k.Letters,k);try{foreach(var k in l.Where(x=>x.N>=0)){var r=SmartCtl.Read(k.N);if(r.Ok)lock(si)si[k.N]=r;}}catch(Exception e){Log.Add("AVISO",Name,"smartctl: "+e.Message);}try{Smart();}catch{}}
  List<Dk> disks(){return O("disk").Vals.OfType<Dk>().ToList();}
  void Smart(){var r=new List<string[]>();
    try{using(var s=new ManagementObjectSearcher(new ManagementScope(@"root\Microsoft\Windows\Storage"),new ObjectQuery("SELECT * FROM MSFT_PhysicalDisk")))foreach(ManagementObject o in s.Get()){var d=Wmi.D(o);var n=d.S("FriendlyName");var h=d.S("HealthStatus");var hs=h=="0"?"Saudável":h=="1"?"Alerta":h=="2"?"Crítico":"Desconhecido";r.Add(new[]{n,"Estado de saúde",hs,hs=="Saudável"?"OK":hs=="Crítico"?"Erro":hs=="Alerta"?"Aviso":""});r.Add(new[]{n,"Tipo",d.S("MediaType")=="4"?"SSD":d.S("MediaType")=="3"?"HDD":"—",""});r.Add(new[]{n,"Firmware",d.S("FirmwareVersion"),""});
        try{foreach(ManagementObject c in o.GetRelated("MSFT_StorageReliabilityCounter")){var q=Wmi.D(c);foreach(var a in new[]{new[]{"Temperature","Temperatura"," °C"},new[]{"TemperatureMax","Temperatura máxima"," °C"},new[]{"Wear","Desgaste"," %"},new[]{"PowerOnHours","Horas ligado"," h"},new[]{"StartStopCycleCount","Ciclos de arranque",""},new[]{"ReadErrorsTotal","Erros de leitura",""},new[]{"ReadErrorsUncorrected","Erros de leitura não corrigidos",""},new[]{"WriteErrorsTotal","Erros de escrita",""},new[]{"WriteErrorsUncorrected","Erros de escrita não corrigidos",""}})if(q.S(a[0])!="")r.Add(new[]{n,a[1],q.S(a[0])+a[2],""});}}catch{}}}catch{}
    foreach(var f in Wmi.Q(@"root\wmi","SELECT * FROM MSStorageDriver_FailurePredictStatus"))r.Add(new[]{f.S("InstanceName"),"Previsão de falha SMART",f.S("PredictFailure")=="True"?"Alerta":"OK",f.S("PredictFailure")=="True"?"Erro":"OK"});
    var lg=new List<string[]>();lock(si)foreach(var x in si){var nm=x.Value.Model==""?SmartCtl.DevName(x.Key):x.Value.Model;foreach(var a in x.Value.Rows)r.Add(new[]{nm,a[0],a[1],a[2]});foreach(var a in x.Value.Logs)lg.Add(new[]{nm,a[0],a[1],a[2]});}
    try{var c=StoreCheck.Controller();if(c!=null)r.Add(new[]{"Controlador",c[0],c[1],c[2]});foreach(var i in StoreCheck.Read(false))r.Add(new[]{i.Name,"Tipo e otimização",i.Value,i.State});}catch{}
    try{var bk=BitLocker.Read();bitl=string.Join(", ",bk.Select(x=>x.Key+" "+x.Value).ToArray());foreach(var x in bk)r.Add(new[]{"Volume "+x.Key,"BitLocker",x.Value,x.Value=="Ativo"?"Aviso":""});}catch{}
    foreach(var x in Sensors.Now.Rows.Where(x=>x.HwType=="Storage"))r.Add(new[]{x.Hw,x.Type+" — "+x.Name,x.V.ToString("0.#",App.Pt)+" "+x.Unit,""});SetRows(1,r);SetRows(2,lg);}
  double P99Lim{get{return p99What.StartsWith("Leitura aleatória")?100:600;}}
  /// <summary>Percentis do tempo de resposta: um disco que "engasga" tem a média boa mas 1% dos pedidos muito lentos.</summary>
  void Pct(){List<double> l;lock(lats)l=lats.OrderBy(x=>x).ToList();if(l.Count<50)return;p50=l[l.Count/2];p99=l[Math.Min(l.Count-1,(int)(l.Count*.99))];
    if(p99>P99Lim)Warn("O disco engasga: 1% dos pedidos ("+p99What.ToLower()+") demorou mais de "+p99.ToString("0",App.Pt)+" ms (normal: menos de "+P99Lim+" ms)");}
  /// <summary>Compara os contadores SMART do início e do fim do teste.</summary>
  void SmartCompare(SmartInfo a,SmartInfo b){Func<string,double> num=v=>{var m=System.Text.RegularExpressions.Regex.Match(v??"",@"^\s*([\d\.\s]+)");double d;return m.Success&&double.TryParse(m.Groups[1].Value.Replace(" ","").Replace(".",""),out d)?d:double.NaN;};
    var hard=new[]{"Erros de media","Setores realocados","Eventos de realocação","Setores pendentes","Incorrigíveis offline","Erros não corrigidos"};var soft=new[]{"Registo de erros","Erros CRC (cabo)"};var ch=new List<string>();bool bad=false;
    foreach(var r in b.Rows){var o=a.Rows.FirstOrDefault(x=>x[0]==r[0]);if(o==null)continue;double v0=num(o[1]),v1=num(r[1]);if(double.IsNaN(v0)||double.IsNaN(v1)||v1<=v0)continue;
      if(hard.Contains(r[0])){bad=true;ch.Add(r[0]+" "+v0.ToString("0")+" → "+v1.ToString("0"));}else if(soft.Contains(r[0]))ch.Add(r[0]+" "+v0.ToString("0")+" → "+v1.ToString("0"));}
    var r0=a.Rows.FirstOrDefault(x=>x[0]=="Reserva disponível");var r1=b.Rows.FirstOrDefault(x=>x[0]=="Reserva disponível");if(r0!=null&&r1!=null&&num(r1[1])<num(r0[1])){bad=true;ch.Add("Reserva "+r0[1].Split(' ')[0]+" → "+r1[1].Split(' ')[0]);}
    smartDiff=ch.Count==0?"sem alterações":"piorou: "+string.Join("; ",ch);
    if(bad)Err("O SMART piorou durante o teste: "+string.Join("; ",ch));else if(ch.Count>0)Warn("SMART piorou sob carga (só registos, não erros de media): "+string.Join("; ",ch));}
  public string[][] Health(){return Tables[1].Rows.ToArray();}
  readonly List<string[]> bad=new List<string[]>();
  protected override void Run(){var k=O("disk").Val as Dk;if(k==null)throw new Skip("Nenhum disco encontrado.");model=k.Model+" "+k.Letters;seq=rnd=lat=spdNow=p99=p50=double.NaN;p99What="";smartDiff="";lock(lats)lats.Clear();slow=rdDone=readErr=0;smart="—";stStatus="";stRem=-1;bad.Clear();Phase="A ler a saúde do disco";
    SmartInfo inf=null;if(k.N>=0){inf=SmartCtl.Read(k.N);if(inf.Ok)lock(si)si[k.N]=inf;}Smart();
    if(inf!=null&&inf.Ok){foreach(var e in inf.Errors)Err(e);foreach(var w in inf.Warns)Warn(w);}else if(k.N>=0)Log.Add("AVISO",Name,"O smartctl não conseguiu ler este disco (adaptador USB sem SMART?). Ficam só os dados do Windows.");
    foreach(var l in k.Letters.Split(' ').Where(x=>x!=""))if(bitl.Contains(l+" Ativo"))Log.Add("AVISO",Name,"BitLocker ativo em "+l+": tenha a chave de recuperação antes de mexer na BIOS, no TPM ou na motherboard.");
    if(Mode==3){SelfTest(k,inf);return;}
    var h=Tables[1].Rows.FirstOrDefault(x=>x[1]=="Estado de saúde"&&(k.Model.StartsWith(x[0])||x[0].StartsWith(k.Model)||k.Model.Contains(x[0])));smart=h==null?"—":h[2];if(smart=="Crítico")Err("O disco indica estado crítico. Faça já uma cópia de segurança.");else if(smart=="Alerta")Warn("O disco indica estado de alerta.");
    var pf=Tables[1].Rows.FirstOrDefault(x=>x[1].StartsWith("Previsão")&&x[2]=="Alerta");if(pf!=null)Err("O SMART prevê falha: "+pf[0]);
    if(Mode==2)WriteT(k);else ReadT(k);Pct();
    if(!cancel&&inf!=null&&inf.Ok){Phase="A comparar o SMART";var aft=SmartCtl.Read(k.N);if(aft.Ok){lock(si)si[k.N]=aft;Smart();SmartCompare(inf,aft);}}
    R();if(readErr>0)Verdict=readErr+" bloco(s) com erro";else if(slow>0&&Warns.Count==0)Warn(slow+" bloco(s) com leitura muito lenta (mais de 1 s)");
    if(readErr==0&&Errors==0&&Warns.Count==0&&!cancel)Verdict="Sem erros"+(double.IsNaN(seq)?"":" · "+seq.ToString("0",App.Pt)+" MB/s")+(double.IsNaN(p99)?"":" · resposta p99 "+p99.ToString("0.0",App.Pt)+" ms")+(smartDiff==""?"":" · SMART "+smartDiff);}
  void R(){Func<double,string> g=v=>double.IsNaN(v)?"—":v.ToString("0",App.Pt)+" MB/s";SetRows(0,new List<string[]>{new[]{Mode==2?"Escrita sequencial":"Leitura sequencial",g(seq),""},new[]{Mode==2?"Leitura de confirmação":"Leitura aleatória 4K",Mode==2?g(rnd):Fmt.N(rnd,"N0"," IOPS"),""},new[]{"Pior tempo de resposta",Fmt.N(lat,"0.0"," ms"),lat>1000?"Lento":""},new[]{p99What==""?"Tempo de resposta (p99)":p99What+" (p50 / p99)",double.IsNaN(p99)?"—":Fmt.N(p50,"0.0"," ms")+" / "+Fmt.N(p99,"0.0"," ms"),double.IsNaN(p99)?"":p99>P99Lim?"Lento":"OK"},new[]{"SMART antes e depois",smartDiff==""?"—":smartDiff,smartDiff.StartsWith("piorou")?"Aviso":smartDiff==""?"":"OK"},new[]{"Dados processados",Fmt.Bytes(rdDone),""},new[]{"Blocos lentos",slow.ToString(),slow>0?"Aviso":"OK"},new[]{"Erros",readErr.ToString(),readErr>0?"ERRO":"OK"}}.Concat(Mode==3?new[]{new[]{"Autoteste SMART",stStatus==""?"—":stStatus+(stRem>=0?" ("+stRem+"% por fazer)":""),""}}:new string[0][]).ToList());lock(bad)SetRows(3,bad);}
  void ReadT(Dk k){
    if(k.N<0)throw new Skip("Não foi possível identificar o disco físico; use o modo Escrita.");
    using(var h=W32.CreateFile(@"\\.\PhysicalDrive"+k.N,0x80000000,3,IntPtr.Zero,3,0x20000000,IntPtr.Zero)){if(h.IsInvalid)throw new Skip("Sem acesso ao disco (erro "+Marshal.GetLastWin32Error()+"). Execute como administrador.");
      long size;int g;if(!W32.DeviceIoControl(h,0x7405C,IntPtr.Zero,0,out size,8,out g,IntPtr.Zero))size=k.Size;if(size<(1L<<30))throw new Skip("Tamanho do disco inválido.");
      const int B=4<<20;var b=W32.Alloc(B);try{lat=0;
        Func<long,int,double> rd=(pos,n)=>{long np;int got;var s=Stopwatch.GetTimestamp();bool ok=W32.SetFilePointerEx(h,pos,out np,0)&&W32.ReadFile(h,b,n,out got,IntPtr.Zero)&&got>0;int e=ok?0:Marshal.GetLastWin32Error();double ms=(Stopwatch.GetTimestamp()-s)*1000.0/Stopwatch.Frequency;
          if(!ok){readErr++;lock(bad)if(bad.Count<500)bad.Add(new[]{Fmt.Bytes(pos),ms.ToString("0",App.Pt)+" ms","ERRO"});Err("Erro de leitura em "+Fmt.Bytes(pos)+" (código "+e+")");if(e==21||e==55||e==1167)throw new Exception("O disco deixou de responder (código "+e+").");}else{rdDone+=n;if(ms>1000){slow++;lock(bad)if(bad.Count<500)bad.Add(new[]{Fmt.Bytes(pos),ms.ToString("0",App.Pt)+" ms","Lento"});}}if(ms>lat)lat=ms;return ms;};
        if(Mode==0){Phase="Leitura sequencial";double by=0,ms=0;for(int z=0;z<3;z++){long p0=(long)(size*(.02+.45*z))&~(long)(B-1);for(int i=0;i<128&&!cancel;i++){ms+=rd(p0+(long)i*B,B);by+=B;seq=by/1e6/(ms/1000);spdNow=seq;Progress=(z*128+i)/384.0*.35;if(i%16==0)R();}}
          Phase="Leitura aleatória 4K";p99What="Leitura aleatória 4K";var r=new Random();var sw=Stopwatch.StartNew();int c=0;while(sw.Elapsed.TotalSeconds<8&&!cancel){var t4=rd((long)(r.NextDouble()*(size-8192))&~4095L,4096);lock(lats)lats.Add(t4);c++;rnd=c/sw.Elapsed.TotalSeconds;Progress=.35+sw.Elapsed.TotalSeconds/8*.15;}R();
          Phase="Amostra da superfície";int N=1500;sw.Restart();for(int i=0;i<N&&!cancel&&sw.Elapsed.TotalSeconds<90;i++){rd((long)(i/(double)N*(size-B))&~(long)(B-1),1<<20);Progress=.5+.5*Math.Max(i/(double)N,sw.Elapsed.TotalSeconds/90);if(i%50==0){PhaseInfo=(i*100/N)+"% das amostras";R();}}}
        else{Phase="Leitura da superfície";p99What="Leitura de blocos de 4 MB";rnd=double.NaN;var sw=Stopwatch.StartNew();double lt=0,lb=0;long pos=0;for(;pos+B<=size&&!cancel;pos+=B){var tb=rd(pos,B);lock(lats)lats.Add(tb);if(sw.Elapsed.TotalSeconds-lt>1){spdNow=(rdDone-lb)/1e6/(sw.Elapsed.TotalSeconds-lt);lb=rdDone;lt=sw.Elapsed.TotalSeconds;seq=rdDone/1e6/lt;Progress=pos/(double)size;PhaseInfo=Fmt.Bytes(pos)+" de "+Fmt.Bytes(size)+", faltam "+Fmt.Time(TimeSpan.FromSeconds((size-pos)/(seq*1e6+1)));R();}}
          for(;pos<size&&!cancel;pos+=B){int n=(int)Math.Min(B,size-pos)&~4095;if(n>0)rd(pos,n);}}
      }finally{W32.Free(b);}}}
  /// <summary>Autoteste curto pedido ao próprio disco (smartctl -t short); não apaga dados.</summary>
  void SelfTest(Dk k,SmartInfo inf){if(k.N<0||inf==null||!inf.Ok)throw new Skip("O smartctl não consegue falar com este disco (comum em adaptadores USB). Use os modos de leitura.");if(!inf.HasSelfTest)throw new Skip("Este disco não suporta autoteste SMART.");
    string t=inf.Protocol=="NVMe"?" -d nvme":inf.Protocol=="ATA"?"":"",dev=SmartCtl.DevName(k.N);Phase="Autoteste curto do disco";PhaseInfo="a pedir ao disco";
    var j=SmartCtl.Json("-t short"+t+" "+dev,30000);var st=SmartCtl.N(j,"smartctl.exit_status");if(j==null||st>0&&((int)st&6)!=0){var msg=SmartCtl.S(j,"smartctl.messages.0.string");throw new Skip("O disco recusou o autoteste"+(msg==""?"":": "+msg)+".");}
    var sw=Stopwatch.StartNew();Thread.Sleep(3000);bool passed=true;
    try{while(!cancel&&sw.Elapsed.TotalMinutes<20){string s;int rem=SmartCtl.SelfTestProgress(k.N,t,out s,out passed);stStatus=s;stRem=rem;if(rem<0)break;Progress=Math.Min(.99,(100-rem)/100.0);PhaseInfo=s+", faltam cerca de "+rem+"%";R();Sleep(5000);}}
    finally{if(cancel)Proc.Run(SmartCtl.Exe,"-X"+t+" "+dev,15000);}
    if(cancel)return;if(sw.Elapsed.TotalMinutes>=20){Warn("O autoteste não terminou em 20 minutos");return;}
    var inf2=SmartCtl.Read(k.N);if(inf2.Ok)lock(si)si[k.N]=inf2;Smart();R();
    if(!passed){Err("O autoteste SMART falhou: "+stStatus);Verdict="Autoteste falhou: "+stStatus;}else Verdict="Autoteste curto: "+(stStatus==""?"concluído":stStatus);}
  void WriteT(Dk k){var L=(k.Letters.Split(' ').FirstOrDefault(x=>x!="")??"");if(L=="")throw new Skip("Este disco não tem letra atribuída, não há onde escrever.");if(!Core.Ok)throw new Skip("Motor de testes não carregado.");
    if(Portable.On&&L.Equals(Portable.Drive,StringComparison.OrdinalIgnoreCase)){var sysL=Path.GetPathRoot(Environment.SystemDirectory).TrimEnd('\\');Log.Add("INFO",Name,"O volume escolhido é a pen da aplicação: o teste de escrita vai para "+sysL);L=sysL;}
    var di=new DriveInfo(L+"\\");if(di.AvailableFreeSpace<3L<<30)throw new Skip("É preciso pelo menos 3 GB livres em "+L);
    var dir=Portable.TmpDir(L);Directory.CreateDirectory(dir);try{File.SetAttributes(dir,FileAttributes.Directory|FileAttributes.Hidden);}catch{}var f=Path.Combine(dir,"hardtest_"+Guid.NewGuid().ToString("N")+".tmp");const int B=4<<20,N=256;var b=W32.Alloc(B);
    try{lat=0;ulong seed=(ulong)DateTime.Now.Ticks;
      using(var h=W32.CreateFile(f,0xC0000000,0,IntPtr.Zero,1,0xA0000000,IntPtr.Zero)){if(h.IsInvalid)throw new Skip("Não foi possível criar o ficheiro de teste (erro "+Marshal.GetLastWin32Error()+").");
        Phase="A escrever 1 GB";p99What="Escrita de blocos de 4 MB";double ms=0;for(int i=0;i<N&&!cancel;i++){Core.Fill(b,B/8,2,seed,(ulong)i*(B/8),0);int w;var s=Stopwatch.GetTimestamp();if(!W32.WriteFile(h,b,B,out w,IntPtr.Zero)||w!=B)throw new Exception("Falha de escrita (erro "+Marshal.GetLastWin32Error()+").");double t=(Stopwatch.GetTimestamp()-s)*1000.0/Stopwatch.Frequency;ms+=t;if(t>lat)lat=t;if(t>1000)slow++;lock(lats)lats.Add(t);rdDone+=B;seq=rdDone/1e6/(ms/1000);spdNow=seq;Progress=i/(double)N*.5;if(i%16==0)R();}
        W32.FlushFileBuffers(h);long np;W32.SetFilePointerEx(h,0,out np,0);Phase="A confirmar";ms=0;double by=0;var rr=new Rec[4];for(int i=0;i<N&&!cancel;i++){int g;var s=Stopwatch.GetTimestamp();if(!W32.ReadFile(h,b,B,out g,IntPtr.Zero)||g!=B){readErr++;Err("Erro de leitura no ficheiro de teste");break;}double t=(Stopwatch.GetTimestamp()-s)*1000.0/Stopwatch.Frequency;ms+=t;if(t>lat)lat=t;
          if(Core.Check(b,B/8,2,seed,(ulong)i*(B/8),0,0,0,rr,4)>0){readErr++;Err("Os dados lidos são diferentes dos escritos (bloco "+i+")");}by+=B;rdDone+=B;rnd=by/1e6/(ms/1000);spdNow=rnd;Progress=.5+i/(double)N*.5;if(i%16==0)R();}}
    }finally{W32.Free(b);try{File.Delete(f);}catch{}try{Directory.Delete(dir,true);}catch{}}}
  public override List<CardV> Cards(){return new List<CardV>{new CardV("SAÚDE",smart,smart=="Saudável"?1:smart=="Crítico"?2:smart=="Alerta"?3:0),new CardV("VELOCIDADE",Fmt.N(spdNow==0?double.NaN:spdNow,"0"," MB/s")),new CardV("ERROS",readErr.ToString(),readErr>0?2:State==St.Parado?0:1),new CardV("BLOCOS LENTOS",slow.ToString(),slow>0?3:0),new CardV("PIOR RESPOSTA",Fmt.N(lat==0?double.NaN:lat,"0"," ms")),new CardV("PROCESSADO",Fmt.Bytes(rdDone)),new CardV("TEMPERATURA",Fmt.N(Sensors.Now.DiskT,"0"," °C"),Sensors.Now.DiskT>=65?3:0)};}
  public override List<string[]> Details(){var k=O("disk").Val as Dk;SmartInfo i=null;if(k!=null)lock(si)si.TryGetValue(k.N,out i);var l=new List<string[]>{new[]{"Disco",model==""&&k!=null?k.Model+" "+k.Letters:model},new[]{"Saúde Windows",smart}};if(i!=null){l.Add(new[]{"Ligação",i.Protocol});l.Add(new[]{"SMART",i.Passed?"Passou":"Falhou"});l.Add(new[]{"Autoteste",i.HasSelfTest?"suportado":"não suportado"});foreach(var a in i.Rows.Where(x=>x[2]=="Erro"||x[2]=="Aviso").Take(4))l.Add(new[]{a[0],a[1]});}else l.Add(new[]{"smartctl","sem leitura deste disco"});if(bitl!="")l.Add(new[]{"BitLocker",bitl});return l;}
  public double Speed{get{return spdNow;}}
}
/* ================= Motherboard ================= */
public class BoardTest:HwTest{
  readonly Dictionary<string,double[]> v=new Dictionary<string,double[]>(),fan=new Dictionary<string,double[]>();int bad,whea,volt,fanStop,fanSlow;double tMin=double.NaN,tMax=double.NaN;bool noEv;
  protected override bool WatchCpu{get{return I("load")==1;}}
  public BoardTest(){Key="board";Name="Motherboard";Icon="board";Modes=new[]{"Verificação"};Opts.Add(new Opt("load","Durante",175).Add("Só leitura",0).Add("Com carga no CPU",1,true));Opts.Add(Dur(1,3,10,30));
    Tables.Add(new Tbl("Tensões","Sensor#140","Atual","Mínimo","Máximo","Variação","Estado#60"));Tables.Add(new Tbl("Dispositivos com problema","Dispositivo#200","Classe#70","Código#40","Significado#170"));Tables.Add(new Tbl("Erros de hardware (WHEA)","Data#80","ID#30","Descrição#250"));Tables.Add(new Tbl("Módulos RAM","Slot#130","Capacidade","Tipo","Velocidade","Fabricante","Referência"));Tables.Add(new Tbl("Ventoinhas","Ventoinha#170","Atual","Mínimo","Máximo","Reação ao calor#150","Estado#90"));
    Help="Lê tensões, ventoinhas, dispositivos com erro e erros de hardware registados pelo Windows. Uma ventoinha a 0 RPM desde o início pode estar só desligada ou sem sensor; o aviso aparece se uma ventoinha que rodava parar ou se, com carga, o CPU aquecer 15 °C e a ventoinha não acelerar. As tensões dos sensores são aproximadas e, em muitos portáteis, não existem: confirme com o multímetro.";}
  public static string PnpE(int c){switch(c){case 1:return "Mal configurado";case 3:return "Driver danificado ou falta de memória";case 10:return "Não consegue arrancar";case 12:return "Sem recursos livres";case 14:return "Precisa de reiniciar";case 18:return "Reinstalar o driver";case 19:return "Registo danificado";case 22:return "Desativado";case 24:return "Ausente ou com falha";case 28:return "Driver em falta";case 31:return "Não funciona corretamente";case 32:return "Driver desativado";case 37:return "O driver devolveu erro";case 39:return "Driver danificado ou em falta";case 43:return "Parado por reportar problemas (possível avaria)";case 45:return "Não está ligado";case 52:return "Driver sem assinatura válida";default:return "Código "+c;}}
  protected override void Run(){v.Clear();fan.Clear();bad=whea=volt=fanStop=fanSlow=0;tMin=tMax=double.NaN;Phase="Dispositivos";
    var pn=Wmi.C("Win32_PnPEntity","Name,PNPClass,ConfigManagerErrorCode","ConfigManagerErrorCode<>0").Where(x=>(int)x.N("ConfigManagerErrorCode")!=45).ToList();bad=pn.Count(x=>(int)x.N("ConfigManagerErrorCode")!=22);SetRows(1,pn.Select(x=>new[]{x.S("Name"),x.S("PNPClass"),x.S("ConfigManagerErrorCode"),PnpE((int)x.N("ConfigManagerErrorCode"))}));
    if(bad>0)Warn(bad+" dispositivo(s) com problema no Windows");
    Phase="Erros WHEA";var ev=Events.Read(30,true);whea=ev.Count;noEv=Events.Err!="";if(noEv)Warn("Eventos do Windows não verificados");SetRows(2,ev.Select(e=>new[]{e.T.ToString("dd/MM/yyyy HH:mm"),e.Id.ToString(),e.Msg}));if(whea>0)Warn(whea+" evento(s) WHEA nos últimos 30 dias");
    lock(SysInfo.Slots)SetRows(3,SysInfo.Slots);
    double tot=I("dur")*60;var sw=Stopwatch.StartNew();var ths=new List<Thread>();
    if(I("load")==1&&Core.Ok)for(int i=0;i<Environment.ProcessorCount;i++){var t=new Thread(()=>{while(!cancel&&sw.Elapsed.TotalSeconds<tot)if((int)(sw.Elapsed.TotalSeconds/15)%2==1){if(Core.Cpu(0,Core.Isa(),Core.Iters(0),IntPtr.Zero)!=Core.Ref(0,Core.Isa()))Err("Erro de cálculo do CPU durante a carga");}else Thread.Sleep(50);}){IsBackground=true,Priority=ThreadPriority.BelowNormal};ths.Add(t);t.Start();}
    while(!cancel&&sw.Elapsed.TotalSeconds<tot){Phase="Monitorização de tensões";PhaseInfo=ths.Count>0?((int)(sw.Elapsed.TotalSeconds/15)%2==1?"com carga":"em repouso"):"só leitura";Progress=sw.Elapsed.TotalSeconds/tot;foreach(var r in Sensors.Now.Rows.Where(x=>x.Type=="Tensão"&&x.HwType=="Motherboard")){double[] a;if(!v.TryGetValue(r.Name,out a))v[r.Name]=a=new[]{r.V,r.V,r.V};a[0]=r.V;a[1]=Math.Min(a[1],r.V);a[2]=Math.Max(a[2],r.V);}
      SetRows(0,v.Select(x=>new[]{x.Key,x.Value[0].ToString("0.000",App.Pt)+" V",x.Value[1].ToString("0.000",App.Pt)+" V",x.Value[2].ToString("0.000",App.Pt)+" V",((x.Value[2]-x.Value[1])*1000).ToString("0",App.Pt)+" mV",Ev(x.Key,x.Value)}));Fans();Sleep(1000);}
    ths.ForEach(t=>t.Join(3000));foreach(var x in v)if(Ev(x.Key,x.Value)=="Fora"){volt++;Warn("Tensão "+x.Key+" fora do normal ("+x.Value[1].ToString("0.00",App.Pt)+"–"+x.Value[2].ToString("0.00",App.Pt)+" V). Confirme com multímetro.");}
    if(v.Count==0)Log.Add("INFO",Name,"Esta placa não disponibiliza tensões por software.");
    foreach(var x in fan)if(x.Value[2]>=300&&x.Value[0]<50){fanStop++;Warn("A ventoinha "+x.Key+" parou durante o teste (chegou a "+x.Value[2].ToString("0")+" RPM)");}
    /* ventoinha que não acelera quando o CPU aquece: curva fixa, ventoinha de 3 pinos em ficha PWM ou controlo avariado */
    if(I("load")==1&&Heated)foreach(var x in fan)if(x.Value[2]>=300&&!Reacted(x.Value)){fanSlow++;Warn("A ventoinha "+x.Key+" não acelerou com o aquecimento do CPU (+"+(tMax-tMin).ToString("0")+" °C, ficou entre "+x.Value[1].ToString("0")+" e "+x.Value[2].ToString("0")+" RPM): curva da ventoinha fixa na BIOS, ventoinha de 3 pinos numa ficha PWM, controlo avariado, ou já a rodar no máximo");}
    if(fan.Count==0)SetRows(4,new[]{new[]{"Sem leitura de ventoinhas","—","—","—","—","Normal em muitos portáteis"}});}
  bool Heated{get{return !double.IsNaN(tMin)&&tMax-tMin>=15;}}
  static bool Reacted(double[] a){return a[2]-a[1]>=Math.Max(60,a[2]*.05);}
  /// <summary>Ventoinhas de todos os componentes (placa, GPU, controlador do portátil): atual, mínimo e máximo.</summary>
  void Fans(){var ct=Sensors.Now.CpuT;if(!double.IsNaN(ct)&&ct>0){tMin=double.IsNaN(tMin)?ct:Math.Min(tMin,ct);tMax=double.IsNaN(tMax)?ct:Math.Max(tMax,ct);}
    foreach(var r in Sensors.Now.Rows.Where(x=>x.Type=="Ventoinha")){var k=r.Name+(r.HwType=="Motherboard"?"":" ("+r.Hw+")");double[] a;if(!fan.TryGetValue(k,out a))fan[k]=a=new[]{r.V,r.V,r.V};a[0]=r.V;a[1]=Math.Min(a[1],r.V);a[2]=Math.Max(a[2],r.V);}
    SetRows(4,fan.Select(x=>new[]{x.Key,x.Value[0].ToString("0")+" RPM",x.Value[1].ToString("0")+" RPM",x.Value[2].ToString("0")+" RPM",x.Value[2]<300||I("load")!=1?"—":double.IsNaN(tMin)?"sem temperatura do CPU":!Heated?"CPU ainda a aquecer (+"+(tMax-tMin).ToString("0")+" °C)":Reacted(x.Value)?"acelerou +"+(x.Value[2]-x.Value[1]).ToString("0")+" RPM":"não acelerou",x.Value[2]<50?"Parada ou sem sensor":x.Value[0]<50?"Aviso":I("load")==1&&Heated&&x.Value[2]>=300&&!Reacted(x.Value)?"Aviso":"OK"}));}
  static string Ev(string n,double[] a){n=n.ToUpperInvariant().Replace(" ","");double nom=0,tol=.05;if(n.Contains("+12V")||n=="12V")nom=12;else if(n.Contains("+5V")||n=="5V")nom=5;else if(n.Contains("+3.3V")||n=="3VCC"||n=="AVCC"||n=="3.3V")nom=3.3;else if(n.Contains("CMOS")||n.Contains("VBAT"))return a[1]<2.7?"Fora":"OK";if(nom==0)return "—";/* sensores sem fator de escala dao valores absurdos: ignorar */if(a[1]<nom*.6||a[2]>nom*1.4)return "—";return a[1]<nom*(1-tol)||a[2]>nom*(1+tol)?"Fora":"OK";}
  public override List<CardV> Cards(){var s=Sensors.Now;bool d=State!=St.Parado;return new List<CardV>{new CardV("DISPOSIT. C/ ERRO",d?bad.ToString():"—",bad>0?3:d?1:0),new CardV("WHEA (30 DIAS)",d&&!noEv?whea.ToString():"—",whea>0?3:d&&!noEv?1:0),new CardV("TENSÕES LIDAS",v.Count.ToString()),new CardV("TENSÕES FORA",volt.ToString(),volt>0?3:0),new CardV("VENTOINHAS",fan.Count==0?(d?"sem leitura":"—"):fan.Count(x=>x.Value[0]>=50)+" a rodar",fanStop>0?3:0),new CardV("TEMP. CPU",Fmt.N(s.CpuT,"0"," °C")),new CardV("POTÊNCIA CPU",Fmt.N(s.CpuP,"0"," W"))};}
  public override List<string[]> Details(){return new List<string[]>{new[]{"Placa",SysInfo.Get("Motherboard")},new[]{"BIOS",SysInfo.Get("BIOS")},new[]{"N.º série",SysInfo.Get("N.º de série")}};}
}
/* ================= Bateria ================= */
public class BatTest:HwTest{
  public double Design=double.NaN,Full=double.NaN,Cycles=double.NaN,Rem=double.NaN,Rate=double.NaN,Volt=double.NaN;public bool Has;bool chg;double est=double.NaN;readonly List<string[]> rows=new List<string[]>();
  public BatTest(){Key="bat";Name="Bateria";Icon="bat";Modes=new[]{"Descarga","Carga"};Opts.Add(new Opt("load","Consumo",165).Add("Normal",0).Add("CPU em carga",1,true));Opts.Add(Dur(5,15,30,60,-1));Tables.Add(new Tbl("Registo","Hora","Nível","Energia","Potência","Tensão","Estado"));
    Help="Mostra a capacidade original e a atual. Para a descarga, desligue o carregador; para a carga, ligue-o. Ao fim de alguns minutos é calculada a autonomia estimada. O relatório da bateria do Windows (powercfg) acrescenta o histórico da capacidade e a autonomia estimada.";
    Acts.Add(new KeyValuePair<string,Action>("Relatório do Windows",()=>ThreadPool.QueueUserWorkItem(_=>{try{App.Open(BatReport.Html());}catch(Exception e){Log.Add("AVISO",Name,"Relatório da bateria do Windows: "+e.Message);}})));}
  public override void Init(){try{ReadStatic();ReadNow();}catch{}if(Has)try{BatReport.Load();}catch{}}
  void ReadStatic(){Has=Wmi.C("Win32_Battery").Count>0||!double.IsNaN(Sensors.Now.Bat);foreach(var d in Wmi.Q(@"root\wmi","SELECT * FROM BatteryStaticData"))Design=d.N("DesignedCapacity");foreach(var d in Wmi.Q(@"root\wmi","SELECT * FROM BatteryFullChargedCapacity"))Full=d.N("FullChargedCapacity");foreach(var d in Wmi.Q(@"root\wmi","SELECT * FROM BatteryCycleCount"))Cycles=d.N("CycleCount");
    if(Has&&(double.IsNaN(Design)||Design<=0||double.IsNaN(Full))){var f=Path.Combine(App.Data,"bat.xml");try{using(var p=Process.Start(new ProcessStartInfo("powercfg","/batteryreport /xml /output \""+f+"\""){CreateNoWindow=true,UseShellExecute=false}))p.WaitForExit(20000);var x=new System.Xml.XmlDocument();x.Load(f);Func<string,double> g=n=>{var e=x.GetElementsByTagName(n);double z;return e.Count>0&&double.TryParse(e[0].InnerText,out z)?z:double.NaN;};Design=g("DesignCapacity");Full=g("FullChargeCapacity");if(!(Cycles>0))Cycles=g("CycleCount");File.Delete(f);}catch{}}}
  void ReadNow(){foreach(var d in Wmi.Q(@"root\wmi","SELECT * FROM BatteryStatus")){Rem=d.N("RemainingCapacity");Volt=d.N("Voltage")/1000;chg=d.S("Charging")=="True";var a=d.N("DischargeRate");var b=d.N("ChargeRate");Rate=chg?b/1000:a/1000;if(Rate<0||Rate>1000)Rate=double.NaN;}}
  public double Health{get{return Design>0&&Full>0?100*Full/Design:double.NaN;}}
  protected override void Run(){Phase="A ler a bateria";rows.Clear();est=double.NaN;ReadStatic();ReadNow();if(!Has){Verdict="Este equipamento não tem bateria";return;}
    if(Health<60)Warn("Bateria muito gasta: "+Health.ToString("0")+"% da capacidade original");else if(Health<80)Warn("Bateria com desgaste: "+Health.ToString("0")+"% da capacidade original");
    double tot=I("dur")*60;var sw=Stopwatch.StartNew();bool load=I("load")==1&&Mode==0;bool sec=Parent!=null;
    if(Sensors.Now.Ac==(Mode==0)){if(sec){Log.Add("INFO",Name,"Carregador ligado: só foi lida a saúde da bateria.");if(Warns.Count==0)Verdict="Capacidade "+Fmt.N(Health,"0","%");return;}
      Phase=Mode==0?"Desligue o carregador para começar":"Ligue o carregador para começar";while(!cancel&&Sensors.Now.Ac==(Mode==0))Sleep(500);sw.Restart();}
    var ths=new List<Thread>();bool run=true;if(load&&Core.Ok)for(int i=0;i<Environment.ProcessorCount;i++){var t=new Thread(()=>{while(run&&!cancel)Core.Cpu(1,0,Core.Iters(1),IntPtr.Zero);}){IsBackground=true,Priority=ThreadPriority.Lowest};ths.Add(t);t.Start();}
    try{ReadNow();double r0=Rem,p0=Sensors.Now.Bat,pl=p0;while(!cancel&&(tot<0||sw.Elapsed.TotalSeconds<tot)){ReadNow();var s=Sensors.Now;Progress=tot<0?s.Bat/100:sw.Elapsed.TotalSeconds/tot;Phase=Mode==0?"Em descarga":"Em carga";double h=sw.Elapsed.TotalHours;
      if(h>.02){double used=Math.Abs(r0-Rem);if(used>0){est=Mode==0?Rem/(used/h):(Full-Rem)/(used/h);}else if(Math.Abs(p0-s.Bat)>0)est=(Mode==0?s.Bat:100-s.Bat)/(Math.Abs(p0-s.Bat)/h);}
      PhaseInfo=double.IsNaN(est)?"a medir o consumo":(Mode==0?"autonomia restante ":"carga completa em ")+Fmt.Time(TimeSpan.FromHours(Math.Min(est,99)));rows.Insert(0,new[]{s.T.ToString("HH:mm:ss"),Fmt.N(s.Bat,"0","%"),Fmt.N(Rem,"0"," mWh"),Fmt.N(Rate,"0.0"," W"),Fmt.N(Volt,"0.00"," V"),s.Ac?"Na tomada":"Na bateria"});if(rows.Count>2000)rows.RemoveAt(2000);SetRows(0,rows);
      if(pl-s.Bat>=8)Warn("Queda súbita de "+pl.ToString("0")+"% para "+s.Bat.ToString("0")+"%: célula fraca ou bateria descalibrada");pl=s.Bat;
      if(s.Ac==(Mode==0)){Log.Add("INFO",Name,"O carregador mudou de estado; teste terminado.");break;}if(Mode==0&&s.Bat<=7){Log.Add("INFO",Name,"Terminado aos 7% para proteger a bateria.");break;}Sleep(5000);}
    }finally{run=false;ths.ForEach(t=>t.Join(2000));}
    var cw=Charger.Warning();if(cw!="")Warn(cw);
    if(Warns.Count==0)Verdict="Capacidade "+Fmt.N(Health,"0","%")+(double.IsNaN(est)?"":", "+(Mode==0?"autonomia restante ":"carga completa em ")+Fmt.Time(TimeSpan.FromHours(Math.Min(est,99))));}
  public override List<CardV> Cards(){var s=Sensors.Now;return new List<CardV>{new CardV("SAÚDE",Has?Fmt.N(Health,"0","%"):"Sem bateria",Health<60?2:Health<80?3:Health>0?1:0),new CardV("NÍVEL",Fmt.N(s.Bat,"0","%")),new CardV("CAPACIDADE ORIGINAL",Fmt.N(Design/1000,"0.0"," Wh")),new CardV("CAPACIDADE ATUAL",Fmt.N(Full/1000,"0.0"," Wh")),new CardV("CICLOS",Cycles>0?Cycles.ToString("0"):"—"),new CardV("POTÊNCIA",Fmt.N(Rate,"0.0"," W")),new CardV("TENSÃO",Fmt.N(Volt,"0.00"," V"))};}
  public override List<string[]> Details(){var l=new List<string[]>{new[]{"Alimentação",Sensors.Now.Ac?"Tomada":"Bateria"},new[]{"Carregador",Charger.Present?Charger.Text():"—"},new[]{"Estimativa",double.IsNaN(est)?"—":Fmt.Time(TimeSpan.FromHours(Math.Min(est,99)))}};
    if(BatReport.Has){if(BatReport.Maker!="")l.Add(new[]{"Fabricante",BatReport.Maker+(BatReport.Chem==""?"":" · "+BatReport.Chem)});if(BatReport.RunNow>TimeSpan.Zero)l.Add(new[]{"Autonomia (Windows)",Fmt.Time(BatReport.RunNow)+(BatReport.RunDesign>TimeSpan.Zero?" (nova: "+Fmt.Time(BatReport.RunDesign)+")":"")});}return l;}
}
/* ================= Completo ================= */
public class FullTest:HwTest{
  public Func<string,HwTest> Get;class Sp{public string N,K;public int M,Min;public St S;public string V="";public double Tc=double.NaN,Tg=double.NaN;public long E;public Action<HwTest> Cfg;}
  List<Sp> sp=new List<Sp>();
  public FullTest(){Key="full";Name="Completo";Icon="full";Modes=new[]{"Rápido","Normal","Intensivo"};Opts.Add(new Opt("fail","Se houver falha",165).Add("Continuar",0).Add("Parar",1));Opts.Add(new Opt("end","No fim",150).Add("Não fazer nada",0,true).Add("Desligar o PC",1).Add("Hibernar",2));Tables.Add(new Tbl("Etapas","Etapa#110","Estado#60","Erros#45","CPU máx#55","GPU máx#55","Resultado#230"));Help="Corre todos os testes seguidos. Rápido (cerca de 12 min): perfis rápidos. Normal (cerca de 50 min): perfis completos, escrita no disco e autoteste SMART. Intensivo (cerca de 2 h 30): perfis Caça e Caça-BSOD e 5 min de Hard Stress em janela.";}
  protected override bool WatchEvents{get{return false;}}
  static void SetO(HwTest t,string k,Func<object,bool> f){var o=t.Opts.FirstOrDefault(x=>x.Key==k);if(o==null)return;int i=o.Vals.FindIndex(x=>f(x));if(i<0){return;}o.Idx=i;}
  static void SetD(HwTest t,int m){var o=t.O("dur");int i=o.Vals.IndexOf(m);if(i<0){o.Add(m+" min",m);i=o.Vals.Count-1;}o.Idx=i;}
  protected override void Run(){int f=Mode;int[] c={2,10,30},r={3,10,30},g={2,8,20},vr={2,8,20};if(App.Dev!="")c=r=g=vr=new[]{1,1,1};
    string[] pn={"Rápido","Completo","Caça"};
    sp=new List<Sp>{new Sp{N="Motherboard e dispositivos",K="board",Min=1},new Sp{N="Saúde da bateria",K="bat",Min=5},new Sp{N="CPU",K="cpu",Min=c[f]},new Sp{N="Memória ("+pn[f]+")",K="ram",M=f,Min=r[f],Cfg=t=>SetO(t,"pass",v=>(int)v==0)},new Sp{N="Núcleo da GPU",K="gpu",M=2,Min=g[f]},new Sp{N="VRAM ("+(f==2?"Caça-BSOD":pn[f])+")",K="gpu",M=1,Min=vr[f],Cfg=t=>SetO(t,"prof",v=>(int)v==f)},new Sp{N="Disco (leitura)",K="disk",M=0,Min=0}};
    if(!App.HasBattery())sp.RemoveAll(x=>x.K=="bat");   /* PC fixo: sem etapa da bateria */
    if(f>0){sp.Add(new Sp{N="Disco (escrita 1 GB)",K="disk",M=2});sp.Add(new Sp{N="Disco (autoteste SMART)",K="disk",M=3});}
    if(f==2)sp.Add(new Sp{N="Hard Stress GPU (5 min)",K="gpu",M=4,Min=App.Dev!=""?1:5,Cfg=t=>{SetO(t,"scene",v=>(int)v==3);SetO(t,"win",v=>(int)v==0);}});
    double w=sp.Sum(x=>Math.Max(1.0,x.K=="bat"?.3:x.Min)),dn=0;Rows();
    foreach(var s in sp){if(cancel)break;var t=Get(s.K);double sw=Math.Max(1.0,s.K=="bat"?.3:s.Min);int om=t.Mode;var oi=t.Opts.Select(o=>o.Idx).ToArray();
      t.Mode=s.M;if(s.Min>0)SetD(t,s.Min);if(s.Cfg!=null)s.Cfg(t);t.Parent=this;s.S=St.Corre;Child=t;var th=new Thread(()=>t.Execute()){IsBackground=true};th.Start();
      while(!th.Join(300)){Phase=s.N;PhaseInfo=t.Phase+(t.PhaseInfo==""?"":" · "+t.PhaseInfo);Progress=Math.Min(.99,(dn+sw*Math.Min(1,t.Progress))/w);s.E=t.Errors;s.Tc=t.MaxCpuT;s.Tg=t.MaxGpuT;Rows();}
      Child=null;t.Parent=null;t.Mode=om;for(int i=0;i<oi.Length;i++)t.Opts[i].Idx=oi[i];dn+=sw;s.S=t.State;s.V=t.Verdict;s.E=t.Errors;AddErr(t.State==St.Falhou?Math.Max(1,t.Errors):0);if(t.State==St.Aviso||t.State==St.Omitido)lock(Warns)Warns.Add(s.N+(t.State==St.Omitido?" não testado: ":": ")+t.Verdict);Rows();
      if(t.State==St.Falhou&&I("fail")==1)break;if(!cancel)Sleep(2000);}
    var bad=sp.Where(x=>x.S==St.Falhou).Select(x=>x.N).ToArray();if(bad.Length>0)Verdict="Falhou em: "+string.Join(", ",bad);}
  void Rows(){SetRows(0,sp.Select(s=>new[]{s.N,StN(s.S),s.S==St.Parado?"":s.E.ToString(),Fmt.N(s.Tc,"0"," °C"),Fmt.N(s.Tg,"0"," °C"),s.V}));}
  public override List<CardV> Cards(){var s=Sensors.Now;return new List<CardV>{new CardV("ETAPAS",sp.Count(x=>x.S!=St.Parado&&x.S!=St.Corre)+" / "+(sp.Count==0?"—":sp.Count.ToString())),new CardV("FALHARAM",sp.Count(x=>x.S==St.Falhou).ToString(),sp.Any(x=>x.S==St.Falhou)?2:0),new CardV("COM AVISO",sp.Count(x=>x.S==St.Aviso||x.S==St.Omitido).ToString(),sp.Any(x=>x.S==St.Aviso||x.S==St.Omitido)?3:0),new CardV("TEMP. CPU",Fmt.N(s.CpuT,"0"," °C")),new CardV("TEMP. GPU",Fmt.N(s.GpuT,"0"," °C")),new CardV("POTÊNCIA CPU",Fmt.N(s.CpuP,"0"," W")),new CardV("POTÊNCIA GPU",Fmt.N(s.GpuP,"0"," W"))};}
  public override List<string[]> Details(){return new List<string[]>{new[]{"Equipamento",SysInfo.Get("Equipamento")},new[]{"N.º série",SysInfo.Get("N.º de série")},new[]{"CPU máx",Fmt.N(MaxCpuT,"0"," °C")},new[]{"GPU máx",Fmt.N(MaxGpuT,"0"," °C")}}.Concat(sp.Where(x=>x.S==St.Aviso||x.S==St.Omitido).Select(x=>new[]{"Aviso",x.N+(x.S==St.Omitido?" — não testado":"")})).Concat(sp.Where(x=>x.S==St.Falhou).Select(x=>new[]{"Falhou",x.N})).ToList();}
}
}
