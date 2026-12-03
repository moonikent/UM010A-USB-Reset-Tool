using System.Runtime.InteropServices;
using UM010AUsbResetTool.Services;

namespace UM010AUsbResetTool;

internal static class Program
{
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int dwProcessId);

    [STAThread]
    private static int Main(string[] args)
    {
        // Headless read-only diagnostic mode for verification / scripting
        int diagOutIdx = Array.FindIndex(args, a => a.Equals("--diag-out", StringComparison.OrdinalIgnoreCase));
        bool diagFlag = args.Any(a => a.Equals("--diag", StringComparison.OrdinalIgnoreCase));

        if (diagFlag || diagOutIdx >= 0)
        {
            AttachConsole(-1);
            var devices = UsbDiscoveryService.ScanUsbDrives();
            var bundledList = AlcorMpIntegratorService.FindBundledPackages();
            string bundledLine = bundledList.Count > 0
                ? string.Join(Environment.NewLine, bundledList.Select(b => $"[ALCORMP TÍCH HỢP] OK — {b.ExePath} (v{b.Version} | {b.SupportedChips})"))
                : "[ALCORMP TÍCH HỢP] Không tìm thấy";

            string report = (devices.Count == 0
                ? "Không phát hiện thiết bị USB nào."
                : string.Join(Environment.NewLine + new string('-', 60) + Environment.NewLine,
                    devices.Select(d => d.BuildDiagnosticReport())))
                + Environment.NewLine + bundledLine + Environment.NewLine;

            if (diagOutIdx >= 0 && diagOutIdx + 1 < args.Length)
                File.WriteAllText(args[diagOutIdx + 1], report, System.Text.Encoding.UTF8);
            else
                Console.WriteLine(report);

            return devices.Count > 0 ? 0 : 1;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
        return 0;
    }
}
