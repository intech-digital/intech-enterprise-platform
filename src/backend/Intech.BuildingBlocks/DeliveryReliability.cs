namespace Intech.BuildingBlocks;

// Channel-independent backoff shared by email and notification delivery.
public static class DeliveryReliability
{
    public static TimeSpan RetryDelay(Guid delivery,int attempt)
    {
        var jitter=(BitConverter.ToUInt32(delivery.ToByteArray(),0)+(uint)attempt)%16;
        return TimeSpan.FromSeconds(Math.Min(1800,30*Math.Pow(2,Math.Min(attempt-1,6)))+jitter);
    }
    public static TimeSpan WithRetryAfter(Guid delivery,int attempt,TimeSpan? retryAfter)=>
        retryAfter is { } retry&&retry>RetryDelay(delivery,attempt)?retry:RetryDelay(delivery,attempt);
}
