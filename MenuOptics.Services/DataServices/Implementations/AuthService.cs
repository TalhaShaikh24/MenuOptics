using Dapper;
using MenuOptics.Data;
using MenuOptics.Models;
using MenuOptics.Models.Enums;
using MenuOptics.Services.VendorApiServices.Interfaces;
using Stripe;
using Stripe.Checkout;
using System.Data;
using System.Data.SqlClient;
using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using MenuOptics.Models.DTOs;
using MenuOptics.Services.EmailTemplates;

namespace MenuOptics.Services
{
    public class AuthService : IAuthService
    {
        private readonly DapperContext _context;
        private readonly IWebHostEnvironment _environment;
        private readonly IVendorActivityLogService _vendorActivityLog;
        private readonly IActivityLogService _activityLog;
        private readonly ITokenService _tokenService;
        private readonly ISmtpEmailService _emailService;
        private readonly IFileUploadService _fileService;
        private readonly IConfiguration _configuration;

        public AuthService(
            DapperContext context,
            IWebHostEnvironment environment,
            IVendorActivityLogService vendorActivityLog,
            IActivityLogService activityLog,
            ITokenService tokenService,
            ISmtpEmailService emailService,
            IFileUploadService fileService,
            IConfiguration configuration)
        {
            _context = context;
            _environment = environment;
            _vendorActivityLog = vendorActivityLog;
            _activityLog = activityLog;
            _tokenService = tokenService;
            _emailService = emailService;
            _fileService = fileService;
            _configuration = configuration;
        }

        public async Task<ResponseDto> LoginAsync(LoginDTO model, string? ipAddress)
        {
            var ResponseDto = new ResponseDto();
            var payload = System.Text.Json.JsonSerializer.Serialize(new { model.Username }); // never log password

            using var connection = _context.CreateConnection();
            connection.Open();

            try
            {
                var parameters = new DynamicParameters();
                parameters.Add("@Username", model.Username);
                parameters.Add("@Action", "LOGIN");

                var user = await connection.QueryFirstOrDefaultAsync<GetUserDTO>(
                    "sp_Auth", parameters, commandType: CommandType.StoredProcedure);


                if (!BCrypt.Net.BCrypt.Verify(model.Password, user.PasswordHash))
                {
                    ResponseDto.Status = 401;
                    ResponseDto.ResponseMsg = "Invalid password.";
                    return ResponseDto;
                }

                var effectiveUserId = user.ParentId.HasValue ? user.ParentId.Value : user.UserId;
                var isParent = !user.ParentId.HasValue;

                var tokenString = _tokenService.GenerateAccessToken(user);
                var refreshTokenString = _tokenService.GenerateRefreshToken();
                await _tokenService.SaveRefreshTokenAsync(user.UserId, refreshTokenString);

                ResponseDto.Status = 200;
                ResponseDto.ResponseMsg = "Login successful.";
                ResponseDto.Data = new
                {
                    UserId = effectiveUserId,
                    RestaurantName = user.RestaurantName,
                    Phone = user.Phone,
                    Address = user.Address,
                    ActualUserId = user.UserId,
                    IsParent = isParent,
                    Role = user.Role,
                    ProfilePic = user.ProfilePic,
                    Token = tokenString,
                    RefreshToken = refreshTokenString,
                    PaidBy = user.PaidBy,
                    HasViewedIntroVideo = user.HasViewedIntroVideo,
                };

                //Keep TOGGLE_INTRO_VIDEO_VIEWED part after the ResponseDto is prepared
                if (user.HasViewedIntroVideo == false)
                {
                    var updateParams = new DynamicParameters();
                    updateParams.Add("@UserId", user.UserId);
                    updateParams.Add("@HasViewedIntroVideo", true);
                    updateParams.Add("@Action", "TOGGLE_INTRO_VIDEO_VIEWED");
                    await connection.ExecuteAsync("sp_UserCRUD", updateParams, commandType: CommandType.StoredProcedure);
                }

                if (user.Role?.Contains(Role.Vendor.ToString()) == true)
                {
                    await _vendorActivityLog.LogAsync(user.UserId, "POST /api/UserApi/Login", payload,
                        System.Text.Json.JsonSerializer.Serialize(new { ResponseDto.Status, ResponseDto.ResponseMsg }), "Success");
                }
                if (user.Role?.Contains(Role.Restaurant.ToString()) == true || user.Role?.Contains(Role.Admin.ToString()) == true)
                {
                    await _activityLog.LogAsync(user.UserId, "POST /api/UserApi/Login", payload,
                        System.Text.Json.JsonSerializer.Serialize(new { ResponseDto.Status, ResponseDto.ResponseMsg }), "Success", ipAddress);
                }

                return ResponseDto;
            }
            catch (SqlException sqlEx)
            {
                ResponseDto.Status = 400;
                ResponseDto.ResponseMsg = sqlEx.Message;
                return ResponseDto;
            }
            catch (Exception ex)
            {
                ResponseDto.Status = 500;
                ResponseDto.ResponseMsg = $"{ex.Message}";
                return ResponseDto;
            }
            finally
            {
                connection.Close();
            }
        }

