using elemechWisetrack.Models;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace elemechWisetrack.DataBaseLayer
{
    public interface IDataBaseLayer_Banner
    {
        Task<object> CreateBanner(CreateBannerDbModel model);
        Task<object> GetBanners();
        Task<object> GetBannerById(Guid id);
        Task<object> UpdateBanner(UpdateBannerDbModel model);
        Task<object> DeleteBanner(Guid id);
    }

    public partial interface IDataBaseLayer : IDataBaseLayer_Banner { }

    public partial class DataBaseLayer : IDataBaseLayer
    {

        // ✅ CREATE
        public async Task<object> CreateBanner(CreateBannerDbModel model)
        {
            using var conn = new NpgsqlConnection(DbConnection);
            await conn.OpenAsync();

            string query = @"INSERT INTO banners 
                            (title,image,link,is_active,placement) 
                            VALUES (@t,@i,@l,true,@p)";

            using var cmd = new NpgsqlCommand(query, conn);
            cmd.Parameters.AddWithValue("@t", model.Title ?? "");
            cmd.Parameters.AddWithValue("@i", model.Image ?? "");
            cmd.Parameters.AddWithValue("@l", (object?)model.Link ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@p", model.Placement?.ToLower() ?? "top");

            await cmd.ExecuteNonQueryAsync();

            return new { message = "Banner created successfully" };
        }

        // ✅ GET ALL (ORDERED BY placement)
        public async Task<object> GetBanners()
        {
            var list = new List<BannerModel>();

            using var conn = new NpgsqlConnection(DbConnection);
            await conn.OpenAsync();

            var query = @"SELECT id,title,image,link,is_active,placement 
                          FROM banners
                          ORDER BY 
                          CASE placement 
                            WHEN 'top' THEN 1
                            WHEN 'middle' THEN 2
                            WHEN 'bottom' THEN 3
                          END";

            var cmd = new NpgsqlCommand(query, conn);
            var reader = await cmd.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                list.Add(new BannerModel
                {
                    Id = reader.GetGuid(0),
                    Title = reader.GetString(1),
                    Image = reader.GetString(2),
                    Link = reader.IsDBNull(3) ? null : reader.GetString(3),
                    IsActive = reader.GetBoolean(4),
                    Placement = reader.GetString(5)
                });
            }

            return list;
        }

        // ✅ GET BY ID
        public async Task<object> GetBannerById(Guid id)
        {
            using var conn = new NpgsqlConnection(DbConnection);
            await conn.OpenAsync();

            var cmd = new NpgsqlCommand(
                "SELECT id,title,image,link,is_active,placement FROM banners WHERE id=@id",
                conn);

            cmd.Parameters.AddWithValue("@id", id);

            var reader = await cmd.ExecuteReaderAsync();

            if (await reader.ReadAsync())
            {
                return new BannerModel
                {
                    Id = reader.GetGuid(0),
                    Title = reader.GetString(1),
                    Image = reader.GetString(2),
                    Link = reader.IsDBNull(3) ? null : reader.GetString(3),
                    IsActive = reader.GetBoolean(4),
                    Placement = reader.GetString(5)
                };
            }

            return null;
        }

        // ✅ UPDATE
        public async Task<object> UpdateBanner(UpdateBannerDbModel model)
        {
            using var conn = new NpgsqlConnection(DbConnection);
            await conn.OpenAsync();

            var query = @"UPDATE banners SET 
                          title=@t,
                          image=COALESCE(NULLIF(@i,''),image),
                          link=@l,
                          is_active=@a,
                          placement=@p,
                          updated_at=NOW()
                          WHERE id=@id";

            var cmd = new NpgsqlCommand(query, conn);

            cmd.Parameters.AddWithValue("@id", model.Id);
            cmd.Parameters.AddWithValue("@t", model.Title ?? "");
            cmd.Parameters.AddWithValue("@i", model.Image ?? "");
            cmd.Parameters.AddWithValue("@l", (object?)model.Link ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@a", model.IsActive);
            cmd.Parameters.AddWithValue("@p", model.Placement?.ToLower() ?? "top");

            await cmd.ExecuteNonQueryAsync();

            return new { message = "Updated successfully" };
        }

        // ✅ DELETE
        public async Task<object> DeleteBanner(Guid id)
        {
            using var conn = new NpgsqlConnection(DbConnection);
            await conn.OpenAsync();

            var cmd = new NpgsqlCommand("DELETE FROM banners WHERE id=@id", conn);
            cmd.Parameters.AddWithValue("@id", id);

            var rows = await cmd.ExecuteNonQueryAsync();

            return rows > 0
                ? new { message = "Banner deleted successfully" }
                : new { message = "Banner not found" };
        }
    }
}