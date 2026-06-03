using elemechWisetrack.Models;
using Npgsql;

namespace elemechWisetrack.DataBaseLayer
{
    public interface IDataBaseLayer_AddToCart
    {
        Task<object> AddToCart(string email, string ip, AddToCartModel model);
        Task<object> GetCart(string email, string ip, string couponCode);
        Task<object> UpdateCart(string email, string ip, UpdateCartModel model);
        Task<object> RemoveItem(string email, string ip, Guid productId);
        Task<object> ClearCart(string email, string ip);
        //Task<object> UpdateCartQuantity(string email, UpdateCartQuantityModel model);
        Task<object> UpdateCartQuantity(string email,string ip,UpdateCartQuantityModel model);
    }

    public partial interface IDataBaseLayer : IDataBaseLayer_AddToCart { }

    public partial class DataBaseLayer
    {
       

        private async Task<Guid?> GetUserId(string email, NpgsqlConnection conn)
        {
            if (string.IsNullOrEmpty(email)) return null;

            string query = @"SELECT ""Id"" FROM ""AspNetUsers"" WHERE ""Email""=@Email LIMIT 1";

            using var cmd = new NpgsqlCommand(query, conn);
            cmd.Parameters.AddWithValue("@Email", email);

            var result = await cmd.ExecuteScalarAsync();
            return result == null ? null : Guid.Parse(result.ToString());
        }

        private Guid ConvertIpToGuid(string ip)
        {
            if (string.IsNullOrEmpty(ip))
                ip = "0.0.0.0";

            using (var md5 = System.Security.Cryptography.MD5.Create())
            {
                var hash = md5.ComputeHash(System.Text.Encoding.UTF8.GetBytes(ip));
                return new Guid(hash);
            }
        }

        private async Task<Guid> GetOrCreateCart(Guid? userId, string ip, NpgsqlConnection conn)
        {
            Guid guestGuid = ConvertIpToGuid(ip);

            string query = userId != null
                ? @"SELECT id FROM carts WHERE user_id = @user_id LIMIT 1"
                : @"SELECT id FROM carts WHERE guest_id = @guest_id LIMIT 1";

            using var cmd = new NpgsqlCommand(query, conn);

            if (userId != null)
                cmd.Parameters.AddWithValue("@user_id", userId);
            else
                cmd.Parameters.AddWithValue("@guest_id", guestGuid); // ✅ FIX

            var result = await cmd.ExecuteScalarAsync();

            if (result != null)
                return (Guid)result;

            string insert = userId != null
                ? @"INSERT INTO carts (user_id) VALUES (@user_id) RETURNING id"
                : @"INSERT INTO carts (guest_id) VALUES (@guest_id) RETURNING id";

            using var insertCmd = new NpgsqlCommand(insert, conn);

            if (userId != null)
                insertCmd.Parameters.AddWithValue("@user_id", userId);
            else
                insertCmd.Parameters.AddWithValue("@guest_id", guestGuid); // ✅ FIX

            return (Guid)await insertCmd.ExecuteScalarAsync();
        }

        public async Task<object> AddToCart(string email, string ip, AddToCartModel model)
        {
            if (model is null)
                return new { success = false, message = "Invalid request." };

            try
            {
                return await AddToCartCore(email, ip, model);
            }
            catch (PostgresException pex) when (pex.SqlState == "42703")
            {
                // Shouldn't happen if schema matches code; keep cart usable.
                return new { success = false, message = "Server configuration error. Please contact support." };
            }
            catch (Exception)
            {
                return new { success = false, message = "Could not add to cart. Please try again." };
            }
        }

