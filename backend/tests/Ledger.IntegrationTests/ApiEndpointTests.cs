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
        var connectionString = TestDb.ConnectionString;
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
        => (Math.Abs(Guid.NewGuid().GetHashCode()) % 1000).ToString("D3");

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
            new CreateProgramRequest(
                "Program " + Guid.NewGuid().ToString("N")[..8],
                [new CreateProgramCourseRequest("Seed Course", 1L)]),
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
    public async Task Branch_CodeMustBeExactlyThreeNumericDigits()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        foreach (var badCode in new[] { "AB1", "12", "1234", "1 3", "ABC" })
        {
            var response = await client.PostAsJsonAsync(
                "/api/branches",
                new CreateBranchRequest("Bad Code Branch", badCode),
                JsonOptions);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var body = await response.Content.ReadAsStringAsync();
            Assert.Contains("\"code\"", body.ToLowerInvariant());
        }
    }

    [Fact]
    public async Task Program_CreateWithCourses_AndGetIncludesCoursesWithFees()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var programName = "B3 Program " + Guid.NewGuid().ToString("N")[..8];
        var createdResponse = await client.PostAsJsonAsync(
            "/api/programs",
            new CreateProgramRequest(programName, [
                new CreateProgramCourseRequest("Mathematics", 2500L),
                new CreateProgramCourseRequest("Science", 1500L),
            ]),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, createdResponse.StatusCode);
        var created = (await createdResponse.Content.ReadFromJsonAsync<ProgramResponse>(JsonOptions))!;
        Assert.Equal(2, created.Courses.Count);
        Assert.Contains(created.Courses, c => c.Name == "Mathematics" && c.FeeAmount == 2500L);
        Assert.Contains(created.Courses, c => c.Name == "Science" && c.FeeAmount == 1500L);

        // Empty course list and non-positive fees are rejected.
        var emptyCourses = await client.PostAsJsonAsync(
            "/api/programs",
            new CreateProgramRequest("Empty Program", []),
            JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, emptyCourses.StatusCode);

        var zeroFee = await client.PostAsJsonAsync(
            "/api/programs",
            new CreateProgramRequest("Zero Fee Program", [new CreateProgramCourseRequest("Free", 0L)]),
            JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, zeroFee.StatusCode);

        var list = await client.GetFromJsonAsync<PagedResponse<ProgramResponse>>(
            "/api/programs?pageSize=100", JsonOptions);
        var found = Assert.Single(list!.Items, p => p.Id == created.Id);
        Assert.Equal(2, found.Courses.Count);
        Assert.Contains(found.Courses, c => c.FeeAmount == 2500L);
    }

    [Fact]
    public async Task Course_PatchFee_UpdatesCurrentFee_ButStudentSnapshotUnchanged()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var program = await CreateProgramAsync(client);
        var course = await CreateCourseAsync(client, program.Id, 1000L, "History");
        var admission = await AdmitAsync(client, branch.Id, program.Id, [course.Id]);

        var patch = await client.PatchAsJsonAsync(
            $"/api/courses/{course.Id}",
            new UpdateCourseFeeRequest(2000L),
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, patch.StatusCode);
        var updated = (await patch.Content.ReadFromJsonAsync<CourseResponse>(JsonOptions))!;
        Assert.Equal(2000L, updated.FeeAmount);

        // The admission snapshot still shows the original fee.
        var details = await client.GetFromJsonAsync<StudentDetailsResponse>(
            $"/api/students/{admission.Student.Id}", JsonOptions);
        var snapshot = Assert.Single(details!.Courses);
        Assert.Equal(1000L, snapshot.FeeAmount);

        // Zero/negative patch fees are rejected; missing course is 404.
        var badPatch = await client.PatchAsJsonAsync(
            $"/api/courses/{course.Id}", new UpdateCourseFeeRequest(0L), JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, badPatch.StatusCode);

        var missing = await client.PatchAsJsonAsync(
            $"/api/courses/{Guid.NewGuid()}", new UpdateCourseFeeRequest(500L), JsonOptions);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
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
    public async Task PostStudents_HappyPath_ReturnsServerBreakdownAndInitialDue()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var program = await CreateProgramAsync(client);
        var c1 = await CreateCourseAsync(client, program.Id, 1000L, "MathB4");
        var c2 = await CreateCourseAsync(client, program.Id, 250L, "ScienceB4");

        var response = await client.PostAsJsonAsync(
            "/api/students",
            new CreateAdmissionRequest(
                branch.Id, program.Id, "B4 Student " + Guid.NewGuid().ToString("N")[..6],
                "01712345678", [c1.Id, c2.Id], 5m),
            JsonOptions);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<AdmissionResponse>(JsonOptions))!;
        Assert.Equal(branch.Code, body.Branch.Code);
        Assert.Equal(program.Id, body.Program.Id);
        Assert.Equal(1250L, body.Student.TotalFee);
        Assert.Equal(63L, body.Student.TotalDiscount);
        Assert.Equal(1187L, body.Student.TotalPayable);
        Assert.Equal(1187L, body.InitialDueAmount);
        Assert.Equal([50L, 13L], body.Courses.Select(c => c.DiscountAmount).ToArray());
        Assert.Equal(body.Courses.Sum(c => c.DiscountAmount), body.Student.TotalDiscount);
        Assert.Equal(body.Courses.Sum(c => c.PayableAmount), body.Student.TotalPayable);
    }

    [Fact]
    public async Task PostStudents_InvalidMobile_Returns400WithMobileFieldError()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var program = await CreateProgramAsync(client);
        var course = await CreateCourseAsync(client, program.Id, 1000L);

        foreach (var badMobile in new[] { "12345", "02712345678", "017123456789", "+8801712345678" })
        {
            var response = await client.PostAsJsonAsync(
                "/api/students",
                new CreateAdmissionRequest(branch.Id, program.Id, "Bad Mobile", badMobile, [course.Id], 0m),
                JsonOptions);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var bodyText = await response.Content.ReadAsStringAsync();
            Assert.Contains("\"mobile\"", bodyText.ToLowerInvariant());
        }
    }

    [Fact]
    public async Task PostStudents_ValidationAndNotFoundCases()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var program = await CreateProgramAsync(client);
        var course = await CreateCourseAsync(client, program.Id, 1000L);

        // Discount with >2 decimal places -> 400 with discountPercent field error.
        var badDiscount = await client.PostAsJsonAsync(
            "/api/students",
            new CreateAdmissionRequest(branch.Id, program.Id, "Bad Discount", "01712345678", [course.Id], 12.345m),
            JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, badDiscount.StatusCode);
        Assert.Contains("discountPercent", await badDiscount.Content.ReadAsStringAsync());

        // Empty course list -> 400.
        var emptyCourses = await client.PostAsJsonAsync(
            "/api/students",
            new CreateAdmissionRequest(branch.Id, program.Id, "No Courses", "01712345678", [], 0m),
            JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, emptyCourses.StatusCode);

        // Duplicate course IDs -> 400.
        var duplicateCourses = await client.PostAsJsonAsync(
            "/api/students",
            new CreateAdmissionRequest(branch.Id, program.Id, "Dup Courses", "01712345678", [course.Id, course.Id], 0m),
            JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, duplicateCourses.StatusCode);

        // Nonexistent program -> 404; nonexistent branch -> 404.
        var missingProgram = await client.PostAsJsonAsync(
            "/api/students",
            new CreateAdmissionRequest(branch.Id, Guid.NewGuid(), "No Program", "01712345678", [course.Id], 0m),
            JsonOptions);
        Assert.Equal(HttpStatusCode.NotFound, missingProgram.StatusCode);

        var missingBranch = await client.PostAsJsonAsync(
            "/api/students",
            new CreateAdmissionRequest(Guid.NewGuid(), program.Id, "No Branch", "01712345678", [course.Id], 0m),
            JsonOptions);
        Assert.Equal(HttpStatusCode.NotFound, missingBranch.StatusCode);
    }

    [Fact]
    public async Task PostStudents_CourseFromAnotherProgram_Returns422()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var program = await CreateProgramAsync(client);
        var otherProgram = await CreateProgramAsync(client);
        var foreignCourse = await CreateCourseAsync(client, otherProgram.Id, 1000L);

        var response = await client.PostAsJsonAsync(
            "/api/students",
            new CreateAdmissionRequest(branch.Id, program.Id, "Cross Program", "01712345678", [foreignCourse.Id], 0m),
            JsonOptions);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task PostStudents_PartialFailure_LeavesNoStudentBehind()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var program = await CreateProgramAsync(client);
        var course = await CreateCourseAsync(client, program.Id, 1000L);
        var uniqueName = "Ghost Student " + Guid.NewGuid().ToString("N")[..8];

        // One valid + one nonexistent course: whole admission must roll back.
        var response = await client.PostAsJsonAsync(
            "/api/students",
            new CreateAdmissionRequest(branch.Id, program.Id, uniqueName, "01712345678",
                [course.Id, Guid.NewGuid()], 0m),
            JsonOptions);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        var search = await client.GetFromJsonAsync<PagedResponse<StudentResponse>>(
            $"/api/students?branchId={branch.Id}&search={Uri.EscapeDataString(uniqueName)}&pageSize=100",
            JsonOptions);
        Assert.Equal(0, search!.TotalCount);
    }

    [Fact]
    public async Task StudentsList_SearchPaginationProgramBranchAndMoney()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var program = await CreateProgramAsync(client);
        var course = await CreateCourseAsync(client, program.Id, 10000L, "ListCourse");

        var s1 = await AdmitAsync(client, branch.Id, program.Id, [course.Id]);
        var s2 = await AdmitAsync(client, branch.Id, program.Id, [course.Id]);
        var s3 = await AdmitAsync(client, branch.Id, program.Id, [course.Id]);

        // s2 pays 3000 (due 7000); s3 pays 2000 then reverses (due back to 10000).
        await PayAsync(client, branch.Id, s2.Student.Id, 3000L);
        var s3Payment = await PayAsync(client, branch.Id, s3.Student.Id, 2000L);
        var reversal = await PostReversalAsync(client, s3Payment.Id);
        Assert.Equal(HttpStatusCode.Created, reversal.StatusCode);

        // Pagination metadata + created-descending order (newest first).
        var page1 = await client.GetFromJsonAsync<PagedResponse<StudentListItemResponse>>(
            $"/api/students?branchId={branch.Id}&page=1&pageSize=2", JsonOptions);
        Assert.Equal(3, page1!.TotalCount);
        Assert.Equal(2, page1.TotalPages);
        Assert.Equal(2, page1.Items.Count);
        Assert.Equal(s3.Student.Id, page1.Items[0].Id);

        var page2 = await client.GetFromJsonAsync<PagedResponse<StudentListItemResponse>>(
            $"/api/students?branchId={branch.Id}&page=2&pageSize=2", JsonOptions);
        var page2Item = Assert.Single(page2!.Items);
        Assert.Equal(s1.Student.Id, page2Item.Id);

        // Money fields computed in SQL (reversed payment excluded).
        var all = await client.GetFromJsonAsync<PagedResponse<StudentListItemResponse>>(
            $"/api/students?branchId={branch.Id}&pageSize=100", JsonOptions);
        var item2 = Assert.Single(all!.Items, i => i.Id == s2.Student.Id);
        Assert.Equal(program.Id, item2.ProgramId);
        Assert.False(string.IsNullOrWhiteSpace(item2.ProgramName));
        Assert.Equal(branch.Name, item2.BranchName);
        Assert.Equal(10000L, item2.TotalPayable);
        Assert.Equal(3000L, item2.TotalPaid);
        Assert.Equal(7000L, item2.Due);

        var item3 = Assert.Single(all.Items, i => i.Id == s3.Student.Id);
        Assert.Equal(0L, item3.TotalPaid);
        Assert.Equal(10000L, item3.Due);

        var item1 = Assert.Single(all.Items, i => i.Id == s1.Student.Id);
        Assert.Equal(0L, item1.TotalPaid);
        Assert.Equal(10000L, item1.Due);

        // Case-insensitive name search (partial, lower-cased input).
        var byName = await client.GetFromJsonAsync<PagedResponse<StudentListItemResponse>>(
            $"/api/students?branchId={branch.Id}&search={Uri.EscapeDataString(s2.Student.Name.ToLowerInvariant())}&pageSize=100",
            JsonOptions);
        Assert.Equal(1, byName!.TotalCount);
        Assert.Equal(s2.Student.Id, byName.Items[0].Id);

        // Partial mobile search matches all three (shared helper mobile).
        var byMobile = await client.GetFromJsonAsync<PagedResponse<StudentListItemResponse>>(
            $"/api/students?branchId={branch.Id}&search=0170000&pageSize=100",
            JsonOptions);
        Assert.Equal(3, byMobile!.TotalCount);

        // Invalid paging -> 400 with field errors.
        foreach (var query in new[] { "page=0", "page=-1", "pageSize=0", "pageSize=101" })
        {
            var bad = await client.GetAsync($"/api/students?{query}");
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        }
    }

    [Fact]
    public async Task StudentDetails_IncludesSnapshotsHistoryAndCalculatedDue()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var program = await CreateProgramAsync(client);
        var course = await CreateCourseAsync(client, program.Id, 10000L, "DetailCourse");
        var admission = await AdmitAsync(client, branch.Id, program.Id, [course.Id], discountPercent: 10m);
        var student = admission.Student;
        Assert.Equal(9000L, student.TotalPayable);

        var receivedAt = DateTimeOffset.UtcNow;
        var posted = await PayAsync(client, branch.Id, student.Id, 4000L, receivedAtUtc: receivedAt);
        var toReverse = await PayAsync(client, branch.Id, student.Id, 3000L, receivedAtUtc: receivedAt.AddMinutes(-30));
        var reversalResponse = await PostReversalAsync(client, toReverse.Id);
        Assert.Equal(HttpStatusCode.Created, reversalResponse.StatusCode);

        var details = await client.GetFromJsonAsync<StudentDetailsResponse>(
            $"/api/students/{student.Id}", JsonOptions);
        Assert.NotNull(details);
        Assert.Equal(9000L, details!.Student.TotalPayable);
        Assert.Equal(4000L, details.NetPaidAmount);
        Assert.Equal(4000L, details.TotalPaid);
        Assert.Equal(5000L, details.DueAmount);
        Assert.Equal(5000L, details.Due);

        var snapshot = Assert.Single(details.Courses);
        Assert.Equal(course.Id, snapshot.CourseId);
        Assert.Equal(10000L, snapshot.FeeAmount);
        Assert.Equal(1000L, snapshot.DiscountAmount);
        Assert.Equal(9000L, snapshot.PayableAmount);

        // History: newest first, reversed payment visible with reason/time/branch.
        Assert.Equal(2, details.Payments.Count);
        Assert.True(details.Payments[0].ReceivedAtUtc >= details.Payments[1].ReceivedAtUtc);
        var reversedItem = Assert.Single(details.Payments, p => p.Id == toReverse.Id);
        Assert.True(reversedItem.IsReversed);
        Assert.Equal("Correction", reversedItem.ReversalReason);
        Assert.NotNull(reversedItem.ReversedAtUtc);
        Assert.Equal(branch.Id, reversedItem.BranchId);
        Assert.Equal(branch.Name, reversedItem.BranchName);
        Assert.Equal($"{branch.Code}0000002", reversedItem.ReceiptNo);

        var postedItem = Assert.Single(details.Payments, p => p.Id == posted.Id);
        Assert.False(postedItem.IsReversed);
        Assert.Null(postedItem.ReversalReason);
        Assert.Null(postedItem.ReversedAtUtc);

        var missing = await client.GetAsync($"/api/students/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    private static async Task<HttpResponseMessage> PostReversalRawAsync(
        HttpClient client, string path, string? headerKey, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(body, options: JsonOptions),
        };
        if (headerKey is not null)
        {
            request.Headers.Add("Idempotency-Key", headerKey);
        }

        return await client.SendAsync(request);
    }

    [Fact]
    public async Task Reversal_SingularRouteWithHeader_SucceedsPluralAliasStillWorks()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var program = await CreateProgramAsync(client);
        var course = await CreateCourseAsync(client, program.Id, 10000L, "ReversalCourse");
        var admission = await AdmitAsync(client, branch.Id, program.Id, [course.Id], discountPercent: 10m);
        var studentId = admission.Student.Id; // payable 9000

        var payment = await PayAsync(client, branch.Id, studentId, 4000L);
        Assert.Equal(5000L, payment.Due);

        // Canonical singular route, key in the Idempotency-Key header only.
        var headerKey = Guid.NewGuid().ToString();
        var singular = await PostReversalRawAsync(
            client, $"/api/payments/{payment.Id}/reversal", headerKey, new { reason = "Wrong amount" });
        Assert.Equal(HttpStatusCode.Created, singular.StatusCode);
        var reversal = (await singular.Content.ReadFromJsonAsync<PaymentReversalResponse>(JsonOptions))!;
        Assert.Equal(headerKey, reversal.IdempotencyKey);
        Assert.Equal("Wrong amount", reversal.Reason);
        Assert.Equal(studentId, reversal.StudentId);
        Assert.Equal(0L, reversal.TotalPaid);
        Assert.Equal(9000L, reversal.Due);

        // Replay with the same header key returns the original reversal (200).
        var replay = await PostReversalRawAsync(
            client, $"/api/payments/{payment.Id}/reversal", headerKey, new { reason = "Wrong amount" });
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        var replayBody = (await replay.Content.ReadFromJsonAsync<PaymentReversalResponse>(JsonOptions))!;
        Assert.Equal(reversal.Id, replayBody.Id);

        // A different key on the already-reversed payment is a 409 conflict.
        var second = await PostReversalRawAsync(
            client, $"/api/payments/{payment.Id}/reversal", Guid.NewGuid().ToString(), new { reason = "Again" });
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);

        // Original receipt number is preserved.
        var fetched = await client.GetFromJsonAsync<PaymentResponse>($"/api/payments/{payment.Id}", JsonOptions);
        Assert.Equal(payment.ReceiptNo, fetched!.ReceiptNo);
        Assert.True(fetched.IsReversed);

        // Backward-compatible plural route with the body-field key still works.
        var secondPayment = await PayAsync(client, branch.Id, studentId, 1000L);
        var plural = await PostReversalAsync(client, secondPayment.Id);
        Assert.Equal(HttpStatusCode.Created, plural.StatusCode);
    }

    [Fact]
    public async Task Reversal_IdempotencyHeaderValidation()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var program = await CreateProgramAsync(client);
        var course = await CreateCourseAsync(client, program.Id, 5000L);
        var admission = await AdmitAsync(client, branch.Id, program.Id, [course.Id]);
        var payment = await PayAsync(client, branch.Id, admission.Student.Id, 1000L);

        // Missing header and missing body key -> succeeds (server-generated
        // key for this attempt; one-reversal rule still enforced).
        var missing = await PostReversalRawAsync(
            client, $"/api/payments/{payment.Id}/reversal", null, new { reason = "No key" });
        Assert.Equal(HttpStatusCode.Created, missing.StatusCode);

        // A fresh payment for the validation checks below (the first is reversed).
        var payment2 = await PayAsync(client, branch.Id, admission.Student.Id, 1000L);

        // Malformed header UUID -> 400 (header takes precedence over a valid body key).
        var malformed = await PostReversalRawAsync(
            client, $"/api/payments/{payment2.Id}/reversal", "not-a-uuid",
            new { reason = "Bad key", idempotencyKey = Guid.NewGuid().ToString() });
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);

        // Unknown payment -> 404.
        var unknown = await PostReversalRawAsync(
            client, $"/api/payments/{Guid.NewGuid()}/reversal", Guid.NewGuid().ToString(), new { reason = "Ghost" });
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);

        // Missing reason -> 400.
        var noReason = await PostReversalRawAsync(
            client, $"/api/payments/{payment2.Id}/reversal", Guid.NewGuid().ToString(), new { reason = "" });
        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
    }

    [Fact]
    public async Task PaymentAndReversal_FullFlow_SecondReversalIs409_AndReplayIs200()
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

        // A second reversal with a new key is a 409 conflict.
        var secondReversal = await PostReversalAsync(client, p1.Id);
        Assert.Equal(HttpStatusCode.Conflict, secondReversal.StatusCode);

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
    public async Task PaymentCollection_PartialThenFull_UpdatedTotalsAndReceipts_FailureBurnsNothing()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var program = await CreateProgramAsync(client);
        var course = await CreateCourseAsync(client, program.Id, 10000L, "CollectCourse");
        var admission = await AdmitAsync(client, branch.Id, program.Id, [course.Id], discountPercent: 10m);
        var student = admission.Student;
        Assert.Equal(9000L, student.TotalPayable);

        // Overpayment attempt fails BEFORE allocation: no receipt burned.
        var overpay = await PostPaymentAsync(client, branch.Id, student.Id, 9001L);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, overpay.StatusCode);

        // Partial payment: receipt #1, totals updated in the response itself.
        var first = await PayAsync(client, branch.Id, student.Id, 4000L);
        Assert.Equal($"{branch.Code}0000001", first.ReceiptNo);
        Assert.Equal(4000L, first.Amount);
        Assert.NotNull(first.Student);
        Assert.Equal(student.Id, first.Student!.Id);
        Assert.Equal(student.Name, first.Student.Name);
        Assert.Equal(student.Mobile, first.Student.Mobile);
        Assert.NotNull(first.Branch);
        Assert.Equal(branch.Id, first.Branch!.Id);
        Assert.Equal(branch.Name, first.Branch.Name);
        Assert.Equal(branch.Code, first.Branch.Code);
        Assert.Equal(4000L, first.TotalPaid);
        Assert.Equal(5000L, first.Due);

        // Completing payment: receipt #2, due fully settled.
        var second = await PayAsync(client, branch.Id, student.Id, 5000L);
        Assert.Equal($"{branch.Code}0000002", second.ReceiptNo);
        Assert.Equal(9000L, second.TotalPaid);
        Assert.Equal(0L, second.Due);

        // Student list immediately reflects both payments.
        var list = await client.GetFromJsonAsync<PagedResponse<StudentListItemResponse>>(
            $"/api/students?branchId={branch.Id}&pageSize=100", JsonOptions);
        var item = Assert.Single(list!.Items, i => i.Id == student.Id);
        Assert.Equal(9000L, item.TotalPaid);
        Assert.Equal(0L, item.Due);
    }

    [Fact]
    public async Task PaymentCollection_MissingStudent404_WrongBranchSucceedsWithCashierBranch()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var otherBranch = await CreateBranchAsync(client);
        var program = await CreateProgramAsync(client);
        var course = await CreateCourseAsync(client, program.Id, 5000L);
        var admission = await AdmitAsync(client, branch.Id, program.Id, [course.Id]);

        var missingStudent = await PostPaymentAsync(client, branch.Id, Guid.NewGuid(), 100L);
        Assert.Equal(HttpStatusCode.NotFound, missingStudent.StatusCode);

        // Branch from the request (cashier's branch) is authoritative: the
        // payment succeeds and the receipt prefix comes from that branch.
        var cashierBranchPayment = await PostPaymentAsync(client, otherBranch.Id, admission.Student.Id, 100L);
        Assert.Equal(HttpStatusCode.Created, cashierBranchPayment.StatusCode);
        var payment = (await cashierBranchPayment.Content.ReadFromJsonAsync<PaymentResponse>(JsonOptions))!;
        Assert.StartsWith(otherBranch.Code, payment.ReceiptNo);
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
    public async Task DailyCollection_UsesDhakaBusinessDay_GrossCollectedNetAndReversalsByReversedAt()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var program = await CreateProgramAsync(client);
        var course = await CreateCourseAsync(client, program.Id, 100000L);
        var admission = await AdmitAsync(client, branch.Id, program.Id, [course.Id]);
        var studentId = admission.Student.Id;

        // Fixed past report date so no payment time is ever in the future
        // (future receivedAt is rejected since the receivedAt spec change).
        var realToday = DhakaDay.GetDhakaDate(DateTimeOffset.UtcNow);
        var reportDate = realToday.AddDays(-1);
        var startUtc = DhakaDay.StartOfDayUtc(reportDate);

        await PayAsync(client, branch.Id, studentId, 1000L, receivedAtUtc: startUtc); // exactly at Dhaka midnight: inside
        await PayAsync(client, branch.Id, studentId, 9999L, receivedAtUtc: startUtc.AddTicks(-1)); // previous Dhaka day: outside
        var toReverse = await PayAsync(client, branch.Id, studentId, 2000L, receivedAtUtc: startUtc.AddHours(2));
        var reversal = await PostReversalAsync(client, toReverse.Id); // reversed_at = real now (realToday)
        Assert.Equal(HttpStatusCode.Created, reversal.StatusCode);

        var dateText = reportDate.ToString("yyyy-MM-dd");
        var report = await client.GetFromJsonAsync<DailyCollectionResponse>(
            $"/api/reports/daily-collection?branchId={branch.Id}&date={dateText}", JsonOptions);

        Assert.NotNull(report);
        Assert.Equal(reportDate.ToString("yyyy-MM-dd"), report!.Date.ToString("yyyy-MM-dd"));
        Assert.Equal(startUtc, report.FromUtcInclusive);
        // Gross collected includes the (later-reversed) payment; the reversal
        // itself counts on realToday, not on the report date.
        Assert.Equal(3000L, report.TotalCollectedAmount);
        Assert.Equal(1, report.PostedCount);
        Assert.Equal(2, report.ReceiptCount);
        Assert.Equal(0, report.ReversedCount);
        Assert.Equal(0L, report.ReversedAmount);
        Assert.Equal(0L, report.TotalReversedAmount);
        Assert.Equal(3000L, report.NetAmount);
        Assert.Equal(2, report.Payments.Count);
        Assert.Empty(report.Reversals);

        // Today's report carries the reversal (by reversed_at), net negative.
        var todayReport = await client.GetFromJsonAsync<DailyCollectionResponse>(
            $"/api/reports/daily-collection?branchId={branch.Id}&date={realToday:yyyy-MM-dd}", JsonOptions);
        Assert.Equal(0L, todayReport!.TotalCollectedAmount);
        Assert.Equal(2000L, todayReport.TotalReversedAmount);
        Assert.Equal(-2000L, todayReport.NetAmount);
        var reversalItem = Assert.Single(todayReport.Reversals);
        Assert.Equal(toReverse.Id, reversalItem.PaymentId);
        Assert.Equal(toReverse.ReceiptNo, reversalItem.ReceiptNo);
        Assert.Equal(2000L, reversalItem.Amount);
        Assert.Equal(studentId, reversalItem.StudentId);
        Assert.False(string.IsNullOrWhiteSpace(reversalItem.StudentName));

        // Day-before report: the tick-before-midnight payment only, no reversals.
        var dayBeforeText = reportDate.AddDays(-1).ToString("yyyy-MM-dd");
        var dayBefore = await client.GetFromJsonAsync<DailyCollectionResponse>(
            $"/api/reports/daily-collection?branchId={branch.Id}&date={dayBeforeText}", JsonOptions);
        Assert.Equal(9999L, dayBefore!.TotalCollectedAmount);
        Assert.Equal(9999L, dayBefore.NetAmount);
        Assert.Equal(0, dayBefore.ReversedCount);
        Assert.Empty(dayBefore.Reversals);
    }
    [Fact]
    public async Task DailyCollection_CanonicalRoute_BoundariesAndReversalAttribution()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var otherBranch = await CreateBranchAsync(client);
        var program = await CreateProgramAsync(client);
        var course = await CreateCourseAsync(client, program.Id, 100000L);
        var admission = await AdmitAsync(client, branch.Id, program.Id, [course.Id]);
        var otherAdmission = await AdmitAsync(client, otherBranch.Id, program.Id, [course.Id]);

        // Fixed past report date (yesterday): all payment times are in the
        // past (future receivedAt is rejected); the reversal below happens
        // at real now, i.e. on realToday.
        var realToday = DhakaDay.GetDhakaDate(DateTimeOffset.UtcNow);
        var reportDate = realToday.AddDays(-1);
        var startUtc = DhakaDay.StartOfDayUtc(reportDate);
        var reportDateText = reportDate.ToString("yyyy-MM-dd");

        // Received the day before the report date, reversed today -> counts
        // only in today's (realToday) reversals.
        var dayBeforePayment = await PayAsync(
            client, branch.Id, admission.Student.Id, 4000L, receivedAtUtc: startUtc.AddHours(-2));
        var reversal = await PostReversalAsync(client, dayBeforePayment.Id);
        Assert.Equal(HttpStatusCode.Created, reversal.StatusCode);

        // 23:30 Dhaka on the report date and just after its midnight: inside.
        await PayAsync(client, branch.Id, admission.Student.Id, 1000L, receivedAtUtc: startUtc.AddHours(23.5));
        await PayAsync(client, branch.Id, admission.Student.Id, 1000L, receivedAtUtc: startUtc);
        // Just before the report date's midnight: the day before.
        await PayAsync(client, branch.Id, admission.Student.Id, 7000L, receivedAtUtc: startUtc.AddTicks(-1));
        // Other branch's payment must not leak into this branch's report.
        await PayAsync(client, otherBranch.Id, otherAdmission.Student.Id, 555L, receivedAtUtc: startUtc.AddHours(1));

        var canonical = await client.GetFromJsonAsync<DailyCollectionResponse>(
            $"/api/branches/{branch.Id}/collections?date={reportDateText}", JsonOptions);
        Assert.NotNull(canonical);
        Assert.Equal(2000L, canonical!.TotalCollectedAmount);
        Assert.Equal(2, canonical.ReceiptCount);
        Assert.Equal(2, canonical.PostedCount);
        Assert.Equal(0L, canonical.TotalReversedAmount);
        Assert.Equal(0, canonical.ReversedCount);
        Assert.Equal(2000L, canonical.NetAmount);
        Assert.Empty(canonical.Reversals);

        // Legacy alias returns equivalent data.
        var legacy = await client.GetFromJsonAsync<DailyCollectionResponse>(
            $"/api/reports/daily-collection?branchId={branch.Id}&date={reportDateText}", JsonOptions);
        Assert.Equal(canonical.TotalCollectedAmount, legacy!.TotalCollectedAmount);
        Assert.Equal(canonical.NetAmount, legacy.NetAmount);
        Assert.Equal(canonical.ReceiptCount, legacy.ReceiptCount);
        Assert.Equal(canonical.Reversals.Count, legacy.Reversals.Count);

        // Today (real clock): the reversal lands here, and only here.
        var todayReport = await client.GetFromJsonAsync<DailyCollectionResponse>(
            $"/api/branches/{branch.Id}/collections?date={realToday:yyyy-MM-dd}", JsonOptions);
        Assert.Equal(4000L, todayReport!.TotalReversedAmount);
        Assert.Equal(1, todayReport.ReversedCount);
        Assert.Equal(-4000L, todayReport.NetAmount);
        var reversalItem = Assert.Single(todayReport.Reversals);
        Assert.Equal(dayBeforePayment.Id, reversalItem.PaymentId);
        Assert.Equal(dayBeforePayment.ReceiptNo, reversalItem.ReceiptNo);
        Assert.Equal(4000L, reversalItem.Amount);
        Assert.Equal(admission.Student.Id, reversalItem.StudentId);
        Assert.Equal(admission.Student.Name, reversalItem.StudentName);
        Assert.Equal("Correction", reversalItem.Reason);

        // Day before report date: both payments received then, no reversals.
        var dayBeforeText = reportDate.AddDays(-1).ToString("yyyy-MM-dd");
        var dayBefore = await client.GetFromJsonAsync<DailyCollectionResponse>(
            $"/api/branches/{branch.Id}/collections?date={dayBeforeText}", JsonOptions);
        Assert.Equal(11000L, dayBefore!.TotalCollectedAmount);
        Assert.Equal(2, dayBefore.ReceiptCount);
        Assert.Empty(dayBefore.Reversals);
        Assert.Equal(11000L, dayBefore.NetAmount);

        // Invalid date -> 400 on the canonical route; unknown branch -> 404.
        var badDate = await client.GetAsync($"/api/branches/{branch.Id}/collections?date=09-12-2026");
        Assert.Equal(HttpStatusCode.BadRequest, badDate.StatusCode);
        var unknownBranch = await client.GetAsync($"/api/branches/{Guid.NewGuid()}/collections?date={reportDateText}");
        Assert.Equal(HttpStatusCode.NotFound, unknownBranch.StatusCode);
    }
    [Fact]
    public async Task BranchDues_AggregatesByProgram_ExcludesOtherBranch_AndHonorsReversals()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var otherBranch = await CreateBranchAsync(client);
        var programA = await CreateProgramAsync(client);
        var programB = await CreateProgramAsync(client);
        var courseA = await CreateCourseAsync(client, programA.Id, 10000L);
        var courseA2 = await CreateCourseAsync(client, programA.Id, 5000L);
        var courseB = await CreateCourseAsync(client, programB.Id, 7000L);

        // Program A: partially paid (due 6000) + fully paid (due 0).
        var studentA1 = (await AdmitAsync(client, branch.Id, programA.Id, [courseA.Id])).Student;
        await PayAsync(client, branch.Id, studentA1.Id, 4000L);
        var studentA2 = (await AdmitAsync(client, branch.Id, programA.Id, [courseA2.Id])).Student;
        await PayAsync(client, branch.Id, studentA2.Id, 5000L);

        // Program B: paid then fully reversed -> due restored to 7000.
        var studentB1 = (await AdmitAsync(client, branch.Id, programB.Id, [courseB.Id])).Student;
        var paymentB = await PayAsync(client, branch.Id, studentB1.Id, 3000L);
        var reversal = await PostReversalAsync(client, paymentB.Id);
        Assert.Equal(HttpStatusCode.Created, reversal.StatusCode);

        // Another branch's student with a due must never leak in.
        await AdmitAsync(client, otherBranch.Id, programA.Id, [courseA.Id]);

        var report = await client.GetFromJsonAsync<BranchDueReportResponse>(
            $"/api/branches/{branch.Id}/dues", JsonOptions);

        Assert.NotNull(report);
        Assert.Equal(branch.Id, report!.BranchId);
        Assert.Equal(13000L, report.TotalDueAmount); // 6000 (A) + 7000 (B)
        Assert.Equal(2, report.StudentCount); // only positive dues counted

        Assert.Equal(2, report.Programs.Count);
        var rowA = Assert.Single(report.Programs, p => p.ProgramId == programA.Id);
        Assert.Equal(1, rowA.StudentCount);
        Assert.Equal(6000L, rowA.TotalDueAmount);
        var rowB = Assert.Single(report.Programs, p => p.ProgramId == programB.Id);
        Assert.Equal(1, rowB.StudentCount);
        Assert.Equal(7000L, rowB.TotalDueAmount);
    }

    [Fact]
    public async Task BranchDues_EmptyBranchUnknownBranch_AndLargeAmounts()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var emptyBranch = await CreateBranchAsync(client);
        var empty = await client.GetFromJsonAsync<BranchDueReportResponse>(
            $"/api/branches/{emptyBranch.Id}/dues", JsonOptions);
        Assert.NotNull(empty);
        Assert.Equal(0L, empty!.TotalDueAmount);
        Assert.Equal(0, empty.StudentCount);
        Assert.Empty(empty.Programs);

        var unknown = await client.GetAsync($"/api/branches/{Guid.NewGuid()}/dues");
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);

        // Whole-Taka values beyond JS safe integers stay exact end-to-end (long).
        var branch = await CreateBranchAsync(client);
        var program = await CreateProgramAsync(client);
        var bigCourse = await CreateCourseAsync(client, program.Id, 9_000_000_000_000L);
        var student = (await AdmitAsync(client, branch.Id, program.Id, [bigCourse.Id])).Student;
        await PayAsync(client, branch.Id, student.Id, 1L);

        var large = await client.GetFromJsonAsync<BranchDueReportResponse>(
            $"/api/branches/{branch.Id}/dues", JsonOptions);
        Assert.Equal(8_999_999_999_999L, large!.TotalDueAmount);
        var row = Assert.Single(large.Programs);
        Assert.Equal(8_999_999_999_999L, row.TotalDueAmount);
        Assert.Equal(1, row.StudentCount);
    }

    [Fact]
    public async Task NetPaid_AggregatesActivePayments_ExcludesReversed_AndOverpaymentRejected()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var program = await CreateProgramAsync(client);
        var course = await CreateCourseAsync(client, program.Id, 10000L);
        var student = (await AdmitAsync(client, branch.Id, program.Id, [course.Id])).Student;

        async Task<StudentDetailsResponse> DetailsAsync()
            => (await client.GetFromJsonAsync<StudentDetailsResponse>(
                $"/api/students/{student.Id}", JsonOptions))!;

        // No payments yet: net paid is zero, full payable remains due.
        var initial = await DetailsAsync();
        Assert.Equal(0L, initial.NetPaidAmount);
        Assert.Equal(10000L, initial.DueAmount);

        // Multiple active payments sum in the database aggregate.
        var first = await PayAsync(client, branch.Id, student.Id, 1000L);
        await PayAsync(client, branch.Id, student.Id, 2500L);
        var afterPayments = await DetailsAsync();
        Assert.Equal(3500L, afterPayments.NetPaidAmount);
        Assert.Equal(6500L, afterPayments.DueAmount);

        // Overpayment beyond the remaining due is still rejected (422)
        // by the same in-lock validation.
        var overpay = await PostPaymentAsync(client, branch.Id, student.Id, 7000L);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, overpay.StatusCode);

        // Reversing one payment excludes it from net paid and restores due.
        var reversal = await PostReversalAsync(client, first.Id);
        Assert.Equal(HttpStatusCode.Created, reversal.StatusCode);
        var afterReversal = await DetailsAsync();
        Assert.Equal(2500L, afterReversal.NetPaidAmount);
        Assert.Equal(7500L, afterReversal.DueAmount);
    }
    [Fact]
    public async Task Routes_WithoutApiPrefix_WorkForRepresentativeEndpoints()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var program = await CreateProgramAsync(client);
        var course = await CreateCourseAsync(client, program.Id, 10000L);
        var student = (await AdmitAsync(client, branch.Id, program.Id, [course.Id])).Student;

        // Branch listing without the /api prefix.
        var branches = await client.GetFromJsonAsync<PagedResponse<BranchResponse>>(
            "/branches?pageSize=100", JsonOptions);
        Assert.Contains(branches!.Items, b => b.Id == branch.Id);

        // Student details without the /api prefix.
        var details = await client.GetFromJsonAsync<StudentDetailsResponse>(
            $"/students/{student.Id}", JsonOptions);
        Assert.Equal(student.Id, details!.Student.Id);

        // Payment collection at the exact unprefixed path.
        var payResponse = await client.PostAsJsonAsync(
            "/payments",
            new CreatePaymentRequest(student.Id, branch.Id, 1000L, Guid.NewGuid().ToString()),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, payResponse.StatusCode);
        var payment = (await payResponse.Content.ReadFromJsonAsync<PaymentResponse>(JsonOptions))!;

        // Reversal at the exact unprefixed singular path (header key).
        var reversalRequest = new HttpRequestMessage(HttpMethod.Post, $"/payments/{payment.Id}/reversal")
        {
            Content = JsonContent.Create(new { reason = "Assignment route check" }, options: JsonOptions),
        };
        reversalRequest.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var reversalResponse = await client.SendAsync(reversalRequest);
        Assert.Equal(HttpStatusCode.Created, reversalResponse.StatusCode);
    }

    [Fact]
    public async Task IdempotencyOptional_PaymentWithoutKeySucceeds_KeyReplayStillWorks()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var program = await CreateProgramAsync(client);
        var course = await CreateCourseAsync(client, program.Id, 10000L);
        var student = (await AdmitAsync(client, branch.Id, program.Id, [course.Id])).Student;

        async Task<HttpResponseMessage> PostPaymentAsync(string? headerKey, long amount)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/payments")
            {
                Content = JsonContent.Create(
                    new { studentId = student.Id, branchId = branch.Id, amount },
                    options: JsonOptions),
            };
            if (headerKey is not null)
            {
                request.Headers.Add("Idempotency-Key", headerKey);
            }

            return await client.SendAsync(request);
        }

        // 1) No header and no body key: normal creation, no replay protection.
        var first = await PostPaymentAsync(null, 1000L);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var firstPayment = (await first.Content.ReadFromJsonAsync<PaymentResponse>(JsonOptions))!;

        var second = await PostPaymentAsync(null, 1000L);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        var secondPayment = (await second.Content.ReadFromJsonAsync<PaymentResponse>(JsonOptions))!;
        Assert.NotEqual(firstPayment.ReceiptNo, secondPayment.ReceiptNo);

        // 2) Same supplied key twice: one payment, replayed with 200.
        var key = Guid.NewGuid().ToString();
        var keyed = await PostPaymentAsync(key, 500L);
        Assert.Equal(HttpStatusCode.Created, keyed.StatusCode);
        var keyedPayment = (await keyed.Content.ReadFromJsonAsync<PaymentResponse>(JsonOptions))!;

        var replay = await PostPaymentAsync(key, 500L);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        var replayPayment = (await replay.Content.ReadFromJsonAsync<PaymentResponse>(JsonOptions))!;
        Assert.Equal(keyedPayment.Id, replayPayment.Id);
        Assert.Equal(keyedPayment.ReceiptNo, replayPayment.ReceiptNo);

        var all = await client.GetFromJsonAsync<List<PaymentResponse>>(
            $"/api/payments?studentId={student.Id}", JsonOptions);
        Assert.Equal(3, all!.Count);
    }

    [Fact]
    public async Task ReversalWithoutKey_WorksOnce_RepeatIs409_KeyedReplayStillWorks()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var program = await CreateProgramAsync(client);
        var course = await CreateCourseAsync(client, program.Id, 10000L);
        var student = (await AdmitAsync(client, branch.Id, program.Id, [course.Id])).Student;

        async Task<HttpResponseMessage> PostReversalAsync(Guid paymentId, string? headerKey)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, $"/api/payments/{paymentId}/reversal")
            {
                Content = JsonContent.Create(new { reason = "No key check" }, options: JsonOptions),
            };
            if (headerKey is not null)
            {
                request.Headers.Add("Idempotency-Key", headerKey);
            }

            return await client.SendAsync(request);
        }

        // 3) Reversal without any key works...
        var payment1 = await PayAsync(client, branch.Id, student.Id, 1000L);
        var noKey = await PostReversalAsync(payment1.Id, null);
        Assert.Equal(HttpStatusCode.Created, noKey.StatusCode);

        // 4) ...but a second keyless reversal cannot create another reversal.
        var repeatNoKey = await PostReversalAsync(payment1.Id, null);
        Assert.Equal(HttpStatusCode.Conflict, repeatNoKey.StatusCode);

        // 5) Supplied-key replay still returns the original reversal.
        var payment2 = await PayAsync(client, branch.Id, student.Id, 500L);
        var key = Guid.NewGuid().ToString();
        var keyed = await PostReversalAsync(payment2.Id, key);
        Assert.Equal(HttpStatusCode.Created, keyed.StatusCode);
        var keyedReversal = (await keyed.Content.ReadFromJsonAsync<PaymentReversalResponse>(JsonOptions))!;

        var replay = await PostReversalAsync(payment2.Id, key);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        var replayReversal = (await replay.Content.ReadFromJsonAsync<PaymentReversalResponse>(JsonOptions))!;
        Assert.Equal(keyedReversal.Id, replayReversal.Id);
    }
    [Fact]
    public async Task ReceivedAt_FutureRejected400_WithFieldError()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var program = await CreateProgramAsync(client);
        var course = await CreateCourseAsync(client, program.Id, 10000L);
        var student = (await AdmitAsync(client, branch.Id, program.Id, [course.Id])).Student;

        var future = await client.PostAsJsonAsync(
            "/api/payments",
            new
            {
                studentId = student.Id,
                branchId = branch.Id,
                amount = 1000L,
                receivedAt = "2099-01-01T10:00:00+06:00",
            },
            JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, future.StatusCode);
        Assert.Contains("receivedAt", await future.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ReceivedAt_WithPlus06Offset_AcceptedAndReturnedAsUtcInstant()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var program = await CreateProgramAsync(client);
        var course = await CreateCourseAsync(client, program.Id, 10000L);
        var student = (await AdmitAsync(client, branch.Id, program.Id, [course.Id])).Student;

        var response = await client.PostAsJsonAsync(
            "/api/payments",
            new
            {
                studentId = student.Id,
                branchId = branch.Id,
                amount = 1000L,
                receivedAt = "2026-12-09T15:45:00+06:00",
            },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var payment = (await response.Content.ReadFromJsonAsync<PaymentResponse>(JsonOptions))!;
        var expectedUtc = new DateTimeOffset(2026, 12, 9, 9, 45, 0, TimeSpan.Zero);
        Assert.Equal(expectedUtc, payment.ReceivedAtUtc);
        Assert.Equal(expectedUtc, payment.ReceivedAt);
    }

    [Fact]
    public async Task ReceivedAt_Backdated_CountsOnCorrectDhakaDay()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var program = await CreateProgramAsync(client);
        var course = await CreateCourseAsync(client, program.Id, 10000L);
        var student = (await AdmitAsync(client, branch.Id, program.Id, [course.Id])).Student;

        var dhakaToday = DhakaDay.GetDhakaDate(DateTimeOffset.UtcNow);
        var receivedAtDhaka = new DateTimeOffset(
            dhakaToday.ToDateTime(new TimeOnly(0, 30)), TimeSpan.FromHours(6));
        // Run between 00:00 and 00:30 Dhaka, 00:30 today is still in the
        // future and the API correctly rejects it; clamp to now (still
        // today in Dhaka, so the day-boundary assertions below hold).
        if (receivedAtDhaka > DateTimeOffset.UtcNow)
        {
            receivedAtDhaka = DateTimeOffset.UtcNow;
        }

        var response = await client.PostAsJsonAsync(
            "/api/payments",
            new
            {
                studentId = student.Id,
                branchId = branch.Id,
                amount = 1000L,
                receivedAt = receivedAtDhaka,
            },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var payment = (await response.Content.ReadFromJsonAsync<PaymentResponse>(JsonOptions))!;

        var todayReport = await client.GetFromJsonAsync<DailyCollectionResponse>(
            $"/api/branches/{branch.Id}/collections?date={dhakaToday:yyyy-MM-dd}", JsonOptions);
        Assert.Contains(payment.ReceiptNo, todayReport!.Payments.Select(p => p.ReceiptNo));

        var yesterday = dhakaToday.AddDays(-1);
        var yesterdayReport = await client.GetFromJsonAsync<DailyCollectionResponse>(
            $"/api/branches/{branch.Id}/collections?date={yesterday:yyyy-MM-dd}", JsonOptions);
        Assert.DoesNotContain(payment.ReceiptNo, yesterdayReport!.Payments.Select(p => p.ReceiptNo));
    }

    [Fact]
    public async Task StudentsNestedPaymentsRoute_BothPrefixesWork()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var program = await CreateProgramAsync(client);
        var course = await CreateCourseAsync(client, program.Id, 10000L);
        var student = (await AdmitAsync(client, branch.Id, program.Id, [course.Id])).Student;

        var unprefixed = await client.PostAsJsonAsync(
            $"/students/{student.Id}/payments",
            new CreatePaymentRequest(student.Id, branch.Id, 1000L, Guid.NewGuid().ToString()),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, unprefixed.StatusCode);

        var prefixed = await client.PostAsJsonAsync(
            $"/api/students/{student.Id}/payments",
            new CreatePaymentRequest(student.Id, branch.Id, 1000L, Guid.NewGuid().ToString()),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, prefixed.StatusCode);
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
