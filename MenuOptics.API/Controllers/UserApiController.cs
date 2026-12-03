using MenuOptics.API.Utility;
using MenuOptics.Models;
using MenuOptics.Models.DTOs;
using MenuOptics.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace MenuOptics.Controllers.Api
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class UserApiController : ControllerBase
    {
        private readonly IUserService _userService;
        private readonly IAuthService _authService;
        private readonly IStripeService _stripeService;

        public UserApiController(IUserService userService, IAuthService authService, IStripeService stripeService)
        {
            _userService = userService;
            _authService = authService;
            _stripeService = stripeService;
        }

        private int CurrentUserId => int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? "0");

        private string RequestBaseUrl => $"{Request.Scheme}://{Request.Host}";
        private ResponseDto ModelStateErrorResponse()
        {
            var errors = ModelState
                .Where(x => x.Value.Errors.Count > 0)
                .SelectMany(x => x.Value.Errors)
                .Select(x => x.ErrorMessage)
                .ToList();

            return new ResponseDto
            {
                Status = 400,
                ResponseMsg = string.Join(" ", errors)
            };
        }

        [AllowAnonymous]
        [HttpGet("GetMyIp")]
        public IActionResult GetMyIp()
        {
            var detectedIp = BrowserRequestHeaders.GetClientIpAddress(HttpContext);
            var headers = Request.Headers.ToDictionary(h => h.Key, h => h.Value.ToString());
            return Ok(new
            {
                detectedIp,
                remoteIpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
                headers
            });
        }

        [Authorize(Roles = "Admin")]
        [HttpGet("GetUserStats")]
        public async Task<IActionResult> GetUserStats()
        {
            var responseData = await _userService.GetUserStatsAsync();
            return StatusCode(responseData.Status, responseData);
        }

        [Authorize(Roles = "Admin")]
        [HttpGet("GetRestaurantStats")]
        public async Task<IActionResult> GetRestaurantStats()
        {
            var responseData = await _userService.GetRestaurantStatsAsync();
            return StatusCode(responseData.Status, responseData);
        }

        [AllowAnonymous]
        [HttpPost("CreateUser")]
        public async Task<IActionResult> CreateUser([FromForm] CreateUserDTO model)
        {
            var responseData = await _userService.CreateUserAsync(model, CurrentUserId, RequestBaseUrl);
            return StatusCode(responseData.Status, responseData);
        }

        [HttpGet("GetUser/{id}")]
        public async Task<IActionResult> GetUser(int id)
        {
            var responseData = await _userService.GetUserAsync(id);
            return StatusCode(responseData.Status, responseData);
        }

        [HttpGet("GetCurrentUser")]
        public async Task<IActionResult> GetCurrentUser()
        {
            var userId = Convert.ToInt32(User.FindFirst(ClaimTypes.NameIdentifier)?.Value);
            var responseData = await _userService.GetUserAsync(userId);
            return StatusCode(responseData.Status, responseData);
        }

        [Authorize(Roles = "Admin")]
        [HttpGet("GetAllUsers")]
        public async Task<IActionResult> GetAllUsers()
        {
            var responseData = await _userService.GetAllUsersAsync();
            return StatusCode(responseData.Status, responseData);
        }

        [Authorize(Roles = "Admin")]
        [HttpGet("GetAllRestaurants")]
        public async Task<IActionResult> GetAllRestaurants()
        {
            var responseData = await _userService.GetAllRestaurantsAsync();
            return StatusCode(responseData.Status, responseData);
        }

        [AllowAnonymous]
        [HttpGet("GetAllVendors")]
        public async Task<IActionResult> GetAllVendors()
        {
            var responseData = await _userService.GetAllVendorsAsync(CurrentUserId);
            return StatusCode(responseData.Status, responseData);
        }

        [Authorize(Roles = "Admin")]
        [HttpPut("UpdateUser")]
        public async Task<IActionResult> UpdateUser([FromForm] UpdateUserDTO model)
        {
            var responseData = await _userService.UpdateUserAsync(model, CurrentUserId, RequestBaseUrl);
            return StatusCode(responseData.Status, responseData);
        }

        [HttpPut("UpdateCurrentUser")]
        public async Task<IActionResult> UpdateCurrentUser([FromForm] UpdateUserDTO model)
        {
            model.UserId = CurrentUserId;
            var responseData = await _userService.UpdateUserAsync(model, CurrentUserId, $"{Request.Scheme}://{Request.Host}");
            return StatusCode(responseData.Status, responseData);
        }

        [Authorize(Roles = "Restaurant,Admin")]
        [HttpPut("UpdatePriceAlert")]
        public async Task<IActionResult> UpdatePriceAlert([FromBody] UpdatePriceAlertDTO model)
        {
            var isParentClaim = User.FindFirst("IsParent")?.Value ?? User.FindFirst("isParent")?.Value;
            if (!User.IsInRole("Admin") && !string.Equals(isParentClaim, "true", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(403, new ResponseDto { Status = 403, ResponseMsg = "Only parent restaurant accounts can update price alert settings." });
            }

            var responseData = await _userService.UpdatePriceAlertAsync(CurrentUserId, model);
            return StatusCode(responseData.Status, responseData);
        }

        [Authorize(Roles = "Admin")]
        [HttpPut("ToggleUserActive/{id}")]
        public async Task<IActionResult> ToggleUserActive(int id)
        {
            var responseData = await _userService.ToggleUserActiveAsync(id, CurrentUserId);
            return StatusCode(responseData.Status, responseData);
        }

        [AllowAnonymous]
        [HttpPost("Login")]
        public async Task<IActionResult> Login([FromBody] LoginDTO model)
        {
            var ipAddress = BrowserRequestHeaders.GetClientIpAddress(HttpContext);
            var responseData = await _authService.LoginAsync(model, ipAddress);
            return StatusCode(responseData.Status, responseData);
        }

        [AllowAnonymous]
        [HttpPost("Logout")]
        public async Task<IActionResult> Logout()
        {
            var responseData = await _authService.LogoutAsync();
            return StatusCode(responseData.Status, responseData);
        }

        [HttpPost("AddRestaurantMember")]
        [Authorize(Roles = "Restaurant,Admin")]
        public async Task<IActionResult> AddRestaurantMember([FromBody] AddRestaurantMemberDTO model)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelStateErrorResponse());
            }

            var callerRole = User.FindFirst(ClaimTypes.Role)?.Value ?? "";
            var isParentClaim = User.FindFirst("IsParent")?.Value ?? "true";

            var responseData = await _userService.AddRestaurantMemberAsync(model, CurrentUserId, callerRole, isParentClaim);
            return StatusCode(responseData.Status, responseData);
        }

        [HttpGet("GetRestaurantMembers")]
        [Authorize(Roles = "Restaurant,Admin")]
        public async Task<IActionResult> GetRestaurantMembers()
        {
            var responseData = await _userService.GetRestaurantMembersAsync(CurrentUserId);
            return StatusCode(responseData.Status, responseData);
        }

        [HttpGet("GetMemberStats")]
        [Authorize(Roles = "Restaurant,Admin")]
        public async Task<IActionResult> GetMemberStats()
        {
            var responseData = await _userService.GetMemberStatsAsync(CurrentUserId);
            return StatusCode(responseData.Status, responseData);
        }

        [HttpPut("UpdateRestaurantMember")]
        [Authorize(Roles = "Restaurant,Admin")]
        public async Task<IActionResult> UpdateRestaurantMember([FromForm] UpdateRestaurantMemberDTO model)
        {
            var responseData = await _userService.UpdateRestaurantMemberAsync(model, CurrentUserId, RequestBaseUrl);
            return StatusCode(responseData.Status, responseData);
        }

        [HttpPut("ToggleMemberActive/{id}")]
        [Authorize(Roles = "Restaurant,Admin")]
        public async Task<IActionResult> ToggleMemberActive(int id)
        {
            var responseData = await _userService.ToggleMemberActiveAsync(id, CurrentUserId);
            return StatusCode(responseData.Status, responseData);
        }

        [AllowAnonymous]
        [HttpPost("CreateCheckoutSession")]
        public async Task<IActionResult> CreateCheckoutSession([FromBody] PlanRequest request)
        {
            var response = await _stripeService.CreateCheckoutSessionAsync(
                request.UserId,
                cancelPath: "/Payment/Cancel",
                includePlanMetadata: false);

            if (response.Status != 200)
            {
                return StatusCode(response.Status, response);
            }

            return Ok(response.Data);
        }

        [AllowAnonymous]
        [HttpPost("RefreshToken")]
        public async Task<IActionResult> RefreshToken([FromBody] RefreshTokenRequestDTO model)
        {
            var responseData = await _authService.RefreshTokenAsync(model);
            return StatusCode(responseData.Status, responseData);
        }

        [AllowAnonymous]
        [HttpPost("RevokeToken")]
        public async Task<IActionResult> RevokeToken([FromBody] RefreshTokenRequestDTO model)
        {
            var responseData = await _authService.RevokeTokenAsync(model);
            return StatusCode(responseData.Status, responseData);
        }

        [AllowAnonymous]
        [HttpPost("CheckUser")]
        public async Task<IActionResult> CheckUser([FromBody] CheckUserDTO model)
        {
            var responseData = await _authService.CheckUserAsync(model);
            return StatusCode(responseData.Status, responseData);
        }

        [AllowAnonymous]
        [HttpPost("CompleteRegistration")]
        public async Task<IActionResult> CompleteRegistration([FromForm] CompleteRegistrationDTO model)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelStateErrorResponse());
            }

            var responseData = await _userService.CompleteRegistrationAsync(model, RequestBaseUrl);
            return StatusCode(responseData.Status, responseData);
        }

        [AllowAnonymous]
        [HttpPost("SendOtp")]
        public async Task<IActionResult> SendOtp([FromBody] SendOtpDTO model)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelStateErrorResponse());
            }

            var responseData = await _authService.SendOtpAsync(model);
            return StatusCode(responseData.Status, responseData);
        }

        [AllowAnonymous]
        [HttpPost("VerifyOtp")]
        public async Task<IActionResult> VerifyOtp([FromBody] VerifyOtpDTO model)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelStateErrorResponse());
            }

            var responseData = await _authService.VerifyOtpAsync(model);
            return StatusCode(responseData.Status, responseData);
        }

        [AllowAnonymous]
        [HttpPost("ForgotPassword")]
        public async Task<IActionResult> ForgotPassword([FromBody] string email)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelStateErrorResponse());
            }

            var responseData = await _authService.ForgotPasswordAsync(email);
            return StatusCode(responseData.Status, responseData);
        }

        [AllowAnonymous]
        [HttpPost("ResetPassword")]
        public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordDTO model)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelStateErrorResponse());
            }

            var responseData = await _authService.ResetPasswordAsync(model);
            return StatusCode(responseData.Status, responseData);
        }

        public class PlanRequest
        {
            public string? Plan { get; set; }
            public int UserId { get; set; }
        }
    }
}
