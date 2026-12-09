using System.Text;
using Ledger.Api.Common;
using Ledger.Application.Common.Exceptions;
using Ledger.Domain.Common;
using Microsoft.AspNetCore.Http;

namespace Ledger.IntegrationTests;

/// <summary>
/// RFC 7807 mapping checks for the global exception handler. These need no
/// database and run in every environment (unlike the LivePostgreSQL tests).
/// </summary>
public class HandlerMappingTests
{
    private static async Task<(int Status, string Body, string? ContentType)> HandleAsync(Exception exception)
    {
        var context = new DefaultHttpContext
        {
            Request =
            {
                Path = "/api/test",
            },
            Response =
            {
                Body = new MemoryStream(),
            },
        };

        var handled = await new GlobalExceptionHandler().TryHandleAsync(context, exception, CancellationToken.None);
        Assert.True(handled);

        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body, Encoding.UTF8);
        return (context.Response.StatusCode, await reader.ReadToEndAsync(), context.Response.ContentType);
    }

    [Fact]
    public async Task BusinessRuleException_MapsTo422ProblemDetails()
    {
        var (status, body, contentType) = await HandleAsync(
            new BusinessRuleException("This payment has already been reversed."));

        Assert.Equal(StatusCodes.Status422UnprocessableEntity, status);
        Assert.Contains("application/problem+json", contentType);
        Assert.Contains("Business rule violated", body);
        Assert.Contains("already been reversed", body);
    }

    [Fact]
    public async Task DomainException_StillMapsTo422Consistently()
    {
        var (status, body, _) = await HandleAsync(new DomainException("Domain rule broken"));

        Assert.Equal(StatusCodes.Status422UnprocessableEntity, status);
        Assert.Contains("Domain rule broken", body);
        Assert.IsAssignableFrom<DomainException>(new BusinessRuleException("x"));
    }

    [Fact]
    public async Task NotFoundException_MapsTo404()
    {
        var (status, body, _) = await HandleAsync(new NotFoundException("Branch", Guid.NewGuid()));

        Assert.Equal(StatusCodes.Status404NotFound, status);
        Assert.Contains("Resource not found", body);
    }

    [Fact]
    public async Task ValidationException_MapsTo400WithErrorsExtension()
    {
        var (status, body, _) = await HandleAsync(
            ValidationException.Single("amount", "Amount must be greater than zero."));

        Assert.Equal(StatusCodes.Status400BadRequest, status);
        Assert.Contains("\"errors\"", body);
        Assert.Contains("Amount must be greater than zero.", body);
    }

    [Fact]
    public async Task ConflictException_MapsTo409()
    {
        var (status, body, _) = await HandleAsync(new ConflictException("Key already used."));

        Assert.Equal(StatusCodes.Status409Conflict, status);
        Assert.Contains("Key already used.", body);
    }

    [Fact]
    public async Task DuplicateKeyException_MapsTo409()
    {
        var (status, _, _) = await HandleAsync(new DuplicateKeyException("duplicate"));

        Assert.Equal(StatusCodes.Status409Conflict, status);
    }
}
