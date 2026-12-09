using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ledger.Api.Contracts;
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

    private static string RandomBranchCode()
        => Guid.NewGuid().ToString("N")[..3].ToUpperInvariant();

    private static async Task<BranchResponse> CreateBranchAsync(HttpClient client)
    {
        // CHAR(3) codes: retry with a fresh random code on the rare collision.
        for (var attempt = 0; attempt < 25; attempt++)
        {
            var code = RandomBranchCode();
            var response = await client.PostAsJsonAsync(
                "/api/branches",
                new CreateBranchRequest("Test Branch " + code, code),
                JsonOptions);
            if (response.StatusCode == HttpStatusCode.Created)
            {
                return (await response.Content.ReadFromJsonAsync<BranchResponse>(JsonOptions))!;
            }

            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        throw new InvalidOperationException("Could not allocate a unique 3-char branch code.");
    }

    private static async Task<ProgramResponse> CreateProgramAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync(
            "/api/programs",
            new CreateProgramRequest("Program " + Guid.NewGuid().ToString("N")[..8]),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ProgramResponse>(JsonOptions))!;
    }

    private static async Task<CourseResponse> CreateCourseAsync(HttpClient client, Guid programId, long feeAmount, string name = "Course")
    {
        var response = await client.PostAsJsonAsync(
            "/api/courses",
            new CreateCourseRequest(programId, name + " " + Guid.NewGuid().ToString("N")[..6], feeAmount),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CourseResponse>(JsonOptions))!;
    }

    private static async Task<AdmissionResponse> AdmitAsync(
        HttpClient client, Guid branchId, Guid programId, IReadOnlyList<Guid> courseIds, decimal discountPercent = 0m)
    {
        var response = await client.PostAsJsonAsync(
            "/api/admissions",
            new CreateAdmissionRequest(branchId, programId, "Test Student " + Guid.NewGuid().ToString("N")[..6], "01700000000", courseIds, discountPercent),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AdmissionResponse>(JsonOptions))!;
    }

    private static async Task<HttpResponseMessage> PostPaymentAsync(
        HttpClient client, Guid branchId, Guid studentId, long amount,
        string? idempotencyKey = null, DateTimeOffset? receivedAtUtc = null)
        => await client.PostAsJsonAsync(
            "/api/payments",
            new CreatePaymentRequest(studentId, branchId, amount, idempotencyKey ?? Guid.NewGuid().ToString(), receivedAtUtc),
            JsonOptions);

    private static async Task<PaymentResponse> PayAsync(
        HttpClient client, Guid branchId, Guid studentId, long amount,
        string? idempotencyKey = null, DateTimeOffset? receivedAtUtc = null)
    {
        var response = await PostPaymentAsync(client, branchId, studentId, amount, idempotencyKey, receivedAtUtc);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PaymentResponse>(JsonOptions))!;
    }

    private static async Task<HttpResponseMessage> PostReversalAsync(
        HttpClient client, Guid paymentId, string? idempotencyKey = null)
        => await client.PostAsJsonAsync(
            $"/api/payments/{paymentId}/reversals",
            new CreateReversalRequest("Correction", idempotencyKey ?? Guid.NewGuid().ToString()),
            JsonOptions);

    [Fact]
    public async Task Branch_CreateThenDuplicateCode_Returns201Then409()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var code = RandomBranchCode();
        // Ensure the code is free first by creating through the retrying helper is
        // not possible here (we need the same code twice), so create directly and
        // tolerate a pre-existing collision by regenerating once.
        var first = await client.PostAsJsonAsync(
            "/api/branches", new CreateBranchRequest("Dup Branch", code), JsonOptions);
        if (first.StatusCode == HttpStatusCode.Conflict)
        {
            var branch = await CreateBranchAsync(client);
            code = branch.Code;
            first = await client.PostAsJsonAsync(
                "/api/branches", new CreateBranchRequest("Dup Branch Again", code), JsonOptions);
            Assert.Equal(HttpStatusCode.Conflict, first.StatusCode);
            return;
        }

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var second = await client.PostAsJsonAsync(
            "/api/branches", new CreateBranchRequest("Dup Branch Again", code), JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Contains("application/problem+json", second.Content.Headers.ContentType?.ToString() ?? "");
    }

    [Fact]
    public async Task Branch_MissingNameOrLongCode_Returns400WithFieldErrors()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var missingName = await client.PostAsJsonAsync(
            "/api/branches", new { code = "VLD" }, JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, missingName.StatusCode);
        var body = await missingName.Content.ReadAsStringAsync();
        Assert.Contains("\"errors\"", body);
        Assert.Contains("Name", body, StringComparison.OrdinalIgnoreCase);

        var longCode = await client.PostAsJsonAsync(
            "/api/branches", new CreateBranchRequest("Long Code Branch", "TOOLONG"), JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, longCode.StatusCode);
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

        var program = await CreateProgramAsync(client);
        var response = await client.PostAsJsonAsync(
            "/api/courses",
            new CreateCourseRequest(program.Id, "Bad", -5L),
            JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Admission_SnapshotsFeesAndAppliesDiscountAwayFromZero()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var program = await CreateProgramAsync(client);
        var c1 = await CreateCourseAsync(client, program.Id, 1000L, "Mathematics");
        var c2 = await CreateCourseAsync(client, program.Id, 250L, "Science");

        var admission = await AdmitAsync(client, branch.Id, program.Id, [c1.Id, c2.Id], discountPercent: 5m);

        Assert.Equal(1250L, admission.Student.TotalFee);
        Assert.Equal(63L, admission.Student.TotalDiscount); // 50 + 13 (per-line AwayFromZero)
        Assert.Equal(1187L, admission.Student.TotalPayable);
        Assert.Equal(2, admission.Courses.Count);
        Assert.Contains(admission.Courses, c => c.CourseId == c1.Id && c.FeeAmount == 1000L && c.DiscountAmount == 50L && c.PayableAmount == 950L);
        Assert.Contains(admission.Courses, c => c.CourseId == c2.Id && c.FeeAmount == 250L && c.DiscountAmount == 13L && c.PayableAmount == 237L);
    }

    [Fact]
    public async Task PaymentAndReversal_FullFlow_SecondReversalIs422_AndReplayIs200()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var program = await CreateProgramAsync(client);
        var course = await CreateCourseAsync(client, program.Id, 10000L);
        var admission = await AdmitAsync(client, branch.Id, program.Id, [course.Id]);
        var studentId = admission.Student.Id;

        var p1 = await PayAsync(client, branch.Id, studentId, 4000L);
        var p2 = await PayAsync(client, branch.Id, studentId, 1000L);
        Assert.Equal($"{branch.Code}0000001", p1.ReceiptNo);
        Assert.Equal($"{branch.Code}0000002", p2.ReceiptNo);

        var reversalKey = Guid.NewGuid().ToString();
        var reversalResponse = await PostReversalAsync(client, p1.Id, reversalKey);
        Assert.Equal(HttpStatusCode.Created, reversalResponse.StatusCode);

        // Idempotent replay of the same reversal returns the original (200).
        var replay = await PostReversalAsync(client, p1.Id, reversalKey);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        var replayBody = (await replay.Content.ReadFromJsonAsync<PaymentReversalResponse>(JsonOptions))!;

        // A second reversal with a new key is a business-rule violation.
        var secondReversal = await PostReversalAsync(client, p1.Id);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, secondReversal.StatusCode);

        var fetched = await client.GetFromJsonAsync<PaymentResponse>($"/api/payments/{p1.Id}", JsonOptions);
        Assert.NotNull(fetched);
        Assert.True(fetched!.IsReversed);
        Assert.Equal(replayBody.Id, fetched.Reversal!.Id);
        Assert.Equal(4000L, fetched.Amount); // original payment unchanged

        var details = await client.GetFromJsonAsync<StudentDetailsResponse>(
            $"/api/students/{studentId}", JsonOptions);
        Assert.Equal(1000L, details!.NetPaidAmount); // 4000 reversed away, 1000 remains
        Assert.Equal(9000L, details.DueAmount);
    }

    [Fact]
    public async Task Payment_DuplicateIdempotencyKey_ReplaysOriginal_AndPayloadMismatchIs409()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var program = await CreateProgramAsync(client);
        var course = await CreateCourseAsync(client, program.Id, 10000L);
        var admission = await AdmitAsync(client, branch.Id, program.Id, [course.Id]);
        var studentId = admission.Student.Id;
        var key = Guid.NewGuid().ToString();

        var first = await PayAsync(client, branch.Id, studentId, 1000L, key);

        var replayResponse = await PostPaymentAsync(client, branch.Id, studentId, 1000L, key);
        Assert.Equal(HttpStatusCode.OK, replayResponse.StatusCode);
        var replay = (await replayResponse.Content.ReadFromJsonAsync<PaymentResponse>(JsonOptions))!;
        Assert.Equal(first.Id, replay.Id);
        Assert.Equal(first.ReceiptNo, replay.ReceiptNo);

        // Same key, different amount -> conflict.
        var mismatch = await PostPaymentAsync(client, branch.Id, studentId, 2000L, key);
        Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);

        // The replay/mismatch burned no receipt numbers: next new payment is #2.
        var next = await PayAsync(client, branch.Id, studentId, 500L);
        Assert.Equal($"{branch.Code}0000002", next.ReceiptNo);
    }

    [Fact]
    public async Task Payment_ExceedingDue_Is422_AndAfterFullPaymentAnyPaymentIs422()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var program = await CreateProgramAsync(client);
        var course = await CreateCourseAsync(client, program.Id, 1000L);
        var admission = await AdmitAsync(client, branch.Id, program.Id, [course.Id]);
        var studentId = admission.Student.Id;

        var overpay = await PostPaymentAsync(client, branch.Id, studentId, 1001L);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, overpay.StatusCode);

        await PayAsync(client, branch.Id, studentId, 1000L);

        var afterFull = await PostPaymentAsync(client, branch.Id, studentId, 1L);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, afterFull.StatusCode);
    }

    [Fact]
    public async Task DailyCollection_UsesDhakaBusinessDay_AndExcludesReversalsFromTotals()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var program = await CreateProgramAsync(client);
        var course = await CreateCourseAsync(client, program.Id, 100000L);
        var admission = await AdmitAsync(client, branch.Id, program.Id, [course.Id]);
        var studentId = admission.Student.Id;

        var todayDhaka = DhakaDay.GetDhakaDate(DateTimeOffset.UtcNow);
        var startUtc = DhakaDay.StartOfDayUtc(todayDhaka);

        await PayAsync(client, branch.Id, studentId, 1000L, receivedAtUtc: startUtc); // exactly at Dhaka midnight: inside
        await PayAsync(client, branch.Id, studentId, 9999L, receivedAtUtc: startUtc.AddTicks(-1)); // previous Dhaka day: outside
        var toReverse = await PayAsync(client, branch.Id, studentId, 2000L, receivedAtUtc: startUtc.AddHours(2));
        var reversal = await PostReversalAsync(client, toReverse.Id);
        Assert.Equal(HttpStatusCode.Created, reversal.StatusCode);

        var dateText = todayDhaka.ToString("yyyy-MM-dd");
        var report = await client.GetFromJsonAsync<DailyCollectionResponse>(
            $"/api/reports/daily-collection?branchId={branch.Id}&date={dateText}", JsonOptions);

        Assert.NotNull(report);
        Assert.Equal(todayDhaka.ToString("yyyy-MM-dd"), report!.Date.ToString("yyyy-MM-dd"));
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
        var program = await CreateProgramAsync(client);
        var course = await CreateCourseAsync(client, program.Id, 100000L);
        var admission = await AdmitAsync(client, branch.Id, program.Id, [course.Id]);
        var studentId = admission.Student.Id;

        var tasks = Enumerable.Range(0, 10)
            .Select(_ => PayAsync(client, branch.Id, studentId, 100L))
            .ToArray();
        var payments = await Task.WhenAll(tasks);

        var expected = Enumerable.Range(1, 10)
            .Select(i => $"{branch.Code}{i:D7}")
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();
        var actual = payments.Select(p => p.ReceiptNo).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(expected, actual);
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

        var plain = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, plain.StatusCode);
        Assert.Contains("Healthy", await plain.Content.ReadAsStringAsync());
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
