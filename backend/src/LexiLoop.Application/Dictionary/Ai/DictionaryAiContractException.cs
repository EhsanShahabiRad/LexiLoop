namespace LexiLoop.Application.Dictionary.Ai;

public sealed class DictionaryAiContractException : Exception
{
    internal DictionaryAiContractException(string reasonCode, string? validationRule = null)
        : base("The dictionary AI contract was rejected.")
    {
        ReasonCode = reasonCode;
        ValidationRule = validationRule;
    }

    public string ReasonCode { get; }
    public string? ValidationRule { get; }
}
