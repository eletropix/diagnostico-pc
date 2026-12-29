// Componentes visuais com o layout EletroPix (o mesmo da app "Devia Corte"):
// só cores do logótipo, modo escuro por predefinição e modo claro opcional.
// Desenvolvido por eletropix.pt
using System;using System.Collections.Generic;using System.Drawing;using System.Drawing.Drawing2D;using System.Drawing.Text;using System.IO;using System.Linq;using System.Reflection;using System.Windows.Forms;
namespace HardTest{
public static class UI{
  public static float K=1;public static int S(double v){return (int)Math.Round(v*K);}
  public const string Site="https://eletropix.pt";
  // cores fixas do logótipo
  public static readonly Color Amarelo=C(0xF5C02E),AmareloHover=C(0xFF8A00),AmareloTxt=C(0x0B1117),Verde=C(0x0C7D40),VerdeEdge=C(0x0A6A35),Vermelho=C(0xFF2414),Laranja=C(0xFF8A00),Azul=C(0x3FB6FF);
  // cores do tema atual
  public static bool Dark=true;
  public static Color Bg,Card,P2,P3,Line,Hover,Ink,Mut,Acc,OnAcc,AccL,Side,SideT,Red,RedL,Amb,AmbL,Grn,GrnL,Blu,Pur,GridFine;
  static UI(){Apply(true);}
  public static void Apply(bool dark){Dark=dark;
    if(dark){Bg=C(0x0B1117);Card=C(0x15181B);P2=C(0x1E2226);P3=C(0x2C3137);Line=C(0x2C3238);Hover=C(0x59626B);Ink=C(0xEEF2F5);Mut=C(0x8D98A3);GridFine=C(0x23282D);
      Acc=Amarelo;Grn=C(0x3DCB7A);Red=C(0xFF4A3D);Amb=Laranja;Blu=Azul;Pur=C(0xF5C02E);}
    else{Bg=C(0xEEF2F5);Card=Color.White;P2=C(0xEEF2F5);P3=C(0xC3CCD4);Line=C(0xC3CCD4);Hover=C(0x8D98A3);Ink=C(0x15181B);Mut=C(0x59626B);GridFine=C(0xF1F4F6);
      Acc=Verde;Grn=Verde;Red=C(0xD81B0C);Amb=C(0xC26500);Blu=C(0x1C7FC0);Pur=C(0xB8860B);}
    OnAcc=dark?AmareloTxt:Color.White;Side=Card;SideT=Mut;AccL=Mix(Card,Acc,dark?.16:.12);RedL=Mix(Card,Red,.16);AmbL=Mix(Card,Amb,.16);GrnL=Mix(Card,Grn,.16);fc.Clear();}
  public static Color C(int v){return Color.FromArgb(255,(v>>16)&255,(v>>8)&255,v&255);}
  public static Color Mix(Color a,Color b,double t){return Color.FromArgb((int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t));}
  static string fam;public static string Fam{get{if(fam==null){fam="Segoe UI";using(var f=new Font(fam,9))if(f.Name!=fam)fam="Open Sans";}return fam;}}
  static readonly Dictionary<string,Font> fc=new Dictionary<string,Font>();
  public static Font F(float pt,bool b=false){var k=pt+"|"+b;Font f;if(!fc.TryGetValue(k,out f))fc[k]=f=new Font(Fam,pt,b?FontStyle.Bold:FontStyle.Regular);return f;}
  static Font semi;public static Font Semi(float pt){var k="s"+pt;Font f;if(!fc.TryGetValue(k,out f)){f=new Font("Segoe UI Semibold",pt);if(f.Name!="Segoe UI Semibold"){f.Dispose();f=new Font(Fam,pt,FontStyle.Bold);}fc[k]=f;}return f;}
  public static readonly Font Mono=new Font("Consolas",9f,FontStyle.Bold);
  public static GraphicsPath RR(RectangleF r,float d){var p=new GraphicsPath();d=Math.Max(1,Math.Min(d,Math.Min(r.Width,r.Height)));p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;}
  /// <summary>Retângulo arredondado (rad = raio, como na Devia).</summary>
  public static void Box(Graphics g,Rectangle r,Color fill,Color line,int rad=12){g.SmoothingMode=SmoothingMode.AntiAlias;using(var p=RR(new RectangleF(r.X+.5f,r.Y+.5f,r.Width-1.5f,r.Height-1.5f),S(rad)*2))using(var b=new SolidBrush(fill))using(var n=new Pen(line)){g.FillPath(b,p);g.DrawPath(n,p);}}
  /// <summary>Um símbolo centrado ao píxel dentro de r (pelo desenho real das letras, não pela caixa da fonte).</summary>
  public static void Center(Graphics g,string s,Font f,Color c,RectangleF r){g.SmoothingMode=SmoothingMode.AntiAlias;
    if(s=="✓"){using(var p=new Pen(c,Math.Max(1.6f,r.Width*.11f)){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})g.DrawLines(p,new[]{new PointF(r.X+r.Width*.29f,r.Y+r.Height*.52f),new PointF(r.X+r.Width*.44f,r.Y+r.Height*.66f),new PointF(r.X+r.Width*.72f,r.Y+r.Height*.36f)});return;}
    using(var p=new GraphicsPath()){p.AddString(s,f.FontFamily,(int)f.Style,g.DpiY*f.SizeInPoints/72f,PointF.Empty,StringFormat.GenericTypographic);var b=p.GetBounds();if(b.Width<=0)return;using(var m=new Matrix()){m.Translate((float)Math.Round(r.X+(r.Width-b.Width)/2f-b.X),(float)Math.Round(r.Y+(r.Height-b.Height)/2f-b.Y));p.Transform(m);}using(var br=new SolidBrush(c))g.FillPath(br,p);}}
  public static void T(Graphics g,string s,Font f,Color c,Rectangle r,TextFormatFlags fl=TextFormatFlags.Left|TextFormatFlags.VerticalCenter){TextRenderer.DrawText(g,Lang.T(s)??"",f,r,c,fl|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.PreserveGraphicsClipping);}
  public static void OpenSite(){App.Open(Site);}
  public static Image Res(string n){try{var b=Embedded.Bytes(n);if(b!=null)return Image.FromStream(new MemoryStream(b));}catch{}return null;}
  /// <summary>Pinta os controlos normais do Windows (caixas de texto, números) com as cores do tema.</summary>
  public static void Theme(Control root){foreach(Control c in root.Controls){if(c is TextBox||c is NumericUpDown){c.BackColor=P2;c.ForeColor=Ink;var t=c as TextBox;if(t!=null)t.BorderStyle=BorderStyle.FixedSingle;var n=c as NumericUpDown;if(n!=null)n.BorderStyle=BorderStyle.FixedSingle;}if(c.HasChildren)Theme(c);}}
  /* icones vetoriais em grelha 16x16 : L=linha x,y,x,y  R=retangulo  E=elipse */
  public static readonly Dictionary<string,string> Ic=new Dictionary<string,string>{
   {"home","L1,8,8,2;L8,2,15,8;L3,7,3,14;L13,7,13,14;L3,14,13,14"},{"cpu","R4,4,8,8;R6.5,6.5,3,3;L6,1,6,4;L10,1,10,4;L6,12,6,15;L10,12,10,15;L1,6,4,6;L1,10,4,10;L12,6,15,6;L12,10,15,10"},
   {"ram","R1,4,14,7;L4,6,4,9;L8,6,8,9;L12,6,12,9;L3,11,3,13;L6,11,6,13;L10,11,10,13;L13,11,13,13"},{"gpu","R1,3,14,8;E3,4.5,5,5;E9,4.5,5,5;L3,11,3,14;L8,11,8,13;L3,13,8,13"},
   {"disk","R2,2,12,12;E5,4,6,6;L4,12,7,12"},{"board","R2,2,12,12;R4,4,4,4;L10,4,10,8;L12,4,12,8;L4,11,9,11;L11,11,12,11"},{"bat","R1,5,12,6;L15,7,15,9;L3,7,3,9;L5,7,5,9;L7,7,7,9"},
   {"screen","R1,2,14,9;L8,11,8,14;L5,14,11,14"},{"full","E2,2,12,12;L8,8,11,5;L8,1,8,3"},{"boot","E1.5,2.5,13,13;L8,9,11.2,5.6;L3.6,9,5,9;L8,4.4,8,5.8;L12.4,9,11,9"},{"sens","L1,9,4,9;L4,9,6,4;L6,4,9,13;L9,13,11,8;L11,8,15,8"},{"warn","L8,2,15,14;L15,14,1,14;L1,14,8,2;L8,6,8,10;L8,12,8,12.5"},
   {"box","R2,3,12,10;L2,6,14,6;L5,9,11,9"},{"dump","L8,1,8,10;L5,7,8,10;L11,7,8,10;L2,11,2,14;L2,14,14,14;L14,14,14,11"},{"log","R3,1,10,14;L5,5,11,5;L5,8,11,8;L5,11,9,11"},
   {"rep","R3,1,10,14;L5,5,11,5;L5,8,11,8;L5,11,8,11;L9,12,10.5,13.5;L10.5,13.5,13,10"},{"perif","R1,5,9,7;L3,8,3,8.5;L5,8,5,8.5;L7,8,7,8.5;L3,10.5,7,10.5;R11,4,4,7;L13,4,13,6.5"},{"wiz","R2,1,12,14;L4.5,5,5.5,6;L5.5,6,7.5,4;L9,5,12,5;L4.5,10,5.5,11;L5.5,11,7.5,9;L9,10,12,10"},{"win","R1.5,1.5,5.5,5.5;R9,1.5,5.5,5.5;R1.5,9,5.5,5.5;R9,9,5.5,5.5"},{"hist","E1.5,1.5,13,13;L8,4,8,8;L8,8,11,10"},{"cfg","E5.5,5.5,5,5;E3,3,10,10;L8,0.8,8,3;L8,13,8,15.2;L0.8,8,3,8;L13,8,15.2,8;L2.9,2.9,4.5,4.5;L11.5,11.5,13.1,13.1;L13.1,2.9,11.5,4.5;L4.5,11.5,2.9,13.1"},{"sun","E5,5,6,6;L8,1,8,2.5;L8,13.5,8,15;L1,8,2.5,8;L13.5,8,15,8;L3,3,4,4;L12,12,13,13;L13,3,12,4;L4,12,3,13"},{"moon","A2,2.5,12,12,3.2,256;A6.5,-0.5,10,10,60.1,142"},{"maint","L2.5,13.5,8.5,7.5;E8,1.5,6.5,6.5;L4.5,13.5,2.5,11.5"},{"upg","L8,12,8,2;L4,6,8,2;L12,6,8,2;L3,14.5,13,14.5"},{"pen","R5,6,6,9;R6.5,1.5,3,4.5;L7.5,3,7.5,4;L8.5,3,8.5,4"},{"burn","L8,1.5,11,6;L11,6,12.5,10;L12.5,10,8,14.5;L8,14.5,3.5,10;L3.5,10,5,6;L5,6,8,1.5;L8,8,9.5,11;L9.5,11,8,13;L8,13,6.5,11;L6.5,11,8,8"},{"arr","L8,1.5,8,7.5;L4.6,3.8,3.6,5.2;L11.4,3.8,12.4,5.2;E2.5,3.5,11,11"},{"drv","R3,3,10,10;R6,6,4,4;L5.5,1,5.5,3;L10.5,1,10.5,3;L5.5,13,5.5,15;L10.5,13,10.5,15;L1,5.5,3,5.5;L1,10.5,3,10.5;L13,5.5,15,5.5;L13,10.5,15,10.5"},{"clean","L12.5,1.5,7.2,8.5;L3.5,8.5,10.5,8.5;L3.5,8.5,2,14.5;L10.5,8.5,9.8,14.5;L2,14.5,9.8,14.5;L4.8,11,4.4,14.5;L7.4,11,7.4,14.5"},{"shield","L8,1.5,13.5,3.5;L13.5,3.5,13.5,8;L13.5,8,8,14.5;L8,14.5,2.5,8;L2.5,8,2.5,3.5;L2.5,3.5,8,1.5;L5.5,8,7.3,9.8;L7.3,9.8,10.8,6.2"},{"post","R1.5,2.5,13,9;L5.5,14.5,10.5,14.5;L8,11.5,8,14.5;L5.5,7,7.3,8.8;L7.3,8.8,10.8,5.3"},{"space","E1.5,1.5,13,13;L8,8,8,1.5;L8,8,14,10;L8,8,3,13"},{"net","L1.5,6,8,1.5;L8,1.5,14.5,6;L3.5,8.5,8,5;L8,5,12.5,8.5;L5.5,11,8,9;L8,9,10.5,11;E7,12.5,2,2"},{"bak","R2,9,12,5.5;L8,1.5,8,10;L5,7,8,10;L11,7,8,10;L11.5,11.8,12,11.8"},{"deliv","R1.5,4,9,8;L10.5,6,13,6;L13,6,14.5,8.5;L14.5,8.5,14.5,12;L10.5,12,14.5,12;E3,11,3,3;E10.5,11,3,3"},{"prog","R2,2,5,5;R9,2,5,5;R2,9,5,5;L11.5,8.5,11.5,14;L9.3,11.8,11.5,14;L13.7,11.8,11.5,14"},{"wu","E2.5,2.5,11,11;L8,5,8,8.5;L8,8.5,10.5,10;L12,1,13.6,4.2;L13.6,4.2,10.3,4.6"},{"play","L5,3,13,8;L13,8,5,13;L5,13,5,3"},{"stop","R4,4,8,8"}};
  public static void Icon(Graphics g,string n,Color c,float x,float y,float sz){string d;if(!Ic.TryGetValue(n,out d))return;float k=sz/16f;g.SmoothingMode=SmoothingMode.AntiAlias;using(var p=new Pen(c,Math.Max(1.2f,1.4f*k)){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round})foreach(var q in d.Split(';')){var v=q.Substring(1).Split(',').Select(z=>float.Parse(z,System.Globalization.CultureInfo.InvariantCulture)*k).ToArray();if(q[0]=='L')g.DrawLine(p,x+v[0],y+v[1],x+v[2],y+v[3]);else if(q[0]=='R')g.DrawRectangle(p,x+v[0],y+v[1],v[2],v[3]);else if(q[0]=='A')g.DrawArc(p,x+v[0],y+v[1],v[2],v[3],v[4]/k,v[5]/k);else g.DrawEllipse(p,x+v[0],y+v[1],v[2],v[3]);}}
}
public class Dbl:Control{public Dbl(){SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint|ControlStyles.ResizeRedraw,true);BackColor=UI.Bg;}
  protected Color PBack{get{return Parent==null?UI.Bg:Parent.BackColor;}}}
