using LexiLoop.Api.Controllers;
using LexiLoop.Application.Common.Exceptions;
using LexiLoop.Application.Learning;
using Microsoft.AspNetCore.Mvc;

namespace LexiLoop.Api.Tests;

public sealed class LeitnerReviewControllerTests
{
    [Fact]
    public async Task MapsQueueGradeAndConflictsWithoutAcceptingClientSchedule()
    {
        var fake = new Service(); var controller = new LeitnerReviewController(fake); var pair = Guid.NewGuid();
        var queue = await controller.Get(pair, default);
        Assert.IsType<OkObjectResult>(queue.Result); Assert.Equal(pair, fake.Pair);
        var grade = await controller.Submit(Guid.NewGuid(), new(pair, 0, true), default);
        Assert.IsType<OkObjectResult>(grade.Result);
        fake.Failure = new ConflictException("stale");
        Assert.IsType<ConflictObjectResult>((await controller.Submit(Guid.NewGuid(), new(pair, 0, true), default)).Result);
        fake.Failure = new ApplicationValidationException("not owned");
        Assert.IsType<BadRequestObjectResult>((await controller.Get(pair, default)).Result);
        Assert.IsType<BadRequestObjectResult>((await controller.Submit(Guid.NewGuid(), new(pair, 0, true), default)).Result);
    }

    private sealed class Service : ILeitnerReviewService
    {
        internal Guid Pair; internal Exception? Failure;
        public Task<LeitnerDeckDto> GetDeckAsync(Guid pair, CancellationToken cancellationToken)
        {
            Pair = pair; if (Failure is not null) throw Failure;
            return Task.FromResult(new LeitnerDeckDto(0, 0, 0, 0, 0, [], []));
        }
        public Task<LeitnerReviewResultDto> SubmitAsync(Guid id, SubmitLeitnerReviewRequest request, CancellationToken cancellationToken)
        {
            if (Failure is not null) throw Failure;
            return Task.FromResult(new LeitnerReviewResultDto(2, 1, DateTime.UtcNow.AddDays(3)));
        }
    }
}
