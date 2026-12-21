using System;
using System.IO;
using System.Drawing;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Reflection;
[assembly:AssemblyTitle("LinkGauge")]
[assembly:AssemblyProduct("LinkGauge")]
[assembly:AssemblyVersion("3.8.0.0")]
class Desktop : Form {
 const string Product="LinkGauge", RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
 static string root=AppDomain.CurrentDomain.BaseDirectory;
 static string engine=Path.Combine(root,"engine");
 static string profile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LinkGauge","3");
 static string url="http://127.0.0.1:8875/";
 static string id=@"Local\LinkGauge3."+System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
 static EventWaitHandle show,quit;
 static bool preview=false;
 WebView2 web;
 QualityWidget widget;
 ToolStripMenuItem widgetOption;
 bool loadingPanel;
 long lastAgeCheck;
 readonly Label splash=new Label{Dock=DockStyle.Fill,Text="Starting the local monitor…",TextAlign=ContentAlignment.MiddleCenter,ForeColor=Color.FromArgb(185,245,116),Font=new Font("Segoe UI",15)};
 readonly NotifyIcon tray=new NotifyIcon();
 readonly ContextMenuStrip menu=new ContextMenuStrip();
 readonly System.Windows.Forms.Timer tick=new System.Windows.Forms.Timer{Interval=300};
 ToolStripMenuItem startup,pause,phoneButton;
 Process monitor,phone;
 Form share;
 bool paused,closing,ready,background;
 string priorError;
 bool InStartup(){
  if(preview)return false;
  using(var k=Registry.CurrentUser.OpenSubKey(RunKey)){
   if(k==null||!Convert.ToString(k.GetValue(Product)).StartsWith("\""+Application.ExecutablePath+"\"",StringComparison.OrdinalIgnoreCase))return false;
  }
  using(var k=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run")){
   byte[] val=k==null?null:k.GetValue(Product) as byte[];
   return val==null||val.Length==0||(val[0]!=3&&val[0]!=7);
  }
 }
 void ToggleStartup(){
  if(preview)return;
  bool active=InStartup();
  using(var k=Registry.CurrentUser.CreateSubKey(RunKey)){
   string prior=Convert.ToString(k.GetValue(Product));
   if(prior!=""&&!prior.StartsWith("\""+Application.ExecutablePath+"\"",StringComparison.OrdinalIgnoreCase)){Info("Another version is registered for sign-in. Run Setup to update it.");return;}
   if(active)k.DeleteValue(Product,false);else k.SetValue(Product,"\""+Application.ExecutablePath+"\" --tray");
  }
  if(!active&&!InStartup())Info("Windows has disabled this startup item. Enable LinkGauge in Task Manager > Startup apps.");
  RefreshStatus();
 }
 void Info(string text){MessageBox.Show(text,Product,MessageBoxButtons.OK,MessageBoxIcon.Information);}
 ToolStripMenuItem Item(string title,string command){
  var i=new ToolStripMenuItem(title);
  i.Click+=(s,e)=>Dispatch(command);menu.Items.Add(i);return i;
 }
 void Normal(){
  background=false;Show();WindowState=FormWindowState.Normal;Activate();BringToFront();
  if(ready&&web==null)LoadPanel();
 }
 void RefreshStatus(){
  tray.Text=Product+" 3.8 · "+(!ready?"Starting":paused?"Paused":"Monitoring");
  pause.Text=paused?"Resume Monitoring":"Pause Monitoring";
  pause.Enabled=ready;phoneButton.Enabled=ready&&!paused&&!preview;
  phoneButton.Text=phone==null?"Phone Access…":"Show Phone Link";
  startup.Checked=InStartup();
  widgetOption.Checked=widget.EnabledByUser;
  if(web!=null&&web.CoreWebView2!=null&&web.CoreWebView2.Source!=null&&web.CoreWebView2.Source.StartsWith(url,StringComparison.Ordinal))web.CoreWebView2.PostWebMessageAsString("update");
 }
 void Dispatch(string cmd){
  try{
   if(cmd=="show")Normal();
   if(cmd=="widget"){widget.Toggle();widgetOption.Checked=widget.EnabledByUser;}
   if(cmd=="locate"){widget.ResetPosition();if(!widget.EnabledByUser)widget.Toggle();else widget.BringBack();}
   if(cmd=="browser"&&ready)OpenBrowser(url);
   if(cmd=="startup")ToggleStartup();
   if(cmd=="forget"&&ready&&!preview&&MessageBox.Show(this,"Stop router sync and remove the saved sign-in from this Windows account? Your history will be kept.",Product,MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes)monitor.StandardInput.WriteLine("forget");
   if(cmd=="exit")End();
   if(cmd=="restart"){StopShare();StopEngine();StartEngine();}
   if(cmd=="phone"&&ready&&!paused&&!preview)StartShare();
   if(cmd=="toggle")cmd=paused?"resume":"pause";
   if((cmd=="pause"||cmd=="resume")&&ready&&paused!=(cmd=="pause")){
    if(cmd=="pause"&&MessageBox.Show("Pause network and printer checks? This closes phone access and the TP-Link window. You may need to sign in again.",Product,MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
    monitor.StandardInput.WriteLine(cmd);
   }
  }catch(Exception e){Info(e.Message);}
 }
 static void OpenBrowser(string address){
  if(address!=url&&address!="http://192.168.1.1/")return;
  string chrome=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"Google\Chrome\Application\chrome.exe");
  if(File.Exists(chrome))Process.Start(chrome,address);else Process.Start(address);
 }
 Process Worker(string arg,Action<string> receive,Action exited){
  var p=new Process();
  p.StartInfo=new ProcessStartInfo(Path.Combine(engine,"python.exe"),"-B -u home.py "+arg){WorkingDirectory=engine,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
  p.EnableRaisingEvents=true;
  p.OutputDataReceived+=(s,e)=>{if(e.Data!=null)Post(()=>{if(p==monitor||p==phone)receive(e.Data);});};
  p.ErrorDataReceived+=(s,e)=>{if(e.Data!=null&&p==monitor)priorError=e.Data;};
  p.Exited+=(s,e)=>Post(()=>{if(p==monitor||p==phone)exited();});
  p.Start();p.BeginOutputReadLine();p.BeginErrorReadLine();
  return p;
 }
 void Post(Action action){
  try{if(!closing&&IsHandleCreated)BeginInvoke(new Action(()=>{if(!closing)action();}));}catch(InvalidOperationException){}
 }
 void Stop(ref Process p){
  var child=p;p=null;if(child==null)return;
  try{
   if(!child.HasExited){try{child.StandardInput.WriteLine("exit");}catch(IOException){}
    if(!child.WaitForExit(5500)){child.Kill();child.WaitForExit(1200);}
   }
  }catch(InvalidOperationException){}finally{child.Dispose();}
 }
 void StopEngine(){ready=false;Stop(ref monitor);}
 void StopShare(){
  Stop(ref phone);
  var f=share;share=null;if(f!=null&&!f.IsDisposed)f.Close();
  if(!closing)RefreshStatus();
 }
 void StartShare(){
  if(share!=null){share.Show();share.Activate();return;}
  if(phone!=null)return;
  if(MessageBox.Show("Share a read-only link on your home network for up to 30 minutes? HTTP is unencrypted. Only use this on your trusted home network.",Product,MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
  phone=Worker("--phone",line=>{
   if(!line.StartsWith("http://192.168.1."))return;
   var f=new Form{Text="Phone access",Icon=Icon,Font=new Font("Segoe UI",10),StartPosition=FormStartPosition.CenterScreen,ClientSize=new Size(525,195),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false};
   var box=new TextBox{ReadOnly=true,Text=line,Bounds=new Rectangle(20,83,482,36)};
   var copy=new Button{Text="Copy link",Bounds=new Rectangle(20,133,130,38)};
   copy.Click+=(o,e)=>{try{Clipboard.SetText(line);copy.Text="Copied";}catch{box.SelectAll();box.Focus();}};
   var end=new Button{Text="Stop sharing",Bounds=new Rectangle(360,133,142,38)};end.Click+=(o,e)=>f.Close();
   f.Controls.AddRange(new Control[]{new Label{Text="Open this private link on your home Wi-Fi. Read-only access ends in 30 minutes or when you close this window.",Bounds=new Rectangle(20,18,480,60)},box,copy,end});
   share=f;f.FormClosed+=(o,e)=>{if(share==f){share=null;Stop(ref phone);RefreshStatus();}};f.Show();RefreshStatus();
  },()=>{bool failed=share==null;StopShare();if(failed)Info("Unable to share. Check the home connection and try again.");});
 }
 NetworkCaption fallback,nativeName;
 long fallbackTime;
 bool readingName;
 void ShowNetwork(){
  var recent=Math.Abs(DateTime.UtcNow.Ticks-fallbackTime)<TimeSpan.TicksPerSecond*23;
  widget.SetNetwork(NetworkCaption.Merge(nativeName,recent?fallback:null));
 }
 long nameChecked;
 void RefreshName(){
  if(!widget.Visible||paused||closing||readingName)return;
  long now=DateTime.UtcNow.Ticks;
  if(Math.Abs(now-nameChecked)<TimeSpan.TicksPerSecond*5)return;
  readingName=true;nameChecked=now;
  Task.Run(()=>{
   var current=NetworkCaption.Current();
   Post(()=>{
    readingName=false;
    if(paused||!widget.Visible)return;
    nativeName=current;
    ShowNetwork();
   });
  });
 }

 void WidgetMode(){
  if(!ready||closing||monitor==null)return;
  try{monitor.StandardInput.WriteLine(widget.Visible?"widget-on":"widget-off");}catch(IOException){}catch(InvalidOperationException){}
 }
 void StartEngine(){
  ready=false;paused=false;widget.Clear(0);nameChecked=0;RefreshName();priorError=null;splash.Text="Starting the local monitor…";splash.Visible=true;splash.BringToFront();
  RefreshStatus();
  monitor=Worker(preview?"--preview":"",line=>{
   if(line.StartsWith("network|",StringComparison.Ordinal)){
    fallback=NetworkCaption.FromEngine(line);
    fallbackTime=DateTime.UtcNow.Ticks;
    if(!paused&&widget.Visible)ShowNetwork();
    return;
   }
   if(line.StartsWith("metric|",StringComparison.Ordinal)){if(!paused)widget.UpdateReading(line);return;}
   if(line=="stale"){widget.Clear(7);return;}
   if(line.StartsWith("speed|",StringComparison.Ordinal)){if(!paused&&widget.Visible)widget.UpdateSpeed(line);return;}
   if(line=="ready"){ready=true;WidgetMode();if(Visible)LoadPanel();}
   if(line=="paused"){paused=true;fallback=nativeName=null;widget.SetNetwork(new NetworkCaption("","Monitoring paused"));widget.Clear(6);StopShare();}
   if(line=="running"){paused=false;widget.Clear(0);nameChecked=0;RefreshName();}
   if(line=="forget-error")Info("Unable to remove the sign-in. Close the router window and try again.");
   if(line=="forgotten")Info("Router sign-in removed. Background sync is off.");
   if(line=="busy")Info("Wait for the speed test to finish.");
   if(line=="occupied")priorError="Local port is in use. Exit the earlier monitor before starting this version.";
   RefreshStatus();
  },()=>{
   int code=monitor.ExitCode;
   if(code!=0)Info(priorError??"The local monitor could not start.");
   End();
  });
 }
 void ReleasePanel(){
  if(web==null)return;
  var old=web;web=null;Controls.Remove(old);old.Dispose();
  splash.Text="Opening dashboard…";splash.Visible=true;
 }
 async void LoadPanel(){
  if(closing||loadingPanel||!Visible)return;
  loadingPanel=true;
  if(web==null){
   web=new WebView2{DefaultBackgroundColor=BackColor,Dock=DockStyle.Fill};
   Controls.Add(web);splash.BringToFront();
  }
  var panel=web;
  try{
   if(web.CoreWebView2==null){
    var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(profile,preview?"Preview":"WebView"));
    if(closing||panel!=web)return;
    await panel.EnsureCoreWebView2Async(env);
    if(closing||panel!=web)return;
    var c=web.CoreWebView2;
    c.Settings.AreHostObjectsAllowed=false;c.Settings.IsPasswordAutosaveEnabled=false;
    c.Settings.IsGeneralAutofillEnabled=false;c.Settings.IsWebMessageEnabled=true;
    c.NavigationStarting+=(s,e)=>{if(!e.Uri.StartsWith(url,StringComparison.Ordinal)){e.Cancel=true;OpenBrowser(e.Uri);}};
    c.NewWindowRequested+=(s,e)=>{e.Handled=true;OpenBrowser(e.Uri);};
    c.PermissionRequested+=(s,e)=>e.State=CoreWebView2PermissionState.Deny;
    c.WebMessageReceived+=(s,e)=>{
     if(!e.Source.StartsWith(url,StringComparison.Ordinal))return;
     string cmd;
     try{cmd=e.TryGetWebMessageAsString();}catch{return;}
     if(cmd=="widget"||cmd=="startup"||cmd=="pause"||cmd=="resume"||cmd=="phone"||cmd=="browser"||cmd=="forget")Dispatch(cmd);
    };
    c.NavigationCompleted+=(s,e)=>{if(panel!=web)return;splash.Visible=!e.IsSuccess;if(!e.IsSuccess)splash.Text="Dashboard unavailable. Use Restart in the tray menu.";};
    c.ProcessFailed+=(s,e)=>{if(!closing&&ready&&panel==web)web.Reload();};
   }
   web.CoreWebView2.Navigate(url);
  }catch(Exception){if(!closing&&panel==web){ReleasePanel();splash.Text="Unable to open WebView2. Use Open in Chrome from the tray menu.";}}
  finally{loadingPanel=false;if(!closing&&ready&&Visible&&web==null&&panel.IsDisposed&&splash.Text=="Opening dashboard…")BeginInvoke(new Action(LoadPanel));}
 }
 void End(){if(closing)return;closing=true;Close();}
 protected override void SetVisibleCore(bool value){if(background&&value){if(!IsHandleCreated)CreateHandle();value=false;}base.SetVisibleCore(value);}
 protected override void OnFormClosing(FormClosingEventArgs e){
  if(!closing&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();ReleasePanel();return;}
  closing=true;tick.Stop();widget.Dispose();tray.Visible=false;StopShare();StopEngine();tray.Dispose();menu.Dispose();
  base.OnFormClosing(e);
 }
 Desktop(bool hidden){
  background=hidden;Text=Product+" 3.8"+(preview?" · Preview":"");Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
  StartPosition=FormStartPosition.CenterScreen;Size=new Size(Math.Min(Screen.PrimaryScreen.WorkingArea.Width,1300),Math.Min(Screen.PrimaryScreen.WorkingArea.Height,875));
  MinimumSize=new Size(670,510);BackColor=Color.FromArgb(14,17,21);
  widget=new QualityWidget(Path.Combine(profile,preview?"preview-widget.ini":"widget.ini"),Normal);
  widget.VisibleChanged+=(s,e)=>{nameChecked=0;fallback=nativeName=null;widget.SetNetwork(new NetworkCaption("",paused?"Monitoring paused":"Finding network…"));RefreshName();widget.UpdateSpeed("speed|-|-");WidgetMode();};
  Controls.Add(splash);
  Resize+=(s,e)=>{if(WindowState==FormWindowState.Minimized)Hide();};
  VisibleChanged+=(s,e)=>{
   if(web==null||web.CoreWebView2==null||closing)return;
   try{web.CoreWebView2.MemoryUsageTargetLevel=Visible?CoreWebView2MemoryUsageTargetLevel.Normal:CoreWebView2MemoryUsageTargetLevel.Low;}catch(Exception){}
  };
  Item("Open Dashboard","show").Font=new Font(menu.Font,FontStyle.Bold);Item("Open in Chrome","browser");
  widgetOption=Item("Show Internet Widget","widget");Item("Reset Widget Position","locate");
  phoneButton=Item("Phone Access…","phone");menu.Items.Add(new ToolStripSeparator());
  pause=Item("Pause Monitoring","toggle");Item("Restart Monitor","restart");
  startup=Item("Run at Sign-in","startup");startup.Enabled=!preview;
  menu.Items.Add(new ToolStripSeparator());Item("Exit","exit");
  menu.Opening+=(s,e)=>RefreshStatus();
  tray.Icon=Icon;tray.ContextMenuStrip=menu;tray.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left)Normal();};tray.Visible=true;
  tick.Tick+=(s,e)=>{if(DateTime.UtcNow.Ticks-lastAgeCheck>TimeSpan.TicksPerSecond*3){lastAgeCheck=DateTime.UtcNow.Ticks;widget.CheckAge();RefreshName();}if(quit.WaitOne(0)){End();return;}if(show.WaitOne(0))Normal();};tick.Start();
  var h=Handle;StartEngine();BeginInvoke(new Action(widget.BringBack));
 }
 [STAThread]static void Main(string[] args){
  preview=Array.IndexOf(args,"--preview")>=0;if(preview){url="http://127.0.0.1:8877/";id+=".Preview";}
  bool hidden=Array.IndexOf(args,"--tray")>=0;
  bool first;
  using(var single=new Mutex(true,id,out first)){
   if(!first){if(!hidden){EventWaitHandle other;if(EventWaitHandle.TryOpenExisting(id+".show",out other))using(other)other.Set();}return;}
   show=new EventWaitHandle(false,EventResetMode.AutoReset,id+".show");quit=new EventWaitHandle(false,EventResetMode.AutoReset,id+".quit");
   Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
   try{Application.Run(new Desktop(hidden));}catch(Exception e){MessageBox.Show(e.Message,Product);}
  }
 }
}
