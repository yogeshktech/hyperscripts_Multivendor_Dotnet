using System.Text.Json;
using elemechWisetrack.BusinessLayer;
using elemechWisetrack.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace elemechWisetrack.Controllers;

[ApiController]
[Route("api/home")]
public class HomeApiController : ControllerBase
{
    private readonly IBusinessLayer _businessLayer;

    public HomeApiController(IBusinessLayer businessLayer)
    {
        _businessLayer = businessLayer;
    }

    [HttpGet("display")]
    [AllowAnonymous]
    public async Task<IActionResult> GetHomeDisplay()
    {
        var bannersTask = _businessLayer.GetBanners();
        var categoriesTask = _businessLayer.GetCategoryTree();
        var brandsTask = _businessLayer.GetBrands();
        var productsTask = _businessLayer.GetProductsFiltered(null, null, null, null, null);

        await Task.WhenAll(bannersTask, categoriesTask, brandsTask, productsTask);

        // Homepage needs up to 14 banner slots: 7 hero + 2 mid + 1 mega + 4 offer.
        // We keep a little headroom (25) so future layout tweaks don't truncate.
        var banners = FilterActiveBanners(await bannersTask).Take(25).ToList();
        var categories = BuildHomeCategories(await categoriesTask).Take(20).ToList();
        var brands = BuildActiveBrands(await brandsTask).Take(20).ToList();
        var allProducts = BuildHomeProducts(await productsTask);

        var featuredProducts = allProducts.Where(p => p.IsFeatured).Take(16).ToList();
        var latestProducts = allProducts
            .OrderByDescending(p => p.CreatedTime ?? DateTime.MinValue)
            .Take(16)
            .ToList();
        var flashSaleProducts = allProducts
            .Where(p => p.DiscountPrice.HasValue && p.DiscountPrice.Value > 0 && p.DiscountPrice.Value < p.Price)
            .Take(16)
            .ToList();

        return Ok(new
        {
            success = true,
            message = "Home page data fetched successfully",
            data = new
            {
                banners,
                categories,
                brands,
                featuredProducts,
                latestProducts,
                flashSaleProducts
            }
        });
    }

    private static IEnumerable<object> FilterActiveBanners(object bannersObject)
    {
        var rows = ExtractArray(bannersObject);
        foreach (var row in rows)
        {
            if (!TryGetBool(row, "isActive", true))
            {
                continue;
            }

            yield return new
            {
                id = TryGetGuid(row, "id"),
                title = TryGetString(row, "title"),
                image = TryGetString(row, "image"),
                link = TryGetString(row, "link")
            };
        }
    }

    private static IEnumerable<object> BuildHomeCategories(List<CategoryTreeDto> categoryTree)
    {
        foreach (var node in FlattenCategories(categoryTree))
        {
            if (!node.IsActive)
            {
                continue;
            }

            yield return new
            {
                id = node.Id,
                name = node.Name,
                slug = node.Slug,
                image = node.Image,
                parentId = node.ParentId
            };
        }
    }

    private static IEnumerable<CategoryTreeDto> FlattenCategories(IEnumerable<CategoryTreeDto> nodes)
    {
        foreach (var node in nodes)
        {
            yield return node;
            foreach (var child in FlattenCategories(node.Children))
            {
                yield return child;
            }
        }
    }

    private static IEnumerable<object> BuildActiveBrands(object brandsObject)
    {
        var rows = ExtractArray(brandsObject);
        foreach (var row in rows)
        {
            if (!TryGetBool(row, "isActive", true))
            {
                continue;
            }

            yield return new
            {
                id = TryGetGuid(row, "id"),
                name = TryGetString(row, "name"),
                slug = TryGetString(row, "slug"),
                logo = TryGetString(row, "logo")
            };
        }
    }

