using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Ledger.IntegrationTests;

/// <summary>
/// GET / returns a friendly API status payload instead of 404. The root
/// endpoint never queries the database, so unlike the LivePostgreSQL suites
/// these tests run in every environment; a placeholder connection string is
/// supplied (as in ApiEndpointTests' factory) only so service validation
/// passes in Development. Swagger UI is Development-only, so the
/// "documentation" field must appear there and be omitted elsewhere.
/// </summary>
public class RootEndpointTests
{
    private sealed class RootFactory : WebApplicationFactory<Program>
    {
        private const string PlaceholderConnectionString =
            "Host=localhost;Port=5432;Database=root_endpoint_unused;Username=unused;Password=unused";

        private readonly string _environment;

        public RootFactory(string environment)
        {
            _environment = environment;
            Environment.SetEnvironmentVariable(
                "ConnectionStrings__DefaultConnection", PlaceholderConnectionString);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(_environment);
            builder.UseSetting("ConnectionStrings:DefaultConnection", PlaceholderConnectionString);
        }
    }

    private static JsonDocument GetRoot(RootFactory factory)
    {
        using var client = factory.CreateClient();
        using var response = client.GetAsync("/").GetAwaiter().GetResult();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
        return JsonDocument.Parse(body);
    }

    [Fact]
    public void Root_InDevelopment_Returns200WithStatusAndSwaggerDocumentation()
    {
        using var factory = new RootFactory("Development");
        using var document = GetRoot(factory);
        var root = document.RootElement;

        Assert.Equal("Student Fee & Due Ledger API", root.GetProperty("name").GetString());
        Assert.Equal("running", root.GetProperty("status").GetString());
        Assert.Equal("Backend API is running successfully.", root.GetProperty("message").GetString());
        Assert.Equal("/health", root.GetProperty("health").GetString());
        // Swagger UI is enabled in Development.
        Assert.Equal("/swagger", root.GetProperty("documentation").GetString());
    }

    [Fact]
    public void Root_InProduction_OmitsDocumentation()
    {
        // Production refuses to start without explicit CORS origins.
        var previous = Environment.GetEnvironmentVariable("CORS_ALLOWED_ORIGINS");
        try
        {
            Environment.SetEnvironmentVariable("CORS_ALLOWED_ORIGINS", "https://example.com");
            using var factory = new RootFactory("Production");
            using var document = GetRoot(factory);
            var root = document.RootElement;

            Assert.Equal("Student Fee & Due Ledger API", root.GetProperty("name").GetString());
            Assert.Equal("running", root.GetProperty("status").GetString());
            Assert.Equal("/health", root.GetProperty("health").GetString());
            Assert.False(root.TryGetProperty("documentation", out _));
        }
        finally
        {
            Environment.SetEnvironmentVariable("CORS_ALLOWED_ORIGINS", previous);
        }
    }
}
