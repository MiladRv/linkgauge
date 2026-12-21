using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using System.Collections.Generic;

sealed class QualityWidget:Form {
 readonly string prefs;
 readonly Action open;
 readonly ContextMenuStrip menu=new ContextMenuStrip();
 readonly ToolStripMenuItem pin=new ToolStripMenuItem("Always on Top");
 readonly ToolTip tip=new ToolTip{InitialDelay=450,AutoPopDelay=9000};
 readonly Font caption=new Font("Segoe UI",8.0f,FontStyle.Bold);
 readonly Font status=new Font("Segoe UI Semibold",17f,FontStyle.Bold);
 readonly Font number=new Font("Segoe UI Semibold",11f,FontStyle.Bold);
 readonly Font label=new Font("Segoe UI",8.25f,FontStyle.Regular);
 readonly List<PointF> samples=new List<PointF>();
 static readonly Color mute=Color.FromArgb(161,176,194),white=Color.FromArgb(240,245,251);
 static readonly string[] title={"Waiting","Excellent","Good","Fair","Poor","Offline","Paused","No data","Online"};
 static readonly Color[] colors={mute,Color.FromArgb(115,235,173),Color.FromArgb(185,245,116),Color.FromArgb(255,195,86),Color.FromArgb(255,137,84),Color.FromArgb(255,99,120),mute,mute,Color.FromArgb(116,190,255)};
 int grade;
 double ping=-1,jitter=-1,loss=-1;
 double down=-1,up=-1;
 bool laptop,tcp;
 long last,speedTime;
 bool moving,dragged;
 Point anchor,initial;
 public bool EnabledByUser{get;private set;}
 protected override bool ShowWithoutActivation{get{return true;}}
 protected override CreateParams CreateParams{
  get{var p=base.CreateParams;p.ExStyle|=0x80;return p;}
 }
 public QualityWidget(string path,Action openPanel){
  prefs=path;open=openPanel;
  Text="LinkGauge · Internet quality";AccessibleName=Text;
  AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;
  DoubleBuffered=true;StartPosition=FormStartPosition.Manual;ClientSize=new Size(292,218);
  BackColor=Color.FromArgb(20,25,32);Cursor=Cursors.SizeAll;
  using(var outline=Round(0,0,Width,Height,17))Region=new Region(outline);
  EnabledByUser=true;
  ResetPosition();
  try{
   if(File.Exists(prefs)){
    var a=File.ReadAllLines(prefs);
    if(a.Length==4){Location=Clamp(new Point(int.Parse(a[0]),int.Parse(a[1])));TopMost=a[2]=="1";EnabledByUser=a[3]=="1";}
   }
  }catch{ResetPosition();}
  menu.Items.Add("Open Dashboard",null,(s,e)=>open());menu.Items.Add(new ToolStripSeparator());
  pin.Checked=TopMost;pin.Click+=(s,e)=>{TopMost=!TopMost;pin.Checked=TopMost;Save();};menu.Items.Add(pin);
  menu.Items.Add("Reset Position",null,(s,e)=>{ResetPosition();Save();});
  menu.Items.Add("Hide Widget",null,(s,e)=>Toggle());
  ContextMenuStrip=menu;
  help="Quality 0–100 · higher is better · based on available latency, jitter and failed checks\nPC = laptop adapter only. Rates · about every 2 seconds\nICMP or TCP latency · Jitter and failures over 5 min\nDrag to move · Double-click for dashboard · Right-click for options";tip.SetToolTip(this,help);
  MouseDown+=(s,e)=>{if(e.Button==MouseButtons.Left){moving=true;dragged=false;anchor=Cursor.Position;initial=Location;Capture=true;}};
  MouseMove+=(s,e)=>{if(!moving||e.Button!=MouseButtons.Left)return;
   var pos=Cursor.Position;
   if(!dragged&&Math.Abs(pos.X-anchor.X)+Math.Abs(pos.Y-anchor.Y)<5)return;
   dragged=true;Location=Clamp(new Point(initial.X+pos.X-anchor.X,initial.Y+pos.Y-anchor.Y));};
  MouseUp+=(s,e)=>{if(!moving)return;moving=false;Capture=false;if(dragged)Save();};
  MouseCaptureChanged+=(s,e)=>{if(!Capture)moving=false;};
  MouseDoubleClick+=(s,e)=>{if(e.Button==MouseButtons.Left){moving=false;Capture=false;open();}};
  FormClosing+=(s,e)=>{if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;if(Visible)Toggle();}};
 }
 Point Clamp(Point at){
  var area=Screen.FromPoint(new Point(at.X+Width/2,at.Y+Height/2)).WorkingArea;
  return new Point(Math.Max(area.Left,Math.Min(at.X,area.Right-Width)),Math.Max(area.Top,Math.Min(at.Y,area.Bottom-Height)));
 }
 public void ResetPosition(){var area=Screen.PrimaryScreen.WorkingArea;Location=Clamp(new Point(area.Right-Width-18,area.Top+22));if(IsHandleCreated)Save();}
 public void BringBack(){Location=Clamp(Location);if(EnabledByUser){Show();BringToFront();}}
 public void Toggle(){EnabledByUser=!EnabledByUser;if(EnabledByUser)BringBack();else Hide();Save();}
 void Save(){
  try{Directory.CreateDirectory(Path.GetDirectoryName(prefs));File.WriteAllLines(prefs,new[]{Left.ToString(),Top.ToString(),TopMost?"1":"0",EnabledByUser?"1":"0"});}catch(IOException){}catch(UnauthorizedAccessException){}
 }
 protected override void Dispose(bool disposing){
  if(disposing){tip.Dispose();menu.Dispose();caption.Dispose();number.Dispose();label.Dispose();status.Dispose();networkFont.Dispose();}
  base.Dispose(disposing);
 }
 static GraphicsPath Round(float x,float y,float width,float height,float r){
  var p=new GraphicsPath();
  p.AddArc(x,y,r*2,r*2,180,90);p.AddArc(x+width-r*2,y,2*r,2*r,270,90);
  p.AddArc(x+width-r*2,y+height-2*r,2*r,2*r,0,90);p.AddArc(x,y+height-r*2,2*r,2*r,90,90);p.CloseFigure();return p;
 }
 static long Now(){return (DateTime.UtcNow.Ticks-621355968000000000L)/10000000L;}
 static double Parse(string t){double v;return double.TryParse(t,NumberStyles.Float,CultureInfo.InvariantCulture,out v)?v:-1;}
 public static int Score(bool online,double p,double j,double l){
  if(!online)return 5;
  if(p<0)return 8;
  if(p>180||j>50||l>=10)return 4;
  if(p>100||j>25||l>=3)return 3;
  if(p>50||j>10||l>0||j<0||l<0)return 2;
  return 1;
 }
 public void UpdateReading(string msg){
  string[] a=msg.Split('|');
  if((a.Length!=7&&a.Length!=8)||!long.TryParse(a[1],out last)){Clear(7);return;}
  tcp=a.Length==8&&a[7]=="TCP";
  ping=Parse(a[3]);jitter=Parse(a[4]);loss=Parse(a[5]);
  grade=Score(a[2]=="1",ping,jitter,loss);
  samples.Clear();
  foreach(string pair in a[6].Split(',')){
   string[] b=pair.Split(':');long stamp;
   if(b.Length==2&&long.TryParse(b[0],out stamp)&&stamp<=last&&last-stamp<=300)
    samples.Add(new PointF(stamp-last,(float)Parse(b[1])));
  }
  Describe();
  Invalidate();
 }
 public static string Rate(double v){
  if(v<0||double.IsNaN(v)||double.IsInfinity(v))return "—";
  if(v==0)return "0 Kbps";
  if(v<.001)return "<1 Kbps";
  if(v<1)return Math.Min(999,(int)Math.Round(v*1000)).ToString(CultureInfo.InvariantCulture)+" Kbps";
  return v.ToString("0.00",CultureInfo.InvariantCulture)+" Mbps";
 }
 void Describe(){AccessibleName="Internet quality · "+network.Name+" · "+(network.Signal>=0?"Wi-Fi "+network.Signal+"% · ":"")+(laptop?"This laptop · ":"")+title[grade]+" · "+(Quality(grade,ping,jitter,loss)<0?"—":Quality(grade,ping,jitter,loss)+"/100")+" · "+Value(ping," ms")+" · Download "+Rate(down)+" · Upload "+Rate(up);}
 public void UpdateSpeed(string msg){
  var a=msg.Split('|');
  bool old=laptop;laptop=a.Length>=4&&a[3]=="laptop";if(old!=laptop)Invalidate();
  down=a.Length>=3?Parse(a[1]):-1;up=a.Length>=3?Parse(a[2]):-1;
  speedTime=Now();Describe();Invalidate(new Rectangle(0,123,Width,Height-123));
 }
 public void CheckAge(){
  if(last>0&&Math.Abs(Now()-last)>38)Clear(7);
  if(speedTime>0&&Math.Abs(Now()-speedTime)>6){down=up=-1;speedTime=0;Describe();Invalidate();}
 }
 public void Clear(int state){last=speedTime=0;grade=state;tcp=false;samples.Clear();ping=jitter=loss=down=up=-1;Describe();Invalidate();}
 static string Value(double data,string suffix){return data<0?"—":data.ToString("0.#",CultureInfo.InvariantCulture)+suffix;}
 void Write(Graphics g,string value,Font f,Color ink,int x,int y){
  TextRenderer.DrawText(g,value,f,new Point(x,y),ink,TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine);
 }
 void Transfer(Graphics g,int x,bool receive,double speed,Color ink){
  float start=receive?136:147, end=receive?147:136, wing=receive?143:140;
  using(var pen=new Pen(ink,1.8f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round}){
   g.DrawLine(pen,x+5,start,x+5,end);
   g.DrawLines(pen,new[]{new PointF(x+1,wing),new PointF(x+5,end),new PointF(x+9,wing)});
  }
  Write(g,receive?"Download":"Upload",label,mute,x+17,133);
  Write(g,Rate(speed),number,speed<0?mute:ink,x,153);
 }
