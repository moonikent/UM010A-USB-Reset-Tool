namespace UM010AUsbResetTool.Models;

public sealed class UsbDeviceInfo
{
    public int DiskNumber { get; set; } = -1;
    public string DriveLetter { get; set; } = string.Empty; // e.g. "D:"
    public string PhysicalDrivePath => DiskNumber >= 0 ? $@"\\.\PhysicalDrive{DiskNumber}" : string.Empty;
    public string VolumeDevicePath => !string.IsNullOrWhiteSpace(DriveLetter) ? $@"\\.\{DriveLetter.TrimEnd('\\')}" : string.Empty;

    public string Model { get; set; } = string.Empty;
    public string VolumeLabel { get; set; } = string.Empty;
    public string FileSystem { get; set; } = string.Empty;
    public ulong SizeBytes { get; set; }
    public string SerialNumber { get; set; } = string.Empty;
    public string PnpDeviceId { get; set; } = string.Empty;
    public string UsbVid { get; set; } = string.Empty;
    public string UsbPid { get; set; } = string.Empty;
    public string UsbLocation { get; set; } = string.Empty;
    public string FirmwareRevision { get; set; } = string.Empty;

    // Write-protect diagnostics across layers
    public bool? RegistryWriteProtect { get; set; }
    public bool? WindowsIoWritable { get; set; }
    public int WindowsIoErrorCode { get; set; }
    public bool? ScsiModeSenseWriteProtect { get; set; }
    public byte ScsiModeSenseByte2 { get; set; }

    // SCSI Inquiry
    public string ScsiVendor { get; set; } = string.Empty;
    public string ScsiProduct { get; set; } = string.Empty;
    public string ScsiRevision { get; set; } = string.Empty;

    // Alcor Micro Low-Level Hardware Info
    public bool IsAlcorController { get; set; }
    public bool AlcorFirmwareLoaded { get; set; }
    public ushort AlcorChipId { get; set; }
    public byte AlcorChipRev { get; set; }
    public string AlcorControllerName { get; set; } = string.Empty;
    public string AlcorFirmwareVersion { get; set; } = string.Empty;
    public string NandFlashIdHex { get; set; } = string.Empty;
    public string NandFlashVendor { get; set; } = string.Empty;
    public int? AlcorBadBlocks { get; set; }

    public string DiagnosticNotes { get; set; } = string.Empty;

    public bool IsHardwareFirmwareLocked => ScsiModeSenseWriteProtect == true;

    public bool IsRomBootMode =>
        UsbVid.Equals("058F", StringComparison.OrdinalIgnoreCase) &&
        (UsbPid.Equals("1234", StringComparison.OrdinalIgnoreCase) || (IsAlcorController && !AlcorFirmwareLoaded));

    public bool IsUM010ATarget =>
        UsbVid.Equals("058F", StringComparison.OrdinalIgnoreCase) &&
        (UsbPid.Equals("6387", StringComparison.OrdinalIgnoreCase) || UsbPid.Equals("1234", StringComparison.OrdinalIgnoreCase));

    public string DisplaySize
    {
        get
        {
            if (SizeBytes == 0) return "0 B";
            double gb = SizeBytes / (1024.0 * 1024.0 * 1024.0);
            return $"{gb:F2} GB ({SizeBytes:N0} bytes)";
        }
    }

    public string DisplaySummary
    {
        get
        {
            var letter = string.IsNullOrWhiteSpace(DriveLetter) ? "(Chưa gán ổ)" : $"{DriveLetter}\\";
            var label = string.IsNullOrWhiteSpace(VolumeLabel) ? "" : $" [{VolumeLabel}]";
            var vidpid = !string.IsNullOrWhiteSpace(UsbVid) ? $" (VID:{UsbVid} PID:{UsbPid})" : "";
            return $"{letter}{label} — Disk {DiskNumber} — {Model}{vidpid}";
        }
    }

    public string BuildDiagnosticReport()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("=== BÁO CÁO CHẨN ĐOÁN PHẦN CỨNG USB (UM010A / ALCOR) ===");
        sb.AppendLine($"Thời gian: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"Ổ đĩa: {(string.IsNullOrWhiteSpace(DriveLetter) ? "(Chưa gán)" : DriveLetter + "\\")} | PhysicalDisk: {PhysicalDrivePath}");
        sb.AppendLine($"Tên thiết bị: {Model}");
        sb.AppendLine($"Nhãn / Định dạng: {VolumeLabel} ({FileSystem}) | Dung lượng: {DisplaySize}");
        sb.AppendLine($"USB VID / PID: {UsbVid} / {UsbPid}");
        sb.AppendLine($"Serial Number: {SerialNumber}");
        sb.AppendLine($"Vị trí cổng USB: {UsbLocation}");
        sb.AppendLine($"SCSI Inquiry: {ScsiVendor} | {ScsiProduct} | Rev {ScsiRevision}");
        sb.AppendLine();
        sb.AppendLine("--- TRẠNG THÁI CHỐNG GHI (WRITE-PROTECT) ---");
        sb.AppendLine($"1. Registry StorageDevicePolicies: {(RegistryWriteProtect == true ? "BẬT (Locked)" : "TẮT / Không tồn tại (OK)")}");
        sb.AppendLine($"2. Windows IOCTL_DISK_IS_WRITABLE: {(WindowsIoWritable == true ? "Ghi được (Writable)" : $"BỊ KHÓA (Win32 Error {WindowsIoErrorCode})")}");
        sb.AppendLine($"3. SCSI MODE SENSE(6) WP Bit: {(ScsiModeSenseWriteProtect == true ? $"WP=1 (KHÓA CỨNG FIRMWARE! Byte2=0x{ScsiModeSenseByte2:X2})" : ScsiModeSenseWriteProtect == false ? $"WP=0 (Đã mở khóa, Byte2=0x{ScsiModeSenseByte2:X2})" : "Không đọc được")}");
        sb.AppendLine();
        sb.AppendLine("--- THÔNG SỐ CHIP ĐIỀU KHIỂN & BỘ NHỚ NAND ---");
        if (IsAlcorController)
        {
            sb.AppendLine($"Chip điều khiển: {AlcorControllerName}");
            sb.AppendLine($"Mã Chip / Rev: 0x{AlcorChipId:X4} / 0x{AlcorChipRev:X2}");
            sb.AppendLine($"Trạng thái Firmware: {(AlcorFirmwareLoaded ? $"Đã nạp ({AlcorFirmwareVersion})" : $"Chưa nạp / ROM Boot Mode ({AlcorFirmwareVersion})")}");
            sb.AppendLine($"NAND Flash ID: {NandFlashIdHex} ({NandFlashVendor})");
            if (AlcorBadBlocks.HasValue)
                sb.AppendLine($"Bad Blocks (báo cáo chip): {AlcorBadBlocks.Value}");
            sb.AppendLine("Công cụ nạp lại khuyến nghị: ALCOR U2 MP (v18.11.22 / v20.09.16 / v21.12.02)");
        }
        else
        {
            sb.AppendLine("Không phát hiện phản hồi Alcor Micro SCSI hoặc thiếu quyền truy cập.");
        }

        if (!string.IsNullOrWhiteSpace(DiagnosticNotes))
        {
            sb.AppendLine();
            sb.AppendLine("--- GHI CHÚ ---");
            sb.AppendLine(DiagnosticNotes);
        }

        return sb.ToString();
    }
}
