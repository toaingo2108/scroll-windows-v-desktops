# Scroll Windows Virtual Desktops

Roll the mouse wheel inside an area of the screen to switch virtual desktops.
See https://medium.com/p/cbb659435849 for the background.

## Cách dùng (Windows 10/11)

1. Nhấp đúp `ScrollDesktops.exe`. Không cần cài thêm gì. Biểu tượng xuất hiện cạnh đồng hồ.
2. Đưa chuột vào góc trên bên trái màn hình rồi lăn: lăn xuống sang desktop bên phải, lăn lên về bên trái.
   (Cần có ít nhất 2 desktop; tạo thêm bằng `Win+Ctrl+D`.)
3. Nhấn chuột phải vào biểu tượng để:
   - bật/tắt
   - đổi vùng cuộn: góc trên trái, cạnh trên, taskbar, hoặc tự kéo chọn
   - chạy cùng Windows
   - mở / nạp lại cấu hình, thoát

Cấu hình được lưu trong `config.json` cạnh file exe (tự tạo ở lần chạy đầu).
`cooldownMs` là khoảng nghỉ tối thiểu giữa hai lần chuyển.

Lưu ý:

- Windows SmartScreen có thể cảnh báo khi chạy file exe tải từ máy khác (file chưa ký số):
  chọn **More info → Run anyway**.
- Khi cửa sổ đang chọn chạy bằng quyền Administrator, Windows không cho chương trình thường
  nhận sự kiện chuột; muốn dùng cả lúc đó thì chạy exe bằng quyền Administrator.

## Build

Chạy `build.cmd`. Dùng trình biên dịch C# có sẵn trong Windows, kết quả nằm ở `dist\ScrollDesktops.exe`.

## Bản Python

`scroll-desktops.py` là bản gốc:

```sh
pip install -r requirements.txt
python scroll-desktops.py
```
