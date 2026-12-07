using MenuOptics.Models;

namespace MenuOptics.Services
{
    public interface IDashboardService
    {
        Task<ResponseDto> GetDashboardSummaryAsync(DateTime? startDate, DateTime? endDate);
    }
}
