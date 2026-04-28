using elemechWisetrack.BusinessLayer;
using elemechWisetrack.Models;
using elemechWisetrack.others;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using System.Text.Json;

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
                await _emailService.SendAsync(
                    email,
                    "Order placed successfully",
                    $"<p>Your order has been placed successfully.</p><p>Order ID: <b>{orderId}</b></p>");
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
                    await _emailService.SendAsync(
                        customerEmail,
                        "Payment successful - order confirmed",
                        $"<p>Your payment was successful and your order is confirmed.</p><p>Order ID: <b>{orderId}</b></p>");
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
                    await _emailService.SendAsync(
                        customerEmail,
                        "Order status updated",
                        $"<p>Your order status has been updated.</p><p>Order ID: <b>{orderId}</b></p><p>New Status: <b>{status}</b></p>");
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
    }
}
