namespace elemechWisetrack.Models
{
    /// <summary>Query options for GET /api/products/list — multi-select filters + global search + pagination.</summary>
    public sealed class ProductListFilters
    {
        /// <summary>Repeat query key <c>brandIds</c>.</summary>
        public List<Guid>? BrandIds { get; set; }

        /// <summary>Repeat <c>colorIds</c>.</summary>
        public List<Guid>? ColorIds { get; set; }

        /// <summary>Repeat <c>sizeIds</c>.</summary>
        public List<Guid>? SizeIds { get; set; }

        /// <summary>Repeat <c>categoryIds</c>. Any depth: matches products in that category or under it (tree).</summary>
        public List<Guid>? CategoryIds { get; set; }

        /// <summary>Comma-separated GUIDs; merged with <see cref="BrandIds"/>.</summary>
        public string? Brands { get; set; }

        public string? Colors { get; set; }
        public string? Sizes { get; set; }
        public string? Categories { get; set; }

        /// <summary>Global text search.</summary>
        public string? Search { get; set; }

        /// <summary>Alias for <see cref="Search"/>.</summary>
        public string? Q { get; set; }

        // -------- Pagination --------

        /// <summary>
        /// Opaque cursor returned by a previous page (<c>nextCursor</c>). When provided,
        /// the server uses keyset pagination against (createddate, id) and completely
        /// ignores <see cref="Page"/>. This is the recommended mode for large datasets.
        /// </summary>
        public string? Cursor { get; set; }

        /// <summary>Maximum rows to return per page. Clamped to [1, 100]. Default 50.</summary>
        public int? PageSize { get; set; }

        /// <summary>1-based page number (offset pagination fallback). Only used when no cursor is supplied.</summary>
        public int? Page { get; set; }

        /// <summary>
        /// When true, also returns a total-count alongside the rows. Expensive on very
        /// large tables — keep off for the storefront catalog, switch on for admin lists.
        /// </summary>
        public bool IncludeTotal { get; set; } = false;
    }
}
