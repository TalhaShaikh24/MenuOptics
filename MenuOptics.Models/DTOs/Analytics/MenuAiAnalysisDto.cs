using System;
using System.Collections.Generic;

namespace MenuOptics.Models
{
    public class MenuAiAnalysisReportDto
    {
        public string? RestaurantName { get; set; }
        public string? Location { get; set; }
        public string? GeneratedDate { get; set; }
        public string? DateRange { get; set; }
        public int TotalMenuItemsAnalyzed { get; set; }
        public string? SourceModel { get; set; }
        public string? CompetitorMarketOverview { get; set; }

        public AiExecutiveSummaryDto ExecutiveSummary { get; set; } = new();
        public AiQuadrantBreakdownDto QuadrantBreakdown { get; set; } = new();
        public List<AiRemovalRecommendationDto> RemovalRecommendations { get; set; } = new();
        public List<AiPricingOptimizationDto> PricingOptimizations { get; set; } = new();
        public List<AiTitleImprovementDto> TitleImprovements { get; set; } = new();
        public List<AiChecklistItemDto> MenuPlanningChecklist { get; set; } = new();
        public List<AiMenuDesignRecommendationDto> MenuDesignRecommendations { get; set; } = new();
    }

    public class AiExecutiveSummaryDto
    {
        public int HealthScore { get; set; }
        public decimal EstimatedMonthlyProfitUplift { get; set; }
        public decimal AverageFoodCostPct { get; set; }
        public string? TopStrength { get; set; }
        public string? CriticalRisk { get; set; }
        public string? KeyTakeaway { get; set; }
    }

    public class AiQuadrantBreakdownDto
    {
        public int StarsCount { get; set; }
        public decimal StarsRevenueShare { get; set; }
        public int PlowhorsesCount { get; set; }
        public decimal PlowhorsesRevenueShare { get; set; }
        public int PuzzlesCount { get; set; }
        public decimal PuzzlesRevenueShare { get; set; }
        public int DogsCount { get; set; }
        public decimal DogsRevenueShare { get; set; }
    }

    public class AiRemovalRecommendationDto
    {
        public int MenuItemId { get; set; }
        public string? Name { get; set; }
        public decimal SellingPrice { get; set; }
        public decimal Cost { get; set; }
        public int UnitsSold { get; set; }
        public decimal FoodCostPct { get; set; }
        public string? Quadrant { get; set; }
        public string? PrimaryReason { get; set; }
        public string? ActionRecommendation { get; set; }
        public decimal EstimatedMonthlyLaborOrWasteSavings { get; set; }
    }

    public class AiPricingOptimizationDto
    {
        public int MenuItemId { get; set; }
        public string? Name { get; set; }
        public decimal CurrentPrice { get; set; }
        public decimal RecommendedPrice { get; set; }
        public decimal CurrentMargin { get; set; }
        public decimal ProjectedMargin { get; set; }
        public decimal EstimatedMonthlyProfitIncrease { get; set; }
        public string? PricingPrinciple { get; set; }
        public string? Rationale { get; set; }
    }

    public class AiTitleImprovementDto
    {
        public int MenuItemId { get; set; }
        public string? CurrentTitle { get; set; }
        public string? SuggestedTitle { get; set; }
        public string? TrendVerbiageUsed { get; set; }
        public string? Reasoning { get; set; }
    }

    public class AiChecklistItemDto
    {
        public string? Task { get; set; }
        public string? Details { get; set; }
        public string? Area { get; set; }
    }

    public class AiMenuDesignRecommendationDto
    {
        public string? Principle { get; set; }
        public string? Category { get; set; }
        public int? MenuItemId { get; set; }
        public string? ItemName { get; set; }
        public string? Recommendation { get; set; }
        public string? Reasoning { get; set; }
        public string? ExpectedImpact { get; set; }
        public AiMenuHighlightDto? Highlight { get; set; }
    }

