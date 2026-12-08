using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Api.BackgroundServices;

public sealed class DictionaryCoreCoverageWorker(
    IServiceScopeFactory scopes, DictionaryCoreCoveragePolicy policy, DictionaryQueryRuntimePolicy? queryPolicy = null,
    ILogger<DictionaryCoreCoverageWorker>? logger = null) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        (policy.Enabled || queryPolicy?.Enabled == true) ? Task.WhenAll(RunAsync(stoppingToken), RunAsync(stoppingToken)) : Task.CompletedTask;

    private async Task RunAsync(CancellationToken token)
    {
        var nextFailureLog = DateTimeOffset.MinValue;
        while (!token.IsCancellationRequested)
        {
            var processed = false;
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                processed = queryPolicy?.Enabled == true
                    ? await scope.ServiceProvider.GetRequiredService<IDictionaryQueryProcessor>().ProcessNextAsync(token)
                    : await scope.ServiceProvider.GetRequiredService<IDictionaryCoreCoverageProcessor>().ProcessNextAsync(token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                if (DateTimeOffset.UtcNow >= nextFailureLog)
                {
                    // Raw exception messages may contain connection details or provider content.
                    logger?.LogError("Dictionary background processing failed: ExceptionType={ExceptionType}", exception.GetType().Name);
                    nextFailureLog = DateTimeOffset.UtcNow.AddSeconds(30);
                }
            }

            if (!processed)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(1), token);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    return;
                }
            }
        }
    }
}
