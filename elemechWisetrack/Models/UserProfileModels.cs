using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace elemechWisetrack.Models
{
    /// <summary>
    /// Payload for PUT /api/user/profile (text fields only). Image upload is done
    /// separately via POST /api/user/profile/image so we can keep this endpoint
    /// as a simple JSON request.
    /// </summary>
    public class UpdateUserProfileDto
    {
        [MaxLength(100)]
        public string FirstName { get; set; }

        [MaxLength(100)]
        public string LastName { get; set; }

        [MaxLength(40)]
        public string Phone { get; set; }

        /// <summary>ISO date (yyyy-MM-dd). Null clears the value.</summary>
        public DateTime? DateOfBirth { get; set; }
    }

    public class UploadProfileImageDto
    {
        [Required]
        public IFormFile Image { get; set; }
    }
}
