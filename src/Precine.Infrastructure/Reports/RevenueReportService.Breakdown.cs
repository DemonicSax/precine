using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using MySql.Data.MySqlClient;

namespace Precine.Infrastructure.Reports;

public sealed record MovieReportRow(long MovieId, string MovieTitle, long TicketCount, decimal TicketRevenue);
public sealed record FoodReportRow(long ItemId, string ItemName, long Quantity, decimal FoodRevenue);
public sealed record MovieReportPage(RevenueReportFilter Filter, MovieReportRow[] Items, long Total, int Page, int PageSize, long TicketCount, decimal TicketRevenue);
public sealed record FoodReportPage(RevenueReportFilter Filter, FoodReportRow[] Items, long Total, int Page, int PageSize, long Quantity, decimal FoodRevenue);
public sealed record BestSellingMovies(RevenueReportFilter Filter, long MaxTicketCount, MovieReportRow[] Items);

public sealed partial class RevenueReportService
{
    private const string MovieFrom = "Tickets t JOIN BookingSales s ON t.SaleId=s.Id JOIN Showtimes sh ON t.ShowtimeId=sh.Id";
    private const string FoodFrom = "SaleFoodItems t JOIN BookingSales s ON t.SaleId=s.Id";
    private const string FilterSql = "s.CompletedAtUtc>=@from AND s.CompletedAtUtc<@until AND (@channel='All' OR s.Channel=@channel)";
    private static string LatestName(bool food)
    {
        // Aliases and identifiers are constants, never client input. Names come from sold snapshots.
        string where = FilterSql.Replace("s.", "s2.");
        return food
            ? $"(SELECT t2.Name FROM SaleFoodItems t2 JOIN BookingSales s2 ON t2.SaleId=s2.Id WHERE t2.ItemId=t.ItemId AND {where} ORDER BY s2.CompletedAtUtc DESC,t2.Id DESC LIMIT 1)"
            : $"(SELECT t2.MovieTitle FROM Tickets t2 JOIN BookingSales s2 ON t2.SaleId=s2.Id JOIN Showtimes sh2 ON t2.ShowtimeId=sh2.Id WHERE sh2.MovieId=sh.MovieId AND {where} ORDER BY s2.CompletedAtUtc DESC,t2.Id DESC LIMIT 1)";
    }
    private DbCommand Command(string sql, RevenueReportFilter filter)
    {
        var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = db.Database.CurrentTransaction!.GetDbTransaction(); command.CommandText = sql;
        Add(command, "@from", filter.FromUtc); Add(command, "@until", filter.ToUtcExclusive); Add(command, "@channel", filter.Channel);
        return command;
    }
    private static void Add(DbCommand command, string name, object value)
    { var parameter = command.CreateParameter(); parameter.ParameterName = name; parameter.Value = value; command.Parameters.Add(parameter); }

    public async Task<object> Breakdown(RevenueReportFilter filter, bool food, int page, int size, bool best, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        string key = food ? "t.ItemId" : "sh.MovieId", from = food ? FoodFrom : MovieFrom;
        string quantity = food ? "SUM(t.Quantity)" : "COUNT(*)";
        try
        {
            long total, count; decimal revenue;
            await using (var command = Command($"SELECT COUNT(DISTINCT {key}),COALESCE({quantity},0),COALESCE(SUM(t.Amount),0) FROM {from} WHERE {FilterSql}", filter))
            await using (var reader = await command.ExecuteReaderAsync(ct))
            { await reader.ReadAsync(ct); total = reader.GetInt64(0); count = reader.GetInt64(1); revenue = reader.GetDecimal(2); }
            long maximum = 0;
            if (best)
            {
                await using var maximumCommand = Command($"SELECT COALESCE(MAX(n),0) FROM (SELECT COUNT(*) n FROM {MovieFrom} WHERE {FilterSql} GROUP BY sh.MovieId) grouped", filter);
                maximum = Convert.ToInt64(await maximumCommand.ExecuteScalarAsync(ct));
            }
            string tail = best ? "HAVING COUNT(*)=@maximum ORDER BY sh.MovieId" : "ORDER BY SUM(t.Amount) DESC," + key + " LIMIT @size OFFSET @offset";
            await using var rowsCommand = Command($"SELECT {key},{LatestName(food)},{quantity},SUM(t.Amount) FROM {from} WHERE {FilterSql} GROUP BY {key} {tail}", filter);
            if (best) Add(rowsCommand, "@maximum", maximum);
            else { Add(rowsCommand, "@size", size); Add(rowsCommand, "@offset", checked((page - 1) * size)); }
            var movies = new List<MovieReportRow>(); var foods = new List<FoodReportRow>();
            await using (var reader = await rowsCommand.ExecuteReaderAsync(ct))
                while (await reader.ReadAsync(ct))
                {
                    if (food) foods.Add(new(reader.GetInt64(0), reader.GetString(1), reader.GetInt64(2), reader.GetDecimal(3)));
                    else movies.Add(new(reader.GetInt64(0), reader.GetString(1), reader.GetInt64(2), reader.GetDecimal(3)));
                }
            await transaction.CommitAsync(ct);
            return best ? new BestSellingMovies(filter, maximum, movies.ToArray())
                : food ? new FoodReportPage(filter, foods.ToArray(), total, page, size, count, revenue)
                : new MovieReportPage(filter, movies.ToArray(), total, page, size, count, revenue);
        }
        catch (OverflowException) { throw Overflow(); }
        catch (MySqlException error) when (error.Number is 1264 or 1690) { throw Overflow(); }
    }
}
