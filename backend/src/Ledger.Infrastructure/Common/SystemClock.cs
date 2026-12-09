using Ledger.Application.Common.Interfaces;

namespace Ledger.Infrastructure.Common;

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
