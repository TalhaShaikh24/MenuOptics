namespace MenuOptics.Models.DTOs.Dashboard
{
    public class DashboardKpiDTO
    {
        public decimal Revenue { get; set; }
        public int MenuSold { get; set; }
        public decimal AvgFoodCost { get; set; }
        public int ActiveMenuItems { get; set; }
        public int ActiveIngredients { get; set; }
    }
}
