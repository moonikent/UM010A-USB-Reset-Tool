using System.Drawing;
using UM010AUsbResetTool.Models;
using UM010AUsbResetTool.Services;

namespace UM010AUsbResetTool;

public sealed class MainForm : Form
{
    private readonly ComboBox _cboDevices = new();
    private readonly Button _btnRefresh = new();
    private readonly Button _btnExport = new();
    private readonly Button _btnElevate = new();
    private readonly Label _lblAdminStatus = new();

    // Diagnostics labels
    private readonly Label _lblLockBanner = new();
    private readonly Label _valDrive = new();
    private readonly Label _valModel = new();
    private readonly Label _valVidPid = new();
    private readonly Label _valSerial = new();
    private readonly Label _valSize = new();
    private readonly Label _valController = new();
    private readonly Label _valFirmware = new();
    private readonly Label _valFlashId = new();
    private readonly Label _valWpLayers = new();

    // Tab control
    private readonly TabControl _tabs = new();

    // Tab 1: Software Unlock & Format
    private readonly ComboBox _cboFs = new();
    private readonly TextBox _txtLabel = new();
    private readonly TextBox _txtLetter = new();
    private readonly CheckBox _chkQuickFormat = new();
    private readonly Button _btnClearOnly = new();
    private readonly Button _btnUnlockFormat = new();

    // Tab 2: AlcorMP Firmware Flasher Helper
    private readonly Label _lblAlcorMatch = new();
    private readonly ComboBox _cboAlcorPackage = new();
    private readonly ComboBox _cboAlcorProfile = new();
    private readonly Button _btnBrowseAlcor = new();
    private readonly Button _btnUseBundled = new();
    private readonly Label _lblAlcorStatus = new();
    private readonly CheckBox _chkAutoConfigIni = new();
    private readonly Button _btnLaunchAlcor = new();
    private readonly Button _btnOpenUsbDev = new();
    private readonly Button _btnCopyChipInfo = new();

    // Log
    private readonly RichTextBox _txtLog = new();

    private List<UsbDeviceInfo> _devices = new();
    private UsbDeviceInfo? _selectedDevice;
    private List<AlcorMpFolderInfo> _alcorPackages = new();
    private AlcorMpFolderInfo? _alcorFolderInfo;

    public MainForm()
    {
        Text = "UM010A (P/N KC99Y_A00) — Phần mềm Gỡ Write-Protect & Cài đặt lại USB";
        Size = new Size(940, 810);
        MinimumSize = new Size(880, 760);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.5f);
        BackColor = Color.FromArgb(245, 247, 250);

