using Dapper;
using MenuOptics.Data;
using MenuOptics.Models;
using MenuOptics.Models.DTOs.Subscription;
using MenuOptics.Models.Enums;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Stripe;
using Stripe.Checkout;
using System.Data;
using System.Data.SqlClient;

namespace MenuOptics.Services
{
    public class StripeService : IStripeService
    {
        private readonly DapperContext _context;
        private readonly IConfiguration _configuration;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public StripeService(DapperContext context, IConfiguration configuration, IHttpContextAccessor httpContextAccessor)
        {
            _context = context;
            _configuration = configuration;
            _httpContextAccessor = httpContextAccessor;
            StripeConfiguration.ApiKey = _configuration["Stripe:SecretKey"];
        }

        public async Task<ResponseDto> PaymentSuccessAsync(string? sessionId, string? userId)
        {
            var responseDto = new ResponseDto();
            try
            {
                StripeConfiguration.ApiKey = _configuration["Stripe:SecretKey"];

                if (string.IsNullOrEmpty(sessionId))
                {
                    responseDto.Status = 400;
                    responseDto.ResponseMsg = "Session ID is missing.";
                    return responseDto;
                }

                var session = await new SessionService().GetAsync(sessionId);

                string status = PaymentStatus.Active.ToString();
                if (!string.IsNullOrEmpty(session.SubscriptionId))
                {
                    var subscription = await new Stripe.SubscriptionService().GetAsync(session.SubscriptionId);
                    status = (subscription.Status == "active" || subscription.Status == "trialing")
                        ? PaymentStatus.Active.ToString()
                        : PaymentStatus.Pending.ToString();
                }

                if (string.IsNullOrEmpty(userId) && session.Metadata != null && session.Metadata.TryGetValue("UserId", out var metaUserId))
                {
                    userId = metaUserId;
                }

                if (string.IsNullOrEmpty(userId))
                {
                    responseDto.Status = 400;
                    responseDto.ResponseMsg = "User ID not found in request or session metadata.";
                    return responseDto;
                }

                using var connection = _context.CreateConnection();
                connection.Open();
                try
                {
                    var parameters = new DynamicParameters();
                    parameters.Add("@UserId", Convert.ToInt32(userId));
                    parameters.Add("@StripeCustomerId", session.CustomerId);
                    parameters.Add("@StripeSubscriptionId", session.SubscriptionId);
                    parameters.Add("@SubscriptionStatus", status);
                    parameters.Add("@Action", "UPDATE_SUBSCRIPTION");

                    await connection.ExecuteAsync("sp_UserCRUD", parameters, commandType: CommandType.StoredProcedure);

                    responseDto.Status = 200;
                    responseDto.ResponseMsg = "Subscription updated successfully.";
                    responseDto.Data = new { UserId = Convert.ToInt32(userId), SubscriptionStatus = status };
                    return responseDto;
                }
                finally
                {
                    connection.Close();
                }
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
                responseDto.ResponseMsg = $"{ex.Message}";
                return responseDto;
            }
        }

