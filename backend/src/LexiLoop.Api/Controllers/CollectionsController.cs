using LexiLoop.Application.Collections;
using LexiLoop.Application.Common.Exceptions;
using Microsoft.AspNetCore.Mvc;

namespace LexiLoop.Api.Controllers;

[ApiController]
[Route("api/collections")]
public sealed class CollectionsController(ICollectionService collectionService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CollectionDto>>> GetCollections(
        [FromQuery] Guid languagePairId,
        CancellationToken cancellationToken)
    {
        try
        {
            var collections = await collectionService.GetCollectionsAsync(languagePairId, cancellationToken);

            return Ok(collections);
        }
        catch (ApplicationValidationException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    [HttpPost]
    public async Task<ActionResult<CollectionDto>> CreateCollection(
        CreateCollectionRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var collection = await collectionService.CreateCollectionAsync(request, cancellationToken);

            return Ok(collection);
        }
        catch (ApplicationValidationException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
        catch (ConflictException exception)
        {
            return Conflict(new { error = exception.Message });
        }
    }

    [HttpPatch("{collectionId:guid}")]
    public async Task<ActionResult<CollectionDto>> RenameCollection(
        Guid collectionId,
        RenameCollectionRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var collection = await collectionService.RenameCollectionAsync(collectionId, request, cancellationToken);

            return Ok(collection);
        }
        catch (ApplicationValidationException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
        catch (ConflictException exception)
        {
            return Conflict(new { error = exception.Message });
        }
    }

    [HttpDelete("{collectionId:guid}")]
    public async Task<IActionResult> DeleteCollection(
        Guid collectionId,
        CancellationToken cancellationToken)
    {
        try
        {
            await collectionService.DeleteCollectionAsync(collectionId, cancellationToken);

            return NoContent();
        }
        catch (ApplicationValidationException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    [HttpGet("{collectionId:guid}/items")]
    public async Task<ActionResult<IReadOnlyList<CollectionItemDto>>> GetItems(
        Guid collectionId,
        CancellationToken cancellationToken)
    {
        try
        {
            var items = await collectionService.GetItemsAsync(collectionId, cancellationToken);

            return Ok(items);
        }
        catch (ApplicationValidationException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    [HttpPost("{collectionId:guid}/items/{userMeaningId:guid}")]
    public async Task<ActionResult<CollectionItemDto>> AddItem(
        Guid collectionId,
        Guid userMeaningId,
        CancellationToken cancellationToken)
    {
        try
        {
            var item = await collectionService.AddItemAsync(collectionId, userMeaningId, cancellationToken);

            return Ok(item);
        }
        catch (ApplicationValidationException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    [HttpDelete("{collectionId:guid}/items/{userMeaningId:guid}")]
    public async Task<IActionResult> RemoveItem(
        Guid collectionId,
        Guid userMeaningId,
        CancellationToken cancellationToken)
    {
        try
        {
            await collectionService.RemoveItemAsync(collectionId, userMeaningId, cancellationToken);

            return NoContent();
        }
        catch (ApplicationValidationException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }
}
