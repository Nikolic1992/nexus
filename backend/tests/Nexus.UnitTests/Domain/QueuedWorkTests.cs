using Nexus.Domain.Entities;

namespace Nexus.UnitTests.Domain;

public sealed class QueuedWorkTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Each_wait_is_twice_as_long_and_the_eighth_failure_is_the_last()
    {
        var message = OutboxMessage.Create("ticket.created", "{}", Now);
        var waits = new List<double>();

        for (var i = 0; i < QueuedWork.MaxAttempts; i++)
        {
            Assert.Null(message.FailedAt);
            Assert.Equal(i == QueuedWork.MaxAttempts - 1, message.Postpone("TimeoutException", Now));
            waits.Add((message.NextAttemptAt - Now).TotalSeconds);
        }

        Assert.Equal([10, 20, 40, 80, 160, 320, 640, 1280], waits);
        Assert.Equal((8, Now, "TimeoutException"), (message.Attempts, message.FailedAt, message.LastError));
        Assert.Null(message.ProcessedAt);
    }

    [Fact]
    public void Trying_again_gives_all_attempts_back_and_remembers_the_reason()
    {
        var message = OutboxMessage.Create("ticket.created", "{}", Now);

        for (var i = 0; i < QueuedWork.MaxAttempts; i++)
        {
            message.Postpone(new string('x', 500), Now);
        }

        var later = Now.AddDays(3);
        message.TryAgain(later);

        Assert.Equal((0, later, null), (message.Attempts, message.NextAttemptAt, message.FailedAt));
        Assert.Equal(QueuedWork.LastErrorMaxLength, message.LastError!.Length);
        Assert.False(message.Postpone("TimeoutException", later));
    }
}