        public async Task<ResponseDto> LogoutAsync()
        {
            var ResponseDto = new ResponseDto();
            ResponseDto.Status = 200;
            ResponseDto.ResponseMsg = "Logout successful.";
            ResponseDto.Data = null;
            return await Task.FromResult(ResponseDto);
        }

        public async Task<ResponseDto> RefreshTokenAsync(RefreshTokenRequestDTO model)
        {
            var ResponseDto = new ResponseDto();

            if (string.IsNullOrWhiteSpace(model?.RefreshToken))
            {
                ResponseDto.Status = 400;
                ResponseDto.ResponseMsg = "Refresh token is required.";
                return ResponseDto;
            }

            try
            {
                // Validate the refresh token from DB
                var storedToken = await _tokenService.GetRefreshTokenAsync(model.RefreshToken);

                if (storedToken == null)
                {
                    ResponseDto.Status = 401;
                    ResponseDto.ResponseMsg = "Invalid refresh token.";
                    return ResponseDto;
                }

                if (storedToken.IsRevoked)
                {
                    ResponseDto.Status = 401;
                    ResponseDto.ResponseMsg = "Refresh token has been revoked.";
                    return ResponseDto;
                }

                if (storedToken.ExpiresAt < DateTime.UtcNow)
                {
                    ResponseDto.Status = 401;
                    ResponseDto.ResponseMsg = "Refresh token has expired. Please log in again.";
                    return ResponseDto;
                }

                // Fetch user data to build a fresh access token
                using var connection = _context.CreateConnection();
                connection.Open();

                var parameters = new DynamicParameters();
                parameters.Add("@UserId", storedToken.UserId);
                parameters.Add("@Action", "SELECT");

                var user = await connection.QueryFirstOrDefaultAsync<GetUserDTO>(
                    "sp_UserCRUD", parameters, commandType: CommandType.StoredProcedure);

                if (user == null || !user.IsActive)
                {
                    ResponseDto.Status = 401;
                    ResponseDto.ResponseMsg = "User not found or account is inactive.";
                    return ResponseDto;
                }

                // Rotate tokens: revoke old, issue new pair
                await _tokenService.RevokeRefreshTokenAsync(model.RefreshToken);

                var newAccessToken = _tokenService.GenerateAccessToken(user);
                var newRefreshToken = _tokenService.GenerateRefreshToken();
                await _tokenService.SaveRefreshTokenAsync(user.UserId, newRefreshToken);

                ResponseDto.Status = 200;
                ResponseDto.ResponseMsg = "Token refreshed successfully.";
                ResponseDto.Data = new
                {
                    Token = newAccessToken,
                    RefreshToken = newRefreshToken
                };

                return ResponseDto;
            }
            catch (SqlException sqlEx)
            {
                ResponseDto.Status = 400;
                ResponseDto.ResponseMsg = sqlEx.Message;
                return ResponseDto;
            }
            catch (Exception ex)
            {
                ResponseDto.Status = 500;
                ResponseDto.ResponseMsg = $"{ex.Message}";
                return ResponseDto;
            }
        }

        public async Task<ResponseDto> RevokeTokenAsync(RefreshTokenRequestDTO model)
        {
            var ResponseDto = new ResponseDto();

            if (string.IsNullOrWhiteSpace(model?.RefreshToken))
            {
                ResponseDto.Status = 400;
                ResponseDto.ResponseMsg = "Refresh token is required.";
                return ResponseDto;
            }

            try
            {
                var storedToken = await _tokenService.GetRefreshTokenAsync(model.RefreshToken);

                if (storedToken == null || storedToken.IsRevoked)
                {
                    ResponseDto.Status = 400;
                    ResponseDto.ResponseMsg = "Token is already invalid or does not exist.";
                    return ResponseDto;
                }

                await _tokenService.RevokeRefreshTokenAsync(model.RefreshToken);

                ResponseDto.Status = 200;
                ResponseDto.ResponseMsg = "Token revoked successfully.";
                return ResponseDto;
            }
            catch (SqlException sqlEx)
            {
                ResponseDto.Status = 400;
                ResponseDto.ResponseMsg = sqlEx.Message;
                return ResponseDto;
            }
            catch (Exception ex)
            {
                ResponseDto.Status = 500;
                ResponseDto.ResponseMsg = $"{ex.Message}";
                return ResponseDto;
            }
        }