/// <summary>Mostrador: título em maiúsculas pequenas e valor grande.</summary>
public class Card:Dbl{public string Title="",Value="—";public Color VC=UI.Ink;
  public void Set(string t,string v,Color c){if(t!=Title||v!=Value||c!=VC){Title=t;Value=v;VC=c;Invalidate();}}
  protected override void OnPaint(PaintEventArgs e){e.Graphics.Clear(PBack);UI.Box(e.Graphics,ClientRectangle,UI.Card,UI.Line,10);int p=UI.S(14);UI.T(e.Graphics,Title.ToUpper(),UI.F(7.75f,true),UI.Mut,new Rectangle(p,UI.S(7),Width-p-4,UI.S(20)));UI.T(e.Graphics,Value,Value.Length>11?UI.Semi(11f):UI.Semi(15f),VC,new Rectangle(p-2,UI.S(26),Width-p-2,Height-UI.S(31)));}}
/// <summary>Botão em pílula: amarelo (principal), contorno (normal), vermelho (perigo) ou selecionado (separador).</summary>
public class Btn:Dbl{public bool IsPrimary,Danger,Selected,Good,Bad;public string Ico;bool hv,dn;
  public Btn(string t,EventHandler c=null){Text=t;Cursor=Cursors.Hand;SetStyle(ControlStyles.Selectable,true);TabStop=true;if(c!=null)Click+=c;Height=UI.S(34);Fit();}
  public void Fit(){Width=Tr.MeasureText(Text,UI.F(9.25f,true)).Width+UI.S(30)+(Ico!=null?UI.S(22):0);}
  public Btn Primary(){IsPrimary=true;return this;}
  public Btn WithIcon(string i){Ico=i;Fit();return this;}
  protected override void OnMouseEnter(EventArgs e){hv=true;Invalidate();}protected override void OnMouseLeave(EventArgs e){hv=dn=false;Invalidate();}
  protected override void OnMouseDown(MouseEventArgs e){dn=true;Invalidate();base.OnMouseDown(e);}protected override void OnMouseUp(MouseEventArgs e){dn=false;Invalidate();base.OnMouseUp(e);}
  protected override void OnGotFocus(EventArgs e){Invalidate();}protected override void OnLostFocus(EventArgs e){Invalidate();}
  protected override void OnKeyDown(KeyEventArgs e){if(e.KeyCode==Keys.Space||e.KeyCode==Keys.Enter)OnClick(EventArgs.Empty);base.OnKeyDown(e);}
  protected override void OnTextChanged(EventArgs e){Invalidate();}protected override void OnEnabledChanged(EventArgs e){Invalidate();}
  protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;g.Clear(PBack);Color f,t,b;
    if(Good){f=UI.Verde;t=UI.C(0xEEF2F5);b=UI.VerdeEdge;}
    else if(Bad){f=UI.Vermelho;t=UI.C(0xFFFFFF);b=UI.Vermelho;}
    else if(Danger){f=hv?UI.RedL:UI.P2;t=UI.Red;b=UI.Red;}
    else if(IsPrimary){f=hv||dn?UI.AmareloHover:UI.Amarelo;t=UI.AmareloTxt;b=f;}
    else if(Selected){f=UI.P3;t=UI.Dark?UI.Amarelo:UI.Ink;b=UI.Hover;}
    else{f=hv||dn?UI.P3:UI.P2;t=UI.Ink;b=hv?UI.Hover:UI.Line;}
    if(!Enabled){f=Selected?UI.P3:UI.P2;t=Selected?UI.Mut:UI.Hover;b=UI.Line;}
    if(Focused&&Enabled&&!IsPrimary)b=UI.Acc;
    UI.Box(g,ClientRectangle,f,b,6);var fn=IsPrimary||Selected||Good||Bad?UI.F(9.25f,true):UI.F(9.25f);
    if(Ico==null){UI.T(g,Text,fn,t,ClientRectangle,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);return;}
    int tw=Tr.MeasureText(Text,fn).Width,x=(Width-tw-UI.S(22))/2;UI.Icon(g,Ico,t,x,(Height-UI.S(14))/2f,UI.S(14));UI.T(g,Text,fn,t,new Rectangle(x+UI.S(20),0,tw+UI.S(6),Height));}}
