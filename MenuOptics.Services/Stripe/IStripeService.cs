using MenuOptics.Models;

namespace MenuOptics.Services
{
    public interface IStripeService
    {
        Task<ResponseDto> PaymentSuccessAsync(string? sessionId, string? userId);
        Task<ResponseDto> GetSubscriptionDetailsAsync(int effectiveUserId, int actualUserId, bool isParent);
        Task<ResponseDto> CancelSubscriptionAsync(int effectiveUserId, int actualUserId, bool isParent);
        Task<ResponseDto> CreateCheckoutSessionAsync(int userId, string? requestBaseUrl = null, string cancelPath = "/Subscription", bool includePlanMetadata = true);
        Task<ResponseDto> RetryPaymentAsync(int effectiveUserId, int actualUserId, bool isParent, string requestBaseUrl);
    }
}
