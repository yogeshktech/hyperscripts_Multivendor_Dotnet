using CareerCracker.S3Services;
using elemechWisetrack.BusinessLayer;
using elemechWisetrack.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace elemechWisetrack.Controllers
{
    [ApiController]
    [Route("api/user")]
    [Authorize]
    public class UserController : ControllerBase
    {
        private readonly IBusinessLayer _businessLayer;
        public UserController(IBusinessLayer businessLayer)
        {
            _businessLayer = businessLayer;
        }


        private string GetIpAddress()
        {
            return HttpContext.Connection.RemoteIpAddress?.ToString();
        }

        [HttpPost("add/{productId}")]
        [AllowAnonymous]
        public async Task<IActionResult> AddWishListProduct(string productId)
        {
            if (string.IsNullOrEmpty(productId))
                return BadRequest("Product is required");

            string email = User.FindFirst(ClaimTypes.Email)?.Value;
            string ipAddress = GetIpAddress();

            return Ok(await _businessLayer.AddWishListProduct(productId, email, ipAddress));
        }

        // ✅ GET WISHLIST
        [HttpGet("list")]
        [AllowAnonymous]
        public async Task<IActionResult> GetWishListProduct()
        {
            string email = User.FindFirst(ClaimTypes.Email)?.Value;
            string ipAddress = GetIpAddress();

            return Ok(await _businessLayer.GetWishListProduct(email, ipAddress));
        }

        // ✅ DELETE WISHLIST
        [HttpDelete("delete/{productId}")]
        [AllowAnonymous]
        public async Task<IActionResult> DeleteWishListProduct(string productId)
        {
            if (string.IsNullOrEmpty(productId))
                return BadRequest("Product is required");

            string email = User.FindFirst(ClaimTypes.Email)?.Value;
            string ipAddress = GetIpAddress();

            return Ok(await _businessLayer.DeleteWishListProduct(productId, email, ipAddress));
        }

        // CREATE
        [HttpPost("contact")]
        public async Task<IActionResult> Create(ContactUsModel model)
        {
            var result = await _businessLayer.CreateContact(model);
            return Ok(result);
        }

        // GET ALL
        [HttpGet("contact")]
        public async Task<IActionResult> GetAll()
        {
            var result = await _businessLayer.GetAllContacts();
            return Ok(result);
        }

        // GET BY ID
        [HttpGet("contact/{id}")]
        public async Task<IActionResult> GetById(Guid id)
        {
            var result = await _businessLayer.GetContactById(id);
            return Ok(result);
        }

        // UPDATE STATUS
        [HttpPut("contact/status/{id}")]
        public async Task<IActionResult> UpdateStatus(Guid id, [FromQuery] string status)
        {
            var result = await _businessLayer.UpdateStatus(id, status);
            return Ok(result);
        }

        // DELETE
        [HttpDelete("contact/delete/{id}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var result = await _businessLayer.DeleteContact(id);
            return Ok(result);
        }

        // =====================================================================
        // PROFILE: fetch, update text fields, upload avatar
        // ---------------------------------------------------------------------
        // All three endpoints require [Authorize] (class-level attribute) and
        // resolve the current user from the email claim — the frontend never
        // sends the user id, which avoids spoofing risks.
        // =====================================================================

        [HttpGet("profile")]
        public async Task<IActionResult> GetProfile()
        {
            var email = User.FindFirst(ClaimTypes.Email)?.Value;
            return Ok(await _businessLayer.GetUserProfile(email));
        }

        [HttpPut("profile")]
        public async Task<IActionResult> UpdateProfile([FromBody] UpdateUserProfileDto model)
        {
            var email = User.FindFirst(ClaimTypes.Email)?.Value;
            return Ok(await _businessLayer.UpdateUserProfile(email, model));
        }

        [HttpPost("profile/image")]
        [RequestSizeLimit(5 * 1024 * 1024)] // 5 MB cap — matches UI "Maximum 4 MB" copy with a small buffer.
        public async Task<IActionResult> UploadProfileImage([FromForm] UploadProfileImageDto model)
        {
            var email = User.FindFirst(ClaimTypes.Email)?.Value;

            if (model?.Image == null || model.Image.Length == 0)
            {
                return BadRequest(new { success = false, message = "No image uploaded" });
            }

            // Basic MIME guard so callers can't push a random file through the avatar
            // route; matches the allow-list shown on the dashboard form.
            var contentType = (model.Image.ContentType ?? "").ToLowerInvariant();
            var allowed = new[] { "image/jpeg", "image/jpg", "image/png", "image/gif" };
            if (Array.IndexOf(allowed, contentType) < 0)
            {
                return BadRequest(new { success = false, message = "Unsupported file type" });
            }

            string uploaded;
            try
            {
                uploaded = await S3StorageHelper.UploadFileAsync(model.Image, "uploads/users");
            }
            catch (Exception ex)
            {
                return Ok(new { success = false, message = "Image upload failed: " + ex.Message });
            }

            return Ok(await _businessLayer.UpdateUserProfileImage(email, uploaded));
        }
    }
}