/// <summary>Entrada da barra lateral (como os botões de ferramenta da Devia).</summary>
public class Nav:Dbl{public string Icon,Key;public bool Sel;public Color Dot=Color.Empty;bool hv;public Nav(string k,string i,string t){Key=k;Icon=i;Text=t;Height=UI.S(34);Cursor=Cursors.Hand;BackColor=UI.Side;}
  protected override void OnMouseEnter(EventArgs e){hv=true;Invalidate();}protected override void OnMouseLeave(EventArgs e){hv=false;Invalidate();}
  protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;g.Clear(BackColor);if(Sel||hv){g.SmoothingMode=SmoothingMode.AntiAlias;using(var p=UI.RR(new RectangleF(UI.S(10),1f,Width-UI.S(20),Height-2.5f),UI.S(14))){using(var b=new SolidBrush(Sel?UI.P3:UI.P2))g.FillPath(b,p);if(Sel)using(var n=new Pen(UI.Hover))g.DrawPath(n,p);}}
    var c=Sel?UI.Ink:UI.SideT;UI.Icon(g,Icon,Sel?UI.Acc:UI.Mut,UI.S(22),(Height-UI.S(16))/2f,UI.S(16));int aw=Width-UI.S(Dot!=Color.Empty?72:54);var nf=UI.F(9.25f,Sel);if(Sel&&Tr.MeasureText(Lang.T(Text),nf).Width>aw)nf=UI.F(8.5f,true);   /* em negrito, um nome comprido cabe com letra um pouco menor */
    UI.T(g,Text,nf,c,new Rectangle(UI.S(48),0,aw,Height-1));
    if(Dot!=Color.Empty)using(var b=new SolidBrush(Dot)){g.SmoothingMode=SmoothingMode.AntiAlias;g.FillEllipse(b,Width-UI.S(28),Height/2-UI.S(4),UI.S(8),UI.S(8));}}}
