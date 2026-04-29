using elemechWisetrack.BusinessLayer;
using elemechWisetrack.Models;
using elemechWisetrack.others;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using System.Text.Json;
using System.Text;

namespace elemechWisetrack.Controllers
{
    [ApiController]
    [Route("api/orders")]
    [Authorize]
    public class OrdersController : ControllerBase
    {
        private readonly IBusinessLayer _businessLayer;
        private readonly IEmailService _emailService;
        public OrdersController(IBusinessLayer businessLayer, IEmailService emailService)
        {
            this._businessLayer = businessLayer;
            _emailService = emailService;
        }

        [HttpPost("checkout")]
        public async Task<IActionResult> GetCheckoutDetails([FromBody] CheckoutRequest model)
        {
            string email = User.FindFirst(ClaimTypes.Email)?.Value ??
                           User.FindFirst("email")?.Value ??
                           User.FindFirst("UserName")?.Value;

            if (string.IsNullOrEmpty(email))
                return Unauthorized();

            var result = await _businessLayer.GetCheckoutDetails(email, model.CouponCode);

            return Ok(result);
        }

        [HttpPost("create")]
        public async Task<IActionResult> Create(CreateOrderModel model)
        {
            string email = User.FindFirst(ClaimTypes.Email)?.Value ??
                           User.FindFirst("email")?.Value ??
                           User.FindFirst("UserName")?.Value;

            if (string.IsNullOrWhiteSpace(email) && !string.IsNullOrWhiteSpace(model?.Email))
                email = model.Email;

            if (string.IsNullOrEmpty(email))
                return Unauthorized();

            var result = await _businessLayer.CreateOrder(email, model);
            if (TryReadSuccess(result) && TryReadString(result, "orderId", out var orderId))
            {
                var details = await GetOrderDetailsForEmail(email, orderId);
                await _emailService.SendAsync(
                    email,
                    "Order placed successfully",
                    BuildOrderPlacedHtml(orderId, details));
            }
            return Ok(result);
        }

        [HttpPost("verify")]
        public async Task<IActionResult> Verify(RazorpayVerifyModel model)
        {
            var result = await _businessLayer.VerifyPayment(model);
            if (TryReadSuccess(result))
            {
                var customerEmail = TryReadString(result, "customerEmail", out var ce) ? ce : "";
                var orderId = TryReadString(result, "orderId", out var oid) ? oid : model.OrderId?.ToString() ?? "";
                if (string.IsNullOrWhiteSpace(customerEmail))
                {
                    customerEmail = User.FindFirst(ClaimTypes.Email)?.Value ??
                                    User.FindFirst("email")?.Value ??
                                    User.FindFirst("UserName")?.Value ??
                                    model.Email ??
                                    "";
                }

                if (!string.IsNullOrWhiteSpace(customerEmail))
                {
                    var details = await GetOrderDetailsForEmail(customerEmail, orderId);
                    await _emailService.SendAsync(
                        customerEmail,
                        "Payment successful - order confirmed",
                        BuildPaymentConfirmedHtml(orderId, details));
                }
            }
            return Ok(result);
        }

        [HttpGet("orders-history")]
        public async Task<IActionResult> GetOrders()
        {
            string email = User.FindFirst(ClaimTypes.Email)?.Value ??
                                   User.FindFirst("email")?.Value ??
                                   User.FindFirst("UserName")?.Value;

            var data = await _businessLayer.GetUserOrders(email);

            return Ok(data);
        }

        [HttpGet("my-orders")]
        public async Task<IActionResult> GetMyOrders()
        {
            string email = User.FindFirst(ClaimTypes.Email)?.Value ??
                                   User.FindFirst("email")?.Value ??
                                   User.FindFirst("UserName")?.Value;
            string role = User.FindFirst(ClaimTypes.Role)?.Value ??
                          User.FindFirst("role")?.Value ??
                          User.FindFirst("Role")?.Value ??
                          User.FindFirst("sourcetype")?.Value ??
                          User.FindFirst("SourceType")?.Value;

            if (string.IsNullOrEmpty(email))
            {
                return Unauthorized(new { success = false, message = "Invalid token" });
            }

            var result = await _businessLayer.GetMyOrders(email, role);

            return Ok(result);
        }

