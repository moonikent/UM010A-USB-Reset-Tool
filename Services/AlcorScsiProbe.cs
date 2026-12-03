using System.Runtime.InteropServices;
using System.Text;
using UM010AUsbResetTool.Models;

namespace UM010AUsbResetTool.Services;

/// <summary>
/// Read-only Win32 IOCTL & SCSI Pass-Through Direct diagnostics for USB storage devices
/// and Alcor Micro flash controllers (VID 058F / PID 6387, AU698x / AU6989SN series).
/// </summary>
public static class AlcorScsiProbe
{
    private const uint GENERIC_READ = 0x80000000;
    private const uint GENERIC_WRITE = 0x40000000;
    private const uint FILE_SHARE_READ = 0x00000001;
    private const uint FILE_SHARE_WRITE = 0x00000002;
    private const uint OPEN_EXISTING = 3;

    private const uint IOCTL_DISK_IS_WRITABLE = 0x00070024;
    private const uint IOCTL_STORAGE_GET_DEVICE_NUMBER = 0x002D1080;
    private const uint IOCTL_SCSI_PASS_THROUGH_DIRECT = 0x0004D014;
    private const byte SCSI_IOCTL_DATA_IN = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct STORAGE_DEVICE_NUMBER
    {
        public uint DeviceType;
        public uint DeviceNumber;
        public uint PartitionNumber;
    }