    // Approximate area of a menu page that a design recommendation refers to.
    // Coordinates are percentages (0-100) of the page width/height, Page is 1-based.
    public class AiMenuHighlightDto
    {
        public int Page { get; set; } = 1;
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
    }

    // Upload payload for the menu PDF / image design audit.
    public class MenuPdfAnalysisRequestDto
    {
        public string? FileName { get; set; }
        public string? MediaType { get; set; }
        public string? Base64Data { get; set; }
    }

    // Result of auditing the restaurant's actual menu file (PDF or image)
    // against the menu-design psychology principles.
    public class MenuPdfAuditDto
    {
        public int DesignScore { get; set; }
        public string? Summary { get; set; }
        public List<string> Strengths { get; set; } = new();
        public List<string> CriticalIssues { get; set; } = new();
        public List<AiMenuDesignRecommendationDto> Recommendations { get; set; } = new();
        public string? SourceModel { get; set; }
        public string? FileName { get; set; }
        public string? AnalyzedDate { get; set; }
        public ExtractedMenuDto? ExtractedMenu { get; set; }
    }

    // A full menu (sections + items + prices) — either transcribed by the AI
    // from an uploaded menu file, or built from the restaurant's MenuOptics
    // items. Used to render a fresh, premium menu design.
    public class ExtractedMenuDto
    {
        public string? RestaurantName { get; set; }
        public string? RestaurantLogo { get; set; }
        public string? Tagline { get; set; }
        public List<ExtractedMenuSectionDto> Sections { get; set; } = new();
    }

    public class ExtractedMenuSectionDto
    {
        public string? Name { get; set; }
        public List<ExtractedMenuItemDto> Items { get; set; } = new();
    }

    public class ExtractedMenuItemDto
    {
        public string? Name { get; set; }
        public string? Description { get; set; }
        public string? PriceText { get; set; }
        // The provided ingredients this dish is built from (AI-chef flow) — the
        // server uses them to guarantee the direction line actually names them.
        public List<string> IngredientsUsed { get; set; } = new();
    }

    // One AI-generated design concept for the recreated menu. Claude chooses only
    // the palette, fonts and layout options — the browser renders the design, so
    // the menu text and prices always stay exactly as entered.
    public class AiMenuDesignSpecDto
    {
        public string Name { get; set; } = string.Empty;
        public string Tagline { get; set; } = string.Empty;
        public string Bg { get; set; } = "#ffffff";
        public string Ink { get; set; } = "#1f2937";
        public string Sub { get; set; } = "#6b7280";
        public string Accent { get; set; } = "#f08d11";
        public string Price { get; set; } = "#ea580c";
        public string Divider { get; set; } = "#e5e7eb";
        public string HeadFont { get; set; } = "Georgia";
        public string BodyFont { get; set; } = "Segoe UI";
        public string Frame { get; set; } = "none";       // none | single | double
        public string Align { get; set; } = "center";     // center | left
        public string PriceStyle { get; set; } = "dots";  // dots | plain | below
        public string Ornament { get; set; } = string.Empty;
    }

    // The full answer of the design-variations call: the concepts plus an
    // AI-created title/tagline for the menu itself.
    public class AiMenuDesignsResultDto
    {
        public List<AiMenuDesignSpecDto> Designs { get; set; } = new List<AiMenuDesignSpecDto>();
        public string? SuggestedTitle { get; set; }
        public string? SuggestedTagline { get; set; }
    }

    // What the user types in the manual flow: raw ingredients, grouped.
    // The AI chef turns these into a full dish menu (ExtractedMenuDto).
    public class IngredientMenuRequestDto
    {
        public string? RestaurantName { get; set; }
        public List<IngredientSectionInputDto> Sections { get; set; } = new List<IngredientSectionInputDto>();
    }

    public class IngredientSectionInputDto
    {
        public string Name { get; set; } = string.Empty;
        public List<string> Ingredients { get; set; } = new List<string>();
    }
}