    private static List<HomeProductCard> BuildHomeProducts(object productsObject)
    {
        var rows = ExtractDataArray(productsObject);
        var products = new List<HomeProductCard>();

        foreach (var row in rows)
        {
            if (!TryGetBool(row, "isactive", true))
            {
                continue;
            }

            products.Add(new HomeProductCard
            {
                Id = TryGetGuid(row, "id"),
                Name = TryGetString(row, "name"),
                Slug = TryGetString(row, "slug"),
                MainImage = TryGetString(row, "mainimage"),
                Price = TryGetDecimal(row, "price"),
                DiscountPrice = TryGetNullableDecimal(row, "discountprice"),
                CategoryName = TryGetString(row, "categoryname"),
                BrandName = TryGetString(row, "brandname"),
                IsFeatured = TryGetBool(row, "isfeatured", false),
                CreatedTime = TryGetNullableDateTime(row, "createdtime")
            });
        }

        return products;
    }

    private static List<JsonElement> ExtractDataArray(object source)
    {
        var root = JsonSerializer.SerializeToElement(source);
        if (root.ValueKind == JsonValueKind.Object &&
            root.TryGetProperty("data", out var dataNode) &&
            dataNode.ValueKind == JsonValueKind.Array)
        {
            return dataNode.EnumerateArray().Select(x => x.Clone()).ToList();
        }

        return root.ValueKind == JsonValueKind.Array
            ? root.EnumerateArray().Select(x => x.Clone()).ToList()
            : [];
    }

    private static List<JsonElement> ExtractArray(object source)
    {
        var root = JsonSerializer.SerializeToElement(source);
        return root.ValueKind == JsonValueKind.Array
            ? root.EnumerateArray().Select(x => x.Clone()).ToList()
            : [];
    }

    private static bool TryGetBool(JsonElement row, string key, bool defaultValue)
    {
        if (!TryGetPropertyIgnoreCase(row, key, out var value))
        {
            return defaultValue;
        }

        if (value.ValueKind == JsonValueKind.True || value.ValueKind == JsonValueKind.False)
        {
            return value.GetBoolean();
        }

        if (value.ValueKind == JsonValueKind.String && bool.TryParse(value.GetString(), out var parsed))
        {
            return parsed;
        }

        return defaultValue;
    }

    private static string? TryGetString(JsonElement row, string key)
    {
        if (!TryGetPropertyIgnoreCase(row, key, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : value.ToString();
    }

    private static Guid? TryGetGuid(JsonElement row, string key)
    {
        var raw = TryGetString(row, key);
        return Guid.TryParse(raw, out var parsed) ? parsed : null;
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement row, string key, out JsonElement value)
    {
        if (row.ValueKind != JsonValueKind.Object)
        {
            value = default;
            return false;
        }

        if (row.TryGetProperty(key, out value))
        {
            return true;
        }

        foreach (var prop in row.EnumerateObject())
        {
            if (string.Equals(prop.Name, key, StringComparison.OrdinalIgnoreCase))
            {
                value = prop.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private static decimal TryGetDecimal(JsonElement row, string key)
    {
        var raw = TryGetString(row, key);
        return decimal.TryParse(raw, out var parsed) ? parsed : 0m;
    }

    private static decimal? TryGetNullableDecimal(JsonElement row, string key)
    {
        var raw = TryGetString(row, key);
        return decimal.TryParse(raw, out var parsed) ? parsed : null;
    }

    private static DateTime? TryGetNullableDateTime(JsonElement row, string key)
    {
        var raw = TryGetString(row, key);
        return DateTime.TryParse(raw, out var parsed) ? parsed : null;
    }

    private sealed class HomeProductCard
    {
        public Guid? Id { get; set; }
        public string? Name { get; set; }
        public string? Slug { get; set; }
        public string? MainImage { get; set; }
        public decimal Price { get; set; }
        public decimal? DiscountPrice { get; set; }
        public string? CategoryName { get; set; }
        public string? BrandName { get; set; }
        public bool IsFeatured { get; set; }
        public DateTime? CreatedTime { get; set; }
    }
}
