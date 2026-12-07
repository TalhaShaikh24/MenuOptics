namespace MenuOptics.Models.DTOs.Dashboard
{
    public class DashboardSummaryDTO
    {
        public DashboardKpiDTO Kpis { get; set; } = new();
        public List<DashboardTrendPointDTO> Trend { get; set; } = new();
        public List<DashboardCategorySalesDTO> CategoryBreakdown { get; set; } = new();
        public List<DashboardTopPerformerDTO> TopPerformers { get; set; } = new();
    }
}
