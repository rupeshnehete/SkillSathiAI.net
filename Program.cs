using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using SkillSathiAPI.Data;
using SkillSathiAPI.Entities;
using SkillSathiAPI.Services;

var builder = WebApplication.CreateBuilder(args);

// DB Setup: SQL Server on Windows, SQLite on Mac/Linux
if (System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows))
{
    builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlServer(builder.Configuration.GetConnectionString("SqlServerConnection")));
}
else
{
    builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection")));
}

// Identity Setup
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    // Password Settings
    options.Password.RequiredLength = 8;
    options.Password.RequireDigit = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireNonAlphanumeric = true;
    options.Password.RequiredUniqueChars = 1;

    // User Settings
    options.User.RequireUniqueEmail = true;

    // Lockout
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
})
.AddEntityFrameworkStores<AppDbContext>()
.AddDefaultTokenProviders();

// Authentication Setup
var jwtSettings = builder.Configuration.GetSection("Jwt");
var keyBytes = Encoding.UTF8.GetBytes(jwtSettings["Key"] ?? "SkillSathiAISecretSuperSecureKey1234567890!");

builder.Services.AddAuthentication(o => {
    o.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    o.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
}).AddJwtBearer(o => {
    o.TokenValidationParameters = new TokenValidationParameters {
        ValidateIssuer = true, ValidateAudience = true, ValidateLifetime = true, ValidateIssuerSigningKey = true,
        ValidIssuer = jwtSettings["Issuer"] ?? "SkillSathiAPI", ValidAudience = jwtSettings["Audience"] ?? "SkillSathiClient",
        IssuerSigningKey = new SymmetricSecurityKey(keyBytes), ClockSkew = TimeSpan.Zero
    };
    o.Events = new JwtBearerEvents {
        OnMessageReceived = c => {
            var token = c.Request.Query["access_token"];
            if (!string.IsNullOrEmpty(token) && c.Request.Path.StartsWithSegments("/r")) c.Token = token;
            return Task.CompletedTask;
        }
    };
});

builder.Services.AddSignalR();
builder.Services.AddCors(o => o.AddPolicy("AllowReactApp", p => p.WithOrigins("http://localhost:5173", "http://localhost:3000").AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
builder.Services.AddHttpClient<GeminiService>();
builder.Services.AddScoped<EmailService>();
builder.Services.AddControllersWithViews();
builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSwaggerGen(o => {
    o.SwaggerDoc("v1", new OpenApiInfo { Title = "SkillSathi AI API", Version = "v1" });
    o.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme {
        Description = "Bearer {token}", Name = "Authorization", In = ParameterLocation.Header, Type = SecuritySchemeType.ApiKey, Scheme = "Bearer"
    });
    o.AddSecurityRequirement(new OpenApiSecurityRequirement {
        { new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }, new List<string>() }
    });
});

var app = builder.Build();

// Auto seed
using (var scope = app.Services.CreateScope())
{
    try {
        var services = scope.ServiceProvider;
        await DbSeeder.SeedDataAsync(services.GetRequiredService<AppDbContext>(), services.GetRequiredService<UserManager<ApplicationUser>>());
    } catch (Exception ex) {
        app.Logger.LogError(ex, "Seeding error");
    }
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c => c.SwaggerEndpoint("/swagger/v1/swagger.json", "SkillSathi AI API v1"));
}

app.UseCors("AllowReactApp");
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}");
app.MapHub<SkillSathiAPI.Hubs.ChatHub>("/r/chat");
app.MapHub<SkillSathiAPI.Hubs.NotificationHub>("/r/notifications");

app.Run();