static double Scale(double v,double a,double b,double c,double end){
  if(v<=a)return 100-10*v/a;
  if(v<=b)return 90-20*(v-a)/(b-a);
  if(v<=c)return 70-25*(v-b)/(c-b);
  return Math.Max(1,45-44*(v-c)/(end-c));
 }
 public static int Quality(int state,double p,double j,double l){
  if(state==5)return 0;
  if(p<0||state==0||state>=6)return -1;
  double lossScore=l<=0?100:l<3?90-l*20/3:l<10?70-(l-3)*25/7:Math.Max(1,45-44*(l-10)/40);
  return (int)Math.Round(Math.Min(Scale(p,50,100,180,450),Math.Min(j<0?100:Scale(j,10,25,50,150),l<0?100:lossScore)),MidpointRounding.AwayFromZero);
 }
 void Gauge(Graphics g){
  int value=Quality(grade,ping,jitter,loss);
  int[] stops={0,20,45,70,90,100};
  Color[] shades={colors[5],colors[4],colors[3],colors[2],colors[1]};
  const int cx=62,cy=58,r=42;
  for(int i=0;i<5;i++){
   using(var pen=new Pen(value<0?Color.FromArgb(59,70,85):shades[i],7f))
    g.DrawArc(pen,cx-r,cy-r,r*2,r*2,181+stops[i]*1.8f,(stops[i+1]-stops[i])*1.8f-2);
  }
  for(int i=0;i<=10;i++){
   double a=(180+i*18)*Math.PI/180;
   float x=(float)Math.Cos(a),y=(float)Math.Sin(a);
   using(var pen=new Pen(mute,1f))g.DrawLine(pen,cx+x*34,cy+y*34,cx+x*31,cy+y*31);
  }
  if(value>=0){
   double a=(180+1.8*value)*Math.PI/180;
   float x=(float)Math.Cos(a),y=(float)Math.Sin(a);
   using(var ink=new SolidBrush(white)){
    g.FillPolygon(ink,new[]{new PointF(cx+37*x,cy+37*y),new PointF(cx-3*y,cy+3*x),new PointF(cx+3*y,cy-3*x)});
    g.FillEllipse(ink,cx-5,cy-5,10,10);
   }
   using(var ink=new SolidBrush(BackColor))g.FillEllipse(ink,cx-2,cy-2,4,4);
  }
  Write(g,laptop?"QUALITY · PC":"QUALITY",caption,mute,121,13);
  Write(g,value<0?(grade==6?"Ⅱ":"—"):value.ToString(),status,value<0?mute:colors[grade],120,29);
  if(value>=0)Write(g,"/100",label,mute,121+(value==100?43:value>=10?30:22),41);
  Write(g,"5 MIN",caption,mute,239,13);
 }

