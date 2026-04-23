using Npgsql;

namespace elemechWisetrack.DataBaseLayer
{
    public interface IDataBaseLayer_Compare
    {
        Task<object> AddCompareProduct(string productId, string email, string ipAddress);
        Task<object> GetCompareProducts(string email, string ipAddress);
        Task<object> DeleteCompareProduct(string productId, string email, string ipAddress);
        Task<object> ClearCompare(string email, string ipAddress);
    }

    public partial interface IDataBaseLayer : IDataBaseLayer_Compare { }

    public partial class DataBaseLayer
    {
        // Compare follows the same guest / user pattern as wishlist: entries are keyed by
        // email once the user is logged in, otherwise by IP address. The same migration
        // block (ip → email) keeps anonymous compares alive across login.
        private const int CompareMaxItems = 4;

        public async Task<object> AddCompareProduct(string productId, string email, string ipAddress)
        {
            try
            {
                using var con = new NpgsqlConnection(DbConnection);
                await con.OpenAsync();

                Guid pid = Guid.Parse(productId);

                if (!string.IsNullOrEmpty(email))
                {
                    var migrateQuery = @"
                        UPDATE compare
                        SET email = @Email, ip_address = NULL
                        WHERE ip_address = @IpAddress
                    ";

                    using var migrateCmd = new NpgsqlCommand(migrateQuery, con);
                    migrateCmd.Parameters.AddWithValue("@Email", email);
                    migrateCmd.Parameters.AddWithValue("@IpAddress", ipAddress ?? "");
                    await migrateCmd.ExecuteNonQueryAsync();
                }

                // Enforce maximum number of compare items per identity (4, matching the UI grid).
                var countQuery = @"
                    SELECT COUNT(*) FROM compare
                    WHERE (
                        (email = @Email AND @Email IS NOT NULL)
                        OR (ip_address = @IpAddress AND @Email IS NULL)
                    )
                ";
                using (var countCmd = new NpgsqlCommand(countQuery, con))
                {
                    countCmd.Parameters.AddWithValue("@Email", (object?)email ?? DBNull.Value);
                    countCmd.Parameters.AddWithValue("@IpAddress", (object?)ipAddress ?? DBNull.Value);
                    var current = Convert.ToInt32(await countCmd.ExecuteScalarAsync() ?? 0);
                    if (current >= CompareMaxItems)
                    {
                        return new { success = false, message = $"You can compare up to {CompareMaxItems} products at a time." };
                    }
                }

                var query = @"
                INSERT INTO compare (email, ip_address, product_id)
                SELECT @Email, @IpAddress, @ProductId
                WHERE NOT EXISTS (
                    SELECT 1 FROM compare 
                    WHERE product_id = @ProductId
                    AND (
                        (email = @Email AND @Email IS NOT NULL)
                        OR
                        (ip_address = @IpAddress AND @Email IS NULL)
                    )
                );
                ";

                using var cmd = new NpgsqlCommand(query, con);
                cmd.Parameters.AddWithValue("@Email", (object?)email ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@IpAddress", (object?)ipAddress ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@ProductId", pid);

                await cmd.ExecuteNonQueryAsync();

                return new { success = true, message = "Added to compare" };
            }
            catch (Exception ex)
            {
                return new { success = false, message = ex.Message };
            }
        }

