using System.Text.Json.Nodes;

namespace Precine.Desktop;

internal sealed partial class GlassManagementForm
{
    private void DetailsAction(DataGridView grid, string name, Func<JsonObject, Task> view, string? permission = null)
    {
        bool Allowed() => permission is null || Api.Can(permission);
        Task ViewSelected() => Allowed() && grid.CurrentRow is { Selected: true, Tag: JsonObject row } ? view(row) : Task.CompletedTask;
        Button details = null!;
        details = Button(name, "Xem chi tiết", async () =>
        {
            await ViewSelected();
            // A detail GET can complete after the original Click event has returned.
            if (!IsDisposed && IsHandleCreated && !details.IsDisposed)
                BeginInvoke(new Action(() => { if (!details.IsDisposed && !busy) details.Focus(); }));
        });
        void UpdateAction() => details.Enabled = Allowed() && grid.CurrentRow is { Selected: true, Tag: JsonObject };
        grid.SelectionChanged += (_, _) => UpdateAction(); grid.CurrentCellChanged += (_, _) => UpdateAction(); UpdateAction();
        grid.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || e.RowIndex >= grid.Rows.Count || busy) return;
            grid.CurrentCell = grid.Rows[e.RowIndex].Cells[e.ColumnIndex]; grid.Rows[e.RowIndex].Selected = true;
            await Run(ViewSelected);
            if (!grid.IsDisposed && !busy) grid.Focus();
        };
    }

    private static string DetailTime(JsonNode? node, string field) => DateTimeOffset.TryParse(S(node, field), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var time)
        ? time.ToOffset(TimeSpan.FromHours(7)).ToString("dd/MM/yyyy HH:mm") : S(node, field);

    private Task ViewTransactionDetails(JsonObject row)
    {
        if (!Api.Can("glass.view")) return Task.CompletedTask;
        using var dialog = new ReadOnlyDetailDialog("Chi tiết giao dịch kho kính", $"Giao dịch kho {Id(row)}");
        dialog.Section("Giao dịch");
        dialog.Field("glassDetailTransactionId", "ID giao dịch", S(row, "id"));
        dialog.Field("glassDetailOperation", "Thao tác", S(row, "operation") switch
        {
            "ReceiveReady" => "Nhập kính sẵn sàng", "ReadyToDamagedLost" => "Sẵn sàng → Hỏng/Mất", "DamagedLostToReady" => "Hỏng/Mất → Sẵn sàng", "ReturnLoss" => "Hao hụt bổ sung khi hoàn kính", var operation => operation
        });
        dialog.Field("glassDetailQuantity", "Số lượng", S(row, "quantity"));
        dialog.Field("glassDetailReason", "Lý do", S(row, "reason"));
        dialog.Field("glassDetailCreated", "Thời điểm", DetailTime(row, "createdAtUtc"));
        dialog.Field("glassDetailActorId", "ID nhân viên", S(row, "actorEmployeeId"));
        dialog.Field("glassDetailShowtimeId", "ID suất liên kết", row["showtimeId"] is null ? "Không liên kết" : S(row, "showtimeId"));
        dialog.Field("glassDetailBatchId", "ID đợt liên kết", row["batchId"] is null ? "Không liên kết" : S(row, "batchId"));
        dialog.Section("Tồn kho trước / biến động / sau");
        dialog.Field("glassDetailReadyBefore", "Sẵn sàng trước", S(row, "readyBefore"));
        dialog.Field("glassDetailDamagedBefore", "Hỏng/Mất trước", S(row, "damagedLostBefore"));
        dialog.Field("glassDetailDeltaReady", "Biến động sẵn sàng", N(row, "deltaReady").ToString("+0;-0;0"));
        dialog.Field("glassDetailDeltaDamaged", "Biến động hỏng/mất", N(row, "deltaDamagedLost").ToString("+0;-0;0"));
        dialog.Field("glassDetailReadyAfter", "Sẵn sàng sau", S(row, "readyAfter"));
        dialog.Field("glassDetailDamagedAfter", "Hỏng/Mất sau", S(row, "damagedLostAfter"));
        dialog.ShowDialog(this);
        return Task.CompletedTask;
    }

    private async Task InspectReturnAsync(long show, JsonObject? context)
    {
        var data = await Request(HttpMethod.Get, $"glasses/showtimes/{show}/return");
        using var dialog = new ReadOnlyDetailDialog("Chi tiết đợt / hoàn kính", $"Đợt kính suất {show}");
        dialog.Section("Suất chiếu và đợt kính");
        dialog.Field("glassDetailShowtimeId", "ID suất", S(data, "showtimeId"));
        if (context is not null)
        {
            dialog.Field("glassDetailMovie", "Phim", S(context, "movieTitle"));
            dialog.Field("glassDetailRoom", "Phòng", S(context, "roomName"));
        }
        dialog.Field("glassDetailFormat", "Định dạng", S(data, "formatCode"));
        dialog.Field("glassDetailStart", "Bắt đầu", DetailTime(data, "startsAtUtc"));
        dialog.Field("glassDetailEnd", "Kết thúc", DetailTime(data, "endsAtUtc"));
        dialog.Field("glassDetailSold", "Vé đã bán", S(data, "soldTicketCount"));
        dialog.Field("glassDetailAccounted", "Hao hụt đã liên kết", S(data, "linkedAccountedLoss"));
        dialog.Section("Kho hiện tại (thời điểm tải)");
        dialog.Field("glassDetailReady", "Kính sẵn sàng", S(data?["stock"], "readyCount"));
        dialog.Field("glassDetailDamaged", "Kính hỏng / mất", S(data?["stock"], "damagedLostCount"));
        bool completed = data?["existingReturn"] is JsonObject;
        dialog.Field("glassDetailReturnState", "Trạng thái hoàn", completed ? "Đã hoàn trả • không sửa lại" : "Chưa hoàn trả");
        if (data?["existingReturn"] is JsonObject result)
        {
            dialog.Section("Kết quả hoàn trả đã lưu");
            dialog.Field("glassDetailReturnId", "ID kết quả hoàn", S(result, "id"));
            dialog.Field("glassDetailBatchId", "ID đợt", S(result, "batchId"));
            dialog.Field("glassDetailIssued", "Kính đã phát", S(result, "issuedCount"));
            dialog.Field("glassDetailReturned", "Kính đã thu", S(result, "returnedCount"));
            dialog.Field("glassDetailActualLoss", "Hao hụt thực tế", S(result, "actualLossCount"));
            dialog.Field("glassDetailPreviousLoss", "Hao hụt đã ghi nhận trước", S(result, "previouslyAccountedLoss"));
            dialog.Field("glassDetailAdditionalLoss", "Hao hụt trừ thêm", S(result, "additionalLoss"));
            dialog.Field("glassDetailCompleted", "Hoàn lúc", DetailTime(result, "completedAtUtc"));
            dialog.Field("glassDetailActorId", "ID nhân viên hoàn", S(result, "actorEmployeeId"));
            dialog.Field("glassDetailStockTransactionId", "ID giao dịch kho", result["stockTransactionId"] is null ? "Không có" : S(result, "stockTransactionId"));
        }
        else
        {
            if (canReturn) dialog.AddAction("glassOpenReturnAction", "Mở hoàn kính", DialogResult.OK);
            if (canAdjust) dialog.AddAction("glassOpenReconcileAction", "Mở đối chiếu", DialogResult.Retry);
        }
        var action = dialog.ShowDialog(this);
        if (!completed && canReturn && action == DialogResult.OK) await ReturnDetailAsync(show);
        else if (!completed && canAdjust && action == DialogResult.Retry) await AdjustmentAsync(show);
    }
}
