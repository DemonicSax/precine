# Precine

Precine là ứng dụng quản lý và đặt vé rạp chiếu phim. Khách dùng website để tra lịch, chọn ghế và đặt vé. Nhân viên dùng WinForms để bán vé tại quầy, quản lý lịch chiếu, theo dõi giao dịch và quản lý kính 3D theo quyền được cấp. Hai giao diện dùng chung API và dữ liệu. Thanh toán trong môi trường thử nghiệm là mô phỏng.

## Yêu cầu

- Windows x64 để chạy WinForms.
- .NET SDK theo phiên bản trong `global.json` và .NET Desktop Runtime 10.
- Node.js 22.12 trở lên hoặc 24 và npm.
- MariaDB tương thích, chẳng hạn MariaDB 10.4.32 trong XAMPP đã dùng với dự án.

## Chạy cục bộ

1. Bật MySQL trong XAMPP hoặc khởi động MariaDB. Tạo một cơ sở dữ liệu mới dành cho phát triển. Sao chép `src/Precine.Api/appsettings.Local.example.json` thành `appsettings.Local.json` trong cùng thư mục. Điền tên cơ sở dữ liệu, cổng và thông tin đăng nhập MariaDB theo máy. Không commit file cấu hình local.
2. Cấu hình hai khóa ký JWT riêng bằng các biến `Auth__Employee__SigningKey` và `Auth__Customer__SigningKey` trong terminal chạy API. Mỗi khóa là chuỗi Base64 của ít nhất 32 byte ngẫu nhiên. Giữ các khóa ngoài Git.
3. Từ thư mục gốc, áp dụng migration cho cơ sở dữ liệu mới.

   ```powershell
   dotnet run --project src/Precine.Api -- --migrate
   ```

4. Để tạo dữ liệu và tài khoản thử trong cơ sở dữ liệu riêng, đặt `DemoMode` thành `true` trong cấu hình local rồi chạy lệnh dưới đây. Tài khoản thử do bộ seed `DemoDataSeeder` cung cấp, chỉ dùng cục bộ.

   ```powershell
   dotnet run --project src/Precine.Api -- --seed-demo
   ```

5. Chạy API ở địa chỉ mặc định mà WinForms và web sử dụng. Kiểm `http://127.0.0.1:5187/health/live`.

   ```powershell
   dotnet run --project src/Precine.Api --no-launch-profile -- --urls http://127.0.0.1:5187
   ```

6. Mở hai terminal riêng để chạy WinForms và web.

   ```powershell
   dotnet run --project src/Precine.Desktop
   ```

   ```powershell
   cd src/precine-web
   npm ci
   npm run dev
   ```

   Mở địa chỉ Vite hiển thị trong terminal. Khi dùng cổng API khác, đặt `PRECINE_API_URL` trong terminal WinForms và web trước khi chạy.

## Cấu trúc

| Thư mục | Vai trò |
|---|---|
| `src/Precine.Api` | ASP.NET Core Minimal API, xác thực và tài nguyên tĩnh |
| `src/Precine.Core` | Mô hình và các quy tắc nghiệp vụ |
| `src/Precine.Infrastructure` | EF Core, migration và các dịch vụ lưu trữ |
| `src/Precine.Desktop` | Ứng dụng WinForms cho nhân viên |
| `src/precine-web` | Website React và TypeScript |
