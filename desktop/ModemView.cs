using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

partial class ModemView:Form {
 readonly WebView2 web=new WebView2();
 readonly Timer timer=new Timer{Interval=2500};
 readonly Label label=new Label{Dock=DockStyle.Fill,ForeColor=Color.White,TextAlign=ContentAlignment.MiddleLeft,Font=new Font("Segoe UI",10)};
 readonly Button hide=new Button{Dock=DockStyle.Right,Width=100,Text="Hide"};
 readonly Button stop=new Button{Dock=DockStyle.Right,Width=125,Text="Disconnect"};
 string origin,script;bool busy,stopping,connected;int tick=0;
 readonly bool archer;
 string pendingMenu="";
 bool expanded;
 void OpenMenu(string cmd){
  pendingMenu=cmd=="archer-open"?"":cmd.Substring("archer-".Length);
  expanded=false;
  Reveal();
 }
 string[] pages={"overview","cellular","devicelist"};
 static void Say(string data){Console.WriteLine(data);Console.Out.Flush();}
 bool Allowed(string url){
  Uri u;return Uri.TryCreate(url,UriKind.Absolute,out u)&&u.GetLeftPart(UriPartial.Authority)==origin&&u.UserInfo=="";
 }
 void End(){stopping=true;if(prompt!=null)prompt.Close();timer.Stop();Close();}
 void Reveal(){Opacity=1;ShowInTaskbar=true;Show();WindowState=FormWindowState.Normal;Activate();}
 protected override void OnFormClosing(FormClosingEventArgs e){
  if(e.CloseReason==CloseReason.UserClosing&&connected&&!stopping){e.Cancel=true;Hide();return;}
  stopping=true;timer.Stop();base.OnFormClosing(e);
 }
 public ModemView(string ip,string key,string mode){
  origin="http://"+ip;
  archer=mode.StartsWith("archer-",StringComparison.Ordinal);
  Text="LinkGauge 3.9   |   "+(archer?"TP-Link Archer C20":"Irancell")+"   ·   "+ip;
  Width=1180; Height=780;MinimumSize=new Size(810,515);StartPosition=FormStartPosition.CenterScreen;
  Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
  var top=new Panel{Height=54,Dock=DockStyle.Top,Padding=new Padding(17,0,10,0),BackColor=Color.FromArgb(21,32,40)};
  label.Text="Sign in directly to Irancell to sync modem readings. Choose Auto sign-in for background sync.";
  top.Controls.Add(label);top.Controls.Add(hide);top.Controls.Add(stop);
  if(archer){
   label.Text="Sign in directly on your Archer C20. Open Status or DHCP Clients List to sync.";
   pendingMenu=mode=="archer-open"?"":mode.Substring("archer-".Length);
  }else InitSignIn(ip,key,mode,top);
  web.Dock=DockStyle.Fill;Controls.Add(web);Controls.Add(top);
  hide.Click+=(s,e)=>Hide();stop.Click+=(s,e)=>End();
  Shown+=async (sender,ev)=>{
   try{
    if(automatic)Hide();
    script=File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,archer?"archer.js":"irancell.js"));
    var path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LinkGauge",archer?"ArcherView":"IrancellView");
    var env=await CoreWebView2Environment.CreateAsync(null,path);
    var opts=env.CreateCoreWebView2ControllerOptions();opts.IsInPrivateModeEnabled=true;
    await web.EnsureCoreWebView2Async(env,opts);
    if(stopping)return;
    var c=web.CoreWebView2;
    c.Settings.AreDevToolsEnabled=false;c.Settings.AreHostObjectsAllowed=false;c.Settings.IsWebMessageEnabled=false;
    c.Settings.IsGeneralAutofillEnabled=false;c.Settings.IsPasswordAutosaveEnabled=false;
    c.NavigationStarting+=(s,e)=>e.Cancel=!Allowed(e.Uri);
    c.FrameNavigationStarting+=(s,e)=>e.Cancel=!Allowed(e.Uri);
    c.DownloadStarting+=(s,e)=>e.Cancel=true;
    c.NewWindowRequested+=(s,e)=>e.Handled=true;
    c.PermissionRequested+=(s,e)=>e.State=CoreWebView2PermissionState.Deny;
    VisibleChanged+=(s,e)=>{try{c.MemoryUsageTargetLevel=Visible?CoreWebView2MemoryUsageTargetLevel.Normal:CoreWebView2MemoryUsageTargetLevel.Low;}catch{}};
    c.Navigate(origin+"/");
    timer.Tick+=async (s,e)=>await Poll();timer.Start();
    await Task.Run(()=>{while(!stopping){
     string cmd=Console.ReadLine()??"close";
     if(stopping||IsDisposed)return;
     BeginInvoke(new Action(()=>{
      if(cmd=="close")End();
      else if(cmd=="show")Reveal();
      else if(cmd=="hide")Hide();
      else if(archer && cmd.StartsWith("archer-",StringComparison.Ordinal))OpenMenu(cmd);
      else if(!archer && cmd=="configure")Configure();
     }));
     if(cmd=="close")return;
    }});
   }catch{Say("{\"state\":\"Unavailable\"}");label.Text="Unable to open the modem dashboard.";if(archer)End();}
  };
 }
 async Task ReadArcher(){
  string menu=pendingMenu;
  if(!System.Text.RegularExpressions.Regex.IsMatch(menu,@"\A[a-z]*\z"))return;
  var result=await web.ExecuteScriptAsync("("+script+")('"+menu+"',"+(expanded?"true":"false")+")");
  if(stopping||menu!=pendingMenu||String.IsNullOrEmpty(result)||result=="null"||result.Length>65000)return;
  if(result.Contains("\"state\":\"Sign in\"")){
   label.Text="Sign in on your router. Passwords are not saved by LinkGauge.";Say(result);return;
  }
  if(result.Contains("\"state\":\"Open dashboard\"")){
   label.Text="Open Status, DHCP Clients List or Statistics on the router.";Say(result);return;
  }
  if(result.Contains("\"state\":\"Expand\"")&&!expanded){expanded=true;return;}
  pendingMenu="";
  if(result.Contains("\"state\":\"Opening\"")){label.Text="Opening router menu…";return;}
  if(!result.Contains("\"state\":\"Connected\"")){
   label.Text="Menu not found. Select it manually in the router.";Say("{\"state\":\"Unavailable\"}");return;
  }
  label.Text="Archer C20   /   Reading visible status and device tables. Review and apply settings on the router.";
  Say(result);
 }
 async Task Poll(){
  if(stopping||busy||web.Source==null||!Allowed(web.Source.AbsoluteUri))return;
  busy=true;
  try{
   if(archer){await ReadArcher();return;}
   if(waiting&&(DateTime.UtcNow-sentAt).TotalSeconds>25)Failed();
   var result=await web.ExecuteScriptAsync("("+script+")()");
   if(stopping||String.IsNullOrEmpty(result)||result=="null"||result.Length>65000)return;

   if(result.Contains("\"state\":\"Sign in\"")){
    if(connected){attempted=(DateTime.UtcNow-verifiedAt).TotalMinutes<2;connected=false;tick=0;}
    await Login();return;
   }
   if(!waiting && (connected || !result.Contains("\"page\":\"overview\"")))Say(result);
   if(result.Contains("\"state\":\"Loading\"")){if(connected&&++tick>=8){tick=0;web.CoreWebView2.Navigate(origin+"/overview");}return;}
   if(!result.Contains("\"state\":\"Connected\"")){label.Text="Open Dashboard in the modem menu to resume syncing.";return;}
   if(!connected&&result.Contains("\"page\":\"overview\"")){
    ConfirmDashboard();connected=true;tick=0;Say(result);
    label.Text="Connected. Reading Dashboard, Cellular Network and DHCP leases. Hide to continue syncing.";
   }
   if(connected&&++tick>=4){
    tick=0;
    int pos=Array.IndexOf(pages,web.Source.AbsolutePath.Trim('/'));
    if(pos>=0)web.CoreWebView2.Navigate(origin+"/"+pages[(pos+1)%pages.Length]);
   }
  }catch{if(!stopping)label.Text="Waiting for the modem…";}
  finally{busy=false;}
 }
 [STAThread]static void Main(string[] args){
  System.Net.IPAddress ip;
  if(args.Length!=3||!System.Text.RegularExpressions.Regex.IsMatch(args[1],"^[0-9a-f]{24}$")||!System.Net.IPAddress.TryParse(args[0],out ip)||ip.AddressFamily!=System.Net.Sockets.AddressFamily.InterNetwork)return;
  Console.SetOut(new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true});
  Console.SetIn(new StreamReader(Console.OpenStandardInput(),Encoding.UTF8,true));
  Application.EnableVisualStyles();Application.Run(new ModemView(ip.ToString(),args[1],args[2]));
 }
}
