namespace LexiLoop.Domain.Models.Common;

internal static class DomainGuard
{
    public static string RequireText(string value, string paramName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Value is required.", paramName);
        }

        return value.Trim();
    }

    public static Guid RequireId(Guid value, string paramName)
    {
        if (value == Guid.Empty)
        {
            throw new ArgumentException("Id is required.", paramName);
        }

        return value;
    }

    public static DateTime RequireUtc(DateTime value, string paramName)
    {
        if (value.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Timestamp must be UTC.", paramName);
        }

        return value;
    }

    public static DateTime UtcNow()
    {
        return DateTime.UtcNow;
    }
}
