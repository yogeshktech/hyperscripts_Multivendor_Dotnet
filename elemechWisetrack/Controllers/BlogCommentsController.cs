using elemechWisetrack.BusinessLayer;
using elemechWisetrack.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace elemechWisetrack.Controllers
{
    /// <summary>
    /// Comments are attached to a blog, nested under /api/blogs/{blogId}/comments so
    /// the URL clearly reads "comments of this blog". Listing and posting are public;
    /// deletion requires the same authenticated user who created the comment.
    /// </summary>
    [ApiController]
    [Route("api/blogs/{blogId}/comments")]
    [AllowAnonymous]
    public class BlogCommentsController : ControllerBase
    {
        private readonly IBusinessLayer _businessLayer;

        public BlogCommentsController(IBusinessLayer businessLayer)
        {
            _businessLayer = businessLayer;
        }

        private string GetIpAddress()
        {
            return HttpContext.Connection.RemoteIpAddress?.ToString();
        }

        [HttpGet]
        public async Task<IActionResult> GetComments(string blogId)
        {
            return Ok(await _businessLayer.GetBlogComments(blogId));
        }

        [HttpPost]
        public async Task<IActionResult> AddComment(string blogId, [FromBody] AddBlogCommentDto model)
        {
            if (model == null)
            {
                return BadRequest(new { success = false, message = "Missing payload" });
            }

            var email = User.FindFirst(ClaimTypes.Email)?.Value;
            var ip = GetIpAddress();

            return Ok(await _businessLayer.AddBlogComment(blogId, model, email, ip));
        }

        [HttpDelete("{commentId}")]
        [Authorize]
        public async Task<IActionResult> DeleteComment(string blogId, string commentId)
        {
            var email = User.FindFirst(ClaimTypes.Email)?.Value;
            return Ok(await _businessLayer.DeleteBlogComment(commentId, email));
        }
    }
}