/// <summary>Barra de deslocamento fina do menu lateral (aparece quando o menu não cabe na janela): arrasta-se ou clica-se na calha.</summary>
public class SideScroll:Dbl{public int Max,Off,View;public Action<int> Moved;bool drag,hv;int grab;
  public SideScroll(){BackColor=UI.Side;Cursor=Cursors.Default;}
  Rectangle Thumb(){int h=Height;if(Max<=0||h<=0)return Rectangle.Empty;int th=Math.Max(UI.S(28),h*View/Math.Max(1,View+Max));int ty=(int)((long)(h-th)*Off/Max);return new Rectangle(0,ty,Width,th);}
  protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;g.Clear(BackColor);var t=Thumb();if(t.IsEmpty)return;g.SmoothingMode=SmoothingMode.AntiAlias;var r=new RectangleF(Width/2f-UI.S(2),t.Y+UI.S(2),UI.S(4),t.Height-UI.S(4));using(var b=new SolidBrush(drag||hv?UI.SideT:UI.Mut))using(var p=UI.RR(r,UI.S(2)))g.FillPath(b,p);}
  protected override void OnMouseEnter(EventArgs e){hv=true;Invalidate();}protected override void OnMouseLeave(EventArgs e){hv=false;Invalidate();}
  protected override void OnMouseDown(MouseEventArgs e){var t=Thumb();if(t.Contains(e.Location)){drag=true;grab=e.Y-t.Y;Capture=true;}else if(Moved!=null)Moved(Off+(e.Y<t.Y?-1:1)*Math.Max(UI.S(60),View-UI.S(40)));Invalidate();}
  protected override void OnMouseMove(MouseEventArgs e){if(!drag||Moved==null)return;var t=Thumb();int span=Height-t.Height;if(span<=0)return;Moved((int)((long)(e.Y-grab)*Max/span));}
  protected override void OnMouseUp(MouseEventArgs e){drag=false;Capture=false;Invalidate();}}
/// <summary>Título de uma secção do menu lateral: clicar encolhe ou abre a secção.</summary>
public class SideHead:Dbl{public string Title;public bool Folded;public readonly List<Nav> Items=new List<Nav>();bool hv;public SideHead(string t){Title=t;Text=t;Cursor=Cursors.Hand;BackColor=UI.Side;}
  protected override void OnMouseEnter(EventArgs e){hv=true;Invalidate();}protected override void OnMouseLeave(EventArgs e){hv=false;Invalidate();}
  protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;g.Clear(BackColor);int h=UI.S(17),y=Height-h-UI.S(1);var c=hv?UI.SideT:UI.Mut;
    UI.T(g,Title,UI.F(7.75f,true),c,new Rectangle(UI.S(22),y,Width-UI.S(hv||Folded?(Folded?58:36):26),h));
    if(hv||Folded){g.SmoothingMode=SmoothingMode.AntiAlias;float cx=Width-UI.S(26),cy=y+h/2f,a=UI.S(3.5);using(var p=new Pen(c,UI.S(1.5))){if(Folded)g.DrawLines(p,new[]{new PointF(cx-a/2,cy-a),new PointF(cx+a/2,cy),new PointF(cx-a/2,cy+a)});else g.DrawLines(p,new[]{new PointF(cx-a,cy-a/2),new PointF(cx,cy+a/2),new PointF(cx+a,cy-a/2)});}}
    if(Folded){var n=Items.Count.ToString();var f=UI.F(7.25f);UI.T(g,n,f,UI.Mut,new Rectangle(Width-UI.S(56),y,UI.S(22),h),TextFormatFlags.Right|TextFormatFlags.VerticalCenter);}}}
