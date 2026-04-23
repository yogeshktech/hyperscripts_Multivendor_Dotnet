using elemechWisetrack.BusinessLayer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace elemechWisetrack.Controllers
{
    /// <summary>
    /// Compare endpoints mirror the wishlist ones: anonymous users are tracked by IP,
    /// logged-in users by email, and IP entries migrate to email on first authenticated
    /// request. Keeping them under <c>/api/compare</c> makes the frontend calls explicit.
    /// </summary>
    [ApiController]
    [Route("api/compare")]
    [AllowAnonymous]
    public class CompareController : ControllerBase
    {
        private readonly IBusinessLayer _businessLayer;

        public CompareController(IBusinessLayer businessLayer)
        {
            _businessLayer = businessLayer;
        }

        private string GetIpAddress()
        {
            return HttpContext.Connection.RemoteIpAddress?.ToString();
        }

        [HttpPost("add/{productId}")]
        public async Task<IActionResult> AddCompareProduct(string productId)
        {
            if (string.IsNullOrEmpty(productId))
                return BadRequest("Product is required");

            string email = User.FindFirst(ClaimTypes.Email)?.Value;
            string ipAddress = GetIpAddress();

            return Ok(await _businessLayer.AddCompareProduct(productId, email, ipAddress));
        }

        [HttpGet("list")]
        public async Task<IActionResult> GetCompareProducts()
        {
            string email = User.FindFirst(ClaimTypes.Email)?.Value;
            string ipAddress = GetIpAddress();

            return Ok(await _businessLayer.GetCompareProducts(email, ipAddress));
        }

        [HttpDelete("delete/{productId}")]
        public async Task<IActionResult> DeleteCompareProduct(string productId)
        {
            if (string.IsNullOrEmpty(productId))
                return BadRequest("Product is required");

            string email = User.FindFirst(ClaimTypes.Email)?.Value;
            string ipAddress = GetIpAddress();

            return Ok(await _businessLayer.DeleteCompareProduct(productId, email, ipAddress));
        }

        [HttpDelete("clear")]
        public async Task<IActionResult> ClearCompare()
        {
            string email = User.FindFirst(ClaimTypes.Email)?.Value;
            string ipAddress = GetIpAddress();

            return Ok(await _businessLayer.ClearCompare(email, ipAddress));
        }
    }
}
