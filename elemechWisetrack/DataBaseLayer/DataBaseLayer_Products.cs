using CareerCracker.S3Services;
using elemechWisetrack.Models;
using Npgsql;
using OfficeOpenXml;
using System.Linq;
using System.Text;

namespace elemechWisetrack.DataBaseLayer
{
    public interface IDataBaseLayer_Products
    {
        Task<object> AddProduct(string userEmail, ProductInsertModel request, string slug);
        Task<object> GetProducts();
        Task<object> GetHomeFeaturedSections(int sectionLimit = 10);
        Task<object> GetHomeIsFeaturedSections(int sectionLimit = 10);
        Task<object> GetProductsFiltered(
            IReadOnlyList<Guid>? brandIds,
            IReadOnlyList<Guid>? colorIds,
            IReadOnlyList<Guid>? sizeIds,
            IReadOnlyList<Guid>? categoryIds,
            string? search,
            string? cursor = null,
            int? page = null,
            int? pageSize = null,
            bool includeTotal = false);
        Task<object> GetProductById(Guid id);
        Task<object> GetRelatedProducts(Guid productId, int limit);
        Task<object> GetSoftDeletedProducts();
        Task<object> UpdateProduct(Guid id, ProductInsertModel request, string slug);
        Task<object> SoftDeleteProduct(Guid id);
        Task<object> DeleteProduct(Guid id);
        Task<byte[]> ExportProductsExcel();
        Task<object> BulkUpdateProducts(BulkUpdateProductsModel request);
    }

    public partial interface IDataBaseLayer : IDataBaseLayer_Products { }

    public partial class DataBaseLayer
    {
        private static Guid? NormalizeOptionalGuid(Guid? value)
        {
            if (!value.HasValue || value.Value == Guid.Empty) return null;
            return value.Value;
        }