    public static int? GetDiskNumberForDriveLetter(string driveLetter)
    {
        string volPath = $@"\\.\{driveLetter.TrimEnd('\\')}";
        IntPtr h = CreateFileW(volPath, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
        if (h == INVALID_HANDLE_VALUE) return null;
        try
        {
            int size = Marshal.SizeOf<STORAGE_DEVICE_NUMBER>();
            IntPtr buf = Marshal.AllocHGlobal(size);
            try
            {
                if (DeviceIoControl(h, IOCTL_STORAGE_GET_DEVICE_NUMBER, IntPtr.Zero, 0, buf, (uint)size, out _, IntPtr.Zero))
                {
                    var sdn = Marshal.PtrToStructure<STORAGE_DEVICE_NUMBER>(buf);
                    return (int)sdn.DeviceNumber;
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }
        finally
        {
            CloseHandle(h);
        }
        return null;
    }

    private static readonly IntPtr INVALID_HANDLE_VALUE = new(-1);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateFileW(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(
        IntPtr hDevice,
        uint dwIoControlCode,
        IntPtr lpInBuffer,
        uint nInBufferSize,
        IntPtr lpOutBuffer,
        uint nOutBufferSize,
        out uint lpBytesReturned,
        IntPtr lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [StructLayout(LayoutKind.Sequential)]
    private struct SCSI_PASS_THROUGH_DIRECT
    {
        public ushort Length;
        public byte ScsiStatus;
        public byte PathId;
        public byte TargetId;
        public byte Lun;
        public byte CdbLength;
        public byte SenseInfoLength;
        public byte DataIn;
        public uint DataTransferLength;
        public uint TimeOutValue;
        public IntPtr DataBuffer;
        public uint SenseInfoOffset;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public byte[] Cdb;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SPTD_WITH_SENSE
    {
        public SCSI_PASS_THROUGH_DIRECT Sptd;
        public uint Filler;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
        public byte[] SenseBuf;
    }

    public static void ProbeDevice(UsbDeviceInfo device)
    {
        // Prefer volume path (works for SPTI even on standard user accounts for removable USBs),
        // fallback to PhysicalDriveN when run as Administrator.
        string[] candidates = new[] { device.VolumeDevicePath, device.PhysicalDrivePath }
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct()
            .ToArray();

        IntPtr handle = INVALID_HANDLE_VALUE;
        string openedPath = string.Empty;
        int lastOpenError = 0;

        foreach (var path in candidates)
        {
            handle = CreateFileW(
                path,
                GENERIC_READ | GENERIC_WRITE,
                FILE_SHARE_READ | FILE_SHARE_WRITE,
                IntPtr.Zero,
                OPEN_EXISTING,
                0,
                IntPtr.Zero);

            if (handle != INVALID_HANDLE_VALUE)
            {
                openedPath = path;
                break;
            }
            lastOpenError = Marshal.GetLastWin32Error();
        }

        if (handle == INVALID_HANDLE_VALUE)
        {
            // Try metadata-only handle for IOCTL_DISK_IS_WRITABLE
            foreach (var path in candidates)
            {
                handle = CreateFileW(path, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
                if (handle != INVALID_HANDLE_VALUE)
                {
                    openedPath = path;
                    break;
                }
            }

            if (handle == INVALID_HANDLE_VALUE)
            {
                device.DiagnosticNotes = $"Không thể mở thiết bị để đọc SCSI (Win32 Error {lastOpenError}). Hãy chạy phần mềm với quyền Administrator.";
                return;
            }
        }

        try
        {
            // 1. Check IOCTL_DISK_IS_WRITABLE
            bool isWritable = DeviceIoControl(
                handle,
                IOCTL_DISK_IS_WRITABLE,
                IntPtr.Zero,
                0,
                IntPtr.Zero,
                0,
                out _,
                IntPtr.Zero);

            device.WindowsIoWritable = isWritable;
            device.WindowsIoErrorCode = isWritable ? 0 : Marshal.GetLastWin32Error();

            // 2. SCSI INQUIRY (0x12)
            if (SendScsiDataIn(handle, new byte[] { 0x12, 0x00, 0x00, 0x00, 0x24, 0x00 }, 0x24, out byte[] inquiry))
            {
                device.ScsiVendor = Encoding.ASCII.GetString(inquiry, 8, 8).Trim();
                device.ScsiProduct = Encoding.ASCII.GetString(inquiry, 16, 16).Trim();
                device.ScsiRevision = Encoding.ASCII.GetString(inquiry, 32, 4).Trim();
            }

            // 3. SCSI MODE SENSE (6) (0x1A) -> Byte 2 Bit 7 = Write Protect (WP)
            if (SendScsiDataIn(handle, new byte[] { 0x1A, 0x00, 0x3F, 0x00, 0xC0, 0x00 }, 0xC0, out byte[] modeSense))
            {
                device.ScsiModeSenseByte2 = modeSense[2];
                device.ScsiModeSenseWriteProtect = (modeSense[2] & 0x80) != 0;
            }

            // 4. Alcor Micro Vendor-Specific Read-Only Identification
            // Only probe Alcor commands if VID is 058F or SCSI rev starts with 8.0 / 7.7
            bool looksAlcor =
                device.UsbVid.Equals("058F", StringComparison.OrdinalIgnoreCase) ||
                device.ScsiRevision.StartsWith("8.0", StringComparison.Ordinal) ||
                device.ScsiRevision.StartsWith("7.7", StringComparison.Ordinal);

            if (looksAlcor)
            {
                ProbeAlcorDetails(handle, device);
            }
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    private static void ProbeAlcorDetails(IntPtr handle, UsbDeviceInfo device)
    {
        // CDB 0x9A: Read Alcor controller status block (512 bytes)
        byte[] cdb9A = new byte[16];
        cdb9A[0] = 0x9A;
        if (!SendScsiDataIn(handle, cdb9A, 512, out byte[] info9A))
            return;

        ushort chipId = (ushort)((info9A[4] << 8) | info9A[5]);
        if (chipId == 0x0000 || chipId == 0xFFFF)
            return;

        device.IsAlcorController = true;
        device.AlcorChipId = chipId;

        bool fwLoaded = info9A[0x2B] == 0xAA && info9A[0x2C] != 0;
        device.AlcorFirmwareLoaded = fwLoaded;
        if (fwLoaded)
        {
            device.AlcorBadBlocks = (chipId == 0x0C0E || chipId == 0xAA06)
                ? info9A[0x25]
                : info9A[0x25] * 4;
        }

        // CDB 0xFA 0x0E: Read Alcor extended chip rev & firmware version (512 bytes)
        byte[] cdbFA0E = new byte[16];
        cdbFA0E[0] = 0xFA;
        cdbFA0E[1] = 0x0E;
        if (SendScsiDataIn(handle, cdbFA0E, 512, out byte[] infoFA0E))
        {
            device.AlcorChipRev = infoFA0E[0x0B];
            uint fwVer;
            if (infoFA0E[6] >= 0xF0)
                fwVer = ((uint)infoFA0E[6] << 24) | ((uint)infoFA0E[4] << 16) | ((uint)infoFA0E[5] << 8) | infoFA0E[7];
            else if (infoFA0E[6] == 0x36)
                fwVer = ((uint)infoFA0E[6] << 24) | ((uint)infoFA0E[7] << 16) | ((uint)infoFA0E[4] << 8) | infoFA0E[5];
            else
                fwVer = ((uint)infoFA0E[6] << 8) | infoFA0E[7];

            device.AlcorFirmwareVersion = fwVer <= 0xFFFF ? $"{fwVer:X4}" : $"{fwVer:X8}";
        }

        device.AlcorControllerName = DecodeAlcorController(chipId, device.AlcorChipRev);

        // CDB 0xFA 0x00: Read NAND Flash ID table (512 bytes)
        byte[] cdbFA00 = new byte[16];
        cdbFA00[0] = 0xFA;
        cdbFA00[1] = 0x00;
        if (SendScsiDataIn(handle, cdbFA00, 512, out byte[] flashInfo))
        {
            for (int slot = 0; slot < 8; slot++)
            {
                int offset = slot * 16;
                byte[] fid = new byte[6];
                Array.Copy(flashInfo, offset, fid, 0, 6);
                if (fid.Any(b => b != 0x00 && b != 0xFF))
                {
                    device.NandFlashIdHex = string.Join(" ", fid.Select(b => b.ToString("X2")));
                    device.NandFlashVendor = fwLoaded
                        ? DecodeNandVendor(fid[0])
                        : $"{DecodeNandVendor(fid[0])} - ROM Boot Mode";
                    break;
                }
            }
        }
    }

    private static bool SendScsiDataIn(IntPtr handle, byte[] cdb, int transferLength, out byte[] data)
    {
        data = new byte[transferLength];
        IntPtr dataBufferPtr = Marshal.AllocHGlobal(transferLength);
        IntPtr sptdPtr = IntPtr.Zero;

        try
        {
            // Zero buffer
            for (int i = 0; i < transferLength; i++)
                Marshal.WriteByte(dataBufferPtr, i, 0);

            byte[] paddedCdb = new byte[16];
            Array.Copy(cdb, paddedCdb, Math.Min(cdb.Length, 16));

            var req = new SPTD_WITH_SENSE
            {
                Sptd = new SCSI_PASS_THROUGH_DIRECT
                {
                    Length = (ushort)Marshal.SizeOf<SCSI_PASS_THROUGH_DIRECT>(),
                    CdbLength = (byte)cdb.Length,
                    SenseInfoLength = 32,
                    DataIn = SCSI_IOCTL_DATA_IN,
                    DataTransferLength = (uint)transferLength,
                    TimeOutValue = 5,
                    DataBuffer = dataBufferPtr,
                    SenseInfoOffset = (uint)Marshal.OffsetOf<SPTD_WITH_SENSE>(nameof(SPTD_WITH_SENSE.SenseBuf)),
                    Cdb = paddedCdb
                },
                SenseBuf = new byte[32]
            };

            int reqSize = Marshal.SizeOf<SPTD_WITH_SENSE>();
            sptdPtr = Marshal.AllocHGlobal(reqSize);
            Marshal.StructureToPtr(req, sptdPtr, false);

            bool ok = DeviceIoControl(
                handle,
                IOCTL_SCSI_PASS_THROUGH_DIRECT,
                sptdPtr,
                (uint)reqSize,
                sptdPtr,
                (uint)reqSize,
                out _,
                IntPtr.Zero);

            if (!ok)
                return false;

            var result = Marshal.PtrToStructure<SPTD_WITH_SENSE>(sptdPtr);
            if (result.Sptd.ScsiStatus != 0)
                return false;

            Marshal.Copy(dataBufferPtr, data, 0, transferLength);
            return true;
        }
        finally
        {
            if (sptdPtr != IntPtr.Zero) Marshal.FreeHGlobal(sptdPtr);
            Marshal.FreeHGlobal(dataBufferPtr);
        }
    }

    public static string DecodeAlcorController(ushort chipId, byte rev)
    {
        string model = chipId switch
        {
            0xF700 => "AU6989SN-GTD / AU6998SN",
            0xF800 => "AU6989SN-GTE / AU6998SN",
            0xF900 or 0xFA00 => "AU6989SN-GTF / AU6998SN",
            0xF500 or 0xF502 => "AU6989SN-GTC / AU6998SN",
            0xF204 or 0xF206 => "AU6989SN-GTB / AU6998SN",
            0xF101 => "AU6989SNL-B / AU6998SNL",
            0xEF00 or 0xEF01 => "AU6989SN-GTA / AU6989SNL",
            0xEC05 or 0xEC07 => "AU6989SN-GT / AU6998SN",
            0xE509 or 0xE50B or 0xE50E or 0xE512 or 0xE802 or 0xEB02 => "AU6989SN / AU6998SN",
            0xE302 or 0xE304 or 0xE602 or 0xE603 => "AU6989AN / AU6998AN",
            0xE001 or 0xE101 or 0xE102 or 0xE103 or 0xE203 or 0xE204 => "AU6989N / AU6998N",
            0xCF02 or 0xCE01 or 0xCE02 or 0xCC01 or 0xCD03 => "AU6989 / AU6998",
            0xCB04 or 0xCB05 or 0xCB06 => "AU6987T / AU6990T",
            _ => "Alcor Controller"
        };

        return $"Alcor Micro {model} [{chipId:X4}-{rev:X2}]";
    }

    public static string DecodeNandVendor(byte vendorByte) => vendorByte switch
    {
        0x2C => "Micron Technology",
        0x89 => "Intel",
        0x98 => "Toshiba / Kioxia",
        0x45 => "SanDisk / Western Digital",
        0xEC => "Samsung",
        0xAD => "SK Hynix",
        0x9B => "YMTC",
        0xC8 => "GigaDevice / ESMT",
        0x01 => "Spansion",
        _ => $"Unknown (0x{vendorByte:X2})"
    };
}
