using System;
using System.IO;
using System.Drawing;
using System.Net;
using System.Text;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

partial class RouterWindow {
 const string Origin="http://192.168.1.1/";
 static readonly string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LinkGauge","3","data");
 static readonly string saved=Path.Combine(dir,"router-login.dpapi");
 static readonly string blocked=Path.Combine(dir,"router-login.pending");
 static string ReadMac(){
  try{
   var value=File.ReadAllText(Path.Combine(dir,"router.txt")).Trim().Replace(':','-').ToUpperInvariant();
   if(System.Text.RegularExpressions.Regex.IsMatch(value,@"^[0-9A-F][02468ACE](-[0-9A-F]{2}){5}$")&&value!="00-00-00-00-00-00")return value;
  }catch(IOException){}catch(UnauthorizedAccessException){}
  return "";
 }
 static readonly string routerMac=ReadMac();
 static readonly byte[] scope=Encoding.UTF8.GetBytes("LinkGauge | TL-WR840N | "+routerMac.Replace("-",""));
 static readonly JavaScriptSerializer json=new JavaScriptSerializer();
 readonly Button setup=new Button{Text="Auto sign-in…",Width=138,Dock=DockStyle.Right,ForeColor=Color.Black};
 readonly Button hide=new Button{Text="Hide",Width=75,Dock=DockStyle.Right,ForeColor=Color.Black};
 bool invisible,ending,configure,attempted,waiting,wasConnected,revealed;
 byte[] pending;
 DateTime sentAt;
 DateTime connectedAt;
 Form prompt;
 [DllImport("iphlpapi.dll",ExactSpelling=true)]
 static extern int SendARP(uint destination,uint source,byte[] address,ref int length);
 static bool VerifiedHome(){
  try{
   byte[] mac=new byte[6];int n=6;
   var ip=BitConverter.ToUInt32(IPAddress.Parse("192.168.1.1").GetAddressBytes(),0);
   return routerMac.Length==17&&SendARP(ip,0,mac,ref n)==0&&n==6&&BitConverter.ToString(mac)==routerMac;
  }catch{return false;}
 }
 static byte[] Seal(string[] values){
  byte[] b=Encoding.UTF8.GetBytes(json.Serialize(values));
  try{return ProtectedData.Protect(b,scope,DataProtectionScope.CurrentUser);}
  finally{Array.Clear(b,0,b.Length);}
 }
 static string[] Open(byte[] data){
  byte[] b=ProtectedData.Unprotect(data,scope,DataProtectionScope.CurrentUser);
  try{return json.Deserialize<string[]>(Encoding.UTF8.GetString(b));}
  finally{Array.Clear(b,0,b.Length);}
 }
 protected override void SetVisibleCore(bool value){
  if(invisible&&value){if(!IsHandleCreated)CreateHandle();value=false;}
  base.SetVisibleCore(value);
 }
 void Reveal(){
  invisible=false;revealed=true;WindowState=FormWindowState.Normal;Show();Activate();
 }
 void Background(){invisible=true;Hide();}
 protected override void OnFormClosing(FormClosingEventArgs e){
  if(!ending&&e.CloseReason==CloseReason.UserClosing&&cycle.Checked&&(waiting||wasConnected)){
   Background();e.Cancel=true;return;
  }
  ending=true;timer.Stop();pending=null;
  base.OnFormClosing(e);
 }
 string[] Ask(bool hasUser){
  using(var f=new Form{Text="LinkGauge  |  Automatic router sign-in",Font=new Font("Segoe UI",10),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,ClientSize=new Size(504,hasUser?412:354),MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false}){
   var title=new Label{Left=22,Top=17,Width=462,Height=35,Text="TP-Link TL-WR840N  ·  192.168.1.1",Font=new Font("Segoe UI Semibold",13)};
   var note=new Label{Left=22,Top=54,Width=456,Height=101,Text="After a successful sign-in, Windows encrypts your password for this account. The app can then sync in the background. This router uses HTTP. Enable only on your trusted home network."};
   int y=hasUser?217:159;
   var user=new TextBox{Left=23,Top=181,Width=454,Visible=hasUser,MaxLength=128};
   var pass=new TextBox{Left=23,Top=y+23,Width=454,MaxLength=256,UseSystemPasswordChar=true,ShortcutsEnabled=true};
   var allow=new CheckBox{Left=23,Top=y+60,Width=458,Height=45,Text="Save for this Windows account and sign in automatically on my home network."};
   var yes=new Button{Left=298,Top=y+124,Width=179,Height=40,Text="Sign in and save",DialogResult=DialogResult.OK,Enabled=false};
   var cancel=new Button{Left=181,Top=y+124,Width=105,Height=40,Text="Cancel",DialogResult=DialogResult.Cancel};
   EventHandler check=(s,e)=>yes.Enabled=allow.Checked&&pass.TextLength>0&&(!hasUser||user.TextLength>0);
   allow.CheckedChanged+=check;pass.TextChanged+=check;user.TextChanged+=check;
   f.Controls.AddRange(new Control[]{title,note,new Label{Left=22,Top=157,Width=250,Text="Router username",Visible=hasUser},user,new Label{Left=22,Top=y,Width=350,Text="Router admin password"},pass,allow,cancel,yes});
   f.AcceptButton=yes;f.CancelButton=cancel;prompt=f;
   try{if(f.ShowDialog(this)!=DialogResult.OK)return null;return new[]{user.Text,pass.Text};}
   finally{pass.Clear();prompt=null;}
  }
 }
 const string FormCheck=@"const visible=el=>!!(el&&el.getClientRects().length&&getComputedStyle(el).visibility!=='hidden'&&!el.disabled);
 const p=document.querySelector('#login-container #pcPassword'), u=document.getElementById('userName'), button=document.getElementById('loginBtn');
 if(location.origin!=='http://192.168.1.1'||location.pathname!=='/'||document.readyState!=='complete'||!visible(p)||p.type!=='password'||!visible(button)||!document.documentElement.innerHTML.includes('TL-WR840N')||visible(document.getElementById('change-pcPassword')))return 0;";
 void Feedback(string msg){
  state.Text=msg;
  Send(json.Serialize(new {state=msg}));
 }
 void Fail(){
  pending=null;waiting=false;attempted=true;configure=false;setup.Enabled=true;
  Feedback("Sign-in required");
  state.Text="Sign-in stopped. Check the router page or choose Auto sign-in to update your password.";
 }
 async Task SignIn(){
  if(ending||prompt!=null)return;
  if(waiting){
   if((DateTime.UtcNow-sentAt).TotalSeconds>22)Fail();
   else Feedback("Signing in");
   return;
  }
  if(wasConnected){
   if((DateTime.UtcNow-connectedAt).TotalMinutes<2)attempted=true;
   else attempted=false;
   wasConnected=false;
  }
  if(!configure&&(attempted||!cycle.Checked||!File.Exists(saved)||File.Exists(blocked))){
   if(!attempted)state.Text="Sign in on the router page, or choose Auto sign-in for background sync.";
   return;
  }
  if(web.CoreWebView2.Source!=Origin)return;
  var mode=await web.ExecuteScriptAsync("(()=>{"+FormCheck+"return visible(u)?2:1})()");
  if(mode!="1"&&mode!="2")return;
  if(!await Task.Run(()=>VerifiedHome())){Feedback("Home router not verified");return;}
  bool manual=configure;
  configure=false;
  if(ending)return;
  try{
   if(manual){
    var input=Ask(mode=="2");if(input==null){attempted=true;return;}
    pending=Seal(input);Array.Clear(input,0,input.Length);
   }
   if(ending||!cycle.Checked||web.CoreWebView2.Source!=Origin||!await Task.Run(()=>VerifiedHome())){Fail();return;}
   if(!manual&&(!File.Exists(saved)||File.Exists(blocked))){Fail();return;}
   var values=Open(manual?pending:File.ReadAllBytes(saved));
   if(values.Length!=2||String.IsNullOrEmpty(values[1])||(mode=="2"&&String.IsNullOrEmpty(values[0]))){Fail();return;}
   attempted=true;waiting=true;setup.Enabled=false;sentAt=DateTime.UtcNow;
   if(File.Exists(saved))File.WriteAllText(blocked,"Pending confirmation");
   string js="(()=>{"+FormCheck+@"if((visible(u)?2:1)!="+mode+@")return 0;
    const input="+json.Serialize(values)+@";
    function fill(el,val){el.focus();el.value=val;el.dispatchEvent(new Event('input',{bubbles:true}));el.dispatchEvent(new Event('change',{bubbles:true}));el.blur();}
    if(visible(u))fill(u,input[0]);fill(p,input[1]);button.click();return 1})()";
   Array.Clear(values,0,values.Length);
   if(ending||web.CoreWebView2.Source!=Origin){Fail();return;}
   Feedback("Signing in");
   var sent=await web.ExecuteScriptAsync(js);
   if(sent=="0")Fail();
  }catch{Fail();}
 }
 void Connected(){
  if(!wasConnected){connectedAt=DateTime.UtcNow;wasConnected=true;}
  if(configure){
   configure=false;state.Text="Already connected. Stop sync before changing your saved sign-in.";
   if(!invisible)MessageBox.Show(this,"Already connected. Choose Stop sync in Router, then choose Set up auto sign-in again.",Text);
  }
  if(!waiting)return;
  waiting=false;setup.Enabled=true;
  try{
   if(pending!=null){
    string tmp=saved+".new";File.WriteAllBytes(tmp,pending);
    if(File.Exists(saved))File.Replace(tmp,saved,null);else File.Move(tmp,saved);
   }
   File.Delete(blocked);
   if(!revealed||pending!=null)Background();
  }catch{Feedback("Could not save sign-in");}
  finally{pending=null;}
 }
}