        [HttpPost("cancel/{orderId}")]
        public async Task<IActionResult> CancelOrder(Guid orderId)
        {
            string email = User.FindFirst(ClaimTypes.Email)?.Value ??
                                   User.FindFirst("email")?.Value ??
                                   User.FindFirst("UserName")?.Value;

            if (string.IsNullOrEmpty(email))
                return Unauthorized();

            var result = await _businessLayer.CancelOrder(email, orderId);

            return Ok(result);
        }

        [HttpPost("exchange")]
        public async Task<IActionResult> RequestExchange(ExchangeRequestModel model)
        {
            string email = User.FindFirst(ClaimTypes.Email)?.Value ??
                                   User.FindFirst("email")?.Value ??
                                   User.FindFirst("UserName")?.Value;

            if (string.IsNullOrEmpty(email))
                return Unauthorized();

            var result = await _businessLayer.RequestExchange(email, model);

            return Ok(result);
        }

        [HttpGet("exchange-list")]
        public async Task<IActionResult> GetMyExchangeRequests()
        {
            string email = User.FindFirst(ClaimTypes.Email)?.Value ??
                                   User.FindFirst("email")?.Value ??
                                   User.FindFirst("UserName")?.Value;

            if (string.IsNullOrEmpty(email))
                return Unauthorized();

            var result = await _businessLayer.GetExchangeRequests(email, false);

            return Ok(result);
        }

        [HttpPost("admin/exchange/update-status")]
        public async Task<IActionResult> UpdateExchangeStatus(UpdateExchangeStatusModel model)
        {
            var result = await _businessLayer.UpdateExchangeStatus(model);
            return Ok(result);
        }

        [HttpPost("exchange/pickup")]
        public async Task<IActionResult> SchedulePickup(PickupRequestModel model)
        {
            var result = await _businessLayer.SchedulePickup(model);
            return Ok(result);
        }

        [HttpPost("exchange/complete/{exchangeId}")]
        public async Task<IActionResult> CompleteExchange(Guid exchangeId)
        {
            var result = await _businessLayer.CompleteExchange(exchangeId);
            return Ok(result);
        }

        [HttpPost("exchange/pickup-status")]
        public async Task<IActionResult> UpdatePickupStatus([FromBody] PickupStatusUpdateModel model)
        {
            var result = await _businessLayer.UpdatePickupStatus(model.ExchangeId, model.Status);
            return Ok(result);
        }

        [HttpPost("update-order-status")]
        public async Task<IActionResult> UpdateOrderStatus(UpdateOrderStatusModel model)
        {
            var email = User.FindFirst(ClaimTypes.Email)?.Value ??
                                   User.FindFirst("email")?.Value ??
                                   User.FindFirst("UserName")?.Value; // or from JWT claim

            model.UpdatedByEmail = email;

            var result = await _businessLayer.UpdateOrderStatus(model);
            if (TryReadSuccess(result))
            {
                var customerEmail = TryReadString(result, "customerEmail", out var ce) ? ce : "";
                var status = TryReadString(result, "status", out var st) ? st : model.Status;
                var orderId = TryReadString(result, "orderId", out var oid) ? oid : model.OrderId.ToString();
                if (!string.IsNullOrWhiteSpace(customerEmail))
                {
                    var details = await GetOrderDetailsForEmail(customerEmail, orderId);
                    await _emailService.SendAsync(
                        customerEmail,
                        "Order status updated",
                        BuildStatusUpdatedHtml(orderId, status, details));
                }
            }
            return Ok(result);
        }

        [HttpGet("track-order/{orderId}")]
        public async Task<IActionResult> TrackOrder(Guid orderId)
        {
            var result = await _businessLayer.TrackOrder(orderId);
            return Ok(result);
        }

