using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using TimeManagementSystem.Services;
using System.Text;
using System.Linq;

using DotNetEnv;

// 1. Load environment variables
DotNetEnv.Env.Load(".env");

// 2. Create application builder
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHealthChecks();

// 3. Register API controllers
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();

// 4. Register Data Protection for encrypting TOTP secrets
builder.Services
    .AddDataProtection()
    .SetApplicationName("WorkTrack");

// 5. Configure Swagger with JWT Bearer authentication
builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Enter your JWT token here."
    });

    options.AddSecurityRequirement(document =>
        new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference("Bearer", document)] = []
        });
});

// 6. Register OpenAPI and application services
builder.Services.AddOpenApi();
builder.Services.AddScoped<EmailService>();


// 7. Configure CORS
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        policy.WithOrigins(
            "https://witty-cliff-0c1460a00.6.azurestaticapps.net/login.html"
        )
        .AllowAnyHeader()
        .AllowAnyMethod();
    });
});

// 8. Read JWT configuration
var jwtKey = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException(
        "JWT key is missing. Check Jwt__Key in your .env file.");

var jwtIssuer = builder.Configuration["Jwt:Issuer"]
    ?? throw new InvalidOperationException(
        "JWT issuer is missing. Check Jwt__Issuer in your .env file.");

var jwtAudience = builder.Configuration["Jwt:Audience"]
    ?? throw new InvalidOperationException(
        "JWT audience is missing. Check Jwt__Audience in your .env file.");

// 9. Validate JWT key
if (Encoding.UTF8.GetByteCount(jwtKey) < 32)
{
    throw new InvalidOperationException(
        "JWT key must be at least 32 bytes long.");
}

// 10. Configure JWT authentication
builder.Services.AddAuthentication(
    JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters =
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,

                ValidIssuer = jwtIssuer,
                ValidAudience = jwtAudience,

                IssuerSigningKey = new SymmetricSecurityKey(
                    Encoding.UTF8.GetBytes(jwtKey)),

                ClockSkew = TimeSpan.Zero
            };

        // Reject temporary 2FA challenge tokens from normal APIs.
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = context =>
            {
                string? tokenUse = context.Principal?
                    .FindFirst("token_use")?.Value;

                if (tokenUse == "2fa_challenge")
                {
                    context.Fail(
                        "A 2FA challenge token cannot access protected APIs.");
                }

                return Task.CompletedTask;
            }
        };
    });

// 11. Configure authorization
builder.Services.AddAuthorization();

// 12. Build application
var app = builder.Build();

// 13. Enable Swagger
app.UseSwagger();
app.UseSwaggerUI();

// 14. OpenAPI in Development
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// 15. Enable default HTML page
app.UseDefaultFiles();

// 16. Serve frontend files
app.UseStaticFiles();

// 17. Enable CORS
app.UseCors("AllowFrontend");

// 18. Enable authentication
app.UseAuthentication();

// 19. Enable authorization
app.UseAuthorization();

// 20. Map API controllers
app.MapControllers();

// 21. Temporary route diagnostic
app.MapGet("/debug/routes", () =>
{
    var sources = app.Services
        .GetRequiredService<IEnumerable<EndpointDataSource>>();

    var routes = sources
        .SelectMany(source => source.Endpoints)
        .OfType<RouteEndpoint>()
        .Select(endpoint => new
        {
            Route = endpoint.RoutePattern.RawText,
            Methods = endpoint.Metadata
                .GetMetadata<HttpMethodMetadata>()?.HttpMethods
        });

    return Results.Ok(routes);
});
app.MapGet("/health", () =>
    Results.Ok("Healthy"));
// 22. Run application
app.Run();
