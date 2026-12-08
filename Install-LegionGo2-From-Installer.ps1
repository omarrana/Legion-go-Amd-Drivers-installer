#requires -Version 5.1
<#
Install-LegionGo2-From-Installer.ps1
One step: AMD installer in -> official driver force-installed on the Legion Go 2 GPU, Go 2 DAT patch
and registry settings applied. No Test Signing, no re-signing, AMD's signed files stay untouched.

  .\Install-LegionGo2-From-Installer.ps1 -Installer "C:\Users\you\Downloads\whql-amd-software-adrenalin-edition-XX.exe"
  .\Install-LegionGo2-From-Installer.ps1 -ExtractedFolder "D:\extract\Packages\Drivers\Display\WT6A_INF"
  .\Install-LegionGo2-From-Installer.ps1 -SkipBind       (driver already force-installed by hand; just patch it)
  .\Install-LegionGo2-From-Installer.ps1 -Revert         (undo the DAT patch and registry values)

Steps: verify the installer is validly AMD-signed -> extract with 7-Zip -> force-install the official INF on the
GPU (same as Device Manager > Have Disk) -> patch amdgcf.dat from the installed copy -> write registry values
-> install AMD Software (Adrenalin: AMD Settings + AMD DVR MSIs from the installer's ccc2_install.exe, the same
payloads the package's Stage 3 uses) -> offer a restart.
  -NoSoftware     skip the Adrenalin step          -SoftwareOnly   only the Adrenalin step (e.g. after the restart)
Log: C:\ProgramData\LegionGo2-ForceBind\last-run.log   (send me this if something fails)
#>
[CmdletBinding()]param(
    [Parameter(Position=0)][string]$Installer='',
    [string]$ExtractedFolder='',
    [string]$SevenZipPath='',
    [switch]$SkipBind,
    [switch]$NoSoftware,
    [switch]$SoftwareOnly,
    [switch]$NoRestartPrompt,
    [switch]$KeepExtract,
    [switch]$ForceReinstall,
    [switch]$Revert,
    [string]$HwPrefix='PCI\VEN_1002&DEV_150E&SUBSYS_381C17AA&REV_C5',
    [ValidateSet('Go2','Auto')][string]$Device='Go2'
)
Set-StrictMode -Version 2.0
$ErrorActionPreference='Stop'
$Latin1=[Text.Encoding]::GetEncoding(28591)
$Backup=Join-Path $env:ProgramData 'LegionGo2-ForceBind'
$SidAdmins='*S-1-5-32-544:F'
$SidTrustedInstaller='*S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464'
$datSource=@'
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

public sealed class DatRecord2692
{
    public int Device;
    public int Revision;

    public DatRecord2692(int device, int revision)
    {
        Device = device;
        Revision = revision;
    }
}

public static class Amd2692DatClosure
{
    private const ulong K0 = 0xD6D018F5UL;
    private const ulong K1 = 0xA2AA033BUL;
    private const ulong K2 = 0x62992FC1UL;
    private const ulong K3 = 0x30BC5B29UL;

    private static ulong Ror(ulong value, int bits)
    {
        return (value >> bits) | (value << (64 - bits));
    }

    private static ulong U64(byte[] data, int offset)
    {
        return BitConverter.ToUInt64(data, offset);
    }

    private static uint U32(byte[] data, int offset)
    {
        return BitConverter.ToUInt32(data, offset);
    }

    private static ushort U16(byte[] data, int offset)
    {
        return BitConverter.ToUInt16(data, offset);
    }

    private static ulong MetroHash64(byte[] data)
    {
        unchecked
        {
            int length = data.Length;
            int offset = 0;
            ulong hash = K2 * K0;

            if (length >= 32)
            {
                ulong v0 = hash;
                ulong v1 = hash;
                ulong v2 = hash;
                ulong v3 = hash;
                int end = length - 32;

                while (offset <= end)
                {
                    v0 += U64(data, offset) * K0;
                    offset += 8;
                    v0 = Ror(v0, 29) + v2;

                    v1 += U64(data, offset) * K1;
                    offset += 8;
                    v1 = Ror(v1, 29) + v3;

                    v2 += U64(data, offset) * K2;
                    offset += 8;
                    v2 = Ror(v2, 29) + v0;

                    v3 += U64(data, offset) * K3;
                    offset += 8;
                    v3 = Ror(v3, 29) + v1;
                }

                v2 ^= Ror(((v0 + v3) * K0) + v1, 37) * K1;
                v3 ^= Ror(((v1 + v2) * K1) + v0, 37) * K0;
                v0 ^= Ror(((v0 + v2) * K0) + v3, 37) * K1;
                v1 ^= Ror(((v1 + v3) * K1) + v2, 37) * K0;

                hash += v0 ^ v1;
            }

            int remaining = length - offset;

            if (remaining >= 16)
            {
                ulong v0 = hash + (U64(data, offset) * K2);
                offset += 8;
                v0 = Ror(v0, 29) * K3;

                ulong v1 = hash + (U64(data, offset) * K2);
                offset += 8;
                v1 = Ror(v1, 29) * K3;

                v0 ^= Ror(v0 * K0, 21) + v1;
                v1 ^= Ror(v1 * K3, 21) + v0;
                hash += v1;

                remaining = length - offset;
            }

            if (remaining >= 8)
            {
                hash += U64(data, offset) * K3;
                offset += 8;
                hash ^= Ror(hash, 55) * K1;
                remaining = length - offset;
            }

            if (remaining >= 4)
            {
                hash += U32(data, offset) * K3;
                offset += 4;
                hash ^= Ror(hash, 26) * K1;
                remaining = length - offset;
            }

            if (remaining >= 2)
            {
                hash += U16(data, offset) * K3;
                offset += 2;
                hash ^= Ror(hash, 48) * K1;
                remaining = length - offset;
            }

            if (remaining >= 1)
            {
                hash += (ulong)data[offset] * K3;
                hash ^= Ror(hash, 37) * K1;
            }

            hash ^= Ror(hash, 28);
            hash *= K0;
            hash ^= Ror(hash, 29);

            return hash;
        }
    }

    private static byte[] HeaderFor(byte[] recordBytes, string releaseVersion)
    {
        byte[] versionBytes = Encoding.ASCII.GetBytes(releaseVersion);
        byte[] input = new byte[recordBytes.Length + versionBytes.Length];

        Buffer.BlockCopy(recordBytes, 0, input, 0, recordBytes.Length);
        Buffer.BlockCopy(versionBytes, 0, input, recordBytes.Length, versionBytes.Length);

        byte[] header = BitConverter.GetBytes(MetroHash64(input));
        if (BitConverter.IsLittleEndian)
            Array.Reverse(header);

        return header;
    }

    private static int Compare(DatRecord2692 a, DatRecord2692 b)
    {
        int d = a.Device.CompareTo(b.Device);
        if (d != 0)
            return d;

        return a.Revision.CompareTo(b.Revision);
    }

    public static List<DatRecord2692> Parse(byte[] source)
    {
        if (source == null)
            throw new ArgumentNullException("source");

        if (source.Length < 12)
            throw new InvalidOperationException("DAT is shorter than its header.");

        uint count = BitConverter.ToUInt32(source, 0);
        int expectedLength = checked(12 + (3 * (int)count));

        if (source.Length != expectedLength)
            throw new InvalidOperationException(
                "DAT shape mismatch. Count=" + count +
                " ExpectedLength=" + expectedLength +
                " ActualLength=" + source.Length);

        var rows = new List<DatRecord2692>((int)count);

        for (int i = 0; i < count; i++)
        {
            int position = 12 + (3 * i);
            ushort storedOffset = BitConverter.ToUInt16(source, position);
            int device = (int)storedOffset - position;
            int revision = source[position + 2];

            if (device < 0 || device > 0xFFFF)
                throw new InvalidOperationException("Invalid decoded device at index " + i + ".");

            rows.Add(new DatRecord2692(device, revision));
        }

        for (int i = 1; i < rows.Count; i++)
        {
            if (Compare(rows[i - 1], rows[i]) >= 0)
                throw new InvalidOperationException("Source DAT is not strictly ordered at index " + i + ".");
        }

        return rows;
    }

    public static bool Contains(List<DatRecord2692> rows, int device, int revision)
    {
        return rows.Any(r => r.Device == device && r.Revision == revision);
    }

    public static string VerifyOfficialHeader(byte[] source, string releaseVersion)
    {
        byte[] recordBytes = new byte[source.Length - 12];
        Buffer.BlockCopy(source, 12, recordBytes, 0, recordBytes.Length);

        byte[] computed = HeaderFor(recordBytes, releaseVersion);
        byte[] stored = new byte[8];
        Buffer.BlockCopy(source, 4, stored, 0, 8);

        string computedHex = BitConverter.ToString(computed).Replace("-", "");
        string storedHex = BitConverter.ToString(stored).Replace("-", "");

        if (!String.Equals(computedHex, storedHex, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                "Release seed does not verify. Stored=" + storedHex + " Computed=" + computedHex);

        return storedHex;
    }

    public static byte[] Build(
        List<DatRecord2692> sourceRows,
        int firstDevice,
        int firstRevision,
        int secondDevice,
        int secondRevision,
        string releaseVersion)
    {
        if (Contains(sourceRows, firstDevice, firstRevision))
            throw new InvalidOperationException(
                String.Format("Source already contains DEV_{0:X4}/REV_{1:X2}.", firstDevice, firstRevision));

        if (secondDevice >= 0 && Contains(sourceRows, secondDevice, secondRevision))
            throw new InvalidOperationException(
                String.Format("Source already contains DEV_{0:X4}/REV_{1:X2}.", secondDevice, secondRevision));

        var rows = sourceRows
            .Select(r => new DatRecord2692(r.Device, r.Revision))
            .ToList();

        rows.Add(new DatRecord2692(firstDevice, firstRevision));
        if (secondDevice >= 0) rows.Add(new DatRecord2692(secondDevice, secondRevision));
        rows.Sort(Compare);

        for (int i = 1; i < rows.Count; i++)
        {
            if (Compare(rows[i - 1], rows[i]) >= 0)
                throw new InvalidOperationException("Final DAT is not strictly ordered at index " + i + ".");
        }

        byte[] output = new byte[12 + (3 * rows.Count)];
        Buffer.BlockCopy(BitConverter.GetBytes((uint)rows.Count), 0, output, 0, 4);

        for (int i = 0; i < rows.Count; i++)
        {
            int position = 12 + (3 * i);
            int storedOffset = rows[i].Device + position;

            if (storedOffset < 0 || storedOffset > 0xFFFF)
                throw new InvalidOperationException("Stored-offset overflow at index " + i + ".");

            Buffer.BlockCopy(BitConverter.GetBytes((ushort)storedOffset), 0, output, position, 2);
            output[position + 2] = (byte)rows[i].Revision;
        }

        byte[] finalRecordBytes = new byte[output.Length - 12];
        Buffer.BlockCopy(output, 12, finalRecordBytes, 0, finalRecordBytes.Length);

        byte[] header = HeaderFor(finalRecordBytes, releaseVersion);
        Buffer.BlockCopy(header, 0, output, 4, 8);

        return output;
    }
}
'@
$bindSource=@'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

public static class Go2Bind
{
    const int DIGCF_PRESENT = 0x00000002;
    const int DI_ENUMSINGLEINF = 0x00010000;
    const int DI_NEEDRESTART = 0x00000080;
    const int DI_NEEDREBOOT = 0x00000100;
    const int DI_QUIETINSTALL = 0x00800000;
    const int SPDIT_CLASSDRIVER = 0x00000001;
    const int DIF_INSTALLDEVICE = 0x00000002;
    const int ERROR_NO_MORE_ITEMS = 259;

    [StructLayout(LayoutKind.Sequential)]
    struct SP_DEVINFO_DATA
    {
        public int cbSize;
        public Guid ClassGuid;
        public int DevInst;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SP_DEVINSTALL_PARAMS
    {
        public int cbSize;
        public int Flags;
        public int FlagsEx;
        public IntPtr hwndParent;
        public IntPtr InstallMsgHandler;
        public IntPtr InstallMsgHandlerContext;
        public IntPtr FileQueue;
        public IntPtr ClassInstallReserved;
        public int Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string DriverPath;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SP_DRVINFO_DATA
    {
        public int cbSize;
        public int DriverType;
        public IntPtr Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string Description;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string MfgName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string ProviderName;
        public System.Runtime.InteropServices.ComTypes.FILETIME DriverDate;
        public ulong DriverVersion;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SP_DRVINFO_DETAIL_DATA
    {
        public int cbSize;
        public System.Runtime.InteropServices.ComTypes.FILETIME InfDate;
        public int CompatIDsOffset;
        public int CompatIDsLength;
        public IntPtr Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string SectionName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string InfFileName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string DrvDescription;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 1)]
        public string HardwareID;
    }

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiGetDriverInfoDetail(IntPtr DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData, ref SP_DRVINFO_DATA DriverInfoData, IntPtr DriverInfoDetailData, int DriverInfoDetailDataSize, out int RequiredSize);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr SetupDiGetClassDevs(ref Guid ClassGuid, IntPtr Enumerator, IntPtr hwndParent, int Flags);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiEnumDeviceInfo(IntPtr DeviceInfoSet, int MemberIndex, ref SP_DEVINFO_DATA DeviceInfoData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiGetDeviceInstanceId(IntPtr DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData, StringBuilder DeviceInstanceId, int DeviceInstanceIdSize, out int RequiredSize);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiGetDeviceInstallParams(IntPtr DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData, ref SP_DEVINSTALL_PARAMS DeviceInstallParams);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiSetDeviceInstallParams(IntPtr DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData, ref SP_DEVINSTALL_PARAMS DeviceInstallParams);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiBuildDriverInfoList(IntPtr DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData, int DriverType);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiEnumDriverInfo(IntPtr DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData, int DriverType, int MemberIndex, ref SP_DRVINFO_DATA DriverInfoData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiSetSelectedDriver(IntPtr DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData, ref SP_DRVINFO_DATA DriverInfoData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiCallClassInstaller(int InstallFunction, IntPtr DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData);

    [DllImport("setupapi.dll", SetLastError = true)]
    static extern bool SetupDiDestroyDeviceInfoList(IntPtr DeviceInfoSet);

    static Exception Fail(string what)
    {
        int err = Marshal.GetLastWin32Error();
        return new InvalidOperationException(what + " (Win32 0x" + ((uint)err).ToString("X8") + ": " + new Win32Exception(err).Message + ")");
    }

    // First hardware ID and install section of a driver node (empty strings if the lookup fails).
    static string DetailHardwareId(IntPtr set, ref SP_DEVINFO_DATA dev, ref SP_DRVINFO_DATA drv, out string section)
    {
        section = "";
        int cb = Marshal.SizeOf(typeof(SP_DRVINFO_DETAIL_DATA));
        int size = 4096;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            IntPtr buf = Marshal.AllocHGlobal(size);
            try
            {
                for (int k = 0; k < size; k += 8) Marshal.WriteInt64(buf, k, 0L);
                Marshal.WriteInt32(buf, 0, cb);
                int required;
                if (SetupDiGetDriverInfoDetail(set, ref dev, ref drv, buf, size, out required))
                {
                    int offSection = (int)Marshal.OffsetOf(typeof(SP_DRVINFO_DETAIL_DATA), "SectionName");
                    int offHw = (int)Marshal.OffsetOf(typeof(SP_DRVINFO_DETAIL_DATA), "HardwareID");
                    section = Marshal.PtrToStringUni(IntPtr.Add(buf, offSection));
                    return Marshal.PtrToStringUni(IntPtr.Add(buf, offHw));
                }
                int err = Marshal.GetLastWin32Error();
                if (err == 122 && required > size) { size = required + 64; continue; }
                return "";
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
        return "";
    }

    // Installs the driver node whose description matches onto the given device, from a single INF,
    // exactly like Device Manager > Update driver > Have Disk. Returns "installed" or "installed;reboot".
    public static string Bind(string infPath, string instanceId, string description, string hardwareId)
    {
        Guid displayClass = new Guid("4d36e968-e325-11ce-bfc1-08002be10318");
        IntPtr set = SetupDiGetClassDevs(ref displayClass, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT);
        if (set == new IntPtr(-1)) throw Fail("SetupDiGetClassDevs failed");
        try
        {
            SP_DEVINFO_DATA dev = new SP_DEVINFO_DATA();
            dev.cbSize = Marshal.SizeOf(typeof(SP_DEVINFO_DATA));
            bool found = false;
            for (int i = 0; SetupDiEnumDeviceInfo(set, i, ref dev); i++)
            {
                StringBuilder sb = new StringBuilder(512);
                int required;
                if (SetupDiGetDeviceInstanceId(set, ref dev, sb, sb.Capacity, out required) &&
                    String.Equals(sb.ToString(), instanceId, StringComparison.OrdinalIgnoreCase))
                {
                    found = true;
                    break;
                }
            }
            if (!found) throw new InvalidOperationException("Device not found in the display class: " + instanceId);

            SP_DEVINSTALL_PARAMS p = new SP_DEVINSTALL_PARAMS();
            p.cbSize = Marshal.SizeOf(typeof(SP_DEVINSTALL_PARAMS));
            if (!SetupDiGetDeviceInstallParams(set, ref dev, ref p)) throw Fail("SetupDiGetDeviceInstallParams failed");
            p.Flags |= DI_ENUMSINGLEINF | DI_QUIETINSTALL;
            p.DriverPath = infPath;
            if (!SetupDiSetDeviceInstallParams(set, ref dev, ref p)) throw Fail("SetupDiSetDeviceInstallParams failed");
            if (!SetupDiBuildDriverInfoList(set, ref dev, SPDIT_CLASSDRIVER)) throw Fail("SetupDiBuildDriverInfoList failed");

            SP_DRVINFO_DATA drv = new SP_DRVINFO_DATA();
            SP_DRVINFO_DATA fallback = new SP_DRVINFO_DATA();
            bool haveFallback = false;
            string pickedSection = "", pickedHw = "", fbSection = "", fbHw = "";
            int scanned = 0;
            bool picked = false;
            for (int i = 0; ; i++)
            {
                drv = new SP_DRVINFO_DATA();
                drv.cbSize = Marshal.SizeOf(typeof(SP_DRVINFO_DATA));
                if (!SetupDiEnumDriverInfo(set, ref dev, SPDIT_CLASSDRIVER, i, ref drv))
                {
                    int err = Marshal.GetLastWin32Error();
                    if (err == ERROR_NO_MORE_ITEMS) break;
                    throw Fail("SetupDiEnumDriverInfo failed at index " + i);
                }
                scanned++;
                if (!String.Equals(drv.Description, description, StringComparison.Ordinal)) continue;
                string section;
                string hw = DetailHardwareId(set, ref dev, ref drv, out section);
                if (!String.IsNullOrEmpty(hardwareId) && String.Equals(hw, hardwareId, StringComparison.OrdinalIgnoreCase))
                {
                    picked = true; pickedSection = section; pickedHw = hw;
                    break;
                }
                if (!haveFallback) { fallback = drv; haveFallback = true; fbSection = section; fbHw = hw; }
            }
            if (!picked && haveFallback) { drv = fallback; picked = true; pickedSection = fbSection; pickedHw = fbHw; }
            if (!picked) throw new InvalidOperationException("No driver entry named '" + description + "' in that INF (" + scanned + " entries scanned).");

            drv.DriverType = SPDIT_CLASSDRIVER;
            if (!SetupDiSetSelectedDriver(set, ref dev, ref drv)) throw Fail("SetupDiSetSelectedDriver failed");
            if (!SetupDiCallClassInstaller(DIF_INSTALLDEVICE, set, ref dev)) throw Fail("Installing the driver (DIF_INSTALLDEVICE) failed");

            SP_DEVINSTALL_PARAMS after = new SP_DEVINSTALL_PARAMS();
            after.cbSize = Marshal.SizeOf(typeof(SP_DEVINSTALL_PARAMS));
            bool reboot = false;
            if (SetupDiGetDeviceInstallParams(set, ref dev, ref after))
                reboot = (after.Flags & (DI_NEEDREBOOT | DI_NEEDRESTART)) != 0;
            return (reboot ? "installed;reboot" : "installed") + " [entry " + pickedHw + ", section " + pickedSection + "]";
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }
    }
}
'@
$Settings=@(
    @('','DALNonStandardModesBCD5','Binary',[byte[]](0x07,0x20,0x12,0x80,0x00,0x00,0x00,0x00,0x08,0x00,0x12,0x80,0x00,0x00,0x00,0x00,0x09,0x00,0x16,0x00,0x00,0x00,0x00,0x00,0x10,0x00,0x16,0x00,0x00,0x00,0x00,0x00,0x10,0x80,0x19,0x20,0x00,0x00,0x00,0x00,0x12,0x00,0x19,0x20,0x00,0x00,0x00,0x00,0x14,0x40,0x25,0x60,0x00,0x00,0x00,0x00)),
    @('','ProblemReportUrl','String','show'),
    @('','DALRestrictedModesBCD5','Binary',[byte[]](0x16,0x00,0x12,0x00,0x00,0x00,0x00,0x00,0x12,0x80,0x10,0x24,0x00,0x00,0x00,0x00)),
    @('','HotkeysDisabled','DWord',0x1),
    @('','dvr_ui_component_na','String','true'),
    @('','DFPFreeSyncDefault','DWord',1),
    @('','PP_WaitOnRegisterTimeout','DWord',0x2710),
    @('','mobile_runtime_component_NA','String','true'),
    @('','AllowWebContent','String','false'),
    @('','LogoUrl','String','hide'),
    @('','SystemTray','String','false'),
    @('','DalWFDEnable','DWord',1),
    @('UMD\DXVA','ColorVibrance_DEF','String','40'),
    @('UMD\DXVA','ColorVibrance_ENABLE_DEF','String','0'),
    @('','DALRULE_ALLOWMONITORRANGELIMITMODESCRT','DWord',0),
    @('','InitDelay','DWord',0x7FFFFFFF),
    @('','ToggleRsHotkey','String','none'),
    @('','LCDFreeSyncDefault','DWord',0x7),
    @('','ShowRSOverlay','String','false'),
    @('','DalMinBrightnessMillinits','DWord',0x1388),
    @('','DalFeatureEnablePsrSU','DWord',0),
    @('','DalDisableZ10','DWord',1),
    @('','EnableswGCForceAtcL24KbWa','DWord',1),
    @('','DalWirelessDisplaySupport','DWord',1),
    @('','DalDetectRequireHpdHigh','DWord',0),
    @('','BDC7E3EAF1E855EFFD3A','Binary',[byte[]](0x9B,0x16,0x09,0x9B)),
    @('','PP_UserVariBrightLevel','DWord',3),
    @('','Dal_UserVariBrightLevel','DWord',3)
)
# Legion Go (Z1/Z1 Extreme) display values, taken from Lenovo's own driver (resolution list etc.) - missing in AMD's generic driver.
$Go1Settings=@(
    @('','DALNonStandardModesBCD5','Binary',[byte[]](0x07,0x20,0x12,0x80,0x00,0x00,0x00,0x00,0x08,0x00,0x12,0x80,0x00,0x00,0x00,0x00,0x09,0x00,0x16,0x00,0x00,0x00,0x00,0x00,0x10,0x00,0x16,0x00,0x00,0x00,0x00,0x00,0x10,0x80,0x19,0x20,0x00,0x00,0x00,0x00,0x12,0x00,0x19,0x20,0x00,0x00,0x00,0x00,0x14,0x40,0x25,0x60,0x00,0x00,0x00,0x00)),
    @('','DALRestrictedModesBCD5','Binary',[byte[]](0x16,0x00,0x12,0x00,0x00,0x00,0x00,0x00,0x12,0x80,0x10,0x24,0x00,0x00,0x00,0x00)),
    @('','DALRULE_ALLOWMONITORRANGELIMITMODESCRT','DWord',0),
    @('','DalFeatureEnablePsrSU','DWord',0),
    @('','Dal_UserVariBrightLevel','DWord',2),
    @('','PP_UserVariBrightLevel','DWord',2)
)
function Say([string]$Message,[string]$Color='Gray'){Write-Host $Message -ForegroundColor $Color}
function Sha([string]$Path){(Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToUpperInvariant()}

$admin=([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if(-not $admin){
    $argList=@('-NoProfile','-ExecutionPolicy','Bypass','-NoExit','-File',('"'+$PSCommandPath+'"'))
    foreach($kv in $PSBoundParameters.GetEnumerator()){
        if($kv.Value -is [switch]){if($kv.Value.IsPresent){$argList+=('-'+$kv.Key)}}
        else{$argList+=('-'+$kv.Key);$argList+=('"'+[string]$kv.Value+'"')}
    }
    Start-Process -FilePath "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -Verb RunAs -ArgumentList $argList
    return
}

function Get-Go2Gpu{
    if($Device -eq 'Auto'){
        # Legion Go / Go S etc.: use the single present AMD display adapter.
        $amd=@(Get-PnpDevice -PresentOnly -Class Display -ErrorAction Stop|Where-Object{[string]$_.InstanceId -like 'PCI\VEN_1002&DEV_*'})
        if($amd.Count -ne 1){throw "Expected exactly one AMD display adapter; found $($amd.Count). Stopping."}
        return [string]$amd[0].InstanceId
    }
    $gpu=@(Get-PnpDevice -PresentOnly -ErrorAction Stop|Where-Object{[string]$_.InstanceId -like ($HwPrefix+'*')})
    if($gpu.Count -ne 1){throw "Expected exactly one Legion Go 2 GPU ($HwPrefix); found $($gpu.Count). Stopping."}
    return [string]$gpu[0].InstanceId
}
function Get-Bound([string]$Id){
    try{
        $drv=[string](Get-PnpDeviceProperty -InstanceId $Id -KeyName 'DEVPKEY_Device_Driver' -ErrorAction Stop).Data
        $svc=[string](Get-PnpDeviceProperty -InstanceId $Id -KeyName 'DEVPKEY_Device_Service' -ErrorAction Stop).Data
    }catch{return $null}
    if([string]::IsNullOrWhiteSpace($drv) -or [string]::IsNullOrWhiteSpace($svc)){return $null}
    $svcKey='HKLM:\SYSTEM\CurrentControlSet\Services\'+$svc
    if(-not(Test-Path -LiteralPath $svcKey)){return $null}
    $image=[string](Get-ItemProperty -LiteralPath $svcKey -Name ImagePath -ErrorAction Stop).ImagePath
    $image=[Environment]::ExpandEnvironmentVariables($image.Trim('"'))
    if($image.StartsWith('\SystemRoot\',[StringComparison]::OrdinalIgnoreCase)){$image=Join-Path $env:WINDIR $image.Substring(12)}
    return [pscustomobject]@{Drv=$drv;Svc=$svc;Image=$image}
}
function Find-WtRoot([string]$Base){
    foreach($c in @($Base,(Join-Path $Base 'Packages\Drivers\Display\WT6A_INF'))){
        if(Test-Path -LiteralPath $c -PathType Container){
            $n=@(Get-ChildItem -LiteralPath $c -File -ErrorAction SilentlyContinue|Where-Object{$_.Name -match '^u\d+\.inf$'})
            if($n.Count -eq 1){return $c}
        }
    }
    $f=@(Get-ChildItem -LiteralPath $Base -Recurse -File -ErrorAction SilentlyContinue|Where-Object{$_.Name -match '^u\d+\.inf$'})
    if($f.Count -eq 1){return $f[0].DirectoryName}
    throw "Could not find exactly one uNNNNNNN.inf under: $Base"
}
function Find-SevenZip{
    $c=@()
    if($SevenZipPath -ne ''){$c+=$SevenZipPath}
    $c+=@("$env:ProgramFiles\7-Zip\7z.exe",("${env:ProgramFiles(x86)}\7-Zip\7z.exe"))
    $cmd=Get-Command 7z.exe -ErrorAction SilentlyContinue
    if($null -ne $cmd){$c+=$cmd.Source}
    return ($c|Where-Object{$_ -and (Test-Path -LiteralPath $_ -PathType Leaf)}|Select-Object -First 1)
}
function Pick-StrixEntry([string]$InfPath){
    $t=$Latin1.GetString([IO.File]::ReadAllBytes($InfPath))
    $rows=@()
    foreach($mm in [regex]::Matches($t,'(?m)^"%(AMD150E\.\d+)%" = ati2mtag_Strix, (PCI\\VEN_1002&DEV_150E&REV_C\d)\s*$')){
        $s=[regex]::Match($t,'(?m)^'+[regex]::Escape($mm.Groups[1].Value)+'\s*=\s*"([^"]*)"')
        if($s.Success){$rows+=[pscustomobject]@{Description=$s.Groups[1].Value;HardwareId=$mm.Groups[2].Value}}
    }
    if($rows.Count -eq 0){throw 'The AMD INF has no generic Strix (DEV_150E) entries; its layout changed. Use the manual Have Disk method, then run with -SkipBind.'}
    $pick=$rows|Where-Object{$_.Description -match '890M'}|Select-Object -First 1
    if(-not $pick){$pick=$rows[0]}
    return $pick
}
function Pick-GenericEntry([string]$InfPath,[string]$Id){
    # Picks the INF entry that matches the GPU's real DEV/REV (used for the non-Go-2 handhelds).
    $dm=[regex]::Match($Id,'(?i)VEN_1002&DEV_([0-9A-F]{4})')
    if(-not $dm.Success){throw "Cannot read the AMD DEV id from: $Id"}
    $dev=$dm.Groups[1].Value.ToUpperInvariant()
    $t=$Latin1.GetString([IO.File]::ReadAllBytes($InfPath))
    $rows=@()
    foreach($mm in [regex]::Matches($t,'(?m)^"%([^%"]+)%"\s*=\s*[A-Za-z0-9_]+\s*,\s*(PCI\\VEN_1002&DEV_'+$dev+'[^\s,;]*)')){
        $s=[regex]::Match($t,'(?m)^'+[regex]::Escape($mm.Groups[1].Value)+'\s*=\s*"([^"]*)"')
        if($s.Success){$rows+=[pscustomobject]@{Description=$s.Groups[1].Value;HardwareId=$mm.Groups[2].Value}}
    }
    if($rows.Count -eq 0){throw "The AMD INF has no entry for DEV_$dev. This driver package does not support this GPU."}
    $rv=[regex]::Match($Id,'(?i)&REV_([0-9A-F]{2})');$sv=[regex]::Match($Id,'(?i)&SUBSYS_([0-9A-F]{8})')
    $fit=@()
    foreach($r in $rows){
        $hr=[regex]::Match($r.HardwareId,'(?i)&REV_([0-9A-F]{2})');$hs=[regex]::Match($r.HardwareId,'(?i)&SUBSYS_([0-9A-F]{8})')
        if($hr.Success -and (-not $rv.Success -or $hr.Groups[1].Value -ne $rv.Groups[1].Value)){continue}
        if($hs.Success -and (-not $sv.Success -or $hs.Groups[1].Value -ne $sv.Groups[1].Value)){continue}
        $fit+=$r
    }
    $best=$fit|Sort-Object{$_.HardwareId.Length} -Descending|Select-Object -First 1
    if(-not $best){$best=$rows[0]}
    return $best
}
function Stage-DriverPackage([string]$InfPath){
    $prev=$ErrorActionPreference;$ErrorActionPreference='Continue'
    try{$out=(& "$env:SystemRoot\System32\pnputil.exe" /add-driver $InfPath 2>&1|ForEach-Object{[string]$_}) -join "`n"}finally{$ErrorActionPreference=$prev}
    $mm=[regex]::Match($out,'(?i)\boem\d+\.inf\b')
    if(-not $mm.Success){throw "pnputil did not stage the driver package. Output:`n$out"}
    $oem=Join-Path $env:WINDIR ('INF\'+$mm.Value)
    if(-not(Test-Path -LiteralPath $oem -PathType Leaf)){throw "Staged INF not found: $oem"}
    return $oem
}
function Remove-StalePackages([string]$InfName){
    # A previous run patched amdgcf.dat INSIDE the driver store, so it no longer matches AMD's signed catalog and
    # Windows refuses to copy it again ('Setup cannot copy the file amdgcf.dat'). Remove those packages so the
    # official, untouched files are staged fresh. The original-DAT backup in ProgramData is kept.
    $pk=@(Get-WindowsDriver -Online -All -ErrorAction SilentlyContinue|Where-Object{[string]$_.OriginalFileName -match ('\\'+[regex]::Escape($InfName)+'_amd64_')})
    foreach($d in $pk){
        Say ("Removing previously staged package $($d.Driver) (patched/broken copy)...") 'Yellow'
        $prev=$ErrorActionPreference;$ErrorActionPreference='Continue'
        try{& "$env:SystemRoot\System32\pnputil.exe" /delete-driver ([string]$d.Driver) /uninstall /force 2>&1|Out-Null}finally{$ErrorActionPreference=$prev}
    }
}
function Apply-Go2Fixes([string]$Id){
    $b=Get-Bound $Id
    if($null -eq $b){throw 'The GPU has no bound driver. Run without -SkipBind or force-install the official driver with Have Disk first.'}
    if($b.Image -notmatch '\\u\d+\.inf_amd64_'){throw "The bound driver is not an AMD driver-store package (uNNNNNNN.inf). Image: $($b.Image)"}
    $build=Split-Path -Parent $b.Image
    $pkg=Split-Path -Parent $build
    $dat=Join-Path $build 'amdgcf.dat'
    if(-not(Test-Path -LiteralPath $dat -PathType Leaf)){throw "amdgcf.dat not found next to the driver: $dat"}
    $key='HKLM:\SYSTEM\CurrentControlSet\Control\Class\'+$b.Drv
    if(-not(Test-Path -LiteralPath $key)){throw "Driver registry key not found: $key"}
    $bk=Join-Path $Backup (Split-Path -Leaf $pkg)
    $datBackup=Join-Path $bk 'amdgcf.dat.original'
    $regBackup=Join-Path $Backup 'driverkey-before.reg'
    $stateFile=Join-Path $Backup 'added-values.txt'
    Say "Driver package: $pkg"
    $infs=@(Get-ChildItem -LiteralPath $pkg -File -ErrorAction Stop|Where-Object{$_.Name -match '^u\d+\.inf$'})
    if($infs.Count -ne 1){throw "Expected exactly one uNNNNNNN.inf in $pkg"}
    $infText=$Latin1.GetString([IO.File]::ReadAllBytes($infs[0].FullName))
    $m=[regex]::Match($infText,'(?m)^;-+\d+-(\d+\.\d+\.\d+\.\d+-[0-9A-Za-z]+-[0-9A-Za-z]+-AMD-Software-[A-Za-z-]+)\s*$')
    if(-not $m.Success){throw 'Could not read the release string from the installed AMD INF header.'}
    $release=$m.Groups[1].Value
    Say "Release: $release"
    New-Item -ItemType Directory -Path $bk -Force|Out-Null
    if(-not(Test-Path -LiteralPath $regBackup)){& reg.exe export ('HKLM\SYSTEM\CurrentControlSet\Control\Class\'+$b.Drv) $regBackup /y | Out-Null}
    [byte[]]$orig=[IO.File]::ReadAllBytes($dat)
    $rows=[Amd2692DatClosure]::Parse($orig)
    if($Device -eq 'Auto'){
        $dm=[regex]::Match($Id,'(?i)VEN_1002&DEV_([0-9A-F]{4})');$rm=[regex]::Match($Id,'(?i)&REV_([0-9A-F]{2})')
        if(-not $dm.Success -or -not $rm.Success){throw "Cannot read DEV/REV from the GPU id: $Id"}
        $d1=[Convert]::ToInt32($dm.Groups[1].Value,16);$r1=[Convert]::ToInt32($rm.Groups[1].Value,16);$d2=-1;$r2=-1
    }else{$d1=0x150E;$r1=0xC5;$d2=0x15C8;$r2=0xC9}
    $has1=[Amd2692DatClosure]::Contains($rows,$d1,$r1)
    $has2=($d2 -lt 0) -or [Amd2692DatClosure]::Contains($rows,$d2,$r2)
    $addCount=$(if($d2 -lt 0){1}else{2})
    if($has1 -and $has2){
        Say '[SKIP] amdgcf.dat already contains the records for this device.'
    }elseif((-not $has1 -and -not $has2) -or ($d2 -lt 0 -and -not $has1)){
        [void][Amd2692DatClosure]::VerifyOfficialHeader($orig,$release)
        [byte[]]$new=[Amd2692DatClosure]::Build($rows,$d1,$r1,$d2,$r2,$release)
        $rows2=[Amd2692DatClosure]::Parse($new)
        [void][Amd2692DatClosure]::VerifyOfficialHeader($new,$release)
        if($rows2.Count -ne ($rows.Count+$addCount)){throw 'Patched DAT self-check failed (record count).'}
        if(-not(Test-Path -LiteralPath $datBackup)){[IO.File]::WriteAllBytes($datBackup,$orig)}
        & takeown.exe /f $dat | Out-Null; & icacls.exe $dat /grant $SidAdmins | Out-Null
        [IO.File]::WriteAllBytes($dat,$new)
        $back=[IO.File]::ReadAllBytes($dat)
        if($back.Length -ne $new.Length){throw 'DAT replacement failed (length).'}
        for($i=0;$i -lt $new.Length;$i++){if($back[$i] -ne $new[$i]){throw 'DAT replacement failed (content).'}}
        & icacls.exe $dat /setowner $SidTrustedInstaller /c 2>$null | Out-Null
        Say ("[OK] amdgcf.dat patched ({0} -> {1} records, header recomputed, original backed up)." -f $rows.Count,$rows2.Count) 'Green'
    }else{
        throw 'The installed DAT contains only one of the two Go 2 records. Manual review needed; nothing was changed.'
    }
    $list=$null
    if($Device -eq 'Go2'){$list=$Settings}
    elseif($Id -match '(?i)SUBSYS_381217AA'){$list=$Go1Settings;Say 'Legion Go (SUBSYS 3812) detected: applying Lenovo display values (resolution list).' 'Cyan'}
    if($null -eq $list){Say '[SKIP] No extra registry settings are known for this device.' 'Yellow';return}
    $added=New-Object System.Collections.Generic.List[string]
    foreach($s in $list){
        $sub=[string]$s[0];$name=[string]$s[1];$kind=[string]$s[2];$val=$s[3]
        $k=$key;if($sub -ne ''){$k=$key+'\'+$sub;if(-not(Test-Path -LiteralPath $k)){New-Item -Path $k -Force|Out-Null}}
        $exists=$null -ne (Get-ItemProperty -LiteralPath $k -Name $name -ErrorAction SilentlyContinue)
        if(-not $exists){[void]$added.Add($sub+'|'+$name)}
        New-ItemProperty -LiteralPath $k -Name $name -PropertyType $kind -Value $val -Force|Out-Null
    }
    if($added.Count -gt 0){
        $prev=@();if(Test-Path -LiteralPath $stateFile){$prev=@(Get-Content -LiteralPath $stateFile)}
        [IO.File]::WriteAllLines($stateFile,[string[]]@($prev+$added.ToArray()|Select-Object -Unique))
    }
    Say ("[OK] {0} registry values written ({1} new)." -f $list.Count,$added.Count) 'Green'
}
function Undo-Go2Fixes([string]$Id){
    $b=Get-Bound $Id
    if($null -eq $b -or $b.Image -notmatch '\\u\d+\.inf_amd64_'){throw 'No bound AMD driver package found to revert.'}
    $build=Split-Path -Parent $b.Image;$pkg=Split-Path -Parent $build
    $dat=Join-Path $build 'amdgcf.dat';$key='HKLM:\SYSTEM\CurrentControlSet\Control\Class\'+$b.Drv
    $datBackup=Join-Path (Join-Path $Backup (Split-Path -Leaf $pkg)) 'amdgcf.dat.original'
    $regBackup=Join-Path $Backup 'driverkey-before.reg';$stateFile=Join-Path $Backup 'added-values.txt'
    if(Test-Path -LiteralPath $datBackup){
        & takeown.exe /f $dat | Out-Null; & icacls.exe $dat /grant $SidAdmins | Out-Null
        [IO.File]::WriteAllBytes($dat,[IO.File]::ReadAllBytes($datBackup));Say '[OK] amdgcf.dat restored.' 'Green'
        & icacls.exe $dat /setowner $SidTrustedInstaller /c 2>$null | Out-Null
    }else{Say '[SKIP] No DAT backup for this driver package.'}
    if(Test-Path -LiteralPath $stateFile){
        foreach($line in Get-Content -LiteralPath $stateFile){
            $p=$line.Split('|');$k=$key;if($p[0] -ne ''){$k=$key+'\'+$p[0]}
            Remove-ItemProperty -LiteralPath $k -Name $p[1] -ErrorAction SilentlyContinue
        }
        Say '[OK] Added registry values removed.' 'Green'
    }
    if(Test-Path -LiteralPath $regBackup){& reg.exe import $regBackup | Out-Null;Say '[OK] Driver key backup re-imported.' 'Green'}
    Say 'Reverted. Restart Windows.' 'Green'
}

function Ensure-SevenZip{
    $z=Find-SevenZip
    if(-not $z){
        $wg=Get-Command winget.exe -ErrorAction SilentlyContinue
        if($wg){Say 'Installing 7-Zip with winget...' 'Cyan';& winget.exe install -e --id 7zip.7zip --silent --accept-package-agreements --accept-source-agreements | Out-Null;$z=Find-SevenZip}
    }
    if(-not $z){throw 'Needs 7-Zip. Install it from 7-zip.org (or pass -SevenZipPath), or extract the installer yourself and use -ExtractedFolder.'}
    return $z
}
function Test-AmdSig([string]$Path){
    if(-not(Test-Path -LiteralPath $Path -PathType Leaf)){return $false}
    $s=Get-AuthenticodeSignature -LiteralPath $Path
    return ([string]$s.Status -eq 'Valid' -and $null -ne $s.SignerCertificate -and [string]$s.SignerCertificate.Subject -match 'Advanced Micro Devices')
}
function Resolve-Source{
    $inst=$Installer
    if($inst -eq '' -and $ExtractedFolder -eq ''){
        $dl=Join-Path $env:USERPROFILE 'Downloads'
        $cand=Get-ChildItem -LiteralPath $dl -Filter 'whql-amd-software-adrenalin-edition-*.exe' -File -ErrorAction SilentlyContinue|Sort-Object LastWriteTime -Descending|Select-Object -First 1
        if(-not $cand){throw 'Pass -Installer <AMD installer .exe> or -ExtractedFolder <folder with uNNNNNNN.inf>.'}
        $inst=$cand.FullName;Say "Using newest installer in Downloads: $inst" 'Yellow'
    }
    if($inst -ne ''){
        if(-not(Test-Path -LiteralPath $inst -PathType Leaf)){throw "Installer not found: $inst"}
        if(-not(Test-AmdSig $inst)){throw 'Installer is not validly signed by AMD.'}
        Say '[PASS] Installer is validly AMD-signed.' 'Green'
        $seven=Ensure-SevenZip
        $script:tempExtract=Join-Path ([IO.Path]::GetTempPath()) ('LegionGo2-'+[guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Path $script:tempExtract -Force|Out-Null
        Say 'Extracting installer (a few minutes)...' 'Cyan'
        & $seven 'x' '-y' ('-o'+$script:tempExtract) '--' $inst | Out-Null
        if($LASTEXITCODE -gt 1){throw "7-Zip extraction failed (exit $LASTEXITCODE)."}
        return (Find-WtRoot $script:tempExtract)
    }
    return (Find-WtRoot $ExtractedFolder)
}
function Get-MsiPropertyMap([string]$Path){
    $wi=$null;$db=$null;$view=$null;$rec=$null;$map=@{}
    try{
        $wi=New-Object -ComObject WindowsInstaller.Installer
        $db=$wi.OpenDatabase($Path,0)
        $view=$db.OpenView('SELECT `Property`,`Value` FROM `Property`')
        [void]$view.Execute()
        while($true){
            $rec=$view.Fetch();if($null -eq $rec){break}
            $map[[string]$rec.StringData(1)]=[string]$rec.StringData(2)
            try{[void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($rec)}catch{};$rec=$null
        }
    }finally{
        foreach($o in @($rec,$view,$db,$wi)){if($null -ne $o){try{[void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($o)}catch{}}}
    }
    return $map
}
function Get-MsiState([string]$Code){
    $wi=$null
    try{$wi=New-Object -ComObject WindowsInstaller.Installer;return [int]$wi.ProductState($Code)}catch{return -1}
    finally{if($null -ne $wi){try{[void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($wi)}catch{}}}
}
function Get-MsiVersion([string]$Code){
    if((Get-MsiState $Code) -ne 5){return ''}
    $wi=$null
    try{$wi=New-Object -ComObject WindowsInstaller.Installer;return [string]$wi.ProductInfo($Code,'VersionString')}catch{return ''}
    finally{if($null -ne $wi){try{[void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($wi)}catch{}}}
}
function Get-UninstallProducts{
    $rows=@()
    foreach($root in @('HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall','HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall')){
        if(-not(Test-Path -LiteralPath $root)){continue}
        foreach($k in @(Get-ChildItem -LiteralPath $root -ErrorAction SilentlyContinue)){
            $code=[string]$k.PSChildName
            if($code -notmatch '^\{[0-9A-Fa-f-]{36}\}$'){continue}
            $item=Get-ItemProperty -LiteralPath $k.PSPath -ErrorAction SilentlyContinue
            if($null -eq $item){continue}
            $dn=$item.PSObject.Properties['DisplayName']
            $rows+=[pscustomobject]@{ProductCode=$code;DisplayName=$(if($null -ne $dn){[string]$dn.Value}else{''})}
        }
    }
    return @($rows)
}
function Invoke-Msi([string[]]$MsiArgs,[string]$Name,[int[]]$Allowed){
    $log=Join-Path $Backup ('msi-'+$Name+'.log')
    $a=@($MsiArgs)+@('/L*v',('"'+$log+'"'))
    $p=Start-Process -FilePath "$env:WINDIR\System32\msiexec.exe" -ArgumentList $a -Wait -PassThru
    if($Allowed -notcontains [int]$p.ExitCode){throw "$Name failed: msiexec exit $($p.ExitCode). Log: $log"}
}
function Stop-AmdRuntime{
    foreach($tn in @('StartCN','StartDVR')){try{Stop-ScheduledTask -TaskName $tn -ErrorAction SilentlyContinue}catch{}}
    Stop-Process -Name 'RadeonSoftware','cncmd','AMDRSSrcExt','PresentMon-x64','AMDRSServ','amdow','RSServCmd' -Force -ErrorAction SilentlyContinue
    Start-Sleep -Seconds 2
}
function Install-AmdSoftware([string]$Wt){
    $bd=@(Get-ChildItem -LiteralPath $Wt -Directory|Where-Object{$_.Name -match '^B\d+$' -and (Test-Path -LiteralPath (Join-Path $_.FullName 'ccc2_install.exe') -PathType Leaf)})
    if($bd.Count -ne 1){throw 'ccc2_install.exe (the AMD Software payload) was not found in the source.'}
    $ccc2=Join-Path $bd[0].FullName 'ccc2_install.exe'
    if(-not(Test-AmdSig $ccc2)){throw 'ccc2_install.exe is not validly AMD-signed.'}
    $seven=Ensure-SevenZip
    $sw=Join-Path ([IO.Path]::GetTempPath()) ('LegionGo2-sw-'+[guid]::NewGuid().ToString('N'))
    try{
        New-Item -ItemType Directory -Path $sw -Force|Out-Null
        Say 'Extracting AMD Software payloads...' 'Cyan'
        & $seven 'x' '-y' ('-o'+$sw) '--' $ccc2 | Out-Null
        if($LASTEXITCODE -gt 1){throw "7-Zip extraction of ccc2_install.exe failed (exit $LASTEXITCODE)."}
        $items=@()
        foreach($d in @(@{Name='AMD-Settings';Kind='CN';Rel='CN\cnext\cnext64\ccc-next64.msi';Cim=$false},@{Name='AMD-DVR';Kind='DVR';Rel='CN\amddvr\amddvr64\amddvr64.msi';Cim=$true})){
            $p=Join-Path $sw $d.Rel
            if(-not(Test-Path -LiteralPath $p -PathType Leaf)){throw "Expected payload not found: $($d.Rel). AMD may have changed the layout; install AMD Software manually."}
            if(-not(Test-AmdSig $p)){throw "$($d.Name) MSI is not validly AMD-signed."}
            $props=Get-MsiPropertyMap $p
            $items+=[pscustomobject]@{Name=$d.Name;Kind=$d.Kind;Path=$p;Cim=$d.Cim;Code=[string]$props['ProductCode'];Ver=[string]$props['ProductVersion']}
        }
        $todo=@()
        foreach($i in $items){
            if((Get-MsiState $i.Code) -eq 5 -and (Get-MsiVersion $i.Code) -eq $i.Ver){Say "[SKIP] $($i.Name) $($i.Ver) is already installed."}else{$todo+=$i}
        }
        if($todo.Count -eq 0){return}
        Say 'Stopping AMD Software processes and removing superseded AMD Settings/DVR products...' 'Cyan'
        Stop-AmdRuntime
        foreach($i in $items){
            $pat=$(if($i.Kind -eq 'CN'){'(?i)^AMD Settings$|^AMD Software'}else{'(?i)^AMD DVR'})
            foreach($old in @(Get-UninstallProducts|Where-Object{$_.DisplayName -match $pat -and $_.ProductCode -ne $i.Code})){
                Say "  removing $($old.DisplayName) $($old.ProductCode)"
                Invoke-Msi @('/x',$old.ProductCode,'/qn','/norestart','REBOOT=ReallySuppress') ('remove-'+($old.ProductCode -replace '[{}]','')) @(0,1605,1614,1641,3010)
            }
        }
        try{
            foreach($ap in @(Get-AppxPackage -AllUsers -Name 'AdvancedMicroDevicesInc-2.AMDRadeonSoftware' -ErrorAction SilentlyContinue)){
                Say "  removing legacy Store app $($ap.PackageFullName)"
                try{Remove-AppxPackage -Package $ap.PackageFullName -AllUsers -ErrorAction Stop}catch{Remove-AppxPackage -Package $ap.PackageFullName -ErrorAction Stop}
            }
        }catch{Say ('[WARN] Could not remove the legacy Store app: '+$_.Exception.Message) 'Yellow'}
        foreach($i in $todo){
            if((Get-MsiState $i.Code) -eq 5){
                Say "  $($i.Name) is registered but not the exact target; full uninstall first."
                Invoke-Msi @('/x',$i.Code,'/qn','/norestart','REBOOT=ReallySuppress') ('remove-target-'+$i.Name) @(0,1605,1614,1641,3010)
            }
            Say "Installing $($i.Name) $($i.Ver)..." 'Cyan'
            $a=@('/i',('"'+$i.Path+'"'))
            if($i.Cim){$a+='LAUNCHED_FROM_CIM=1'}
            $a+=@('/qn','/norestart','REBOOT=ReallySuppress')
            Invoke-Msi $a ('install-'+$i.Name) @(0,1641,3010)
            if((Get-MsiState $i.Code) -ne 5 -or (Get-MsiVersion $i.Code) -ne $i.Ver){throw "$($i.Name) is not installed at version $($i.Ver) after install."}
            Say "[OK] $($i.Name) $($i.Ver) installed." 'Green'
        }
    }finally{
        if(Test-Path -LiteralPath $sw){Remove-Item -LiteralPath $sw -Recurse -Force -ErrorAction SilentlyContinue}
    }
}

$tempExtract=''
New-Item -ItemType Directory -Path $Backup -Force|Out-Null
try{Start-Transcript -Path (Join-Path $Backup 'last-run.log') -Force|Out-Null}catch{}
try{
    if(-not('Amd2692DatClosure' -as [type])){Add-Type -TypeDefinition $datSource -Language CSharp}
    if(-not('Go2Bind' -as [type])){Add-Type -TypeDefinition $bindSource -Language CSharp}
    $id=Get-Go2Gpu
    Say "GPU: $id" 'Cyan'
    if($Revert){Undo-Go2Fixes $id;return}
    $wantSoftware=(-not $NoSoftware)
    $wt=''
    if((-not $SkipBind) -or $SoftwareOnly -or ($wantSoftware -and ($Installer -ne '' -or $ExtractedFolder -ne ''))){$wt=Resolve-Source}
    if((-not $SkipBind) -and (-not $SoftwareOnly)){
        $infFile=@(Get-ChildItem -LiteralPath $wt -File|Where-Object{$_.Name -match '^u\d+\.inf$'})[0]
        if(-not(Test-Path -LiteralPath (Join-Path $wt ([IO.Path]::GetFileNameWithoutExtension($infFile.Name)+'.cat')) -PathType Leaf)){throw 'The official catalog (.cat) is missing next to the INF.'}
        Say "Official INF: $($infFile.FullName)"
        $already=$false
        $bound=Get-Bound $id
        if($null -ne $bound -and $bound.Image -match '\\u\d+\.inf_amd64_'){
            $boundPkg=Split-Path -Parent (Split-Path -Parent $bound.Image)
            $boundInf=Join-Path $boundPkg $infFile.Name
            if((Test-Path -LiteralPath $boundInf -PathType Leaf) -and ((Sha $boundInf) -eq (Sha $infFile.FullName))){$already=$true}
        }
        if($ForceReinstall){$already=$false}
        if($already){
            Say '[SKIP] This exact official driver is already installed on the GPU.'
        }else{
            if($Device -eq 'Auto'){$entry=Pick-GenericEntry $infFile.FullName $id}else{$entry=Pick-StrixEntry $infFile.FullName}
            Remove-StalePackages $infFile.Name
            Say 'Staging the official driver package in the Windows driver store (pnputil)...' 'Cyan'
            $oem=Stage-DriverPackage $infFile.FullName
            Say "Staged as $oem" 'Gray'
            Say "Installing driver entry '$($entry.Description)' ($($entry.HardwareId)) on the GPU (like Have Disk)..." 'Cyan'
            $r=[Go2Bind]::Bind($oem,$id,$entry.Description,$entry.HardwareId)
            Say "[OK] Driver $r. (Code 43 right now is expected until the patch is applied and you restart.)" 'Green'
        }
    }
    if(-not $SoftwareOnly){Apply-Go2Fixes $id}
    if($wantSoftware){
        if($wt -ne ''){Install-AmdSoftware $wt}
        else{Say '[SKIP] AMD Software: no installer or folder was given (run again with -Installer ... -SoftwareOnly after the restart).' 'Yellow'}
    }
    Say 'Done. RESTART Windows to finish. Undo the driver patch any time with -Revert.' 'Yellow'
    if(-not $NoRestartPrompt){
        $a=Read-Host 'Restart Windows now? (Y/N)'
        if($a -match '^[Yy]'){Restart-Computer -Force}
    }
}catch{
    Write-Host ''
    Write-Host ('ERROR: '+$_.Exception.Message) -ForegroundColor Red
    if($_.Exception.Message -match 'Win32 0x'){
        Write-Host '--- setupapi.dev.log (last relevant lines) ---' -ForegroundColor Yellow
        try{Select-String -Path "$env:WINDIR\INF\setupapi.dev.log" -Pattern '!!!|E0000|failed|Error' -ErrorAction Stop|Select-Object -Last 15|ForEach-Object{$_.Line.Trim()}}catch{}
        Write-Host 'Fallback: install the driver by hand (Device Manager > Have Disk), then run this script with -SkipBind.' -ForegroundColor Yellow
    }
    Write-Host 'Nothing else was changed after this point. Log: C:\ProgramData\LegionGo2-ForceBind\last-run.log' -ForegroundColor Yellow
}finally{
    if($tempExtract -ne '' -and -not $KeepExtract -and (Test-Path -LiteralPath $tempExtract)){Remove-Item -LiteralPath $tempExtract -Recurse -Force -ErrorAction SilentlyContinue}
    try{Stop-Transcript|Out-Null}catch{}
}
