using Ledger.Application.Admissions;
using Ledger.Application.Branches;
using Ledger.Application.Common.Interfaces;
using Ledger.Application.Courses;
using Ledger.Application.Enrollments;
using Ledger.Application.Payments;
using Ledger.Application.Persistence;
using Ledger.Application.Persistence.Repositories;
using Ledger.Application.Reports;
using Ledger.Application.Students;
using Ledger.Infrastructure.Common;
using Ledger.Infrastructure.Persistence;
using Ledger.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;

namespace Ledger.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers Infrastructure services. The DbContext is only registered
    /// when a <c>DefaultConnection</c> connection string is configured, so
    /// the API can still start (without database-backed endpoints) before
    /// PostgreSQL is provisioned.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IClock, SystemClock>();

        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            services.AddDbContext<LedgerDbContext>(options =>
                options.UseNpgsql(connectionString));
        }

        // Redis is registered only when configured (ConnectionStrings:Redis;
        // in Docker this is the `redis` Compose service). It is for caching
        // only: correctness (receipt numbering, concurrency) always comes
        // from PostgreSQL — never from Redis (project rule). AbortOnConnectFail
        // is forced off so a briefly unavailable Redis cannot stop the API
        // from starting; the multiplexer reconnects in the background.
        var redisConnectionString = configuration.GetConnectionString("Redis");
        if (!string.IsNullOrWhiteSpace(redisConnectionString))
        {
            services.AddSingleton<IConnectionMultiplexer>(_ =>
            {
                var options = ConfigurationOptions.Parse(redisConnectionString);
                options.AbortOnConnectFail = false;
                return ConnectionMultiplexer.Connect(options);
            });
        }

        services.AddScoped<IBranchRepository, BranchRepository>();
        services.AddScoped<IBranchReceiptCounterRepository, BranchReceiptCounterRepository>();
        services.AddScoped<IStudentRepository, StudentRepository>();
        services.AddScoped<ICourseRepository, CourseRepository>();
        services.AddScoped<IEnrollmentRepository, EnrollmentRepository>();
        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IReceiptNumberAllocator, ReceiptNumberAllocator>();
        services.AddScoped<IBranchService, BranchService>();
        services.AddScoped<ICourseService, CourseService>();
        services.AddScoped<IAdmissionService, AdmissionService>();
        services.AddScoped<IStudentService, StudentService>();
        services.AddScoped<IEnrollmentService, EnrollmentService>();
        services.AddScoped<IPaymentService, PaymentService>();
        services.AddScoped<IDailyCollectionService, DailyCollectionService>();

        return services;
    }
}
