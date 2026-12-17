namespace AemPlatformWellSync.Models;

// Published to the Persistor exchange: the original message and the API response
public class TxnResponsePst
{
    public required TxnMsg txn { get; set; }
    public required TxnResponse response { get; set; }
}