        public async Task<object> GetCompareProducts(string email, string ipAddress)
        {
            try
            {
                using var con = new NpgsqlConnection(DbConnection);
                await con.OpenAsync();

                // We include the columns typically shown in a compare grid: basic info,
                // availability (stock), rating hints, plus color/size names for quick
                // spec comparison. Junction tables are avoided (see wishlist fix).
                var query = @"
SELECT 
    cmp.id,
    cmp.product_id,
    p.name,
    p.shortdescription,
    p.price,
    p.discountprice,
    p.mainimage,
    p.stockquantity,
    p.sku,
    c.name   AS category_name,
    b.name   AS brand_name,
    col.name AS color_name,
    sz.name  AS size_name,
    cmp.created_at
FROM compare cmp
JOIN products p        ON cmp.product_id = p.id
LEFT JOIN categories c ON p.categoryid = c.id
LEFT JOIN brands b     ON p.brandid    = b.id
LEFT JOIN colors col   ON p.colorid    = col.id
LEFT JOIN sizes sz     ON p.sizeid     = sz.id
WHERE 
(
    (cmp.email = @Email AND @Email IS NOT NULL)
    OR
    (cmp.ip_address = @IpAddress AND @Email IS NULL)
)
ORDER BY cmp.created_at ASC
";

                using var cmd = new NpgsqlCommand(query, con);
                cmd.Parameters.AddWithValue("@Email", (object?)email ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@IpAddress", (object?)ipAddress ?? DBNull.Value);

                using var reader = await cmd.ExecuteReaderAsync();

                var list = new List<object>();
                while (await reader.ReadAsync())
                {
                    list.Add(new
                    {
                        Id = reader.GetGuid(0),
                        ProductId = reader.GetGuid(1),
                        Name = reader.IsDBNull(2) ? "" : reader.GetString(2),
                        ShortDescription = reader.IsDBNull(3) ? null : reader.GetString(3),
                        Price = reader.IsDBNull(4) ? 0m : reader.GetDecimal(4),
                        Discountprice = reader.IsDBNull(5) ? 0m : reader.GetDecimal(5),
                        Image = reader.IsDBNull(6) ? null : reader.GetString(6),
                        StockQuantity = reader.IsDBNull(7) ? 0 : reader.GetInt32(7),
                        Sku = reader.IsDBNull(8) ? null : reader.GetString(8),
                        CategoryName = reader.IsDBNull(9) ? null : reader.GetString(9),
                        BrandName = reader.IsDBNull(10) ? null : reader.GetString(10),
                        ColorName = reader.IsDBNull(11) ? null : reader.GetString(11),
                        SizeName = reader.IsDBNull(12) ? null : reader.GetString(12),
                        CreatedAt = reader.IsDBNull(13) ? (DateTime?)null : reader.GetDateTime(13)
                    });
                }

                return new { success = true, data = list, maxItems = CompareMaxItems };
            }
            catch (Exception ex)
            {
                return new { success = false, message = ex.Message };
            }
        }

        public async Task<object> DeleteCompareProduct(string productId, string email, string ipAddress)
        {
            try
            {
                using var con = new NpgsqlConnection(DbConnection);
                await con.OpenAsync();

                var query = @"
DELETE FROM compare 
WHERE product_id = @ProductId
AND (
    (email = @Email AND @Email IS NOT NULL)
    OR
    (ip_address = @IpAddress AND @Email IS NULL)
)
";

                using var cmd = new NpgsqlCommand(query, con);
                cmd.Parameters.AddWithValue("@ProductId", Guid.Parse(productId));
                cmd.Parameters.AddWithValue("@Email", (object?)email ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@IpAddress", (object?)ipAddress ?? DBNull.Value);

                await cmd.ExecuteNonQueryAsync();

                return new { success = true, message = "Removed from compare" };
            }
            catch (Exception ex)
            {
                return new { success = false, message = ex.Message };
            }
        }

        public async Task<object> ClearCompare(string email, string ipAddress)
        {
            try
            {
                using var con = new NpgsqlConnection(DbConnection);
                await con.OpenAsync();

                var query = @"
DELETE FROM compare 
WHERE (
    (email = @Email AND @Email IS NOT NULL)
    OR (ip_address = @IpAddress AND @Email IS NULL)
)";

                using var cmd = new NpgsqlCommand(query, con);
                cmd.Parameters.AddWithValue("@Email", (object?)email ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@IpAddress", (object?)ipAddress ?? DBNull.Value);
                await cmd.ExecuteNonQueryAsync();

                return new { success = true, message = "Compare cleared" };
            }
            catch (Exception ex)
            {
                return new { success = false, message = ex.Message };
            }
        }
    }
}
