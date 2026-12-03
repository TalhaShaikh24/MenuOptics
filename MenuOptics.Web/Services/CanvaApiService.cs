using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Memory;

namespace MenuOptics.Web.Services
{
    public class CanvaApiService
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IConfiguration _configuration;
        private readonly IMemoryCache _cache;
        private readonly IDataProtector _protector;

        private const string AuthorizeEndpoint = "https://www.canva.com/api/oauth/authorize";
        private const string TokenEndpoint = "https://api.canva.com/rest/v1/oauth/token";
        private const string ImportsEndpoint = "https://api.canva.com/rest/v1/imports";
        private const string Scopes = "design:content:write design:content:read";

        public CanvaApiService(
            IHttpClientFactory httpClientFactory,
            IConfiguration configuration,
            IMemoryCache cache,
            IDataProtectionProvider dataProtectionProvider)
        {
            _httpClientFactory = httpClientFactory;
            _configuration = configuration;
            _cache = cache;
            _protector = dataProtectionProvider.CreateProtector("MenuOptics.Canva.OAuthToken.v1");
        }

        private string ClientId => _configuration["Canva:ClientId"]
            ?? throw new InvalidOperationException("Canva:ClientId is not configured.");
        private string ClientSecret => _configuration["Canva:ClientSecret"]
            ?? throw new InvalidOperationException("Canva:ClientSecret is not configured.");
        private string RedirectUri => _configuration["Canva:RedirectUri"]
            ?? throw new InvalidOperationException("Canva:RedirectUri is not configured.");

        public string BuildAuthorizationUrl(string? pendingId = null)
        {
            var verifier = Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
            var challenge = Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
            var state = Base64UrlEncode(RandomNumberGenerator.GetBytes(24));

            _cache.Set($"canva_pkce_{state}", verifier, TimeSpan.FromMinutes(10));
            if (!string.IsNullOrWhiteSpace(pendingId))
            {
                _cache.Set($"canva_state_pending_{state}", pendingId, TimeSpan.FromMinutes(10));
            }

            var query = new Dictionary<string, string>
            {
                ["code_challenge_method"] = "s256",
                ["response_type"] = "code",
                ["client_id"] = ClientId,
                ["redirect_uri"] = RedirectUri,
                ["scope"] = Scopes,
                ["code_challenge"] = challenge,
                ["state"] = state
            };

            var qs = string.Join("&", query.Select(kv =>
                $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}"));

            return $"{AuthorizeEndpoint}?{qs}";
        }

        public async Task<string> ExchangeCodeForProtectedTokenAsync(string code, string state)
        {
            if (string.IsNullOrWhiteSpace(state) ||
                !_cache.TryGetValue<string>($"canva_pkce_{state}", out var verifier) ||
                string.IsNullOrEmpty(verifier))
            {
                throw new InvalidOperationException("Invalid or expired Canva authorization state.");
            }

            _cache.Remove($"canva_pkce_{state}");

            var form = new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["code_verifier"] = verifier,
                ["redirect_uri"] = RedirectUri
            };

            var token = await RequestTokenAsync(form);
            var protectedToken = ProtectToken(token);

            if (_cache.TryGetValue<string>($"canva_state_pending_{state}", out var pendingId) && !string.IsNullOrEmpty(pendingId))
            {
                _cache.Remove($"canva_state_pending_{state}");
                _cache.Set($"canva_pending_result_{pendingId}", new CanvaPendingResult { Success = true, Token = protectedToken }, TimeSpan.FromMinutes(5));
            }

            return protectedToken;
        }

        public void RecordPendingError(string? state, string error)
        {
            if (!string.IsNullOrWhiteSpace(state) &&
                _cache.TryGetValue<string>($"canva_state_pending_{state}", out var pendingId) &&
                !string.IsNullOrEmpty(pendingId))
            {
                _cache.Remove($"canva_state_pending_{state}");
                _cache.Set($"canva_pending_result_{pendingId}", new CanvaPendingResult { Success = false, Error = error }, TimeSpan.FromMinutes(5));
            }
        }

        public CanvaPendingResult? ConsumePendingResult(string pendingId)
        {
            if (string.IsNullOrWhiteSpace(pendingId)) return null;
            if (_cache.TryGetValue<CanvaPendingResult>($"canva_pending_result_{pendingId}", out var res))
            {
                _cache.Remove($"canva_pending_result_{pendingId}");
                return res;
            }
            return null;
        }

        public class CanvaPendingResult
        {
            public bool Success { get; set; }
            public string? Token { get; set; }
            public string? Error { get; set; }
        }

        public bool TryUnprotectToken(string protectedToken, out CanvaTokenData? token)
        {
            token = null;
            if (string.IsNullOrWhiteSpace(protectedToken)) return false;
            try
            {
                var json = _protector.Unprotect(protectedToken);
                token = JsonSerializer.Deserialize<CanvaTokenData>(json);
                return token != null && !string.IsNullOrWhiteSpace(token.AccessToken);
            }
            catch
            {
                return false;
            }
        }

