using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ledger.Api.Contracts;
using Ledger.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Ledger.IntegrationTests;

/// <summary>
/// Soft-archive behavior: archiving a program (PATCH isActive=false) hides it
/// from active lists and new admissions, but the program, its courses, its
/// students and snapshots, payments, and reports remain fully accessible.
/// Uses the same disposable TestDb database as the other LivePostgreSQL
/// suites (no-op when LEDGER_TEST_CONNECTION_STRING is unset).
/// </summary>
[Trait("Category", "LivePostgreSQL")]
public class ProgramArchiveIntegrationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private sealed class ApiFactory(string connectionString) : WebApplicationFactory<Program>
    {
        public ApiFactory() : this(Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")!)
        {
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:DefaultConnection", connectionString);
        }
    }

    private static async Task<HttpClient?> CreateClientAsync()
    {
        var connectionString = TestDb.ConnectionString;
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return null;
        }

        Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", connectionString);
        await using (var context = new LedgerDbContext(
            new DbContextOptionsBuilder<LedgerDbContext>().UseNpgsql(connectionString).Options))
        {
            await context.Database.MigrateAsync();
        }

        return new ApiFactory(connectionString).CreateClient();
    }

    private static string RandomBranchCode()
        => (Math.Abs(Guid.NewGuid().GetHashCode()) % 1000).ToString("D3");

    private static async Task<BranchResponse> CreateBranchAsync(HttpClient client)
    {
        for (var attempt = 0; attempt < 25; attempt++)
        {
            var code = RandomBranchCode();
            var response = await client.PostAsJsonAsync(
                "/api/branches",
                new CreateBranchRequest("Archive Test Branch " + code, code),
                JsonOptions);
            if (response.StatusCode == HttpStatusCode.Created)
            {
                return (await response.Content.ReadFromJsonAsync<BranchResponse>(JsonOptions))!;
            }

            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        throw new InvalidOperationException("Could not allocate a unique branch code.");
    }

    private static async Task<PagedResponse<ProgramResponse>> ListProgramsAsync(HttpClient client, string? query)
        => (await client.GetFromJsonAsync<PagedResponse<ProgramResponse>>(
            $"/api/programs?pageSize=100{query}", JsonOptions))!;

    [Fact]
    public async Task Archive_HidesFromActiveListsAndAdmissions_ButHistoryAndReportsRemain()
    {
        using var client = await CreateClientAsync();
        if (client is null) return;

        var branch = await CreateBranchAsync(client);
        var programName = "Archive Test Program " + Guid.NewGuid().ToString("N")[..6];
        var programResponse = await client.PostAsJsonAsync(
            "/api/programs",
            new CreateProgramRequest(programName, [new CreateProgramCourseRequest("Archive Seed Course", 10000L)]),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, programResponse.StatusCode);
        var program = (await programResponse.Content.ReadFromJsonAsync<ProgramResponse>(JsonOptions))!;
        Assert.True(program.IsActive);
        var course = Assert.Single(program.Courses);

        var admissionResponse = await client.PostAsJsonAsync(
            "/api/admissions",
            new CreateAdmissionRequest(branch.Id, program.Id, "Archive Test Student", "01700000000", [course.Id], 0m),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, admissionResponse.StatusCode);
        var admission = (await admissionResponse.Content.ReadFromJsonAsync<AdmissionResponse>(JsonOptions))!;

        var paymentResponse = await client.PostAsJsonAsync(
            "/api/payments",
            new CreatePaymentRequest(admission.Student.Id, branch.Id, 1000L, Guid.NewGuid().ToString(), null),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, paymentResponse.StatusCode);

        // Active by default: visible in the active list, absent from archived.
        var activeBefore = await ListProgramsAsync(client, "&isActive=true");
        Assert.Contains(activeBefore.Items, p => p.Id == program.Id && p.IsActive);
        var archivedBefore = await ListProgramsAsync(client, "&isActive=false");
        Assert.DoesNotContain(archivedBefore.Items, p => p.Id == program.Id);

        // Archive it.
        var patchResponse = await client.PatchAsJsonAsync(
            $"/api/programs/{program.Id}", new UpdateProgramStatusRequest(false), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, patchResponse.StatusCode);
        var patched = (await patchResponse.Content.ReadFromJsonAsync<ProgramResponse>(JsonOptions))!;
        Assert.False(patched.IsActive);
        Assert.Equal(programName, patched.Name);

        // Lists: excluded from active, included in archived and unfiltered.
        var activeAfter = await ListProgramsAsync(client, "&isActive=true");
        Assert.DoesNotContain(activeAfter.Items, p => p.Id == program.Id);
        var archivedAfter = await ListProgramsAsync(client, "&isActive=false");
        Assert.Contains(archivedAfter.Items, p => p.Id == program.Id && !p.IsActive);
        var unfiltered = await ListProgramsAsync(client, null);
        Assert.Contains(unfiltered.Items, p => p.Id == program.Id);

        // Still directly retrievable by id (history must not be hidden).
        var byId = await client.GetFromJsonAsync<ProgramResponse>($"/api/programs/{program.Id}", JsonOptions);
        Assert.NotNull(byId);
        Assert.Equal(programName, byId!.Name);
        Assert.False(byId.IsActive);

        // New admissions to the archived program are rejected (400, programId field error).
        var rejected = await client.PostAsJsonAsync(
            "/api/admissions",
            new CreateAdmissionRequest(branch.Id, program.Id, "Late Student", "01700000000", [course.Id], 0m),
            JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        var rejectedBody = await rejected.Content.ReadAsStringAsync();
        Assert.Contains("programId", rejectedBody);
        Assert.Contains("archived", rejectedBody, StringComparison.OrdinalIgnoreCase);

        // Existing student, snapshots, and payments remain intact and visible.
        var details = await client.GetFromJsonAsync<StudentDetailsResponse>(
            $"/api/students/{admission.Student.Id}", JsonOptions);
        Assert.NotNull(details);
        Assert.Equal(course.Name, Assert.Single(details!.Courses).CourseName);
        Assert.Single(details.Payments);

        var students = await client.GetFromJsonAsync<PagedResponse<StudentListItemResponse>>(
            $"/api/students?programId={program.Id}", JsonOptions);
        var listed = Assert.Single(students!.Items);
        Assert.Equal(admission.Student.Id, listed.Id);
        Assert.Equal(programName, listed.ProgramName);

        // Branch dues report still aggregates the archived program.
        var dues = await client.GetFromJsonAsync<BranchDueReportResponse>(
            $"/api/branches/{branch.Id}/dues", JsonOptions);
        Assert.Contains(dues!.Programs, p => p.ProgramId == program.Id && p.ProgramName == programName);

        // Restore: visible in the active list again.
        var restoreResponse = await client.PatchAsJsonAsync(
            $"/api/programs/{program.Id}", new UpdateProgramStatusRequest(true), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, restoreResponse.StatusCode);
        var activeRestored = await ListProgramsAsync(client, "&isActive=true");
        Assert.Contains(activeRestored.Items, p => p.Id == program.Id && p.IsActive);
    }
}
