# UM010A (P/N KC99Y_A00) — Phần mềm Chẩn đoán, Gỡ Write-Protect & Cài đặt lại USB

Phần mềm desktop Windows (.NET 8 WinForms) dành riêng cho việc kiểm tra, gỡ khóa chống ghi (Write-Protect) và cài đặt/định dạng lại USB **Mentor Media UM010A (P/N KC99Y_A00 — Dell Recovery USB)**.

## Kết quả chẩn đoán thực tế trên USB đang cắm (`D:\`)

- **Ổ đĩa:** `D:\` (`\\.\PhysicalDrive2`, nhãn `WINDOWS`, FAT32, ~7.22 GB)
- **USB VID / PID:** `058F` / `6387` (`REV_0100`, SCSI Inquiry `Dell Recovery USB 8.07`)
- **Serial:** `MSFTNAKTM1UG08G210312AO2000047`
- **Chip điều khiển (đọc trực tiếp qua Alcor SCSI):** `Alcor Micro AU6989SN-GTD / AU6998SN [F700-80]`
- **Firmware hiện tại:** `FA221100`
- **NAND Flash ID:** `2C 64 64 3C A5 08` (**Micron Technology**)
- **Nguyên nhân Write-Protect:** `SCSI MODE SENSE(6)` trả về `WP = 1` (`Byte 2 = 0x80`) — **Khóa cứng ở tầng Firmware của chip Alcor** (do Dell/Mentor Media khóa từ nhà máy cho USB Recovery).

## Chức năng chính của phần mềm

1. **Chẩn đoán đa tầng tự động (Read-Only SCSI Pass-Through):**
   - Kiểm tra đồng thời Registry (`StorageDevicePolicies`), `IOCTL_DISK_IS_WRITABLE`, và cờ phần cứng `SCSI MODE SENSE(6) WP Bit`.
   - Đọc trực tiếp mã Chip, Firmware và NAND Flash ID từ chip Alcor Micro qua Win32 `IOCTL_SCSI_PASS_THROUGH_DIRECT`.
   - Xuất báo cáo chẩn đoán ra file `.txt`.
2. **Tab 1 — Gỡ khóa Windows & Format USB:**
   - Gỡ khóa Registry + chạy `DiskPart` (`attributes disk clear readonly`, `clean`, tạo phân vùng mới, format `FAT32`/`exFAT`/`NTFS` và gán lại ổ `D:\`).
   - Có **lớp bảo vệ an toàn**: chỉ cho phép thao tác trên thiết bị `InterfaceType = USB`, chặn tuyệt đối ổ cứng hệ thống (`C:\` / NVMe / SATA).
3. **Tab 2 — Tích hợp sẵn ALCOR U2 MP v21.12.02.00 (Mở khóa cứng `WP=1`):**
   - Phần mềm đã **tích hợp sẵn bộ `ALCOR_U2_MP_v21.12.02.00`** (`6989SN-GTC/GTD /GTE/TA`) trong thư mục `AlcorMP\` đi kèm bản build — không cần tải hay chọn thư mục thủ công.
   - Tự động sao lưu `AlcorMP.ini` ra `%LocalAppData%\UM010A-USB-Reset-Tool\Backups\` (không tạo file `.bak` bên trong thư mục `AlcorMP` để tránh lỗi kiểm tra toàn vẹn `VerifyCat.exe`), áp cấu hình chuẩn (`WriteProtect=0`, `SWWriteProtect=0`, `UFDMode=1`, `CDROMEnable=0`, `VID=058F`, `PID=6387`) và khởi chạy `AlcorMP.exe` quyền Administrator chỉ với 1 nút bấm.
   - Nút **Copy mã Chip + Flash ID** dùng cơ chế retry + Win32 Clipboard fallback (không còn lỗi `CLIPBRD_E_CANT_OPEN`), kèm hộp thoại copy dự phòng nếu Clipboard hệ thống đang bị khóa.
   - Sau khi `AlcorMP` báo **Xanh (Pass)**, rút USB ra cắm lại → bấm **Quét lại USB** (lúc này `SCSI WP = 0`) → qua **Tab 1** để Format thành USB bình thường.

## Cách build & chạy

> **Lưu ý khi clone từ GitHub:** Thư mục binary bên thứ ba `AlcorMP/` (~43 MB) được loại trừ khỏi repository qua `.gitignore`. Để build kèm bản tích hợp sẵn, tải gói `ALCOR_U2_MP_v21.12.02.00` (từ `https://www.usbdev.ru/files/alcor/alcormp/`) và giải nén vào thư mục `AlcorMP/` ngang cấp file `.csproj` (hoặc chọn trực tiếp thư mục đã giải nén qua nút **Chọn bản khác...** trong Tab 2).

```powershell
dotnet build -c Release
.\bin\Release\net8.0-windows\UM010A-USB-Reset-Tool.exe
```

Hoặc chạy chế độ chẩn đoán dòng lệnh (không chỉnh sửa USB):
```powershell
.\bin\Release\net8.0-windows\UM010A-USB-Reset-Tool.exe --diag-out report.txt
```
