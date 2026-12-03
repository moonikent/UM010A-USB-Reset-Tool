using System.Diagnostics;
using System.Text;
using UM010AUsbResetTool.Models;

namespace UM010AUsbResetTool.Services;

public enum AlcorMpFlashProfile
{
    Fix40A03_FastScanSpeed,
    Fix40A03_FullScanSpeed,
    Fix40A03_HighLevelMPed,
    DefaultSafe
}

public sealed record AlcorMpFolderInfo(
    string FolderPath,
    string? ExePath,
    string? IniPath,
    string Version,
    string SupportedChips,
    bool IsBundled,
    bool IsValid)
{
    public string DisplayName => IsValid
        ? $"{(IsBundled ? "[Tích hợp] " : "[Ngoài] ")}ALCOR U2 MP {(string.IsNullOrWhiteSpace(Version) ? Path.GetFileName(FolderPath) : "v" + Version)} ({SupportedChips})"
        : FolderPath;
}

/// <summary>
/// Discovers bundled ALCOR U2 MP packages (v21.12.02.00 and v20.09.16.00),
/// safely backs up AlcorMP.ini outside the package folder (so VerifyCat.exe passes),
/// applies anti-40A03 / Write-Protect=0 profiles, and launches AlcorMP.exe as Administrator.
/// </summary>
public static class AlcorMpIntegratorService
{
    public const string UsbDevAlcorMpUrl = "https://www.usbdev.ru/files/alcor/alcormp/";

