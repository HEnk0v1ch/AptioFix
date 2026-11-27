// Read-only Windows firmware interop adapted from uefinvram.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Principal;
namespace AptioFix
{
    // -----------------------------------------------------------------------
    // native interop
    // -----------------------------------------------------------------------

    internal static class Native
    {
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        internal static extern uint GetFirmwareEnvironmentVariableEx(
            string lpName, string lpGuid, byte[] pBuffer, uint nSize, out uint pdwAttributes);

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool GetFirmwareType(out uint pfType);

        [DllImport("ntdll.dll")]
        internal static extern int RtlAdjustPrivilege(
            uint privilege, byte enable, byte currentThread, out byte wasEnabled);

        [DllImport("advapi32.dll", SetLastError = true)]
        internal static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        internal static extern bool LookupPrivilegeValue(string system, string name, out Luid luid);

        [StructLayout(LayoutKind.Sequential)]
        internal struct Luid
        {
            public uint Low;
            public int High;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct TokenPrivileges
        {
            public uint Count;
            public Luid Luid;
            public uint Attributes;
        }

        [DllImport("advapi32.dll", SetLastError = true)]
        internal static extern bool AdjustTokenPrivileges(
            IntPtr token, bool disableAll, ref TokenPrivileges newState, uint bufferLength,
            IntPtr previousState, IntPtr returnLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool CloseHandle(IntPtr handle);

        internal const uint TOKEN_ADJUST_PRIVILEGES = 0x0020;
        internal const uint TOKEN_QUERY = 0x0008;
        internal const uint SE_PRIVILEGE_ENABLED = 0x0002;
        internal const uint SE_SYSTEM_ENVIRONMENT_PRIVILEGE = 22;

    }

    internal static class Known
    {
        // EFI_GLOBAL_VARIABLE from the UEFI specification.
        internal const string EfiGlobal = "{8BE4DF61-93CA-11D2-AA0D-00E098032B8C}";

        // AMI Aptio "Setup" varstore. Probed only - the tool reports presence
        // instead of trusting it.
        internal const string AmiSetup = "{EC87D643-EBA4-4BB5-A1E5-3F3E36B20DA9}";
    }

    internal static class Fmt
    {
        internal static string Attrs(uint a)
        {
            if (a == 0) return "0x00000000 (none)";
            string s = "0x" + a.ToString("X8", CultureInfo.InvariantCulture);
            var names = new List<string>();
            if ((a & 0x01) != 0) names.Add("NV");
            if ((a & 0x02) != 0) names.Add("BS");
            if ((a & 0x04) != 0) names.Add("RT");
            if ((a & 0x08) != 0) names.Add("HR");
            if ((a & 0x10) != 0) names.Add("AUTH");
            if ((a & 0x20) != 0) names.Add("TIME_AUTH");
            if ((a & 0x40) != 0) names.Add("APPEND");
            if ((a & 0x80) != 0) names.Add("ENH_AUTH");
            if (names.Count == 0) return s;
            return s + " (" + String.Join("|", names.ToArray()) + ")";
        }

        internal static string Win32(uint err)
        {
            // Keep the text ASCII: this tool's console output is English, and a
            // localized system message would arrive in an unknown codepage.
            string text = Win32Text(err);
            return text + " (0x" + err.ToString("X8", CultureInfo.InvariantCulture) + ")";
        }

        private static string Win32Text(uint err)
        {
            switch (err)
            {
                case 0: return "no error";
                case 1: return "incorrect function (the firmware does not support this)";
                case 5: return "access denied";
                case 6: return "invalid handle";
                case 8: return "not enough memory";
                case 13: return "invalid data";
                case 50: return "the request is not supported";
                case 87: return "invalid parameter";
                case 120: return "this is not supported on this system";
                case 122: return "insufficient buffer";
                case 203: return "the variable was not found";
                case 234: return "more data is available";
                case 998: return "invalid access to memory";
                case 1314: return "a required privilege is not held by the client";
            }

            string msg = null;
            try { msg = new System.ComponentModel.Win32Exception((int)err).Message; }
            catch { }

            if (!String.IsNullOrEmpty(msg))
            {
                bool ascii = true;
                foreach (char c in msg)
                {
                    if (c < 0x20 || c > 0x7E) { ascii = false; break; }
                }
                if (ascii) return msg.TrimEnd('.', ' ');
            }
            return "unknown error";
        }

    }

    internal enum VarStatus
    {
        Ok,
        NotFound,
        NotSupported,
        AccessDenied,
        Empty,
        Other
    }

    internal sealed class VarId
    {
        internal string Guid;
        internal string Name;
    }

