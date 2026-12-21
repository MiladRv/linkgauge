using System;
using System.IO;
using System.Drawing;
using System.Net;
using LinkGauge.RouterInfo;

class RouterInfoTests
{
    static void Check(bool ok, string test)
    {
        if (!ok) throw new InvalidOperationException(test);
    }

    static void CheckVersions(string input, string hardware, string firmware)
    {
        var v = Versions.FromText(input);
        Check(v.Hardware == hardware && v.Firmware == firmware, "version mismatch: " + input +
            " => " + v.Hardware + " / " + v.Firmware);
    }

    static void CheckCrop()
    {
        using (var sample = new Bitmap(800, 170))
        using (var g = Graphics.FromImage(sample))
        using (var font = new Font("Segoe UI", 25))
        {
            g.Clear(Color.White);
            g.DrawString("Hardware Version:", font, Brushes.Black, 10, 10);
            g.DrawString("2.5", font, Brushes.Black, 410, 10);
            g.DrawString("Firmware Version:", font, Brushes.Black, 10, 80);
            g.DrawString("3.4.5", font, Brushes.Black, 410, 80);
            var v = VersionImport.FromCrop(sample);
            Check(v.Hardware == "2.5" && v.Firmware == "3.4.5",
                  "Windows OCR returned: " + v.Hardware + " / " + v.Firmware);
            Console.WriteLine("Windows OCR matched both version rows on a synthetic crop");
        }
    }

    static int Main(string[] args)
    {
        if (Array.IndexOf(args, "--ocr") >= 0) CheckCrop();
        CheckVersions("Hardware Version: Demo v3 00000003\r\nFirmware Version: 1.2.3 Build 240101 Rel.12345n",
                      "Demo v3 00000003", "1.2.3 Build 240101 Rel.12345n");
        CheckVersions("Hardware Revision\t A2      Software Version: V2.3.4.5", "A2", "V2.3.4.5");
        CheckVersions("H/W Ver.: B1\r\nF/W Ver.:\r\n1.02", "B1", "1.02");
        CheckVersions("Hardware version\n:\n5.2\nFirmware version\n1.0.2.5", "5.2", "1.0.2.5");
        CheckVersions("نسخه سخت‌افزار: ۲.۱\nنسخه نرم افزار: ۳.۲.۱", "2.1", "3.2.1");
        CheckVersions("Firmware Version: V100R001C00SPC200", null, "V100R001C00SPC200");
        CheckVersions("Firmware Version: 11.0.1.2(H122SP3C00)", null, "11.0.1.2(H122SP3C00)");
        CheckVersions("Firmware Version: 1.0.1\nSSID: Example123\nMAC: 02-00-00-00-00-01", null, "1.0.1");
        CheckVersions("Serial Number: 123456789\nUPnP 1.0\nModel Number: 8.0\nBootloader Version: 3", null, null);
        CheckVersions("Hardware version: 02-00-00-00-00-01\nFirmware Version: 192.168.1.1", null, null);
        CheckVersions("Firmware Version:\nSerial 1234567\nHardware Version: SSID Test-12", null, null);
        CheckVersions("Hardware Version:\r\nFirmware Version: 4.2.0", null, "4.2.0");
        CheckVersions("New Firmware Version: 9.0\nInstalled Firmware Version: 2.1", null, "2.1");
        CheckVersions("Device Hardware Version: v2.0\nCurrent Firmware Version: 4.2", "v2.0", "4.2");
        CheckVersions("Hardware Version: Unknown\nUPnP model number 7.0", null, null);
        var html = Versions.FromPage("<tr><td>Hardware&nbsp;Version:</td><td><b>A2</b></td></tr>" +
                                     "<tr><td>Software Version</td><td>2.3.0</td></tr>");
        Check(html.Hardware == "A2" && html.Firmware == "2.3.0", "status table");
        var js = Versions.FromPage("<script>var device={\"hw_rev\":\"B2\",\"sw_version\":\"R2.3\"}</script>");
        Check(js.Hardware == "B2" && js.Firmware == "R2.3", "structured metadata");
        var preview = new Report { Firmware = "Old 1.0", Hardware = "A1" };
        var originalIn = Console.In;
        var originalOut = Console.Out;
        try
        {
            Console.SetIn(new StringReader("n\ny\n"));
            Console.SetOut(new StringWriter());
            ConsoleApp.ConfirmVersions(preview, js);
            Check(preview.Firmware == "Old 1.0" && preview.Hardware == "A1", "discard import");
            ConsoleApp.ConfirmVersions(preview, Versions.FromText("Firmware Version: 2.3\nSSID: ExampleHidden"));
            Check(preview.Firmware == "2.3" && preview.Hardware == "A1" &&
                  !preview.Render().Contains("ExampleHidden"), "apply only parsed fields");
        }
        finally { Console.SetIn(originalIn); Console.SetOut(originalOut); }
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
        var ext = new Report();
        Check(ext.ReadDescription(xml.Replace("</device>", "<X_Test_HW_Ver>C4</X_Test_HW_Ver></device>"))
           && ext.Hardware == "C4", "vendor hardware tag");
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
