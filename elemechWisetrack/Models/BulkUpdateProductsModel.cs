using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace elemechWisetrack.Models
{
    /// <summary>
    /// Body for <c>POST /api/products/bulk-update</c>.
    /// Any numeric/bool field left null is skipped by the UPDATE, so the admin UI
    /// can send just the values it wants to change.
    /// </summary>
    public class BulkUpdateProductsModel
    {
        public List<string> ProductIds { get; set; } = new();

        public decimal? Price { get; set; }
        public decimal? DiscountPrice { get; set; }
        public int? StockQuantity { get; set; }
        public bool? IsActive { get; set; }
        public bool? IsFeatured { get; set; }

        /// <summary>
        /// Server-side scoping hint populated by the controller for vendor
        /// callers so the UPDATE only touches rows they own. It's never
        /// accepted from the request body to prevent privilege escalation.
        /// </summary>
        [JsonIgnore]
        public string? OwnerEmail { get; set; }
    }
}
