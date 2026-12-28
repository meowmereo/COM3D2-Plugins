# Edit Accelerator 2.1.0

Plugin BepInEx cho COM3D2 JP 2.x x64, Unity 5.6, bản **ShortMenuLoader 1.5.9 trong CMI 2.6.5**. Chỉ thay đổi runtime khi nạp danh mục Maid Edit, không đụng đến model, thư viện Mod, preset hay save. Không hứa tăng FPS hay rút ngắn màn hình khởi động.

## Dùng và hoàn tác

- DLL duy nhất trong game: `BepinEx/plugins/COM3D2.EditAccelerator.dll`.
- Khi game tắt, có thể đổi `BepinEx/config/local.com3d2.editaccelerator.cfg`. Mặc định `Enabled = true`, `FastMenus = true`, `PreloadIcons = 0`. Phải khởi động lại sau khi đổi.
- `0`: chỉ lập bảng đường dẫn texture, nạp icon khi được yêu cầu và giữ cache texture của SML. Lần đầu vào một tab nhiều item có thể chậm hơn. Số dương, ví dụ `2048`: nạp trước tối đa bấy nhiêu khóa icon khác nhau, theo thứ tự SML. `-1`: hàng đợi gốc. Không bật lại nếu chính SML đã tắt IconPreloader.
- So sánh với SML: đặt `FastMenus = false`, `PreloadIcons = -1` và `StreamIcons = false`. Vẫn ghi thời gian. Để tắt hẳn đặt `Enabled = false` hoặc khi game tắt chuyển DLL ra khỏi `BepinEx`. Không xóa cache.
- Sau khi thay mod hãy mở lại game để tránh texture cũ do chính SML giữ giữa các lần Edit. Tránh chép/xóa file khi game đang nạp.

## Tối ưu tab ở v2

- `[Tabs] StreamIcons = true`: bật cho lưới item và màu từ `Threshold = 64` phần tử nguồn. Không thay lưới set/preset, slider hoặc popup nhóm. Đặt `false` để quay về cách mở tab của v1 nhưng giữ profiler.
- Giữ các nút và dữ liệu `ButtonEdit` cho bộ lọc AlternativeEditMenuFilter, chọn item, tooltip và thứ tự NGUI. Chỉ ảo hóa lớp icon: trong lúc dựng nút, dùng một sprite trống chung thay cho đọc từng texture. Sau khi lưới xếp lại, ưu tiên vùng nhìn thấy, sau 150 ms đứng yên nạp thêm các hàng bên cạnh. Nếu kéo thanh cuộn xa, có thể thấy ô trống thoáng qua. Giữ tối đa 256 sprite nhàn rỗi do plugin tạo, không xóa texture của game/SML. Không phải giới hạn RAM cho toàn bộ game.
- `BudgetMs = 4` và `IconsPerFrame = 12`: hạn mức mềm trên luồng Unity và số icon tối đa mỗi frame cho cả hai lưới. Một icon tốn hơn ngân sách vẫn được xử lý xong. Có thể tăng BudgetMs lên 6 nếu muốn hiện nhanh hơn và chấp nhận khựng ngắn.
- `PoolLimit = 512`: tối đa số nút chờ tái sử dụng mỗi lưới trong phiên Edit; đặt 0 nếu cần tương thích plugin sửa button. Không cần chỉnh `ShortMenuLoader.cfg`.
- `Profile = true`: log tab lớn vào `BepinEx/EditTabs.csv`. `build_ms` đo xử lý đồng bộ trong UpdatePanel, có thể gồm cả lưới màu bên trong. `elapsed_ms` ở dòng `viewport` tính từ lúc bắt đầu dựng đến khi xử lý hết vùng hiển thị và biên đệm đầu tiên, không phải thời điểm GPU vẽ xong. `icon_ms` là tổng thời gian gắn icon trong đó; `icons` gồm cả icon biên. `built` chỉ đo dựng xong, không có bước streaming. Không cộng thời gian các hàng với nhau. Tab bị đóng ngay hoặc không hiển thị có thể không có dòng log.

