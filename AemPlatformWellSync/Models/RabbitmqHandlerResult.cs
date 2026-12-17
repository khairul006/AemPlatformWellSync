namespace AemPlatformWellSync.Models;


public class RabbitmqHandlerResult
{
    public MessageAction Action { get; set; }
    public int? RetryDelayMs { get; set; }
}

public enum MessageAction
{
    Ack,       // message completed
    Nack,      // message failed and requeu directly
    Retry,     // retry with policy
    Dead       // permanent failure, drop message
}

// Retry n waits DelaysMs[n]; past the last delay the message is dead
public class RetryPolicy
{
    public int[] DelaysMs { get; set; } = [];
}