public class Chart:Dbl{public string Title,Unit;public Color Col;public double Fix=0;readonly List<double> d=new List<double>();
  public Chart(string t,string u,Color c,double fix=0){Title=t;Unit=u;Col=c;Fix=fix;}
  public void Add(double v){d.Add(v);if(d.Count>300)d.RemoveAt(0);if(Visible)Invalidate();}public void Clear(){d.Clear();Invalidate();}
  protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;g.Clear(PBack);UI.Box(g,ClientRectangle,UI.Card,UI.Line,10);var ok=d.Where(x=>!double.IsNaN(x)).ToList();double last=d.Count>0?d[d.Count-1]:double.NaN;
    UI.T(g,Title.ToUpper(),UI.F(7.75f,true),UI.Mut,new Rectangle(UI.S(12),UI.S(5),Width/2,UI.S(18)));UI.T(g,Fmt.N(last,Math.Abs(last)<10?"0.0":"0",Unit),UI.Semi(10.5f),Col,new Rectangle(Width/2,UI.S(3),Width/2-UI.S(11),UI.S(21)),TextFormatFlags.Right|TextFormatFlags.VerticalCenter);
    if(ok.Count==0){UI.T(g,"sem leitura",UI.F(8f),UI.Mut,new Rectangle(UI.S(12),UI.S(22),Width-UI.S(24),Height-UI.S(28)));return;}
    double mn=ok.Min(),mx=ok.Max(),top=Fix>0?Math.Max(Fix,mx):mx*1.15+1;var r=new RectangleF(UI.S(12),UI.S(27),Width-UI.S(24),Height-UI.S(48));if(r.Height<4)return;
    using(var p=new Pen(UI.GridFine))for(int i=0;i<=2;i++)g.DrawLine(p,r.X,r.Y+r.Height*i/2,r.Right,r.Y+r.Height*i/2);
    var pts=new List<PointF>();for(int i=0;i<d.Count;i++)if(!double.IsNaN(d[i]))pts.Add(new PointF(r.Right-(d.Count-1-i)*r.Width/299f,(float)(r.Bottom-r.Height*Math.Max(0,Math.Min(1,d[i]/top)))));
    g.SmoothingMode=SmoothingMode.AntiAlias;if(pts.Count>1){var a=new List<PointF>(pts);a.Add(new PointF(pts[pts.Count-1].X,r.Bottom));a.Add(new PointF(pts[0].X,r.Bottom));using(var b=new SolidBrush(Color.FromArgb(UI.Dark?40:30,Col)))g.FillPolygon(b,a.ToArray());using(var p=new Pen(Col,UI.S(1.7)))g.DrawLines(p,pts.ToArray());}
    UI.T(g,"mín "+Fmt.N(mn,mx>=100?"0":"0.#","")+"   máx "+Fmt.N(mx,mx>=100?"0":"0.#",""),UI.F(7.75f),UI.Mut,new Rectangle(UI.S(12),Height-UI.S(20),Width-UI.S(24),UI.S(17)));}}
public class Bar:Dbl{double v;public Color Col=UI.Acc;public double Value{get{return v;}set{if(Math.Abs(v-value)>.0005){v=value;Invalidate();}}}
  protected override void OnPaint(PaintEventArgs e){e.Graphics.Clear(PBack);var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;using(var b=new SolidBrush(UI.P3))using(var p=UI.RR(new RectangleF(0,0,Width-1,Height-1),Height-1))g.FillPath(b,p);float w=(float)(Width*Math.Max(0,Math.Min(1,v)));if(w>Height)using(var b=new SolidBrush(Col))using(var p=UI.RR(new RectangleF(0,0,w-1,Height-1),Height-1))g.FillPath(b,p);}}
