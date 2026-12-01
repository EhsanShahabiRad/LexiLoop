using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Api.BackgroundServices;

public sealed class DictionaryCoreCoverageWorker(
    IServiceScopeFactory scopes, DictionaryCoreCoveragePolicy policy, DictionaryQueryRuntimePolicy? queryPolicy = null) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        (policy.Enabled || queryPolicy?.Enabled == true) ? Task.WhenAll(RunAsync(stoppingToken), RunAsync(stoppingToken)) : Task.CompletedTask;

    private async Task RunAsync(CancellationToken token)
    {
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
            catch (Exception)
            {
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
