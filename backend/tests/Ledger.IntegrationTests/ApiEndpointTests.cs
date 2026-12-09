using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ledger.Api.Contracts;
using Ledger.Domain.Enums;
using Ledger.Domain.Services;
using Ledger.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Ledger.IntegrationTests;

/// <summary>
/// End-to-end API tests against a live PostgreSQL database (same
/// LEDGER_TEST_CONNECTION_STRING contract as ReceiptCounterIntegrationTests;
/// tests no-op when it is unset). Each test uses its own branch so receipt
/// numbering and daily totals are isolated.
/// </summary>
[Trait("Category", "LivePostgreSQL")]
public class ApiEndpointTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private sealed class ApiFactory : WebApplicationFactory<Program>
    {
        public ApiFactory(string connectionString)
        {
            // Ensure the minimal-hosting configuration in Program.cs picks up
            // the test database regardless of configuration-source ordering.
            Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", connectionString);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting(
                "ConnectionStrings:DefaultConnection",
                Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection"));
        }
    }

    private static string? GetConnectionStringOrNull()
    {
        var connectionString = Environment.GetEnvironmentVariable("LEDGER_TEST_CONNECTION_STRING");
        return string.IsNullOrWhiteSpace(connectionString) ? null : connectionString;
    }

    private static async Task<HttpClient?> CreateClientAsync()
    {
        var connectionString = GetConnectionStringOrNull();
        if (connectionString is null)
        {
            return null;
        }

        await using (var context = new LedgerDbContext(
            new DbContextOptionsBuilder<LedgerDbContext>().UseNpgsql(connectionString).Options))
        {
            await context.Database.MigrateAsync();
        }

        var factory = new ApiFactory(connectionString);
        return factory.CreateClient();
    }

    private static string UniqueCode(string prefix)
        => prefix + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    private static async Task<BranchResponse> CreateBranchAsync(HttpClient client)
    {
        var code = UniqueCode("B");
        var response = await client.PostAsJsonAsync(
            "/api/branches",
            new CreateBranchRequest("Test Branch " + code, code),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<BranchResponse>(JsonOptions))!;
    }

    private static async Task<CourseResponse> CreateCourseAsync(HttpClient client, Guid branchId, long feeAmount, string code)
    {
        var response = await client.PostAsJsonAsync(
            "/api/courses",
            new CreateCourseRequest(branchId, "Course " + code, code, feeAmount),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CourseResponse>(JsonOptions))!;
    }

    private static async Task<AdmissionResponse> AdmitAsync(
        HttpClient client, Guid branchId, IReadOnlyList<Guid> courseIds, decimal discountPercent = 0m)
    {
        var response = await client.PostAsJsonAsync(
            "/api/admissions",
            new CreateAdmissionRequest(branchId, "Test Student", courseIds, discountPercent),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AdmissionResponse>(JsonOptions))!;
    }

    private static async Task<PaymentResponse> PayAsync(
        HttpClient client, Guid branchId, Guid enrollmentId, long amount, DateTimeOffset? paidAtUtc = null)
    {
        var response = await client.PostAsJsonAsync(
            "/api/payments",
            new CreatePaymentRequest(enrollmentId, branchId, amount, PaymentMethod.Cash, "tester", null, paidAtUtc),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PaymentResponse>(JsonOptions))!;
    }

    [Fact]
    public async Task Branch_CreateThenDuplicateCode_Returns201Then409()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var code = UniqueCode("DUP");
        var first = await client.PostAsJsonAsync(
            "/api/branches", new CreateBranchRequest("Dup Branch", code), JsonOptions);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        var second = await client.PostAsJsonAsync(
            "/api/branches", new CreateBranchRequest("Dup Branch Again", code), JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Contains("application/problem+json", second.Content.Headers.ContentType?.ToString() ?? "");
    }

    [Fact]
    public async Task Branch_MissingName_Returns400WithFieldErrors()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var response = await client.PostAsJsonAsync(
            "/api/branches", new { code = UniqueCode("V") }, JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"errors\"", body);
        Assert.Contains("Name", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetUnknownBranch_Returns404ProblemDetails()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var response = await client.GetAsync($"/api/branches/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("application/problem+json", response.Content.Headers.ContentType?.ToString() ?? "");
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("Resource not found", body);
    }

    [Fact]
    public async Task Course_NegativeFee_Returns400()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var response = await client.PostAsJsonAsync(
            "/api/courses",
            new CreateCourseRequest(branch.Id, "Bad", UniqueCode("C"), -5L),
            JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Admission_SnapshotsFeesAndAppliesDiscountAwayFromZero()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var c1 = await CreateCourseAsync(client, branch.Id, 1000L, UniqueCode("C"));
        var c2 = await CreateCourseAsync(client, branch.Id, 250L, UniqueCode("C"));

        var admission = await AdmitAsync(client, branch.Id, [c1.Id, c2.Id], discountPercent: 5m);

        Assert.Equal(1250L, admission.Enrollment.TotalFeeAmount);
        Assert.Equal(63L, admission.Enrollment.DiscountAmount); // 62.5 -> 63 AwayFromZero
        Assert.Equal(1187L, admission.Enrollment.PayableAmount);
        Assert.Equal(2, admission.Enrollment.Courses.Count);
        Assert.Contains(admission.Enrollment.Courses, c => c.CourseId == c1.Id && c.FeeAmount == 1000L);
        Assert.Contains(admission.Enrollment.Courses, c => c.CourseId == c2.Id && c.FeeAmount == 250L);
    }

    [Fact]
    public async Task PaymentAndReversal_FullFlow_SecondReversalIs422()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var course = await CreateCourseAsync(client, branch.Id, 10000L, UniqueCode("C"));
        var admission = await AdmitAsync(client, branch.Id, [course.Id]);
        var enrollmentId = admission.Enrollment.Id;

        var p1 = await PayAsync(client, branch.Id, enrollmentId, 4000L);
        var p2 = await PayAsync(client, branch.Id, enrollmentId, 1000L);
        Assert.Equal(1L, p1.ReceiptNumber);
        Assert.Equal(2L, p2.ReceiptNumber);

        var reversalResponse = await client.PostAsJsonAsync(
            $"/api/payments/{p1.Id}/reversals",
            new CreateReversalRequest("Wrong amount", "manager-1"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, reversalResponse.StatusCode);
        var reversal = (await reversalResponse.Content.ReadFromJsonAsync<PaymentReversalResponse>(JsonOptions))!;
        Assert.Equal(4000L, reversal.Amount);

        var secondReversal = await client.PostAsJsonAsync(
            $"/api/payments/{p1.Id}/reversals",
            new CreateReversalRequest("Again", "manager-1"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, secondReversal.StatusCode);

        var fetched = await client.GetFromJsonAsync<PaymentResponse>($"/api/payments/{p1.Id}", JsonOptions);
        Assert.NotNull(fetched);
        Assert.True(fetched!.IsReversed);
        Assert.Equal(4000L, fetched.Amount); // original payment unchanged

        var details = await client.GetFromJsonAsync<StudentDetailsResponse>(
            $"/api/students/{admission.Student.Id}", JsonOptions);
        var balance = Assert.Single(details!.Enrollments);
        Assert.Equal(1000L, balance.NetPaidAmount); // 4000 reversed away, 1000 remains
        Assert.Equal(9000L, balance.OutstandingAmount);
    }

    [Fact]
    public async Task Payment_OnCancelledEnrollment_Returns422()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var course = await CreateCourseAsync(client, branch.Id, 10000L, UniqueCode("C"));
        var admission = await AdmitAsync(client, branch.Id, [course.Id]);

        var cancel = await client.PostAsync($"/api/enrollments/{admission.Enrollment.Id}/cancel", null);
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);

        var payment = await client.PostAsJsonAsync(
            "/api/payments",
            new CreatePaymentRequest(admission.Enrollment.Id, branch.Id, 100L, PaymentMethod.Cash, "tester"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, payment.StatusCode);
    }

    [Fact]
    public async Task DailyCollection_UsesDhakaBusinessDay_AndExcludesReversalsFromTotals()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var course = await CreateCourseAsync(client, branch.Id, 100000L, UniqueCode("C"));
        var admission = await AdmitAsync(client, branch.Id, [course.Id]);
        var enrollmentId = admission.Enrollment.Id;

        var todayDhaka = DhakaDay.GetDhakaDate(DateTimeOffset.UtcNow);
        var startUtc = DhakaDay.StartOfDayUtc(todayDhaka);

        await PayAsync(client, branch.Id, enrollmentId, 1000L, startUtc); // exactly at Dhaka midnight: inside
        await PayAsync(client, branch.Id, enrollmentId, 9999L, startUtc.AddTicks(-1)); // previous Dhaka day: outside
        var toReverse = await PayAsync(client, branch.Id, enrollmentId, 2000L, startUtc.AddHours(2));
        var reversal = await client.PostAsJsonAsync(
            $"/api/payments/{toReverse.Id}/reversals",
            new CreateReversalRequest("Correction", "manager-1"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, reversal.StatusCode);

        var dateText = todayDhaka.ToString("yyyy-MM-dd");
        var report = await client.GetFromJsonAsync<DailyCollectionResponse>(
            $"/api/reports/daily-collection?branchId={branch.Id}&date={dateText}", JsonOptions);

        Assert.NotNull(report);
        Assert.Equal(todayDhaka, report!.Date);
        Assert.Equal(startUtc, report.FromUtcInclusive);
        Assert.Equal(1000L, report.TotalCollectedAmount);
        Assert.Equal(1, report.PostedCount);
        Assert.Equal(1, report.ReversedCount);
        Assert.Equal(2000L, report.ReversedAmount);
        Assert.Equal(2, report.Payments.Count); // the in-day posted + the reversed one
    }

    [Fact]
    public async Task ConcurrentPayments_GetGaplessDistinctReceiptNumbers()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var course = await CreateCourseAsync(client, branch.Id, 100000L, UniqueCode("C"));
        var admission = await AdmitAsync(client, branch.Id, [course.Id]);
        var enrollmentId = admission.Enrollment.Id;

        var tasks = Enumerable.Range(0, 10)
            .Select(_ => PayAsync(client, branch.Id, enrollmentId, 100L))
            .ToArray();
        var payments = await Task.WhenAll(tasks);

        var receiptNumbers = payments.Select(p => p.ReceiptNumber).OrderBy(n => n).ToArray();
        Assert.Equal(Enumerable.Range(1, 10).Select(i => (long)i).ToArray(), receiptNumbers);
    }

    [Fact]
    public async Task HealthEndpoints_LiveAndReady_ReturnHealthy()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var live = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Contains("Healthy", await live.Content.ReadAsStringAsync());

        var ready = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
        Assert.Contains("Healthy", await ready.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task DailyCollection_InvalidDate_Returns400()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var response = await client.GetAsync(
            $"/api/reports/daily-collection?branchId={branch.Id}&date=09-12-2026");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
