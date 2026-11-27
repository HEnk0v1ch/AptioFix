using System;
using System.IO;
using System.Reflection;
using Microsoft.Win32;

[assembly: AssemblyTitle("AptioFix")]
[assembly: AssemblyDescription("Read-only AMI Aptio firmware diagnostics")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyInformationalVersion("1.0.0")]

namespace AptioFix
{
    internal static class Program
    {
        private const string RecoveryStatus =
            "Firmware writes are blocked. This release has no verified firmware layout or recovery profile.";

        private static int Main(string[] args)
        {
            try
            {
                if (args.Length != 0) return Run(args);

                ShowHelp();
                if (Console.IsInputRedirected || Console.IsOutputRedirected) return 0;

                while (true)
                {
                    Console.Write("AptioFix> ");
                    string command = Console.ReadLine();
                    if (command == null || command.Trim().Equals("exit", StringComparison.OrdinalIgnoreCase))
                        return 0;

                    string[] tokens = command.Trim().Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
                    if (tokens.Length == 2) tokens[1] = tokens[1].Trim().Trim('"');
                    if (tokens.Length > 0) Execute(tokens);
                }
            }
            catch (Exception ex)
            {
                return Error(ex.Message, 1);
            }
        }

        private static void Execute(string[] args)
        {
            try { Run(args); }
            catch (Exception ex) { Error(ex.Message, 1); }
        }

        private static int Run(string[] args)
        {
            string command = args[0].ToLowerInvariant();
            bool takesPath = command == "backup" || command == "verify-backup";
            if (args.Length != (takesPath ? 2 : 1))
                return Error("Invalid arguments. Run AptioFix help for usage.", 2);

            switch (command)
            {
                case "help":
                case "--help": ShowHelp(); return 0;
                case "--version": Console.WriteLine("AptioFix 1.0.0"); return 0;
                case "exit": return 0;
                case "info": return ShowSystem();
                case "diagnostics": return Diagnose();
                case "backup": return SaveBackup(args[1]);
                case "verify-backup": return VerifyBackup(args[1]);
                case "compatibility":
                case "recover":
                case "restore":
                case "dry-run":
                    Console.WriteLine(RecoveryStatus);
                    return 4;
                default: return Error("Unknown command. Run AptioFix help for usage.", 2);
            }
        }

        private static void ShowHelp()
        {
            Console.WriteLine(
                "AptioFix 1.0.0 | Developed in part by henkov1ch\n" +
                "  info                   System Information\n" +
                "  diagnostics            BIOS Diagnostics (read-only)\n" +
                "  backup <file.afbackup> NVRAM Backup (AMI Setup only)\n" +
                "  verify-backup <file>   Validate a backup offline\n" +
                "  compatibility          Compatibility Check\n" +
                "  recover                BIOS Recovery\n" +
                "  restore                Restore Backup\n" +
                "  dry-run                Preview write eligibility without writing\n" +
                "  help                   Show available commands\n" +
                "  exit                   Exit");
        }

        private static int ShowSystem()
        {
            Console.WriteLine("Windows version: " + Environment.OSVersion.Version);
            Console.WriteLine("Elevated: " + (Nvram.IsElevated() ? "yes" : "no"));
            Console.WriteLine("Boot mode: " + Nvram.FirmwareTypeText(Nvram.FirmwareType()));
            using (var bios = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS"))
            {
                if (bios == null)
                    return Error("Windows did not expose BIOS inventory.", 1);

                foreach (string field in new[] { "BaseBoardManufacturer", "BaseBoardProduct",
                    "BIOSVendor", "BIOSVersion", "BIOSReleaseDate" })
                    Console.WriteLine("{0}: {1}", field, bios.GetValue(field, "unavailable"));
            }
            return 0;
        }

        private static void RequireFirmwareAccess()
        {
            if (!Nvram.IsElevated())
                throw new InvalidOperationException("Run AptioFix from an elevated Windows terminal.");
            if (Nvram.FirmwareType() != 2)
                throw new InvalidOperationException("Windows must be booted in UEFI mode.");
            string detail;
            if (!Nvram.EnableEnvironmentPrivilege(out detail))
                throw new InvalidOperationException("Could not enable SeSystemEnvironmentPrivilege: " + detail);
        }

        private static byte[] ReadSetup(out uint attributes)
        {
            byte[] data;
            uint error;
            var status = Nvram.Read(new VarId { Name = "Setup", Guid = Known.AmiSetup },
                out data, out attributes, out error);
            if (status != VarStatus.Ok)
                throw new InvalidOperationException("AMI Setup: " + Nvram.StatusHint(status) +
                    ". Windows status: " + Fmt.Win32(error));
            return data;
        }

        private static int Diagnose()
        {
            RequireFirmwareAccess();
            byte[] secureBoot;
            uint attrs, error;
            var status = Nvram.Read(new VarId { Name = "SecureBoot", Guid = Known.EfiGlobal },
                out secureBoot, out attrs, out error);
            string secureBootStatus = Nvram.StatusHint(status);
            if (status == VarStatus.Ok)
                secureBootStatus = secureBoot.Length == 1 && secureBoot[0] <= 1
                    ? (secureBoot[0] == 1 ? "enabled" : "disabled")
                    : "unexpected value";
            Console.WriteLine("Secure Boot: " + secureBootStatus);
            byte[] data = ReadSetup(out attrs);
            Console.WriteLine("AMI Setup {0}: {1} bytes, attributes {2}",
                Known.AmiSetup, data.Length, Fmt.Attrs(attrs));
            Console.WriteLine(RecoveryStatus);
            return 0;
        }

        private static int SaveBackup(string path)
        {
            if (!String.Equals(Path.GetExtension(path), ".afbackup", StringComparison.OrdinalIgnoreCase))
                return Error("Use the .afbackup extension.", 2);

            RequireFirmwareAccess();
            uint attrs;
            byte[] data = ReadSetup(out attrs);
            byte[] archive = Backup.Create(data, attrs);
            path = Path.GetFullPath(path);
            string temporary = Path.Combine(Path.GetDirectoryName(path), Guid.NewGuid().ToString("N") + ".tmp");
            bool created = false;
            try
            {
                using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    output.Write(archive, 0, archive.Length);
                    output.Flush(true);
                }
                File.Move(temporary, path);
                created = false;
            }
            finally
            {
                if (created) File.Delete(temporary);
            }
            Console.WriteLine("Saved {0} bytes of AMI Setup to {1}. Keep this file private.", data.Length, path);
            return 0;
        }

        private static int VerifyBackup(string path)
        {
            uint attrs;
            int length;
            using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                length = Backup.Verify(input, out attrs);
            Console.WriteLine("Valid AMI Setup backup: {0} bytes, attributes {1}.", length, Fmt.Attrs(attrs));
            Console.WriteLine(RecoveryStatus);
            return 0;
        }

        private static int Error(string message, int code)
        {
            Console.Error.WriteLine("Error: " + message);
            return code;
        }
    }
}
