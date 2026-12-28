namespace Accord.Worker;

public sealed class DispatchWorkerOptions
{
    public int BatchSize { get; set; } = 20;
    public int PollIntervalSeconds { get; set; } = 5;
    public int MaxAttempts { get; set; } = 10;
    public int BaseRetryDelaySeconds { get; set; } = 5;
    public int MaxRetryDelaySeconds { get; set; } = 3600;

    public bool IsValid =>
        BatchSize is >= 1 and <= 500 &&
        PollIntervalSeconds is >= 1 and <= 60 &&
        MaxAttempts is >= 1 and <= 50 &&
        BaseRetryDelaySeconds is >= 1 and <= 3600 &&
        MaxRetryDelaySeconds >= BaseRetryDelaySeconds && MaxRetryDelaySeconds <= 86400;
}

public sealed class ScheduledOutageOptions
{
    public Guid WorkerActorUserId { get; set; }
    public int PollIntervalSeconds { get; set; } = 15;

    public bool IsValid => WorkerActorUserId != Guid.Empty && PollIntervalSeconds is >= 1 and <= 3600;
}