    internal static class Nvram
    {
        internal const int MaxReadSize = 16 * 1024 * 1024;
        internal static string StatusName(VarStatus s)
        {
            switch (s)
            {
                case VarStatus.Ok: return "OK";
                case VarStatus.NotFound: return "NOT_FOUND";
                case VarStatus.NotSupported: return "NOT_SUPPORTED";
                case VarStatus.AccessDenied: return "ACCESS_DENIED";
                case VarStatus.Empty: return "EMPTY";
                default: return "ERROR";
            }
        }

        internal static string StatusHint(VarStatus s)
        {
            switch (s)
            {
                case VarStatus.Ok:
                    return "value read successfully";
                case VarStatus.NotFound:
                    return "the variable does not exist, or it exists but lacks EFI_VARIABLE_RUNTIME_ACCESS "
                         + "(Windows cannot tell those two apart)";
                case VarStatus.NotSupported:
                    return "the firmware exposes no UEFI runtime services to this boot - typical for a "
                         + "legacy/CSM boot or a board that hides the variable store";
                case VarStatus.AccessDenied:
                    return "access denied - run elevated and make sure SeSystemEnvironmentPrivilege is held";
                case VarStatus.Empty:
                    return "the variable exists but is empty";
                default:
                    return "unexpected error";
            }
        }

        internal static bool IsElevated()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch { return false; }
        }

        internal static bool EnableEnvironmentPrivilege(out string how)
        {
            how = "none";

            IntPtr token;
            if (Native.OpenProcessToken(new IntPtr(-1),
                    Native.TOKEN_ADJUST_PRIVILEGES | Native.TOKEN_QUERY, out token))
            {
                try
                {
                    Native.Luid luid;
                    if (Native.LookupPrivilegeValue(null, "SeSystemEnvironmentPrivilege", out luid))
                    {
                        var tp = new Native.TokenPrivileges();
                        tp.Count = 1;
                        tp.Luid = luid;
                        tp.Attributes = Native.SE_PRIVILEGE_ENABLED;

                        if (Native.AdjustTokenPrivileges(token, false, ref tp,
                                (uint)Marshal.SizeOf(typeof(Native.TokenPrivileges)), IntPtr.Zero, IntPtr.Zero)
                             && Marshal.GetLastWin32Error() == 0)
                        {
                            how = "AdjustTokenPrivileges";
                            return true;
                        }
                    }
                }
                finally { Native.CloseHandle(token); }
            }

            // Fallback: the RtlAdjustPrivilege helper. Privilege 22 is
            // SeSystemEnvironmentPrivilege.
            byte wasEnabled;
            int st = Native.RtlAdjustPrivilege(Native.SE_SYSTEM_ENVIRONMENT_PRIVILEGE, 1, 0, out wasEnabled);
            if (st == 0)
            {
                how = "RtlAdjustPrivilege";
                return true;
            }
            how = "failed (NTSTATUS 0x" + ((uint)st).ToString("X8", CultureInfo.InvariantCulture) + ")";
            return false;
        }

        internal static int FirmwareType()
        {
            uint ft;
            if (!Native.GetFirmwareType(out ft)) return 0;
            return (int)ft;
        }

        internal static string FirmwareTypeText(int ft)
        {
            if (ft == 1) return "1 = BIOS (legacy/CSM boot)";
            if (ft == 2) return "2 = UEFI";
            return ft.ToString(CultureInfo.InvariantCulture) + " = unknown";
        }
        internal static VarStatus Read(VarId id, out byte[] data, out uint attrs, out uint error)
        {
            data = null;
            attrs = 0;
            error = 0;

            uint size = 4096;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                var buf = new byte[size];
                uint a;
                uint got = Native.GetFirmwareEnvironmentVariableEx(id.Name, id.Guid, buf, size, out a);
                uint err = (uint)Marshal.GetLastWin32Error();

                if (got > 0)
                {
                    var copy = new byte[got];
                    Buffer.BlockCopy(buf, 0, copy, 0, (int)got);
                    data = copy;
                    attrs = a;
                    return VarStatus.Ok;
                }
                if (err == 0)
                {
                    data = new byte[0];
                    attrs = a;
                    return VarStatus.Empty;
                }

                error = err;
                if (err == 122) // ERROR_INSUFFICIENT_BUFFER
                {
                    if (size >= MaxReadSize) return VarStatus.Other;
                    size *= 4;
                    continue;
                }
                if (err == 203) return VarStatus.NotFound;   // ERROR_ENVVAR_NOT_FOUND
                if (err == 1 || err == 50 || err == 120) return VarStatus.NotSupported;
                if (err == 5 || err == 1314) return VarStatus.AccessDenied; // ACCESS_DENIED / PRIVILEGE_NOT_HELD
                return VarStatus.Other;
            }
            return VarStatus.Other;
        }

    }
}
