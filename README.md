# Scroll Windows Virtual Desktops

Roll the mouse wheel inside an area of the screen to switch virtual desktops.
See https://medium.com/p/cbb659435849 for the background.

## Cách dùng (Windows 10/11)

1. Nhấp đúp `ScrollDesktops.exe`. Không cần cài thêm gì. Biểu tượng xuất hiện cạnh đồng hồ.
2. Đưa chuột vào góc trên bên trái màn hình rồi lăn: lăn xuống sang desktop bên phải, lăn lên về bên trái.
   (Cần có ít nhất 2 desktop; tạo thêm bằng `Win+Ctrl+D`.)
3. Nhấn chuột phải vào biểu tượng để:
   - bật/tắt
   - chọn vùng cuộn (bật được nhiều vùng, có dấu tích): góc trên trái, cạnh trên, taskbar, và các vùng tự kéo chọn
   - chạy cùng Windows
   - mở / nạp lại cấu hình, thoát

Lần chạy đầu, chương trình tự chép vào `%LOCALAPPDATA%\ScrollDesktops` và tạo lối tắt trong Start menu,
nên có thể xoá file exe đã tải về. Cấu hình là `config.json` trong thư mục đó (menu **Mở file cấu hình**).
`cooldownMs` là khoảng nghỉ tối thiểu giữa hai lần chuyển. Muốn gỡ: menu **Gỡ cài đặt**.

Chương trình tự kiểm tra GitHub Releases khi khởi động và mỗi 6 giờ, tải bản mới và tự khởi động lại.

Lưu ý:

- Windows SmartScreen có thể cảnh báo khi chạy file exe tải từ máy khác (file chưa ký số):
  chọn **More info → Run anyway**.
- Khi cửa sổ đang chọn chạy bằng quyền Administrator, Windows không cho chương trình thường
  nhận sự kiện chuột; muốn dùng cả lúc đó thì chạy exe bằng quyền Administrator.

## Build

Chạy `build.cmd`. Dùng trình biên dịch C# có sẵn trong Windows, kết quả nằm ở `dist\ScrollDesktops.exe`.

## Phát hành bản mới

1. Tăng số phiên bản ở `AssemblyVersion` và `AssemblyFileVersion` trong `app\ScrollDesktops.cs`.
2. Commit và push.
3. Chạy `.\release.ps1` (cần `gh` đã đăng nhập).

## Bản Python

`scroll-desktops.py` là bản gốc:

```sh
pip install -r requirements.txt
python scroll-desktops.py
```
