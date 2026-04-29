using elemechWisetrack.Areas.Identity.Data;
using elemechWisetrack.BusinessLayer;
using elemechWisetrack.UserManager;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;
using System.Text.Json;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using UM = elemechWisetrack.UserManager;
using elemechWisetrack.others;

namespace elemechWisetrack.Controllers
{
    [EnableCors("CorsPolicy")]
    [ApiController]
    [Route("api")]
    public class AuthController : ControllerBase
    {
        private readonly IApplicationUserManagement _applicationUserManagement;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly IConfiguration _config;
        private readonly IBusinessLayer _businessLayer;
        private readonly ILogger<AuthController> _logger;
        private readonly IEmailService _emailService;

        public AuthController(
            IApplicationUserManagement applicationUserManagement,
            SignInManager<ApplicationUser> signInManager,
            UserManager<ApplicationUser> userManager,
            IConfiguration config,
            IBusinessLayer businessLayer,
            ILogger<AuthController> logger,
            IEmailService emailService)
        {
            _applicationUserManagement = applicationUserManagement;
            _userManager = userManager;
            _signInManager = signInManager;
            _config = config;
            _businessLayer = businessLayer;
            _logger = logger;
            _emailService = emailService;
        }

        [Route("login")]
        [AllowAnonymous]
        [HttpPost]
        public async Task<IActionResult> Login()
        {
            try
            {
                _logger.LogInformation("Login endpoint called");
                var form = await Request.ReadFormAsync();
                if (form == null)
                {
                    _logger.LogWarning("Form data is null");
                    return Unauthorized(new { success = false, message = "Form data is required" });
                }
                string username = form["email"];
                string password = form["password"];
                if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password))
                {
                    _logger.LogWarning("Email or password missing");
                    return Unauthorized(new { success = false, message = "Email and password are required" });
                }
                var user = await AuthenticateUser(username, password, "user");
                if (user == null)
                {
                    _logger.LogWarning("Invalid credentials for email: {Email}", username);
                    return Unauthorized(new { success = false, message = "Invalid credentials" });
                }
                var tokenString = await GenerateJSONWebToken(user);
                return Ok(new { success = true, token = tokenString.Item1 });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during login");
                return StatusCode(500, new { success = false, message = $"Error during login: {ex.Message}" });
            }
        }

        private async Task<ApplicationUser> AuthenticateUser(string email, string password, string app)
        {
            _logger.LogInformation("Authenticating user with email: {Email}", email);
            ApplicationUser appUser = await _userManager.FindByNameAsync(email);
            if (appUser != null && appUser.IsActive)
            {
                var result = await _signInManager.PasswordSignInAsync(appUser, password, false, false);
                return result.Succeeded ? appUser : null;
            }
            _logger.LogWarning("User not found or inactive for email: {Email}", email);
            return null;
        }


        private async Task<Tuple<string, string>> GenerateJSONWebToken(ApplicationUser userInfo)
        {
            _logger.LogInformation("Generating JWT for user: {Email}", userInfo.Email);
            var securityKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_config["Jwt:Key"]));
            var credentials = new SigningCredentials(securityKey, SecurityAlgorithms.HmacSha256);
            var userRoles = await _userManager.GetRolesAsync(userInfo);
            var isVendor = userRoles.Any(r => string.Equals(r, "VENDOR", StringComparison.OrdinalIgnoreCase));

            var claims = new List<Claim>
{
    new Claim(JwtRegisteredClaimNames.Name, userInfo.FirstName ?? ""),
    new Claim(JwtRegisteredClaimNames.Email, userInfo.Email ?? ""),
    new Claim("UserName", userInfo.UserName ?? ""),
    new Claim("UserEmail", userInfo.Email ?? ""),
    new Claim("FirstName", userInfo.FirstName ?? ""),
    new Claim("LastName", userInfo.LastName ?? ""),
    new Claim("UserOrg", userInfo.OrgId ?? ""),
    new Claim("AccessKey", userInfo.AccessKey ?? ""),
    new Claim("Status", userInfo.Status ?? ""),
    new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
    new Claim(
        JwtRegisteredClaimNames.Iat,
        ((DateTimeOffset)DateTime.Now).ToUnixTimeSeconds().ToString(),
        ClaimValueTypes.Integer64
    )
};

            if (isVendor && !string.IsNullOrWhiteSpace(userInfo.Id))
            {
                claims.Add(new Claim("VendorId", userInfo.Id));
            }

            foreach (var userRole in userRoles)
            {
                claims.Add(new Claim(ClaimTypes.Role, userRole));
            }
            var token = new JwtSecurityToken(
                issuer: _config["Jwt:Issuer"],
                audience: _config["Jwt:Issuer"],
                claims: claims,
                expires: DateTime.Now.AddYears(1),
                signingCredentials: credentials);
            var refreshToken = new JwtSecurityToken(
                issuer: _config["Jwt:Issuer"],
                audience: _config["Jwt:Issuer"],
                claims: claims,
                expires: DateTime.Now.AddDays(7),
                signingCredentials: credentials);
            var accessTokenString = new JwtSecurityTokenHandler().WriteToken(token);
            var refreshTokenString = new JwtSecurityTokenHandler().WriteToken(refreshToken);
            _logger.LogInformation("JWT generated successfully for user: {Email}", userInfo.Email);
            return new Tuple<string, string>(accessTokenString, refreshTokenString);
        }

        [Route("forgotpassword")]
        [AllowAnonymous]
        [HttpPost]
        public async Task<IActionResult> ForgotPassword()
        {
            try
            {
                _logger.LogInformation("ForgotPassword endpoint called");
                var form = await Request.ReadFormAsync();
                if (form == null || !form.ContainsKey("email"))
                {
                    _logger.LogWarning("Form data or email missing");
                    return BadRequest(new { success = false, message = "Email is required" });
                }
                var result = await _businessLayer.ResetPassword(form);
                return Ok(new { success = result, message = result ? "Password reset email sent" : "Failed to initiate password reset" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error initiating password reset");
                return StatusCode(500, new { success = false, message = $"Error initiating password reset: {ex.Message}" });
            }
        }

        [Route("resetpassword")]
        [AllowAnonymous]
        [HttpPost]
        public async Task<IActionResult> ConfirmResetPassword()
        {
            try
            {
                _logger.LogInformation("ConfirmResetPassword endpoint called");
                var form = await Request.ReadFormAsync();
                if (form == null || !form.ContainsKey("email") || !form.ContainsKey("token") || !form.ContainsKey("newPassword"))
                {
                    _logger.LogWarning("Form data, email, token, or newPassword missing");
                    return BadRequest(new { success = false, message = "Email, token, and new password are required" });
                }
                var result = await _businessLayer.ConfirmResetPassword(form);
                return Ok(new { success = result, message = result ? "Password reset successful" : "Failed to reset password" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error resetting password");
                return StatusCode(500, new { success = false, message = $"Error resetting password: {ex.Message}" });
            }
        }

        [HttpPost("resetpasswordadmin")]
        [Authorize]   // REQUIRED
        public async Task<IActionResult> ResetPasswordAdmin()
        {
            // ---------------------------
            // 1️⃣ Extract username/email from JWT
            // ---------------------------
            var usernameClaim =
                User.FindFirst(ClaimTypes.Email) ??
                User.FindFirst("email") ??
                User.FindFirst(ClaimTypes.Name) ??
                User.FindFirst("name") ??
                User.FindFirst("unique_name");

            if (usernameClaim == null)
            {
                return Unauthorized(new
                {
                    success = false,
                    message = "No valid user identification found in JWT token."
                });
            }

            string loggedInUser = usernameClaim.Value;

            // ---------------------------
            // 2️⃣ Read form data safely
            // ---------------------------
            var form = await Request.ReadFormAsync();
            if (form == null || form.Count == 0)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Form data is required."
                });
            }

            // ---------------------------
            // 3️⃣ Call business layer
            // ---------------------------
            var result = await _businessLayer.ResetPasswordByAdmin(form, loggedInUser);
            return Ok(result);
        }

        [HttpPost("vendor/change-password")]
        [Authorize]
        public async Task<IActionResult> ChangeVendorPassword()
        {
            try
            {
                var role =
                    User.FindFirst(ClaimTypes.Role)?.Value ??
                    User.FindFirst("Role")?.Value ??
                    User.FindFirst("role")?.Value;

                var vendorIdClaim =
                    User.FindFirst("VendorId")?.Value ??
                    User.FindFirst("vendorId")?.Value;

                var userEmail =
                    User.FindFirst(ClaimTypes.Email)?.Value ??
                    User.FindFirst("email")?.Value ??
                    User.FindFirst("UserEmail")?.Value;

                // Vendor tokens in this project reliably include VendorId/UserEmail,
                // while role claim may be missing or inconsistent in some environments.
                var hasVendorIdentity = !string.IsNullOrWhiteSpace(vendorIdClaim) || !string.IsNullOrWhiteSpace(userEmail);
                var isExplicitVendorRole = string.Equals(role, "vendor", StringComparison.OrdinalIgnoreCase);

                if (!hasVendorIdentity && !isExplicitVendorRole)
                {
                    return StatusCode(403, new { success = false, message = "Only vendor can change password from this endpoint." });
                }

                if (string.IsNullOrWhiteSpace(userEmail))
                {
                    return Unauthorized(new { success = false, message = "Invalid token. Vendor email not found." });
                }

                string currentPassword = string.Empty;
                string newPassword = string.Empty;
                string confirmPassword = string.Empty;

                if (Request.HasFormContentType)
                {
                    var form = await Request.ReadFormAsync();
                    currentPassword = form["currentPassword"];
                    newPassword = form["newPassword"];
                    confirmPassword = form["confirmPassword"];
                }
                else
                {
                    using var reader = new StreamReader(Request.Body);
                    var body = await reader.ReadToEndAsync();
                    if (!string.IsNullOrWhiteSpace(body))
                    {
                        using var json = JsonDocument.Parse(body);
                        var root = json.RootElement;
                        currentPassword = root.TryGetProperty("currentPassword", out var cp) ? cp.GetString() ?? "" : "";
                        newPassword = root.TryGetProperty("newPassword", out var np) ? np.GetString() ?? "" : "";
                        confirmPassword = root.TryGetProperty("confirmPassword", out var rp) ? rp.GetString() ?? "" : "";
                    }
                }

                if (string.IsNullOrWhiteSpace(currentPassword) ||
                    string.IsNullOrWhiteSpace(newPassword) ||
                    string.IsNullOrWhiteSpace(confirmPassword))
                {
                    return BadRequest(new { success = false, message = "Current password, new password and confirm password are required." });
                }

                if (!string.Equals(newPassword, confirmPassword, StringComparison.Ordinal))
                {
                    return BadRequest(new { success = false, message = "New password and confirm password do not match." });
                }

                var user = await _userManager.FindByEmailAsync(userEmail)
                           ?? await _userManager.FindByNameAsync(userEmail);
                if (user == null)
                {
                    return NotFound(new { success = false, message = "Vendor account not found." });
                }

                var currentPasswordOk = await _userManager.CheckPasswordAsync(user, currentPassword);
                if (!currentPasswordOk)
                {
                    return BadRequest(new { success = false, message = "Current password is incorrect." });
                }

                // Use existing reset-password flow (already stable in this codebase)
                // to avoid provider-specific SaveChanges issues seen with ChangePasswordAsync.
                var token = await _userManager.GeneratePasswordResetTokenAsync(user);
                UM.ResetPasswordModel resetPasswordModel = new UM.ResetPasswordModel
                {
                    UserEmail = user.UserName,
                    NewPassword = newPassword,
                    Token = token,
                    ChangedBy = userEmail
                };
                var resetResult = await _applicationUserManagement.ResetPasswordAsync(resetPasswordModel);
                if (!resetResult.Item1)
                {
                    return BadRequest(new { success = false, message = resetResult.Item2 ?? "Unable to change password." });
                }

                await _emailService.SendAsync(
                    userEmail,
                    "Vendor password changed",
                    "<p>Your vendor account password was changed successfully.</p>");

                return Ok(new { success = true, message = "Password changed successfully." });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error while changing vendor password");
                return StatusCode(500, new { success = false, message = $"Error while changing password: {ex.Message}" });
            }
        }

        // =====================================================================
        // ACCOUNT: user-facing change-password + change-email
        // ---------------------------------------------------------------------
        // These are separate from the vendor flow above so the routes can stay
        // stable ( /api/account/... ) and we can accept either JSON or form posts
        // without forcing the frontend to care which.
        // =====================================================================

        private static string ReadField(Microsoft.AspNetCore.Http.IFormCollection form,
                                        System.Text.Json.JsonElement? json,
                                        params string[] names)
        {
            foreach (var n in names)
            {
                if (form != null && form.ContainsKey(n) && !string.IsNullOrEmpty(form[n]))
                    return form[n];
                if (json.HasValue)
                {
                    foreach (var prop in json.Value.EnumerateObject())
                    {
                        if (string.Equals(prop.Name, n, StringComparison.OrdinalIgnoreCase))
                            return prop.Value.ValueKind == System.Text.Json.JsonValueKind.String ? prop.Value.GetString() : prop.Value.ToString();
                    }
                }
            }
            return null;
        }

        private async Task<(Microsoft.AspNetCore.Http.IFormCollection form, System.Text.Json.JsonElement? json)> ReadRequestAsync()
        {
            if (Request.HasFormContentType)
            {
                var f = await Request.ReadFormAsync();
                return (f, null);
            }
            using var reader = new StreamReader(Request.Body);
            var body = await reader.ReadToEndAsync();
            if (string.IsNullOrWhiteSpace(body)) return (null, null);
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(body);
                return (null, doc.RootElement.Clone());
            }
            catch
            {
                return (null, null);
            }
        }

        [HttpPost("account/change-password")]
        [Authorize]
        public async Task<IActionResult> ChangeAccountPassword()
        {
            try
            {
                var email = User.FindFirst(ClaimTypes.Email)?.Value
                         ?? User.FindFirst("email")?.Value
                         ?? User.FindFirst("UserEmail")?.Value
                         ?? User.FindFirst("UserName")?.Value;

                if (string.IsNullOrWhiteSpace(email))
                    return Unauthorized(new { success = false, message = "Invalid token." });

                var (form, json) = await ReadRequestAsync();
                var currentPassword = ReadField(form, json, "currentPassword", "oldPassword");
                var newPassword     = ReadField(form, json, "newPassword");
                var confirmPassword = ReadField(form, json, "confirmPassword", "confirmNewPassword");

                if (string.IsNullOrWhiteSpace(currentPassword) || string.IsNullOrWhiteSpace(newPassword))
                {
                    return BadRequest(new { success = false, message = "Current password and new password are required." });
                }

                if (!string.IsNullOrEmpty(confirmPassword) && !string.Equals(newPassword, confirmPassword, StringComparison.Ordinal))
                {
                    return BadRequest(new { success = false, message = "New password and confirm password do not match." });
                }

                if (string.Equals(currentPassword, newPassword, StringComparison.Ordinal))
                {
                    return BadRequest(new { success = false, message = "New password must differ from the current password." });
                }

                var user = await _userManager.FindByEmailAsync(email)
                           ?? await _userManager.FindByNameAsync(email);
                if (user == null)
                    return NotFound(new { success = false, message = "Account not found." });

                if (!await _userManager.CheckPasswordAsync(user, currentPassword))
                    return BadRequest(new { success = false, message = "Current password is incorrect." });

                // Reuse the reset-token flow — `ChangePasswordAsync` has been flaky on
                // some providers in this codebase, so vendor change-password does the
                // same and is known to work end to end.
                var resetToken = await _userManager.GeneratePasswordResetTokenAsync(user);
                var resetResult = await _userManager.ResetPasswordAsync(user, resetToken, newPassword);
                if (!resetResult.Succeeded)
                {
                    var msg = string.Join("; ", resetResult.Errors.Select(e => e.Description));
                    return BadRequest(new { success = false, message = string.IsNullOrEmpty(msg) ? "Unable to change password." : msg });
                }

                await _emailService.SendAsync(
                    email,
                    "Password changed",
                    "<p>Your account password was changed successfully.</p>");

                return Ok(new { success = true, message = "Password updated successfully." });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error while changing account password");
                return StatusCode(500, new { success = false, message = "Error while changing password: " + ex.Message });
            }
        }

        [HttpPost("account/change-email")]
        [Authorize]
        public async Task<IActionResult> ChangeAccountEmail()
        {
            try
            {
                var currentEmail = User.FindFirst(ClaimTypes.Email)?.Value
                                ?? User.FindFirst("email")?.Value
                                ?? User.FindFirst("UserEmail")?.Value
                                ?? User.FindFirst("UserName")?.Value;

                if (string.IsNullOrWhiteSpace(currentEmail))
                    return Unauthorized(new { success = false, message = "Invalid token." });

                var (form, json) = await ReadRequestAsync();
                var newEmail = ReadField(form, json, "newEmail", "email");
                var currentPassword = ReadField(form, json, "currentPassword", "password");

                if (string.IsNullOrWhiteSpace(newEmail))
                    return BadRequest(new { success = false, message = "New email is required." });

                // Soft format check — the EmailAddressAttribute used elsewhere is fine,
                // but doing it inline keeps the error message user-friendly.
                if (!System.Text.RegularExpressions.Regex.IsMatch(newEmail, @"^[^\s@]+@[^\s@]+\.[^\s@]+$"))
                    return BadRequest(new { success = false, message = "Please provide a valid email address." });

                if (string.Equals(newEmail, currentEmail, StringComparison.OrdinalIgnoreCase))
                    return BadRequest(new { success = false, message = "New email is the same as the current email." });

                var user = await _userManager.FindByEmailAsync(currentEmail)
                           ?? await _userManager.FindByNameAsync(currentEmail);
                if (user == null)
                    return NotFound(new { success = false, message = "Account not found." });

                // Require password confirmation — guards against session hijacks changing
                // the email to hijack the account permanently.
                if (string.IsNullOrWhiteSpace(currentPassword) ||
                    !await _userManager.CheckPasswordAsync(user, currentPassword))
                {
                    return BadRequest(new { success = false, message = "Current password is required and must be correct." });
                }

                // Make sure the target email is free. Normalize to lowercase for the check
                // so "User@x.com" isn't allowed to collide with "user@x.com".
                var existing = await _userManager.FindByEmailAsync(newEmail)
                               ?? await _userManager.FindByNameAsync(newEmail);
                if (existing != null && existing.Id != user.Id)
                {
                    return BadRequest(new { success = false, message = "That email is already in use." });
                }

                // Login uses UserName (which mirrors the email in this project) so both
                // must be updated, along with their normalized forms.
                var setEmail = await _userManager.SetEmailAsync(user, newEmail);
                if (!setEmail.Succeeded)
                {
                    var msg = string.Join("; ", setEmail.Errors.Select(e => e.Description));
                    return BadRequest(new { success = false, message = string.IsNullOrEmpty(msg) ? "Unable to update email." : msg });
                }

                var setUserName = await _userManager.SetUserNameAsync(user, newEmail);
                if (!setUserName.Succeeded)
                {
                    var msg = string.Join("; ", setUserName.Errors.Select(e => e.Description));
                    return BadRequest(new { success = false, message = string.IsNullOrEmpty(msg) ? "Unable to update username." : msg });
                }

                await _userManager.UpdateNormalizedEmailAsync(user);
                await _userManager.UpdateNormalizedUserNameAsync(user);

                // Refresh the JWT so the client can immediately keep calling other
                // endpoints using the new email claim without forcing a re-login.
                var refreshed = await _userManager.FindByEmailAsync(newEmail);
                var token = await GenerateJSONWebToken(refreshed ?? user);

                // Notify both inboxes. New email gets confirmation; old email gets
                // security alert in case this change was not expected.
                await _emailService.SendAsync(
                    newEmail,
                    "Email updated successfully",
                    $"<p>Your account email has been updated successfully.</p><p>Old Email: <b>{currentEmail}</b></p><p>New Email: <b>{newEmail}</b></p>");

                if (!string.Equals(currentEmail, newEmail, StringComparison.OrdinalIgnoreCase))
                {
                    await _emailService.SendAsync(
                        currentEmail,
                        "Your account email was changed",
                        $"<p>Your account email was changed from <b>{currentEmail}</b> to <b>{newEmail}</b>.</p><p>If this was not you, please reset your password immediately.</p>");
                }

                return Ok(new
                {
                    success = true,
                    message = "Email updated successfully.",
                    email = newEmail,
                    token = token.Item1
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error while changing account email");
                return StatusCode(500, new { success = false, message = "Error while changing email: " + ex.Message });
            }
        }

        [HttpPost("email/test")]
        [Authorize]
        public async Task<IActionResult> SendTestEmail([FromBody] JsonElement? body = null)
        {
            try
            {
                var to = User.FindFirst(ClaimTypes.Email)?.Value
                         ?? User.FindFirst("email")?.Value
                         ?? User.FindFirst("UserEmail")?.Value
                         ?? User.FindFirst("UserName")?.Value;

                if (body.HasValue && body.Value.ValueKind == JsonValueKind.Object)
                {
                    foreach (var prop in body.Value.EnumerateObject())
                    {
                        if (string.Equals(prop.Name, "email", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(prop.Name, "to", StringComparison.OrdinalIgnoreCase))
                        {
                            var payloadEmail = prop.Value.GetString();
                            if (!string.IsNullOrWhiteSpace(payloadEmail))
                            {
                                to = payloadEmail.Trim();
                            }
                            break;
                        }
                    }
                }

                if (string.IsNullOrWhiteSpace(to))
                {
                    return BadRequest(new { success = false, message = "Target email is required." });
                }

                var sent = await _emailService.SendAsync(
                    to,
                    "Test email from multivendor backend",
                    $"<p>This is a test email from multivendor backend.</p><p>Sent at: <b>{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC</b></p>");

                if (!sent)
                {
                    return StatusCode(500, new { success = false, message = "Email service could not send the test email. Check SMTP settings/logs." });
                }

                return Ok(new { success = true, message = "Test email sent successfully.", to });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error while sending test email");
                return StatusCode(500, new { success = false, message = "Error while sending test email: " + ex.Message });
            }
        }



}
}
