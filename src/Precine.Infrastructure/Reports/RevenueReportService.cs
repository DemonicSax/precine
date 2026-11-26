using System.Data;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using Precine.Infrastructure.Catalog;
using Precine.Infrastructure.Persistence;

namespace Precine.Infrastructure.Reports;

public sealed record RevenueReportFilter(string Period, DateOnly FromDate, DateOnly ToDate,
    DateTime FromUtc, DateTime ToUtcExclusive, string TimeZone, string Channel, string Mode);
public sealed record RevenueReportDto(RevenueReportFilter Filter, long SaleCount, long TicketCount,
    long FoodQuantity, decimal TicketRevenue, decimal FoodRevenue, decimal TotalRevenue, decimal SelectedRevenue);

public sealed partial class RevenueReportService(PrecineDbContext db)
{
    public async Task<RevenueReportDto> Revenue(RevenueReportFilter filter, CancellationToken ct)
    {
        // Every aggregate sees one MVCC snapshot. Reports never acquire the scheduling/stock locks.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var sales = db.BookingSales.AsNoTracking().Where(x => x.CompletedAtUtc >= filter.FromUtc
            && x.CompletedAtUtc < filter.ToUtcExclusive && (filter.Channel == "All" || x.Channel == filter.Channel));
        try
        {
            long saleCount = await sales.LongCountAsync(ct);
            decimal tickets = await sales.SumAsync(x => (decimal?)x.TicketTotal, ct) ?? 0m;
            decimal food = await sales.SumAsync(x => (decimal?)x.FoodTotal, ct) ?? 0m;
            decimal total = await sales.SumAsync(x => (decimal?)x.Total, ct) ?? 0m;
            long ticketCount = await (from ticket in db.Tickets.AsNoTracking()
                                     join sale in sales on ticket.SaleId equals sale.Id
                                     select ticket.Id).LongCountAsync(ct);
            long foodQuantity = await (from item in db.SaleFoodItems.AsNoTracking()
                                       join sale in sales on item.SaleId equals sale.Id
                                       select (long?)item.Quantity).SumAsync(ct) ?? 0L;
            // Checked arithmetic also validates that both part sums fit the response type.
            if (checked(tickets + food) != total)
                throw new InvalidOperationException("Revenue snapshot parts do not balance.");
            var result = new RevenueReportDto(filter, saleCount, ticketCount, foodQuantity, tickets, food, total,
                filter.Mode switch { "Tickets" => tickets, "Food" => food, _ => total });
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (OverflowException) { throw Overflow(); }
        catch (MySqlException error) when (error.Number is 1264 or 1690) { throw Overflow(); }
    }
    private static CinemaRuleException Overflow() => new(400, "REPORT_TOTAL_OVERFLOW", "Report totals exceed the supported numeric range.");
}
