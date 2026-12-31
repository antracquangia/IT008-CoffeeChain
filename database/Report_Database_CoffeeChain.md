# CoffeeChainDb · SQL Server

[Hướng dẫn chạy WPF](../README-WPF.md) · [Cấu trúc và nâng cấp](CoffeeChain_Database.sql) · [Dữ liệu mẫu](SeedData.sql)

![Quan hệ giữa bảy bảng CoffeeChain](CoffeeChain_ERD.png)

PK là khóa chính, FK là khóa ngoại. Dấu hỏi và đường nét đứt chỉ thành phần có thể để trống. Đường màu nâu chỉ quan hệ giữa báo cáo với các đơn và chi phí. Hai khóa ngoại này ghép ReportId với BranchId để một chi nhánh không thể gắn dữ liệu vào báo cáo của nơi khác.

## Bảng và ràng buộc

| Bảng | Dữ liệu và quy tắc |
|---|---|
| Branches | Id, Name, Address. Khi tạo chi nhánh mới, ứng dụng tạo tài khoản Staff trong cùng giao dịch. |
| Users | Username duy nhất, PasswordHash lưu PBKDF2 với salt riêng. Role ADMIN có BranchId rỗng. Role STAFF bắt buộc có BranchId. Mỗi chi nhánh tối đa một tài khoản Staff. |
| Products | Tên, CurrentPrice, IsActivate, Photo, Illustration và DailyLimit. Ảnh tải lên dùng varbinary(max). Illustration chọn ảnh gốc khi chưa đổi. |
| Orders | BranchId, PaidAt, PaidBy, TotalAmount, ReportId. Đơn đã thanh toán có ReportId trống là đơn chờ gửi. |
| OrderItems | OrderId, ProductId, ProductName, UnitPrice, Quantity. Mỗi dòng ghi nhận tên và đơn giá khi bán. Số lượng phải dương. |
| ShiftReports | BranchId, WorkDate, SentAt, SentBy, StaffCount, Wage, Note. Mỗi lần gửi tạo một báo cáo. SentBy, StaffCount, Wage để trống cho dữ liệu mẫu hoặc nhập từ phiên bản cũ. |
| Expenses | BranchId, ReportId, ExpenseDate, Category, Amount, Note và UpdatedAt. Chỉ ghi khoản dương. Một khoản chi luôn thuộc một báo cáo. |

## Luồng cập nhật

- Staff đăng nhập và làm việc tại chi nhánh được gán trong Users. Ngày kinh doanh dùng múi giờ Việt Nam. Hạn mức bán mỗi ngày lấy từ DailyLimit và cộng phần điều chỉnh 0–3 món tùy chi nhánh cho tám món mẫu. Chỉ trừ các đơn do Staff thực sự thanh toán, kể cả đơn đang chờ gửi.
- Khi thanh toán, ứng dụng kiểm tra lại tên, giá, trạng thái bán và số lượng còn lại. Đơn và các dòng hàng cùng được ghi trong một giao dịch. Tổng tiền bằng tổng Quantity × UnitPrice.
- Khi gửi báo cáo, ứng dụng kiểm tra bộ mã đơn chờ cùng ngày và mã báo cáo gần nhất, sau đó ghi ShiftReports, gắn Orders và thêm Expenses trong giao dịch Serializable. Hai lần gửi đồng thời cùng một bản chỉ được ghi nhận một lần. Báo cáo chỉ có chi phí vẫn hợp lệ.
- STAFF bằng số người × đơn giá chung. Các khoản RENT, ELECTRICITY, WATER có thể chỉnh trước khi gửi. Lợi nhuận ước tính bằng doanh thu trừ tổng chi phí. Dashboard chỉ lấy đơn có ReportId và chi phí đã gửi, tổng hợp độc lập để không nhân đôi số tiền.
- Admin quản lý thực đơn và thông tin chi nhánh. Ngừng bán thay đổi IsActivate. Đơn cũ giữ ProductName và UnitPrice. Chỉ xóa món chưa có giao dịch. Khi xóa chi nhánh có xác nhận, các dòng hàng, đơn, chi phí, báo cáo, tài khoản Staff và chi nhánh được xóa trong một giao dịch.

## Nâng cấp

Sao lưu trước khi chạy. Script giữ sáu bảng gốc, thêm cột, khóa và ShiftReports. Dữ liệu đã tồn tại được nhóm thành một báo cáo lịch sử theo chi nhánh và ngày. Giá cũ lấy từ OrderItems.UnitPrice. Nếu trước đây tên món đã thay đổi thì chỉ có thể lấy tên còn lưu trong Products trước nâng cấp.

Có thể chạy lại script trên schema đã cập nhật. Đơn chờ gửi vẫn giữ trạng thái chờ. SeedData.sql chỉ tạo dữ liệu mẫu khi cả Branches và Products đều trống. Tài khoản và mật khẩu được tạo qua màn hình thiết lập của WPF.
