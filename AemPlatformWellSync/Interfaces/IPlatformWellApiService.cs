using AemPlatformWellSync.Models.DTOs;
using AemPlatformWellSync.Models;

namespace AemPlatformWellSync.Interfaces;

public interface IPlatformWellApiService
{
    Task<IReadOnlyList<PlatformDto?>> GetPlatformWellsAsync(
        string token, CancellationToken cancellationToken = default);
}