        [HttpGet("order-details/{orderId}")]
        public async Task<IActionResult> GetOrderDetails(Guid orderId)
        {
            var email = User.FindFirst(ClaimTypes.Email)?.Value ??
                                   User.FindFirst("email")?.Value ??
                                   User.FindFirst("UserName")?.Value; // or claim

            var result = await _businessLayer.GetOrderDetails(email, orderId);
            return Ok(result);
        }

        private static bool TryReadSuccess(object? result)
        {
            if (result == null) return false;
            try
            {
                using var json = JsonDocument.Parse(JsonSerializer.Serialize(result));
                if (json.RootElement.TryGetProperty("success", out var successEl))
                {
                    return successEl.ValueKind == JsonValueKind.True ||
                           (successEl.ValueKind == JsonValueKind.String &&
                            bool.TryParse(successEl.GetString(), out var b) && b);
                }
            }
            catch { }
            return false;
        }

        private static bool TryReadString(object? result, string property, out string value)
        {
            value = string.Empty;
            if (result == null) return false;
            try
            {
                using var json = JsonDocument.Parse(JsonSerializer.Serialize(result));
                if (json.RootElement.TryGetProperty(property, out var el))
                {
                    value = el.ToString() ?? string.Empty;
                    return !string.IsNullOrWhiteSpace(value);
                }
            }
            catch { }
            return false;
        }

        private async Task<JsonElement?> GetOrderDetailsForEmail(string email, string orderIdText)
        {
            if (!Guid.TryParse(orderIdText, out var orderId))
            {
                return null;
            }

            var detailResult = await _businessLayer.GetOrderDetails(email, orderId);
            if (!TryReadSuccess(detailResult))
            {
                return null;
            }

            try
            {
                using var json = JsonDocument.Parse(JsonSerializer.Serialize(detailResult));
                if (json.RootElement.TryGetProperty("order", out var order))
                {
                    return order.Clone();
                }
            }
            catch
            {
            }

            return null;
        }

        private string BuildOrderPlacedHtml(string orderId, JsonElement? order)
        {
            var sb = new StringBuilder();
            sb.Append("<h2>Thank you for your order</h2>");
            sb.Append($"<p>Your order has been placed successfully.</p><p><b>Order ID:</b> {orderId}</p>");
            AppendOrderDetailsHtml(sb, order);
            return sb.ToString();
        }

        private string BuildPaymentConfirmedHtml(string orderId, JsonElement? order)
        {
            var sb = new StringBuilder();
            sb.Append("<h2>Payment Successful</h2>");
            sb.Append($"<p>Your payment was successful and your order is confirmed.</p><p><b>Order ID:</b> {orderId}</p>");
            AppendOrderDetailsHtml(sb, order);
            return sb.ToString();
        }

        private string BuildStatusUpdatedHtml(string orderId, string status, JsonElement? order)
        {
            var sb = new StringBuilder();
            sb.Append("<h2>Order Status Updated</h2>");
            sb.Append($"<p>Your order status has been updated.</p><p><b>Order ID:</b> {orderId}</p><p><b>New Status:</b> {status}</p>");
            AppendOrderDetailsHtml(sb, order);
            return sb.ToString();
        }

