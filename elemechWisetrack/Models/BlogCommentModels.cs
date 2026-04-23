using System.ComponentModel.DataAnnotations;

namespace elemechWisetrack.Models
{
    /// <summary>
    /// Payload accepted by POST /api/blogs/{id}/comments.
    /// Name / Body are required for both guest and logged-in users — we still capture
    /// the display name posted on the form even when the viewer is authenticated, so
    /// an employee can comment under a pen name if they want.
    /// </summary>
    public class AddBlogCommentDto
    {
        [Required, MaxLength(120)]
        public string Name { get; set; }

        [EmailAddress, MaxLength(254)]
        public string Email { get; set; }

        [Required, MaxLength(4000)]
        public string Body { get; set; }

        /// <summary>Optional 0–5 rating rendered as the comment stars on the UI.</summary>
        [Range(0, 5)]
        public int? Rating { get; set; }

        /// <summary>If set, this comment is a reply to an existing comment id.</summary>
        public Guid? ParentId { get; set; }
    }
}
