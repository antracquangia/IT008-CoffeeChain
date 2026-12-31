# CoffeeChain · Admin và Staff

Ứng dụng WPF trên Windows x64. Mở hai phiên trên cùng máy để thử bán hàng tại chi nhánh và theo dõi báo cáo trên tài khoản Admin.

## 1. Chạy thử

- **Bản đã đóng gói** — Giải nén cả thư mục và mở `CoffeeChain.exe`. Gói này đã kèm .NET. Máy cần có SQL Server hoặc SQL Server Express LocalDB.
- **Mã nguồn** — Dùng Visual Studio hỗ trợ .NET 10 với workload .NET desktop development. Mở `LoginPage/LoginPage.slnx`, chọn `LoginPage` làm startup project rồi nhấn F5. Giữ thư mục `database` bên cạnh `LoginPage` để dự án nhúng được SQL.

Có thể chạy từ thư mục gốc chứa hướng dẫn này bằng PowerShell.

```powershell
dotnet run --project LoginPage/LoginPage/LoginPage.csproj -c Release
```

### Máy chưa có dữ liệu

1. Chọn **Thiết lập lần đầu** và chọn đúng máy chủ. Mặc định là `(localdb)\MSSQLLocalDB`. Nếu cần, cài SQL Server Express LocalDB trong Visual Studio Installer. Máy đã có SQL Express có thể chọn `.\SQLEXPRESS`.
2. Giữ tên `admin` hoặc nhập tên quản trị riêng. Đặt hai mật khẩu khác nhau cho Admin và nhóm Staff mẫu, mỗi mật khẩu từ 8 đến 128 ký tự.
3. Bấm **Khởi tạo và đăng nhập**. Tài khoản Windows phải có quyền tạo database. Ứng dụng tạo CoffeeChainDb, 6 chi nhánh, 8 sản phẩm và 90 ngày dữ liệu mẫu. Chờ quá trình khởi tạo xong trước khi mở phiên thứ hai.
4. Đăng nhập Staff bằng mật khẩu ban đầu. Tên đăng nhập xác định vai trò và chi nhánh. Bản WPF không dùng mật khẩu demo của HTML.

| Tên đăng nhập | Chi nhánh |
|---|---|
| staff01 | Quận 1 |
| staff02 | Thảo Điền |
| staff03 | Bình Thạnh |
| staff04 | Phú Nhuận |
| staff05 | Bình Dương |
| staff06 | Quận 10 |

Mật khẩu Staff chung chỉ dành cho lần tạo dữ liệu mẫu. Đổi riêng trước khi giao tài khoản qua **Chi nhánh → Thao tác → Chỉnh sửa**. Với chi nhánh mới, đặt mật khẩu ngay khi tạo. Mã tài khoản hiển thị dưới tên chi nhánh.

### Đã có bản Admin cũ

Sao lưu CoffeeChainDb trước khi nâng cấp. Đăng nhập bằng tài khoản Admin hiện có. Ứng dụng tự nâng cấp cấu trúc của phiên bản Admin cũ trong giao dịch SQL. Tài khoản SQL cần quyền cập nhật cấu trúc. Có thể chạy thủ công `database/CoffeeChain_Database.sql` trong SSMS. Sau đó vào **Chi nhánh → Thao tác → Chỉnh sửa** và nhập mật khẩu để kích hoạt Staff cho từng chi nhánh. Tên món của giao dịch cũ được điền theo tên hiện có khi nâng cấp. Đơn mới lưu tên và giá ngay lúc thanh toán.

### Kết nối từ nhiều máy

Hai phiên phải dùng cùng database. LocalDB phù hợp khi chạy trên cùng một máy và cùng tài khoản Windows. Để nhiều máy dùng chung, đặt biến môi trường `COFFEECHAIN_SQL` trỏ tới một SQL Server chung trước khi mở ứng dụng. Ví dụ với xác thực Windows và chứng thư máy chủ hợp lệ, thay tên máy chủ bằng tên thực tế.

```powershell
$env:COFFEECHAIN_SQL = 'Server=sql.example.local;Database=CoffeeChainDb;Integrated Security=True;Encrypt=True;TrustServerCertificate=False'
```

## 2. Thử luồng bán hàng và báo cáo

1. Mở Admin và Staff ở hai cửa sổ. Chọn **Hôm nay** trên Admin và ghi lại tổng doanh thu. Dữ liệu lịch sử mẫu đã có trên cả hai màn hình.
2. Dùng Staff chọn món, điều chỉnh số lượng và xác nhận đã thu tiền. Hóa đơn được lưu trong SQL ngay. Admin chưa thấy doanh thu này.
3. Mở **Báo cáo ca**. Giá công là 150.000 ₫/người/ca. Lần gửi đầu của mỗi ngày có sẵn 3 nhân viên, 250.000 ₫ mặt bằng, 60.000 ₫ tiền điện, 20.000 ₫ tiền nước. Sửa số người thành 4 để kiểm tra tổng chi phí 930.000 ₫. Có thể gửi riêng chi phí.
4. Chọn **Gửi báo cáo** và xác nhận. Xem **Lịch sử** bên Staff. Bên Admin mở **Báo cáo đã nhận** hoặc nhấn **F5**, chọn **Chi tiết** để đối chiếu hóa đơn, ghi chú, tiền công và lợi nhuận. Các lần gửi tiếp theo trong ngày khởi đầu với chi phí 0 để tránh tính trùng.
5. Trong **Sản phẩm & thực đơn**, chọn **Thao tác** để sửa, ngừng bán, mở lại hoặc xóa món chưa bán. Chọn ảnh JPG, PNG hoặc BMP tối đa 10 MB. Ảnh được lưu trong SQL. Màn hình bán hàng kiểm tra cập nhật sau mỗi 8 giây hoặc khi nhấn F5. Nếu có thay đổi ngay lúc thanh toán, hệ thống yêu cầu kiểm tra lại đơn.
6. Tạo thử một chi nhánh rồi xóa. Cảnh báo xóa bao gồm tài khoản, báo cáo và giao dịch của mọi kỳ. Việc này xóa vĩnh viễn sau khi xác nhận.

Đơn đã trả tiền và báo cáo đã gửi vẫn còn sau khi đóng ứng dụng. Giỏ hàng, số tiền và ghi chú đang sửa trước khi gửi chỉ giữ trong phiên làm việc. Phân quyền Admin và Staff áp dụng qua ứng dụng. Mô hình kết nối SQL trực tiếp phù hợp cho bài thực hành trên máy tin cậy.

## 3. Mã nguồn và kiểm thử

- `LoginPage/CoffeeChain.Core` chứa Model, ViewModel, ICommand và truy vấn SQL với tham số.
- `LoginPage/LoginPage` chứa Window, UserControl, ResourceDictionary, DataTemplate, Style, Trigger và biểu đồ WPF.
- `database` chứa SQL, ERD và mô tả dữ liệu. Khi biên dịch, schema và seed được nhúng vào CoffeeChain.Core.
- `tests/Checks` chứa kiểm thử công thức và luồng tích hợp. Chạy lệnh dưới đây để kiểm tra nhanh. Để chạy cả phần SQL, đặt `COFFEECHAIN_TEST_SQL` thành chuỗi kết nối đến instance kiểm thử trống, database đích CoffeeChainDb. Kiểm thử từ chối chạy nếu database đã tồn tại.

```powershell
dotnet run --project tests/Checks -c Release
dotnet publish LoginPage/LoginPage/LoginPage.csproj -c Release -r win-x64 --self-contained true -o publish
```
