using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Precine.Desktop;

internal sealed class EmployeeApi : IDisposable
{
    private readonly HttpClient http;
    private readonly CancellationToken cancellationToken;
    internal SessionTables Tables { get; } = new();
    internal bool IsSessionEnded { get; private set; }
    internal event Action<EmployeeApiException>? SessionEnded;
    public Uri BaseAddress => http.BaseAddress!;
    public string? AccessToken => http.DefaultRequestHeaders.Authorization?.Parameter;
    private HashSet<string>? permissions;
    public void SetPermissions(IEnumerable<string> keys) => permissions = keys.ToHashSet(StringComparer.Ordinal);
    public bool Can(string key) => permissions?.Contains(key) ?? true;
    public EmployeeApi(CancellationToken cancellationToken = default)
    {
        this.cancellationToken = cancellationToken;
        var address = Environment.GetEnvironmentVariable("PRECINE_API_URL") ?? "http://127.0.0.1:5187";
        if (!Uri.TryCreate(address.TrimEnd('/') + "/", UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
            throw new ArgumentException("PRECINE_API_URL phải là địa chỉ HTTP/HTTPS hợp lệ.");
        http = new HttpClient { BaseAddress = uri, Timeout = TimeSpan.FromSeconds(20) };
    }
    public void SetToken(string? token)
    {
        IsSessionEnded = token is null;
        if (token != AccessToken || token is null) Tables.Clear();
        http.DefaultRequestHeaders.Authorization = token is null ? null : new AuthenticationHeaderValue("Bearer", token);
        if (token is null) SetPermissions([]);
    }
    public async Task<T?> SendAsync<T>(HttpMethod method, string path, object? body = null, long? revision = null, CancellationToken operationToken = default)
    {
        if (IsSessionEnded && path != "api/v1/auth/employees/login") throw new OperationCanceledException();
        var sessionToken = Tables.Token;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, operationToken, sessionToken);
        var requestToken = linked.Token;
        using var request = new HttpRequestMessage(method, path);
        if (body is HttpContent content) request.Content = content;
        else if (body is not null) request.Content = JsonContent.Create(body);
        if (revision.HasValue) request.Headers.TryAddWithoutValidation("If-Match", revision.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        using var response = await http.SendAsync(request, requestToken);
        requestToken.ThrowIfCancellationRequested();
        if (!response.IsSuccessStatusCode)
        {
            string code = "";
            string detail = "";
            try
            {
                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(requestToken));
                if (json.RootElement.TryGetProperty("code", out var property)) code = property.GetString() ?? "";
                if (json.RootElement.TryGetProperty("detail", out var d)) detail = d.GetString() ?? "";
                if (json.RootElement.TryGetProperty("affectedShowtimeIds", out var ids) && ids.ValueKind == JsonValueKind.Array)
                    detail += " • Suất bị ảnh hưởng: " + string.Join(", ", ids.EnumerateArray().Select(x => x.ToString()));
            }
            catch (JsonException) { }
            requestToken.ThrowIfCancellationRequested();
            var error = new EmployeeApiException(response.StatusCode, ErrorMessage(response.StatusCode, code) + (code.Length > 0 ? $" [{code}]" : "") + (detail.Length > 0 ? " " + detail : ""), code);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                // Shared table reads outlive their viewer, but never their authenticated session.
                if (operationToken == sessionToken)
                {
                    sessionToken.ThrowIfCancellationRequested();
                    SetToken(null);
                    if (SessionEnded is { } notify) { error.SessionHandled = true; notify(error); }
                }
                else Tables.Clear();
            }
            throw error;
        }
        requestToken.ThrowIfCancellationRequested();
        if (method != HttpMethod.Get)
        {
            if (path.StartsWith("api/v1/movies", StringComparison.Ordinal)) Tables.Movies.Invalidate();
            if (path.StartsWith("api/v1/booking/", StringComparison.Ordinal) && path.EndsWith("/payments", StringComparison.Ordinal)) Tables.Sales.Invalidate();
            if (path.StartsWith("api/v1/employees", StringComparison.Ordinal) || path.StartsWith("api/v1/roles", StringComparison.Ordinal) || path == "api/v1/auth/employees/me") Tables.Employees.Invalidate();
            if (path.StartsWith("api/v1/glasses/", StringComparison.Ordinal)) Tables.Transactions.Invalidate();
            if (path.StartsWith("api/v1/showtimes", StringComparison.Ordinal) || path.StartsWith("api/v1/rooms", StringComparison.Ordinal) || path.StartsWith("api/v1/movies", StringComparison.Ordinal)) { Tables.InvalidateSchedules(); Tables.Showtimes.Invalidate(); }
        }
        if (response.StatusCode == HttpStatusCode.NoContent) return default;
        var result = await response.Content.ReadFromJsonAsync<T>(requestToken);
        requestToken.ThrowIfCancellationRequested();
        return result;
    }
    private static string ErrorMessage(HttpStatusCode status, string code) => code switch
    {
        "INVALID_CREDENTIALS" => "Tên đăng nhập hoặc mật khẩu không đúng, hoặc tài khoản bị khóa.",
        "OLD_PASSWORD_INVALID" => "Mật khẩu hiện tại không đúng.",
        "USERNAME_EXISTS" => "Tên đăng nhập đã tồn tại.",
        "ROLE_NAME_TAKEN" => "Tên vai trò đã được sử dụng.",
        "ROLE_IN_USE" => "Vai trò vẫn đang được nhân viên sử dụng.",
        "ROLE_SYSTEM_LOCKED" => "Không được đổi tên hoặc xóa vai trò hệ thống.",
        "PERMISSION_ADMIN_ONLY" => "Quyền quản trị bắt buộc thuộc riêng vai trò Admin.",
        "LAST_ADMIN" => "Phải giữ ít nhất một Admin đang hoạt động.",
        "SELF_ROLE_CHANGE" => "Không được tự đổi vai trò của mình.",
        "SELF_DISABLE" => "Không được tự vô hiệu hóa chính mình.",
        "ROLE_NOT_FOUND" => "Vai trò không tồn tại; hãy tải lại danh sách.",
        "REVISION_CONFLICT" => "Tài khoản đã thay đổi. Tải lại danh sách trước khi sửa.",
        "GLASS_STOCK_REVISION_CONFLICT" => "Kho kính đã thay đổi. Tải lại kho trước khi xác nhận giao dịch mới.",
        "GLASS_BATCH_REVISION_CONFLICT" => "Đợt kính đã thay đổi. Tải lại chi tiết suất trước khi xác nhận.",
        "GLASS_RECONCILIATION_REQUIRED" => "Hao hụt thực tế thấp hơn số đã ghi nhận. Nhờ Admin/Manager đối chiếu và điều chỉnh liên kết đúng suất trước khi hoàn trả.",
        "GLASS_RETURN_ALREADY_COMPLETED" => "Suất này đã hoàn trả kính. Tải lại kết quả hoàn trả.",
        "GLASS_RETURN_NOT_ENDED" => "Chỉ được hoàn trả kính sau khi suất kết thúc.",
        "GLASS_STOCK_INSUFFICIENT" => "Kho không đủ kính để chuyển. Nhờ Admin/Manager kiểm tra số tồn.",
        "GLASS_BATCH_CLOSED" => "Đợt kính đã đóng sau hoàn trả; không được sửa hao hụt liên kết.",
        "IDEMPOTENCY_KEY_REUSED" => "Yêu cầu xác nhận khác với giao dịch đã gửi. Kiểm tra kết quả trước khi lập giao dịch mới.",
        "VALIDATION_ERROR" => "Dữ liệu không hợp lệ. Kiểm tra các trường đã nhập.",
        _ => status switch
        {
            HttpStatusCode.Unauthorized => "Phiên đăng nhập hết hạn hoặc tài khoản đã thay đổi. Vui lòng đăng nhập lại.",
            HttpStatusCode.Forbidden => "Tài khoản không có quyền thực hiện thao tác này.",
            HttpStatusCode.TooManyRequests => "Thao tác quá nhanh. Vui lòng thử lại sau một phút.",
            HttpStatusCode.Conflict => "Dữ liệu đã thay đổi. Vui lòng tải lại.",
            _ => $"Không thực hiện được yêu cầu (HTTP {(int)status})."
        }
    };
    public void Dispose() { IsSessionEnded = true; Tables.Dispose(); http.Dispose(); }
}
internal sealed class EmployeeApiException(HttpStatusCode status, string message, string code = "") : Exception(message)
{
    public HttpStatusCode Status { get; } = status;
    public string Code { get; } = code;
    internal bool SessionHandled { get; set; }
}
internal sealed record EmployeeToken(string AccessToken, string Role, bool MustChangePassword, DateTime ExpiresAtUtc);
internal sealed record EmployeeProfile(long Id, string Username, string Role, bool MustChangePassword, long RoleId = 0, string? RoleName = null, string[]? Permissions = null)
{
    public string? FullName { get; init; }
    public string? Email { get; init; }
    public string? PhoneNumber { get; init; }
    public DateOnly? DateOfBirth { get; init; }
    public string? Address { get; init; }
    public int ProfileRevision { get; init; } = 1;
    public bool Has(string key) => Permissions?.Contains(key, StringComparer.Ordinal) == true;
}
internal sealed record EmployeeRow(long Id, string Username, string Role, bool IsActive, bool MustChangePassword, int Revision, long RoleId = 0, string? RoleName = null)
{
    public string? FullName { get; init; }
    public string? Email { get; init; }
    public string? PhoneNumber { get; init; }
    public DateOnly? DateOfBirth { get; init; }
    public string? Address { get; init; }
    public int ProfileRevision { get; init; } = 1;
}
internal sealed record RoleRow(long Id, string Name, bool IsSystem, int Revision, string[] Permissions, int EmployeeCount)
{
    public override string ToString() => Name;
}
internal sealed record PermissionRow(string Key, string Group, string Label, string Description, bool IsSensitive, bool AdminOnly, string Operation = "special");
internal sealed record EmployeePage(int Total, int Page, int PageSize, List<EmployeeRow> Items);
