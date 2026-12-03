using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using UM010AUsbResetTool.Models;

namespace UM010AUsbResetTool.Services;

public static class UsbDiscoveryService
{
    private static readonly Regex VidPidRegex = new(
        @"VID_([0-9A-Fa-f]{4})&PID_([0-9A-Fa-f]{4})",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern uint CM_Locate_DevNodeW(out uint pdnDevInst, string pDeviceID, uint ulFlags);

    [DllImport("cfgmgr32.dll")]
    private static extern uint CM_Get_Parent(out uint pdnDevInst, uint dnDevInst, uint ulFlags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern uint CM_Get_Device_IDW(uint dnDevInst, char[] Buffer, uint BufferLen, uint ulFlags);

    private static string? GetParentUsbInstanceId(string pnpDeviceId)
    {
        if (string.IsNullOrWhiteSpace(pnpDeviceId)) return null;
        try
        {
            if (CM_Locate_DevNodeW(out uint devInst, pnpDeviceId, 0) != 0)
                return null;

            // Walk up parent nodes (USBSTOR -> USB\VID_xxxx&PID_xxxx)
            for (int depth = 0; depth < 3; depth++)
            {
                if (CM_Get_Parent(out uint parentInst, devInst, 0) != 0)
                    break;

                char[] buf = new char[512];
                if (CM_Get_Device_IDW(parentInst, buf, (uint)buf.Length, 0) == 0)
                {
                    int nul = Array.IndexOf(buf, '\0');
                    string parentId = nul >= 0 ? new string(buf, 0, nul) : new string(buf);
                    if (VidPidRegex.IsMatch(parentId))
                        return parentId;
                }
                devInst = parentInst;
            }
        }
        catch { }
        return null;
    }

    public static bool? ReadRegistryWriteProtect()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\StorageDevicePolicies", false);
            if (key == null) return false;
            var val = key.GetValue("WriteProtect");
            if (val is int intVal) return intVal != 0;
            return false;
        }
        catch
        {
            return null;
        }
    }

