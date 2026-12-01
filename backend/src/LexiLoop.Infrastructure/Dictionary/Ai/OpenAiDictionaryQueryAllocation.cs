using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed class OpenAiDictionaryQueryAllocation(
    OpenAiDictionaryRunBudget budget, bool operatorAllowed = false) : IDictionaryQueryAllocation
{
    public Guid AllocationId => budget.RunId;
    public bool IsActive => !budget.Current.IsStopped;
    public bool IsOperator => operatorAllowed;
    public void Stop() => budget.Stop();
}