readonly Font networkFont=new Font("Segoe UI Semibold",9.25f,FontStyle.Bold);
 NetworkCaption network=new NetworkCaption("","Finding network…");
 string help;
 public void SetNetwork(NetworkCaption next){
  if(next==null||network.Name==next.Name&&network.Kind==next.Kind&&network.Signal==next.Signal)return;
  network=next;
  tip.SetToolTip(this,next.Name+(next.Kind!=""&&next.Name!=next.Kind?"  ·  "+next.Kind:"")+(next.Signal>=0?" signal "+next.Signal+"%":"")+"\n"+help);
  Describe();Invalidate(new Rectangle(0,181,Width,Height-181));
 }
 public static Color SignalInk(int value){
  return value<0?mute:value>=80?colors[1]:value>=60?colors[2]:value>=40?colors[3]:colors[5];
 }
 void DrawNetwork(Graphics g){
  bool wifi=network.Kind=="Wi-Fi";
  var accent=wifi?SignalInk(network.Signal):network.Kind==""?mute:Color.FromArgb(121,188,255);
  using(var pen=new Pen(Color.FromArgb(47,58,70)))g.DrawLine(pen,16,182,Width-16,182);
  using(var p=new Pen(accent,1.6f){StartCap=LineCap.Round,EndCap=LineCap.Round})
  using(var b=new SolidBrush(accent)){
   if(wifi){
    int bars=network.Signal<0?3:network.Signal>=80?3:network.Signal>=60?2:network.Signal>=40?1:0;
    using(var subdued=new Pen(Color.FromArgb(115,accent),1.6f){StartCap=LineCap.Round,EndCap=LineCap.Round}){
     for(int i=0;i<3;i++){int r=5+i*3;g.DrawArc(i<bars?p:subdued,25-r,205-r,2*r,2*r,226,88);}
    }
    g.FillEllipse(b,23.4f,203.3f,3.2f,3.2f);
   }else{
    g.DrawRectangle(p,18,194,14,9);
    g.DrawLine(p,25,204,25,206);g.DrawLine(p,21,206,29,206);
   }
  }
  var flags=TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter;
  string kind=network.Kind==network.Name?"":network.Kind;
  string strength=wifi?(network.Signal<0?"—":network.Signal+"%"):"";
  int slot=wifi?TextRenderer.MeasureText(g,"100%",networkFont,Size.Empty,flags).Width+6:0;
  int space=kind==""?0:TextRenderer.MeasureText(g,kind,caption,Size.Empty,flags).Width+14;
  var bounds=new Rectangle(42,184,Width-60-space-slot,32);
  var textFlags=flags|TextFormatFlags.EndEllipsis;
  if(network.Name.Length>0&&network.Name[0]>='\u0590'&&network.Name[0]<='\u08ff')
   textFlags|=TextFormatFlags.RightToLeft;
  TextRenderer.DrawText(g,network.Name,networkFont,bounds,white,textFlags);
  if(space>0)TextRenderer.DrawText(g,kind,caption,new Rectangle(Width-18-space-slot,184,space,32),mute,flags|TextFormatFlags.Right);
  if(wifi)TextRenderer.DrawText(g,strength,networkFont,new Rectangle(Width-18-slot,184,slot,32),accent,flags|TextFormatFlags.Right);
 }

 protected override void OnPaint(PaintEventArgs e){
  var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(BackColor);
  Color color=colors[grade];
  using(var path=Round(.7f,.7f,Width-1.5f,Height-1.5f,16))
  using(var pen=new Pen(Color.FromArgb(54,65,78),1.3f))g.DrawPath(pen,path);
  using(var pen=new Pen(Color.FromArgb(47,58,70)))g.DrawLine(pen,16,71,Width-16,71);
  Gauge(g);DrawNetwork(g);
  using(var pen=new Pen(Color.FromArgb(60,73,87))){pen.DashStyle=DashStyle.Dot;g.DrawLine(pen,199,52,273,52);}
  float ceiling=80;
  foreach(var v in samples)ceiling=Math.Max(ceiling,v.Y*1.12f);
  using(var pen=new Pen(color,1.8f){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round})
  using(var ink=new SolidBrush(color)){
   PointF prev=PointF.Empty;
   foreach(var v in samples){
    if(v.Y<0){prev=PointF.Empty;continue;}
    float x=273+v.X*74/300,y=62-31*v.Y/ceiling;
    if(!prev.IsEmpty&&x-prev.X<7)g.DrawLine(pen,prev,new PointF(x,y));
    prev=new PointF(x,y);
   }
   if(!prev.IsEmpty)g.FillEllipse(ink,prev.X-2.6f,prev.Y-2.6f,5.2f,5.2f);
  }
  Write(g,tcp?"TCP latency":"Ping",label,mute,17,81);Write(g,"Jitter",label,mute,109,81);Write(g,"Failed checks",label,mute,201,81);
  Write(g,Value(ping," ms"),number,white,17,98);Write(g,Value(jitter," ms"),number,white,109,98);Write(g,Value(loss,"%"),number,white,201,98);
  using(var pen=new Pen(Color.FromArgb(47,58,70))){
   g.DrawLine(pen,16,124,Width-16,124);g.DrawLine(pen,145,137,145,174);
  }
  Transfer(g,17,true,down,Color.FromArgb(185,245,116));
  Transfer(g,163,false,up,Color.FromArgb(121,188,255));
 }
}
