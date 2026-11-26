using System.Drawing.Printing;
using System.Globalization;
using System.Text.Json.Nodes;

namespace Precine.Desktop;

internal static class SalePrinter
{
    internal static string[] BuildLines(JsonNode sale)
    {
        string Value(JsonNode? node, string field) => node?[field]?.ToString() ?? "";
        string Money(JsonNode? node, string field) => decimal.TryParse(Value(node, field), NumberStyles.Any, CultureInfo.InvariantCulture, out var amount) ? DesktopTheme.Money(amount) : "";
        string Time(JsonNode? node, string field) => DateTimeOffset.TryParse(Value(node, field), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date) ? date.UtcDateTime.AddHours(7).ToString("HH:mm · dd/MM/yyyy") : "";
        var lines = new List<string> { "PRECINE • VÉ / HÓA ĐƠN", "Giao dịch: " + Value(sale, "id"), "Thanh toán: " + Time(sale, "completedAtUtc"), $"Kênh: {DesktopTheme.SaleChannel(Value(sale, "channel"))} • {DesktopTheme.PaymentMethod(Value(sale, "paymentMethod"))}", "" };
        foreach (var ticket in (sale["tickets"] as JsonArray ?? []).OfType<JsonObject>())
        {
            lines.Add("Mã vé: " + Value(ticket, "ticketCode"));
            lines.Add(Value(ticket, "movieTitle"));
            lines.Add($"{Value(ticket, "roomName")} • {Value(ticket, "formatCode")} • Ghế {Value(ticket, "seatCode")} • {DesktopTheme.TicketType(Value(ticket, "customerType"))}");
            lines.Add("Bắt đầu: " + Time(ticket, "startsAtUtc"));
            lines.Add("Kết thúc: " + Time(ticket, "endsAtUtc"));
            lines.Add("Giá vé: " + Money(ticket, "amount")); lines.Add("");
        }
        if (sale["promotion"] is JsonObject promotion) lines.Add($"Khuyến mãi: {Value(promotion, "name")} • {Value(promotion, "discountPercent")}% (chỉ tiền vé)");
        foreach (var item in (sale["foodItems"] as JsonArray ?? []).OfType<JsonObject>())
        {
            lines.Add($"F&B: {Value(item, "name")} • {Value(item, "categoryName")}");
            if (!string.IsNullOrWhiteSpace(Value(item, "description"))) lines.Add(Value(item, "description"));
            lines.Add($"{Value(item, "quantity")} × {Money(item, "unitPrice")} = {Money(item, "amount")}");
        }
        lines.Add(""); lines.Add("Tiền vé: " + Money(sale, "ticketTotal")); lines.Add("F&B: " + Money(sale, "foodTotal")); lines.Add("TỔNG: " + Money(sale, "total"));
        lines.Add("Thông tin theo giao dịch đã thanh toán. In lại không tạo giao dịch mới.");
        return lines.ToArray();
    }

    public static void Preview(IWin32Window owner, JsonNode sale)
    {
        using var document = CreateDocument(sale);
        using var preview = new PrintPreviewDialog { Document = document, Text = "Precine • Xem trước vé / hóa đơn", Width = 1100, Height = 820, MinimumSize = new Size(900, 650), StartPosition = FormStartPosition.CenterParent, Font = DesktopTheme.Body, BackColor = DesktopTheme.Background, ForeColor = DesktopTheme.Text, UseAntiAlias = true };
        preview.ShowDialog(owner);
    }

    public static void Print(IWin32Window owner, JsonNode sale)
    {
        using var document = CreateDocument(sale);
        using var dialog = new PrintDialog { Document = document, UseEXDialog = true };
        if (dialog.ShowDialog(owner) == DialogResult.OK) document.Print();
    }

    private static PrintDocument CreateDocument(JsonNode sale)
    {
        var document = new PrintDocument { DocumentName = "Precine " + sale["id"] };
        document.DefaultPageSettings.PaperSize = new PaperSize("A4", 827, 1169);
        document.DefaultPageSettings.Margins = new Margins(50, 50, 50, 50);
        var lines = BuildLines(sale); var index = 0; var continuation = "";
        document.BeginPrint += (_, _) => { index = 0; continuation = ""; };
        document.PrintPage += (_, args) =>
        {
            if (args.Graphics is not { } graphics) return;
            using var font = new Font("Segoe UI", 11);
            using var format = new StringFormat { Trimming = StringTrimming.None, FormatFlags = StringFormatFlags.LineLimit };
            var y = (float)args.MarginBounds.Top;
            while (index < lines.Length)
            {
                var text = continuation.Length > 0 ? continuation : lines[index];
                if (text.Length == 0) { y += font.GetHeight(graphics); index++; if (y > args.MarginBounds.Bottom - font.GetHeight(graphics)) break; continue; }
                var remaining = args.MarginBounds.Bottom - y;
                graphics.MeasureString(text, font, new SizeF(args.MarginBounds.Width, Math.Max(0, remaining)), format, out var characters, out var linesFitted);
                if (characters == 0) break;
                var chunk = text[..characters];
                var size = graphics.MeasureString(chunk, font, args.MarginBounds.Width, format);
                graphics.DrawString(chunk, font, Brushes.Black, new RectangleF(args.MarginBounds.Left, y, args.MarginBounds.Width, size.Height), format);
                y += size.Height + 4;
                if (characters < text.Length) { continuation = text[characters..]; break; }
                continuation = ""; index++;
            }
            args.HasMorePages = index < lines.Length;
        };
        return document;
    }
}
