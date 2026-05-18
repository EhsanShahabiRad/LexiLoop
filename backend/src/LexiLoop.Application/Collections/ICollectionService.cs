namespace LexiLoop.Application.Collections;

public interface ICollectionService
{
    Task<CollectionDto> CreateCollectionAsync(
        CreateCollectionRequest request,
        CancellationToken cancellationToken = default);

    Task<CollectionDto> RenameCollectionAsync(
        Guid collectionId,
        RenameCollectionRequest request,
        CancellationToken cancellationToken = default);

    Task DeleteCollectionAsync(
        Guid collectionId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CollectionDto>> GetCollectionsAsync(
        Guid languagePairId,
        CancellationToken cancellationToken = default);

    Task<CollectionItemDto> AddItemAsync(
        Guid collectionId,
        Guid userMeaningId,
        CancellationToken cancellationToken = default);

    Task RemoveItemAsync(
        Guid collectionId,
        Guid userMeaningId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CollectionItemDto>> GetItemsAsync(
        Guid collectionId,
        CancellationToken cancellationToken = default);
}