        public async Task<object> AddProduct(string userEmail, ProductInsertModel request, string slug)
        {
            using var conn = new NpgsqlConnection(DbConnection);
            await conn.OpenAsync();

            var normalizedSubCategoryId = NormalizeOptionalGuid(request.SubCategoryId);
            var normalizedBrandId = NormalizeOptionalGuid(request.BrandId);
            var normalizedColorId = NormalizeOptionalGuid(request.ColorId);
            var normalizedSizeId = NormalizeOptionalGuid(request.SizeId);

            // Validate required foreign key references before insert to avoid FK exceptions.
            string categoryCheckQuery = @"SELECT 1 FROM categories WHERE id = @Id LIMIT 1";
            using (var categoryCmd = new NpgsqlCommand(categoryCheckQuery, conn))
            {
                categoryCmd.Parameters.AddWithValue("@Id", request.CategoryId);
                var exists = await categoryCmd.ExecuteScalarAsync();
                if (exists == null)
                {
                    return new { success = false, message = "Invalid categoryid. Category not found." };
                }
            }

            if (normalizedSubCategoryId.HasValue)
            {
                using var subCategoryCmd = new NpgsqlCommand(categoryCheckQuery, conn);
                subCategoryCmd.Parameters.AddWithValue("@Id", normalizedSubCategoryId.Value);
                var exists = await subCategoryCmd.ExecuteScalarAsync();
                if (exists == null)
                {
                    return new { success = false, message = "Invalid subcategoryid. Subcategory not found." };
                }
            }

            async Task<object?> ValidateOptionalFk(string tableName, Guid? id, string fieldName)
            {
                if (!id.HasValue) return null;
                string query = $"SELECT 1 FROM {tableName} WHERE id = @Id LIMIT 1";
                using var cmd = new NpgsqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@Id", id.Value);
                var exists = await cmd.ExecuteScalarAsync();
                if (exists == null)
                {
                    return new { success = false, message = $"Invalid {fieldName}. Record not found." };
                }
                return null;
            }

            var brandValidation = await ValidateOptionalFk("brands", normalizedBrandId, "brandid");
            if (brandValidation != null) return brandValidation;

            var colorValidation = await ValidateOptionalFk("colors", normalizedColorId, "colorid");
            if (colorValidation != null) return colorValidation;

            var sizeValidation = await ValidateOptionalFk("sizes", normalizedSizeId, "sizeid");
            if (sizeValidation != null) return sizeValidation;

            string userQuery = @"SELECT ""Id"" FROM ""AspNetUsers"" WHERE LOWER(""Email"")=LOWER(@Email) LIMIT 1";
            Guid? userId = null;

            using (var cmd = new NpgsqlCommand(userQuery, conn))
            {
                cmd.Parameters.AddWithValue("@Email", userEmail ?? string.Empty);
                var userResult = await cmd.ExecuteScalarAsync();
                if (userResult != null && Guid.TryParse(userResult.ToString(), out var parsedUserId))
                {
                    userId = parsedUserId;
                }
            }

            string? mainImagePath = null;
            if (request.MainImage != null)
            {
                mainImagePath = await S3StorageHelper.UploadFileAsync(request.MainImage, "products");
            }

            var galleryImagePaths = new List<string>();
            if (request.GalleryImages != null && request.GalleryImages.Count > 0)
            {
                foreach (var image in request.GalleryImages)
                {
                    if (image == null || image.Length == 0)
                    {
                        continue;
                    }

                    var url = await S3StorageHelper.UploadFileAsync(image, "products");
                    if (!string.IsNullOrEmpty(url))
                        galleryImagePaths.Add(url);
                }
            }

            string insertQuery = @"
                INSERT INTO products
                (id, name, slug, shortdescription, description, categoryid, subcategoryid, brandid, colorid, sizeid,
                 price, discountprice, costprice, taxpercentage, sku, stockquantity, minstockquantity, trackinventory,
                 mainimage, galleryimages, weight, length, width, height, metatitle, metadescription, metakeywords,
                 isactive, isfeatured, isdeleted, sales_status, createdby, createddate)
                VALUES
                (@Id, @Name, @Slug, @ShortDescription, @Description, @CategoryId, @SubCategoryId, @BrandId, @ColorId, @SizeId,
                 @Price, @DiscountPrice, @CostPrice, @TaxPercentage, @SKU, @StockQuantity, @MinStockQuantity, @TrackInventory,
                 @MainImage, @GalleryImages, @Weight, @Length, @Width, @Height, @MetaTitle, @MetaDescription, @MetaKeywords,
                 @IsActive, @IsFeatured, @IsDeleted, @SalesStatus, @CreatedBy, @CreatedDate)";

            Guid productId = Guid.NewGuid();

            using var insertCmd = new NpgsqlCommand(insertQuery, conn);
            insertCmd.Parameters.AddWithValue("@Id", productId);
            insertCmd.Parameters.AddWithValue("@Name", request.Name);
            insertCmd.Parameters.AddWithValue("@Slug", slug);
            insertCmd.Parameters.AddWithValue("@ShortDescription", (object?)request.ShortDescription ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@Description", (object?)request.Description ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@CategoryId", request.CategoryId);
            insertCmd.Parameters.AddWithValue("@SubCategoryId", (object?)normalizedSubCategoryId ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@BrandId", (object?)normalizedBrandId ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@ColorId", (object?)normalizedColorId ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@SizeId", (object?)normalizedSizeId ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@Price", request.Price);
            insertCmd.Parameters.AddWithValue("@DiscountPrice", (object?)request.DiscountPrice ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@CostPrice", (object?)request.CostPrice ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@TaxPercentage", (object?)request.TaxPercentage ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@SKU", request.SKU);
            insertCmd.Parameters.AddWithValue("@StockQuantity", request.StockQuantity);
            insertCmd.Parameters.AddWithValue("@MinStockQuantity", (object?)request.MinStockQuantity ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@TrackInventory", request.TrackInventory);
            insertCmd.Parameters.AddWithValue("@MainImage", (object?)mainImagePath ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@GalleryImages", galleryImagePaths.Count > 0 ? galleryImagePaths.ToArray() : Array.Empty<string>());
            insertCmd.Parameters.AddWithValue("@Weight", (object?)request.Weight ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@Length", (object?)request.Length ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@Width", (object?)request.Width ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@Height", (object?)request.Height ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@MetaTitle", (object?)request.MetaTitle ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@MetaDescription", (object?)request.MetaDescription ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@MetaKeywords", (object?)request.MetaKeywords ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@IsActive", request.IsActive);
            insertCmd.Parameters.AddWithValue("@IsFeatured", request.IsFeatured);
            insertCmd.Parameters.AddWithValue("@IsDeleted", request.IsDeleted);
            insertCmd.Parameters.AddWithValue("@SalesStatus", string.IsNullOrWhiteSpace(request.SalesStatus) ? "Inactive" : request.SalesStatus.Trim());
            insertCmd.Parameters.AddWithValue("@CreatedBy", (object?)userId ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@CreatedDate", DateTime.UtcNow);

            await insertCmd.ExecuteNonQueryAsync();

            return new { success = true, message = "Product inserted successfully", id = productId };
        }

        public Task<object> GetProducts() =>
            GetProductsFiltered(null, null, null, null, null, null, null, null, false);

        public async Task<object> GetHomeFeaturedSections(int sectionLimit = 10)
        {
            int limit = Math.Clamp(sectionLimit, 1, 50);
            int take = limit * 2;

            const string sql = @"
            SELECT p.id, p.name, p.slug, p.shortdescription, p.description, p.categoryid, p.subcategoryid, p.brandid,
                   p.colorid, p.sizeid, p.price, p.discountprice, p.costprice, p.taxpercentage, p.sku, p.stockquantity,
                   p.minstockquantity, p.trackinventory, p.mainimage, p.galleryimages, p.weight, p.length, p.width, p.height,
                   p.metatitle, p.metadescription, p.metakeywords, p.isactive, p.isfeatured, p.isdeleted, p.sales_status, p.createdby, p.createddate,
                   COALESCE(NULLIF(TRIM(COALESCE(u.""FirstName"", '') || ' ' || COALESCE(u.""LastName"", '')), ''), u.""UserName"", u.""Email"", '') AS createdbyname,
                   b.name AS brandname, cat.name AS categoryname,
                   subcat.name AS subcategoryname,
                   c.name AS colorname, c.hexcode AS colorhexcode,
                   s.name AS sizename
            FROM products p
            LEFT JOIN ""AspNetUsers"" u ON u.""Id"" = p.createdby::text
            LEFT JOIN brands b ON b.id = p.brandid
            LEFT JOIN categories cat ON cat.id = p.categoryid
            LEFT JOIN categories subcat ON subcat.id = p.subcategoryid
            LEFT JOIN colors c ON c.id = p.colorid
            LEFT JOIN sizes s ON s.id = p.sizeid
            WHERE p.isdeleted = false
              AND p.isfeatured = true
              AND p.isactive = true
              AND LOWER(COALESCE(p.sales_status, '')) = 'active'
            ORDER BY p.createddate DESC, p.id DESC
            LIMIT @take";

            using var conn = new NpgsqlConnection(DbConnection);
            await conn.OpenAsync();

            var rows = new List<object>();
            using (var cmd = new NpgsqlCommand(sql, conn))
            {
                cmd.Parameters.AddWithValue("@take", take);
                using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                    rows.Add(MapProductListRow(reader));
            }

            var bestSellers = rows.Take(limit).ToList();
            var featuredArrivals = rows.Skip(limit).Take(limit).ToList();

            return new
            {
                success = true,
                data = new
                {
                    bestSellers,
                    featuredArrivals,
                    limit,
                    totalQualified = rows.Count
                }
            };
        }

        public async Task<object> GetHomeIsFeaturedSections(int sectionLimit = 10)
        {
            int limit = Math.Clamp(sectionLimit, 1, 50);
            int take = limit * 2;

            const string sql = @"
            SELECT p.id, p.name, p.slug, p.shortdescription, p.description, p.categoryid, p.subcategoryid, p.brandid,
                   p.colorid, p.sizeid, p.price, p.discountprice, p.costprice, p.taxpercentage, p.sku, p.stockquantity,
                   p.minstockquantity, p.trackinventory, p.mainimage, p.galleryimages, p.weight, p.length, p.width, p.height,
                   p.metatitle, p.metadescription, p.metakeywords, p.isactive, p.isfeatured, p.isdeleted, p.sales_status, p.createdby, p.createddate,
                   COALESCE(NULLIF(TRIM(COALESCE(u.""FirstName"", '') || ' ' || COALESCE(u.""LastName"", '')), ''), u.""UserName"", u.""Email"", '') AS createdbyname,
                   b.name AS brandname, cat.name AS categoryname,
                   subcat.name AS subcategoryname,
                   c.name AS colorname, c.hexcode AS colorhexcode,
                   s.name AS sizename
            FROM products p
            LEFT JOIN ""AspNetUsers"" u ON u.""Id"" = p.createdby::text
            LEFT JOIN brands b ON b.id = p.brandid
            LEFT JOIN categories cat ON cat.id = p.categoryid
            LEFT JOIN categories subcat ON subcat.id = p.subcategoryid
            LEFT JOIN colors c ON c.id = p.colorid
            LEFT JOIN sizes s ON s.id = p.sizeid
            WHERE p.isdeleted = false
              AND p.isfeatured = true
              AND p.isactive = true
            ORDER BY p.createddate DESC, p.id DESC
            LIMIT @take";

            using var conn = new NpgsqlConnection(DbConnection);
            await conn.OpenAsync();

            var rows = new List<object>();
            using (var cmd = new NpgsqlCommand(sql, conn))
            {
                cmd.Parameters.AddWithValue("@take", take);
                using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                    rows.Add(MapProductListRow(reader));
            }

            var bestSellers = rows.Take(limit).ToList();
            var featuredArrivals = rows.Skip(limit).Take(limit).ToList();

            return new
            {
                success = true,
                data = new
                {
                    bestSellers,
                    featuredArrivals,
                    limit,
                    totalQualified = rows.Count
                }
            };
        }

        /// <summary>
        /// Filters: multi-select uses OR inside each dimension, AND across dimensions.
        /// Categories: picking a node matches products in that node or any descendant (n-level tree).
        /// Search: ILIKE across product fields and related labels.
        ///
        /// Pagination:
        /// - Preferred: pass <paramref name="cursor"/> returned as <c>nextCursor</c> on the
        ///   previous page. This is keyset pagination on (createddate DESC, id DESC) and
        ///   stays fast even at 300k+ rows — unlike OFFSET which gets slower with each page.
        /// - Fallback: pass <paramref name="page"/> (1-based) for legacy offset pagination.
        /// - <paramref name="pageSize"/> is clamped to [1, 100]; default 50.
        /// - <paramref name="includeTotal"/> adds a COUNT(*) query. Off by default because
        ///   COUNT over the whole catalog is expensive; turn it on only when the UI needs
        ///   an exact total (e.g. admin tables). The storefront should rely on
        ///   <c>hasMore</c>/<c>nextCursor</c> instead.
        ///
        /// Response shape:
        /// {
        ///   success: true,
        ///   data: {
        ///     data: [...products...],
        ///     pageSize: 50,
        ///     page: 1,                 // echoed back for offset mode
        ///     hasMore: true,
        ///     nextCursor: "base64...", // null on the last page
        ///     total: 312345            // only when includeTotal=true
        ///   }
        /// }
        /// </summary>
        public async Task<object> GetProductsFiltered(
            IReadOnlyList<Guid>? brandIds,
            IReadOnlyList<Guid>? colorIds,
            IReadOnlyList<Guid>? sizeIds,
            IReadOnlyList<Guid>? categoryIds,
            string? search,
            string? cursor = null,
            int? page = null,
            int? pageSize = null,
            bool includeTotal = false)
        {
            var brands = DistinctGuids(brandIds);
            var colors = DistinctGuids(colorIds);
            var sizes = DistinctGuids(sizeIds);
            var cats = DistinctGuids(categoryIds);
            string? term = string.IsNullOrWhiteSpace(search) ? null : search.Trim();

            // Clamp pageSize to protect the database from pathological client payloads.
            int limit = Math.Clamp(pageSize ?? 50, 1, 100);

            // Decide pagination mode. Cursor takes precedence when present & parseable.
            ProductCursor? cursorToken = TryDecodeCursor(cursor);
            bool useCursor = cursorToken != null;
            int effectivePage = Math.Max(1, page ?? 1);

            // ----- Build WHERE clauses shared by list/count queries -----
            var where = new StringBuilder(" WHERE p.isdeleted = false ");

            if (brands.Length > 0)
                where.Append(" AND p.brandid = ANY(@brand_ids) ");
            if (colors.Length > 0)
                where.Append(" AND p.colorid = ANY(@color_ids) ");
            if (sizes.Length > 0)
                where.Append(" AND p.sizeid = ANY(@size_ids) ");

            if (cats.Length > 0)
            {
                where.Append(@"
            AND EXISTS (
              WITH RECURSIVE descendants AS (
                SELECT id FROM categories WHERE id = ANY(@category_seed)
                UNION ALL
                SELECT c.id FROM categories c INNER JOIN descendants d ON c.parentid = d.id
              )
              SELECT 1 FROM descendants x
              WHERE x.id = p.categoryid OR x.id = p.subcategoryid
            ) ");
            }

            if (term != null)
            {
                where.Append(@"
            AND (
              p.name ILIKE @search_pat ESCAPE '~'
              OR COALESCE(p.sku, '') ILIKE @search_pat ESCAPE '~'
              OR COALESCE(p.shortdescription, '') ILIKE @search_pat ESCAPE '~'
              OR COALESCE(p.description, '') ILIKE @search_pat ESCAPE '~'
              OR COALESCE(p.metatitle, '') ILIKE @search_pat ESCAPE '~'
              OR COALESCE(p.metakeywords, '') ILIKE @search_pat ESCAPE '~'
              OR COALESCE(b.name, '') ILIKE @search_pat ESCAPE '~'
              OR COALESCE(cat.name, '') ILIKE @search_pat ESCAPE '~'
              OR COALESCE(subcat.name, '') ILIKE @search_pat ESCAPE '~'
              OR COALESCE(c.name, '') ILIKE @search_pat ESCAPE '~'
              OR COALESCE(s.name, '') ILIKE @search_pat ESCAPE '~'
            ) ");
            }

            // Keyset predicate: strictly "after" the last row of the previous page.
            // (createddate, id) < (@cursor_date, @cursor_id) — tuple comparison matches
            // the ORDER BY exactly, so the index on (createddate DESC, id DESC) does
            // a clean range scan with no OFFSET cost.
            if (useCursor)
            {
                where.Append(" AND (p.createddate, p.id) < (@cursor_date, @cursor_id) ");
            }

            const string selectList = @"
            SELECT p.id, p.name, p.slug, p.shortdescription, p.description, p.categoryid, p.subcategoryid, p.brandid,
                   p.colorid, p.sizeid, p.price, p.discountprice, p.costprice, p.taxpercentage, p.sku, p.stockquantity,
                   p.minstockquantity, p.trackinventory, p.mainimage, p.galleryimages, p.weight, p.length, p.width, p.height,
                   p.metatitle, p.metadescription, p.metakeywords, p.isactive, p.isfeatured, p.isdeleted, p.sales_status, p.createdby, p.createddate,
                   COALESCE(NULLIF(TRIM(COALESCE(u.""FirstName"", '') || ' ' || COALESCE(u.""LastName"", '')), ''), u.""UserName"", u.""Email"", '') AS createdbyname,
                   b.name AS brandname, cat.name AS categoryname,
                   subcat.name AS subcategoryname,
                   c.name AS colorname, c.hexcode AS colorhexcode,
                   s.name AS sizename
            FROM products p
            LEFT JOIN ""AspNetUsers"" u ON u.""Id"" = p.createdby::text
            LEFT JOIN brands b ON b.id = p.brandid
            LEFT JOIN categories cat ON cat.id = p.categoryid
            LEFT JOIN categories subcat ON subcat.id = p.subcategoryid
            LEFT JOIN colors c ON c.id = p.colorid
            LEFT JOIN sizes s ON s.id = p.sizeid ";

            var listSql = new StringBuilder();
            listSql.Append(selectList);
            listSql.Append(where);
            // Tie-break on id so pagination is deterministic when two rows share createddate.
            listSql.Append(" ORDER BY p.createddate DESC, p.id DESC ");

            // Fetch (limit + 1) so we can tell if another page exists without a COUNT.
            listSql.Append(" LIMIT @row_limit ");

            // Offset fallback only applies when no cursor was supplied.
            int offset = 0;
            if (!useCursor && page.HasValue)
            {
                offset = (effectivePage - 1) * limit;
                listSql.Append(" OFFSET @row_offset ");
            }

            using var conn = new NpgsqlConnection(DbConnection);
            await conn.OpenAsync();

            var products = new List<object>();
            string? nextCursor = null;
            bool hasMore = false;

            using (var cmd = new NpgsqlCommand(listSql.ToString(), conn))
            {
                if (brands.Length > 0)
                    cmd.Parameters.AddWithValue("@brand_ids", brands);
                if (colors.Length > 0)
                    cmd.Parameters.AddWithValue("@color_ids", colors);
                if (sizes.Length > 0)
                    cmd.Parameters.AddWithValue("@size_ids", sizes);
                if (cats.Length > 0)
                    cmd.Parameters.AddWithValue("@category_seed", cats);
                if (term != null)
                    cmd.Parameters.AddWithValue("@search_pat", BuildPgLikePattern(term));
                if (useCursor)
                {
                    cmd.Parameters.AddWithValue("@cursor_date", cursorToken!.CreatedDate);
                    cmd.Parameters.AddWithValue("@cursor_id", cursorToken.Id);
                }
                cmd.Parameters.AddWithValue("@row_limit", limit + 1);
                if (!useCursor && page.HasValue)
                    cmd.Parameters.AddWithValue("@row_offset", offset);

                using var reader = await cmd.ExecuteReaderAsync();

                // We asked for (limit + 1); the extra row is the peek-ahead probe.
                // Keep only `limit` rows in the response and use the last kept row
                // to mint the next cursor.
                DateTime lastDate = default;
                Guid lastId = default;
                int kept = 0;
                while (await reader.ReadAsync())
                {
                    if (kept < limit)
                    {
                        products.Add(MapProductListRow(reader));
                        lastDate = reader.GetFieldValue<DateTime>(reader.GetOrdinal("createddate"));
                        lastId = reader.GetFieldValue<Guid>(reader.GetOrdinal("id"));
                        kept++;
                    }
                    else
                    {
                        hasMore = true;
                        break;
                    }
                }

                if (hasMore && kept > 0)
                {
                    nextCursor = EncodeCursor(new ProductCursor(lastDate, lastId));
                }
            }

            // Optional COUNT — skipped unless the caller asks, because on 300k+ rows with
            // ILIKE searches and a recursive category CTE a COUNT can easily cost seconds.
            long? total = null;
            if (includeTotal)
            {
                var countSql = new StringBuilder(@"
            SELECT COUNT(*)
            FROM products p
            LEFT JOIN brands b ON b.id = p.brandid
            LEFT JOIN categories cat ON cat.id = p.categoryid
            LEFT JOIN categories subcat ON subcat.id = p.subcategoryid
            LEFT JOIN colors c ON c.id = p.colorid
            LEFT JOIN sizes s ON s.id = p.sizeid ");
                // Reuse the same WHERE but strip the cursor-only keyset clause; totals
                // must count the entire filtered set, not just after the cursor.
                countSql.Append(StripCursorPredicate(where.ToString()));

                using var countCmd = new NpgsqlCommand(countSql.ToString(), conn);
                if (brands.Length > 0)
                    countCmd.Parameters.AddWithValue("@brand_ids", brands);
                if (colors.Length > 0)
                    countCmd.Parameters.AddWithValue("@color_ids", colors);
                if (sizes.Length > 0)
                    countCmd.Parameters.AddWithValue("@size_ids", sizes);
                if (cats.Length > 0)
                    countCmd.Parameters.AddWithValue("@category_seed", cats);
                if (term != null)
                    countCmd.Parameters.AddWithValue("@search_pat", BuildPgLikePattern(term));

                var scalar = await countCmd.ExecuteScalarAsync();
                total = scalar == null || scalar == DBNull.Value ? 0 : Convert.ToInt64(scalar);
            }

            return new
            {
                success = true,
                data = new
                {
                    data = products,
                    pageSize = limit,
                    page = useCursor ? (int?)null : effectivePage,
                    hasMore,
                    nextCursor,
                    total,
                }
            };
        }

        /// <summary>
        /// Opaque keyset cursor. Encodes "createddate|id" as URL-safe base64 so the
        /// client can treat it as a black box and pass it straight back to the server.
        /// </summary>
        private sealed record ProductCursor(DateTime CreatedDate, Guid Id);

        private static string EncodeCursor(ProductCursor token)
        {
            // "O" gives a round-trippable ISO-8601 timestamp that keeps millisecond precision.
            string raw = token.CreatedDate.ToString("O") + "|" + token.Id.ToString("N");
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(raw))
                .Replace('+', '-').Replace('/', '_').TrimEnd('=');
        }

        private static ProductCursor? TryDecodeCursor(string? cursor)
        {
            if (string.IsNullOrWhiteSpace(cursor)) return null;
            try
            {
                string s = cursor.Replace('-', '+').Replace('_', '/');
                switch (s.Length % 4)
                {
                    case 2: s += "=="; break;
                    case 3: s += "="; break;
                }
                string raw = Encoding.UTF8.GetString(Convert.FromBase64String(s));
                int sep = raw.IndexOf('|');
                if (sep <= 0) return null;
                if (!DateTime.TryParse(raw[..sep], null,
                        System.Globalization.DateTimeStyles.RoundtripKind, out var ts))
                    return null;
                if (!Guid.TryParse(raw[(sep + 1)..], out var id)) return null;
                return new ProductCursor(ts, id);
            }
            catch
            {
                // Malformed cursor → behave like no cursor was supplied.
                return null;
            }
        }

        /// <summary>
        /// Returns a copy of the shared WHERE clause with the cursor-only predicate
        /// removed, so the COUNT query counts the full filtered set rather than just
        /// rows after the cursor.
        /// </summary>
        private static string StripCursorPredicate(string where)
        {
            const string marker = " AND (p.createddate, p.id) < (@cursor_date, @cursor_id) ";
            int idx = where.IndexOf(marker, StringComparison.Ordinal);
            return idx < 0 ? where : where.Remove(idx, marker.Length);
        }

        /// <summary>
        /// Other catalog products linked by same brand and/or category/subcategory (PDP “related”).
        /// </summary>
        public async Task<object> GetRelatedProducts(Guid productId, int limit)
        {
            limit = Math.Clamp(limit, 1, 48);

            using var conn = new NpgsqlConnection(DbConnection);
            await conn.OpenAsync();

            const string existsSql = @"SELECT 1 FROM products WHERE id = @productId AND isdeleted = false LIMIT 1";
            using (var existsCmd = new NpgsqlCommand(existsSql, conn))
            {
                existsCmd.Parameters.AddWithValue("@productId", productId);
                var ok = await existsCmd.ExecuteScalarAsync();
                if (ok == null || ok == DBNull.Value)
                    return new { success = false, message = "Product not found", data = Array.Empty<object>() };
            }

            string query = @"
            WITH src AS (
              SELECT categoryid, subcategoryid, brandid
              FROM products
              WHERE id = @productId AND isdeleted = false
            )
            SELECT p.id, p.name, p.slug, p.shortdescription, p.description, p.categoryid, p.subcategoryid, p.brandid,
                   p.colorid, p.sizeid, p.price, p.discountprice, p.costprice, p.taxpercentage, p.sku, p.stockquantity,
                   p.minstockquantity, p.trackinventory, p.mainimage, p.galleryimages, p.weight, p.length, p.width, p.height,
                   p.metatitle, p.metadescription, p.metakeywords, p.isactive, p.isfeatured, p.isdeleted, p.sales_status, p.createdby, p.createddate,
                   COALESCE(NULLIF(TRIM(COALESCE(u.""FirstName"", '') || ' ' || COALESCE(u.""LastName"", '')), ''), u.""UserName"", u.""Email"", '') AS createdbyname,
                   b.name AS brandname, cat.name AS categoryname,
                   subcat.name AS subcategoryname,
                   c.name AS colorname, c.hexcode AS colorhexcode,
                   s.name AS sizename
            FROM products p
            CROSS JOIN src
            LEFT JOIN ""AspNetUsers"" u ON u.""Id"" = p.createdby::text
            LEFT JOIN brands b ON b.id = p.brandid
            LEFT JOIN categories cat ON cat.id = p.categoryid
            LEFT JOIN categories subcat ON subcat.id = p.subcategoryid
            LEFT JOIN colors c ON c.id = p.colorid
            LEFT JOIN sizes s ON s.id = p.sizeid
            WHERE p.id <> @productId
              AND p.isdeleted = false
              AND (
                (src.brandid IS NOT NULL AND p.brandid = src.brandid)
                OR p.categoryid = src.categoryid
                OR (src.subcategoryid IS NOT NULL AND (p.categoryid = src.subcategoryid OR p.subcategoryid = src.subcategoryid))
              )
            ORDER BY p.isfeatured DESC, p.createddate DESC
            LIMIT @limit";

            using var cmd = new NpgsqlCommand(query, conn);
            cmd.Parameters.AddWithValue("@productId", productId);
            cmd.Parameters.AddWithValue("@limit", limit);

            using var reader = await cmd.ExecuteReaderAsync();
            var products = new List<object>();
            while (await reader.ReadAsync())
                products.Add(MapProductListRow(reader));

            return new { success = true, data = products };
        }

        private static Guid[] DistinctGuids(IReadOnlyList<Guid>? ids)
        {
            if (ids == null || ids.Count == 0)
                return Array.Empty<Guid>();
            return ids.Distinct().ToArray();
        }

        private static string BuildPgLikePattern(string term)
        {
            var t = term.Trim();
            var escaped = t.Replace("~", "~~").Replace("%", "~%").Replace("_", "~_");
            return "%" + escaped + "%";
        }

        private static object MapProductListRow(NpgsqlDataReader reader) =>
            new
            {
                id = reader["id"],
                name = reader["name"],
                slug = reader["slug"],
                shortdescription = reader["shortdescription"],
                description = reader["description"],
                categoryid = reader["categoryid"],
                subcategoryid = reader["subcategoryid"],
                brandid = reader["brandid"],
                colorid = reader["colorid"],
                sizeid = reader["sizeid"],
                brandname = reader["brandname"],
                categoryname = reader["categoryname"],
                subcategoryname = reader["subcategoryname"],
                colorname = reader["colorname"],
                colorhexcode = reader["colorhexcode"],
                sizename = reader["sizename"],
                price = reader["price"],
                discountprice = reader["discountprice"],
                costprice = reader["costprice"],
                taxpercentage = reader["taxpercentage"],
                sku = reader["sku"],
                stockquantity = reader["stockquantity"],
                minstockquantity = reader["minstockquantity"],
                trackinventory = reader["trackinventory"],
                mainimage = reader["mainimage"],
                galleryimages = reader["galleryimages"],
                weight = reader["weight"],
                length = reader["length"],
                width = reader["width"],
                height = reader["height"],
                metatitle = reader["metatitle"],
                metadescription = reader["metadescription"],
                metakeywords = reader["metakeywords"],
                isactive = reader["isactive"],
                isfeatured = reader["isfeatured"],
                isdeleted = reader["isdeleted"],
                sales_status = reader["sales_status"],
                createdby = reader["createdby"],
                createdtime = reader["createddate"],
                createdbyname = reader["createdbyname"]
            };

        public async Task<object> GetProductById(Guid id)
        {
            using var conn = new NpgsqlConnection(DbConnection);
            await conn.OpenAsync();

            string query = @"
            SELECT p.id, p.name, p.slug, p.shortdescription, p.description, p.categoryid, p.subcategoryid, p.brandid,
                   p.colorid, p.sizeid, p.price, p.discountprice, p.costprice, p.taxpercentage, p.sku, p.stockquantity,
                   p.minstockquantity, p.trackinventory, p.mainimage, p.galleryimages, p.weight, p.length, p.width, p.height,
                   p.metatitle, p.metadescription, p.metakeywords, p.isactive, p.isfeatured, p.isdeleted, p.sales_status, p.createdby, p.createddate,
                   COALESCE(NULLIF(TRIM(COALESCE(u.""FirstName"", '') || ' ' || COALESCE(u.""LastName"", '')), ''), u.""UserName"", u.""Email"", '') AS createdbyname,
                   b.name AS brandname, cat.name AS categoryname,
                   subcat.name AS subcategoryname,
                   c.name AS colorname, c.hexcode AS colorhexcode,
                   s.name AS sizename
            FROM products p
            LEFT JOIN ""AspNetUsers"" u ON u.""Id"" = p.createdby::text
            LEFT JOIN brands b ON b.id = p.brandid
            LEFT JOIN categories cat ON cat.id = p.categoryid
            LEFT JOIN categories subcat ON subcat.id = p.subcategoryid
            LEFT JOIN colors c ON c.id = p.colorid
            LEFT JOIN sizes s ON s.id = p.sizeid
            WHERE p.id = @Id AND p.isdeleted = false";

            using var cmd = new NpgsqlCommand(query, conn);
            cmd.Parameters.AddWithValue("@Id", id);

            using var reader = await cmd.ExecuteReaderAsync();
            if (!await reader.ReadAsync())
            {
                return new { success = false, message = "Product not found" };
            }

            var product = MapProductListRow(reader);

            return new { success = true, data = product };
        }

        public async Task<object> GetSoftDeletedProducts()
        {
            using var conn = new NpgsqlConnection(DbConnection);
            await conn.OpenAsync();

            string query = @"
            SELECT p.id, p.name, p.slug, p.shortdescription, p.description, p.categoryid, p.subcategoryid, p.brandid,
                   p.colorid, p.sizeid, p.price, p.discountprice, p.costprice, p.taxpercentage, p.sku, p.stockquantity,
                   p.minstockquantity, p.trackinventory, p.mainimage, p.galleryimages, p.weight, p.length, p.width, p.height,
                   p.metatitle, p.metadescription, p.metakeywords, p.isactive, p.isfeatured, p.isdeleted, p.sales_status, p.createdby, p.createddate,
                   COALESCE(NULLIF(TRIM(COALESCE(u.""FirstName"", '') || ' ' || COALESCE(u.""LastName"", '')), ''), u.""UserName"", u.""Email"", '') AS createdbyname,
                   b.name AS brandname, cat.name AS categoryname,
                   subcat.name AS subcategoryname,
                   c.name AS colorname, c.hexcode AS colorhexcode,
                   s.name AS sizename
            FROM products p
            LEFT JOIN ""AspNetUsers"" u ON u.""Id"" = p.createdby::text
            LEFT JOIN brands b ON b.id = p.brandid
            LEFT JOIN categories cat ON cat.id = p.categoryid
            LEFT JOIN categories subcat ON subcat.id = p.subcategoryid
            LEFT JOIN colors c ON c.id = p.colorid
            LEFT JOIN sizes s ON s.id = p.sizeid
            WHERE p.isdeleted = true
            ORDER BY p.createddate DESC";

            using var cmd = new NpgsqlCommand(query, conn);
            using var reader = await cmd.ExecuteReaderAsync();

            var products = new List<object>();
            while (await reader.ReadAsync())
                products.Add(MapProductListRow(reader));

            return new { success = true, data = products };
        }

        public async Task<object> UpdateProduct(Guid id, ProductInsertModel request, string slug)
        {
            using var conn = new NpgsqlConnection(DbConnection);
            await conn.OpenAsync();

            var normalizedSubCategoryId = NormalizeOptionalGuid(request.SubCategoryId);
            var normalizedBrandId = NormalizeOptionalGuid(request.BrandId);
            var normalizedColorId = NormalizeOptionalGuid(request.ColorId);
            var normalizedSizeId = NormalizeOptionalGuid(request.SizeId);

            string query = @"
UPDATE products
SET name = @Name,
    slug = @Slug,
    shortdescription = @ShortDescription,
    description = @Description,
    categoryid = @CategoryId,
    subcategoryid = @SubCategoryId,
    brandid = @BrandId,
    colorid = @ColorId,
    sizeid = @SizeId,
    price = @Price,
    discountprice = @DiscountPrice,
    costprice = @CostPrice,
    taxpercentage = @TaxPercentage,
    sku = @SKU,
    stockquantity = @StockQuantity,
    minstockquantity = @MinStockQuantity,
    trackinventory = @TrackInventory,
    weight = @Weight,
    length = @Length,
    width = @Width,
    height = @Height,
    metatitle = @MetaTitle,
    metadescription = @MetaDescription,
    metakeywords = @MetaKeywords,
    isactive = @IsActive,
    isfeatured = @IsFeatured,
    sales_status = COALESCE(NULLIF(@SalesStatus, ''), sales_status)
WHERE id = @Id";

            using var cmd = new NpgsqlCommand(query, conn);
            cmd.Parameters.AddWithValue("@Id", id);
            cmd.Parameters.AddWithValue("@Name", request.Name);
            cmd.Parameters.AddWithValue("@Slug", slug);
            cmd.Parameters.AddWithValue("@ShortDescription", (object?)request.ShortDescription ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@Description", (object?)request.Description ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@CategoryId", request.CategoryId);
            cmd.Parameters.AddWithValue("@SubCategoryId", (object?)normalizedSubCategoryId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@BrandId", (object?)normalizedBrandId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@ColorId", (object?)normalizedColorId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@SizeId", (object?)normalizedSizeId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@Price", request.Price);
            cmd.Parameters.AddWithValue("@DiscountPrice", (object?)request.DiscountPrice ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@CostPrice", (object?)request.CostPrice ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@TaxPercentage", (object?)request.TaxPercentage ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@SKU", request.SKU);
            cmd.Parameters.AddWithValue("@StockQuantity", request.StockQuantity);
            cmd.Parameters.AddWithValue("@MinStockQuantity", (object?)request.MinStockQuantity ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@TrackInventory", request.TrackInventory);
            cmd.Parameters.AddWithValue("@Weight", (object?)request.Weight ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@Length", (object?)request.Length ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@Width", (object?)request.Width ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@Height", (object?)request.Height ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@MetaTitle", (object?)request.MetaTitle ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@MetaDescription", (object?)request.MetaDescription ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@MetaKeywords", (object?)request.MetaKeywords ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@IsActive", request.IsActive);
            cmd.Parameters.AddWithValue("@IsFeatured", request.IsFeatured);
            cmd.Parameters.AddWithValue("@SalesStatus", (object?)request.SalesStatus?.Trim() ?? DBNull.Value);

            int rows = await cmd.ExecuteNonQueryAsync();
            if (rows == 0)
            {
                return new { success = false, message = "Product not found" };
            }

            return new { success = true, message = "Product updated successfully" };
        }

        public async Task<object> SoftDeleteProduct(Guid id)
        {
            using var conn = new NpgsqlConnection(DbConnection);
            await conn.OpenAsync();

            string query = @"UPDATE products SET isdeleted = true WHERE id = @Id";
            using var cmd = new NpgsqlCommand(query, conn);
            cmd.Parameters.AddWithValue("@Id", id);

            int rows = await cmd.ExecuteNonQueryAsync();
            if (rows == 0)
            {
                return new { success = false, message = "Product not found" };
            }

            return new { success = true, message = "Product soft deleted successfully" };
        }

        public async Task<object> DeleteProduct(Guid id)
        {
            using var conn = new NpgsqlConnection(DbConnection);
            await conn.OpenAsync();

            string query = @"DELETE FROM products WHERE id = @Id RETURNING id";
            using var cmd = new NpgsqlCommand(query, conn);
            cmd.Parameters.AddWithValue("@Id", id);

            var deletedId = await cmd.ExecuteScalarAsync();
            if (deletedId == null)
            {
                return new { success = false, message = "Product not found" };
            }

            return new { success = true, message = "Product deleted permanently", id = deletedId };
        }

        public async Task<byte[]> ExportProductsExcel()
        {
            using var conn = new NpgsqlConnection(DbConnection);
            await conn.OpenAsync();

            string query = @"
            SELECT p.name, cat.name AS categoryname, b.name AS brandname, c.name AS colorname, c.hexcode AS colorhexcode,
                   s.name AS sizename, p.shortdescription, p.description, p.price, p.discountprice, p.sku,
                   p.stockquantity, p.isactive, p.isfeatured, p.createddate
            FROM products p
            LEFT JOIN categories cat ON cat.id = p.categoryid
            LEFT JOIN brands b ON b.id = p.brandid
            LEFT JOIN colors c ON c.id = p.colorid
            LEFT JOIN sizes s ON s.id = p.sizeid
            WHERE p.isdeleted = false
            ORDER BY p.createddate DESC";

            using var cmd = new NpgsqlCommand(query, conn);
            using var reader = await cmd.ExecuteReaderAsync();

            ExcelPackage.License.SetNonCommercialPersonal("Cursor");
            using var package = new ExcelPackage();
            var sheet = package.Workbook.Worksheets.Add("Products");

            sheet.Cells[1, 1].Value = "Product Name";
            sheet.Cells[1, 2].Value = "Category";
            sheet.Cells[1, 3].Value = "Brand";
            sheet.Cells[1, 4].Value = "Color";
            sheet.Cells[1, 5].Value = "Color Hexcode";
            sheet.Cells[1, 6].Value = "Size";
            sheet.Cells[1, 7].Value = "Short Description";
            sheet.Cells[1, 8].Value = "Description";
            sheet.Cells[1, 9].Value = "Price";
            sheet.Cells[1, 10].Value = "Discount Price";
            sheet.Cells[1, 11].Value = "SKU";
            sheet.Cells[1, 12].Value = "Stock Quantity";
            sheet.Cells[1, 13].Value = "Is Active";
            sheet.Cells[1, 14].Value = "Is Featured";
            sheet.Cells[1, 15].Value = "Created Time";

            int row = 2;
            while (await reader.ReadAsync())
            {
                sheet.Cells[row, 1].Value = reader["name"]?.ToString();
                sheet.Cells[row, 2].Value = reader["categoryname"]?.ToString();
                sheet.Cells[row, 3].Value = reader["brandname"]?.ToString();
                sheet.Cells[row, 4].Value = reader["colorname"]?.ToString();
                sheet.Cells[row, 5].Value = reader["colorhexcode"]?.ToString();
                sheet.Cells[row, 6].Value = reader["sizename"]?.ToString();
                sheet.Cells[row, 7].Value = reader["shortdescription"]?.ToString();
                sheet.Cells[row, 8].Value = reader["description"]?.ToString();
                sheet.Cells[row, 9].Value = reader["price"];
                sheet.Cells[row, 10].Value = reader["discountprice"] is DBNull ? null : reader["discountprice"];
                sheet.Cells[row, 11].Value = reader["sku"]?.ToString();
                sheet.Cells[row, 12].Value = reader["stockquantity"];
                sheet.Cells[row, 13].Value = reader["isactive"];
                sheet.Cells[row, 14].Value = reader["isfeatured"];
                sheet.Cells[row, 15].Value = reader["createddate"];
                row++;
            }

            sheet.Cells[sheet.Dimension.Address].AutoFitColumns();
            return package.GetAsByteArray();
        }

        /// <summary>
        /// Updates one or more fields on a batch of products in a single round trip.
        /// Null-valued fields in <see cref="BulkUpdateProductsModel"/> are skipped so the
        /// admin UI can push only the values it actually wants to change.
        /// </summary>
        public async Task<object> BulkUpdateProducts(BulkUpdateProductsModel request)
        {
            if (request == null || request.ProductIds == null || request.ProductIds.Count == 0)
                return new { success = false, message = "No products selected." };

            // Parse client-supplied ids defensively so one malformed value doesn't 400
            // the whole request; we just drop the bad ones.
            var parsedIds = new List<Guid>(request.ProductIds.Count);
            foreach (var raw in request.ProductIds)
            {
                if (Guid.TryParse(raw, out var g))
                    parsedIds.Add(g);
            }
            if (parsedIds.Count == 0)
                return new { success = false, message = "No valid product ids supplied." };

            // Build the SET clause list based on which nullable fields the client sent.
            var setClauses = new List<string>();
            if (request.Price.HasValue)          setClauses.Add("price = @Price");
            if (request.DiscountPrice.HasValue)  setClauses.Add("discountprice = @DiscountPrice");
            if (request.StockQuantity.HasValue)  setClauses.Add("stockquantity = @StockQuantity");
            if (request.IsActive.HasValue)       setClauses.Add("isactive = @IsActive");
            if (request.IsFeatured.HasValue)     setClauses.Add("isfeatured = @IsFeatured");

            if (setClauses.Count == 0)
                return new { success = false, message = "No fields supplied to update." };

            using var conn = new NpgsqlConnection(DbConnection);
            await conn.OpenAsync();

            // If the caller is a vendor, resolve their internal user id up front so
            // we can add an ownership clause to the UPDATE. Supplying only the id
            // (rather than a join) keeps the UPDATE plan straightforward.
            Guid? ownerId = null;
            if (!string.IsNullOrWhiteSpace(request.OwnerEmail))
            {
                const string ownerSql = @"SELECT ""Id"" FROM ""AspNetUsers"" WHERE LOWER(""Email"") = LOWER(@Email) LIMIT 1";
                using var ownerCmd = new NpgsqlCommand(ownerSql, conn);
                ownerCmd.Parameters.AddWithValue("@Email", request.OwnerEmail);
                var raw = await ownerCmd.ExecuteScalarAsync();
                if (raw == null || !Guid.TryParse(raw.ToString(), out var parsed))
                    return new { success = false, message = "Vendor account not found." };
                ownerId = parsed;
            }

            // `modifieddate` may not exist on older schemas — if the first run fails
            // with undefined_column we retry without it.
            async Task<int> TryRun(bool includeModifiedDate)
            {
                var clauses = new List<string>(setClauses);
                if (includeModifiedDate) clauses.Add("modifieddate = @ModifiedDate");

                var ownerFilter = ownerId.HasValue ? " AND createdby::text = @OwnerId" : "";

                var sql = $@"
                    UPDATE products
                    SET    {string.Join(", ", clauses)}
                    WHERE  id = ANY(@Ids)
                      AND  isdeleted = false{ownerFilter}
                    RETURNING id;";

                using var cmd = new NpgsqlCommand(sql, conn);
                if (request.Price.HasValue)         cmd.Parameters.AddWithValue("@Price", request.Price.Value);
                if (request.DiscountPrice.HasValue) cmd.Parameters.AddWithValue("@DiscountPrice", request.DiscountPrice.Value);
                if (request.StockQuantity.HasValue) cmd.Parameters.AddWithValue("@StockQuantity", request.StockQuantity.Value);
                if (request.IsActive.HasValue)      cmd.Parameters.AddWithValue("@IsActive", request.IsActive.Value);
                if (request.IsFeatured.HasValue)    cmd.Parameters.AddWithValue("@IsFeatured", request.IsFeatured.Value);
                if (includeModifiedDate)            cmd.Parameters.AddWithValue("@ModifiedDate", DateTime.UtcNow);
                cmd.Parameters.AddWithValue("@Ids", parsedIds.ToArray());
                if (ownerId.HasValue)               cmd.Parameters.AddWithValue("@OwnerId", ownerId.Value.ToString());

                using var reader = await cmd.ExecuteReaderAsync();
                var updated = 0;
                while (await reader.ReadAsync()) updated++;
                return updated;
            }

            try
            {
                var updated = await TryRun(includeModifiedDate: true);
                return new
                {
                    success = true,
                    message = $"Updated {updated} product(s).",
                    updated,
                    requested = parsedIds.Count
                };
            }
            catch (PostgresException ex) when (ex.SqlState == "42703") // undefined_column
            {
                var updated = await TryRun(includeModifiedDate: false);
                return new
                {
                    success = true,
                    message = $"Updated {updated} product(s).",
                    updated,
                    requested = parsedIds.Count
                };
            }
        }
    }
}