public class Grid:DataGridView{
  public Grid(){AllowUserToAddRows=AllowUserToDeleteRows=AllowUserToResizeRows=false;ReadOnly=true;RowHeadersVisible=false;SelectionMode=DataGridViewSelectionMode.FullRowSelect;BackgroundColor=UI.Card;BorderStyle=BorderStyle.None;CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;GridColor=UI.Line;EnableHeadersVisualStyles=false;
    ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None;ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;ColumnHeadersHeight=UI.S(30);RowTemplate.Height=UI.S(26);
    ColumnHeadersDefaultCellStyle=new DataGridViewCellStyle{BackColor=UI.Card,ForeColor=UI.Mut,SelectionBackColor=UI.Card,SelectionForeColor=UI.Mut,Font=UI.F(7.75f,true),Alignment=DataGridViewContentAlignment.MiddleLeft,WrapMode=DataGridViewTriState.False,Padding=new Padding(UI.S(3),0,0,0)};
    DefaultCellStyle=new DataGridViewCellStyle{BackColor=UI.Card,ForeColor=UI.Ink,SelectionBackColor=UI.P3,SelectionForeColor=UI.Dark?UI.Amarelo:UI.Ink,Font=UI.F(8.75f),Padding=new Padding(UI.S(3),0,0,0)};DoubleBuffered=true;AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;ShowCellToolTips=true;ColumnHeaderMouseClick+=(o,e)=>{if(e.Button==MouseButtons.Left)SortBy(e.ColumnIndex);};Cursor=Cursors.Default;
    CellFormatting+=(o,e)=>{var s=e.Value as string;if(s==null)return;if(s=="OK"||s=="Passou"||s=="Funciona"||s=="Sim"||s.StartsWith("OK ·")||s.StartsWith("Saudável"))e.CellStyle.ForeColor=UI.Grn;else if(s=="ERRO"||s=="Falhou"||s=="Com defeito"||s=="Crítico"||s=="Erro"||s=="Alta")e.CellStyle.ForeColor=UI.Red;else if(s=="Indesejado"||s.StartsWith("Falhou ("))e.CellStyle.ForeColor=UI.Red;else if(s=="Rever"||s=="Instalada com erros"||s=="Cancelada")e.CellStyle.ForeColor=UI.Amb;else if(s=="Desativado"||s=="Vazio")e.CellStyle.ForeColor=UI.Mut;else if(s=="Manter"||s=="Ativo")e.CellStyle.ForeColor=UI.Grn;else if(s=="Pode desativar"||s=="Média"||s=="AVISO"||s=="Aviso"||s=="Lento"||s=="Fora"||s=="Alerta")e.CellStyle.ForeColor=UI.Amb;if(Lang.En){e.Value=Lang.T(s);e.FormattingApplied=true;}};}
  string sig="";bool clr;string[] heads=new string[0];IList<string[]> last;string[] lastCols;int sortCol=-1;bool sortAsc;int[] map=new int[0];
  /// <summary>Posição na lista original de uma linha do ecrã (a lista pode estar ordenada por uma coluna).</summary>
  public int Orig(int i){return i>=0&&i<map.Length?map[i]:i;}
  /// <summary>Clique no título: 1.º descendente, 2.º ascendente.</summary>
  public bool NoSort;void SortBy(int c){if(NoSort||c<0||last==null)return;if(sortCol==c)sortAsc=!sortAsc;else{sortCol=c;sortAsc=false;}int keep=CurrentRow==null?-1:Orig(CurrentRow.Index);Fill(lastCols,last);if(keep>=0){int d=Array.IndexOf(map,keep);if(d>=0&&d<RowCount)try{CurrentCell=Rows[d].Cells[Math.Max(0,CurrentCell==null?0:CurrentCell.ColumnIndex)];}catch{}}}
  static readonly System.Text.RegularExpressions.Regex RxDate=new System.Text.RegularExpressions.Regex(@"^(\d{2})/(\d{2})/(\d{4})(?: (\d{2}):(\d{2})(?::(\d{2}))?)?"),RxVer=new System.Text.RegularExpressions.Regex(@"^\d+(\.\d+){2,}$"),RxNum=new System.Text.RegularExpressions.Regex(@"^[-+]?\d[\d\u00A0\u202F ]*(?:,\d+)?(?:\.\d+)?\s*(\S*)");
  /// <summary>Chave de ordenação: datas, números (com unidades de tamanho) e versões comparam pelo valor; o resto por texto.</summary>
  static void Key(string s,out int kind,out double num,out string txt){s=(s??"").Trim();num=0;txt=s;kind=2;if(s==""||s=="—"||s=="-"){kind=3;return;}
    var m=RxDate.Match(s);if(m.Success){try{num=new DateTime(int.Parse(m.Groups[3].Value),int.Parse(m.Groups[2].Value),int.Parse(m.Groups[1].Value),m.Groups[4].Success?int.Parse(m.Groups[4].Value):0,m.Groups[5].Success?int.Parse(m.Groups[5].Value):0,m.Groups[6].Success?int.Parse(m.Groups[6].Value):0).Ticks;kind=0;return;}catch{}}
    if(RxVer.IsMatch(s)){txt=string.Join(".",s.Split('.').Select(p=>p.PadLeft(10,'0')).ToArray());return;}
    m=RxNum.Match(s);if(m.Success){var n=s.Substring(0,m.Length-m.Groups[1].Length).Trim().Replace("\u00A0","").Replace("\u202F","").Replace(" ","");if(n.Contains(",")&&n.Contains("."))n=n.Replace(".","");double v;if(double.TryParse(n.Replace(",","."),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out v)){var u=m.Groups[1].Value;double k=u=="KB"?1024:u=="MB"?1048576:u=="GB"?1073741824:u=="TB"?1099511627776.0:1;num=v*k;kind=1;return;}}}
  int[] Order(IList<string[]> rows){var idx=Enumerable.Range(0,rows.Count).ToArray();if(sortCol<0)return idx;int c=sortCol;var ks=rows.Select(r=>{int k;double n;string t;Key(c<r.Length?r[c]:"",out k,out n,out t);return new{k,n,t};}).ToArray();
    var cmp=System.Globalization.CultureInfo.GetCultureInfo("pt-PT").CompareInfo;Comparison<int> f=(x,y)=>{var a=ks[x];var b=ks[y];if(a.k==3||b.k==3)return a.k==3&&b.k==3?x.CompareTo(y):a.k==3?1:-1;int r;if(a.k!=b.k)r=a.k.CompareTo(b.k);else if(a.k<2)r=a.n.CompareTo(b.n);else r=cmp.Compare(a.t,b.t,System.Globalization.CompareOptions.IgnoreCase);if(!sortAsc)r=-r;return r!=0?r:x.CompareTo(y);};
    var l=idx.ToList();l.Sort(f);return l.ToArray();}
  public void Fill(string[] cols,IList<string[]> rows){var ns=string.Join("|",cols);if(ns!=sig){Columns.Clear();heads=cols.Select(c=>Lang.T(c.Split('#')[0]).ToUpper()).ToArray();foreach(var c in cols){var p=c.Split('#');var x=new DataGridViewTextBoxColumn{HeaderText=Lang.T(p[0]).ToUpper(),SortMode=DataGridViewColumnSortMode.Programmatic,FillWeight=p.Length>1?int.Parse(p[1]):100,MinimumWidth=UI.S(40)};Columns.Add(x);}sig=ns;clr=true;sortCol=-1;}
    last=rows;lastCols=cols;map=Order(rows);for(int j=0;j<Columns.Count&&j<heads.Length;j++){var h=heads[j]+(j==sortCol?(sortAsc?"  ▲":"  ▼"):"");if(Columns[j].HeaderText!=h)Columns[j].HeaderText=h;Columns[j].HeaderCell.SortGlyphDirection=SortOrder.None;}
    int first=FirstDisplayedScrollingRowIndex;if(RowCount!=rows.Count){if(rows.Count==0)Rows.Clear();else RowCount=rows.Count;}
    for(int i=0;i<rows.Count;i++){var src=rows[map[i]];for(int j=0;j<cols.Length&&j<src.Length;j++){var c=Rows[i].Cells[j];if((c.Value as string)!=src[j])c.Value=src[j];}}
    if(clr&&RowCount>0){ClearSelection();clr=false;}if(first>=0&&first<RowCount)try{FirstDisplayedScrollingRowIndex=first;}catch{}}}