        private void AppendOrderDetailsHtml(StringBuilder sb, JsonElement? order)
        {
            if (!order.HasValue || order.Value.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            var addressBlock = BuildAddressBlock(order.Value);
            if (!string.IsNullOrWhiteSpace(addressBlock))
            {
                sb.Append("<h3>Delivery Address</h3>");
                sb.Append(addressBlock);
            }

            var itemsTable = BuildItemsTable(order.Value);
            if (!string.IsNullOrWhiteSpace(itemsTable))
            {
                sb.Append("<h3>Ordered Items</h3>");
                sb.Append(itemsTable);
            }
        }

        private string BuildAddressBlock(JsonElement order)
        {
            if (!order.TryGetProperty("Address", out var addr) || addr.ValueKind != JsonValueKind.Object)
            {
                return string.Empty;
            }

            var name = GetJsonString(addr, "Name");
            var phone = GetJsonString(addr, "Phone");
            var line1 = GetJsonString(addr, "AddressLine1");
            var line2 = GetJsonString(addr, "AddressLine2");
            var city = GetJsonString(addr, "City");
            var state = GetJsonString(addr, "State");
            var pincode = GetJsonString(addr, "Pincode");

            var sb = new StringBuilder("<p style='margin:0'>");
            if (!string.IsNullOrWhiteSpace(name)) sb.Append($"{name}<br/>");
            if (!string.IsNullOrWhiteSpace(phone)) sb.Append($"{phone}<br/>");
            if (!string.IsNullOrWhiteSpace(line1)) sb.Append($"{line1}<br/>");
            if (!string.IsNullOrWhiteSpace(line2)) sb.Append($"{line2}<br/>");

            var cityStatePin = $"{city} {state} {pincode}".Trim();
            if (!string.IsNullOrWhiteSpace(cityStatePin)) sb.Append($"{cityStatePin}<br/>");
            sb.Append("</p>");
            return sb.ToString();
        }

        private string BuildItemsTable(JsonElement order)
        {
            if (!order.TryGetProperty("Items", out var items) || items.ValueKind != JsonValueKind.Array || items.GetArrayLength() == 0)
            {
                return string.Empty;
            }

            var sb = new StringBuilder();
            sb.Append("<table style='border-collapse:collapse;width:100%;max-width:720px'>");
            sb.Append("<thead><tr>");
            sb.Append("<th style='text-align:left;border:1px solid #ddd;padding:8px'>Image</th>");
            sb.Append("<th style='text-align:left;border:1px solid #ddd;padding:8px'>Product</th>");
            sb.Append("<th style='text-align:left;border:1px solid #ddd;padding:8px'>Qty</th>");
            sb.Append("<th style='text-align:left;border:1px solid #ddd;padding:8px'>Price</th>");
            sb.Append("</tr></thead><tbody>");

            foreach (var item in items.EnumerateArray())
            {
                var name = GetJsonString(item, "ProductName");
                var qty = GetJsonString(item, "Quantity");
                var price = GetJsonString(item, "Price");
                var image = ResolveImageUrl(GetJsonString(item, "ProductImage"));

                sb.Append("<tr>");
                sb.Append("<td style='border:1px solid #ddd;padding:8px'>");
                if (!string.IsNullOrWhiteSpace(image))
                {
                    sb.Append($"<img src='{image}' alt='product' width='60' height='60' style='object-fit:cover;border-radius:6px'/>");
                }
                else
                {
                    sb.Append("-");
                }
                sb.Append("</td>");
                sb.Append($"<td style='border:1px solid #ddd;padding:8px'>{name}</td>");
                sb.Append($"<td style='border:1px solid #ddd;padding:8px'>{qty}</td>");
                sb.Append($"<td style='border:1px solid #ddd;padding:8px'>{price}</td>");
                sb.Append("</tr>");
            }

            sb.Append("</tbody></table>");
            return sb.ToString();
        }

        private string GetJsonString(JsonElement obj, string prop)
        {
            if (!obj.TryGetProperty(prop, out var el))
            {
                return string.Empty;
            }

            return el.ValueKind switch
            {
                JsonValueKind.String => el.GetString() ?? string.Empty,
                JsonValueKind.Number => el.ToString(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                _ => string.Empty
            };
        }

        private string ResolveImageUrl(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            if (raw.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                raw.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return raw;
            }

            var s3Base = HttpContext?.RequestServices
                ?.GetService<IConfiguration>()?["S3:PublicBaseUrl"] ?? "https://api.workarya.com";

            if (raw.StartsWith("/"))
            {
                return s3Base.TrimEnd('/') + raw;
            }

            return s3Base.TrimEnd('/') + "/" + raw;
        }
    }
}
