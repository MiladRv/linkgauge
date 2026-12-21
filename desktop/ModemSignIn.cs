using System;
using System.IO;
using System.Text;
using System.Net;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

partial class ModemView {
 string deviceKey, gateway, saved, blocked;
 bool setupRequested,automatic,attempted,waiting;
 DateTime sentAt,verifiedAt;
 byte[] pending,scope;
 Form prompt;
 readonly JavaScriptSerializer json=new JavaScriptSerializer();
 readonly Button setup=new Button{Text="Auto sign-in…",Width=124,Dock=DockStyle.Right};
 [DllImport("iphlpapi.dll",ExactSpelling=true)]
 static extern int SendARP(uint destination,uint source,byte[] address,ref int length);
 bool Verified(){
  try{
   byte[] mac=new byte[6];int n=6;
   var ip=BitConverter.ToUInt32(IPAddress.Parse(gateway).GetAddressBytes(),0);
   if(SendARP(ip,0,mac,ref n)!=0||n!=6)return false;
   using(var sha=SHA256.Create()){
    var bytes=sha.ComputeHash(Encoding.ASCII.GetBytes(gateway+"@"+BitConverter.ToString(mac)));
    return BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant().Substring(0,24)==deviceKey;
   }
  }catch{return false;}
 }
 void InitSignIn(string ip,string key,string mode,Panel top){
  deviceKey=key;gateway=ip;
  var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LinkGauge","3","data");
  saved=Path.Combine(dir,"irancell-"+key+".dpapi");blocked=saved+".pending";
  scope=Encoding.UTF8.GetBytes("LinkGauge | Irancell | "+key);
  automatic=mode=="background";setupRequested=mode=="configure";
  if(automatic){Opacity=0;ShowInTaskbar=false;}
  setup.Click+=(s,e)=>Configure();top.Controls.Add(setup);
 }
 void Configure(){
  if(waiting||prompt!=null)return;
  Reveal();setupRequested=true;attempted=false;
  if(connected){connected=false;tick=0;web.CoreWebView2.Navigate(origin+"/");}
 }
 byte[] Seal(string[] values){
  byte[] b=Encoding.UTF8.GetBytes(json.Serialize(values));
  try{return ProtectedData.Protect(b,scope,DataProtectionScope.CurrentUser);}
  finally{Array.Clear(b,0,b.Length);}
 }
 string[] ReadProtected(byte[] data){
  byte[] b=ProtectedData.Unprotect(data,scope,DataProtectionScope.CurrentUser);
  try{return json.Deserialize<string[]>(Encoding.UTF8.GetString(b));}
  finally{Array.Clear(b,0,b.Length);}
 }
 // Local confirmation dialog. No credentials are exchanged with the monitor.
 string[] Ask(bool hasUser){
  using(var f=new Form{Text="LinkGauge  |  Irancell automatic sign-in",Font=new Font("Segoe UI",10),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,ClientSize=new Size(504,hasUser?412:354),MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false}){
   var title=new Label{Left=22,Top=17,Width=462,Height=35,Text="Irancell  ·  "+gateway,Font=new Font("Segoe UI Semibold",13)};
   var note=new Label{Left=22,Top=54,Width=456,Height=101,Text="After a successful sign-in, Windows encrypts your password for this account. The app can then sync in the background. This router uses HTTP. Enable only on your trusted home network."};
   int y=hasUser?217:159;
   var user=new TextBox{Left=23,Top=181,Width=454,Visible=hasUser,MaxLength=128};
   var pass=new TextBox{Left=23,Top=y+23,Width=454,MaxLength=256,UseSystemPasswordChar=true,ShortcutsEnabled=true};
   var allow=new CheckBox{Left=23,Top=y+60,Width=458,Height=45,Text="Save for this Windows account and sign in automatically on my home network."};
   var yes=new Button{Left=298,Top=y+124,Width=179,Height=40,Text="Sign in and save",DialogResult=DialogResult.OK,Enabled=false};
   var cancel=new Button{Left=181,Top=y+124,Width=105,Height=40,Text="Cancel",DialogResult=DialogResult.Cancel};
   EventHandler check=(s,e)=>yes.Enabled=allow.Checked&&pass.TextLength>0&&(!hasUser||user.TextLength>0);
   allow.CheckedChanged+=check;pass.TextChanged+=check;user.TextChanged+=check;
   f.Controls.AddRange(new Control[]{title,note,new Label{Left=22,Top=157,Width=250,Text="Modem username",Visible=hasUser},user,new Label{Left=22,Top=y,Width=350,Text="Modem admin password"},pass,allow,cancel,yes});
   f.AcceptButton=yes;f.CancelButton=cancel;prompt=f;
   try{if(f.ShowDialog(this)!=DialogResult.OK)return null;return new[]{user.Text,pass.Text};}
   finally{pass.Clear();prompt=null;}
  }
 }