        public async Task<(string AccessToken, string UpdatedProtectedToken)> EnsureValidAccessTokenAsync(string protectedToken)
        {
            if (!TryUnprotectToken(protectedToken, out var token) || token == null)
            {
                throw new UnauthorizedAccessException("Canva session not found.");
            }

            if (token.ExpiresAtUtc > DateTime.UtcNow.AddSeconds(60))
            {
                return (token.AccessToken, protectedToken);
            }

            if (string.IsNullOrWhiteSpace(token.RefreshToken))
            {
                throw new UnauthorizedAccessException("Canva session expired. Please reconnect Canva.");
            }

            var form = new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = token.RefreshToken
            };

            var refreshed = await RequestTokenAsync(form);
            return (refreshed.AccessToken, ProtectToken(refreshed));
        }

        public async Task<(string EditUrl, string DesignId)> ImportMenuPdfAsync(string accessToken, string title, byte[] pdfBytes)
        {
            var client = _httpClientFactory.CreateClient();
            var safeTitle = string.IsNullOrWhiteSpace(title) ? "Menu Optics Design" : title.Trim();
            if (safeTitle.Length > 200) safeTitle = safeTitle[..200];

            var metadataJson = JsonSerializer.Serialize(new
            {
                title_base64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(safeTitle)),
                mime_type = "application/pdf"
            });

            using var request = new HttpRequestMessage(HttpMethod.Post, ImportsEndpoint);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            request.Headers.Add("Import-Metadata", metadataJson);
            request.Content = new ByteArrayContent(pdfBytes);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");

            var response = await client.SendAsync(request);
            var body = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                if ((int)response.StatusCode == 401)
                {
                    throw new UnauthorizedAccessException("Canva authorization expired.");
                }
                throw new InvalidOperationException($"Canva import failed ({(int)response.StatusCode}): {body}");
            }

            using var doc = JsonDocument.Parse(body);
            var jobId = doc.RootElement.GetProperty("job").GetProperty("id").GetString()
                ?? throw new InvalidOperationException("Canva did not return an import job ID.");

            return await PollImportJobAsync(client, accessToken, jobId);
        }

        private async Task<(string EditUrl, string DesignId)> PollImportJobAsync(HttpClient client, string accessToken, string jobId)
        {
            for (int attempt = 0; attempt < 25; attempt++)
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, $"{ImportsEndpoint}/{Uri.EscapeDataString(jobId)}");
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

                var res = await client.SendAsync(req);
                var body = await res.Content.ReadAsStringAsync();
                if (!res.IsSuccessStatusCode)
                {
                    throw new InvalidOperationException($"Canva import status check failed ({(int)res.StatusCode}): {body}");
                }

                using var doc = JsonDocument.Parse(body);
                var job = doc.RootElement.GetProperty("job");
                var status = job.GetProperty("status").GetString();

                if (string.Equals(status, "success", StringComparison.OrdinalIgnoreCase))
                {
                    var designs = job.GetProperty("result").GetProperty("designs");
                    if (designs.GetArrayLength() == 0)
                    {
                        throw new InvalidOperationException("Canva import succeeded but returned no designs.");
                    }

                    var first = designs[0];
                    var designId = first.GetProperty("id").GetString() ?? "";
                    var editUrl = first.GetProperty("urls").GetProperty("edit_url").GetString()
                        ?? throw new InvalidOperationException("Canva did not return an edit URL.");

                    return (editUrl, designId);
                }

                if (string.Equals(status, "failed", StringComparison.OrdinalIgnoreCase))
                {
                    var errMsg = job.TryGetProperty("error", out var err) && err.TryGetProperty("message", out var msg)
                        ? msg.GetString()
                        : "Canva import job failed.";
                    throw new InvalidOperationException(errMsg ?? "Canva import job failed.");
                }

                await Task.Delay(1200);
            }

            throw new TimeoutException("Timed out waiting for Canva to finish importing the menu PDF.");
        }

        private async Task<CanvaTokenData> RequestTokenAsync(Dictionary<string, string> formFields)
        {
            var client = _httpClientFactory.CreateClient();
            var basicCredentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{ClientId}:{ClientSecret}"));

            using var request = new HttpRequestMessage(HttpMethod.Post, TokenEndpoint);
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", basicCredentials);
            request.Content = new FormUrlEncodedContent(formFields);

            var response = await client.SendAsync(request);
            var body = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"Canva token exchange failed ({(int)response.StatusCode}): {body}");
            }

            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            var accessToken = root.GetProperty("access_token").GetString() ?? "";
            var refreshToken = root.TryGetProperty("refresh_token", out var rt) ? rt.GetString() : null;
            var expiresIn = root.TryGetProperty("expires_in", out var exp) ? exp.GetInt32() : 14400;

            return new CanvaTokenData
            {
                AccessToken = accessToken,
                RefreshToken = refreshToken,
                ExpiresAtUtc = DateTime.UtcNow.AddSeconds(expiresIn)
            };
        }

        private string ProtectToken(CanvaTokenData token)
        {
            return _protector.Protect(JsonSerializer.Serialize(token));
        }

        private static string Base64UrlEncode(byte[] bytes)
        {
            return Convert.ToBase64String(bytes)
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');
        }

        public class CanvaTokenData
        {
            public string AccessToken { get; set; } = string.Empty;
            public string? RefreshToken { get; set; }
            public DateTime ExpiresAtUtc { get; set; }
        }
    }
}
