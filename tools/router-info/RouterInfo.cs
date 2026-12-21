using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

[assembly: AssemblyTitle("LinkGauge Router Info")]
[assembly: AssemblyProduct("LinkGauge Router Info")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace LinkGauge.RouterInfo
{
    internal sealed class Report
    {
        internal string Brand, Model, Hardware, Firmware, Number, Connection;
        internal string Page = "Not checked", Description = "Not checked";
        internal string Link, Gateway;
        internal bool IncludeAddress;
        internal bool WanCounters, WanConnection;

        // No raw page titles, friendly names, IDs or unstructured router responses.
        internal static string Field(string text)
        {
            if (String.IsNullOrWhiteSpace(text) || text.Length > 80) return null;
            text = text.Trim(' ');
            if (!Regex.IsMatch(text, @"\A[A-Za-z0-9][A-Za-z0-9 ._()+/,~-]{0,63}\z")) return null;
            if (Regex.IsMatch(text, @"(?i)(?:[a-f0-9]{2}-){5}[a-f0-9]{2}|[a-f0-9]{12}|[a-z0-9]{20}|\d{10}|^\d{8,}$|(?:\d{1,3}\.){3}\d{1,3}(?!\d)|password|username|token|imei|serial|ssid|secret|pin code|^unknown$|^n/a$"))
                return null;
            return text;
        }

        static string Assigned(string html, string keys)
        {
            var pattern = @"(?i)\b(?:" + keys + @")\b[""']?\s{0,8}[:=]\s{0,8}[""']([^""'<>\r\n]{1,64})[""']";
            return Field(Regex.Match(html, pattern).Groups[1].Value);
        }

        internal void ReadHome(string html)
        {
            Page = "Available";
            var title = Regex.Match(html, @"(?i)<title\b[^>]{0,100}>([^<>]{1,100})</title>").Groups[1].Value;
            var brand = Regex.Match(title, @"(?i)\b(TP[- ]?Link|D-Link|ZTE|Huawei|Irancell|ASUS|Tenda|Netgear|MikroTik|Zyxel|Nokia|Mercusys|Linksys|Xiaomi|Netis|FiberHome|Neterbit|AVM|Ubiquiti|Totolink)\b");
            var model = Regex.Match(title, @"(?i)\b(?:TL-|Archer |DSL-|DIR-|DWR-|HG|B[0-9]|MF|ZXHN |RT-|TD-|TF-)[a-z0-9-]{2,20}\b");
            if (brand.Success) Brand = Field(brand.Value);
            if (model.Success && model.Value.Any(Char.IsDigit)) Model = Field(model.Value);
            if (Model != null && Model.StartsWith("TL-", StringComparison.OrdinalIgnoreCase)) Brand = "TP-Link";
            Brand = Brand ?? Assigned(html,"manufacturer|manufacturerName|vendorName");
            Model = Assigned(html,"modelName|modelNumber|productModel|productName|deviceModel") ?? Model;
            Hardware = Assigned(html,"hardwareVersion|hardwareVer|hwVersion|hwVer|hardware_version");
            Firmware = Assigned(html,"firmwareVersion|softwareVersion|firmwareVer|fwVersion|software_version|firmware_version");
        }

        static string Tag(XElement parent, params string[] names)
        {
            foreach (var element in parent.Elements())
                if (!element.HasElements && names.Contains(element.Name.LocalName, StringComparer.OrdinalIgnoreCase))
                    return Field(element.Value);
            return null;
        }

        internal bool ReadDescription(string text)
        {
            var settings = new XmlReaderSettings {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 262144
            };
            XDocument doc;
            try
            {
                using (var reader = XmlReader.Create(new StringReader(text), settings))
                    doc = XDocument.Load(reader);
            }
            catch (XmlException) { return false; }

            var device = doc.Root.Elements().FirstOrDefault(e => e.Name.LocalName == "device");
            if (device == null) return false;
            var kind = device.Elements().FirstOrDefault(e => e.Name.LocalName == "deviceType");
            if (kind == null || !Regex.IsMatch(kind.Value.Trim(), @"^urn:schemas-upnp-org:device:InternetGatewayDevice:[12]$"))
                return false;
            Description = "Available";
            Brand = Tag(device, "manufacturer") ?? Brand;
            string model = Tag(device, "modelName");
            if (model != null && (Model == null || model.Any(Char.IsDigit))) Model = model;
            Number = Tag(device, "modelNumber");
            if (Model == null) Model = Number;
            Hardware = Tag(device, "hardwareVersion", "hardwareRevision") ?? Hardware;
            Firmware = Tag(device, "firmwareVersion", "softwareVersion") ?? Firmware;
            foreach (var service in device.Descendants().Where(e => e.Name.LocalName == "serviceType"))
            {
                var m = Regex.Match(service.Value.Trim(),
                    @"^urn:schemas-upnp-org:service:(WANCommonInterfaceConfig|WANIPConnection|WANPPPConnection):[12]$");
                if (!m.Success) continue;
                if (m.Groups[1].Value == "WANCommonInterfaceConfig") WanCounters = true;
                else WanConnection = true;
            }
            return true;
        }

        static void Row(StringBuilder b, string label, string text)
        {
            b.AppendLine(label.PadRight(20) + "  " + (text ?? "Unknown"));
        }

        internal string Render()
        {
            var b = new StringBuilder();
            b.AppendLine("LinkGauge Router Info 1.0");
            b.AppendLine("--------------------------------------------");
            Row(b, "Manufacturer", Brand);
            Row(b, "Model", Model);
            if (Number != null && Number != Model) Row(b, "UPnP model number", Number);
            Row(b, "Hardware revision", Hardware);
            Row(b, "Firmware", Firmware);
            Row(b, "Internet type", Connection);
            Row(b, "PC connection", Link);
            if (IncludeAddress && Gateway != null) Row(b, "Private gateway", Gateway);
            Row(b, "HTTP home page", Page);
            Row(b, "UPnP gateway", Description);
            if (Description == "Available")
            {
                Row(b, "WAN common interface", WanCounters ? "Advertised" : "Not advertised");
                Row(b, "WAN IP/PPP service", WanConnection ? "Advertised" : "Not advertised");
            }
            return b.ToString();
        }
    }

    internal static class Gateway
    {
        const int Limit = 256 * 1024;
        [DllImport("iphlpapi.dll")]
        static extern uint GetBestRoute(uint dest, uint src, [Out] uint[] row);

        internal static bool Private(IPAddress ip)
        {
            if (ip == null || ip.AddressFamily != AddressFamily.InterNetwork) return false;
            byte[] b = ip.GetAddressBytes();
            return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) ||
                   (b[0] == 192 && b[1] == 168);
        }

        // Route lookup only. No packet is sent to the documentation address.
        static bool Select(Report data, out IPAddress local, out IPAddress gateway)
        {
            local = gateway = null;
            uint[] row = new uint[14];
            if (GetBestRoute(BitConverter.ToUInt32(new byte[] {192,0,2,1}, 0), 0, row) != 0) return false;
            gateway = new IPAddress(BitConverter.GetBytes(row[3]));
            if (!Private(gateway)) return false;
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                bool wifi = nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
                if (nic.OperationalStatus != OperationalStatus.Up || (!wifi && nic.NetworkInterfaceType != NetworkInterfaceType.Ethernet)) continue;
                var props = nic.GetIPProperties();
                if (!nic.Supports(NetworkInterfaceComponent.IPv4) || props.GetIPv4Properties().Index != row[4]) continue;
                foreach (var address in props.UnicastAddresses)
                {
                    if (!Private(address.Address) || address.IPv4Mask == null) continue;
                    uint mask = BitConverter.ToUInt32(address.IPv4Mask.GetAddressBytes(), 0);
                    uint host = BitConverter.ToUInt32(address.Address.GetAddressBytes(), 0);
                    if (mask == 0 || (host & mask) != (row[3] & mask) || host == row[3]) continue;
                    local = address.Address;
                    data.Link = wifi ? "Wi-Fi" : "Ethernet";
                    data.Gateway = gateway.ToString();
                    return true;
                }
            }
            return false;
        }

        internal static Uri DescriptionUri(IPAddress gateway, string raw)
        {
            Uri uri;
            if (!Private(gateway) || raw.Length > 350 || !Uri.TryCreate(raw, UriKind.Absolute, out uri)) return null;
            if (uri.Scheme != "http" || uri.Host != gateway.ToString() || uri.Port <= 0 ||
                uri.UserInfo != "" || uri.Fragment != "" || uri.Query != "" ||
                !Regex.IsMatch(uri.AbsolutePath, @"(?i)^/[a-z0-9_./-]+\.xml$")) return null;
            return uri;
        }

        static Uri Discover(IPAddress local, IPAddress gateway)
        {
            const string query = "M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\n" +
                "MAN: \"ssdp:discover\"\r\nMX: 1\r\nST: urn:schemas-upnp-org:device:InternetGatewayDevice:1\r\n\r\n";
            using (var udp = new UdpClient(new IPEndPoint(local, 0)))
            {
                udp.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, local.GetAddressBytes());
                udp.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 1);
                byte[] msg = Encoding.ASCII.GetBytes(query);
                udp.Send(msg, msg.Length, new IPEndPoint(IPAddress.Parse("239.255.255.250"), 1900));
                var timer = Stopwatch.StartNew();
                var peer = new IPEndPoint(IPAddress.Any, 0);
                while (timer.ElapsedMilliseconds < 2000)
                {
                    udp.Client.ReceiveTimeout = Math.Max(1, 2000 - (int)timer.ElapsedMilliseconds);
                    byte[] packet = udp.Receive(ref peer);
                    if (!peer.Address.Equals(gateway) || packet.Length > 8192) continue;
                    Match m = Regex.Match(Encoding.ASCII.GetString(packet), @"(?im)^LOCATION:[ \t]*(\S+)");
                    if (!m.Success) continue;
                    var address = DescriptionUri(gateway, m.Groups[1].Value);
                    if (address != null) return address;
                }
            }
            return null;
        }

        static string Fetch(Uri url, out int status)
        {
            var r = (HttpWebRequest)WebRequest.Create(url);
            r.Proxy = null;
            r.AllowAutoRedirect = false;
            r.Credentials = null;
            r.CookieContainer = null;
            r.KeepAlive = false;
            r.Timeout = r.ReadWriteTimeout = 2500;
            r.UserAgent = "LinkGauge-RouterInfo/1.0";
            status = 0;
            using (var response = (HttpWebResponse)r.GetResponse())
            {
                status = (int)response.StatusCode;
                if (status != 200) return null;
                using (var stream = response.GetResponseStream())
                using (var buf = new MemoryStream())
                {
                    byte[] chunk = new byte[4096];
                    while (buf.Length < Limit)
                    {
                        int count = stream.Read(chunk, 0, chunk.Length);
                        if (count <= 0) break;
                        buf.Write(chunk, 0, count);
                    }
                    return Encoding.UTF8.GetString(buf.ToArray()).TrimStart('\uFEFF');
                }
            }
        }

        internal static Report Inspect()
        {
            var result = new Report();
            IPAddress local, gateway;
            if (!Select(result, out local, out gateway)) return result;
            result.Description = "Not detected";
            result.Page = "Unavailable";
            try
            {
                int status;
                var uri = Discover(local, gateway);
                if (uri != null)
                {
                    string xml = Fetch(uri, out status);
                    if (xml != null) result.ReadDescription(xml);
                }
            }
            catch (SocketException) {}
            catch (WebException e) { if (e.Response != null) e.Response.Close(); }
            catch (IOException) {}
            try
            {
                int status;
                string html = Fetch(new Uri("http://" + gateway + "/"), out status);
                if (html != null)
                {
                    var page = new Report();
                    page.ReadHome(html);
                    result.Page = page.Page;
                    result.Brand = result.Brand ?? page.Brand;
                    result.Model = result.Model ?? page.Model;
                    result.Hardware = result.Hardware ?? page.Hardware;
                    result.Firmware = result.Firmware ?? page.Firmware;
                }
                else if (status >= 300 && status < 400) result.Page = "Redirect (not followed)";
            }
            catch (WebException e)
            {
                var response = e.Response as HttpWebResponse;
                if (response != null)
                {
                    using (response)
                        if ((int)response.StatusCode == 401 || (int)response.StatusCode == 403)
                            result.Page = "Sign-in required";
                }
            }
            catch (IOException) {}
            return result;
        }
    }
}
