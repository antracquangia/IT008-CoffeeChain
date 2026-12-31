using Microsoft.Data.SqlClient;

namespace LoginPage.Data;

public static class Failure
{
    public static string Describe(Exception e) => e switch
    {
        SqlException { Number: 4060 or 208 } => "Chưa có CoffeeChainDb hoặc thiếu bảng. Kiểm tra máy chủ và chọn Thiết lập lần đầu.",
        SqlException { Number: 1205 } => "Dữ liệu đang được cập nhật. Hãy thử lại.",
        SqlException { Number: 229 or 262 } => "Tài khoản SQL chưa đủ quyền để thực hiện thao tác này.",
        SqlException { Number: 207 } => "Kiểm tra cấu trúc SQL và cột Products.IsActivate.",
        SqlException { Number: 2 or -2 or 26 or 40 or 50 or 53 or -1983577846 } => "Không kết nối được SQL Server. Kiểm tra máy đã cài LocalDB hoặc SQL Server và chọn đúng máy chủ.",
        SqlException ex => $"Không thực hiện được yêu cầu SQL ({ex.Number}). Kiểm tra máy chủ và kết nối.",
        ArgumentException or InvalidOperationException => e.Message,
        _ => "Không thể hoàn tất thao tác. Vui lòng kiểm tra dữ liệu và thử lại."
    };
}