    public static List<UsbDeviceInfo> ScanUsbDrives()
    {
        var list = new List<UsbDeviceInfo>();
        bool? regWp = ReadRegistryWriteProtect();

        // Map serial -> (VID, PID, Location) from Win32_PnPEntity USB devices
        var usbPnpMap = LoadUsbMassStoragePnpMap();

        // Map DiskNumber -> DriveInfo via IOCTL_STORAGE_GET_DEVICE_NUMBER (fast & 100% reliable)
        var diskToDriveMap = new Dictionary<int, DriveInfo>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType != DriveType.Removable && drive.DriveType != DriveType.Fixed)
                    continue;
                string letter = drive.Name.TrimEnd('\\');
                int? dNum = AlcorScsiProbe.GetDiskNumberForDriveLetter(letter);
                if (dNum.HasValue && !diskToDriveMap.ContainsKey(dNum.Value))
                    diskToDriveMap[dNum.Value] = drive;
            }
            catch
            {
                // Ignore unready drives
            }
        }

        using var diskSearcher = new ManagementObjectSearcher(
            "SELECT Index, DeviceID, Model, Size, SerialNumber, PNPDeviceID, InterfaceType, FirmwareRevision FROM Win32_DiskDrive WHERE InterfaceType='USB'");

        foreach (ManagementObject disk in diskSearcher.Get())
        {
            var info = new UsbDeviceInfo
            {
                DiskNumber = Convert.ToInt32(disk["Index"]),
                Model = disk["Model"]?.ToString()?.Trim() ?? "USB Flash Drive",
                SizeBytes = disk["Size"] != null ? Convert.ToUInt64(disk["Size"]) : 0,
                SerialNumber = disk["SerialNumber"]?.ToString()?.Trim() ?? string.Empty,
                PnpDeviceId = disk["PNPDeviceID"]?.ToString()?.Trim() ?? string.Empty,
                FirmwareRevision = disk["FirmwareRevision"]?.ToString()?.Trim() ?? string.Empty,
                RegistryWriteProtect = regWp
            };

            // Primary: walk PnP parent chain (works for both PID_6387 and ROM Boot Mode PID_1234)
            string? parentUsbId = GetParentUsbInstanceId(info.PnpDeviceId);
            if (!string.IsNullOrWhiteSpace(parentUsbId))
            {
                var m = VidPidRegex.Match(parentUsbId);
                if (m.Success)
                {
                    info.UsbVid = m.Groups[1].Value.ToUpperInvariant();
                    info.UsbPid = m.Groups[2].Value.ToUpperInvariant();
                    info.UsbLocation = ReadLocationFromRegistry(parentUsbId);
                }
            }

            // Fallback: Match VID / PID via serial number against USB Mass Storage PnP entries
            if (string.IsNullOrWhiteSpace(info.UsbVid) &&
                !string.IsNullOrWhiteSpace(info.SerialNumber) &&
                usbPnpMap.TryGetValue(info.SerialNumber.ToUpperInvariant(), out var pnpMatch))
            {
                info.UsbVid = pnpMatch.Vid;
                info.UsbPid = pnpMatch.Pid;
                info.UsbLocation = pnpMatch.Location;
            }
            else if (string.IsNullOrWhiteSpace(info.UsbVid))
            {
                string? extractedSerial = ExtractSerialFromUsbStor(info.PnpDeviceId);
                if (!string.IsNullOrWhiteSpace(extractedSerial) &&
                    usbPnpMap.TryGetValue(extractedSerial.ToUpperInvariant(), out var match2))
                {
                    info.UsbVid = match2.Vid;
                    info.UsbPid = match2.Pid;
                    info.UsbLocation = match2.Location;
                    if (string.IsNullOrWhiteSpace(info.SerialNumber))
                        info.SerialNumber = extractedSerial;
                }
            }

            // Resolve logical drive letter (e.g., D:) via IOCTL_STORAGE_GET_DEVICE_NUMBER
            if (diskToDriveMap.TryGetValue(info.DiskNumber, out var matchedDrive))
            {
                info.DriveLetter = matchedDrive.Name.TrimEnd('\\');
                try
                {
                    if (matchedDrive.IsReady)
                    {
                        info.VolumeLabel = matchedDrive.VolumeLabel;
                        info.FileSystem = matchedDrive.DriveFormat;
                    }
                }
                catch { }
            }

            // Deep hardware + Alcor SCSI diagnostics
            AlcorScsiProbe.ProbeDevice(info);

            list.Add(info);
        }

        // Prioritize D: or VID 058F / PID 6387 or PID 1234 first
        return list
            .OrderByDescending(d => d.DriveLetter.Equals("D:", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(d => d.IsUM010ATarget)
            .ThenBy(d => d.DiskNumber)
            .ToList();
    }

    private static Dictionary<string, (string Vid, string Pid, string Location)> LoadUsbMassStoragePnpMap()
    {
        var map = new Dictionary<string, (string, string, string)>();
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT PNPDeviceID, Name FROM Win32_PnPEntity WHERE PNPDeviceID LIKE 'USB\\\\VID_%'");
            foreach (ManagementObject item in searcher.Get())
            {
                string pnp = item["PNPDeviceID"]?.ToString() ?? string.Empty;
                var m = VidPidRegex.Match(pnp);
                if (!m.Success) continue;

                string[] parts = pnp.Split('\\');
                if (parts.Length < 3) continue;

                string serial = parts[2].ToUpperInvariant();
                string vid = m.Groups[1].Value.ToUpperInvariant();
                string pid = m.Groups[2].Value.ToUpperInvariant();
                string location = ReadLocationFromRegistry(pnp);
                map[serial] = (vid, pid, location);
            }
        }
        catch
        {
            // Best-effort PnP enrichment
        }
        return map;
    }

    private static string ReadLocationFromRegistry(string pnpDeviceId)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Enum\{pnpDeviceId}", false);
            return key?.GetValue("LocationInformation")?.ToString() ?? "USB Port";
        }
        catch
        {
            return "USB Port";
        }
    }

    private static string? ExtractSerialFromUsbStor(string pnpDeviceId)
    {
        var parts = pnpDeviceId.Split('\\');
        if (parts.Length < 3) return null;
        string last = parts[2];
        int amp = last.IndexOf('&');
        return amp > 0 ? last[..amp] : last;
    }
}
