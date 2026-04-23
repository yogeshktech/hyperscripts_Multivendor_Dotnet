namespace elemechWisetrack.BusinessLayer
{
    public interface iBusinessLayer_Compare
    {
        Task<object> AddCompareProduct(string productId, string email, string ipAddress);
        Task<object> GetCompareProducts(string email, string ipAddress);
        Task<object> DeleteCompareProduct(string productId, string email, string ipAddress);
        Task<object> ClearCompare(string email, string ipAddress);
    }

    public partial interface IBusinessLayer : iBusinessLayer_Compare { }

    public partial class BusinessLayer
    {
        public async Task<object> AddCompareProduct(string productId, string email, string ipAddress)
        {
            return await _dataBaseLayer.AddCompareProduct(productId, email, ipAddress);
        }

        public async Task<object> GetCompareProducts(string email, string ipAddress)
        {
            return await _dataBaseLayer.GetCompareProducts(email, ipAddress);
        }

        public async Task<object> DeleteCompareProduct(string productId, string email, string ipAddress)
        {
            return await _dataBaseLayer.DeleteCompareProduct(productId, email, ipAddress);
        }

        public async Task<object> ClearCompare(string email, string ipAddress)
        {
            return await _dataBaseLayer.ClearCompare(email, ipAddress);
        }
    }
}
