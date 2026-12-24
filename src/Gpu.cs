using System;using System.Collections.Generic;using System.Diagnostics;using System.Linq;using System.Runtime.InteropServices;using System.Text;using System.Threading;using System.Windows.Forms;using System.Drawing;
namespace HardTest{
static class CL{
  const string L="OpenCL.dll";
  [DllImport(L)]public static extern int clGetPlatformIDs(uint n,[Out]IntPtr[] p,out uint c);
  [DllImport(L)]public static extern int clGetDeviceIDs(IntPtr p,ulong t,uint n,[Out]IntPtr[] d,out uint c);
  [DllImport(L)]public static extern int clGetDeviceInfo(IntPtr d,uint i,UIntPtr s,byte[] v,out UIntPtr r);
  [DllImport(L)]public static extern IntPtr clCreateContext(IntPtr pr,uint n,IntPtr[] d,IntPtr cb,IntPtr u,out int e);
  [DllImport(L)]public static extern IntPtr clCreateCommandQueue(IntPtr c,IntPtr d,ulong p,out int e);
  [DllImport(L)]public static extern IntPtr clCreateProgramWithSource(IntPtr c,uint n,IntPtr[] s,UIntPtr[] l,out int e);
  [DllImport(L)]public static extern int clBuildProgram(IntPtr p,uint n,IntPtr[] d,[MarshalAs(UnmanagedType.LPStr)]string o,IntPtr cb,IntPtr u);
  [DllImport(L)]public static extern int clGetProgramBuildInfo(IntPtr p,IntPtr d,uint i,UIntPtr s,byte[] v,out UIntPtr r);
  [DllImport(L)]public static extern IntPtr clCreateKernel(IntPtr p,[MarshalAs(UnmanagedType.LPStr)]string n,out int e);
  [DllImport(L)]public static extern IntPtr clCreateBuffer(IntPtr c,ulong f,UIntPtr s,IntPtr h,out int e);
  [DllImport(L)]public static extern int clSetKernelArg(IntPtr k,uint i,UIntPtr s,ref IntPtr v);
  [DllImport(L,EntryPoint="clSetKernelArg")]public static extern int clSetArgU(IntPtr k,uint i,UIntPtr s,ref uint v);
  [DllImport(L)]public static extern int clEnqueueNDRangeKernel(IntPtr q,IntPtr k,uint d,UIntPtr[] o,UIntPtr[] g,UIntPtr[] l,uint n,IntPtr w,IntPtr e);
  [DllImport(L)]public static extern int clEnqueueReadBuffer(IntPtr q,IntPtr b,uint bl,UIntPtr o,UIntPtr s,uint[] p,uint n,IntPtr w,IntPtr e);
  [DllImport(L)]public static extern int clEnqueueWriteBuffer(IntPtr q,IntPtr b,uint bl,UIntPtr o,UIntPtr s,uint[] p,uint n,IntPtr w,IntPtr e);
  [DllImport(L)]public static extern int clFinish(IntPtr q);
  [DllImport(L)]public static extern int clReleaseMemObject(IntPtr m);[DllImport(L)]public static extern int clReleaseKernel(IntPtr m);[DllImport(L)]public static extern int clReleaseProgram(IntPtr m);[DllImport(L)]public static extern int clReleaseCommandQueue(IntPtr m);[DllImport(L)]public static extern int clReleaseContext(IntPtr m);
  public static byte[] Info(IntPtr d,uint i){UIntPtr r;if(clGetDeviceInfo(d,i,UIntPtr.Zero,null,out r)!=0)return new byte[0];var b=new byte[(int)r];return clGetDeviceInfo(d,i,r,b,out r)==0?b:new byte[0];}
  public static string Str(IntPtr d,uint i){return Encoding.ASCII.GetString(Info(d,i)).TrimEnd('\0').Trim();}
  public static ulong Num(IntPtr d,uint i){var b=Info(d,i);return b.Length>=8?BitConverter.ToUInt64(b,0):b.Length>=4?BitConverter.ToUInt32(b,0):0;}
}
public class GDev{public IntPtr Id;public string Name,Vendor,Driver,Ver;public ulong Mem,MaxA;public uint Units,Mhz;public bool Shared,Cpu;}
public class GpuTest:HwTest{
  const string Src=@"
inline uint pat(uint t,uint s,uint i){
 if(t==0)return s; if(t==1)return i*4u+s; if(t==3)return 1u<<((i+s)&31u); if(t==4)return (i&1u)?~s:s;
 uint x=(i+s)*0x9E3779B1u; x^=x>>15; x*=0x85EBCA77u; x^=x>>13; return x*0xC2B2AE3Du;}
__kernel void fillk(__global uint*b,uint t,uint s,uint o,uint v){uint i=(uint)get_global_id(0);b[i]=pat(t,s,o+i)^v;}
__kernel void checkk(__global uint*b,uint t,uint s,uint o,uint v,uint w,__global volatile uint*r){
 uint i=(uint)get_global_id(0);uint e=pat(t,s,o+i)^v,x=b[i];
 if(x!=e){uint n=atomic_inc(&r[0]);if(n<256u){r[4+n*3]=o+i;r[5+n*3]=e;r[6+n*3]=x;}}
 if(w)b[i]=~e;}
__kernel void burn(__global uint*o,uint seed,uint it){
 uint i=(uint)get_global_id(0);uint h=(i+seed)*2654435761u;
 float4 a=(float4)(0.11f,0.23f,0.37f,0.41f)+(float)(i&1023u)*0.0005f,b=a.wzyx*0.9f+0.03f,c=a*0.7f+0.1f,d=b*0.8f+0.05f;
 for(uint k=0;k<it;k++){a=3.97f*a*(1.0f-a);b=3.95f*b*(1.0f-b);c=3.93f*c*(1.0f-c);d=3.91f*d*(1.0f-d);
  a=3.97f*a*(1.0f-a);b=3.95f*b*(1.0f-b);c=3.93f*c*(1.0f-c);d=3.91f*d*(1.0f-d);h=(h^(h>>13))*1540483477u+k;}
 uint4 z=as_uint4(a)^as_uint4(b)*3u^as_uint4(c)*5u^as_uint4(d)*7u;o[i]=h^z.x^z.y*11u^z.z*13u^z.w*17u;}
__kernel void cmpk(__global uint*a,__global uint*b,__global volatile uint*r){uint i=(uint)get_global_id(0);uint x=a[i],y=b[i];if(x!=y){uint n=atomic_inc(&r[0]);if(n<256u){r[4+n*3]=i;r[5+n*3]=y;r[6+n*3]=x;}}}
";
  public List<GDev> Devs=new List<GDev>();public string ClErr="";GDev dv;IntPtr ctx,q,pg,kF,kC,kB,kM,res;
  long alloc,tested,coreN,vramE,coreE;double cover,gflop,vspeed;readonly List<IntPtr> ch=new List<IntPtr>();long chB;long[] segR=new long[0],segW=new long[0];uint[] segX=new uint[0];long[] bits=new long[32];List<string[]> recs=new List<string[]>();
  /* Kind: 0 padrão normal, 1 MATS+, 2 March C- ; Hold: segundos de retenção */
  class P{public string N;public uint T,S;public bool Mi;public long E;public int Runs,Kind,Hold;}List<P> ps=new List<P>();public GlStress Gl;string glInfo="";int prof;
  static readonly string[] Scenes={"Donut","Pixel burn","Tessela","Rotativo"};
  static string EN(int e){switch(e){case -4:return "memória insuficiente (-4)";case -5:return "falta de recursos (-5)";case -6:return "falta de memória do sistema (-6)";case -36:return "a GPU deixou de responder (-36)";case -9999:return "erro interno da GPU NVIDIA (-9999)";default:return "código "+e;}}
  void Ck(int e,string w){if(e!=0)throw new Exception("GPU: "+w+" falhou — "+EN(e)+((e==-36||e==-5||e==-9999)?". O driver pode ter reiniciado; ver Eventos.":""));}
  protected override bool WatchGpu{get{return true;}}
  public GpuTest(){Key="gpu";Name="GPU + VRAM";Icon="gpu";Modes=new[]{"Completo","VRAM","Núcleo","3D","Hard Stress"};
    Opts.Add(new Opt("dev","Placa",270).For(0,1,2));Opts.Add(new Opt("prof","Perfil",130).Add("Rápido",0).Add("Completo",1,true).Add("Caça-BSOD",2).For(0,1));Opts.Add(new Opt("amt","VRAM",80).Add("50%",50).Add("75%",75).Add("85%",85,true).Add("92%",92).For(0,1));
    Opts.Add(new Opt("scene","Cena",120).Add("Donut",0,true).Add("Pixel burn",1).Add("Tessela",2).Add("Rotativo",3).For(4));Opts.Add(new Opt("win","Janela",130).Add("Janela",0,true).Add("Ecrã inteiro",1).For(4));Opts.Add(Dur(2,10,15,20,30,60));
    Tables.Add(new Tbl("Segmentos VRAM","Segmento#55","Intervalo#140","Leitura#60","Escrita#60","Bits errados#90","Estado#60"));Tables.Add(new Tbl("Padrões","Padrão#160","Passagens","Erros","Estado"));Tables.Add(new Tbl("Linhas de dados","Bit","Erros","Byte"));Tables.Add(new Tbl("Erros","Hora","Origem","Endereço virtual","Esperado","Lido","Bits errados"));
    Help="Perfis: Rápido (triagem, 1 passagem), Completo e Caça-BSOD (March C-, MATS+ periódico, stress pulsado e retenção de 5 min com carga: para placas que dão ecrã azul em jogo). Hard Stress: carga 3D máxima, em janela ou ecrã inteiro (Esc para sair). O segmento não identifica o chip de VRAM: para isso use o MATS.";}
  public override void Init(){try{uint n;int e=CL.clGetPlatformIDs(0,null,out n);if(e!=0||n==0)throw new Exception("sem plataformas OpenCL");var pl=new IntPtr[n];CL.clGetPlatformIDs(n,pl,out n);
      bool cpu=App.Dev!="";foreach(var p in pl){uint c;if(CL.clGetDeviceIDs(p,cpu?0xFFFFFFFFul:4ul,0,null,out c)!=0||c==0)continue;var ds=new IntPtr[c];CL.clGetDeviceIDs(p,cpu?0xFFFFFFFFul:4ul,c,ds,out c);
        foreach(var d in ds){var g=new GDev{Id=d,Name=CL.Str(d,0x102B),Vendor=CL.Str(d,0x102C),Driver=CL.Str(d,0x102D),Ver=CL.Str(d,0x102F),Mem=CL.Num(d,0x101F),MaxA=CL.Num(d,0x1010),Units=(uint)CL.Num(d,0x1002),Mhz=(uint)CL.Num(d,0x100C),Shared=CL.Num(d,0x1035)==1};if(g.Vendor.Contains("Advanced Micro")){var b=CL.Str(d,0x4038);if(b!="")g.Name=b;}Devs.Add(g);}}
      if(Devs.Count==0)throw new Exception("nenhuma GPU com OpenCL");}catch(DllNotFoundException){ClErr="OpenCL não está instalado. Instale o driver oficial da placa gráfica.";}catch(Exception ex){ClErr="OpenCL indisponível: "+ex.Message;}
    if(ClErr!="")Log.Add("AVISO",Name,ClErr);Devs=Devs.GroupBy(x=>x.Name+x.Mem+"|"+x.Id).Select(x=>x.First()).OrderBy(x=>x.Shared).ToList();var o=O("dev");foreach(var g in Devs)o.Add(g.Name+(g.Shared?" (integrada)":""),g);if(Devs.Count==0)o.Add("Sem GPU OpenCL (só 3D e Hard Stress)",null);}
  void Open(){int e;ctx=CL.clCreateContext(IntPtr.Zero,1,new[]{dv.Id},IntPtr.Zero,IntPtr.Zero,out e);Ck(e,"criar contexto");q=CL.clCreateCommandQueue(ctx,dv.Id,0,out e);Ck(e,"criar fila");var sp=Marshal.StringToHGlobalAnsi(Src.Replace("\r",""));pg=CL.clCreateProgramWithSource(ctx,1,new[]{sp},null,out e);Ck(e,"criar programa");e=CL.clBuildProgram(pg,1,new[]{dv.Id},"",IntPtr.Zero,IntPtr.Zero);Marshal.FreeHGlobal(sp);
    if(e!=0){var b=new byte[8192];UIntPtr r;CL.clGetProgramBuildInfo(pg,dv.Id,0x1183,(UIntPtr)8192,b,out r);Log.Add("ERRO",Name,Encoding.ASCII.GetString(b).TrimEnd('\0'));Ck(e,"compilar");}
    kF=CL.clCreateKernel(pg,"fillk",out e);Ck(e,"fillk");kC=CL.clCreateKernel(pg,"checkk",out e);Ck(e,"checkk");kB=CL.clCreateKernel(pg,"burn",out e);Ck(e,"burn");kM=CL.clCreateKernel(pg,"cmpk",out e);Ck(e,"cmpk");res=CL.clCreateBuffer(ctx,1,(UIntPtr)4096,IntPtr.Zero,out e);Ck(e,"memória");Zero();}
  void Close(){foreach(var b in ch)CL.clReleaseMemObject(b);ch.Clear();foreach(var k in new[]{kF,kC,kB,kM})if(k!=IntPtr.Zero)CL.clReleaseKernel(k);if(res!=IntPtr.Zero)CL.clReleaseMemObject(res);if(pg!=IntPtr.Zero)CL.clReleaseProgram(pg);if(q!=IntPtr.Zero)CL.clReleaseCommandQueue(q);if(ctx!=IntPtr.Zero)CL.clReleaseContext(ctx);kF=kC=kB=kM=res=pg=q=ctx=IntPtr.Zero;}
  static void A(IntPtr k,uint i,IntPtr v){CL.clSetKernelArg(k,i,(UIntPtr)8,ref v);}static void A(IntPtr k,uint i,uint v){CL.clSetArgU(k,i,(UIntPtr)4,ref v);}
  int Go(IntPtr k,long n){int e=CL.clEnqueueNDRangeKernel(q,k,1,null,new[]{(UIntPtr)(ulong)n},null,0,IntPtr.Zero,IntPtr.Zero);return e!=0?e:CL.clFinish(q);}
  void Zero(){Ck(CL.clEnqueueWriteBuffer(q,res,1,UIntPtr.Zero,(UIntPtr)16,new uint[4],0,IntPtr.Zero,IntPtr.Zero),"limpar contador");}
  uint[] Res(){var r=new uint[1024];Ck(CL.clEnqueueReadBuffer(q,res,1,UIntPtr.Zero,(UIntPtr)4096,r,0,IntPtr.Zero,IntPtr.Zero),"ler resultado");if(r[0]!=0)Zero();return r;}
  int Fill(int c,P p,uint s,uint inv){A(kF,0,ch[c]);A(kF,1,p.T);A(kF,2,s);A(kF,3,(uint)(c*(chB/4)));A(kF,4,inv);return Go(kF,chB/4);}
  uint[] Chk(int c,P p,uint s,uint inv,uint wr){if(App.Inject&&c==1)Ck(CL.clEnqueueWriteBuffer(q,ch[c],1,(UIntPtr)0x5000,(UIntPtr)4,new uint[]{0xDEADBEEF},0,IntPtr.Zero,IntPtr.Zero),"autoteste");A(kC,0,ch[c]);A(kC,1,p.T);A(kC,2,s);A(kC,3,(uint)(c*(chB/4)));A(kC,4,inv);A(kC,5,wr);A(kC,6,res);Ck(Go(kC,chB/4),"verificar VRAM");return Res();}
  protected override void Run(){dv=O("dev").Val as GDev;alloc=tested=coreN=vramE=coreE=0;cover=gflop=vspeed=0;segR=segW=new long[0];segX=new uint[0];bits=new long[32];recs=new List<string[]>();ps=new List<P>();glInfo="";double tot=I("dur")*60.0;var sw=Stopwatch.StartNew();prof=I("prof");
    if(Mode==3||Mode==4){Run3D(tot,Mode==4);return;}if(dv==null)throw new Skip(ClErr==""?"Nenhuma GPU disponível.":ClErr);Sensors.GpuHint=dv.Vendor+" "+dv.Name;
    try{Phase="A abrir a GPU";Open();
      if(Mode==2)Burn(sw,0,tot,0,1,false);
      else{Alloc();if(Mode==1)Vram(sw,tot,0,1,false);else{double f=prof==0?.3:prof==2?.15:.3;Burn(sw,0,tot*f,0,f,prof==2);if(!cancel)Vram(sw,tot,f,1,true);}}
      if(Errors>0)Verdict=(vramE>0?vramE+" erro(s) de VRAM. ":"")+(coreE>0?coreE+" erro(s) de cálculo do núcleo.":"");else if(!cancel)Verdict="Sem erros"+(alloc>0?" em "+Fmt.Bytes(alloc)+" de VRAM":"")+(Mode!=2?" (perfil "+O("prof").Items[prof]+")":"")+(prof==0&&Mode!=2?". Triagem rápida: não certifica a VRAM":"");
    }finally{try{Close();}catch{}Rows();}}
  void Alloc(){Phase="A reservar VRAM";chB=(long)Math.Min(128ul<<20,dv.MaxA)&~4095L;double lim=dv.Mem*(I("amt")/100.0);if(dv.Shared||dv.Cpu)lim=Math.Min(lim,W32.Mem().avail*(App.Dev!=""?.2:.5));int n=(int)Math.Max(1,Math.Min(4096,lim/chB));var p=new P{T=0};
    for(int i=0;i<n&&!cancel;i++){int e;var b=CL.clCreateBuffer(ctx,1,(UIntPtr)(ulong)chB,IntPtr.Zero,out e);if(e!=0)break;ch.Add(b);e=Fill(i,p,0,0);if(e!=0){if(e!=-4&&e!=-5&&e!=-6)Ck(e,"reservar VRAM");CL.clReleaseMemObject(b);ch.RemoveAt(i);break;}alloc+=chB;PhaseInfo=Fmt.Bytes(alloc);}
    if(ch.Count==0&&!cancel)throw new Skip("O driver não cedeu VRAM para o teste.");segR=new long[ch.Count];segW=new long[ch.Count];segX=new uint[ch.Count];Log.Add("INFO",Name,"VRAM reservada: "+Fmt.Bytes(alloc)+" de "+Fmt.Bytes(dv.Mem));}
  void Note(string src,uint a,uint e,uint g){if(recs.Count<500)recs.Add(new[]{DateTime.Now.ToString("HH:mm:ss"),src,"0x"+((ulong)a*4).ToString("X"),e.ToString("X8"),g.ToString("X8"),(e^g).ToString("X8")});}
  /// <summary>Regista os erros de uma verificação (w = já classificados como de escrita).</summary>
  void Bad(int c,P p,uint[] r,long w){long rd=(long)r[0]-w;segW[c]+=w;segR[c]+=rd;vramE+=r[0];p.E+=r[0];AddErr(r[0]);for(int i=0;i<Math.Min(256,(int)Math.Min(r[0],256));i++){uint x=r[5+i*3]^r[6+i*3];segX[c]|=x;for(int j=0;j<32;j++)if((x>>j&1)!=0)bits[j]++;Note("VRAM",r[4+i*3],r[5+i*3],r[6+i*3]);}Log.Add("ERRO",Name,r[0]+" erro(s) no segmento "+c+" com "+p.N);}
  void Vram(Stopwatch sw,double tot,double a,double b,bool mix){
    ps=new List<P>{new P{N="Endereço próprio",T=1},new P{N="Tudo a 0 / 1",T=0,S=0,Mi=true},new P{N="Aleatório",T=2,S=1}};
    if(prof>=1)ps.AddRange(new[]{new P{N="Xadrez 55/AA",T=0,S=0x55555555,Mi=true},new P{N="Bit a andar",T=3,Mi=true},new P{N="Alternado por palavra",T=4,Mi=true},new P{N="Aleatório invertido",T=2,S=7,Mi=true},new P{N="Retenção claro (tudo a 1)",T=0,S=0xFFFFFFFF,Hold=10},new P{N="Retenção escuro (tudo a 0)",T=0,S=0,Hold=10}});
    if(prof==2){ps.Insert(0,new P{N="MATS+ (periódico)",Kind=1});ps.Add(new P{N="March C-",Kind=2});ps.Add(new P{N="MATS+ (repetição)",Kind=1});ps.Add(new P{N="Retenção 5 min tudo a 1 (com carga)",T=0,S=0xFFFFFFFF,Hold=300});ps.Add(new P{N="Retenção 5 min aleatório (com carga)",T=2,S=3,Hold=300});}
    int pass=0;double t0=sw.Elapsed.TotalSeconds;Func<bool> more=()=>prof==0?pass==0:pass==0||sw.Elapsed.TotalSeconds<tot;
    while(!cancel&&more()){int k=0;foreach(var p in ps){if(cancel||pass>0&&sw.Elapsed.TotalSeconds>=tot)break;uint s=p.T==2||p.T==3?p.S+(uint)pass*7919u:p.S;Phase="Passagem "+(pass+1)+": "+p.N;int st=p.Kind==2?6:p.Kind==1?3:p.Mi?3:2;
        Action<int,int> pr=(z,c)=>{double f=(k+(z+c/(double)ch.Count)/st)/ps.Count;cover=Math.Max(cover,pass>0?100:100*f);double tm=(sw.Elapsed.TotalSeconds-t0)/Math.Max(1,tot-t0);Progress=a+(b-a)*Math.Min(.995,pass==0?Math.Max(f*.9,Math.Min(tm,.95)):tm);if(c%4==0)Rows();};
        var tm0=Stopwatch.StartNew();long by=0;
        if(p.Kind>0){March(p,pr,ref by);if(!cancel)p.Runs++;k++;vspeed=by/Math.Max(.05,tm0.Elapsed.TotalSeconds);Rows();if(prof==2&&mix&&!cancel){Phase="Stress pulsado";Burn(sw,sw.Elapsed.TotalSeconds,sw.Elapsed.TotalSeconds+30,-1,-1,true);}continue;}
        PhaseInfo="a escrever";for(int c=0;c<ch.Count&&!cancel;c++){Ck(Fill(c,p,s,0),"escrever VRAM");by+=chB;pr(0,c);}
        if(p.Hold>0&&!cancel){PhaseInfo="a manter "+(p.Hold>=60?p.Hold/60+" min":p.Hold+" s")+(mix||p.Hold>=60?" com carga":"");double u=sw.Elapsed.TotalSeconds+p.Hold;if(mix||p.Hold>=60){Burn(sw,sw.Elapsed.TotalSeconds,u,-1,-1,p.Hold>=60);}else Sleep(p.Hold*1000);PhaseInfo="a verificar";tm0.Restart();by=0;}
        for(int z=0;z<(p.Mi?2:1);z++){PhaseInfo=z==0?"a verificar":"a verificar o inverso";for(int c=0;c<ch.Count&&!cancel;c++){var r=Chk(c,p,s,z==0?0:0xFFFFFFFF,0);by+=chB;tested+=chB;
            if(r[0]>0){if(ch.Count>1)Chk0((c+1)%ch.Count);var r2=Chk(c,p,s,z==0?0:0xFFFFFFFF,0);Bad(c,p,r,Math.Min(r[0],r2[0]));}
            if(p.Mi&&z==0)Ck(Fill(c,p,s,0xFFFFFFFF),"inverter VRAM");pr(1+z,c);vspeed=by/Math.Max(.05,tm0.Elapsed.TotalSeconds);}}
        if(!cancel)p.Runs++;k++;Rows();}if(!cancel)pass++;}}
  /// <summary>MATS+ e March C- por elementos (ler valor esperado e escrever o inverso em cada palavra).
  /// A ordem é seguida entre segmentos; dentro de um segmento a GPU trabalha em paralelo, como no MATS dos fabricantes.</summary>
  void March(P p,Action<int,int> pr,ref long by){var z0=new P{T=0,S=0};int n=ch.Count;
    Action<int,bool,uint> elem=(stage,up,val)=>{PhaseInfo="elemento "+(stage)+(up?" ↑":" ↓");for(int i=0;i<n&&!cancel;i++){int c=up?i:n-1-i;var r=Chk(c,z0,0,val,1);tested+=chB;if(r[0]>0)Bad(c,p,r,0);pr(stage,i);}};
    PhaseInfo="a escrever zeros";for(int c=0;c<n&&!cancel;c++){Ck(Fill(c,z0,0,0),"escrever VRAM");pr(0,c);}by+=chB*n;
    if(p.Kind==1){elem(1,true,0);elem(2,false,0xFFFFFFFF);by+=2*chB*n;}
    else{elem(1,true,0);elem(2,true,0xFFFFFFFF);elem(3,false,0);elem(4,false,0xFFFFFFFF);
      PhaseInfo="leitura final";for(int c=0;c<n&&!cancel;c++){var r=Chk(c,z0,0,0,0);tested+=chB;if(r[0]>0)Bad(c,p,r,0);pr(5,c);}by+=5*chB*n;}}
  /* le outro bloco para esvaziar a cache antes de repetir a leitura */
  void Chk0(int c){A(kM,0,ch[c]);A(kM,1,ch[c]);A(kM,2,res);Go(kM,chB/4);Res();}
  /// <summary>Carga no núcleo com verificação dos resultados; pulse = alterna 8 s de carga e 4 s de repouso (picos de corrente na VRM).</summary>
  void Burn(Stopwatch sw,double from,double to,double a,double b,bool pulse){int e;const int N=1<<18;var o=CL.clCreateBuffer(ctx,1,(UIntPtr)(N*4),IntPtr.Zero,out e);Ck(e,"memória");var rf=CL.clCreateBuffer(ctx,1,(UIntPtr)(N*4),IntPtr.Zero,out e);Ck(e,"memória");
    try{if(a>=0){Phase=pulse?"Stress pulsado no núcleo":"Carga no núcleo";PhaseInfo="a calibrar";}uint it=32;double ms;Action<IntPtr> run=t=>{A(kB,0,t);A(kB,1,12345u);A(kB,2,it);Ck(Go(kB,N),"cálculo");};run(rf);while(true){var w=Stopwatch.StartNew();run(rf);ms=w.Elapsed.TotalMilliseconds;if(ms>70||it>=1u<<20||cancel)break;it=(uint)Math.Min(1<<20,it*Math.Max(1.5,Math.Min(8,100/Math.Max(1,ms))));}
      run(rf);if(a>=0)PhaseInfo="cálculo verificado";double last=0;long bad=0;while(!cancel&&sw.Elapsed.TotalSeconds<to){
        if(pulse&&(sw.Elapsed.TotalSeconds-from)%12>8){if(a>=0)PhaseInfo="pulso: repouso";Thread.Sleep(50);continue;}else if(pulse&&a>=0)PhaseInfo="pulso: carga";
        var w=Stopwatch.StartNew();run(o);ms=w.Elapsed.TotalMilliseconds;if(App.Inject&&coreN%20==19)CL.clEnqueueWriteBuffer(q,o,1,(UIntPtr)64,(UIntPtr)4,new uint[]{1},0,IntPtr.Zero,IntPtr.Zero);A(kM,0,o);A(kM,1,rf);A(kM,2,res);Ck(Go(kM,N),"comparar");var r=Res();coreN++;gflop=N*(double)it*8*4*3/ms/1e6;
        if(r[0]>0){bad++;coreE+=r[0];AddErr(r[0]);for(int i=0;i<Math.Min(16,(int)Math.Min(r[0],16));i++)Note("Núcleo",r[4+i*3],r[5+i*3],r[6+i*3]);if(bad<=20)Log.Add("ERRO",Name,r[0]+" resultado(s) errado(s) no núcleo da GPU");}
        if(a>=0)Progress=a+(b-a)*(sw.Elapsed.TotalSeconds-from)/Math.Max(1,to-from);if(sw.Elapsed.TotalSeconds-last>.5){last=sw.Elapsed.TotalSeconds;Rows();}}
    }finally{CL.clReleaseMemObject(o);CL.clReleaseMemObject(rf);}}
  /// <summary>3D (artefactos, janela leve) ou Hard Stress (carga máxima, cenas pesadas, janela ou ecrã inteiro, dados no ecrã).</summary>
  void Run3D(double tot,bool hard){Phase=hard?"Hard Stress GPU":"Teste 3D";PhaseInfo="a abrir a janela";Exception ex=null;var g=new GlStress{Total=tot,Hard=hard,Scene=hard?I("scene"):0,Full=hard&&I("win")==1};Gl=g;
    g.Bad=(d,n)=>{coreE+=1;AddErr(1);if(n<=20)Log.Add("ERRO",Name,"Imagem 3D diferente da referência em "+d+" pixels (artefactos)");Note("3D",0,0,(uint)d);};
    if(hard)g.Overlay=()=>{var s=Sensors.Now;var n=Nv;double mem=n!=null&&!double.IsNaN(n.MemUsed)?n.MemUsed:s.GpuMem;double w=n!=null&&!double.IsNaN(n.Power)?n.Power:s.GpuP;double t=n!=null&&!double.IsNaN(n.Temp)?n.Temp:s.GpuT;
      return "HARD STRESS · "+Scenes[g.CurScene]+" · "+g.Fps.ToString("0")+" FPS · "+Fmt.N(t,"0"," °C")+" · "+Fmt.N(w,"0"," W")+" · VRAM "+Fmt.N(mem,"0"," MB")+" · resta "+Fmt.Time(TimeSpan.FromSeconds(Math.Max(0,tot*(1-g.Prog))))+"   (Esc sai)";};
    var t2=new Thread(()=>{try{Application.Run(g);}catch(Exception e){ex=e;}}){IsBackground=true};t2.SetApartmentState(ApartmentState.STA);t2.Start();
    while(!t2.Join(200)){if(cancel)g.Quit=true;glInfo=g.Info;coreN=g.Frames;Progress=g.Prog;PhaseInfo=g.Fps>0?(hard?Scenes[g.CurScene]+" · ":"")+g.Fps.ToString("0")+" FPS, "+g.Checks+" imagens comparadas":"a preparar";}
    Gl=null;if(ex==null)ex=g.Ex;if(ex!=null)throw new Exception("3D: "+ex.Message);if(g.UserClosed&&!cancel)Stop("Janela 3D fechada");
    if(coreE==0&&!cancel)Verdict=(hard?"Hard Stress sem falhas: ":"Sem artefactos: ")+g.Checks+" imagens comparadas, média "+(g.Frames/Math.Max(1,tot)).ToString("0")+" FPS ("+g.Info+")";}
  void Rows(){var t=recs.ToArray();SetRows(0,segR.Select((e,i)=>new[]{i.ToString(),Fmt.Bytes(i*(double)chB)+" – "+Fmt.Bytes((i+1)*(double)chB),e.ToString(),segW[i].ToString(),segX[i]==0?"—":segX[i].ToString("X8"),e+segW[i]>0?"ERRO":cover>0?"OK":"Em teste"}));SetRows(1,ps.Select(p=>new[]{p.N,p.Runs.ToString(),p.E.ToString(),p.E>0?"ERRO":p.Runs>0?"OK":"Por fazer"}));SetRows(2,bits.Select((v,i)=>new{v,i}).Where(x=>x.v>0).Select(x=>new[]{"D"+x.i,x.v.ToString(),"byte "+x.i/8}));SetRows(3,t);}
  public override List<CardV> Cards(){var s=Sensors.Now;var n=Nv;bool lim=GpuThr!=null&&GpuThr.Found!="";double clk=n!=null&&!double.IsNaN(n.Clock)?n.Clock:s.GpuC;
    if(Mode>=3)return new List<CardV>{new CardV("FPS",Gl!=null&&Gl.Fps>0?Gl.Fps.ToString("0"):"—"),new CardV("IMAGENS",Gl!=null?Gl.Checks.ToString():"—"),new CardV("ARTEFACTOS",coreE.ToString(),coreE>0?2:coreN==0?0:1),new CardV("CARGA GPU",Fmt.N(s.GpuL,"0","%")),new CardV("TEMPERATURA",Fmt.N(s.GpuT,"0"," °C"),s.GpuT>=90?2:s.GpuT>=83?3:0),new CardV("HOT SPOT",Fmt.N(s.GpuHot,"0"," °C"),s.GpuHot>=100?3:0),new CardV("POTÊNCIA",Fmt.N(n!=null&&!double.IsNaN(n.Power)?n.Power:s.GpuP,"0"," W")),new CardV(lim?"FREQ. (LIMITADA)":"FREQUÊNCIA",Fmt.N(clk,"0"," MHz"),lim?3:0)};
    return new List<CardV>{new CardV("ALOCADO",alloc==0?"—":Fmt.Bytes(alloc)),new CardV("TESTADO",Fmt.Bytes(tested)),new CardV("COBERTURA",cover==0?"—":cover.ToString("0")+"%"),new CardV("ERROS VRAM",vramE.ToString(),vramE>0?2:State==St.Parado||alloc==0?0:1),new CardV("ERROS NÚCLEO",coreE.ToString(),coreE>0?2:coreN==0?0:1),new CardV("TEMPERATURA",Fmt.N(s.GpuT,"0"," °C"),s.GpuT>=90?2:s.GpuT>=83?3:0),new CardV("POTÊNCIA",Fmt.N(s.GpuP,"0"," W")),new CardV(lim?"FREQ. (LIMITADA)":"FREQUÊNCIA",Fmt.N(clk,"0"," MHz"),lim?3:0)};}
  public override List<string[]> Details(){var d=O("dev").Val as GDev;var l=new List<string[]>();if(d!=null){l.Add(new[]{"Placa",d.Name});l.Add(new[]{"VRAM",Fmt.Bytes(d.Mem)+(d.Shared?" (partilhada)":"")});l.Add(new[]{"Driver",d.Driver});l.Add(new[]{"OpenCL",d.Ver.Replace("OpenCL ","")});l.Add(new[]{"Unidades",d.Units+" a "+d.Mhz+" MHz"});}else l.Add(new[]{"OpenCL","indisponível"});if(glInfo!="")l.Add(new[]{"OpenGL",glInfo});
    l.Add(new[]{"Vel. VRAM",vspeed==0?"—":Fmt.Bytes(vspeed)+"/s"});l.Add(new[]{"Cálculo",gflop==0?"—":gflop.ToString("0",App.Pt)+" GFLOPS"});l.Add(new[]{"Hot spot",Fmt.N(Sensors.Now.GpuHot,"0"," °C")});l.Add(new[]{"Ventoinha",Fmt.N(Sensors.Now.GpuFan,"0"," RPM")});
    var n=Nv;if(n!=null){l.Add(new[]{"Freq. atual/máx",Fmt.N(n.Clock,"0","")+" / "+Fmt.N(n.MaxClock,"0"," MHz")});l.Add(new[]{"Pot./limite",Fmt.N(n.Power,"0","")+" / "+Fmt.N(n.Limit,"0"," W")});l.Add(new[]{"Limitação NVIDIA",NvSmi.All(n.Reasons)});}else if(NvSmi.Exe==null)l.Add(new[]{"nvidia-smi","não encontrado (só NVIDIA)"});
    l.Add(new[]{"Limitação",ThrText(GpuThr)});return l;}
}
/* Janela OpenGL: teste 3D (ray marching com comparação de imagens) e Hard Stress (cenas pesadas, janela ou ecrã inteiro, dados no ecrã) */
public class GlStress:Form{
  [StructLayout(LayoutKind.Sequential)]struct PFD{public ushort size,ver;public uint flags;public byte type,color,r,rs,g,gs,b,bs,a,as_,ac,ar,ag,ab,aa,depth,sten,aux,layer,res;public uint lm,vm,dm;}
  [DllImport("gdi32")]static extern int ChoosePixelFormat(IntPtr d,ref PFD p);[DllImport("gdi32")]static extern bool SetPixelFormat(IntPtr d,int f,ref PFD p);[DllImport("gdi32")]static extern bool SwapBuffers(IntPtr d);
  [DllImport("user32")]static extern IntPtr GetDC(IntPtr h);
  [DllImport("opengl32")]static extern IntPtr wglCreateContext(IntPtr d);[DllImport("opengl32")]static extern bool wglMakeCurrent(IntPtr d,IntPtr c);[DllImport("opengl32")]static extern bool wglDeleteContext(IntPtr c);[DllImport("opengl32",CharSet=CharSet.Ansi)]static extern IntPtr wglGetProcAddress(string n);
  [DllImport("opengl32")]static extern IntPtr glGetString(uint n);[DllImport("opengl32")]static extern void glViewport(int x,int y,int w,int h);[DllImport("opengl32")]static extern void glRecti(int a,int b,int c,int d);[DllImport("opengl32")]static extern void glFinish();[DllImport("opengl32")]static extern uint glGetError();[DllImport("opengl32")]static extern void glPixelStorei(uint a,int b);
  [DllImport("opengl32")]static extern void glReadPixels(int x,int y,int w,int h,uint f,uint t,byte[] d);
  [DllImport("opengl32")]static extern void glClear(uint m);[DllImport("opengl32")]static extern void glClearColor(float r,float g,float b,float a);[DllImport("opengl32")]static extern void glEnable(uint c);[DllImport("opengl32")]static extern void glDisable(uint c);
  [DllImport("opengl32")]static extern void glEnableClientState(uint a);[DllImport("opengl32")]static extern void glVertexPointer(int s,uint t,int st,IntPtr p);[DllImport("opengl32")]static extern void glDrawElements(uint m,int n,uint t,IntPtr i);
  delegate uint D1(uint t);delegate uint D0();delegate void DS(uint s,int n,string[] a,IntPtr l);delegate void DU(uint s);delegate void DA(uint p,uint s);delegate int DL(uint p,[MarshalAs(UnmanagedType.LPStr)]string n);delegate void DF(int l,float a);delegate void DF2(int l,float a,float b);delegate void DIv(uint s,uint n,out int v);delegate void DLg(uint s,int m,out int l,byte[] b);delegate bool DSw(int i);
  delegate void DGen(int n,uint[] b);delegate void DBind(uint t,uint b);delegate void DData(uint t,IntPtr s,IntPtr d,uint u);
  static T G<T>(string n)where T:class{var p=wglGetProcAddress(n);if(p==IntPtr.Zero)throw new Exception("função OpenGL em falta: "+n);return Marshal.GetDelegateForFunctionPointer(p,typeof(T)) as T;}
  /* Donut: ray marching de um toro com relevo (cores EletroPix) */
  const string FS0=@"#version 120
uniform float t; uniform vec2 r;
float map(vec3 p){vec3 q=p;q.xz=mat2(cos(t),-sin(t),sin(t),cos(t))*q.xz;q.xy=mat2(cos(t*.7),-sin(t*.7),sin(t*.7),cos(t*.7))*q.xy;vec2 k=vec2(length(q.xz)-1.15,q.y);float d=length(k)-.47;float a=atan(q.z,q.x),b=atan(k.y,k.x);
 float h=0.;for(int i=1;i<7;i++){float f=float(i)*7.;h+=sin(a*f+b*3.+t)*cos(b*f-t*.5)/f;}return d-h*.12;}
void main(){vec2 u=(gl_FragCoord.xy*2.-r)/r.y;vec3 o=vec3(0,0,-3.6),d=normalize(vec3(u,1.9));float s=0.;int i;for(i=0;i<72;i++){float h=map(o+d*s);if(h<.002||s>7.)break;s+=h*.6;}
 vec3 c=vec3(.04,.07,.09)*(1.2-length(u)*.4);if(s<7.){vec3 p=o+d*s;vec2 e=vec2(.004,0);vec3 n=normalize(vec3(map(p+e.xyy)-map(p-e.xyy),map(p+e.yxy)-map(p-e.yxy),map(p+e.yyx)-map(p-e.yyx)));float l=max(dot(n,normalize(vec3(.6,.8,-.7))),0.);float f=pow(1.-max(dot(n,-d),0.),3.);
  vec3 b=mix(vec3(.05,.49,.25),vec3(.96,.75,.18),.5+.5*sin(n.x*4.+n.y*3.));c=b*(.14+l*.9)+f*vec3(1.,.54,.1)*.6+pow(l,40.)*.6;}gl_FragColor=vec4(c,1);}";
  /* Pixel burn: plasma com muitas camadas por pixel, desenhado várias vezes por imagem (taxa de preenchimento) */
  const string FS1=@"#version 120
uniform float t; uniform vec2 r;
void main(){vec2 u=(gl_FragCoord.xy*2.-r)/r.y;float a=0.;
 for(int i=0;i<56;i++){float f=float(i)*.37+1.;vec2 p=u*f+vec2(sin(t*.7+f),cos(t*.5+f*1.3));a+=sin(p.x+sin(p.y*1.7+t))*cos(p.y-cos(p.x*1.3-t))/f;}
 vec2 g=abs(fract(u*10.+a*.25)-.5);float l=smoothstep(.46,.5,max(g.x,g.y));
 vec3 c=mix(vec3(.03,.05,.07),mix(vec3(.96,.75,.18),vec3(.05,.49,.25),.5+.5*sin(a*3.+t)),.3+.7*clamp(abs(a),0.,1.))+l*vec3(.25,.71,1.)*.55;gl_FragColor=vec4(c,1);}";
  /* Tessela: malha de ~2,4 milhões de triângulos deformada no vertex shader (carga de geometria) */
  const string VS2=@"#version 120
uniform float t; uniform vec2 r; varying vec3 n; varying float h;
vec3 P(vec2 q){float a=q.x*6.2831853,b=q.y*6.2831853;float d=0.;for(int i=1;i<9;i++){float f=float(i);d+=sin(a*f*3.+t*f*.3)*cos(b*f*2.-t*.7)/f;}h=d;float R=1.15,rr=.45+d*.07;return vec3((R+rr*cos(b))*cos(a),rr*sin(b),(R+rr*cos(b))*sin(a));}
void main(){vec2 q=gl_Vertex.xy;float e=.0012;vec3 px=P(q+vec2(e,0)),py=P(q+vec2(0,e)),p=P(q);
 float c=cos(t*.4),s=sin(t*.4),c2=cos(t*.27+.6),s2=sin(t*.27+.6);mat3 m=mat3(c,0.,-s,0.,1.,0.,s,0.,c)*mat3(1.,0.,0.,0.,c2,s2,0.,-s2,c2);
 n=m*cross(px-p,py-p);vec3 w=m*p;w.z+=3.4;gl_Position=vec4(w.x*1.7*r.y/r.x,w.y*1.7,(w.z-2.)*.25*w.z,w.z);}";
  const string FS2=@"#version 120
varying vec3 n; varying float h;
void main(){vec3 N=normalize(n);float l=abs(dot(N,normalize(vec3(.5,.8,-.6))));vec3 b=mix(vec3(.05,.49,.25),vec3(.96,.75,.18),.5+.5*sin(h*9.));gl_FragColor=vec4(b*(.12+.88*l)+pow(l,30.)*.45,1);}";
  public double Total=60,Prog,Fps;public long Frames;public int Checks,Scene,CurScene;public bool Hard,Full;public string Info="";public volatile bool Quit;public bool UserClosed;public Exception Ex;public Action<int,int> Bad;public Func<string> Overlay;public byte[] LastFrame;public int FW,FH;
  IntPtr dc,rc;readonly uint[] pr=new uint[3];readonly int[] uT=new int[3],uR=new int[3];readonly Dictionary<int,byte[]> rf=new Dictionary<int,byte[]>();int W0=960,H0=600,badN,nIdx;Form ov;Label ovl;DU use;
  public GlStress(){Text=App.Name+" — teste 3D (feche a janela ou carregue em Esc para parar)";FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;KeyPreview=true;BackColor=Color.Black;
    SetStyle(ControlStyles.Opaque|ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint,true);SetStyle(ControlStyles.OptimizedDoubleBuffer,false);ClientSize=new Size(W0,H0);
    KeyDown+=(o,e)=>{if(e.KeyCode==Keys.Escape){UserClosed=true;Quit=true;}};}
  protected override void OnLoad(EventArgs e){base.OnLoad(e);if(Hard){Text=App.Name+" — Hard Stress (Esc para parar)";if(Full){FormBorderStyle=FormBorderStyle.None;Bounds=Screen.FromPoint(Cursor.Position).Bounds;TopMost=true;}else{var wa=Screen.FromPoint(Cursor.Position).WorkingArea;ClientSize=new Size(Math.Min(1280,wa.Width-40),Math.Min(720,wa.Height-80));CenterToScreen();}}}
  protected override CreateParams CreateParams{get{var c=base.CreateParams;c.ClassStyle|=0x20;return c;}}
  protected override void OnPaint(PaintEventArgs e){}protected override void OnPaintBackground(PaintEventArgs e){}
  protected override void OnFormClosing(FormClosingEventArgs e){if(!Quit){UserClosed=true;Quit=true;e.Cancel=true;}base.OnFormClosing(e);}
  protected override void OnShown(EventArgs e){base.OnShown(e);BeginInvoke(new Action(Loop));}
  void Loop(){try{Setup();var sw=Stopwatch.StartNew();double l=0,lc=-99,lo=0;long lf=0;while(!Quit&&sw.Elapsed.TotalSeconds<Total){double t=sw.Elapsed.TotalSeconds;
        CurScene=Scene==3?(int)(t/60)%3:Scene;
        if(t-lc>5){lc=t;Draw(CurScene,1.234f);var b=new byte[W0*H0*4];glReadPixels(0,0,W0,H0,0x1908,0x1401,b);LastFrame=b;FW=W0;FH=H0;if(App.Inject&&Checks==2)for(int z=0;z<400;z++)b[z]^=0x80;byte[] r0;if(!rf.TryGetValue(CurScene,out r0)){rf[CurScene]=b;}else{Checks++;int d=0;for(int i=0;i<b.Length;i+=4)if(Math.Abs(b[i]-r0[i])>2||Math.Abs(b[i+1]-r0[i+1])>2||Math.Abs(b[i+2]-r0[i+2])>2)d++;if(d>0)Bad(d,++badN);}}
        Draw(CurScene,(float)t*.5f);SwapBuffers(dc);glFinish();Frames++;var er=glGetError();if(er!=0)throw new Exception("erro OpenGL 0x"+er.ToString("X")+" (a GPU pode ter reiniciado)");if(t-l>1){Fps=(Frames-lf)/(t-l);l=t;lf=Frames;}Prog=t/Total;
        if(ov!=null&&t-lo>.5){lo=t;try{ovl.Text=Overlay();ov.Location=PointToScreen(new Point(12,12));}catch{}}Application.DoEvents();}
    }catch(Exception e){Ex=e;}finally{if(rc!=IntPtr.Zero){wglMakeCurrent(IntPtr.Zero,IntPtr.Zero);wglDeleteContext(rc);}if(ov!=null)try{ov.Close();}catch{}Quit=true;Close();}}
  void Draw(int s,float t){glViewport(0,0,W0,H0);use(pr[s]);fT(uT[s],t);fR(uR[s],W0,H0);
    if(s==2){glEnable(0x0B71);glClearColor(.04f,.07f,.09f,1);glClear(0x4100);for(int k=0;k<(Hard?2:1);k++)glDrawElements(4,nIdx,0x1405,IntPtr.Zero);glDisable(0x0B71);}
    else for(int k=0;k<(s==1&&Hard?4:1);k++)glRecti(-1,-1,1,1);}
  DF fT;DF2 fR;readonly List<object> keep=new List<object>();
  uint Prog2(string vs,string fs){var cs=G<D1>("glCreateShader");var cp=G<D0>("glCreateProgram");var ss=G<DS>("glShaderSource");var co=G<DU>("glCompileShader");var at=G<DA>("glAttachShader");var ln=G<DU>("glLinkProgram");var iv=G<DIv>("glGetShaderiv");var lg=G<DLg>("glGetShaderInfoLog");keep.AddRange(new object[]{cs,cp,ss,co,at,ln,iv,lg});
    uint p=cp();foreach(var x in new[]{new object[]{0x8B31u,vs},new object[]{0x8B30u,fs}}){if(x[1]==null)continue;uint s=cs((uint)x[0]);ss(s,1,new[]{((string)x[1]).Replace("\r","")},IntPtr.Zero);co(s);int ok;iv(s,0x8B81,out ok);if(ok==0){var b=new byte[2048];int n;lg(s,2048,out n,b);throw new Exception("shader: "+Encoding.ASCII.GetString(b,0,Math.Max(0,n)));}at(p,s);}ln(p);return p;}
  void Setup(){W0=ClientSize.Width;H0=ClientSize.Height;dc=GetDC(Handle);var p=new PFD{size=40,ver=1,flags=0x25,color=32,depth=24};int f=ChoosePixelFormat(dc,ref p);if(f==0||!SetPixelFormat(dc,f,ref p))throw new Exception("formato de imagem não suportado");rc=wglCreateContext(dc);if(rc==IntPtr.Zero||!wglMakeCurrent(dc,rc))throw new Exception("não foi possível iniciar o OpenGL");
    Info=Marshal.PtrToStringAnsi(glGetString(0x1F01));use=G<DU>("glUseProgram");var ul=G<DL>("glGetUniformLocation");fT=G<DF>("glUniform1f");fR=G<DF2>("glUniform2f");keep.AddRange(new object[]{use,ul,fT,fR});
    pr[0]=Prog2(null,FS0);if(Hard){pr[1]=Prog2(null,FS1);if(Scene==2||Scene==3){pr[2]=Prog2(VS2,FS2);Mesh();}else pr[2]=pr[0];}else pr[1]=pr[2]=pr[0];
    for(int i=0;i<3;i++){uT[i]=ul(pr[i],"t");uR[i]=ul(pr[i],"r");}try{G<DSw>("wglSwapIntervalEXT")(0);}catch{}glPixelStorei(0xD05,1);
    if(Hard&&Overlay!=null){ov=new Form{FormBorderStyle=FormBorderStyle.None,ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,BackColor=UI.C(0x0B1117),Opacity=.88,Size=new Size(Math.Min(W0-24,820),30),TopMost=Full};
      ovl=new Label{Dock=DockStyle.Fill,ForeColor=UI.Amarelo,Font=UI.Mono,TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(10,0,0,0),Text="HARD STRESS"};ov.Controls.Add(ovl);ov.Location=PointToScreen(new Point(12,12));ov.Show(this);Activate();}}
  /// <summary>Malha de 1536 × 768 vértices (cerca de 2,4 milhões de triângulos, desenhada 2 vezes por imagem) guardada na placa (VBO).</summary>
  void Mesh(){const int U=1536,V=768;var gen=G<DGen>("glGenBuffers");var bind=G<DBind>("glBindBuffer");var data=G<DData>("glBufferData");keep.AddRange(new object[]{gen,bind,data});
    var vx=new float[U*V*2];for(int j=0;j<V;j++)for(int i=0;i<U;i++){vx[(j*U+i)*2]=i/(float)(U-1);vx[(j*U+i)*2+1]=j/(float)(V-1);}
    var ix=new uint[(U-1)*(V-1)*6];int k=0;for(int j=0;j<V-1;j++)for(int i=0;i<U-1;i++){uint a=(uint)(j*U+i),b=a+1,c=a+U,d=c+1;ix[k++]=a;ix[k++]=b;ix[k++]=c;ix[k++]=b;ix[k++]=d;ix[k++]=c;}nIdx=k;
    var bs=new uint[2];gen(2,bs);var h1=GCHandle.Alloc(vx,GCHandleType.Pinned);var h2=GCHandle.Alloc(ix,GCHandleType.Pinned);
    try{bind(0x8892,bs[0]);data(0x8892,(IntPtr)(vx.Length*4),h1.AddrOfPinnedObject(),0x88E4);bind(0x8893,bs[1]);data(0x8893,(IntPtr)(ix.Length*4),h2.AddrOfPinnedObject(),0x88E4);}finally{h1.Free();h2.Free();}
    glEnableClientState(0x8074);glVertexPointer(2,0x1406,0,IntPtr.Zero);}
}
}
