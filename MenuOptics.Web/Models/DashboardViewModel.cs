namespace MenuOptics.Models
{
    public class DashboardViewModel
    {
        public string RestaurantName { get; set; } = "Michael's Table";
        public List<DashboardKpiCard> KpiCards { get; set; } = new();

        public List<string> TrendLabels { get; set; } = new();
        public List<decimal> TrendRevenue { get; set; } = new();
        public List<decimal> TrendFoodCost { get; set; } = new();

        public List<string> CategoryLabels { get; set; } = new();
        public List<decimal> CategorySales { get; set; } = new();

        public List<TopPerformerItem> TopPerformers { get; set; } = new();
    }

    public class DashboardKpiCard
    {
        public string Label { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;
        public string ChangeText { get; set; } = string.Empty;
        public bool IsPositive { get; set; } = true;
        public string IconClass { get; set; } = "fas fa-chart-line";
        public string IconTheme { get; set; } = "revenue";
    }

    public class TopPerformerItem
    {
        public string Name { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public int UnitsSold { get; set; }
        public decimal Revenue { get; set; }
        public decimal MarginPercent { get; set; }
        public string Quadrant { get; set; } = "Star";
    }
}
