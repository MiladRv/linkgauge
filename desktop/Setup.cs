using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Linq;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
[assembly:AssemblyTitle("LinkGauge Setup")]
[assembly:AssemblyProduct("LinkGauge")]
[assembly:AssemblyVersion("3.8.0.0")]
class Setup {
 const string Name="LinkGauge",RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run",UnKey=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\LinkGauge3";
 static readonly string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
 static readonly string folder=Path.Combine(local,"Programs",Name);
 static readonly string data=Path.Combine(local,"LinkGauge","3","data","measurements.sqlite");
 static readonly string exe=Path.Combine(folder,Name+".exe"),uninstall=Path.Combine(folder,"Uninstall.exe");
 static readonly string[] links={Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),Name+".lnk"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),Name+".lnk")};
 static readonly string id=@"Local\LinkGauge3."+System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
 static string Q(string s){return "\""+s+"\"";}
 static bool Owned(){return File.Exists(Path.Combine(folder,".netapp3"))&&File.ReadAllText(Path.Combine(folder,".netapp3"))=="LinkGauge 3";}
 static bool quiet;static string argsForLaunch="";
 static void StopApp(){
  EventWaitHandle ev;
  if(EventWaitHandle.TryOpenExisting(id+".quit",out ev)){
   using(ev)ev.Set();
   for(int i=0;i<100;i++){Mutex m;if(!Mutex.TryOpenExisting(id,out m))return;m.Dispose();Thread.Sleep(150);}
   throw new Exception("Exit LinkGauge from the system tray and try again.");
  }
 }
 static void Shortcuts(bool install){
  dynamic sh=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
  foreach(string link in links){
   if(!install&&!File.Exists(link))continue;
   dynamic sc=sh.CreateShortcut(link);
   if(File.Exists(link)&&!String.Equals((string)sc.TargetPath,exe,StringComparison.OrdinalIgnoreCase))continue;
   if(install){sc.TargetPath=exe;sc.Description=Name+" 3.8";sc.WorkingDirectory=folder;sc.IconLocation=exe+",0";sc.Save();}
   else File.Delete(link);
  }
 }
 static void NoLink(string dir){
  if(Directory.Exists(dir)&&(File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw new IOException("Unexpected installation folder.");
 }
 static void Extract(string target){
  using(var input=Assembly.GetExecutingAssembly().GetManifestResourceStream("Payload"))
  using(var zip=new ZipArchive(input,ZipArchiveMode.Read)){
   foreach(var entry in zip.Entries){
    string dest=Path.GetFullPath(Path.Combine(target,entry.FullName));
    if(!dest.StartsWith(target+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new IOException("Invalid file path.");
    Directory.CreateDirectory(Path.GetDirectoryName(dest));if(entry.Name!="")entry.ExtractToFile(dest);
   }
  }
 }
 static void MoveAfterShutdown(string source,string destination){
  // WebView2 children may briefly retain the installation directory after exit.
  for(int n=0;;n++){
   try{Directory.Move(source,destination);return;}
   catch(IOException){if(n==24||Directory.Exists(destination)||!Directory.Exists(source))throw;}
   catch(UnauthorizedAccessException){if(n==24||Directory.Exists(destination)||!Directory.Exists(source))throw;}
   Thread.Sleep(400);
  }
 }
 static void Install(){
  string prior=(string)Registry.GetValue(@"HKEY_CURRENT_USER\"+RunKey,Name,"")??"";
  if(prior!=""&&!prior.StartsWith(Q(exe),StringComparison.OrdinalIgnoreCase))throw new Exception("A different startup entry already uses this name.");
  NoLink(folder);bool update=Owned();
  if(Directory.Exists(folder)&&!update)throw new Exception("The target folder is already in use.");
  string stage=folder+".stage-"+Guid.NewGuid().ToString("N");
  string backup=folder+".previous-"+Guid.NewGuid().ToString("N");
  Directory.CreateDirectory(stage);Extract(stage);
  File.WriteAllText(Path.Combine(stage,".netapp3"),"LinkGauge 3");
  if(update)StopApp();
  var listener=new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback,8875);
  try{listener.Start();}
  catch(System.Net.Sockets.SocketException){throw new Exception("Local port 8875 is already in use. Close the other app first.");}
  finally{listener.Stop();}
   if(update)MoveAfterShutdown(folder,backup);
   try{MoveAfterShutdown(stage,folder);}catch{if(update)MoveAfterShutdown(backup,folder);throw;}
   Shortcuts(true);
   using(var k=Registry.CurrentUser.CreateSubKey(UnKey)){
    k.SetValue("DisplayName",Name);k.SetValue("DisplayVersion","3.8.0");k.SetValue("InstallLocation",folder);
    k.SetValue("DisplayIcon",exe);k.SetValue("UninstallString",Q(uninstall));k.SetValue("NoModify",1);k.SetValue("NoRepair",1);
    k.SetValue("EstimatedSize",(int)(Directory.GetFiles(folder,"*",SearchOption.AllDirectories).Sum(f=>new FileInfo(f).Length)/1024));
   }
   if(prior!=""||!update)using(var k=Registry.CurrentUser.CreateSubKey(RunKey))k.SetValue(Name,Q(exe)+" --tray");
   Process.Start(new ProcessStartInfo(exe,argsForLaunch){WorkingDirectory=folder});
   if(update)try{RemoveFiles(backup);}catch{}
 }
 static void RemoveFiles(string dest){
  NoLink(dest);NoLink(Path.Combine(dest,"engine"));NoLink(Path.Combine(dest,"engine","router"));
  using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Names"))){
   string line;
   while((line=reader.ReadLine())!=null){
    if(line.Length==0)continue;
    string file=Path.GetFullPath(Path.Combine(dest,line));
    if(!file.StartsWith(dest+"\\",StringComparison.OrdinalIgnoreCase))throw new IOException("Invalid path.");
    File.Delete(file);
   }
  }
  File.Delete(Path.Combine(dest,"Uninstall.exe"));File.Delete(Path.Combine(dest,".netapp3"));
  foreach(string sub in new[]{@"engine\router","engine",""}){
   string dir=Path.Combine(dest,sub);
   if(Directory.Exists(dir)&&Directory.GetFileSystemEntries(dir).Length==0)Directory.Delete(dir,false);
  }
 }
 static void Remove(){
  NoLink(folder);if(!Owned())throw new Exception("Installation could not be verified.");
  StopApp();Thread.Sleep(700);
  Shortcuts(false);
  using(var key=Registry.CurrentUser.OpenSubKey(RunKey,true)){
   if(key!=null&&Convert.ToString(key.GetValue(Name)).StartsWith(Q(exe),StringComparison.OrdinalIgnoreCase))key.DeleteValue(Name,false);
  }
  foreach(string name in new[]{"router-login.dpapi","router-login.dpapi.new","router-login.pending"}){
   string item=Path.Combine(Path.GetDirectoryName(data),name);if(File.Exists(item))File.Delete(item);
  }
  if(Directory.Exists(Path.GetDirectoryName(data)))foreach(string item in Directory.GetFiles(Path.GetDirectoryName(data),"irancell-*.dpapi*"))
   if(System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(item),@"^irancell-[0-9a-f]{24}\.dpapi(\.new|\.pending)?$"))File.Delete(item);
  RemoveFiles(folder);Registry.CurrentUser.DeleteSubKey(UnKey,false);
  MessageBox.Show("LinkGauge was removed. Your history and settings are still in "+Path.GetDirectoryName(data)+".",Name);
 }
 [STAThread]static int Main(string[] args){
  try{
   Application.EnableVisualStyles();
   quiet=args.Contains("--install");if(args.Contains("--tray"))argsForLaunch="--tray";
   using(var mutex=new Mutex(false,id+".setup")){
    if(!mutex.WaitOne(6000))throw new Exception("Another setup is running.");
    try{
#if REMOVE
     if(args.Contains("--remove")&&!String.Equals(uninstall,Application.ExecutablePath,StringComparison.OrdinalIgnoreCase)){Remove();return 0;}
     if(MessageBox.Show("Uninstall LinkGauge? This closes the app and removes its saved router sign-in, shortcuts and startup entry. History and settings will be kept.",Name,MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return 0;
     string temp=Path.Combine(Path.GetTempPath(),"LinkGauge-Remove-"+Guid.NewGuid().ToString("N")+".exe");
     File.Copy(Application.ExecutablePath,temp);Process.Start(temp,"--remove");
#else
     if(!quiet&&MessageBox.Show("Install LinkGauge 3.8 for this Windows account?\n\nSetup adds Desktop and Start menu shortcuts and preserves your startup preference. The app starts at sign-in by default. An update closes the running copy.\n\n"+folder,Name+" Setup",MessageBoxButtons.OKCancel,MessageBoxIcon.Information)!=DialogResult.OK)return 0;
     Install();
#endif
    }finally{mutex.ReleaseMutex();}
   }
   return 0;
  }catch(Exception e){
   if(quiet)File.WriteAllText(Path.Combine(Path.GetTempPath(),"LinkGauge-Setup-Error.txt"),e.ToString());
   else MessageBox.Show(e.Message,Name+" Setup",MessageBoxButtons.OK,MessageBoxIcon.Error);return 1;
  }
 }
}
