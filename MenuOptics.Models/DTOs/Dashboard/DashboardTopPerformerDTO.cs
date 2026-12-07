namespace MenuOptics.Models.DTOs.Dashboard
{
    public class DashboardTopPerformerDTO
    {
        public decimal Revenue { get; set; }
        public int Sold { get; set; }
        public decimal FoodCostPercentage { get; set; }
        public string MenuItemName { get; set; } = string.Empty;
        public string CategoryName { get; set; } = string.Empty;
    }
}
