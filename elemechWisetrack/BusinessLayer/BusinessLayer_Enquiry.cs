using elemechWisetrack.Models;

namespace elemechWisetrack.BusinessLayer
{
    public interface IBusinessLayer_Enquiry
    {
        Task<object> CreateEnquiry(EnquiryCreateRequest model);
        Task<object> GetAllEnquiries();
        Task<object> GetEnquiryById(Guid id);
        Task<object> DeleteEnquiry(Guid id);
    }

    public partial interface IBusinessLayer : IBusinessLayer_Enquiry { }

    public partial class BusinessLayer
    {
        public async Task<object> CreateEnquiry(EnquiryCreateRequest model)
        {
            if (string.IsNullOrWhiteSpace(model.Name))
                return new ApiResponse { Success = false, Message = "Name is required" };
            if (string.IsNullOrWhiteSpace(model.Email))
                return new ApiResponse { Success = false, Message = "Email is required" };
            if (string.IsNullOrWhiteSpace(model.Phone))
                return new ApiResponse { Success = false, Message = "Phone is required" };
            if (string.IsNullOrWhiteSpace(model.Topic))
                return new ApiResponse { Success = false, Message = "Topic is required" };
            if (string.IsNullOrWhiteSpace(model.Message))
                return new ApiResponse { Success = false, Message = "Message is required" };

            return await _dataBaseLayer.CreateEnquiry(model);
        }

        public async Task<object> GetAllEnquiries()
        {
            return await _dataBaseLayer.GetAllEnquiries();
        }

        public async Task<object> GetEnquiryById(Guid id)
        {
            return await _dataBaseLayer.GetEnquiryById(id);
        }

        public async Task<object> DeleteEnquiry(Guid id)
        {
            return await _dataBaseLayer.DeleteEnquiry(id);
        }
    }
}