        private async Task<object> AddToCartCore(string email, string ip, AddToCartModel model)
        {
            using var conn = new NpgsqlConnection(DbConnection);
            await conn.OpenAsync();

            var userId = await GetUserId(email, conn);
            var cartId = await GetOrCreateCart(userId, ip, conn);

            if (model.Quantity < 1)
                return new { success = false, message = "Quantity must be at least 1." };

            const string productSql = @"
        SELECT
            p.stockquantity,
            COALESCE(p.trackinventory, TRUE),
            p.isdeleted,
            p.price,
            COALESCE(p.discountprice, 0)
        FROM products p
        WHERE p.id = @pid";

            int stock = 0;
            bool track = true;
            bool deleted;
            decimal currentPrice = 0m;
            decimal currentDiscountPrice = 0m;

            using (var pCmd = new NpgsqlCommand(productSql, conn))
            {
                pCmd.Parameters.AddWithValue("@pid", model.ProductId);

                using var r = await pCmd.ExecuteReaderAsync();

                if (!await r.ReadAsync())
                    return new { success = false, message = "Product not found." };

                if (!r.IsDBNull(0))
                {
                    var raw = r.GetValue(0);
                    stock = Convert.ToInt32(Convert.ToDecimal(raw));
                }

                track = r.IsDBNull(1)
                    ? true
                    : Convert.ToBoolean(r.GetValue(1));

                deleted = !r.IsDBNull(2)
                    && Convert.ToBoolean(r.GetValue(2));

                if (!r.IsDBNull(3))
                    currentPrice = Convert.ToDecimal(r.GetValue(3));

                if (!r.IsDBNull(4))
                    currentDiscountPrice = Convert.ToDecimal(r.GetValue(4));
            }

            if (deleted)
                return new
                {
                    success = false,
                    message = "This product is no longer available."
                };

            int inCart = 0;

            const string inCartSql = @"
        SELECT COALESCE(quantity, 0)
        FROM cart_items
        WHERE cart_id = @cid
        AND product_id = @pid
        LIMIT 1";

            using (var cCmd = new NpgsqlCommand(inCartSql, conn))
            {
                cCmd.Parameters.AddWithValue("@cid", cartId);
                cCmd.Parameters.AddWithValue("@pid", model.ProductId);

                var existing = await cCmd.ExecuteScalarAsync();

                if (existing != null && existing != DBNull.Value)
                    inCart = Convert.ToInt32(Convert.ToDecimal(existing));
            }

            var newTotal = inCart + model.Quantity;

            if (track && newTotal > stock)
            {
                var left = Math.Max(0, stock - inCart);

                return new
                {
                    success = false,
                    message = left <= 0
                        ? "This product is out of stock."
                        : $"Only {left} more unit(s) can be added (limited stock)."
                };
            }

            var effectivePrice =
                currentPrice > 0
                    ? currentPrice
                    : model.Price;

            var effectiveDiscountPrice =
                currentDiscountPrice > 0
                    ? currentDiscountPrice
                    : model.DiscountPrice;

            if (effectivePrice <= 0)
            {
                return new
                {
                    success = false,
                    message = "Invalid product price."
                };
            }

            const string updateSql = @"
        UPDATE cart_items
        SET
            quantity = quantity + @quantity,
            price = @price,
            discountprice = @discountprice,
            updated_at = CURRENT_TIMESTAMP
        WHERE cart_id = @cart_id
        AND product_id = @product_id";

            using var updateCmd = new NpgsqlCommand(updateSql, conn);

            updateCmd.Parameters.AddWithValue("@quantity", model.Quantity);
            updateCmd.Parameters.AddWithValue("@price", effectivePrice);
            updateCmd.Parameters.AddWithValue("@discountprice", effectiveDiscountPrice);
            updateCmd.Parameters.AddWithValue("@cart_id", cartId);
            updateCmd.Parameters.AddWithValue("@product_id", model.ProductId);

            var updatedRows = await updateCmd.ExecuteNonQueryAsync();

            if (updatedRows == 0)
            {
                const string insertSql = @"
            INSERT INTO cart_items
            (
                cart_id,
                product_id,
                quantity,
                price,
                discountprice
            )
            VALUES
            (
                @cart_id,
                @product_id,
                @quantity,
                @price,
                @discountprice
            )";

                using var insertCmd = new NpgsqlCommand(insertSql, conn);

                insertCmd.Parameters.AddWithValue("@cart_id", cartId);
                insertCmd.Parameters.AddWithValue("@product_id", model.ProductId);
                insertCmd.Parameters.AddWithValue("@quantity", model.Quantity);
                insertCmd.Parameters.AddWithValue("@price", effectivePrice);
                insertCmd.Parameters.AddWithValue("@discountprice", effectiveDiscountPrice);

                await insertCmd.ExecuteNonQueryAsync();
            }

            return new
            {
                success = true,
                message = "Item added to cart successfully"
            };
        }

