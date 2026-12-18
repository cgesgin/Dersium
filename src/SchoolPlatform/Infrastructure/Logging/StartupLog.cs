namespace SchoolPlatform.Infrastructure.Logging;

/// <summary>Source-generated, allocation-free log messages for host startup.</summary>
internal static partial class StartupLog
{
    [LoggerMessage(EventId = 1000, Level = LogLevel.Information,
        Message = "SchoolPlatform starting in {Environment} environment")]
    public static partial void Starting(ILogger logger, string environment);

    [LoggerMessage(EventId = 1001, Level = LogLevel.Warning,
        Message = "ConnectionStrings:{Name} is not configured; /health/ready will report Unhealthy")]
    public static partial void ConnectionStringMissing(ILogger logger, string name);
}