    public static List<AlcorMpFolderInfo> FindBundledPackages()
    {
        var results = new List<AlcorMpFolderInfo>();
        string baseDir = AppContext.BaseDirectory;
        string[] searchRoots = new[]
        {
            Path.Combine(baseDir, "AlcorMP"),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "AlcorMP"))
        };

        var seenExe = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string root in searchRoots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(root)) continue;

            foreach (string exe in Directory.GetFiles(root, "AlcorMP*.exe", SearchOption.AllDirectories)
                .OrderByDescending(p => p))
            {
                string? exeDir = Path.GetDirectoryName(exe);
                if (string.IsNullOrWhiteSpace(exeDir)) continue;

                var info = InspectFolder(exeDir, isBundled: true);
                if (info.IsValid && !string.IsNullOrWhiteSpace(info.ExePath))
                {
                    string key = $"{info.Version}|{Path.GetFileName(info.FolderPath)}";
                    if (seenExe.Add(key))
                        results.Add(info);
                }
            }
        }

        // Prefer v20.09.16.00 or v21.12.02.00 sorted nicely (latest first)
        return results
            .OrderByDescending(r => r.Version, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static AlcorMpFolderInfo? FindBundledPackage() => FindBundledPackages().FirstOrDefault();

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
        AlcorMpFlashProfile profile,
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
            string backupDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "UM010A-USB-Reset-Tool",
                "Backups");
            Directory.CreateDirectory(backupDir);

            string safeVer = string.IsNullOrWhiteSpace(mpInfo.Version) ? "unknown" : mpInfo.Version;
            string backupPath = Path.Combine(backupDir, $"AlcorMP_{safeVer}_orig.ini");
            if (!File.Exists(backupPath))
            {
                File.Copy(mpInfo.IniPath, backupPath, overwrite: false);
                log($"[AN TOÀN] Đã sao lưu AlcorMP.ini gốc ra ngoài gói -> {backupPath}");
            }

            string[] lines = File.ReadAllLines(mpInfo.IniPath, Encoding.Default);
            var updated = new List<string>(lines.Length + 8);
            string currentSection = string.Empty;

            // Target VID/PID written to USB after MP finishes: always 058F/6387 (never 1234 bootloader PID)
            string vid = string.IsNullOrWhiteSpace(device?.UsbVid) ? "058F" : device.UsbVid.ToUpperInvariant();
            string pid = (!string.IsNullOrWhiteSpace(device?.UsbPid) && !device.UsbPid.Equals("1234", StringComparison.OrdinalIgnoreCase))
                ? device.UsbPid.ToUpperInvariant()
                : "6387";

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

                    // Always disable WriteProtect across [MAIN], [UFD], [BadBlock]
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

                    // Match target VID / PID in [VendorInfo]
                    if (currentSection is "VENDORINFO" or "VENDOR" or "INFO" or "USB" or "VIDPID")
                    {
                        if (keyUpper == "VID") { updated.Add($"{key}={vid}"); changes++; continue; }
                        if (keyUpper == "PID") { updated.Add($"{key}={pid}"); changes++; continue; }
                    }

                    // Apply anti-40A03 settings according to selected profile
                    if (profile != AlcorMpFlashProfile.DefaultSafe)
                    {
                        if (currentSection == "MAIN")
                        {
                            if (keyUpper == "TIMEOUT") { updated.Add($"{key}=120"); changes++; continue; }
                            if (keyUpper == "DEFAULTENABLE33NS") { updated.Add($"{key}=1"); changes++; continue; }
                        }

                        if (currentSection == "SCAN")
                        {
                            if (keyUpper == "MPMODE")
                            {
                                // 0 = Speed optimize (uses stable BIN firmware instead of Capacity-stretch DGD_BIN)
                                updated.Add($"{key}=0");
                                changes++;
                                continue;
                            }
                            if (keyUpper == "OPTIMIZE")
                            {
                                updated.Add($"{key}=0");
                                changes++;
                                continue;
                            }
                            if (keyUpper == "SCANMODE")
                            {
                                string val = profile == AlcorMpFlashProfile.Fix40A03_HighLevelMPed ? "0" : "1";
                                updated.Add($"{key}={val}");
                                changes++;
                                continue;
                            }
                            if (keyUpper == "SCANLEVEL")
                            {
                                // 18 = Fast Scan2 (~2-4m), 16 = Full Scan1, 48 (0x30) = HLF MPed
                                string val = profile switch
                                {
                                    AlcorMpFlashProfile.Fix40A03_FastScanSpeed => "18",
                                    AlcorMpFlashProfile.Fix40A03_FullScanSpeed => "16",
                                    AlcorMpFlashProfile.Fix40A03_HighLevelMPed => "48",
                                    _ => "16"
                                };
                                updated.Add($"{key}={val}");
                                changes++;
                                continue;
                            }
                            if (keyUpper is "FLASHCASE" or "CURSELCASE")
                            {
                                // 0 = Normal Check (avoid Half capacity check mismatch causing 40A03)
                                updated.Add($"{key}=0");
                                changes++;
                                continue;
                            }
                            if (keyUpper == "NEEDRECHECK")
                            {
                                // 1 = Half Cap Check When Failed
                                updated.Add($"{key}=1");
                                changes++;
                                continue;
                            }
                            if (keyUpper == "ECC")
                            {
                                updated.Add($"{key}=8");
                                changes++;
                                continue;
                            }
                            if (keyUpper == "AUTOECC")
                            {
                                updated.Add($"{key}=1");
                                changes++;
                                continue;
                            }
                        }
                    }
                }

                updated.Add(rawLine);
            }

            File.WriteAllLines(mpInfo.IniPath, updated, Encoding.Default);
            log($"[OK] Đã áp cấu hình '{DescribeProfile(profile)}' vào {Path.GetFileName(mpInfo.IniPath)} (v{mpInfo.Version}, VID:{vid} PID:{pid}, {changes} mục).");
            return true;
        }
        catch (Exception ex)
        {
            log($"[CẢNH BÁO] Không thể sửa {mpInfo.IniPath}: {ex.Message}");
            return false;
        }
    }

    public static string DescribeProfile(AlcorMpFlashProfile profile) => profile switch
    {
        AlcorMpFlashProfile.Fix40A03_FastScanSpeed => "Sửa 40A03 (Khuyên dùng): LLF Nhanh — Speed Optimize + Fast Scan2 + 33ns",
        AlcorMpFlashProfile.Fix40A03_FullScanSpeed => "Sửa 40A03 (Kỹ): LLF Chuẩn — Speed Optimize + Full Scan1 + 33ns",
        AlcorMpFlashProfile.Fix40A03_HighLevelMPed => "Sửa 40A03 (Tức thì): High-Level MPed (dùng lại bảng Bad Block cũ)",
        AlcorMpFlashProfile.DefaultSafe => "Mặc định AlcorMP (chỉ tắt WriteProtect & đặt Removable Disk)",
        _ => profile.ToString()
    };

    public static bool LaunchAlcorMpAsAdmin(AlcorMpFolderInfo mpInfo, Action<string> log)
    {
        if (!mpInfo.IsValid || string.IsNullOrWhiteSpace(mpInfo.ExePath))
        {
            log("[LỖI] Không tìm thấy AlcorMP.exe.");
            return false;
        }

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