        public async Task<object> GetCart(string email, string ip, string couponCode)
        {
            using var conn = new NpgsqlConnection(DbConnection);
            await conn.OpenAsync();

            var userId = await GetUserId(email, conn);

            Guid? userCartId = null;
            Guid? guestCartId = null;

            var guestGuid = ConvertIpToGuid(ip);

            // ============================
            // STEP 1: GET GUEST CART
            // ============================
            string guestQuery = @"SELECT id FROM carts WHERE guest_id = @guest_id LIMIT 1";

            using (var guestCmd = new NpgsqlCommand(guestQuery, conn))
            {
                guestCmd.Parameters.AddWithValue("@guest_id", guestGuid);

                var result = await guestCmd.ExecuteScalarAsync();

                if (result != null)
                    guestCartId = (Guid)result;
            }

            // ============================
            // STEP 2: USER CART + MERGE
            // ============================
            if (userId != null)
            {
                userCartId = await GetOrCreateCart(userId, ip, conn);

                if (guestCartId != null)
                {
                    string mergeQuery = @"
            INSERT INTO cart_items
            (
                cart_id,
                product_id,
                quantity,
                price,
                discountprice
            )
            SELECT
                @userCartId,
                product_id,
                quantity,
                price,
                discountprice
            FROM cart_items
            WHERE cart_id = @guestCartId
            ON CONFLICT (cart_id, product_id)
            DO UPDATE SET
                quantity = cart_items.quantity + EXCLUDED.quantity,
                updated_at = CURRENT_TIMESTAMP";

                    using var mergeCmd = new NpgsqlCommand(mergeQuery, conn);

                    mergeCmd.Parameters.AddWithValue("@userCartId", userCartId);
                    mergeCmd.Parameters.AddWithValue("@guestCartId", guestCartId);

                    await mergeCmd.ExecuteNonQueryAsync();

                    string deleteQuery = @"DELETE FROM carts WHERE id = @guestCartId";

                    using var deleteCmd = new NpgsqlCommand(deleteQuery, conn);

                    deleteCmd.Parameters.AddWithValue("@guestCartId", guestCartId);

                    await deleteCmd.ExecuteNonQueryAsync();
                }
            }

            // ============================
            // STEP 3: FINAL CART ID
            // ============================
            Guid finalCartId;

            if (userId != null)
                finalCartId = userCartId.Value;
            else if (guestCartId != null)
                finalCartId = guestCartId.Value;
            else
                finalCartId = await GetOrCreateCart(null, ip, conn);

            // ============================
            // STEP 4: FETCH CART ITEMS
            // ============================
            string query = @"
    SELECT
        ci.product_id,
        ci.quantity,
        ci.price,
        COALESCE(ci.discountprice,0),
        p.name,
        p.mainimage,
        p.price
    FROM cart_items ci
    JOIN products p ON p.id = ci.product_id
    WHERE ci.cart_id = @cart_id";

            using var cmd = new NpgsqlCommand(query, conn);

            cmd.Parameters.AddWithValue("@cart_id", finalCartId);

            using var reader = await cmd.ExecuteReaderAsync();

            var list = new List<CartResponseModel>();

            decimal subTotal = 0;

            while (await reader.ReadAsync())
            {
                var quantity = reader.GetInt32(1);

                var price = reader.GetDecimal(2);

                var discountPrice = reader.GetDecimal(3);

                var sellingPrice =
                    discountPrice > 0
                        ? discountPrice
                        : price;

                var total = quantity * sellingPrice;

                subTotal += total;

                list.Add(new CartResponseModel
                {
                    ProductId = reader.GetGuid(0),

                    Quantity = quantity,

                    Price = price,

                    DiscountPrice = discountPrice,

                    ProductName = reader.GetString(4),

                    ProductImage = reader.IsDBNull(5)
                        ? null
                        : reader.GetString(5),

                    CurrentPrice = reader.GetDecimal(6),

                    Total = total,

                    Discount = discountPrice > 0
                        ? (price - discountPrice) * quantity
                        : 0
                });
            }

            await reader.CloseAsync();

            // ============================
            // STEP 5: APPLY COUPON
            // ============================
            decimal discount = 0;

            string appliedCoupon = null;

            if (!string.IsNullOrEmpty(couponCode))
            {
                string couponQuery = @"
        SELECT *
        FROM coupons
        WHERE code = @code
        AND is_active = TRUE
        AND start_date <= NOW()
        AND end_date >= NOW()";

                using var couponCmd = new NpgsqlCommand(couponQuery, conn);

                couponCmd.Parameters.AddWithValue("@code", couponCode);

                using var couponReader = await couponCmd.ExecuteReaderAsync();

                if (await couponReader.ReadAsync())
                {
                    var discountType =
                        couponReader["discount_type"]?.ToString();

                    var discountValue =
                        Convert.ToDecimal(couponReader["discount_value"]);

                    var minOrder =
                        Convert.ToDecimal(couponReader["min_order_amount"]);

                    decimal? maxDiscount =
                        couponReader["max_discount_amount"] == DBNull.Value
                        ? (decimal?)null
                        : Convert.ToDecimal(couponReader["max_discount_amount"]);

                    if (subTotal >= minOrder)
                    {
                        if (discountType == "percentage")
                            discount = (subTotal * discountValue) / 100;
                        else if (discountType == "fixed")
                            discount = discountValue;

                        if (maxDiscount.HasValue &&
                            discount > maxDiscount.Value)
                        {
                            discount = maxDiscount.Value;
                        }

                        appliedCoupon = couponCode;
                    }
                    else
                    {
                        return new
                        {
                            success = false,
                            message = $"Minimum order should be {minOrder}"
                        };
                    }
                }
                else
                {
                    return new
                    {
                        success = false,
                        message = "Invalid or expired coupon"
                    };
                }

                await couponReader.CloseAsync();
            }

            // ============================
            // FINAL TOTAL
            // ============================
            decimal finalTotal = subTotal - discount;

            return new
            {
                success = true,
                Items = list,
                SubTotal = subTotal,
                Discount = discount,
                CouponCode = appliedCoupon,
                FinalTotal = finalTotal
            };
        }

