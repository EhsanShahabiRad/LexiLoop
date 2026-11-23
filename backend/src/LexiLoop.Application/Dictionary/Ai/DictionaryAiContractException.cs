namespace LexiLoop.Application.Dictionary.Ai;

public sealed class DictionaryAiContractException : Exception
{
    internal DictionaryAiContractException(string reasonCode)
        : base("The dictionary AI contract was rejected.")
    {
        ReasonCode = reasonCode;
    }

    public string ReasonCode { get; }
}