        BuildLayout();
        Load += (_, _) =>
        {
            UpdateAdminBadge();
            AutoDetectSiblingAlcorFolder();
            RefreshDevices();
        };
    }

    private void BuildLayout()
    {
        // Header bar
        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 68,
            BackColor = Color.FromArgb(22, 33, 52),
            Padding = new Padding(16, 10, 16, 10)
        };

        var title = new Label
        {
            Text = "UM010A / KC99Y_A00 — USB Reset & Write-Protect Tool",
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 13.5f),
            AutoSize = true,
            Location = new Point(16, 10)
        };

        var subtitle = new Label
        {
            Text = "Chẩn đoán Alcor Micro SCSI, gỡ khóa Write-Protect & định dạng lại USB Mentor Media / Dell Recovery",
            ForeColor = Color.FromArgb(185, 200, 222),
            Font = new Font("Segoe UI", 9f),
            AutoSize = true,
            Location = new Point(16, 38)
        };

        _lblAdminStatus.AutoSize = true;
        _lblAdminStatus.Font = new Font("Segoe UI Semibold", 9f);
        _lblAdminStatus.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _lblAdminStatus.Location = new Point(620, 14);

        _btnElevate.Text = "Chạy quyền Admin";
        _btnElevate.Size = new Size(135, 30);
        _btnElevate.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _btnElevate.Location = new Point(750, 19);
        _btnElevate.BackColor = Color.FromArgb(217, 119, 6);
        _btnElevate.ForeColor = Color.White;
        _btnElevate.FlatStyle = FlatStyle.Flat;
        _btnElevate.FlatAppearance.BorderSize = 0;
        _btnElevate.Cursor = Cursors.Hand;
        _btnElevate.Click += (_, _) =>
        {
            if (UsbUnlockAndFormatService.RestartAsAdministrator())
                Application.Exit();
            else
                MessageBox.Show("Bạn đã hủy cấp quyền Administrator (UAC).", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
        };

        header.Controls.AddRange(new Control[] { title, subtitle, _lblAdminStatus, _btnElevate });

        // Main content container
        var main = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14, 12, 14, 12)
        };

        // 1. Device Selection Bar
        var devBar = new Panel { Dock = DockStyle.Top, Height = 44 };
        var lblSelect = new Label
        {
            Text = "Chọn USB:",
            AutoSize = true,
            Font = new Font("Segoe UI Semibold", 9.5f),
            Location = new Point(2, 10)
        };

        _cboDevices.DropDownStyle = ComboBoxStyle.DropDownList;
        _cboDevices.Location = new Point(80, 7);
        _cboDevices.Size = new Size(560, 28);
        _cboDevices.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _cboDevices.SelectedIndexChanged += (_, _) => OnDeviceSelected();

        _btnRefresh.Text = "Quét lại USB";
        _btnRefresh.Size = new Size(105, 30);
        _btnRefresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _btnRefresh.Location = new Point(650, 6);
        _btnRefresh.BackColor = Color.FromArgb(37, 99, 235);
        _btnRefresh.ForeColor = Color.White;
        _btnRefresh.FlatStyle = FlatStyle.Flat;
        _btnRefresh.FlatAppearance.BorderSize = 0;
        _btnRefresh.Cursor = Cursors.Hand;
        _btnRefresh.Click += (_, _) => RefreshDevices();

        _btnExport.Text = "Xuất báo cáo";
        _btnExport.Size = new Size(110, 30);
        _btnExport.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _btnExport.Location = new Point(762, 6);
        _btnExport.BackColor = Color.White;
        _btnExport.FlatStyle = FlatStyle.Flat;
        _btnExport.Cursor = Cursors.Hand;
        _btnExport.Click += (_, _) => ExportReport();

        devBar.Controls.AddRange(new Control[] { lblSelect, _cboDevices, _btnRefresh, _btnExport });

        // 2. Lock Status Banner
        _lblLockBanner.Dock = DockStyle.Top;
        _lblLockBanner.Height = 38;
        _lblLockBanner.TextAlign = ContentAlignment.MiddleLeft;
        _lblLockBanner.Padding = new Padding(12, 0, 12, 0);
        _lblLockBanner.Font = new Font("Segoe UI Semibold", 9.5f);
        _lblLockBanner.BackColor = Color.FromArgb(226, 232, 240);
        _lblLockBanner.ForeColor = Color.FromArgb(30, 41, 59);
        _lblLockBanner.Text = "Đang chờ quét thiết bị USB...";

        // 3. Hardware Diagnostics Group
        var diagGroup = new GroupBox
        {
            Text = " Chẩn đoán phần cứng & Chip Alcor Micro (SCSI Pass-Through) ",
            Dock = DockStyle.Top,
            Height = 165,
            Font = new Font("Segoe UI Semibold", 9.5f),
            BackColor = Color.White,
            Padding = new Padding(10)
        };

        var diagGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 5,
            Padding = new Padding(6, 4, 6, 4)
        };
        diagGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
        diagGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46));
        diagGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
        diagGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54));

        AddDiagRow(diagGrid, 0, "Ổ / Disk:", _valDrive, "Chip điều khiển:", _valController);
        AddDiagRow(diagGrid, 1, "Tên thiết bị:", _valModel, "Firmware chip:", _valFirmware);
        AddDiagRow(diagGrid, 2, "VID / PID:", _valVidPid, "NAND Flash ID:", _valFlashId);
        AddDiagRow(diagGrid, 3, "Serial:", _valSerial, "Khóa Write-Protect:", _valWpLayers);
        AddDiagRow(diagGrid, 4, "Dung lượng:", _valSize, "", new Label { AutoSize = true });

        diagGroup.Controls.Add(diagGrid);

        // 4. Action Tabs
        _tabs.Dock = DockStyle.Top;
        _tabs.Height = 290;
        _tabs.Font = new Font("Segoe UI", 9.5f);

        var tabFormat = new TabPage("1. Gỡ khóa Windows & Format USB") { BackColor = Color.White, Padding = new Padding(14) };
        BuildTabFormat(tabFormat);

        var tabAlcor = new TabPage("2. Nạp Firmware AlcorMP (Mở khóa cứng WP=1)") { BackColor = Color.White, Padding = new Padding(14) };
        BuildTabAlcor(tabAlcor);

        _tabs.TabPages.Add(tabFormat);
        _tabs.TabPages.Add(tabAlcor);

        // 5. Log Console
        var logGroup = new GroupBox
        {
            Text = " Nhật ký thao tác ",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI Semibold", 9.5f),
            Padding = new Padding(8, 4, 8, 8)
        };

        _txtLog.Dock = DockStyle.Fill;
        _txtLog.ReadOnly = true;
        _txtLog.BackColor = Color.FromArgb(15, 23, 42);
        _txtLog.ForeColor = Color.FromArgb(226, 232, 240);
        _txtLog.Font = new Font("Consolas", 9f);
        _txtLog.BorderStyle = BorderStyle.None;
        logGroup.Controls.Add(_txtLog);

        // Add in reverse DockStyle.Top order so visual top-to-bottom is:
        // devBar -> spacer -> _lblLockBanner -> spacer -> diagGroup -> spacer -> _tabs -> logGroup(Fill)
        main.Controls.Add(logGroup);
        main.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 8 });
        main.Controls.Add(_tabs);
        main.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 8 });
        main.Controls.Add(diagGroup);
        main.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 8 });
        main.Controls.Add(_lblLockBanner);
        main.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 6 });
        main.Controls.Add(devBar);

        Controls.Add(main);
        Controls.Add(header);
    }

    private void BuildTabFormat(TabPage tab)
    {
        var lblNote = new Label
        {
            Text = "Bước này gỡ khóa Write-Protect ở tầng Windows (Registry + DiskPart), xóa sạch phân vùng cũ và định dạng lại USB.\n" +
                   "Lưu ý: Nếu USB đang bị khóa cứng Firmware (SCSI WP=1), hãy chạy Tab 2 (AlcorMP) trước rồi quay lại đây Format.",
            ForeColor = Color.FromArgb(71, 85, 105),
            Location = new Point(14, 12),
            Size = new Size(820, 38)
        };

        var lblFs = new Label { Text = "Định dạng (File System):", Location = new Point(14, 62), AutoSize = true };
        _cboFs.DropDownStyle = ComboBoxStyle.DropDownList;
        _cboFs.Items.AddRange(new object[] { "FAT32", "exFAT", "NTFS" });
        _cboFs.SelectedIndex = 0;
        _cboFs.Location = new Point(175, 59);
        _cboFs.Size = new Size(130, 26);

        var lblLabel = new Label { Text = "Tên nhãn ổ (Label):", Location = new Point(335, 62), AutoSize = true };
        _txtLabel.Text = "UM010A_USB";
        _txtLabel.Location = new Point(470, 59);
        _txtLabel.Size = new Size(170, 26);

        var lblLetter = new Label { Text = "Ký tự ổ:", Location = new Point(665, 62), AutoSize = true };
        _txtLetter.Text = "D";
        _txtLetter.MaxLength = 1;
        _txtLetter.Location = new Point(725, 59);
        _txtLetter.Size = new Size(45, 26);

        _chkQuickFormat.Text = "Format nhanh (Quick Format)";
        _chkQuickFormat.Checked = true;
        _chkQuickFormat.AutoSize = true;
        _chkQuickFormat.Location = new Point(175, 96);

        _btnUnlockFormat.Text = "Gỡ Write-Protect & Format USB";
        _btnUnlockFormat.Size = new Size(260, 42);
        _btnUnlockFormat.Location = new Point(14, 138);
        _btnUnlockFormat.BackColor = Color.FromArgb(220, 38, 38);
        _btnUnlockFormat.ForeColor = Color.White;
        _btnUnlockFormat.Font = new Font("Segoe UI Semibold", 10f);
        _btnUnlockFormat.FlatStyle = FlatStyle.Flat;
        _btnUnlockFormat.FlatAppearance.BorderSize = 0;
        _btnUnlockFormat.Cursor = Cursors.Hand;
        _btnUnlockFormat.Click += async (_, _) => await RunUnlockAndFormatAsync();

        _btnClearOnly.Text = "Chỉ gỡ khóa Registry (Không xóa dữ liệu)";
        _btnClearOnly.Size = new Size(280, 42);
        _btnClearOnly.Location = new Point(290, 138);
        _btnClearOnly.BackColor = Color.FromArgb(241, 245, 249);
        _btnClearOnly.ForeColor = Color.FromArgb(30, 41, 59);
        _btnClearOnly.FlatStyle = FlatStyle.Flat;
        _btnClearOnly.Cursor = Cursors.Hand;
        _btnClearOnly.Click += (_, _) =>
        {
            if (!UsbUnlockAndFormatService.IsAdministrator())
            {
                MessageBox.Show("Cần quyền Administrator để sửa Registry. Hãy bấm 'Chạy quyền Admin' ở góc trên bên phải.", "Yêu cầu quyền Admin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            UsbUnlockAndFormatService.ClearWindowsRegistryWriteProtect(AppendLog);
            RefreshDevices();
        };

        tab.Controls.AddRange(new Control[]
        {
            lblNote, lblFs, _cboFs, lblLabel, _txtLabel, lblLetter, _txtLetter,
            _chkQuickFormat, _btnUnlockFormat, _btnClearOnly
        });
    }

    private void BuildTabAlcor(TabPage tab)
    {
        _lblAlcorMatch.Location = new Point(14, 8);
        _lblAlcorMatch.Size = new Size(860, 38);
        _lblAlcorMatch.ForeColor = Color.FromArgb(15, 23, 42);
        _lblAlcorMatch.Font = new Font("Segoe UI Semibold", 9.2f);
        _lblAlcorMatch.Text = "Đã tích hợp sẵn ALCOR U2 MP v21.12.02.00 & v20.09.16.00 (6989SN-GTC/GTD/GTE/TA) kèm cấu hình sửa lỗi 40A03!";

        _btnCopyChipInfo.Text = "Copy mã Chip + Flash ID";
        _btnCopyChipInfo.Size = new Size(210, 30);
        _btnCopyChipInfo.Location = new Point(14, 48);
        _btnCopyChipInfo.BackColor = Color.FromArgb(37, 99, 235);
        _btnCopyChipInfo.ForeColor = Color.White;
        _btnCopyChipInfo.Font = new Font("Segoe UI Semibold", 9f);
        _btnCopyChipInfo.FlatStyle = FlatStyle.Flat;
        _btnCopyChipInfo.FlatAppearance.BorderSize = 0;
        _btnCopyChipInfo.Cursor = Cursors.Hand;
        _btnCopyChipInfo.Click += async (_, _) => await CopyChipAndFlashIdAsync();

        _btnOpenUsbDev.Text = "Tải bản AlcorMP khác (usbdev.ru)";
        _btnOpenUsbDev.Size = new Size(235, 30);
        _btnOpenUsbDev.Location = new Point(234, 48);
        _btnOpenUsbDev.BackColor = Color.FromArgb(241, 245, 249);
        _btnOpenUsbDev.ForeColor = Color.FromArgb(30, 41, 59);
        _btnOpenUsbDev.FlatStyle = FlatStyle.Flat;
        _btnOpenUsbDev.Cursor = Cursors.Hand;
        _btnOpenUsbDev.Click += (_, _) => AlcorMpIntegratorService.OpenUrl(AlcorMpIntegratorService.UsbDevAlcorMpUrl);

        _btnUseBundled.Text = "Nạp lại gói tích hợp";
        _btnUseBundled.Size = new Size(165, 30);
        _btnUseBundled.Location = new Point(479, 48);
        _btnUseBundled.BackColor = Color.FromArgb(241, 245, 249);
        _btnUseBundled.ForeColor = Color.FromArgb(30, 41, 59);
        _btnUseBundled.FlatStyle = FlatStyle.Flat;
        _btnUseBundled.Cursor = Cursors.Hand;
        _btnUseBundled.Click += (_, _) => AutoDetectSiblingAlcorFolder();

        var lblFolder = new Label { Text = "Phiên bản AlcorMP:", Location = new Point(14, 90), AutoSize = true };
        _cboAlcorPackage.DropDownStyle = ComboBoxStyle.DropDownList;
        _cboAlcorPackage.Location = new Point(175, 86);
        _cboAlcorPackage.Size = new Size(530, 28);
        _cboAlcorPackage.SelectedIndexChanged += (_, _) => OnAlcorPackageSelected();

        _btnBrowseAlcor.Text = "Chọn bản khác...";
        _btnBrowseAlcor.Size = new Size(140, 28);
        _btnBrowseAlcor.Location = new Point(715, 86);
        _btnBrowseAlcor.FlatStyle = FlatStyle.Flat;
        _btnBrowseAlcor.Cursor = Cursors.Hand;
        _btnBrowseAlcor.Click += (_, _) => BrowseAlcorFolder();

        var lblProfile = new Label { Text = "Cấu hình nạp (Fix 40A03):", Location = new Point(14, 124), AutoSize = true };
        _cboAlcorProfile.DropDownStyle = ComboBoxStyle.DropDownList;
        _cboAlcorProfile.Location = new Point(175, 120);
        _cboAlcorProfile.Size = new Size(680, 28);
        _cboAlcorProfile.Items.AddRange(new object[]
        {
            AlcorMpIntegratorService.DescribeProfile(AlcorMpFlashProfile.Fix40A03_FastScanSpeed),
            AlcorMpIntegratorService.DescribeProfile(AlcorMpFlashProfile.Fix40A03_FullScanSpeed),
            AlcorMpIntegratorService.DescribeProfile(AlcorMpFlashProfile.Fix40A03_HighLevelMPed),
            AlcorMpIntegratorService.DescribeProfile(AlcorMpFlashProfile.DefaultSafe)
        });
        _cboAlcorProfile.SelectedIndex = 0;

        _lblAlcorStatus.Location = new Point(175, 152);
        _lblAlcorStatus.Size = new Size(680, 20);
        _lblAlcorStatus.ForeColor = Color.FromArgb(100, 116, 139);
        _lblAlcorStatus.Text = "Đang kiểm tra gói AlcorMP tích hợp sẵn...";

        _chkAutoConfigIni.Text = "Tự động áp cấu hình Fix 40A03 + xóa sạch file dư VerifyCat + đặt VID:058F / PID:6387 trước khi chạy";
        _chkAutoConfigIni.Checked = true;
        _chkAutoConfigIni.AutoSize = true;
        _chkAutoConfigIni.Location = new Point(14, 176);

        _btnLaunchAlcor.Text = "Cấu hình & Chạy AlcorMP tích hợp (Admin)";
        _btnLaunchAlcor.Size = new Size(315, 42);
        _btnLaunchAlcor.Location = new Point(14, 204);
        _btnLaunchAlcor.BackColor = Color.FromArgb(22, 163, 74);
        _btnLaunchAlcor.ForeColor = Color.White;
        _btnLaunchAlcor.Font = new Font("Segoe UI Semibold", 9.5f);
        _btnLaunchAlcor.FlatStyle = FlatStyle.Flat;
        _btnLaunchAlcor.FlatAppearance.BorderSize = 0;
        _btnLaunchAlcor.Cursor = Cursors.Hand;
        _btnLaunchAlcor.Click += (_, _) => LaunchAlcorMp();

        var lblGuide = new Label
        {
            Text = "Nếu gặp lỗi '40A03: Load firmware code error': hãy chọn cấu hình 'Sửa 40A03 (Khuyên dùng)' hoặc đổi sang bản AlcorMP v20.09.16.00 ngay ở ô trên rồi bấm Start(A).\n" +
                   "Khi hiện thanh XANH (OK): rút USB cắm lại -> Quét lại USB -> Tab 1 Format.",
            Location = new Point(342, 202),
            Size = new Size(515, 48),
            ForeColor = Color.FromArgb(71, 85, 105),
            Font = new Font("Segoe UI", 8.3f)
        };

        tab.Controls.AddRange(new Control[]
        {
            _lblAlcorMatch, _btnCopyChipInfo, _btnOpenUsbDev, _btnUseBundled,
            lblFolder, _cboAlcorPackage, _btnBrowseAlcor,
            lblProfile, _cboAlcorProfile, _lblAlcorStatus,
            _chkAutoConfigIni, _btnLaunchAlcor, lblGuide
        });
    }

    private async Task CopyChipAndFlashIdAsync()
    {
        if (_selectedDevice == null)
        {
            MessageBox.Show(
                "Chưa có thiết bị USB nào được chọn. Vui lòng cắm USB và bấm 'Quét lại USB' trước.",
                "Chưa chọn USB",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        string ctrl = string.IsNullOrWhiteSpace(_selectedDevice.AlcorControllerName)
            ? $"N/A ({_selectedDevice.Model})"
            : _selectedDevice.AlcorControllerName;
        string fw = string.IsNullOrWhiteSpace(_selectedDevice.AlcorFirmwareVersion)
            ? (string.IsNullOrWhiteSpace(_selectedDevice.FirmwareRevision) ? "N/A" : _selectedDevice.FirmwareRevision)
            : _selectedDevice.AlcorFirmwareVersion;
        string fid = string.IsNullOrWhiteSpace(_selectedDevice.NandFlashIdHex)
            ? "N/A"
            : $"{_selectedDevice.NandFlashIdHex} ({_selectedDevice.NandFlashVendor})";
        string vid = string.IsNullOrWhiteSpace(_selectedDevice.UsbVid) ? "N/A" : _selectedDevice.UsbVid;
        string pid = string.IsNullOrWhiteSpace(_selectedDevice.UsbPid) ? "N/A" : _selectedDevice.UsbPid;
        string drive = string.IsNullOrWhiteSpace(_selectedDevice.DriveLetter) ? $"Disk {_selectedDevice.DiskNumber}" : $"{_selectedDevice.DriveLetter}\\";

        string text = $"Controller: {ctrl} | FW: {fw} | Flash ID: {fid} | VID: {vid} | PID: {pid} | Drive: {drive}";

        if (ClipboardHelper.TrySetText(text, Handle, out string? err))
        {
            AppendLog($"[COPY OK] {text}");
            string oldText = _btnCopyChipInfo.Text;
            Color oldColor = _btnCopyChipInfo.BackColor;
            _btnCopyChipInfo.Text = "✓ Đã copy vào Clipboard!";
            _btnCopyChipInfo.BackColor = Color.FromArgb(22, 163, 74);
            await Task.Delay(1800);
            if (!IsDisposed)
            {
                _btnCopyChipInfo.Text = oldText;
                _btnCopyChipInfo.BackColor = oldColor;
            }
        }
        else
        {
            AppendLog($"[CẢNH BÁO] Clipboard đang bị ứng dụng khác khóa ({err}). Mở hộp thoại copy thủ công.");
            ShowManualCopyDialog(text);
        }
    }

    private void ShowManualCopyDialog(string text)
    {
        using var dlg = new Form
        {
            Text = "Copy mã Chip + Flash ID",
            Size = new Size(640, 170),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false
        };
        var lbl = new Label
        {
            Text = "Clipboard hệ thống đang bận. Nhấn Ctrl+C để sao chép chuỗi bên dưới:",
            Location = new Point(14, 14),
            AutoSize = true
        };
        var tb = new TextBox
        {
            Text = text,
            ReadOnly = true,
            Location = new Point(14, 42),
            Size = new Size(595, 26)
        };
        var btnOk = new Button
        {
            Text = "Đóng",
            DialogResult = DialogResult.OK,
            Location = new Point(529, 82),
            Size = new Size(80, 30)
        };
        dlg.Shown += (_, _) => { tb.Focus(); tb.SelectAll(); };
        dlg.Controls.AddRange(new Control[] { lbl, tb, btnOk });
        dlg.AcceptButton = btnOk;
        dlg.ShowDialog(this);
    }

    private static void AddDiagRow(TableLayoutPanel grid, int row, string k1, Label v1, string k2, Label v2)
    {
        var lk1 = new Label { Text = k1, AutoSize = true, ForeColor = Color.FromArgb(100, 116, 139), Font = new Font("Segoe UI", 9f), Margin = new Padding(2, 4, 4, 2) };
        v1.AutoSize = true;
        v1.Font = new Font("Segoe UI Semibold", 9f);
        v1.ForeColor = Color.FromArgb(15, 23, 42);
        v1.Margin = new Padding(2, 4, 8, 2);

        var lk2 = new Label { Text = k2, AutoSize = true, ForeColor = Color.FromArgb(100, 116, 139), Font = new Font("Segoe UI", 9f), Margin = new Padding(6, 4, 4, 2) };
        v2.AutoSize = true;
        v2.Font = new Font("Segoe UI Semibold", 9f);
        v2.ForeColor = Color.FromArgb(15, 23, 42);
        v2.Margin = new Padding(2, 4, 4, 2);

        grid.Controls.Add(lk1, 0, row);
        grid.Controls.Add(v1, 1, row);
        grid.Controls.Add(lk2, 2, row);
        grid.Controls.Add(v2, 3, row);
    }

    private void UpdateAdminBadge()
    {
        bool isAdmin = UsbUnlockAndFormatService.IsAdministrator();
        if (isAdmin)
        {
            _lblAdminStatus.Text = "● Đang chạy quyền Administrator";
            _lblAdminStatus.ForeColor = Color.FromArgb(74, 222, 128);
            _btnElevate.Visible = false;
        }
        else
        {
            _lblAdminStatus.Text = "● Quyền chuẩn (Chưa Admin)";
            _lblAdminStatus.ForeColor = Color.FromArgb(251, 191, 36);
            _btnElevate.Visible = true;
        }
    }

    private void RefreshDevices()
    {
        AppendLog("[QUÉT] Đang quét các thiết bị USB và đọc thông số SCSI...");
        _devices = UsbDiscoveryService.ScanUsbDrives();
        _cboDevices.Items.Clear();

        foreach (var d in _devices)
            _cboDevices.Items.Add(d.DisplaySummary);

        if (_devices.Count > 0)
        {
            _cboDevices.SelectedIndex = 0;
            AppendLog($"[OK] Tìm thấy {_devices.Count} thiết bị USB.");
        }
        else
        {
            _selectedDevice = null;
            ClearDiagUI();
            AppendLog("[THÔNG BÁO] Không phát hiện USB nào đang cắm.");
        }
    }

    private void OnDeviceSelected()
    {
        int idx = _cboDevices.SelectedIndex;
        if (idx < 0 || idx >= _devices.Count)
        {
            _selectedDevice = null;
            ClearDiagUI();
            return;
        }

        var d = _devices[idx];
        _selectedDevice = d;

        _valDrive.Text = $"{(string.IsNullOrWhiteSpace(d.DriveLetter) ? "(Chưa gán)" : d.DriveLetter + "\\")}  |  Disk {d.DiskNumber}  ({d.FileSystem})";
        _valModel.Text = $"{d.Model} [{d.VolumeLabel}]";
        _valVidPid.Text = string.IsNullOrWhiteSpace(d.UsbVid) ? "Không rõ" : $"VID_{d.UsbVid} & PID_{d.UsbPid} ({d.UsbLocation})";
        _valSerial.Text = string.IsNullOrWhiteSpace(d.SerialNumber) ? "N/A" : d.SerialNumber;
        _valSize.Text = d.DisplaySize;

        if (!string.IsNullOrWhiteSpace(d.DriveLetter))
            _txtLetter.Text = d.DriveLetter.TrimEnd(':', '\\');

        if (d.IsAlcorController)
        {
            _valController.Text = d.AlcorControllerName;
            _valFirmware.Text = d.AlcorFirmwareLoaded
                ? d.AlcorFirmwareVersion
                : $"ROM Boot Mode ({d.AlcorFirmwareVersion})";
            _valFlashId.Text = string.IsNullOrWhiteSpace(d.NandFlashIdHex) ? "N/A" : $"{d.NandFlashIdHex} ({d.NandFlashVendor})";
            _lblAlcorMatch.Text =
                $"Đã nhận diện: {d.AlcorControllerName} | {(d.AlcorFirmwareLoaded ? $"FW: {d.AlcorFirmwareVersion}" : "Chưa có FW (ROM Boot Mode)")} | NAND: {d.NandFlashIdHex}\n" +
                $"Đã tích hợp ALCOR U2 MP v21.12.02.00 & v20.09.16.00 kèm cấu hình sửa lỗi 40A03!";
        }
        else
        {
            _valController.Text = "Không phải Alcor / Không đọc được";
            _valFirmware.Text = d.FirmwareRevision;
            _valFlashId.Text = "N/A";
        }

        string regStr = d.RegistryWriteProtect == true ? "Reg:LOCK" : "Reg:OK";
        string ioStr = d.WindowsIoWritable == true ? "IO:Ghi được" : $"IO:Khóa(Err {d.WindowsIoErrorCode})";
        string scsiStr = d.ScsiModeSenseWriteProtect == true
            ? $"SCSI WP=1 (0x{d.ScsiModeSenseByte2:X2})"
            : d.ScsiModeSenseWriteProtect == false
                ? "SCSI WP=0 (Mở)"
                : "SCSI:N/A";
        _valWpLayers.Text = $"{regStr} | {ioStr} | {scsiStr}";

        if (d.IsHardwareFirmwareLocked)
        {
            _lblLockBanner.BackColor = Color.FromArgb(254, 226, 226);
            _lblLockBanner.ForeColor = Color.FromArgb(153, 27, 27);
            _lblLockBanner.Text = $"⚠ PHÁT HIỆN KHÓA CỨNG FIRMWARE (SCSI WP=1) — {d.AlcorControllerName}. Cần nạp lại Firmware bằng AlcorMP (Tab 2) để bỏ Write-Protect!";
            _valWpLayers.ForeColor = Color.FromArgb(185, 28, 28);
            _tabs.SelectedIndex = 1; // Highlight Tab 2 automatically
        }
        else if (d.IsRomBootMode)
        {
            _lblLockBanner.BackColor = Color.FromArgb(254, 243, 199);
            _lblLockBanner.ForeColor = Color.FromArgb(146, 64, 14);
            _lblLockBanner.Text = $"⚠ USB đang ở ROM Bootloader (VID:{d.UsbVid} PID:{d.UsbPid}, WP=0) — Đã xóa khóa cũ, cần nạp Firmware ở Tab 2 (chọn cấu hình Sửa 40A03)!";
            _valWpLayers.ForeColor = Color.FromArgb(180, 83, 9);
            _tabs.SelectedIndex = 1;
        }
        else if (d.WindowsIoWritable == false || d.RegistryWriteProtect == true)
        {
            _lblLockBanner.BackColor = Color.FromArgb(254, 243, 199);
            _lblLockBanner.ForeColor = Color.FromArgb(146, 64, 14);
            _lblLockBanner.Text = "⚠ USB đang bị khóa Write-Protect ở tầng Windows — Bạn có thể gỡ khóa & Format trực tiếp tại Tab 1.";
            _valWpLayers.ForeColor = Color.FromArgb(180, 83, 9);
            _tabs.SelectedIndex = 0;
        }
        else
        {
            _lblLockBanner.BackColor = Color.FromArgb(220, 252, 231);
            _lblLockBanner.ForeColor = Color.FromArgb(22, 101, 52);
            _lblLockBanner.Text = "✓ USB ĐÃ MỞ KHÓA GHI (SCSI WP=0, Writable) — Sẵn sàng Format lại bình thường tại Tab 1!";
            _valWpLayers.ForeColor = Color.FromArgb(21, 128, 61);
            _tabs.SelectedIndex = 0;
        }

        AppendLog($"[CHỌN] {d.DisplaySummary} | {d.AlcorControllerName} | Flash: {d.NandFlashIdHex} | {scsiStr}");
    }

    private void ClearDiagUI()
    {
        _valDrive.Text = _valModel.Text = _valVidPid.Text = _valSerial.Text = _valSize.Text = "-";
        _valController.Text = _valFirmware.Text = _valFlashId.Text = _valWpLayers.Text = "-";
        _lblLockBanner.BackColor = Color.FromArgb(226, 232, 240);
        _lblLockBanner.ForeColor = Color.FromArgb(30, 41, 59);
        _lblLockBanner.Text = "Không có thiết bị USB nào được chọn.";
    }

    private async Task RunUnlockAndFormatAsync()
    {
        if (_selectedDevice == null)
        {
            MessageBox.Show("Chưa chọn thiết bị USB nào.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (!UsbUnlockAndFormatService.IsAdministrator())
        {
            var ask = MessageBox.Show(
                "Thao tác gỡ khóa & format USB yêu cầu quyền Administrator.\nBạn có muốn khởi động lại phần mềm với quyền Administrator ngay bây giờ không?",
                "Yêu cầu quyền Administrator",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (ask == DialogResult.Yes && UsbUnlockAndFormatService.RestartAsAdministrator())
                Application.Exit();
            return;
        }

        var confirm = MessageBox.Show(
            $"CẢNH BÁO: Toàn bộ dữ liệu trên USB sẽ bị XÓA SẠCH!\n\n" +
            $"Thiết bị: {_selectedDevice.DisplaySummary}\n" +
            $"Định dạng mới: {_cboFs.SelectedItem} | Nhãn: {_txtLabel.Text} | Ổ: {_txtLetter.Text}:\n\n" +
            $"Bạn có chắc chắn muốn tiếp tục?",
            "Xác nhận Format USB",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);

        if (confirm != DialogResult.Yes) return;

        SetBusy(true);
        try
        {
            var result = await UsbUnlockAndFormatService.UnlockAndFormatAsync(
                _selectedDevice,
                _cboFs.SelectedItem?.ToString() ?? "FAT32",
                _txtLabel.Text,
                _chkQuickFormat.Checked,
                _txtLetter.Text,
                AppendLog);

            if (result.Success)
            {
                MessageBox.Show(result.Summary, "Thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else if (result.BlockedByHardwareWp)
            {
                _tabs.SelectedIndex = 1;
                MessageBox.Show(
                    result.Summary + "\n\nHướng dẫn nhanh:\n1. Tải ALCOR U2 MP (v20.09.16.00 trở lên)\n2. Giải nén và chọn thư mục ở Tab 2\n3. Bấm 'Cấu hình & Khởi chạy AlcorMP' để nạp lại firmware mở khóa chip AU6989SN-GTD.",
                    "Khóa cứng Firmware (SCSI WP=1)",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
            else
            {
                MessageBox.Show(result.Summary, "Chưa hoàn tất", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        finally
        {
            SetBusy(false);
            RefreshDevices();
        }
    }

    private void AutoDetectSiblingAlcorFolder()
    {
        try
        {
            _alcorPackages = AlcorMpIntegratorService.FindBundledPackages();
            _cboAlcorPackage.Items.Clear();
            foreach (var pkg in _alcorPackages)
                _cboAlcorPackage.Items.Add(pkg.DisplayName);

            if (_alcorPackages.Count > 0)
            {
                // Prefer v20.09.16.00 first if available (stable ECC=8 for 20nm MLC), else first item
                int prefIdx = _alcorPackages.FindIndex(p => p.Version.StartsWith("20.09", StringComparison.Ordinal));
                _cboAlcorPackage.SelectedIndex = prefIdx >= 0 ? prefIdx : 0;
                return;
            }
        }
        catch { }

        _alcorFolderInfo = null;
        _lblAlcorStatus.ForeColor = Color.FromArgb(180, 83, 9);
        _lblAlcorStatus.Text = "Không tìm thấy gói AlcorMP tích hợp sẵn. Hãy bấm 'Chọn bản khác...' để trỏ thư mục AlcorMP.";
    }

    private void OnAlcorPackageSelected()
    {
        int idx = _cboAlcorPackage.SelectedIndex;
        if (idx >= 0 && idx < _alcorPackages.Count)
            ApplyAlcorFolderInfo(_alcorPackages[idx]);
    }

    private void BrowseAlcorFolder()
    {
        using var dlg = new FolderBrowserDialog
        {
            Description = "Chọn thư mục chứa bộ công cụ ALCOR U2 MP (AlcorMP.exe) đã giải nén",
            UseDescriptionForTitle = true
        };
        if (dlg.ShowDialog() == DialogResult.OK)
        {
            var info = AlcorMpIntegratorService.InspectFolder(dlg.SelectedPath, isBundled: false);
            if (info.IsValid)
            {
                _alcorPackages.Add(info);
                _cboAlcorPackage.Items.Add(info.DisplayName);
                _cboAlcorPackage.SelectedIndex = _cboAlcorPackage.Items.Count - 1;
            }
            else
            {
                ApplyAlcorFolderInfo(info);
            }
        }
    }

    private void ApplyAlcorFolderInfo(AlcorMpFolderInfo info)
    {
        _alcorFolderInfo = info;
        if (info.IsValid)
        {
            _lblAlcorStatus.ForeColor = Color.FromArgb(21, 128, 61);
            string tag = info.IsBundled ? "Đã tích hợp sẵn" : "Thư mục ngoài";
            string verPart = string.IsNullOrWhiteSpace(info.Version) ? "" : $" v{info.Version}";
            string chipPart = string.IsNullOrWhiteSpace(info.SupportedChips) ? "" : $" ({info.SupportedChips})";
            _lblAlcorStatus.Text = $"✓ {tag}: {Path.GetFileName(info.ExePath)}{verPart}{chipPart}";
            AppendLog($"[ALCORMP] {tag}: {info.ExePath}{verPart}{chipPart}");
        }
        else
        {
            _lblAlcorStatus.ForeColor = Color.FromArgb(185, 28, 28);
            _lblAlcorStatus.Text = "✗ Không tìm thấy AlcorMP*.exe trong thư mục này.";
        }
    }

    private AlcorMpFlashProfile GetSelectedProfile() => _cboAlcorProfile.SelectedIndex switch
    {
        0 => AlcorMpFlashProfile.Fix40A03_FastScanSpeed,
        1 => AlcorMpFlashProfile.Fix40A03_FullScanSpeed,
        2 => AlcorMpFlashProfile.Fix40A03_HighLevelMPed,
        _ => AlcorMpFlashProfile.DefaultSafe
    };

    private void LaunchAlcorMp()
    {
        if (_alcorFolderInfo == null || !_alcorFolderInfo.IsValid)
        {
            MessageBox.Show("Vui lòng chọn phiên bản AlcorMP hoặc bấm 'Chọn bản khác...' trước.", "Chưa chọn AlcorMP", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (_chkAutoConfigIni.Checked)
            AlcorMpIntegratorService.ApplyRecommendedIniConfig(_alcorFolderInfo, _selectedDevice, GetSelectedProfile(), AppendLog);

        AlcorMpIntegratorService.LaunchAlcorMpAsAdmin(_alcorFolderInfo, AppendLog);
    }

    private void ExportReport()
    {
        if (_selectedDevice == null)
        {
            MessageBox.Show("Chưa có dữ liệu USB để xuất.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var sfd = new SaveFileDialog
        {
            FileName = $"UM010A_Diagnostics_{DateTime.Now:yyyyMMdd_HHmmss}.txt",
            Filter = "Text Report (*.txt)|*.txt"
        };
        if (sfd.ShowDialog() == DialogResult.OK)
        {
            File.WriteAllText(sfd.FileName, _selectedDevice.BuildDiagnosticReport());
            AppendLog($"[OK] Đã lưu báo cáo chẩn đoán tại: {sfd.FileName}");
        }
    }

    private void SetBusy(bool busy)
    {
        _btnUnlockFormat.Enabled = !busy;
        _btnClearOnly.Enabled = !busy;
        _btnRefresh.Enabled = !busy;
        _cboDevices.Enabled = !busy;
        Cursor = busy ? Cursors.WaitCursor : Cursors.Default;
    }

    private void AppendLog(string message)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => AppendLog(message));
            return;
        }
        _txtLog.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
        _txtLog.SelectionStart = _txtLog.TextLength;
        _txtLog.ScrollToCaret();
    }
}
