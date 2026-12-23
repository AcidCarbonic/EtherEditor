# Ether Editor

Công cụ hỗ trợ dịch và biên tập bài viết Wikitext cho các wiki Fandom (Honkai: Star Rail, Genshin Impact, Zenless Zone Zero), viết bằng C# WPF (.NET Framework 4.8).

## Chức năng chính

- Tải mã nguồn bài viết từ Wiki EN và đăng lên Wiki VI bằng BotPassword (có kiểm tra trùng trang và xung đột chỉnh sửa).
- Hỗ trợ dịch nhanh Wikilink, Infobox, Bản mẫu và các đoạn văn bản qua CSDL ngoại tuyến và Từ điển ưu tiên.
- Tra cứu thuật ngữ nhanh, ghim từ vựng và đánh dấu cờ tra cứu theo từng dự án.
- Tạo hàng đợi dịch nhiều bài (hỗ trợ dán trực tiếp danh sách từ Navbox hoặc link Wiki).
- Xem trước giao diện Fandom (Dark / Light theme) và tự động lưu phiên làm việc.

## Sử dụng

Yêu cầu Windows 10/11 và .NET Framework 4.8.

1. Tải bản `.zip` ở mục Releases và giải nén.
2. Chạy `EtherEditorNative.exe`.
3. Ở màn hình chính, tải dữ liệu game cần dịch. Nếu muốn đăng bài trực tiếp lên Wiki VI, nhập BotPassword trong phần Cài đặt.

## Cấu trúc mã nguồn

```text
Ether-Editor/
├── EtherEditorNative.sln
├── src/
│   ├── EtherEditorNative.csproj
│   ├── App.xaml / App.xaml.cs
│   ├── MainWindow.xaml / MainWindow.xaml.cs
│   ├── Views/
│   ├── Backend/
│   ├── Themes/
│   └── assets/
├── data/
│   └── priority_glossary.json
└── gamedata/
    └── versions.json
```

Các thư mục `db/`, `saves/`, `user_data/`, `bin/`, `obj/`, `packages/` không nằm trên Git và sẽ tự tạo khi chạy.

## Build từ mã nguồn

Mở `EtherEditorNative.sln` bằng Visual Studio hoặc Rider để build, hoặc chạy lệnh:

```powershell
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe src\EtherEditorNative.csproj /p:Configuration=Release /t:Build
```

File thực thi nằm tại `bin\Release\EtherEditorNative.exe`.
