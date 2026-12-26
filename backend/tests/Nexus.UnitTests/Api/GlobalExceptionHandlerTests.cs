using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Nexus.Api.Middleware;
using Nexus.Application.Common;
using Nexus.Domain.Exceptions;

namespace Nexus.UnitTests.Api;

public sealed class GlobalExceptionHandlerTests
{
    [Fact]
    public void Domain_exceptions_keep_their_message_and_code()
    {
        var problem = GlobalExceptionHandler.Describe(new DomainException("ticket.closed", "The ticket is closed."));

        Assert.Equal(StatusCodes.Status422UnprocessableEntity, problem.Status);
        Assert.Equal("The ticket is closed.", problem.Detail);
        Assert.Equal("ticket.closed", problem.Extensions["code"]);
    }

    [Fact]
    public void Concurrency_failures_become_a_conflict()
    {
        var problem = GlobalExceptionHandler.Describe(new DbUpdateConcurrencyException("0 rows affected"));

        Assert.Equal(StatusCodes.Status409Conflict, problem.Status);
        Assert.Equal("concurrency.conflict", problem.Extensions["code"]);
    }

    [Theory]
    [InlineData(true, StatusCodes.Status409Conflict)]
    [InlineData(false, StatusCodes.Status422UnprocessableEntity)]
    public void A_misused_idempotency_key_is_told_apart_from_one_in_use(bool isInProgress, int status)
    {
        var problem = GlobalExceptionHandler.Describe(new IdempotencyException("idempotency.x", "Explanation", isInProgress));

        Assert.Equal(status, problem.Status);
        Assert.Equal("idempotency.x", problem.Extensions["code"]);
    }

    [Fact]
    public void Unexpected_exceptions_reveal_nothing()
    {
        var problem = GlobalExceptionHandler.Describe(new InvalidOperationException("Password=hunter2"));

        Assert.Equal(StatusCodes.Status500InternalServerError, problem.Status);
        Assert.DoesNotContain("hunter2", $"{problem.Title}{problem.Detail}", StringComparison.Ordinal);
    }
}
