using elemechWisetrack.Models;

namespace elemechWisetrack.BusinessLayer
{
    public interface iBusinessLayer_BlogComments
    {
        Task<object> AddBlogComment(string blogId, AddBlogCommentDto model, string userEmail, string ipAddress);
        Task<object> GetBlogComments(string blogId);
        Task<object> DeleteBlogComment(string commentId, string userEmail);
    }

    public partial interface IBusinessLayer : iBusinessLayer_BlogComments { }

    public partial class BusinessLayer
    {
        public async Task<object> AddBlogComment(string blogId, AddBlogCommentDto model, string userEmail, string ipAddress)
        {
            return await _dataBaseLayer.AddBlogComment(blogId, model, userEmail, ipAddress);
        }

        public async Task<object> GetBlogComments(string blogId)
        {
            return await _dataBaseLayer.GetBlogComments(blogId);
        }

        public async Task<object> DeleteBlogComment(string commentId, string userEmail)
        {
            return await _dataBaseLayer.DeleteBlogComment(commentId, userEmail);
        }
    }
}
