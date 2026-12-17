namespace AemPlatformWellSync.Models;

public class AemApiException : Exception
{
    public AemApiException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
