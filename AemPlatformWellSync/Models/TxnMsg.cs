namespace AemPlatformWellSync.Models;

// Message consumed from the Client queue
public class TxnMsg
{
    public required string transactionId { get; set; }
    public decimal transactionAmount { get; set; }
    public DateTimeOffset transactionTimestamp { get; set; }
}