        public async Task<ResponseDto> GetSubscriptionDetailsAsync(int effectiveUserId, int actualUserId, bool isParent)
        {
            var responseDto = new ResponseDto();
            using var connection = _context.CreateConnection();
            connection.Open();

            try
            {
                var parameters = new DynamicParameters();
                parameters.Add("@UserId", effectiveUserId);
                parameters.Add("@Action", "SELECT");

                var user = await connection.QueryFirstOrDefaultAsync<GetUserDTO>(
                    "sp_UserCRUD", parameters, commandType: CommandType.StoredProcedure);

                string? parentRestaurantName = null;
                if (!isParent && user.RestaurantName != null)
                {
                    parentRestaurantName = user.RestaurantName;
                }

                var dto = new SubscriptionDetailsDto
                {
                    UserId = user.UserId,
                    RestaurantName = user.RestaurantName,
                    Email = user.Email,
                    Plan = user.SubscriptionType ?? "Starter",
                    SubscriptionStatus = user.SubscriptionStatus ?? PaymentStatus.Pending.ToString(),
                    StripeCustomerId = user.StripeCustomerId,
                    StripeSubscriptionId = user.StripeSubscriptionId,
                    IsParent = isParent,
                    ParentId = user.ParentId,
                    ParentRestaurantName = parentRestaurantName,
                    IsActiveSubscription = string.Equals(user.SubscriptionStatus, PaymentStatus.Active.ToString(), StringComparison.OrdinalIgnoreCase) ||
                                           string.Equals(user.SubscriptionStatus, PaymentStatus.Trialing.ToString(), StringComparison.OrdinalIgnoreCase)
                };

                if (!string.IsNullOrEmpty(user.StripeSubscriptionId))
                {
                    try
                    {
                        var stripeSubService = new Stripe.SubscriptionService();
                        var getOptions = new SubscriptionGetOptions
                        {
                            Expand = new List<string> { "latest_invoice", "default_payment_method" }
                        };
                        var stripeSub = await stripeSubService.GetAsync(user.StripeSubscriptionId, getOptions);

                        if (stripeSub != null)
                        {
                            dto.CurrentPeriodStart = stripeSub.CurrentPeriodStart;
                            dto.CurrentPeriodEnd = stripeSub.CurrentPeriodEnd;
                            dto.CancelAtPeriodEnd = stripeSub.CancelAtPeriodEnd;

                            var item = stripeSub.Items?.Data?.FirstOrDefault();
                            if (item?.Price != null)
                            {
                                dto.Amount = (item.Price.UnitAmount ?? 0) / 100M;
                                dto.Currency = item.Price.Currency?.ToUpper();
                                dto.Interval = item.Price.Recurring?.Interval;
                            }

                            if (stripeSub.LatestInvoice != null)
                            {
                                dto.LatestInvoiceStatus = stripeSub.LatestInvoice.Status;
                            }

                            if (stripeSub.DefaultPaymentMethod is PaymentMethod pm && pm.Card != null)
                            {
                                dto.PaymentMethodBrand = pm.Card.Brand;
                                dto.PaymentMethodLast4 = pm.Card.Last4;
                            }

                            var mappedStatus = MapStripeStatus(stripeSub.Status);
                            if (!string.Equals(user.SubscriptionStatus, mappedStatus, StringComparison.OrdinalIgnoreCase))
                            {
                                var updateParams = new DynamicParameters();
                                updateParams.Add("@UserId", user.UserId);
                                updateParams.Add("@StripeCustomerId", user.StripeCustomerId);
                                updateParams.Add("@StripeSubscriptionId", user.StripeSubscriptionId);
                                updateParams.Add("@SubscriptionStatus", mappedStatus);
                                updateParams.Add("@Action", "UPDATE_SUBSCRIPTION");
                                await connection.ExecuteAsync("sp_UserCRUD", updateParams, commandType: CommandType.StoredProcedure);

                                dto.SubscriptionStatus = mappedStatus;
                                dto.IsActiveSubscription = string.Equals(mappedStatus, PaymentStatus.Active.ToString(), StringComparison.OrdinalIgnoreCase) ||
                                                           string.Equals(mappedStatus, PaymentStatus.Trialing.ToString(), StringComparison.OrdinalIgnoreCase);
                            }
                        }
                    }
                    catch (StripeException)
                    {
                        // Fallback to local DB record if Stripe API call encounters an issue
                    }
                }

                responseDto.Status = 200;
                responseDto.ResponseMsg = "Subscription details retrieved successfully.";
                responseDto.Data = dto;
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
                responseDto.ResponseMsg = $"{ex.Message}";
                return responseDto;
            }
            finally
            {
                connection.Close();
            }
        }

        public async Task<ResponseDto> CancelSubscriptionAsync(int effectiveUserId, int actualUserId, bool isParent)
        {
            var responseDto = new ResponseDto();

            if (!isParent)
            {
                responseDto.Status = 400;
                responseDto.ResponseMsg = "Only the restaurant owner can manage or cancel the subscription.";
                return responseDto;
            }

            using var connection = _context.CreateConnection();
            connection.Open();

            try
            {
                var parameters = new DynamicParameters();
                parameters.Add("@UserId", effectiveUserId);
                parameters.Add("@Action", "SELECT");

                var user = await connection.QueryFirstOrDefaultAsync<GetUserDTO>(
                    "sp_UserCRUD", parameters, commandType: CommandType.StoredProcedure);

                if (!string.IsNullOrEmpty(user.StripeSubscriptionId))
                {
                    try
                    {
                        await new Stripe.SubscriptionService().CancelAsync(user.StripeSubscriptionId);
                    }
                    catch (StripeException ex)
                    {
                        if (!ex.Message.Contains("No such subscription") && !ex.Message.Contains("canceled"))
                        {
                            responseDto.Status = 400;
                            responseDto.ResponseMsg = $"Stripe error: {ex.Message}";
                            return responseDto;
                        }
                    }
                }

                var updateParams = new DynamicParameters();
                updateParams.Add("@UserId", user.UserId);
                updateParams.Add("@StripeCustomerId", user.StripeCustomerId);
                updateParams.Add("@StripeSubscriptionId", user.StripeSubscriptionId);
                updateParams.Add("@SubscriptionType", user.SubscriptionType);
                updateParams.Add("@SubscriptionStatus", PaymentStatus.Canceled.ToString());
                updateParams.Add("@Action", "UPDATE_SUBSCRIPTION");

                await connection.ExecuteAsync("sp_UserCRUD", updateParams, commandType: CommandType.StoredProcedure);

                responseDto.Status = 200;
                responseDto.ResponseMsg = "Subscription canceled successfully.";
                responseDto.Data = new { SubscriptionStatus = PaymentStatus.Canceled.ToString() };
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
                responseDto.ResponseMsg = $"{ex.Message}";
                return responseDto;
            }
            finally
            {
                connection.Close();
            }
        }