 const string Check=@"const visible=e=>e&&e.getClientRects().length&&!e.disabled&&getComputedStyle(e).visibility!=='hidden';
 const u=document.getElementById('tbarouter_username'),p=document.getElementById('tbarouter_password'),b=document.querySelector('button.login100-form-btn');
 if(location.origin!==expected||!['/','/index','/index.html'].includes(location.pathname)||document.readyState!=='complete'||!/^irancell( fd)?$/i.test(document.title.trim())||!visible(u)||!visible(p)||!visible(b)||p.type!=='password'||!p.form||p.form!==u.form||b.form!==p.form||new URL(p.form.action,location.href).origin!==expected)return false;";
 bool OnLogin(){
  if(stopping||web.Source==null||!Allowed(web.Source.AbsoluteUri))return false;
  string p=web.Source.AbsolutePath;
  return p=="/"||p=="/index"||p=="/index.html";
 }
 void Failed(){
  attempted=true;waiting=setupRequested=automatic=false;pending=null;setup.Enabled=true;
  label.Text="Automatic sign-in stopped. Verify the modem and choose Auto sign-in to try again.";
  Say("{\"state\":\"Needs attention\"}");
 }
 async Task Login(){
  if(waiting||stopping||prompt!=null)return;
  if(!setupRequested&&(!automatic||attempted||File.Exists(blocked)||!File.Exists(saved))){
   if(!attempted){Say("{\"state\":\"Sign in\"}");label.Text="Sign in manually or choose Auto sign-in to save a sign-in for this modem.";}
   return;
  }
  bool manual=setupRequested;
  try{
   string start="(()=>{const expected="+json.Serialize(origin)+";"+Check;
   if(!OnLogin()||await web.ExecuteScriptAsync(start+"return true})()")!="true"||!await Task.Run(()=>Verified())){Failed();return;}
   if(stopping)return;
   setupRequested=false;
   if(manual){
    var values=Ask(true);
    if(values==null){attempted=false;automatic=false;return;}
    pending=Seal(values);Array.Clear(values,0,values.Length);
   }
   if(!OnLogin()||!await Task.Run(()=>Verified())||stopping||(!manual&&File.Exists(blocked))){Failed();return;}
   var input=ReadProtected(manual?pending:File.ReadAllBytes(saved));
   if(input.Length!=2||String.IsNullOrEmpty(input[0])||String.IsNullOrEmpty(input[1])){Failed();return;}
   string js=start+"const values="+json.Serialize(input)+@";
   function set(el,v){el.focus();el.value=v;el.dispatchEvent(new Event('input',{bubbles:true}));el.dispatchEvent(new Event('change',{bubbles:true}));el.blur();}
   set(u,values[0]);set(p,values[1]);b.click();return true})()";
   Array.Clear(input,0,input.Length);
   if(!OnLogin()){Failed();return;}
   if(File.Exists(saved))File.WriteAllText(blocked,"Pending dashboard confirmation");
   attempted=true;waiting=true;setup.Enabled=false;sentAt=DateTime.UtcNow;
   Say("{\"state\":\"Signing in\"}");label.Text="Waiting for Irancell Dashboard…";
   if(await web.ExecuteScriptAsync(js)=="false")Failed();
  }catch{Failed();}
 }
 void ConfirmDashboard(){
  verifiedAt=DateTime.UtcNow;
  if(!waiting)return;
  waiting=false;setup.Enabled=true;
  try{
   if(!Verified()){Failed();return;}
   if(pending!=null){
    string tmp=saved+".new";File.WriteAllBytes(tmp,pending);
    if(File.Exists(saved))File.Replace(tmp,saved,null);else File.Move(tmp,saved);
   }
   File.Delete(blocked);automatic=true;Hide();
  }catch{Failed();}
  finally{pending=null;}
 }
}