        public async Task<ResponseDto> CheckUserAsync(CheckUserDTO model)
        {
            var ResponseDto = new ResponseDto();

            using var connection = _context.CreateConnection();
            connection.Open();
            try
            {
                var parameters = new DynamicParameters();
                parameters.Add("@Username", model.Email);
                parameters.Add("@Action", "CHECK_USER");

                // Returns: UserId, Email, IsRegistrationCompleted
                var result = await connection.QueryFirstOrDefaultAsync<dynamic>(
                    "sp_Auth", parameters, commandType: CommandType.StoredProcedure);


                // Nullable: treat NULL as not completed (first-time member)
                bool isCompleted = result.IsRegistrationCompleted == true;

                ResponseDto.Status = 200;
                ResponseDto.ResponseMsg = "Account found.";
                ResponseDto.Data = new
                {
                    UserId = (int)result.UserId,
                    Username = (string)result.Username,
                    IsRegistrationCompleted = isCompleted
                };
                return ResponseDto;
            }
            catch (SqlException sqlEx)
            {
                ResponseDto.Status = 400;
                ResponseDto.ResponseMsg = sqlEx.Message;
                return ResponseDto;
            }
            catch (Exception ex)
            {
                ResponseDto.Status = 500;
                ResponseDto.ResponseMsg = $"{ex.Message}";
                return ResponseDto;
            }
            finally
            {
                connection.Close();
            }
        }

        public async Task<ResponseDto> SendOtpAsync(SendOtpDTO model)
        {
            var ResponseDto = new ResponseDto();
            using var connection = _context.CreateConnection();
            connection.Open();
            try
            {
                // 1. Load the user's email address
                var selectParams = new DynamicParameters();
                selectParams.Add("@UserId", model.UserId);
                selectParams.Add("@Action", "SELECT");

                var user = await connection.QueryFirstOrDefaultAsync<GetUserDTO>(
                    "sp_UserCRUD", selectParams, commandType: CommandType.StoredProcedure);

                
                // 2. Generate 6-digit OTP
                var otp = new Random().Next(100000, 999999).ToString();

                // 3. Persist OTP in DB via sp_OtpCRUD
                var otpParams = new DynamicParameters();
                otpParams.Add("@UserId", model.UserId);
                otpParams.Add("@OtpCode", otp);
                otpParams.Add("@Action", "INSERT_OTP");

                await connection.ExecuteScalarAsync<int>(
                    "sp_OtpCRUD", otpParams, commandType: CommandType.StoredProcedure);

                // 4. Send OTP via email
                var subject = "Your Verification Code";
                var body = $@"
                        <p>Hello,</p>
                        <p>Use the code below to verify your email and complete your account setup.
                           This code expires in <strong>10 minutes</strong>.</p>
                        <h2 style='letter-spacing:4px;'>{otp}</h2>
                        <p>If you did not request this, please ignore this email.</p>";

                await _emailService.SendEmailAsync(user.Email!, subject, body);

                ResponseDto.Status = 200;
                ResponseDto.ResponseMsg = "OTP sent to your email.";
                return ResponseDto;
            }
            catch (SqlException sqlEx)
            {
                ResponseDto.Status = 400;
                ResponseDto.ResponseMsg = sqlEx.Message;
                return ResponseDto;
            }
            catch (Exception ex)
            {
                ResponseDto.Status = 500;
                ResponseDto.ResponseMsg = $"{ex.Message}";
                return ResponseDto;
            }
            finally
            {
                connection.Close();
            }
        }

