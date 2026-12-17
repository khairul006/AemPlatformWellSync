namespace AemPlatformWellSync.Interfaces;

public interface IAuthService
{
    Task<string> GetTokenAsync(CancellationToken cancellationToken = default);
}
