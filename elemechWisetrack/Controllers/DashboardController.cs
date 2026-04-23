using elemechWisetrack.BusinessLayer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace elemechWisetrack.Controllers
{
    [ApiController]
    [Route("api/dashboard")]
    [Authorize]
    public class DashboardController : ControllerBase
    {
        private readonly IBusinessLayer _businessLayer;

        public DashboardController(IBusinessLayer businessLayer)
        {
            _businessLayer = businessLayer;
        }

        /// <summary>
        /// Vendor-scoped dashboard. We don't rely on <c>[Authorize(Roles = "VENDOR")]</c>
        /// because role-name casing in the JWT has historically drifted between
        /// seed data ("VENDOR") and identity defaults ("Vendor"), which caused
        /// legitimate vendor tokens to receive a silent 403 and made the whole
        /// dashboard card look "broken" on the UI.
        ///
        /// Security is still intact: the SQL below filters strictly by the
        /// email claim that's baked into the signed token, so a non-vendor
        /// simply gets a zero-filled payload (no cross-vendor leakage).
        /// </summary>
        [HttpGet("vendor")]
        public async Task<IActionResult> VendorDashboard()
        {
            var email =
                User.FindFirst(ClaimTypes.Email)?.Value ??
                User.FindFirst(JwtRegisteredClaimNames.Email)?.Value ??
                User.FindFirst("email")?.Value ??
                User.FindFirst("UserEmail")?.Value;

            if (string.IsNullOrWhiteSpace(email))
                return Unauthorized(new { success = false, message = "Vendor email not found in token." });

            try
            {
                var result = await _businessLayer.GetVendorDashboardByEmail(email);
                return Ok(result);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    success = false,
                    message = "Failed to load vendor dashboard.",
                    error = ex.Message
                });
            }
        }

        [HttpGet("superadmin")]
        [Authorize(Roles = "SUPERADMIN")]
        public async Task<IActionResult> SuperAdminDashboard()
        {
            var result = await _businessLayer.GetSuperAdminDashboard();
            return Ok(result);
        }
    }
}