        public async Task<ResponseDto> VerifyOtpAsync(VerifyOtpDTO model)
        {
            var ResponseDto = new ResponseDto();
            using var connection = _context.CreateConnection();
            connection.Open();
            try
            {
                var otpParams = new DynamicParameters();
                otpParams.Add("@UserId", model.UserId);
                otpParams.Add("@OtpCode", model.Otp);
                otpParams.Add("@Action", "VERIFY_OTP");

                // SP returns a single column: IsValid (1 or 0)
                var isValid = await connection.ExecuteScalarAsync<int>(
                    "sp_OtpCRUD", otpParams, commandType: CommandType.StoredProcedure);

                if (isValid == 1)
                {
                    ResponseDto.Status = 200;
                    ResponseDto.ResponseMsg = "OTP verified successfully.";
                    ResponseDto.Data = new { IsValid = true };
                    return ResponseDto;
                }

                ResponseDto.Status = 400;
                ResponseDto.ResponseMsg = "Invalid or expired OTP.";
                ResponseDto.Data = new { IsValid = false };
                return ResponseDto;
            }
            catch (SqlException sqlEx)
            {
                ResponseDto.Status = 400;
                ResponseDto.ResponseMsg = sqlEx.Message;
                return ResponseDto;
            }
            catch (Exception ex)
            {
                ResponseDto.Status = 500;
                ResponseDto.ResponseMsg = $"{ex.Message}";
                return ResponseDto;
            }
            finally
            {
                connection.Close();
            }
        }

        public async Task<ResponseDto> ForgotPasswordAsync(string email)
        {
            var responseDto = new ResponseDto();
            using var connection = _context.CreateConnection();
            connection.Open();
            try
            {
                var checkParams = new DynamicParameters();
                checkParams.Add("@Username", email.Trim());
                checkParams.Add("@Action", "CHECK_USER");

                var result = await connection.QueryFirstOrDefaultAsync<dynamic>(
                    "sp_Auth", checkParams, commandType: CommandType.StoredProcedure);

                if (result == null)
                {
                    responseDto.Status = 404;
                    responseDto.ResponseMsg = "No account found with that email or username.";
                    return responseDto;
                }

                int userId = (int)result.UserId;

                var selectParams = new DynamicParameters();
                selectParams.Add("@UserId", userId);
                selectParams.Add("@Action", "SELECT");

                var user = await connection.QueryFirstOrDefaultAsync<GetUserDTO>(
                    "sp_UserCRUD", selectParams, commandType: CommandType.StoredProcedure);

                if (user == null || string.IsNullOrWhiteSpace(user.Email))
                {
                    responseDto.Status = 400;
                    responseDto.ResponseMsg = "This account does not have a valid email address configured.";
                    return responseDto;
                }

                if (!user.IsActive)
                {
                    responseDto.Status = 403;
                    responseDto.ResponseMsg = "Your account is currently inactive. Please contact support.";
                    return responseDto;
                }

                var otp = Random.Shared.Next(100000, 1000000).ToString();

                var otpParams = new DynamicParameters();
                otpParams.Add("@UserId", userId);
                otpParams.Add("@OtpCode", otp);
                otpParams.Add("@Action", "INSERT_OTP");

                await connection.ExecuteScalarAsync<int>(
                    "sp_OtpCRUD", otpParams, commandType: CommandType.StoredProcedure);

                var baseUrl = _configuration["ApiBaseUrl"] ?? "https://connect.menuoptics.com";

                var htmlBody = ForgotPasswordEmailTemplate.Build(user.FirstName, otp, baseUrl);
                await _emailService.SendEmailAsync(user.Email, "Reset Your Menu Optics Password", htmlBody);

                responseDto.Status = 200;
                responseDto.ResponseMsg = "A 6-digit verification code has been sent to your email.";
                responseDto.Data = new { UserId = userId };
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

        public async Task<ResponseDto> ResetPasswordAsync(ResetPasswordDTO model)
        {
            var responseDto = new ResponseDto();
            using var connection = _context.CreateConnection();
            connection.Open();
            try
            {
                var otpParams = new DynamicParameters();
                otpParams.Add("@UserId", model.UserId);
                otpParams.Add("@OtpCode", model.Otp.Trim());
                otpParams.Add("@Action", "VERIFY_OTP");

                var isValid = await connection.ExecuteScalarAsync<int>(
                    "sp_OtpCRUD", otpParams, commandType: CommandType.StoredProcedure);

                if (isValid != 1)
                {
                    responseDto.Status = 400;
                    responseDto.ResponseMsg = "Invalid or expired verification code.";
                    return responseDto;
                }

                var updateParams = new DynamicParameters();
                updateParams.Add("@UserId", model.UserId);
                updateParams.Add("@PasswordHash", BCrypt.Net.BCrypt.HashPassword(model.NewPassword));
                updateParams.Add("@Action", "RESET_PASSWORD");

                await connection.ExecuteAsync(
                    "sp_UserCRUD", updateParams, commandType: CommandType.StoredProcedure);

                responseDto.Status = 200;
                responseDto.ResponseMsg = "Your password has been reset successfully. You can now sign in.";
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
    }
}
