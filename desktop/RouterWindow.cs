using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using System.Drawing;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

partial class RouterWindow : Form {
    readonly WebView2 web = new WebView2();
    readonly Label state = new Label { ForeColor=Color.White, Dock=DockStyle.Fill, TextAlign=ContentAlignment.MiddleLeft };
    readonly Timer timer=new Timer{Interval=2300};
    readonly CheckBox cycle = new CheckBox { Dock=DockStyle.Right,Width=195,Text="Sync device tables",ForeColor=Color.White };
    string request, script;
    bool running;
    int tick;
    readonly string[] pages={"leases","wireless","statistics"};
    static bool Local(string url){
        Uri u;
            return Uri.TryCreate(url,UriKind.Absolute,out u) && u.Scheme=="http" && u.Host=="192.168.1.1" && u.Port==80 && u.UserInfo.Length==0;
    }
    static void Send(string msg){Console.WriteLine(msg);Console.Out.Flush();}
    void SelectPage(string name){
        if(name=="close"){ending=true;if(prompt!=null)prompt.Close();Close();return;}
        if(name=="hide"){Background();return;}
        if(name=="background"&&wasConnected){Background();return;}
        configure=name=="configure";
        cycle.Checked=name=="sync"||name=="background"||configure;
        request=cycle.Checked?"leases":name;
        tick=0;
        if(name=="background")Background();else Reveal();
    }
    public RouterWindow(string name){
        invisible=name=="background";
        Text="LinkGauge 3.8   |   TP-Link   ·   192.168.1.1";
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Width=1240;Height=810;MinimumSize=new Size(880,560);
        StartPosition=FormStartPosition.CenterScreen;
        var panel=new Panel{Dock=DockStyle.Top,Height=54,BackColor=Color.FromArgb(21,32,40),Padding=new Padding(17,0,8,0)};
        panel.Font=new Font("Segoe UI",10);
        state.Text="Opening the local router…";
        setup.Click+=(s,e)=>SelectPage("configure");
        hide.Click+=(s,e)=>Background();
        panel.Controls.Add(state);panel.Controls.Add(cycle);panel.Controls.Add(setup);panel.Controls.Add(hide);
        Controls.Add(web);Controls.Add(panel);web.Dock=DockStyle.Fill;
        cycle.CheckedChanged+=(s,e)=>{request=cycle.Checked?"leases":"";tick=0;};
        var handle=Handle;
        BeginInvoke(new Action(async ()=>{
          try{
            script=File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tables.js"));
            var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LinkGauge","RouterView");
            var env=await CoreWebView2Environment.CreateAsync(null,folder);
            var opts=env.CreateCoreWebView2ControllerOptions();
            opts.IsInPrivateModeEnabled=true;
            await web.EnsureCoreWebView2Async(env,opts);
            var browser=web.CoreWebView2;
            Action adjustMemory=()=>{
                try{browser.MemoryUsageTargetLevel=Visible?CoreWebView2MemoryUsageTargetLevel.Normal:CoreWebView2MemoryUsageTargetLevel.Low;}
                catch(Exception){}
            };
            VisibleChanged+=(s,e)=>adjustMemory();
            adjustMemory();
            browser.Settings.IsPasswordAutosaveEnabled=false;
            browser.Settings.IsGeneralAutofillEnabled=false;
            browser.Settings.AreHostObjectsAllowed=false;
            browser.Settings.IsWebMessageEnabled=false;
            browser.Settings.AreDevToolsEnabled=false;
            browser.Settings.AreDefaultScriptDialogsEnabled=false;
            browser.ScriptDialogOpening+=(s,e)=>{
                if(invisible||waiting){if(waiting)Fail();return;}
                if(e.Kind==CoreWebView2ScriptDialogKind.Alert){MessageBox.Show(this,e.Message,Text);e.Accept();}
                else if(e.Kind==CoreWebView2ScriptDialogKind.Confirm&&MessageBox.Show(this,e.Message,Text,MessageBoxButtons.OKCancel)==DialogResult.OK)e.Accept();
            };
            browser.NavigationStarting+=(s,e)=>{e.Cancel=!Local(e.Uri);};
            browser.NewWindowRequested+=(s,e)=>{e.Handled=true;};
            browser.PermissionRequested+=(s,e)=>{e.State=CoreWebView2PermissionState.Deny;};
            browser.Navigate("http://192.168.1.1/");
            SelectPage(name);
            timer.Tick+=async (s,e)=>await Poll();
            timer.Start();
            await Task.Run(()=> {
                for(;;){
                    string command=Console.ReadLine();
                    if(command==null)command="close";
                    if(IsDisposed)break;
                    BeginInvoke(new Action<string>(SelectPage),command);
                    if(command=="close")break;
                }
            });
          } catch(Exception e){Send("{\"state\":\"Unavailable\"}");state.Text="Unable to open the router view. "+e.GetType().Name;if(invisible){ending=true;Close();}}
        }));
    }
    async Task Poll(){
        if(running||!Local(web.Source==null?"":web.Source.AbsoluteUri))return;
        running=true;
        try{
            var dest=request;
            if(!System.Text.RegularExpressions.Regex.IsMatch(dest,"^[a-z]*$"))return;
            var res=await web.ExecuteScriptAsync("("+script+")('"+dest+"')");
            if(res==null||res=="null"||res.Length>160000)return;
            if(res.Contains("\"state\":\"Sign in\"")){
                await SignIn();
                if(!waiting&&!ending)Send(res);
                return;
            }
            if(ending)return;
            Connected();
            Send(res);
            if(res.Contains("\"state\":\"Opening\"")){state.Text="Opening the selected TP-Link menu…";return;}
            if(res.Contains("\"state\":\"Unavailable\"")){
                state.Text="Open the requested menu in the router. Use English for device sync.";return;
            }
            if(request==dest)request="";
            state.Text=cycle.Checked?"Syncing DHCP, wireless and traffic tables. Uncheck to browse manually.":"Router controls   /   Review changes and confirm them on the TP-Link page.";
            if(cycle.Checked && ++tick%4==0)request=pages[(tick/4)%pages.Length];
        } catch { state.Text="Waiting for router…"; }
        finally {running=false;}
    }
    [STAThread] static void Main(string[] args){
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true});
        Console.SetIn(new StreamReader(Console.OpenStandardInput(),Encoding.UTF8,true));
        Application.EnableVisualStyles();
        Application.Run(new RouterWindow(args.Length>0?args[0]:"status"));
    }
}
