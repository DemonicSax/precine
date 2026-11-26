using System.Globalization;
using Precine.Infrastructure.Reports;

namespace Precine.Api.Endpoints;

public static partial class CinemaEndpoints
{
    private static void MapReports(RouteGroupBuilder group)
    {
        group.MapGet("/reports/revenue", async (HttpRequest request, RevenueReportService service, CancellationToken ct)
            => Results.Ok(await service.Revenue(ReportFilter(request.Query), ct)))
            .RequireAuthorization("reports.view");
        foreach (string kind in new[] { "movies", "food-items", "best-selling-movies" })
        {
            string report = kind;
            group.MapGet("/reports/" + report, async (HttpRequest request, RevenueReportService service, CancellationToken ct) =>
            {
                bool best = report == "best-selling-movies";
                var filter = ReportFilter(request.Query, details: true, paging: !best);
                var (page, size) = best ? (1, 20) : ReportPage(request.Query);
                return Results.Ok(await service.Breakdown(filter, report == "food-items", page, size, best, ct));
            }).RequireAuthorization("reports.view");
        }
    }

    private static (int Page, int Size) ReportPage(IQueryCollection query)
    {
        int Parse(string key, int fallback, int maximum)
        {
            if (!query.TryGetValue(key, out var values)) return fallback;
            if (values.Count != 1 || !int.TryParse(values[0], NumberStyles.None, CultureInfo.InvariantCulture, out int number) || number < 1 || number > maximum)
                Fail(400, "INVALID_PAGINATION", "Use page 1..100000 and pageSize 1..100.");
            return int.Parse(values[0]!, CultureInfo.InvariantCulture);
        }
        return (Parse("page", 1, 100000), Parse("pageSize", 20, 100));
    }

    private static RevenueReportFilter ReportFilter(IQueryCollection query, bool details = false, bool paging = false)
    {
        string Scalar(string key, string? fallback = null)
        {
            if (!query.TryGetValue(key, out var values))
            {
                if (fallback != null) return fallback;
                Fail(400, "INVALID_REPORT_FILTER", $"Missing {key}.");
            }
            if (values.Count != 1 || string.IsNullOrWhiteSpace(values[0]))
                Fail(400, "INVALID_REPORT_FILTER", $"Use one nonempty {key}.");
            return values[0]!;
        }
        DateOnly Date(string key)
        {
            if (!DateOnly.TryParseExact(Scalar(key), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                Fail(400, "INVALID_REPORT_FILTER", $"Invalid {key}; use yyyy-MM-dd.");
            return date;
        }
        int Integer(string key)
        {
            if (!int.TryParse(Scalar(key), NumberStyles.None, CultureInfo.InvariantCulture, out int value))
                Fail(400, "INVALID_REPORT_FILTER", $"Invalid {key}.");
            return value;
        }
        string period = Scalar("period"), channel = Scalar("channel", "All"), mode = Scalar("mode", "Total");
        if (channel is not ("All" or "Counter" or "Online") || mode is not ("Tickets" or "Food" or "Total"))
            Fail(400, "INVALID_REPORT_FILTER", "Invalid channel or mode.");
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "period", "channel", "mode" };
        if (details) allowed.Remove("mode");
        if (paging) allowed.UnionWith(["page", "pageSize"]);
        DateOnly from, to;
        try
        {
            switch (period)
            {
                case "Day": allowed.Add("date"); from = to = Date("date"); break;
                case "Month":
                    allowed.UnionWith(["year", "month"]); from = new DateOnly(Integer("year"), Integer("month"), 1);
                    to = new DateOnly(from.Year, from.Month, DateTime.DaysInMonth(from.Year, from.Month)); break;
                case "Year":
                    allowed.Add("year"); int year = Integer("year"); from = new DateOnly(year, 1, 1); to = new DateOnly(year, 12, 31); break;
                case "Range": allowed.UnionWith(["from", "to"]); from = Date("from"); to = Date("to"); break;
                default: Fail(400, "INVALID_REPORT_FILTER", "Use period Day, Month, Year or Range."); return null!;
            }
            if (from > to || query.Keys.Any(key => !allowed.Contains(key)))
                Fail(400, "INVALID_REPORT_FILTER", "Invalid range or unexpected filter.");
            var fromUtc = DateTime.SpecifyKind(from.ToDateTime(TimeOnly.MinValue).AddHours(-7), DateTimeKind.Utc);
            var untilUtc = DateTime.SpecifyKind(to.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(-7), DateTimeKind.Utc);
            return new(period, from, to, fromUtc, untilUtc, "UTC+07:00", channel, mode);
        }
        catch (ArgumentOutOfRangeException)
        {
            Fail(400, "INVALID_REPORT_FILTER", "Dates must form a valid UTC+7 range representable in UTC."); return null!;
        }
    }
}
