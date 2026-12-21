using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

// Query only the active Windows connection. No enumeration of stored profiles.
sealed class NetworkCaption {
 public readonly string Name,Kind;
 public readonly int Signal;
 public NetworkCaption(string kind,string name,int signal=-1){
  Signal=kind=="Wi-Fi"&&signal>=0&&signal<=100?signal:-1;
  Kind=kind;
  var s=Regex.Replace(name??"", @"[\p{Cc}\u202a-\u202e\u2066-\u2069]"," ").Trim();
  Name=s.Length==0?kind:s;
 }
// Prefix of WLAN_CONNECTION_ATTRIBUTES through wlanSignalQuality.
 [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
 struct Connection {
  public uint State,Mode;
  [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)] public string Profile;
  public uint SsidLength;
  [MarshalAs(UnmanagedType.ByValArray,SizeConst=32)] public byte[] Ssid;
  public uint BssType;
  [MarshalAs(UnmanagedType.ByValArray,SizeConst=6)] public byte[] Bssid;
  public uint Phy,PhyIndex,Quality;
 }
 [DllImport("wlanapi.dll")] static extern uint WlanOpenHandle(uint ver,IntPtr reserved,out uint negotiated,out IntPtr client);
 [DllImport("wlanapi.dll")] static extern uint WlanQueryInterface(IntPtr client,ref Guid adapter,uint opcode,IntPtr reserved,out uint size,out IntPtr data,IntPtr valueType);
 [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr data);
 [DllImport("wlanapi.dll")] static extern uint WlanCloseHandle(IntPtr client,IntPtr reserved);
 static int ReadSignal(Guid adapter,string name){
  IntPtr handle=IntPtr.Zero,ptr=IntPtr.Zero;
  uint version,size;
  try{
   if(WlanOpenHandle(2,IntPtr.Zero,out version,out handle)!=0)return -1;
   const uint CurrentConnection=7;
   if(WlanQueryInterface(handle,ref adapter,CurrentConnection,IntPtr.Zero,out size,out ptr,IntPtr.Zero)!=0
      ||ptr==IntPtr.Zero||size<Marshal.SizeOf(typeof(Connection)))return -1;
   var c=(Connection)Marshal.PtrToStructure(ptr,typeof(Connection));
   if(c.State!=1||c.Quality>100||c.SsidLength>32)return -1;
   if(c.Profile!=name&&Encoding.UTF8.GetString(c.Ssid,0,(int)c.SsidLength)!=name)return -1;
   return (int)c.Quality;
  }finally{
   if(ptr!=IntPtr.Zero)WlanFreeMemory(ptr);
   if(handle!=IntPtr.Zero)WlanCloseHandle(handle,IntPtr.Zero);
  }
 }
 public static NetworkCaption Merge(NetworkCaption active,NetworkCaption other){
  if(active==null)return other??new NetworkCaption("","Network unavailable");
  if(active.Kind=="Wi-Fi"&&active.Signal<0&&other!=null&&other.Kind==active.Kind&&other.Name==active.Name)return other;
  return active;
 }

 static Type WinType(string name){
  return Type.GetType("Windows.Networking.Connectivity."+name+", Windows.Networking.Connectivity, ContentType=WindowsRuntime",true);
 }
 static object Read(Type type,object instance,string prop){
  return type.GetProperty(prop).GetValue(instance,null);
 }
 public static NetworkCaption Current(){
  try{
   var profile=WinType("NetworkInformation").GetMethod("GetInternetConnectionProfile").Invoke(null,null);
   if(profile==null)return new NetworkCaption("","No active network");
   var type=WinType("ConnectionProfile");
   string name=(string)Read(type,profile,"ProfileName");
   string kind="Network";int signal=-1;
   try{
    if((bool)Read(type,profile,"IsWlanConnectionProfile")){
     kind="Wi-Fi";
     try{
     var details=Read(type,profile,"WlanConnectionProfileDetails");
     var ssid=(string)WinType("WlanConnectionProfileDetails").GetMethod("GetConnectedSsid").Invoke(details,null);
     if(!String.IsNullOrWhiteSpace(ssid))name=ssid;
     }catch{}
     var nic=Read(type,profile,"NetworkAdapter");
     var id=(Guid)Read(WinType("NetworkAdapter"),nic,"NetworkAdapterId");
     signal=ReadSignal(id,name);
    }else if((bool)Read(type,profile,"IsWwanConnectionProfile"))kind="Mobile";
    else{
     var adapter=Read(type,profile,"NetworkAdapter");
     uint code=Convert.ToUInt32(Read(WinType("NetworkAdapter"),adapter,"IanaInterfaceType"));
     if(code==6)kind="Ethernet";
     if(code==131)kind="VPN";
    }
   }catch{}
   if(!String.IsNullOrWhiteSpace(name))return new NetworkCaption(kind,name,signal);
  }catch{}
  return null;
 }
 public static NetworkCaption FromEngine(string message){
  var fields=message.Split('|');
  if((fields.Length!=3&&fields.Length!=4)||fields[0]!="network")return null;
  try{
   string name=Encoding.UTF8.GetString(Convert.FromBase64String(fields[2]));
   switch(fields[1]){
    case "Wi-Fi":
     int v;
     return new NetworkCaption("Wi-Fi",name,fields.Length==4&&int.TryParse(fields[3],out v)?v:-1);
    case "Ethernet":return new NetworkCaption("Ethernet",name);
    default:return new NetworkCaption("","Network unavailable");
   }
  }catch(FormatException){return null;}
 }
}
