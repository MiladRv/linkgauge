using System;
using System.IO;
using System.Windows.Forms;
using System.Drawing;
class TestWidget{
 [STAThread]static void Main(){
  Application.EnableVisualStyles();
  if(QualityWidget.Quality(1,0,0,0)!=100||QualityWidget.Quality(5,88,0,0)!=0||QualityWidget.Quality(2,50,-1,-1)!=90||QualityWidget.Quality(3,60,25,0)!=70)throw new Exception("Gauge");
  for(int i=1;i<500;i++)if(QualityWidget.Quality(2,i,0,0)>QualityWidget.Quality(2,i-1,0,0))throw new Exception("Direction");
  if(QualityWidget.Score(false,-1,0,0)!=5||QualityWidget.Score(true,40,9,0)!=1||QualityWidget.Score(true,81,12,0)!=2||QualityWidget.Score(true,45,17,5)!=3||QualityWidget.Score(true,51,60,0)!=4||QualityWidget.Score(true,-1,1,1)!=8)throw new Exception();
  if(NetworkCaption.Merge(new NetworkCaption("Wi-Fi","New"),new NetworkCaption("Wi-Fi","Old",90)).Signal!=-1)throw new Exception("Stale SSID");
  if(NetworkCaption.Merge(new NetworkCaption("Wi-Fi","New"),new NetworkCaption("Wi-Fi","New",67)).Signal!=67)throw new Exception("Fallback");
  if(NetworkCaption.Merge(new NetworkCaption("Wi-Fi","New",78),new NetworkCaption("Wi-Fi","New",67)).Signal!=78)throw new Exception("Preferred");
  if(new NetworkCaption("Ethernet","PC",100).Signal!=-1||new NetworkCaption("Wi-Fi","PC",101).Signal!=-1)throw new Exception("Invalid signal");
  foreach(int threshold in new[]{40,60,80})if(QualityWidget.SignalInk(threshold-1)==QualityWidget.SignalInk(threshold))throw new Exception("Boundary");
  using(var w=new QualityWidget(Path.GetFullPath("test.ini"),()=>{}))
  using(var b=new Bitmap(600,452))
  using(var g=Graphics.FromImage(b)){
   g.Clear(Color.FromArgb(33,38,47));
   for(int i=0;i<8;i++){
    var s=new[]{"1|42|4.1|0","1|60|12.5|0","1|107|21|3.3","1|205|52|10","0|-|25.1|16.7","1|-|-|100","0|-|-|-","0|-|-|-"}[i];
    string chart="";for(int n=0;n<31;n++)chart+=(n==0?"":",")+(1000+n*10)+":"+(int)(32+Math.Sin(n*1.4)*12+(n==15?78:0));
    w.UpdateReading("metric|1300|"+s+"|"+chart);
    if(i==5){
      w.UpdateReading("metric|1300|1|84|-|0|1300:84|TCP");
      if(!w.AccessibleName.Contains("76/100"))throw new Exception("Missing first TCP quality");
    }
    var rates=new[]{"12.58|2.14","0.124|0.02","104.345|0","0.0006|0.99999","-|-","0.1|23.55","11|24","1|1"};
    w.UpdateSpeed("speed|"+rates[i]+(i%2==0?"|laptop":"|wan"));
    if(i>5)w.Clear(i);
    if(i>5&&w.AccessibleName.Contains("Mbps"))throw new Exception("Stale rates");
    string[] networks={"Studio Wi-Fi","Pocket hotspot","Home network","Guest Wi-Fi","Home & Family | 5G","Mobile network","شبکه آزمایشی","Signal unavailable"};
    string[] kinds={"Wi-Fi","Wi-Fi","Ethernet","Wi-Fi","Wi-Fi","Mobile","Wi-Fi","Wi-Fi"};
    int[] signals={94,74,85,54,23,82,100,-1};
    string msg="network|Wi-Fi|"+Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(networks[i]))+"|"+signals[i];
    var item=NetworkCaption.FromEngine(msg);
    if(item.Name!=networks[i]||item.Signal!=signals[i])throw new Exception("Network decoding");
    w.SetNetwork(new NetworkCaption(kinds[i],networks[i],0));
    if(kinds[i]=="Wi-Fi"&&!w.AccessibleName.Contains("Wi-Fi 0%"))throw new Exception("Zero");
    w.SetNetwork(new NetworkCaption(kinds[i],networks[i],item.Signal));
    if(kinds[i]=="Wi-Fi"&&item.Signal>=0&&!w.AccessibleName.Contains("Wi-Fi "+item.Signal+"%"))throw new Exception("Same SSID refresh");
    if((kinds[i]!="Wi-Fi"||item.Signal<0)&&w.AccessibleName.Contains("%"))throw new Exception("Stale percentage");
    if(!w.AccessibleName.Contains(networks[i]))throw new Exception("Stale name");
    using(var card=new Bitmap(w.Width,w.Height)){
     w.DrawToBitmap(card,w.ClientRectangle);
     if(i<4)g.DrawImageUnscaled(card,4+(i%2)*300,3+(i/2)*226);
    }
   }
   b.Save("qa-render.png",System.Drawing.Imaging.ImageFormat.Png);
  }
  Console.WriteLine("Quality thresholds and rendering passed");
 }
}