        public async Task<object> UpdateCart(string email, string ip, UpdateCartModel model)
        {
            using var conn = new NpgsqlConnection(DbConnection);
            await conn.OpenAsync();

            var userId = await GetUserId(email, conn);
            var cartId = await GetOrCreateCart(userId, ip, conn);

            string query = @"UPDATE cart_items SET quantity=@q WHERE cart_id=@c AND product_id=@p";

            using var cmd = new NpgsqlCommand(query, conn);
            cmd.Parameters.AddWithValue("@q", model.Quantity);
            cmd.Parameters.AddWithValue("@c", cartId);
            cmd.Parameters.AddWithValue("@p", model.ProductId);

            await cmd.ExecuteNonQueryAsync();
            return new { Success = true };
        }

        public async Task<object> RemoveItem(string email, string ip, Guid productId)
        {
            using var conn = new NpgsqlConnection(DbConnection);
            await conn.OpenAsync();

            var userId = await GetUserId(email, conn);
            var cartId = await GetOrCreateCart(userId, ip, conn);

            string query = @"DELETE FROM cart_items WHERE cart_id=@c AND product_id=@p";

            using var cmd = new NpgsqlCommand(query, conn);
            cmd.Parameters.AddWithValue("@c", cartId);
            cmd.Parameters.AddWithValue("@p", productId);

            await cmd.ExecuteNonQueryAsync();
            return new { Success = true };
        }

        public async Task<object> ClearCart(string email, string ip)
        {
            using var conn = new NpgsqlConnection(DbConnection);
            await conn.OpenAsync();

            var userId = await GetUserId(email, conn);
            var cartId = await GetOrCreateCart(userId, ip, conn);

            string query = @"DELETE FROM cart_items WHERE cart_id=@c";

            using var cmd = new NpgsqlCommand(query, conn);
            cmd.Parameters.AddWithValue("@c", cartId);

            await cmd.ExecuteNonQueryAsync();
            return new { Success = true };
        }

