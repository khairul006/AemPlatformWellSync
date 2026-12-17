namespace AemPlatformWellSync.Interfaces;

public interface IElasticSearchService
{
    // Create or replace the document with this id (PUT _doc/{id})
    Task<(object data, int status)> IndexDocumentAsync(
        string id,
        object document,
        CancellationToken cancellationToken = default);

    // Partial update or upsert of the document with this id (POST _update/{id})
    Task<(object data, int status)> UpdateDocumentAsync(
        string id,
        object updateBody,
        CancellationToken cancellationToken = default);
}
