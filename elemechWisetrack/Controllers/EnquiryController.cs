using elemechWisetrack.BusinessLayer;
using elemechWisetrack.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace elemechWisetrack.Controllers
{
    [ApiController]
    [Route("api/enquiry")]
    public class EnquiryController : ControllerBase
    {
        private readonly IBusinessLayer _businessLayer;

        public EnquiryController(IBusinessLayer businessLayer)
        {
            _businessLayer = businessLayer;
        }

        /// <summary>Public "Talk with us" form submit (form-data).</summary>
        [HttpPost]
        [Route("create-inquery")]
        [AllowAnonymous]
        [Consumes("multipart/form-data", "application/x-www-form-urlencoded")]
        public async Task<IActionResult> SubmitEnquiry()
        {
            if (!Request.HasFormContentType)
            {
                return BadRequest(new { success = false, message = "Use form-data or x-www-form-urlencoded." });
            }

            var form = await Request.ReadFormAsync();
            var request = new EnquiryCreateRequest
            {
                Name = form["name"].Count > 0 ? form["name"] : form["firstName"],
                Email = form["email"],
                Phone = form["phone"],
                Topic = form["topic"].Count > 0 ? form["topic"] : form["subject"],
                Message = form["message"].Count > 0 ? form["message"] : form["description"]
            };

            var result = await _businessLayer.CreateEnquiry(request);
            return Ok(result);
        }

        [HttpGet]
        [Route("all-enquery")]
        [Authorize(Roles = "ADMIN,SUPERADMIN")]
        public async Task<IActionResult> GetAllEnquiries()
        {
            var result = await _businessLayer.GetAllEnquiries();
            return Ok(result);
        }

        [HttpGet]
        [Route("get-by-id/{id:guid}")]
        [Authorize(Roles = "ADMIN,SUPERADMIN")]
        public async Task<IActionResult> GetEnquiryById(Guid id)
        {
            var result = await _businessLayer.GetEnquiryById(id);
            return Ok(result);
        }

        [HttpDelete]
        [Route("delete-enquiry/{id:guid}")]
        [Authorize(Roles = "ADMIN,SUPERADMIN")]
        public async Task<IActionResult> DeleteEnquiry(Guid id)
        {
            var result = await _businessLayer.DeleteEnquiry(id);
            return Ok(result);
        }
    }
}