## Đo

`BepinEx/EditAccelerator.csv` thêm một hàng khi SML báo `Loading completely done`. Xem `BepinEx/LogOutput.log` nếu không có hàng mới. `scan_ms`, `worker_ms` là thời lượng; `begin_ms`, `vanilla_ms`, `mods_ms`, `all_ms`, `done_ms` là mốc tích lũy từ đồng hồ SML, không cộng lại. `done_ms` không phải từ lúc nhấn nút đến khi mọi tab hiện icon. `managed_MiB` chỉ đo heap managed tại mốc này, không phải RAM đỉnh hay VRAM. `items` là item mod có icon trước khi gộp vào UI, `checked` là số khóa đã có trong cache, `reparsed` là số stub mới/thay thế. `-1` ở số đo là không thu được. `utc` là thời gian UTC.

## Cách hoạt động

- Harmony chỉ nhắm đúng MVID của SML. Khi khác build hoặc không khớp hook lúc cài, plugin bỏ patch của chính nó. Không patch toàn cục `System.IO`, Unity hay bản dịch.
- Trên Windows, tối đa bốn luồng đọc thư mục một lượt bằng Win32, sau đó ghép theo thứ tự Mono. Nếu gặp lỗi hay junction con thì dùng lại phép quét SML. Không lưu chỉ mục đường dẫn qua phiên.
- Thay hàng đợi `Dictionary.FirstOrDefault()` + xóa từng phần tử bằng duyệt tuyến tính. Vẫn giữ các tên biến thể trong bảng override; không đọc nội dung khi parser chắc chắn loại bỏ. Tạo white texture placeholder trên luồng Unity. Dùng nguyên parser, so mtime và JSON của SML; không ghi lại nếu đủ khóa và không thay stub. Dùng lại Regex gần nhất của bộ lọc màu trên cùng luồng.
- Không thêm cache nhị phân hoặc tự hủy texture Unity. Giữ tương thích với việc cập nhật mod và những plugin khác đang giữ tham chiếu.

## Build và kiểm tra ngoài game

Từ thư mục gốc của repo, dùng Windows x64, PowerShell 7, Python x64 và compiler .NET Framework đi kèm Windows. Chỉ đường dẫn game một lần như trong [README chung](../README.md):

```powershell
.\build.ps1 EditAccelerator -Test
python tools\mono.py EditAccelerator stock compare
.\build.ps1 EditAccelerator -Install
```

Harness chạy Mono của game trong tiến trình riêng, không mở save. Dùng Harmony, DLL và cache thật. Ở nhánh stock, Mono.Cecil chỉ thay getter `Texture2D.whiteTexture` bằng null trong bản **trong RAM** do không có graphics context. So SHA-256 đã sắp theo tên file của key, RID, tên, mô tả, loại, priority, thông tin màu và icon. Không kiểm tra thứ tự hiển thị cuối cùng bằng hash. Bộ test đầy đủ cần có item wear và không có lỗi parse. Được phép thêm hay xóa mod từ lần Edit trước, nhưng không đổi mod giữa hai lệnh kiểm tra.

## Bản 2.1.0: bỏ các lượt dò lặp

`Lookups.cs` sửa ba chỗ ShortMenuLoader 1.5.9 dò lại cho từng món: vị trí món gốc trong danh mục, bộ màu theo mẫu tên, và ảnh có trong file nén hay không (chỉ nhớ ảnh đã tìm thấy, trong một phiên chơi). Mỗi chỗ hỏng thì tự tắt, phần còn lại vẫn chạy.

Đo ngày 24/12/2026 trong bản game riêng (maid mặc định, 22.847 món gốc, 54.927 món mod; không có các plugin khác), từ lúc cảnh Edit xuất hiện đến khi nạp xong: bản 2.0.0 29,2 s; bản 2.1.0 8,8 s. 68.901 món trong các tab giống hệt về tên, nhóm, màu; món cùng độ ưu tiên có thể đổi chỗ, bản cũ cũng vậy tùy phần nào nạp xong trước.
