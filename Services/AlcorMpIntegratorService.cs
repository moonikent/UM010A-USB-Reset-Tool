using System.Diagnostics;
using System.Text;
using UM010AUsbResetTool.Models;

namespace UM010AUsbResetTool.Services;

public sealed record AlcorMpFolderInfo(
    string FolderPath,
    string? ExePath,
    string? IniPath,
    string Version,
    string SupportedChips,
    bool IsBundled,
    bool IsValid);

/// <summary>
/// Automatically discovers the bundled ALCOR U2 MP v21.12.02.00 package (6989SN-GTC/GTD/GTE/TA),
/// safely backs up & configures AlcorMP.ini to disable Write-Protect for VID:058F / PID:6387,
/// and launches AlcorMP.exe with Administrator privileges.
/// </summary>
public static class AlcorMpIntegratorService
{
    public const string UsbDevAlcorMpUrl = "https://www.usbdev.ru/files/alcor/alcormp/";

    public static AlcorMpFolderInfo? FindBundledPackage()
    {
        string baseDir = AppContext.BaseDirectory;
        string[] searchRoots = new[]
        {
            Path.Combine(baseDir, "AlcorMP"),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "AlcorMP")),
            baseDir
        };

        foreach (string root in searchRoots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(root)) continue;
            var info = InspectFolder(root, isBundled: true);
            if (info.IsValid)
                return info;
        }

        return null;
    }

    public static AlcorMpFolderInfo InspectFolder(string folderPath, bool isBundled = false)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
            return new AlcorMpFolderInfo(folderPath ?? string.Empty, null, null, string.Empty, string.Empty, isBundled, false);

        var exes = Directory.GetFiles(folderPath, "AlcorMP*.exe", SearchOption.AllDirectories)
            .OrderBy(p => p.Length)
            .ToList();

        string? exePath = exes.FirstOrDefault();
        string? iniPath = null;
        string version = string.Empty;
        string cusInfo = string.Empty;

        if (!string.IsNullOrWhiteSpace(exePath))
        {
            string exeDir = Path.GetDirectoryName(exePath) ?? folderPath;
            string candidateIni = Path.Combine(exeDir, "AlcorMP.ini");
            if (File.Exists(candidateIni))
            {
                iniPath = candidateIni;
            }
            else
            {
                iniPath = Directory.GetFiles(exeDir, "*.ini", SearchOption.TopDirectoryOnly)
                    .FirstOrDefault(f => Path.GetFileName(f).Contains("Alcor", StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(iniPath) && File.Exists(iniPath))
            {
                (version, cusInfo) = ReadIniMetadata(iniPath);
            }
        }

        return new AlcorMpFolderInfo(
            Path.GetDirectoryName(exePath) ?? folderPath,
            exePath,
            iniPath,
            version,
            cusInfo,
            isBundled,
            !string.IsNullOrWhiteSpace(exePath));
    }

    private static (string Version, string CusInfo) ReadIniMetadata(string iniPath)
    {
        string ver = string.Empty;
        string cus = string.Empty;
        try
        {
            bool inMain = false;
            foreach (string rawLine in File.ReadLines(iniPath, Encoding.Default))
            {
                string line = rawLine.Trim();
                if (line.StartsWith('[') && line.EndsWith(']'))
                {
                    inMain = line.Equals("[MAIN]", StringComparison.OrdinalIgnoreCase);
                    continue;
                }
                if (!inMain) continue;

                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line[..eq].Trim();
                string v = line[(eq + 1)..].Trim();

                if (k.Equals("Ver", StringComparison.OrdinalIgnoreCase)) ver = v;
                else if (k.Equals("CusInfo", StringComparison.OrdinalIgnoreCase)) cus = v;
            }
        }
        catch { }
        return (ver, cus);
    }

    public static void CleanPackageForVerifyCat(AlcorMpFolderInfo mpInfo, Action<string>? log = null)
    {
        if (string.IsNullOrWhiteSpace(mpInfo.FolderPath) || !Directory.Exists(mpInfo.FolderPath))
            return;

        try
        {
            // VerifyCat.exe checks BackMp.cat against every file not listed in CatSetting.ini ([UnHashFiles]).
            // Any *.bak file placed inside the AlcorMP directory triggers "The MPTool Package has been damaged!".
            foreach (string bakFile in Directory.GetFiles(mpInfo.FolderPath, "*.bak", SearchOption.AllDirectories))
            {
                File.Delete(bakFile);
                log?.Invoke($"[DỌN DẸP] Đã xóa file dư gây lỗi VerifyCat: {Path.GetFileName(bakFile)}");
            }

            string verifyErrLog = Path.Combine(mpInfo.FolderPath, "DRIVERS", "verifyerror.log");
            if (File.Exists(verifyErrLog))
            {
                File.Delete(verifyErrLog);
            }
        }
        catch (Exception ex)
        {
            log?.Invoke($"[CẢNH BÁO] Không thể dọn file dư trong thư mục AlcorMP: {ex.Message}");
        }
    }

    public static bool ApplyRecommendedIniConfig(
        AlcorMpFolderInfo mpInfo,
        UsbDeviceInfo? device,
        Action<string> log)
    {
        CleanPackageForVerifyCat(mpInfo, log);

        if (string.IsNullOrWhiteSpace(mpInfo.IniPath) || !File.Exists(mpInfo.IniPath))
        {
            log("[THÔNG TIN] Không tìm thấy file AlcorMP.ini — bạn có thể chỉnh trực tiếp trong mục Setup của AlcorMP.");
            return false;
        }

        try
        {
            // Store backup OUTSIDE AlcorMP folder so VerifyCat.exe never flags an extra file
            string backupDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "UM010A-USB-Reset-Tool",
                "Backups");
            Directory.CreateDirectory(backupDir);

            string backupPath = Path.Combine(backupDir, $"AlcorMP_{mpInfo.Version}_orig.ini");
            if (!File.Exists(backupPath))
            {
                File.Copy(mpInfo.IniPath, backupPath, overwrite: false);
                log($"[AN TOÀN] Đã sao lưu AlcorMP.ini gốc ra ngoài gói -> {backupPath}");
            }

            string[] lines = File.ReadAllLines(mpInfo.IniPath, Encoding.Default);
            var updated = new List<string>(lines.Length + 8);
            string currentSection = string.Empty;

            string vid = string.IsNullOrWhiteSpace(device?.UsbVid) ? "058F" : device.UsbVid.ToUpperInvariant();
            string pid = string.IsNullOrWhiteSpace(device?.UsbPid) ? "6387" : device.UsbPid.ToUpperInvariant();

            int changes = 0;
            foreach (string rawLine in lines)
            {
                string trimmed = rawLine.Trim();
                if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
                {
                    currentSection = trimmed[1..^1].Trim().ToUpperInvariant();
                    updated.Add(rawLine);
                    continue;
                }

                int eq = rawLine.IndexOf('=');
                if (eq > 0 && !trimmed.StartsWith(';') && !trimmed.StartsWith('#'))
                {
                    string key = rawLine[..eq].Trim();
                    string keyUpper = key.ToUpperInvariant();

                    // Disable WriteProtect across [MAIN], [UFD], [BadBlock]
                    if (keyUpper is "WRITEPROTECT" or "WRITE_PROTECT" or "SWWRITEPROTECT" or "WP" or "READONLY" or "READ_ONLY")
                    {
                        updated.Add($"{key}=0");
                        changes++;
                        continue;
                    }

                    // Ensure standard single-partition Removable Disk in [UFD]
                    if (currentSection == "UFD")
                    {
                        if (keyUpper == "UFDMODE") { updated.Add($"{key}=1"); changes++; continue; }
                        if (keyUpper == "PARTITIONNUM") { updated.Add($"{key}=1"); changes++; continue; }
                        if (keyUpper == "CDROMENABLE") { updated.Add($"{key}=0"); changes++; continue; }
                        if (keyUpper == "NOREMOVABLE") { updated.Add($"{key}=0"); changes++; continue; }
                    }

                    // Match VID / PID in [VendorInfo]
                    if (currentSection is "VENDORINFO" or "VENDOR" or "INFO" or "USB" or "VIDPID")
                    {
                        if (keyUpper == "VID") { updated.Add($"{key}={vid}"); changes++; continue; }
                        if (keyUpper == "PID") { updated.Add($"{key}={pid}"); changes++; continue; }
                    }
                }

                updated.Add(rawLine);
            }

            File.WriteAllLines(mpInfo.IniPath, updated, Encoding.Default);
            log($"[OK] Đã cấu hình {Path.GetFileName(mpInfo.IniPath)} (tắt WriteProtect/SWWriteProtect, chế độ Removable Disk, VID:{vid} PID:{pid} — {changes} mục).");
            return true;
        }
        catch (Exception ex)
        {
            log($"[CẢNH BÁO] Không thể sửa {mpInfo.IniPath}: {ex.Message}");
            return false;
        }
    }

    public static bool LaunchAlcorMpAsAdmin(AlcorMpFolderInfo mpInfo, Action<string> log)
    {
        if (!mpInfo.IsValid || string.IsNullOrWhiteSpace(mpInfo.ExePath))
        {
            log("[LỖI] Không tìm thấy AlcorMP.exe.");
            return false;
        }

        // Always clean extra files (.bak / verifyerror.log) before launching so VerifyCat passes
        CleanPackageForVerifyCat(mpInfo, log);

        try
        {
            string workDir = Path.GetDirectoryName(mpInfo.ExePath) ?? mpInfo.FolderPath;
            var psi = new ProcessStartInfo
            {
                FileName = mpInfo.ExePath,
                WorkingDirectory = workDir,
                UseShellExecute = true,
                Verb = "runas"
            };
            Process.Start(psi);
            log($"[OK] Đã khởi chạy {Path.GetFileName(mpInfo.ExePath)} (v{mpInfo.Version}) với quyền Administrator.");
            return true;
        }
        catch (Exception ex)
        {
            log($"[LỖI] Không thể khởi chạy AlcorMP: {ex.Message}");
            return false;
        }
    }

    public static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch
        {
            // Ignore browser launch errors
        }
    }
}
