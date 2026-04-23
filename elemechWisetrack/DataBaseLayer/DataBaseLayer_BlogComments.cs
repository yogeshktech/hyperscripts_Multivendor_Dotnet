using elemechWisetrack.Models;
using Npgsql;

namespace elemechWisetrack.DataBaseLayer
{
    public interface IDataBaseLayer_BlogComments
    {
        Task<object> AddBlogComment(string blogId, AddBlogCommentDto model, string userEmail, string ipAddress);
        Task<object> GetBlogComments(string blogId);
        Task<object> DeleteBlogComment(string commentId, string userEmail);
    }

    public partial interface IDataBaseLayer : IDataBaseLayer_BlogComments { }

    public partial class DataBaseLayer
    {
        // Process-wide flag: we only try to create the table once per app lifetime.
        // First request runs the DDL, everything else short-circuits.
        private static int _blogCommentsSchemaReady = 0;

        /// <summary>
        /// Creates the blog_comments table if it's missing. This exists because the
        /// schema is managed with raw SQL files rather than EF migrations, so a fresh
        /// deploy on a server that hasn't run the .sql file would otherwise 500 with
        /// "relation blog_comments does not exist". Idempotent.
        /// </summary>
        private async Task EnsureBlogCommentsSchemaAsync(NpgsqlConnection con)
        {
            if (System.Threading.Interlocked.CompareExchange(ref _blogCommentsSchemaReady, 1, 0) != 0)
                return;

            const string ddl = @"
                CREATE EXTENSION IF NOT EXISTS pgcrypto;

                CREATE TABLE IF NOT EXISTS blog_comments (
                    id          UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
                    blog_id     UUID        NOT NULL REFERENCES blogs(id) ON DELETE CASCADE,
                    parent_id   UUID        NULL REFERENCES blog_comments(id) ON DELETE CASCADE,
                    user_id     UUID        NULL,
                    name        TEXT        NOT NULL,
                    email       TEXT        NULL,
                    rating      SMALLINT    NULL CHECK (rating IS NULL OR (rating BETWEEN 0 AND 5)),
                    body        TEXT        NOT NULL,
                    is_approved BOOLEAN     NOT NULL DEFAULT TRUE,
                    ip_address  TEXT        NULL,
                    created_at  TIMESTAMPTZ NOT NULL DEFAULT NOW()
                );

                CREATE INDEX IF NOT EXISTS ix_blog_comments_blog_created
                    ON blog_comments (blog_id, created_at DESC)
                    WHERE is_approved = TRUE;

                CREATE INDEX IF NOT EXISTS ix_blog_comments_parent
                    ON blog_comments (parent_id)
                    WHERE parent_id IS NOT NULL;
            ";

            try
            {
                using var cmd = new NpgsqlCommand(ddl, con);
                await cmd.ExecuteNonQueryAsync();
            }
            catch
            {
                // If DDL fails (e.g. permissions), reset the flag so a future request can retry.
                System.Threading.Interlocked.Exchange(ref _blogCommentsSchemaReady, 0);
                throw;
            }
        }

