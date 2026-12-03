using System.Diagnostics;
using System.Management;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;
using UM010AUsbResetTool.Models;

namespace UM010AUsbResetTool.Services;

public sealed record OperationResult(bool Success, bool BlockedByHardwareWp, string Summary);

public static class UsbUnlockAndFormatService
{
    public static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    public static bool RestartAsAdministrator()
    {
        try
        {
            string? exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath)) return false;

            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                UseShellExecute = true,
                Verb = "runas"
            };
            Process.Start(psi);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool ClearWindowsRegistryWriteProtect(Action<string> log)
    {
        try
        {
            const string subKeyPath = @"SYSTEM\CurrentControlSet\Control\StorageDevicePolicies";
            using var key = Registry.LocalMachine.CreateSubKey(subKeyPath, writable: true);
            key.SetValue("WriteProtect", 0, RegistryValueKind.DWord);
            log("[OK] Đã đặt Registry HKLM\\...\\StorageDevicePolicies\\WriteProtect = 0.");
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            log("[LỖI] Không đủ quyền ghi Registry. Vui lòng chạy phần mềm với quyền Administrator.");
            return false;
        }
        catch (Exception ex)
        {
            log($"[CẢNH BÁO] Lỗi khi cập nhật Registry: {ex.Message}");
            return false;
        }
    }

    public static bool VerifyDiskIsSafeUsb(int diskNumber, Action<string> log)
    {
        if (diskNumber < 0)
        {
            log("[AN TOÀN] Số ổ đĩa vật lý không hợp lệ.");
            return false;
        }

        try
        {
            using var searcher = new ManagementObjectSearcher(
                $"SELECT Index, InterfaceType, Model FROM Win32_DiskDrive WHERE Index={diskNumber}");
            foreach (ManagementObject disk in searcher.Get())
            {
                string iface = disk["InterfaceType"]?.ToString() ?? string.Empty;
                string model = disk["Model"]?.ToString() ?? string.Empty;
                if (!iface.Equals("USB", StringComparison.OrdinalIgnoreCase))
                {
                    log($"[AN TOÀN] CHẶN THAO TÁC! Disk {diskNumber} ({model}) không phải ổ USB (Interface={iface}).");
                    return false;
                }

                // Ensure C: is never on this disk (via IOCTL_STORAGE_GET_DEVICE_NUMBER)
                int? sysDisk = AlcorScsiProbe.GetDiskNumberForDriveLetter("C:");
                if (sysDisk.HasValue && sysDisk.Value == diskNumber)
                {
                    log("[AN TOÀN] CHẶN THAO TÁC! Ổ đĩa này chứa phân vùng hệ thống C:.");
                    return false;
                }

                return true;
            }
        }
        catch (Exception ex)
        {
            log($"[AN TOÀN] Không thể xác minh Disk {diskNumber}: {ex.Message}");
            return false;
        }

        log($"[AN TOÀN] Không tìm thấy Disk {diskNumber} trong hệ thống.");
        return false;
    }

    public static async Task<OperationResult> UnlockAndFormatAsync(
        UsbDeviceInfo device,
        string fileSystem,
        string volumeLabel,
        bool quickFormat,
        string? assignLetter,
        Action<string> log)
    {
        if (!IsAdministrator())
        {
            return new OperationResult(
                false,
                false,
                "Cần quyền Administrator để gỡ khóa và format USB. Hãy nhấn nút 'Chạy quyền Admin'.");
        }

        if (!VerifyDiskIsSafeUsb(device.DiskNumber, log))
        {
            return new OperationResult(
                false,
                false,
                "Thao tác bị chặn bởi lớp bảo vệ an toàn (ổ đích không phải USB hợp lệ).");
        }

        log($"=== BẮT ĐẦU GỠ WRITE-PROTECT & FORMAT DISK {device.DiskNumber} ({device.DriveLetter}) ===");

        // Step 1: Registry
        ClearWindowsRegistryWriteProtect(log);

        // Step 2: Re-check SCSI WP before running diskpart
        AlcorScsiProbe.ProbeDevice(device);
        if (device.ScsiModeSenseWriteProtect == true)
        {
            log($"[CẢNH BÁO PHẦN CỨNG] Chip {device.AlcorControllerName} đang bật cờ SCSI MODE SENSE WP=1 (0x{device.ScsiModeSenseByte2:X2}).");
            log("[THÔNG TIN] Đang thử gửi lệnh DiskPart clear readonly + clean để xác nhận mức độ khóa...");
        }

        // Sanitize label
        string safeLabel = SanitizeVolumeLabel(volumeLabel, fileSystem);
        string safeFs = fileSystem.ToUpperInvariant() switch
        {
            "FAT32" => "fat32",
            "EXFAT" => "exfat",
            "NTFS" => "ntfs",
            _ => "fat32"
        };

        string letterChar = string.Empty;
        if (!string.IsNullOrWhiteSpace(assignLetter))
        {
            char c = char.ToUpperInvariant(assignLetter.Trim()[0]);
            if (c >= 'D' && c <= 'Z')
                letterChar = c.ToString();
        }

        var script = new StringBuilder();
        script.AppendLine($"select disk {device.DiskNumber}");
        script.AppendLine("attributes disk clear readonly");
        script.AppendLine("online disk noerr");
        script.AppendLine("clean");
        script.AppendLine("convert mbr");
        script.AppendLine("create partition primary");
        script.AppendLine("select partition 1");
        script.AppendLine("attributes volume clear readonly noerr");
        script.AppendLine($"format fs={safeFs} label=\"{safeLabel}\"{(quickFormat ? " quick" : "")}");
        if (!string.IsNullOrEmpty(letterChar))
            script.AppendLine($"assign letter={letterChar}");
        else
            script.AppendLine("assign");
        script.AppendLine("exit");

        string tempScript = Path.Combine(Path.GetTempPath(), $"um010a_diskpart_{Guid.NewGuid():N}.txt");
        try
        {
            await File.WriteAllTextAsync(tempScript, script.ToString(), Encoding.ASCII);
            log("[DISKPART] Đang thực thi kịch bản xóa khóa & định dạng...");

            var (exitCode, output) = await RunProcessCaptureAsync("diskpart.exe", $"/s \"{tempScript}\"", log);

            bool hardwareWpDetected =
                output.Contains("write protected", StringComparison.OrdinalIgnoreCase) ||
                output.Contains("media is write protected", StringComparison.OrdinalIgnoreCase) ||
                output.Contains("Data error", StringComparison.OrdinalIgnoreCase) ||
                device.ScsiModeSenseWriteProtect == true;

            if (exitCode == 0 && !output.Contains("DiskPart has encountered an error", StringComparison.OrdinalIgnoreCase))
            {
                log("[THÀNH CÔNG] Đã gỡ khóa và định dạng lại USB thành công!");
                return new OperationResult(true, false, "Đã gỡ khóa và format USB thành công!");
            }

            if (hardwareWpDetected)
            {
                log("[KẾT LUẬN] Windows/DiskPart bị TỪ CHỐI vì chip Alcor AU6989SN-GTD đang khóa chống ghi ở tầng FIRMWARE (SCSI WP=1).");
                log("[HƯỚNG XỬ LÝ] Chuyển sang Tab '2. Nạp Firmware AlcorMP' để chạy ALCOR U2 MP flash lại firmware mở khóa!");
                return new OperationResult(
                    false,
                    true,
                    "Bị chặn bởi khóa cứng Firmware (SCSI WP=1) của chip Alcor Micro. Cần dùng Tab 'Nạp Firmware AlcorMP' để mở khóa chip.");
            }

            return new OperationResult(false, false, $"DiskPart kết thúc với mã lỗi {exitCode}. Xem chi tiết trong khung Nhật ký.");
        }
        finally
        {
            try { if (File.Exists(tempScript)) File.Delete(tempScript); } catch { }
        }
    }

    private static string SanitizeVolumeLabel(string label, string fs)
    {
        string cleaned = new string((label ?? "UM010A_USB")
            .Where(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == ' ')
            .ToArray()).Trim();

        if (string.IsNullOrEmpty(cleaned)) cleaned = "UM010A_USB";
        int maxLen = fs.Equals("FAT32", StringComparison.OrdinalIgnoreCase) ? 11 : 32;
        return cleaned.Length > maxLen ? cleaned[..maxLen] : cleaned;
    }

    private static async Task<(int ExitCode, string Output)> RunProcessCaptureAsync(
        string fileName, string arguments, Action<string> log)
    {
        var sb = new StringBuilder();
        using var proc = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            }
        };

        proc.OutputDataReceived += (_, e) =>
        {
            if (e.Data != null)
            {
                sb.AppendLine(e.Data);
                if (!string.IsNullOrWhiteSpace(e.Data))
                    log("  > " + e.Data);
            }
        };
        proc.ErrorDataReceived += (_, e) =>
        {
            if (e.Data != null)
            {
                sb.AppendLine(e.Data);
                if (!string.IsNullOrWhiteSpace(e.Data))
                    log("  [ERR] " + e.Data);
            }
        };

        proc.Start();
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();
        await proc.WaitForExitAsync();

        return (proc.ExitCode, sb.ToString());
    }
}
