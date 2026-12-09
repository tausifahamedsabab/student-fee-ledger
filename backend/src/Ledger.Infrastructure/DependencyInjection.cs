using FluentValidation;
using Ledger.Application.Admissions;
using Ledger.Application.Branches;
using Ledger.Application.Caching;
using Ledger.Application.Common.Interfaces;
using Ledger.Application.Courses;
using Ledger.Application.Payments;
using Ledger.Application.Persistence;
using Ledger.Application.Persistence.Repositories;
using Ledger.Application.Programs;
using Ledger.Application.Reports;
using Ledger.Application.Students;
using Ledger.Infrastructure.Caching;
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
    /// when a PostgreSQL connection string is configured — preferred key
    /// <c>ConnectionStrings:Postgres</c> (<c>ConnectionStrings__Postgres</c>),
    /// falling back to the existing <c>ConnectionStrings:DefaultConnection</c>
    /// for backward compatibility — so the API can still start (without
    /// database-backed endpoints) before PostgreSQL is provisioned.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IClock, SystemClock>();

        var connectionString = configuration.GetConnectionString("Postgres")
            ?? configuration.GetConnectionString("DefaultConnection");
        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            services.AddDbContext<LedgerDbContext>(options =>
                options.UseNpgsql(connectionString));
        }

        // Redis is registered only when configured — preferred key
        // Redis:ConnectionString (Redis__ConnectionString), falling back to
        // ConnectionStrings:Redis for backward compatibility (in Docker this
        // is the `redis` Compose service). It is for caching only:
        // correctness (receipt numbering, concurrency) always comes from
        // PostgreSQL — never from Redis (project rule). AbortOnConnectFail
        // is forced off so a briefly unavailable Redis cannot stop the API
        // from starting; the multiplexer reconnects in the background.
        var redisConnectionString = configuration["Redis:ConnectionString"]
            ?? configuration.GetConnectionString("Redis");
        if (!string.IsNullOrWhiteSpace(redisConnectionString))
        {
            services.AddSingleton<IConnectionMultiplexer>(_ =>
            {
                var options = ConfigurationOptions.Parse(redisConnectionString);
                options.AbortOnConnectFail = false;
                return ConnectionMultiplexer.Connect(options);
            });
        }

        // Cache: Redis-backed when Redis is configured, otherwise a no-op
        // (services always fall back to PostgreSQL). TTL is configurable via
        // Cache:DefaultTtlMinutes (default 5 minutes). Keys are namespaced
        // via Cache:Namespace or, by default, a deterministic prefix derived
        // from the PostgreSQL connection string, so environments sharing one
        // Redis cannot serve each other's cached rows.
        var cacheTtlMinutes = int.TryParse(configuration["Cache:DefaultTtlMinutes"], out var parsedTtlMinutes)
            ? parsedTtlMinutes
            : 5;
        var cacheTtl = cacheTtlMinutes > 0 ? TimeSpan.FromMinutes(cacheTtlMinutes) : TimeSpan.FromMinutes(5);
        if (!string.IsNullOrWhiteSpace(redisConnectionString))
        {
            services.AddSingleton<ICacheService>(sp =>
                new RedisCacheService(sp.GetRequiredService<IConnectionMultiplexer>(), cacheTtl, RedisCacheService.ResolveNamespacePrefix(configuration["Cache:Namespace"], connectionString)));
        }
        else
        {
            services.AddSingleton<ICacheService, NoOpCacheService>();
        }

        // FluentValidation validators from the Application assembly.
        services.AddValidatorsFromAssembly(typeof(BranchService).Assembly);

        services.AddScoped<IBranchRepository, BranchRepository>();
        services.AddScoped<IBranchReceiptCounterRepository, BranchReceiptCounterRepository>();
        services.AddScoped<IProgramRepository, ProgramRepository>();
        services.AddScoped<IStudentRepository, StudentRepository>();
        services.AddScoped<ICourseRepository, CourseRepository>();
        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IReceiptNumberAllocator, ReceiptNumberAllocator>();
        services.AddScoped<IBranchService, BranchService>();
        services.AddScoped<IProgramService, ProgramService>();
        services.AddScoped<ICourseService, CourseService>();
        services.AddScoped<IAdmissionService, AdmissionService>();
        services.AddScoped<IStudentService, StudentService>();
        services.AddScoped<IPaymentService, PaymentService>();
        services.AddScoped<IDailyCollectionService, DailyCollectionService>();
        services.AddScoped<IBranchDueReportService, BranchDueReportService>();

        return services;
    }
}