        public async Task<object> AddBlogComment(string blogId, AddBlogCommentDto model, string userEmail, string ipAddress)
        {
            try
            {
                if (!Guid.TryParse(blogId, out var blogGuid))
                {
                    return new { success = false, message = "Invalid blog id" };
                }

                if (string.IsNullOrWhiteSpace(model?.Name) || string.IsNullOrWhiteSpace(model.Body))
                {
                    return new { success = false, message = "Name and comment are required" };
                }

                using var con = new NpgsqlConnection(DbConnection);
                await con.OpenAsync();
                await EnsureBlogCommentsSchemaAsync(con);

                // Make sure the blog actually exists before inserting, otherwise the FK
                // would 500 instead of giving the UI a clean 400.
                using (var check = new NpgsqlCommand("SELECT 1 FROM blogs WHERE id = @id LIMIT 1", con))
                {
                    check.Parameters.AddWithValue("@id", blogGuid);
                    var exists = await check.ExecuteScalarAsync();
                    if (exists == null)
                    {
                        return new { success = false, message = "Blog not found" };
                    }
                }

                // Resolve the authenticated user (if any) to a Guid so we can later show
                // "By this author" style badges. Guests still leave a comment — their
                // user_id just stays NULL.
                Guid? userGuid = null;
                if (!string.IsNullOrEmpty(userEmail))
                {
                    using var userCmd = new NpgsqlCommand(@"
                        SELECT ""Id"" FROM ""AspNetUsers"" WHERE ""Email"" = @Email LIMIT 1;", con);
                    userCmd.Parameters.AddWithValue("@Email", userEmail);
                    var uid = await userCmd.ExecuteScalarAsync();
                    if (uid != null && uid != DBNull.Value && Guid.TryParse(uid.ToString(), out var g))
                    {
                        userGuid = g;
                    }
                }

                // If ParentId is provided we require that it belongs to the same blog —
                // guards against a crafted payload that would otherwise thread comments
                // under an unrelated post.
                if (model.ParentId.HasValue)
                {
                    using var pcmd = new NpgsqlCommand(
                        "SELECT blog_id FROM blog_comments WHERE id = @pid LIMIT 1;", con);
                    pcmd.Parameters.AddWithValue("@pid", model.ParentId.Value);
                    var parentBlog = await pcmd.ExecuteScalarAsync();
                    if (parentBlog == null || !(parentBlog is Guid pg) || pg != blogGuid)
                    {
                        return new { success = false, message = "Invalid parent comment" };
                    }
                }

                const string insert = @"
                    INSERT INTO blog_comments
                        (blog_id, parent_id, user_id, name, email, body, rating, ip_address)
                    VALUES
                        (@blog_id, @parent_id, @user_id, @name, @email, @body, @rating, @ip_address)
                    RETURNING id, created_at;";

                using var cmd = new NpgsqlCommand(insert, con);
                cmd.Parameters.AddWithValue("@blog_id", blogGuid);
                cmd.Parameters.AddWithValue("@parent_id", (object?)model.ParentId ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@user_id", (object?)userGuid ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@name", model.Name.Trim());
                cmd.Parameters.AddWithValue("@email", (object?)model.Email?.Trim() ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@body", model.Body.Trim());
                cmd.Parameters.AddWithValue("@rating", (object?)model.Rating ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@ip_address", (object?)ipAddress ?? DBNull.Value);

                using var reader = await cmd.ExecuteReaderAsync();
                if (!await reader.ReadAsync())
                {
                    return new { success = false, message = "Insert failed" };
                }

                return new
                {
                    success = true,
                    message = "Comment posted",
                    id = reader.GetGuid(0),
                    createdAt = reader.GetDateTime(1)
                };
            }
            catch (Exception ex)
            {
                return new { success = false, message = ex.Message };
            }
        }

        public async Task<object> GetBlogComments(string blogId)
        {
            try
            {
                if (!Guid.TryParse(blogId, out var blogGuid))
                {
                    return new { success = false, message = "Invalid blog id" };
                }

                using var con = new NpgsqlConnection(DbConnection);
                await con.OpenAsync();
                await EnsureBlogCommentsSchemaAsync(con);

                const string query = @"
                    SELECT id, blog_id, parent_id, user_id, name, email, body, rating, is_approved, created_at
                    FROM blog_comments
                    WHERE blog_id = @id AND is_approved = TRUE
                    ORDER BY
                        -- Parents first (NULLs), each followed by its replies in order.
                        COALESCE(parent_id, id),
                        (parent_id IS NOT NULL),
                        created_at ASC;";

                using var cmd = new NpgsqlCommand(query, con);
                cmd.Parameters.AddWithValue("@id", blogGuid);

                using var reader = await cmd.ExecuteReaderAsync();

                var list = new List<object>();
                while (await reader.ReadAsync())
                {
                    list.Add(new
                    {
                        id = reader.GetGuid(0),
                        blogId = reader.GetGuid(1),
                        parentId = reader.IsDBNull(2) ? (Guid?)null : reader.GetGuid(2),
                        userId = reader.IsDBNull(3) ? (Guid?)null : reader.GetGuid(3),
                        name = reader.IsDBNull(4) ? "" : reader.GetString(4),
                        // Email is not exposed to the public to protect commenter privacy.
                        body = reader.IsDBNull(6) ? "" : reader.GetString(6),
                        rating = reader.IsDBNull(7) ? (int?)null : reader.GetInt16(7),
                        isApproved = !reader.IsDBNull(8) && reader.GetBoolean(8),
                        createdAt = reader.IsDBNull(9) ? (DateTime?)null : reader.GetDateTime(9)
                    });
                }

                return new { success = true, data = list, total = list.Count };
            }
            catch (Exception ex)
            {
                return new { success = false, message = ex.Message };
            }
        }

        public async Task<object> DeleteBlogComment(string commentId, string userEmail)
        {
            try
            {
                if (!Guid.TryParse(commentId, out var cmtGuid))
                {
                    return new { success = false, message = "Invalid comment id" };
                }

                using var con = new NpgsqlConnection(DbConnection);
                await con.OpenAsync();
                await EnsureBlogCommentsSchemaAsync(con);

                // Only the authenticated commenter (via user_id) can delete their own
                // comment. Admin deletion is handled by a future admin controller —
                // keeping this route scoped avoids accidental exposure.
                Guid? userGuid = null;
                if (!string.IsNullOrEmpty(userEmail))
                {
                    using var userCmd = new NpgsqlCommand(@"
                        SELECT ""Id"" FROM ""AspNetUsers"" WHERE ""Email"" = @Email LIMIT 1;", con);
                    userCmd.Parameters.AddWithValue("@Email", userEmail);
                    var uid = await userCmd.ExecuteScalarAsync();
                    if (uid != null && uid != DBNull.Value && Guid.TryParse(uid.ToString(), out var g))
                    {
                        userGuid = g;
                    }
                }

                if (userGuid == null)
                {
                    return new { success = false, message = "Authentication required" };
                }

                using var cmd = new NpgsqlCommand(
                    "DELETE FROM blog_comments WHERE id = @id AND user_id = @uid;", con);
                cmd.Parameters.AddWithValue("@id", cmtGuid);
                cmd.Parameters.AddWithValue("@uid", userGuid.Value);
                var rows = await cmd.ExecuteNonQueryAsync();

                return new
                {
                    success = rows > 0,
                    message = rows > 0 ? "Comment deleted" : "Comment not found or not yours"
                };
            }
            catch (Exception ex)
            {
                return new { success = false, message = ex.Message };
            }
        }
    }
}
