using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace LinkGauge.RouterInfo
{
    internal static class ConsoleApp
    {
        static void Accent(string line)
        {
            if (!Console.IsOutputRedirected) Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine(line);
            if (!Console.IsOutputRedirected) Console.ResetColor();
        }

        static string Prompt(string prompt)
        {
            Console.Write(prompt);
            return Console.ReadLine();
        }

        static string EditValue(string label, string previous, bool version = false)
        {
            while (true)
            {
                string answer = Prompt(label + " [" + (previous ?? "Unknown") + "]: ");
                if (String.IsNullOrWhiteSpace(answer)) return previous;
                if (answer.Trim() == "-") return null;
                string clean = version ? Versions.Clean(answer) : Report.Field(answer);
                if (clean != null) return clean;
                Console.WriteLine("Use a short label without IDs or special characters, or press Enter to skip.");
            }
        }

        static void Edit(Report data)
        {
            Accent("\nOptional details from your router label or Status page");
            Console.WriteLine("Enter keeps a value. A single - clears it. Never enter passwords or serial numbers.");
            data.Brand = EditValue("Manufacturer", data.Brand);
            data.Model = EditValue("Model", data.Model);
            if (data.Number != null && data.Number != data.Model)
                data.Number = EditValue("UPnP model number", data.Number);
            data.Hardware = EditValue("Hardware revision", data.Hardware, true);
            data.Firmware = EditValue("Firmware", data.Firmware, true);
            string[] choices = { null, "Fiber", "ADSL", "VDSL", "4G / LTE", "5G", "Cable", "Fixed wireless", "Other" };
            Console.WriteLine("1 Fiber   2 ADSL   3 VDSL   4 LTE   5 5G   6 Cable   7 Fixed wireless   8 Other");
            int choice;
            if (Int32.TryParse(Prompt("Internet type (0 clears, Enter keeps): "), out choice)
                && choice >= 0 && choice < choices.Length) data.Connection = choices[choice];
        }

        internal static bool Save(string directory, string file, string text)
        {
            if (String.IsNullOrWhiteSpace(directory)) return false;
            try
            {
                using (var stream = File.Open(Path.Combine(directory, file), FileMode.CreateNew, FileAccess.Write))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                    writer.Write(text);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        static void PasteVersions(Report data)
        {
            Versions fields;
            try { fields = VersionImport.Paste(); }
            catch (Exception)
            {
                Console.WriteLine("Clipboard or Windows OCR unavailable. Copy the two rows as text, then try P again.");
                return;
            }
            ConfirmVersions(data, fields);
        }

        internal static void ConfirmVersions(Report data, Versions fields)
        {
            if (!fields.Found)
            {
                Console.WriteLine("No labels found. Copy the version rows WITH their labels and try P again.");
                return;
            }
            Accent("\nDetected values - compare with Status, especially when using an image.");
            if (fields.Hardware != null) Console.WriteLine("Hardware revision: " + fields.Hardware);
            if (fields.Firmware != null) Console.WriteLine("Firmware:          " + fields.Firmware);
            if (!String.Equals("Y", (Prompt("Apply detected fields? [Y/N] > ") ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) return;
            data.Hardware = fields.Hardware ?? data.Hardware;
            data.Firmware = fields.Firmware ?? data.Firmware;
        }

        [STAThread]
        static void Main()
        {
            Accent("LinkGauge  /  Router Info 1.1");
            Console.WriteLine("Use only on your own network or with its owner's permission.");
            Console.WriteLine("Checks the active router's public HTTP page and local UPnP description.");
            Console.WriteLine("No sign-in, no router changes and no automatic upload.");
            string start = Prompt("\n[Enter] Check router    [M] Manual only    [Q] Quit   > ");
            if (start == null) return;
            var data = new Report();
            switch (start.Trim().ToUpperInvariant())
            {
                case "M": Edit(data); break;
                case "":
                    Accent("\nChecking your local router ...");
                    try
                    {
                        var task = Task.Run(() => Gateway.Inspect());
                        if (task.Wait(9500)) data = task.Result;
                        else Console.WriteLine("Router check timed out.");
                    }
                    catch (AggregateException) { Console.WriteLine("Router information could not be read."); }
                    if (data.Gateway == null)
                        Console.WriteLine("No supported private Wi-Fi or Ethernet gateway. Use E for manual entry.");
                    break;
                default: return;
            }

            while (true)
            {
                Console.WriteLine();
                Accent("REPORT PREVIEW");
                string text = data.Render();
                Console.WriteLine(text);
                Console.WriteLine("Review before sharing. Remove identifying values with E.");
                Console.WriteLine("Copy only the Hardware and Firmware rows from Status, including labels.");
                Console.WriteLine("[P] Read versions from clipboard text or a cropped image (Win+Shift+S)");
                if (data.Gateway != null)
                    Console.WriteLine(data.IncludeAddress ? "[G] Hide private gateway address" : "[G] Include private gateway address (currently hidden)");
                string cmd = Prompt("[S] Save TXT    [E] Edit    [Q] Quit without saving   > ");
                if (cmd == null) return;
                switch (cmd.Trim().ToUpperInvariant())
                {
                    case "Q": return;
                    case "P": PasteVersions(data); break;
                    case "E": Edit(data); break;
                    case "G": data.IncludeAddress = !data.IncludeAddress; break;
                    case "S":
                        string file = "LinkGauge-Router-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt";
                        string folder = AppDomain.CurrentDomain.BaseDirectory;
                        if (Save(folder, file, text)) Accent("\nSaved beside the program: " + file);
                        else if (Save(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), file, text))
                            Accent("\nSaved on the Desktop: " + file);
                        else
                        {
                            Console.WriteLine("Cannot save here. Copy the preview or move the tool to a writable folder.");
                            break;
                        }
                        Prompt("Share only the reviewed TXT file. Press Enter to close.");
                        return;
                    default: Console.WriteLine("Type a letter and press Enter."); break;
                }
            }
        }
    }
}
