using Dapper;
using MenuOptics.Data;
using MenuOptics.Models;
using MenuOptics.Models.DTOs.Dashboard;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;

namespace MenuOptics.Services
{
    public class DashboardService : IDashboardService
    {
        private readonly DapperContext _context;

        public DashboardService(DapperContext context)
        {
            _context = context;
        }

        public async Task<ResponseDto> GetDashboardSummaryAsync(DateTime? startDate, DateTime? endDate)
        {
            var responseDto = new ResponseDto();
            using var connection = _context.CreateConnection();
            connection.Open();

            try
            {
                var start = (startDate ?? DateTime.Today.AddDays(-29)).Date;
                var end = (endDate ?? DateTime.Today).Date;
                if (start > end) (start, end) = (end, start);

                var parameters = new DynamicParameters();
                parameters.Add("@StartDate", start);
                parameters.Add("@EndDate", end);
                parameters.Add("@Action", "SELECT_ALL");

                using var multi = await connection.QueryMultipleAsync(
                    "sp_Dashboard",
                    parameters,
                    commandType: CommandType.StoredProcedure);

                // 1. STATS (positional read supports unaliased SELECT @Revenue, @MenuSold, ...)
                var kpis = new DashboardKpiDTO();
                var statsRow = await multi.ReadFirstOrDefaultAsync<dynamic>();
                if (statsRow is IDictionary<string, object> dict)
                {
                    var vals = dict.Values.ToArray();
                    if (vals.Length > 0 && vals[0] != null && vals[0] != DBNull.Value) kpis.Revenue = Convert.ToDecimal(vals[0]);
                    if (vals.Length > 1 && vals[1] != null && vals[1] != DBNull.Value) kpis.MenuSold = Convert.ToInt32(vals[1]);
                    if (vals.Length > 2 && vals[2] != null && vals[2] != DBNull.Value) kpis.AvgFoodCost = Convert.ToDecimal(vals[2]);
                    if (vals.Length > 3 && vals[3] != null && vals[3] != DBNull.Value) kpis.ActiveMenuItems = Convert.ToInt32(vals[3]);
                    if (vals.Length > 4 && vals[4] != null && vals[4] != DBNull.Value) kpis.ActiveIngredients = Convert.ToInt32(vals[4]);
                }

                // 2. Revenue vs Food Cost -> dynamic date-wise, month-wise, or year-wise by range span
                var rawTrend = (await multi.ReadAsync<RawTrendRow>()).ToList();
                var trend = BuildDynamicTrend(rawTrend, start, end);

                // 3. Category-wise Sales
                var categories = (await multi.ReadAsync<DashboardCategorySalesDTO>())
                    .OrderByDescending(c => c.Revenue)
                    .ToList();

                // 4. Top Performing Menu Items
                var topPerformers = (await multi.ReadAsync<DashboardTopPerformerDTO>())
                    .OrderByDescending(t => t.Revenue)
                    .Take(6)
                    .ToList();

                var summary = new DashboardSummaryDTO
                {
                    Kpis = kpis,
                    Trend = trend,
                    CategoryBreakdown = categories,
                    TopPerformers = topPerformers
                };

                responseDto.Status = 200;
                responseDto.ResponseMsg = "Dashboard summary retrieved successfully.";
                responseDto.Data = summary;
                return responseDto;
            }
            catch (SqlException sqlEx)
            {
                responseDto.Status = 400;
                responseDto.ResponseMsg = sqlEx.Message;
                return responseDto;
            }
            catch (Exception ex)
            {
                responseDto.Status = 500;
                responseDto.ResponseMsg = ex.Message;
                return responseDto;
            }
            finally
            {
                connection.Close();
            }
        }

        private static List<DashboardTrendPointDTO> BuildDynamicTrend(List<RawTrendRow> rawTrend, DateTime start, DateTime end)
        {
            var totalDays = (end.Date - start.Date).TotalDays + 1;
            var trend = new List<DashboardTrendPointDTO>();

            if (totalDays <= 45)
            {
                var byDate = rawTrend
                    .GroupBy(x => x.CreatedOn.Date)
                    .ToDictionary(
                        g => g.Key,
                        g => (Revenue: g.Sum(x => x.Revenue ?? 0m), Cost: g.Sum(x => x.Cost ?? 0m)));

                for (var d = start.Date; d <= end.Date; d = d.AddDays(1))
                {
                    byDate.TryGetValue(d, out var totals);
                    trend.Add(new DashboardTrendPointDTO
                    {
                        Label = d.ToString("MMM dd", CultureInfo.InvariantCulture),
                        Revenue = totals.Revenue,
                        FoodCost = totals.Cost
                    });
                }

                return trend;
            }

            if (totalDays <= 730)
            {
                var byMonth = rawTrend
                    .GroupBy(x => (x.CreatedOn.Year, x.CreatedOn.Month))
                    .ToDictionary(
                        g => g.Key,
                        g => (Revenue: g.Sum(x => x.Revenue ?? 0m), Cost: g.Sum(x => x.Cost ?? 0m)));

                var labelFormat = start.Year == end.Year ? "MMM" : "MMM yyyy";
                var endMonth = new DateTime(end.Year, end.Month, 1);

                for (var m = new DateTime(start.Year, start.Month, 1); m <= endMonth; m = m.AddMonths(1))
                {
                    byMonth.TryGetValue((m.Year, m.Month), out var totals);
                    trend.Add(new DashboardTrendPointDTO
                    {
                        Label = m.ToString(labelFormat, CultureInfo.InvariantCulture),
                        Revenue = totals.Revenue,
                        FoodCost = totals.Cost
                    });
                }

                return trend;
            }

            var byYear = rawTrend
                .GroupBy(x => x.CreatedOn.Year)
                .ToDictionary(
                    g => g.Key,
                    g => (Revenue: g.Sum(x => x.Revenue ?? 0m), Cost: g.Sum(x => x.Cost ?? 0m)));

            for (var y = start.Year; y <= end.Year; y++)
            {
                byYear.TryGetValue(y, out var totals);
                trend.Add(new DashboardTrendPointDTO
                {
                    Label = y.ToString(CultureInfo.InvariantCulture),
                    Revenue = totals.Revenue,
                    FoodCost = totals.Cost
                });
            }

            return trend;
        }

        private class RawTrendRow
        {
            public decimal? Revenue { get; set; }
            public decimal? Cost { get; set; }
            public DateTime CreatedOn { get; set; }
        }
    }
}
