using elemechWisetrack.Models;
using Npgsql;

namespace elemechWisetrack.DataBaseLayer
{
    public interface IDataBaseLayer_Enquiry
    {
        Task<object> CreateEnquiry(EnquiryCreateRequest model);
        Task<object> GetAllEnquiries();
        Task<object> GetEnquiryById(Guid id);
        Task<object> DeleteEnquiry(Guid id);
    }

    public partial interface IDataBaseLayer : IDataBaseLayer_Enquiry { }

    public partial class DataBaseLayer
    {
        public async Task<object> CreateEnquiry(EnquiryCreateRequest model)
        {
            try
            {
                await using var conn = new NpgsqlConnection(DbConnection);
                await conn.OpenAsync();

                const string query = @"
                INSERT INTO enquiries (name, email, phone, topic, message)
                VALUES (@Name, @Email, @Phone, @Topic, @Message)
                RETURNING id;";

                await using var cmd = new NpgsqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@Name", model.Name);
                cmd.Parameters.AddWithValue("@Email", model.Email);
                cmd.Parameters.AddWithValue("@Phone", (object?)model.Phone ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Topic", model.Topic);
                cmd.Parameters.AddWithValue("@Message", model.Message);

                var id = await cmd.ExecuteScalarAsync();

                return new ApiResponse
                {
                    Success = true,
                    Message = "Enquiry submitted successfully",
                    Data = new { id }
                };
            }
            catch (Exception ex)
            {
                return new ApiResponse
                {
                    Success = false,
                    Message = ex.InnerException?.Message ?? ex.Message
                };
            }
        }

        public async Task<object> GetAllEnquiries()
        {
            try
            {
                await using var conn = new NpgsqlConnection(DbConnection);
                await conn.OpenAsync();

                const string query = @"
                SELECT id, name, email, phone, topic, message, status, created_at
                FROM enquiries
                ORDER BY created_at DESC;";

                var list = new List<object>();
                await using var cmd = new NpgsqlCommand(query, conn);
                await using var reader = await cmd.ExecuteReaderAsync();

                while (await reader.ReadAsync())
                {
                    list.Add(new
                    {
                        id = reader["id"],
                        name = reader["name"],
                        email = reader["email"],
                        phone = reader["phone"],
                        topic = reader["topic"],
                        message = reader["message"],
                        status = reader["status"],
                        createdAt = reader["created_at"]
                    });
                }

                return new ApiResponse
                {
                    Success = true,
                    Message = "Enquiries fetched successfully",
                    Data = list
                };
            }
            catch (Exception ex)
            {
                return new ApiResponse
                {
                    Success = false,
                    Message = ex.InnerException?.Message ?? ex.Message
                };
            }
        }

        public async Task<object> GetEnquiryById(Guid id)
        {
            try
            {
                await using var conn = new NpgsqlConnection(DbConnection);
                await conn.OpenAsync();

                const string query = @"
                SELECT id, name, email, phone, topic, message, status, created_at
                FROM enquiries
                WHERE id = @Id
                LIMIT 1;";

                await using var cmd = new NpgsqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@Id", id);
                await using var reader = await cmd.ExecuteReaderAsync();

                if (!await reader.ReadAsync())
                {
                    return new ApiResponse
                    {
                        Success = false,
                        Message = "Enquiry not found"
                    };
                }

                return new ApiResponse
                {
                    Success = true,
                    Data = new
                    {
                        id = reader["id"],
                        name = reader["name"],
                        email = reader["email"],
                        phone = reader["phone"],
                        topic = reader["topic"],
                        message = reader["message"],
                        status = reader["status"],
                        createdAt = reader["created_at"]
                    }
                };
            }
            catch (Exception ex)
            {
                return new ApiResponse
                {
                    Success = false,
                    Message = ex.InnerException?.Message ?? ex.Message
                };
            }
        }

        public async Task<object> DeleteEnquiry(Guid id)
        {
            try
            {
                await using var conn = new NpgsqlConnection(DbConnection);
                await conn.OpenAsync();

                const string query = @"DELETE FROM enquiries WHERE id = @Id;";
                await using var cmd = new NpgsqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@Id", id);

                var rows = await cmd.ExecuteNonQueryAsync();
                return new ApiResponse
                {
                    Success = rows > 0,
                    Message = rows > 0 ? "Enquiry deleted successfully" : "Enquiry not found"
                };
            }
            catch (Exception ex)
            {
                return new ApiResponse
                {
                    Success = false,
                    Message = ex.InnerException?.Message ?? ex.Message
                };
            }
        }
    }
}
