using System;
using System.IO;
using System.Net;
using LinkGauge.RouterInfo;

class RouterInfoTests
{
    static void Check(bool ok, string test)
    {
        if (!ok) throw new InvalidOperationException(test);
    }

    static int Main()
    {
        var gateway = IPAddress.Parse("192.168.50.1");
        Check(Gateway.Private(gateway) && Gateway.Private(IPAddress.Parse("172.31.1.1")), "private routes");
        foreach (var address in new[] { "127.0.0.1", "::1", "172.32.1.1", "203.0.113.1", "169.254.1.1" })
            Check(!Gateway.Private(IPAddress.Parse(address)), "unsupported routes");
        Check(Gateway.DescriptionUri(gateway, "http://192.168.50.1:5000/UPnP/desc.xml") != null, "gateway descriptor");
        foreach (var uri in new[] { "http://192.168.50.2/a.xml", "http://example.org/a.xml",
            "http://example.org@192.168.50.1/a.xml", "http://192.168.50.1/a.xml?q=1",
            "http://192.168.50.1/action", "file:///a.xml", "http://192.168.50.1/a.xml#abc" })
            Check(Gateway.DescriptionUri(gateway, uri) == null, "unrelated URL");

        string xml = @"<root xmlns='urn:schemas-upnp-org:device-1-0'><device>
          <deviceType>urn:schemas-upnp-org:device:InternetGatewayDevice:2</deviceType>
          <serialNumber>EXAMPLE-PRIVATE</serialNumber><friendlyName>EXAMPLE-WIFI</friendlyName>
          <manufacturer>Sample Labs</manufacturer><modelName>Demo-100</modelName>
          <modelNumber>7.0</modelNumber><firmwareVersion>R1.2</firmwareVersion>
          <serviceList><service><serviceType>urn:schemas-upnp-org:service:WANCommonInterfaceConfig:1</serviceType>
          </service></serviceList></device></root>";
        var r = new Report { Gateway = gateway.ToString() };
        Check(!r.ReadDescription("<!DOCTYPE root><root/>"), "blocked DTD");
        Check(!r.ReadDescription("<broken>"), "broken XML");
        Check(!r.ReadDescription(xml.Replace("InternetGatewayDevice", "MediaServer")), "unrelated device");
        Check(r.ReadDescription(xml) && r.Model == "Demo-100" && r.Brand == "Sample Labs", "model");
        Check(r.Number == "7.0" && r.Hardware == null && r.Firmware == "R1.2", "no guessed revisions");
        Check(r.WanCounters && !r.WanConnection, "service flags");
        Check(!r.Render().Contains("EXAMPLE") && !r.Render().Contains(r.Gateway), "private by default");
        r.IncludeAddress = true;
        Check(r.Render().Contains(r.Gateway), "explicit gateway");
        var page = new Report();
        page.ReadHome("<title>TP-Link TL-WR840N</title><script>var hwVersion='A1'; var firmwareVersion='v1.2.3'</script>");
        Check(page.Brand == "TP-Link" && page.Model == "TL-WR840N", "public title");
        Check(page.Hardware == "A1" && page.Firmware == "v1.2.3", "explicit revisions");
        page = new Report();
        page.ReadHome("<title>EXAMPLE-WIFI</title>var ssid='EXAMPLE'; var productModel='Sample-55'");
        Check(page.Model == "Sample-55" && !page.Render().Contains("EXAMPLE"), "whitelisted fields");
        foreach (string s in new[] { "EXAMPLE\nextra", "192.168.1.2", "02-00-00-00-00-01",
            "02:00:00:00:00:01", "000000000000000", "a@b.example", "id=abc", "secret value", "serial 1" })
            Check(Report.Field(s) == null, "discard identifiers and control characters");
        string here = Directory.GetCurrentDirectory();
        string file = Guid.NewGuid().ToString("N") + ".txt";
        Check(ConsoleApp.Save(here, file, "first") && !ConsoleApp.Save(here, file, "second"), "no overwrite");
        Check(File.ReadAllText(file) == "first", "original preserved");
        Console.WriteLine("Router Info checks passed: route, descriptor, privacy, labels and export");
        return 0;
    }
}