        public async Task<ResponseDto> CreateCheckoutSessionAsync(
            int userId,
            string? requestBaseUrl = null,
            string cancelPath = "/Subscription",
            bool includePlanMetadata = true)
        {
            var responseDto = new ResponseDto();

            try
            {
                StripeConfiguration.ApiKey = _configuration["Stripe:SecretKey"];

                string? resolvedBaseUrl = (!string.IsNullOrWhiteSpace(requestBaseUrl) && !requestBaseUrl.Contains("7104"))
                    ? requestBaseUrl.TrimEnd('/')
                    : null;

                if (string.IsNullOrWhiteSpace(resolvedBaseUrl))
                {
                    var httpContext = _httpContextAccessor.HttpContext;
                    string? origin = httpContext?.Request.Headers["Origin"].FirstOrDefault();
                    if (string.IsNullOrWhiteSpace(origin))
                    {
                        var referer = httpContext?.Request.Headers["Referer"].FirstOrDefault();
                        if (!string.IsNullOrWhiteSpace(referer) && Uri.TryCreate(referer, UriKind.Absolute, out var uri))
                        {
                            origin = $"{uri.Scheme}://{uri.Authority}";
                        }
                    }
                    resolvedBaseUrl = !string.IsNullOrWhiteSpace(origin)
                        ? origin.TrimEnd('/')
                        : (_configuration["WebUrl"] ?? "https://localhost:7103").TrimEnd('/');
                }

                var normalizedCancelPath = cancelPath.StartsWith('/') ? cancelPath : "/" + cancelPath;
                var options = BuildSubscriptionSessionOptions(
                    userId,
                    $"{resolvedBaseUrl}/Payment/successpayment?session_id={{CHECKOUT_SESSION_ID}}&user_id={userId}",
                    $"{resolvedBaseUrl}{normalizedCancelPath}",
                    includePlanMetadata);

                var session = await new SessionService().CreateAsync(options);

                responseDto.Status = 200;
                responseDto.ResponseMsg = "Checkout session created successfully.";
                responseDto.Data = new
                {
                    sessionId = session.Id,
                    url = session.Url
                };
                return responseDto;
            }
            catch (Exception ex)
            {
                responseDto.Status = 500;
                responseDto.ResponseMsg = $"{ex.Message}";
                return responseDto;
            }
        }

        public async Task<ResponseDto> RetryPaymentAsync(int effectiveUserId, int actualUserId, bool isParent, string requestBaseUrl)
        {
            var responseDto = new ResponseDto();

            if (!isParent)
            {
                responseDto.Status = 403;
                responseDto.ResponseMsg = "Only the restaurant owner can retry or manage payments.";
                return responseDto;
            }

            using var connection = _context.CreateConnection();
            connection.Open();

            try
            {
                var parameters = new DynamicParameters();
                parameters.Add("@UserId", effectiveUserId);
                parameters.Add("@Action", "SELECT");

                var user = await connection.QueryFirstOrDefaultAsync<GetUserDTO>(
                    "sp_UserCRUD", parameters, commandType: CommandType.StoredProcedure);

                _ = user.SubscriptionType ?? "starter";
                return await CreateCheckoutSessionAsync(effectiveUserId, requestBaseUrl);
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
                responseDto.ResponseMsg = $"{ex.Message}";
                return responseDto;
            }
            finally
            {
                connection.Close();
            }
        }

        private SessionCreateOptions BuildSubscriptionSessionOptions(int userId, string successUrl, string cancelUrl, bool includePlanMetadata)
        {
            var metadata = new Dictionary<string, string>
            {
                { "UserId", userId.ToString() }
            };
            if (includePlanMetadata)
            {
                metadata["Plan"] = "starter";
            }

            return new SessionCreateOptions
            {
                PaymentMethodTypes = new List<string> { "card" },
                Mode = "subscription",
                LineItems = new List<SessionLineItemOptions>
                {
                    new SessionLineItemOptions
                    {
                        Price = _configuration["Stripe:StarterPriceId"],
                        Quantity = 1,
                    },
                },
                AutomaticTax = new SessionAutomaticTaxOptions { Enabled = true },
                BillingAddressCollection = "required",
                Metadata = metadata,
                AllowPromotionCodes = true,
                SuccessUrl = successUrl,
                CancelUrl = cancelUrl,
            };
        }

        private static string MapStripeStatus(string? stripeStatus)
        {
            return (stripeStatus?.ToLower()) switch
            {
                "active" => PaymentStatus.Active.ToString(),
                "trialing" => PaymentStatus.Trialing.ToString(),
                "past_due" => PaymentStatus.PastDue.ToString(),
                "unpaid" => PaymentStatus.Unpaid.ToString(),
                "canceled" => PaymentStatus.Canceled.ToString(),
                "incomplete" => PaymentStatus.Incomplete.ToString(),
                "incomplete_expired" => PaymentStatus.Expired.ToString(),
                _ => PaymentStatus.Pending.ToString()
            };
        }
    }
}
