using System.Net;

namespace Precine.Desktop;

internal sealed record OperationResult(string Title, string Message)
{
    internal const string Success = "Thành công";
    internal const string Denied = "Không thể thực hiện";
    internal const string Invalid = "Dữ liệu không hợp lệ";
    internal const string Conflict = "Xung đột dữ liệu";
    internal const string Error = "Không thực hiện được thao tác";

    internal static string TitleFor(EmployeeApiException error) => error.Code is
        "ROLE_SYSTEM_LOCKED" or "PERMISSION_ADMIN_ONLY" or "LAST_ADMIN" or "SELF_ROLE_CHANGE" or "SELF_DISABLE" or "SHOWTIME_NOT_OPEN" or "GLASS_RETURN_NOT_ENDED" or "GLASS_BATCH_CLOSED"
        ? Denied : error.Status switch
    {
        HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized => Denied,
        HttpStatusCode.Conflict => Conflict,
        HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity => Invalid,
        _ => Error
    };

    internal void Show(Form owner)
    {
        if (owner.IsDisposed || owner.Disposing) return;
        using var dialog = new ReadOnlyDetailDialog(Title, Title) { Name = "operationResultDialog", Text = Title, ClientSize = new Size(600, 240), MinimumSize = new Size(480, 220) };
        dialog.Field("operationResultMessage", "Kết quả", Message);
        dialog.ShowDialog(owner);
    }
}
