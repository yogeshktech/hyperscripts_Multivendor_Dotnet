using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using OfficeOpenXml;
using elemechWisetrack.Data;
using elemechWisetrack.Areas.Identity.Data;
using elemechWisetrack.BusinessLayer;
using elemechWisetrack.DataBaseLayer;
using elemechWisetrack.UserManager;
using CareerCracker.S3Services;
using elemechWisetrack.others;

var builder = WebApplication.CreateBuilder(args);

S3StorageHelper.Initialize(builder.Configuration);

// ======================================================
// 1️⃣ Database
// ======================================================
var connectionString = builder.Configuration.GetConnectionString("AppDbContextConnection")
    ?? throw new InvalidOperationException("Connection string not found.");

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString));

// ======================================================
// 2️⃣ Identity
// ======================================================
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.SignIn.RequireConfirmedAccount = false;
})
.AddEntityFrameworkStores<AppDbContext>()
.AddDefaultTokenProviders()
.AddDefaultUI();
// Excel reader package

ExcelPackage.License.SetNonCommercialPersonal("Praveen Babu");

// ======================================================
// 3️⃣ JWT Authentication (FIXED)
// ======================================================
var jwt = builder.Configuration.GetSection("Jwt");
var jwtKey = Encoding.UTF8.GetBytes(jwt["Key"]);

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.RequireHttpsMetadata = false;
    options.SaveToken = true;

    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,

        ValidIssuer = jwt["Issuer"],
        ValidAudience = jwt["Audience"],
        IssuerSigningKey = new SymmetricSecurityKey(jwtKey)
    };
});

// ======================================================
// 4️⃣ Authorization
// ======================================================
builder.Services.AddAuthorization();

// ======================================================
// 5️⃣ MVC + Razor
// ======================================================
builder.Services.AddControllersWithViews();
builder.Services.AddRazorPages();

// ======================================================
// 6️⃣ Dependency Injection
// ======================================================
builder.Services.AddScoped<IBusinessLayer, BusinessLayer>();
builder.Services.AddScoped<IDataBaseLayer, DataBaseLayer>();
builder.Services.AddScoped<IApplicationUserManagement, ApplicationUserManagement>();
builder.Services.AddScoped<IEmailService, EmailService>();

// ======================================================
// 7️⃣ CORS (MUST BE BEFORE AUTH)
// ======================================================
builder.Services.AddCors(options =>
{
    options.AddPolicy("CorsPolicy", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

var app = builder.Build();

// ======================================================
// 8️⃣ DB Migrations + Master Initializer
// ======================================================
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;

    var db = services.GetRequiredService<AppDbContext>();
    try { db.Database.Migrate(); }
    catch { }

    var master = services.GetRequiredService<IApplicationUserManagement>();
    await master.MasterConfiguration();
}

// ======================================================
// 9️⃣ Middleware
// ======================================================
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();

// Must come first
app.UseCors("CorsPolicy");

// Authentication → Authorization
app.UseAuthentication();
app.UseAuthorization();

//app.MapStaticAssets();

// Public files stored in MinIO: URLs are https://api.../multivendor/{bucketPrefix}/... — stream from S3 here
app.MapGet("/multivendor/{**key}", async (string key, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(key))
        return Results.BadRequest();

    var file = await S3StorageHelper.TryDownloadObjectByKeyAsync(key, ct);
    if (file == null)
        return Results.NotFound();

    return Results.File(file.Value.Bytes, file.Value.ContentType, enableRangeProcessing: false);
}).AllowAnonymous();

// Default route
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.MapRazorPages();

app.Run();
