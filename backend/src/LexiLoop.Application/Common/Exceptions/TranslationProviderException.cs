namespace LexiLoop.Application.Common.Exceptions;

public sealed class TranslationProviderException(string message, Exception? innerException = null)
    : Exception(message, innerException);
