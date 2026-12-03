using System.Text.Json;
using MenuOptics.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MenuOptics.Controllers
{
    public class CanvaController : Controller
    {
        private readonly CanvaApiService _canvaService;
        private const string CanvaCookieName = "CanvaAuth";

        public CanvaController(CanvaApiService canvaService)
        {
            _canvaService = canvaService;
        }

        [HttpGet("/Canva/Status")]
        public IActionResult Status()
        {
            var hasCookie = Request.Cookies.TryGetValue(CanvaCookieName, out var token)
                            && _canvaService.TryUnprotectToken(token, out _);
            return Json(new { connected = hasCookie });
        }

        [HttpGet("/Canva/LogoDataUrl")]
        public async Task<IActionResult> LogoDataUrl([FromQuery] string url)
        {
            if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                return BadRequest();
            }

            try
            {
                var client = HttpContext.RequestServices.GetRequiredService<IHttpClientFactory>().CreateClient();
                var res = await client.GetAsync(uri);
                if (!res.IsSuccessStatusCode) return NotFound();

                var contentType = res.Content.Headers.ContentType?.MediaType ?? "image/png";
                var bytes = await res.Content.ReadAsByteArrayAsync();
                var dataUrl = $"data:{contentType};base64,{Convert.ToBase64String(bytes)}";
                return Json(new { dataUrl });
            }
            catch
            {
                return NotFound();
            }
        }

        [HttpGet("/Canva/Connect")]
        public IActionResult Connect([FromQuery] string? pendingId = null)
        {
            var url = _canvaService.BuildAuthorizationUrl(pendingId);
            return Redirect(url);
        }

        [HttpGet("/Canva/PollAuth")]
        public IActionResult PollAuth([FromQuery] string? pendingId)
        {
            var result = _canvaService.ConsumePendingResult(pendingId ?? "");
            if (result == null) return Json(new { ready = false });
            if (result.Success && !string.IsNullOrWhiteSpace(result.Token))
            {
                SetCanvaCookie(result.Token);
                return Json(new { ready = true, success = true, token = result.Token });
            }
            return Json(new { ready = true, success = false, error = result.Error ?? "Canva authorization failed." });
        }

        [AllowAnonymous]
        [HttpGet("/Canva/Callback")]
        public async Task<IActionResult> Callback([FromQuery] string? code, [FromQuery] string? state, [FromQuery] string? error, [FromQuery] string? error_description)
        {
            if (!string.IsNullOrWhiteSpace(error))
            {
                var msg = string.IsNullOrWhiteSpace(error_description) ? error : error_description;
                _canvaService.RecordPendingError(state, msg);
                return Content(BuildPopupCloseHtml(false, msg), "text/html");
            }

            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(state))
            {
                _canvaService.RecordPendingError(state, "Missing authorization code from Canva.");
                return Content(BuildPopupCloseHtml(false, "Missing authorization code from Canva."), "text/html");
            }

            try
            {
                var protectedToken = await _canvaService.ExchangeCodeForProtectedTokenAsync(code, state);
                SetCanvaCookie(protectedToken);
                return Content(BuildPopupCloseHtml(true, protectedToken), "text/html");
            }
            catch (Exception ex)
            {
                _canvaService.RecordPendingError(state, ex.Message);
                return Content(BuildPopupCloseHtml(false, ex.Message), "text/html");
            }
        }

        [HttpPost("/Canva/SaveToken")]
        public IActionResult SaveToken([FromBody] SaveCanvaTokenRequest request)
        {
            if (request == null || !_canvaService.TryUnprotectToken(request.Token ?? "", out _))
            {
                return BadRequest(new { status = 400, responseMsg = "Invalid Canva token." });
            }

            SetCanvaCookie(request.Token!);
            return Ok(new { status = 200, responseMsg = "Canva connected successfully." });
        }

        [HttpPost("/Canva/Disconnect")]
        public IActionResult Disconnect()
        {
            Response.Cookies.Delete(CanvaCookieName, new CookieOptions { Path = "/" });
            return Ok(new { status = 200 });
        }

        [HttpPost("/Canva/ImportMenuPdf")]
        [RequestSizeLimit(25_000_000)]
        public async Task<IActionResult> ImportMenuPdf([FromBody] ImportCanvaMenuRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.PdfBase64))
            {
                return BadRequest(new { status = 400, responseMsg = "Menu PDF data is required." });
            }

            var protectedToken = Request.Cookies.TryGetValue(CanvaCookieName, out var cookieToken) && !string.IsNullOrWhiteSpace(cookieToken)
                ? cookieToken
                : request.CanvaToken;

            if (string.IsNullOrWhiteSpace(protectedToken))
            {
                return Unauthorized(new { status = 401, responseMsg = "Please connect your Canva account first." });
            }

            try
            {
                var (accessToken, updatedProtectedToken) = await _canvaService.EnsureValidAccessTokenAsync(protectedToken);
                if (!string.Equals(updatedProtectedToken, protectedToken, StringComparison.Ordinal))
                {
                    SetCanvaCookie(updatedProtectedToken);
                }

                var pdfBytes = Convert.FromBase64String(request.PdfBase64);
                var (editUrl, designId) = await _canvaService.ImportMenuPdfAsync(accessToken, request.Title ?? "Menu Optics Design", pdfBytes);

                return Ok(new
                {
                    status = 200,
                    responseMsg = "Menu imported to Canva successfully.",
                    data = new { editUrl, designId }
                });
            }
            catch (UnauthorizedAccessException ex)
            {
                Response.Cookies.Delete(CanvaCookieName, new CookieOptions { Path = "/" });
                return Unauthorized(new { status = 401, responseMsg = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { status = 500, responseMsg = ex.Message });
            }
        }

        private void SetCanvaCookie(string protectedToken)
        {
            Response.Cookies.Append(CanvaCookieName, protectedToken, new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Lax,
                Expires = DateTimeOffset.UtcNow.AddDays(30),
                Path = "/"
            });
        }

        private static string BuildPopupCloseHtml(bool success, string payload)
        {
            var jsonPayload = JsonSerializer.Serialize(new
            {
                type = success ? "canva-connected" : "canva-error",
                token = success ? payload : null,
                error = success ? null : payload
            });

            return $@"<!DOCTYPE html>
<html>
<head><meta charset=""utf-8""><title>Canva Authorization</title></head>
<body style=""font-family: sans-serif; text-align: center; padding-top: 60px; color: #374151;"">
<p>{(success ? "Canva connected! Returning to Menu Optics..." : "Authorization failed. You can close this window.")}</p>
<script>
    if (window.opener) {{
        window.opener.postMessage({jsonPayload}, '*');
    }}
    window.close();
</script>
</body>
</html>";
        }

        public class SaveCanvaTokenRequest
        {
            public string? Token { get; set; }
        }

        public class ImportCanvaMenuRequest
        {
            public string? Title { get; set; }
            public string? PdfBase64 { get; set; }
            public string? CanvaToken { get; set; }
        }
    }
}