        public async Task<object> UpdateCartQuantity(
     string email,
     string ip,
     UpdateCartQuantityModel model)
        {
            using var conn = new NpgsqlConnection(DbConnection);
            await conn.OpenAsync();

            using var transaction = await conn.BeginTransactionAsync();

            try
            {
                // ✅ Login + Guest User Support
                var userId = await GetUserId(email, conn);

                var cartId = await GetOrCreateCart(userId, ip, conn);

                // 🔹 Check Item
                string checkItem = @"
        SELECT id, quantity
        FROM cart_items
        WHERE cart_id=@cartId
        AND product_id=@pid";

                Guid itemId = Guid.Empty;
                int qty = 0;

                using (var cmd = new NpgsqlCommand(checkItem, conn, transaction))
                {
                    cmd.Parameters.AddWithValue("@cartId", cartId);
                    cmd.Parameters.AddWithValue("@pid", model.ProductId);

                    using var reader = await cmd.ExecuteReaderAsync();

                    if (await reader.ReadAsync())
                    {
                        itemId = reader.GetGuid(0);
                        qty = reader.GetInt32(1);
                    }
                }

                // ============================
                // ADD
                // ============================
                if (model.Action == "ADD")
                {
                    int onHand = 0;
                    bool trackInv = true;

                    using (var stockCmd = new NpgsqlCommand(@"
                SELECT
                    COALESCE(stockquantity,0),
                    COALESCE(trackinventory,TRUE)
                FROM products
                WHERE id=@pid", conn, transaction))
                    {
                        stockCmd.Parameters.AddWithValue("@pid", model.ProductId);

                        using var sr = await stockCmd.ExecuteReaderAsync();

                        if (!await sr.ReadAsync())
                        {
                            await transaction.RollbackAsync();

                            return new
                            {
                                success = false,
                                message = "Product not found"
                            };
                        }

                        onHand = sr.GetInt32(0);
                        trackInv = sr.GetBoolean(1);
                    }

                    var nextQty = itemId == Guid.Empty
                        ? 1
                        : qty + 1;

                    if (trackInv && nextQty > onHand)
                    {
                        await transaction.RollbackAsync();

                        return new
                        {
                            success = false,
                            message = onHand <= 0
                                ? "This product is out of stock."
                                : $"Only {onHand} unit(s) available in stock."
                        };
                    }

                    if (itemId == Guid.Empty)
                    {
                        decimal price = 0;
                        decimal discountPrice = 0;

                        using (var cmd = new NpgsqlCommand(@"
                    SELECT
                        price,
                        COALESCE(discountprice,0)
                    FROM products
                    WHERE id=@pid",
                            conn,
                            transaction))
                        {
                            cmd.Parameters.AddWithValue("@pid", model.ProductId);

                            using var rdr = await cmd.ExecuteReaderAsync();

                            if (await rdr.ReadAsync())
                            {
                                price = rdr.GetDecimal(0);
                                discountPrice = rdr.GetDecimal(1);
                            }
                        }

                        string insert = @"
                INSERT INTO cart_items
                (
                    cart_id,
                    product_id,
                    quantity,
                    price,
                    discountprice
                )
                VALUES
                (
                    @cid,
                    @pid,
                    1,
                    @price,
                    @discountprice
                )";

                        using var cmdInsert =
                            new NpgsqlCommand(insert, conn, transaction);

                        cmdInsert.Parameters.AddWithValue("@cid", cartId);
                        cmdInsert.Parameters.AddWithValue("@pid", model.ProductId);
                        cmdInsert.Parameters.AddWithValue("@price", price);
                        cmdInsert.Parameters.AddWithValue("@discountprice", discountPrice);

                        await cmdInsert.ExecuteNonQueryAsync();
                    }
                    else
                    {
                        string update = @"
                UPDATE cart_items
                SET quantity = quantity + 1
                WHERE id=@id";

                        using var cmdUpdate =
                            new NpgsqlCommand(update, conn, transaction);

                        cmdUpdate.Parameters.AddWithValue("@id", itemId);

                        await cmdUpdate.ExecuteNonQueryAsync();
                    }
                }
                // ============================
                // REMOVE
                // ============================
                else if (model.Action == "REMOVE")
                {
                    if (itemId == Guid.Empty)
                    {
                        return new
                        {
                            success = false,
                            message = "Item not in cart"
                        };
                    }

                    if (qty <= 1)
                    {
                        string delete =
                            @"DELETE FROM cart_items WHERE id=@id";

                        using var cmdDelete =
                            new NpgsqlCommand(delete, conn, transaction);

                        cmdDelete.Parameters.AddWithValue("@id", itemId);

                        await cmdDelete.ExecuteNonQueryAsync();
                    }
                    else
                    {
                        string update = @"
                UPDATE cart_items
                SET quantity = quantity - 1
                WHERE id=@id";

                        using var cmdUpdate =
                            new NpgsqlCommand(update, conn, transaction);

                        cmdUpdate.Parameters.AddWithValue("@id", itemId);

                        await cmdUpdate.ExecuteNonQueryAsync();
                    }
                }

                await transaction.CommitAsync();

                return new
                {
                    success = true,
                    message = "Cart updated successfully"
                };
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();

                return new
                {
                    success = false,
                    message = ex.Message
                };
            }
        }
    }
}