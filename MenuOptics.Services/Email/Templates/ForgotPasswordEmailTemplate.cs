using System.Net;

namespace MenuOptics.Services.EmailTemplates
{
    public static class ForgotPasswordEmailTemplate
    {
        public static string Build(string? firstName, string otpCode, string baseUrl = "")
        {
            var displayName = string.IsNullOrWhiteSpace(firstName)
                ? "there"
                : WebUtility.HtmlEncode(firstName.Trim());

            var safeOtp = WebUtility.HtmlEncode(otpCode);

            var logoUrl = string.IsNullOrWhiteSpace(baseUrl)
                ? "https://menuoptics.com/images/menu%20optics_logo.png"
                : $"{baseUrl.TrimEnd('/')}/images/menu%20optics_logo.png";

            var loginUrl = string.IsNullOrWhiteSpace(baseUrl)
                ? "https://menuoptics.com/User/Login"
                : $"{baseUrl.TrimEnd('/')}/User/Login";

            return $@"<!DOCTYPE html>
<html lang=""en"">
<head>
  <meta charset=""UTF-8"" />
  <meta name=""viewport"" content=""width=device-width, initial-scale=1.0"" />
  <title>Reset Your Password - Menu Optics</title>
  <style>
    @import url('https://fonts.googleapis.com/css2?family=Inter:wght@400;500;600;700;800&display=swap');
    * {{ margin: 0; padding: 0; box-sizing: border-box; }}
    body {{
      background-color: #f8fafc;
      font-family: 'Inter', -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, sans-serif;
      color: #1f2937;
      padding: 30px 12px;
      -webkit-font-smoothing: antialiased;
    }}
    .email-wrapper {{
      max-width: 600px;
      margin: 0 auto;
      background: #ffffff;
      border-radius: 16px;
      overflow: hidden;
      box-shadow: 0 4px 24px rgba(0,0,0,0.08);
      border: 1px solid #e5e7eb;
    }}
    .header {{
      background: linear-gradient(135deg, #f08d11 0%, #ff9f2e 100%);
      padding: 34px 36px 28px;
      text-align: center;
    }}
    .header-logo-wrap {{
      display: inline-block;
      background: #ffffff;
      border-radius: 12px;
      padding: 8px 20px;
      margin-bottom: 16px;
      box-shadow: 0 2px 10px rgba(0,0,0,0.12);
    }}
    .header-logo-wrap img {{
      height: 38px;
      width: auto;
      display: block;
    }}
    .header h1 {{
      font-size: 24px;
      font-weight: 800;
      color: #ffffff;
      margin-bottom: 6px;
    }}
    .header p {{
      font-size: 13.5px;
      color: rgba(255,255,255,0.92);
    }}
    .body {{
      padding: 36px 36px 30px;
    }}
    .greeting {{
      font-size: 16px;
      font-weight: 600;
      color: #111827;
      margin-bottom: 12px;
    }}
    .lead-text {{
      font-size: 14.5px;
      color: #4b5563;
      line-height: 1.65;
      margin-bottom: 24px;
    }}
    .otp-box {{
      background: #fff7ed;
      border: 2px dashed #f08d11;
      border-radius: 14px;
      padding: 24px 20px;
      text-align: center;
      margin-bottom: 24px;
    }}
    .otp-label {{
      font-size: 11.5px;
      font-weight: 700;
      text-transform: uppercase;
      letter-spacing: 1.2px;
      color: #c2410c;
      margin-bottom: 10px;
    }}
    .otp-code {{
      font-size: 36px;
      font-weight: 800;
      letter-spacing: 10px;
      color: #111827;
      font-family: 'Courier New', Courier, monospace;
      padding-left: 10px;
    }}
    .otp-expiry {{
      font-size: 12.5px;
      color: #6b7280;
      margin-top: 10px;
    }}
    .security-note {{
      background: #f9fafb;
      border-left: 4px solid #9ca3af;
      border-radius: 6px;
      padding: 14px 16px;
      font-size: 13px;
      color: #4b5563;
      line-height: 1.55;
      margin-bottom: 22px;
    }}
    .footer {{
      background: #f9fafb;
      border-top: 1px solid #e5e7eb;
      padding: 20px 36px;
      text-align: center;
      font-size: 12px;
      color: #9ca3af;
      line-height: 1.6;
    }}
    .footer a {{
      color: #f08d11;
      text-decoration: none;
      font-weight: 600;
    }}
  </style>
</head>
<body>
  <div class=""email-wrapper"">
    <div class=""header"">
      <div class=""header-logo-wrap"">
        <img src=""{logoUrl}"" alt=""Menu Optics"" />
      </div>
      <h1>Password Reset Request</h1>
      <p>Use the verification code below to set a new password</p>
    </div>

    <div class=""body"">
      <p class=""greeting"">Hello {displayName},</p>
      <p class=""lead-text"">
        We received a request to reset the password for your <strong>Menu Optics</strong> account.
        Enter the 6-digit verification code below on the password reset page to create your new password:
      </p>

      <div class=""otp-box"">
        <div class=""otp-label"">Your Verification Code</div>
        <div class=""otp-code"">{safeOtp}</div>
        <div class=""otp-expiry"">This code will expire in <strong>10 minutes</strong>.</div>
      </div>

      <div class=""security-note"">
        <strong>Didn't request this?</strong><br />
        If you did not request a password reset, you can safely ignore this email. Your password will remain unchanged.
      </div>
    </div>

    <div class=""footer"">
      <p>&copy; {DateTime.UtcNow.Year} Menu Optics. All rights reserved.</p>
      <p><a href=""{loginUrl}"">Sign in to Menu Optics</a></p>
    </div>
  </div>
</body>
</html>";
        }
    }
}
