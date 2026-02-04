# SyncToServer Tray – Ứng dụng đồng bộ file chạy trên taskbar

Ứng dụng chạy ở **khay hệ thống (system tray)**. Chuột phải vào icon để:
- **Chọn folder đồng bộ** – chọn thư mục cần đồng bộ lên server (lưu vào `appsettings.json`)
- **Đồng bộ ngay** – chạy đồng bộ một lần
- **Mở folder nguồn** – mở thư mục đang đồng bộ trong Explorer
- **Thoát** – tắt ứng dụng

## Yêu cầu

- Windows, .NET 8
- Đã cấu hình server (DestServer, credentials trong DB hoặc appsettings) – dùng chung cấu hình với syncToServer

## Build và cài đặt

1. Mở PowerShell tại thư mục `SyncToServerTray`.
2. Chạy:

```powershell
.\build-and-install.ps1
```

Cài đặt mặc định vào `%LOCALAPPDATA%\SyncToServerTray` và tạo shortcut trong Start Menu.

**Tùy chọn:**

```powershell
# Thêm shortcut Desktop
.\build-and-install.ps1 -CreateDesktopShortcut

# Tự chạy khi đăng nhập Windows
.\build-and-install.ps1 -AddToStartup

# Cài vào thư mục khác
.\build-and-install.ps1 -InstallDir "C:\Tools\SyncToServerTray"
```

## Cấu hình

File `appsettings.json` (cùng thư mục với exe) dùng chung format với **syncToServer**:
- **SourcePath**: có thể để trống, sau đó chọn folder qua menu "Chọn folder đồng bộ" (sẽ ghi đè vào file).
- **ServerIp**, **DatabaseConnectionString**: dùng để lấy DestServer và network credentials từ DB.

Chi tiết xem README trong thư mục `syncToServer`.

## Chạy thủ công

Sau khi cài đặt, chạy `SyncToServerTray.exe` (từ Start Menu hoặc thư mục cài). Icon sẽ xuất hiện ở khay hệ thống (có thể ẩn trong mũi tên ^).
