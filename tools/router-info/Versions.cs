using System;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace LinkGauge.RouterInfo
{
    // Parse only explicit device version fields. A model number or UPnP protocol
    // version is never evidence of either hardware revision or installed firmware.
    internal sealed class Versions
    {
        internal string Hardware, Firmware;
        internal bool Found { get { return Hardware != null || Firmware != null; } }
        const string HW = @"(?:hardware|hard|h/?w)";
        const string FW = @"(?:firmware|software|soft|f/?w|s/?w)";
        const string Suffix = @"[ _.-]*(?:version|ver|revision|rev)\.?(?:[ _-]*(?:no\.?|number))?";
        const string Persian = @"(?:نسخه|ورژن)\s*(?:ی\s*)?";
        const string HardwareKey = @"(?:" + HW + Suffix + "|" + Persian + @"سخت\s*افزار)";
        const string FirmwareKey = @"(?:" + FW + Suffix + "|" + Persian + @"(?:نرم\s*افزار|فریم\s*ور))";
        const string Label = @"(?:(?:current|installed|device)[ _-]*)?(?:(?<hw>" + HardwareKey + @")|(?<fw>" + FirmwareKey + "))";
        const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

        static readonly Regex Key = new Regex("^" + Label + "$", Options);
        static readonly Regex Line = new Regex(@"^" + Label + @"(?=$|\s|[:=])\s*[:=]?\s*(?<value>.*)$", Options);
        static readonly Regex Assignment = new Regex(
            @"(?<![\w.])" + Label + @"[""']?\s{0,10}[:=]\s{0,10}[""'](?<value>[^""'<>\n\r]{1,80})[""']", Options);
        static readonly Regex OtherFields = new Regex(
            @"\b(?:ip|mac|lan|wan|dns|ssid|imei|sn|s/n|serial|user|password|pwd|pin|key|token|code|address|uptime|id|gateway|model|bootloader|build date)\b|https?[:/]|(?:\d{2}[-:]){5}\d{2}", Options);

        internal static string Clean(string input)
        {
            if (String.IsNullOrWhiteSpace(input) || input.Length > 100) return null;
            string value = Regex.Replace(input.Trim(), @"\s+", " ");
            if (value.Length > 64) return null;
            if (Regex.IsMatch(value, @"^V\d{3}R\d{3}C\d{2,3}(?:SPC\d{2,3})?$", Options)) return value;
            if ((!value.Any(Char.IsDigit) && !Regex.IsMatch(value, "^[A-Z]$")) ||
                OtherFields.IsMatch(value) || Regex.IsMatch(value, @"\d{9,}|^[0-9]{7,}$|^[a-zA-Z0-9]{16,}$")) return null;
            // Firmware often has four numeric components. Accept these only in
            // explicitly labeled fields, never as an arbitrary line of page text.
            Match dotted = Regex.Match(value, @"^[vV]?((?:\d{1,3}\.){3}\d{1,3})(?=$|[. _(-])");
            if (dotted.Success)
            {
                IPAddress ip;
                if (IPAddress.TryParse(dotted.Groups[1].Value, out ip) &&
                    (Gateway.Private(ip) || IPAddress.IsLoopback(ip) || ip.GetAddressBytes()[0] >= 224)) return null;
                if (Report.Field("v1" + value.Substring(dotted.Length)) != null) return value;
                return null;
            }
            return Report.Field(value);
        }

        void Take(Match label, string raw)
        {
            if (!label.Success) return;
            string value = Clean(raw);
            if (value == null) return;
            if (label.Groups["hw"].Success) Hardware = Hardware ?? value;
            else Firmware = Firmware ?? value;
        }

        static string Normalize(string s)
        {
            s = s.Replace('\u200c', ' ').Replace('\u200e', ' ').Replace('\u200f', ' ')
                 .Replace('\u00a0', ' ').Replace('：', ':').Replace('ي', 'ی').Replace('ك', 'ک');
            for (int i = 0; i < 10; ++i)
                s = s.Replace((char)('۰' + i), (char)('0' + i)).Replace((char)('٠' + i), (char)('0' + i));
            return s;
        }

        internal static Versions FromText(string text)
        {
            var fields = new Versions();
            if (String.IsNullOrEmpty(text) || text.Length > 262144) return fields;
            // Separate adjacent labels in copied table rows. Only a value on the
            // same row or the next non-empty row can be paired with a label.
            text = Regex.Replace(Normalize(text), @"(?<=\S)(?:\t+| {2,})(?=" + Label + @"(?:[:=\s]|$))", "\n", Options);
            Match pending = null;
            foreach (string row in text.Split('\n','\r'))
            {
                string line = row.Trim();
                if (line.Length == 0 || line == ":") continue;
                var match = Line.Match(line);
                if (match.Success)
                {
                    string value = match.Groups["value"].Value;
                    pending = value.Length == 0 ? match : null;
                    if (pending == null) fields.Take(match, value);
                }
                else if (pending != null)
                {
                    fields.Take(pending, line.TrimStart(':', ' ', '\t'));
                    pending = null;
                }
            }
            return fields;
        }

        internal static Versions FromPage(string html)
        {
            // Strip scripts and styles for the visible table parser. Separately
            // accept quoted, explicitly named product fields without running JS.
            string plain = Regex.Replace(html, @"(?is)<(script|style)\b[^>]*>.*?</\1\s*>", "\n");
            plain = Regex.Replace(plain, @"(?i)</?(?:td|th|tr|li|div|p|br|dt|dd|label)\b[^>]{0,512}>", "\n");
            plain = Regex.Replace(plain, @"<[^<>]{1,512}>", " ");
            var fields = FromText(WebUtility.HtmlDecode(plain));
            foreach (Match m in Assignment.Matches(html)) fields.Take(m, m.Groups["value"].Value);
            return fields;
        }

        internal static Versions FromDevice(XElement device)
        {
            var fields = new Versions();
            foreach (var element in device.Elements().Where(e => !e.HasElements))
            {
                string name = Regex.Replace(element.Name.LocalName, @"^X_[a-zA-Z0-9]+_", "", Options);
                fields.Take(Key.Match(name), element.Value);
            }
            return fields;
        }
    }
}