public class Combo:ComboBox{public Combo(){DropDownStyle=ComboBoxStyle.DropDownList;FlatStyle=FlatStyle.Flat;Font=UI.F(9f);BackColor=UI.P2;ForeColor=UI.Ink;DrawMode=DrawMode.OwnerDrawFixed;ItemHeight=UI.S(19);}
  protected override void OnDrawItem(DrawItemEventArgs e){bool sel=(e.State&DrawItemState.Selected)!=0&&(e.State&DrawItemState.ComboBoxEdit)==0;using(var b=new SolidBrush(sel?UI.P3:UI.P2))e.Graphics.FillRectangle(b,e.Bounds);
    if(e.Index>=0)Tr.DrawText(e.Graphics,GetItemText(Items[e.Index]),Font,new Rectangle(e.Bounds.X+3,e.Bounds.Y,e.Bounds.Width-3,e.Bounds.Height),Enabled?(sel&&UI.Dark?UI.Amarelo:UI.Ink):UI.Mut,TextFormatFlags.VerticalCenter|TextFormatFlags.Left|TextFormatFlags.NoPrefix);}}
/// <summary>Painel arredondado (nível 1) com título em maiúsculas pequenas.</summary>
public class BoxP:Panel{public string Title;public BoxP(string t=""){Title=t;DoubleBuffered=true;ResizeRedraw=true;BackColor=UI.Card;}
  protected override void OnPaint(PaintEventArgs e){e.Graphics.Clear(Parent==null?UI.Bg:Parent.BackColor);UI.Box(e.Graphics,ClientRectangle,UI.Card,UI.Line);if(Title!="")UI.T(e.Graphics,Title.ToUpper(),UI.F(8f,true),UI.Mut,new Rectangle(UI.S(14),UI.S(8),Width-UI.S(24),UI.S(20)));}}
/* lista chave/valor */
public class KV:Dbl{public List<string[]> R=new List<string[]>();public int KW=95;string sig="";public KV(){BackColor=UI.Card;}
  public void Set(List<string[]> r){var s=string.Join("\n",r.Select(x=>x[0]+"\t"+x[1]).ToArray());if(s==sig)return;sig=s;R=r;Invalidate();}
  protected override void OnPaint(PaintEventArgs e){e.Graphics.Clear(BackColor);int y=0,h=UI.S(21);foreach(var r in R){if(y+h>Height+4)break;UI.T(e.Graphics,r[0],UI.F(8.5f),UI.Mut,new Rectangle(0,y,UI.S(KW),h));UI.T(e.Graphics,r[1],UI.F(8.75f),UI.Ink,new Rectangle(UI.S(KW),y,Width-UI.S(KW),h));y+=h;}}}
/// <summary>Aviso com faixa de cor à esquerda.</summary>
public class Note:Dbl{public Color F1=UI.AmbL,F2=UI.Amb;public Note(){Visible=false;}
  protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;g.Clear(PBack);UI.Box(g,ClientRectangle,F1,UI.Mix(F1,F2,.45),8);using(var b=new SolidBrush(F2))using(var p=UI.RR(new RectangleF(UI.S(6),UI.S(8),UI.S(4),Height-UI.S(16)),UI.S(4)))g.FillPath(b,p);
    Tr.DrawText(g,Text,UI.F(8.75f),new Rectangle(UI.S(20),UI.S(4),Width-UI.S(30),Height-UI.S(8)),UI.Ink,TextFormatFlags.WordBreak|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);}protected override void OnTextChanged(EventArgs e){Invalidate();}}
/// <summary>Etiqueta arredondada de estado.</summary>
public class Chip:Dbl{public Color Back=Color.Transparent,Fore2=UI.Mut,Edge=UI.Line;public Chip(){Height=UI.S(28);}
  public void Set(string t,Color back,Color fore,Color edge){if(t==Text&&back==Back&&fore==Fore2&&edge==Edge)return;Text=t;Back=back;Fore2=fore;Edge=edge;Width=Tr.MeasureText(t,UI.F(9f,true)).Width+UI.S(26);Invalidate();}
  protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;g.Clear(PBack);g.SmoothingMode=SmoothingMode.AntiAlias;using(var p=UI.RR(new RectangleF(.5f,.5f,Width-1.5f,Height-1.5f),Height-1)){if(Back.A>0)using(var b=new SolidBrush(Back))g.FillPath(b,p);using(var n=new Pen(Edge))g.DrawPath(n,p);}UI.T(g,Text,UI.F(9f,true),Fore2,ClientRectangle,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);}}
/// <summary>Etiqueta verde da versão (ao lado do nome da aplicação).</summary>
public class VersionTag:Dbl{public VersionTag(){Text="v"+App.Version;Size=new Size(Tr.MeasureText(Text,UI.Mono).Width+UI.S(14),UI.S(22));}
  protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;g.Clear(PBack);g.SmoothingMode=SmoothingMode.AntiAlias;using(var p=UI.RR(new RectangleF(.5f,.5f,Width-1.5f,Height-1.5f),UI.S(12))){using(var b=new SolidBrush(UI.Verde))g.FillPath(b,p);using(var n=new Pen(UI.VerdeEdge))g.DrawPath(n,p);}UI.T(g,Text,UI.Mono,UI.C(0xEEF2F5),ClientRectangle,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);}}
/// <summary>Botão quadrado de ícone (Sol / Lua).</summary>
public class IconButton:Dbl{bool hv;readonly Font fnt=new Font("Segoe UI Symbol",12f);public IconButton(string icon,string tip,EventHandler click){Text=icon;Size=new Size(UI.S(36),UI.S(36));Cursor=Cursors.Hand;if(click!=null)Click+=click;new ToolTip().SetToolTip(this,Lang.T(tip));}
  protected override void OnMouseEnter(EventArgs e){hv=true;Invalidate();}protected override void OnMouseLeave(EventArgs e){hv=false;Invalidate();}
  protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;g.Clear(PBack);UI.Box(g,ClientRectangle,hv?UI.P3:UI.P2,hv?UI.Hover:UI.Line,6);if(UI.Ic.ContainsKey(Text)){float s=UI.S(18);UI.Icon(g,Text,UI.Ink,(Width-1-s)/2f,(Height-1-s)/2f,s);}else UI.Center(g,Text,UI.F(9.5f,true),UI.Ink,new RectangleF(0,0,Width-1,Height-1));}}
/// <summary>Rodapé: LED vermelho · "Desenvolvido por" · EletroPix.pt (ligação para o site).</summary>
public class Footer:Dbl{Rectangle link;bool hv;public Footer(){Dock=DockStyle.Bottom;Height=UI.S(32);BackColor=UI.Card;}
  protected override void OnMouseMove(MouseEventArgs e){bool h=link.Contains(e.Location);if(h!=hv){hv=h;Cursor=h?Cursors.Hand:Cursors.Default;Invalidate();}base.OnMouseMove(e);}
  protected override void OnMouseLeave(EventArgs e){hv=false;Invalidate();}
  protected override void OnMouseClick(MouseEventArgs e){if(link.Contains(e.Location))UI.OpenSite();base.OnMouseClick(e);}
  protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(UI.Card);using(var n=new Pen(UI.Line))g.DrawLine(n,0,0,Width,0);
    string a="Desenvolvido por ",b="EletroPix.pt";Font f=UI.F(9f),fb=UI.F(9f,true);var sa=Tr.MeasureText(g,a,f,Size.Empty,TextFormatFlags.NoPadding);var sb=Tr.MeasureText(g,b,fb,Size.Empty,TextFormatFlags.NoPadding);
    int x=(Width-(UI.S(14)+sa.Width+sb.Width))/2,y=(Height-sa.Height)/2;using(var gl=new SolidBrush(Color.FromArgb(70,UI.Vermelho)))g.FillEllipse(gl,x-3,Height/2f-5.5f,11,11);using(var r=new SolidBrush(UI.Vermelho))g.FillEllipse(r,x,Height/2f-3.5f,7,7);
    Tr.DrawText(g,a,f,new Point(x+UI.S(14),y),UI.Mut,TextFormatFlags.NoPadding);link=new Rectangle(x+UI.S(14)+sa.Width,y,sb.Width,sb.Height+4);Tr.DrawText(g,b,fb,new Point(link.X,y),hv?UI.Vermelho:UI.Laranja,TextFormatFlags.NoPadding);using(var u=new Pen(UI.Verde,2))g.DrawLine(u,link.X,y+sb.Height+2,link.Right,y+sb.Height+2);}}
/// <summary>Caixa de mensagem com o tema da aplicação.</summary>
public static class Msg{
  public static DialogResult Show(IWin32Window owner,string text,MessageBoxButtons buttons=MessageBoxButtons.OK,MessageBoxIcon icon=MessageBoxIcon.None){
    using(var f=new Form()){f.Text=App.Name;f.Font=UI.F(9.5f);f.BackColor=UI.Card;f.ForeColor=UI.Ink;f.FormBorderStyle=FormBorderStyle.FixedDialog;f.MaximizeBox=f.MinimizeBox=false;f.ShowInTaskbar=false;f.StartPosition=owner!=null?FormStartPosition.CenterParent:FormStartPosition.CenterScreen;f.AutoSize=true;f.AutoSizeMode=AutoSizeMode.GrowAndShrink;f.Padding=new Padding(UI.S(18),UI.S(16),UI.S(18),UI.S(14));
      var body=new FlowLayoutPanel{FlowDirection=FlowDirection.TopDown,AutoSize=true,WrapContents=false,Margin=new Padding(0)};var row=new FlowLayoutPanel{FlowDirection=FlowDirection.LeftToRight,AutoSize=true,WrapContents=false,Margin=new Padding(0)};
      Color ic=icon==MessageBoxIcon.Error?UI.Vermelho:icon==MessageBoxIcon.Warning?UI.Laranja:icon==MessageBoxIcon.Question?UI.Azul:Color.Empty;
      if(!ic.IsEmpty){string gl=icon==MessageBoxIcon.Question?"?":"!";var mk=new Dbl{Size=new Size(UI.S(30),UI.S(30)),Margin=new Padding(0,2,UI.S(12),0),BackColor=UI.Card};mk.Paint+=(s,e)=>{e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;e.Graphics.Clear(UI.Card);using(var b=new SolidBrush(ic))e.Graphics.FillEllipse(b,1,1,mk.Width-3,mk.Height-3);UI.Center(e.Graphics,gl,UI.F(12f,true),UI.AmareloTxt,new RectangleF(1,1,mk.Width-3,mk.Height-3));};row.Controls.Add(mk);}
      row.Controls.Add(new Label{Text=text,AutoSize=true,MaximumSize=new Size(UI.S(460),0),ForeColor=UI.Ink,Margin=new Padding(0,UI.S(6),0,0),UseMnemonic=false});body.Controls.Add(row);
      var bar=new FlowLayoutPanel{FlowDirection=FlowDirection.RightToLeft,AutoSize=true,WrapContents=false,Margin=new Padding(0,UI.S(16),0,0)};
      Action<string,DialogResult,bool> add=(t,r,p)=>{var b=new Btn(t,(s,e)=>{f.DialogResult=r;f.Close();});if(p)b.Primary();b.Fit();b.Width=Math.Max(UI.S(90),b.Width);b.Margin=new Padding(UI.S(4),0,0,0);bar.Controls.Add(b);};
      DialogResult cancel=DialogResult.OK;/* barra da direita para a esquerda: o último a entrar fica à esquerda (Sim | Não, OK | Cancelar, como no Windows) */if(buttons==MessageBoxButtons.YesNo){add("Não",DialogResult.No,false);add("Sim",DialogResult.Yes,true);cancel=DialogResult.No;}else if(buttons==MessageBoxButtons.OKCancel){add("Cancelar",DialogResult.Cancel,false);add("OK",DialogResult.OK,true);cancel=DialogResult.Cancel;}else add("OK",DialogResult.OK,true);
      body.Controls.Add(bar);body.Layout+=(s,e)=>{bar.Margin=new Padding(Math.Max(0,row.Width-bar.Width),UI.S(16),0,0);};f.Controls.Add(body);f.KeyPreview=true;f.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Escape){f.DialogResult=cancel;f.Close();}};
      Lang.Hook(f);var r2=owner!=null?f.ShowDialog(owner):f.ShowDialog();return r2==DialogResult.None||(r2==DialogResult.Cancel&&buttons!=MessageBoxButtons.OKCancel)?cancel:r2;}}
}
}
