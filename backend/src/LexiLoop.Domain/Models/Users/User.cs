using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Users;

public class User : AggregateRoot
{
    private User()
    {
        FirebaseUid = string.Empty;
        Email = string.Empty;
    }

    public User(
        string firebaseUid,
        string email,
        string? displayName = null,
        string? photoUrl = null,
        bool isEmailVerified = false,
        UserRole role = UserRole.User)
    {
        FirebaseUid = RequireText(firebaseUid, nameof(firebaseUid));
        Email = RequireText(email, nameof(email));
        DisplayName = string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim();
        PhotoUrl = string.IsNullOrWhiteSpace(photoUrl) ? null : photoUrl.Trim();
        IsEmailVerified = isEmailVerified;
        Role = role;
        CreatedAtUtc = DateTime.UtcNow;
        UpdatedAtUtc = CreatedAtUtc;
    }

    public string FirebaseUid { get; private set; }

    public string Email { get; private set; }

    public string? DisplayName { get; private set; }

    public string? PhotoUrl { get; private set; }

    public bool IsEmailVerified { get; private set; }

    public UserRole Role { get; private set; }

    public Guid? PreferredSourceLanguageId { get; private set; }

    public Guid? PreferredTargetLanguageId { get; private set; }

    public DateTime? LastLoginAtUtc { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public void SetPreferredLanguagePair(Guid sourceLanguageId, Guid targetLanguageId)
    {
        if (sourceLanguageId == Guid.Empty)
        {
            throw new ArgumentException("Source language id is required.", nameof(sourceLanguageId));
        }

        if (targetLanguageId == Guid.Empty)
        {
            throw new ArgumentException("Target language id is required.", nameof(targetLanguageId));
        }

        if (sourceLanguageId == targetLanguageId)
        {
            throw new ArgumentException("Source and target languages must be different.", nameof(targetLanguageId));
        }

        PreferredSourceLanguageId = sourceLanguageId;
        PreferredTargetLanguageId = targetLanguageId;
        Touch();
    }

    public void RecordLogin(DateTime loggedInAtUtc)
    {
        LastLoginAtUtc = EnsureUtc(loggedInAtUtc, nameof(loggedInAtUtc));
        Touch();
    }

    public void SynchronizeIdentity(string email, string? displayName, string? photoUrl,
        bool isEmailVerified, DateTime authenticatedAtUtc)
    {
        EnsureUtc(authenticatedAtUtc, nameof(authenticatedAtUtc));
        var nextEmail = RequireText(email, nameof(email));
        var nextName = string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim();
        var nextPhoto = string.IsNullOrWhiteSpace(photoUrl) ? null : photoUrl.Trim();
        if (Email == nextEmail && DisplayName == nextName && PhotoUrl == nextPhoto
            && IsEmailVerified == isEmailVerified && LastLoginAtUtc >= authenticatedAtUtc) return;
        Email = nextEmail;
        DisplayName = nextName;
        PhotoUrl = nextPhoto;
        IsEmailVerified = isEmailVerified;
        if (LastLoginAtUtc is null || authenticatedAtUtc > LastLoginAtUtc) LastLoginAtUtc = authenticatedAtUtc;
        Touch();
    }

    private void Touch()
    {
        UpdatedAtUtc = DateTime.UtcNow;
    }

    private static string RequireText(string value, string paramName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Value is required.", paramName);
        }

        return value.Trim();
    }

    private static DateTime EnsureUtc(DateTime value, string paramName)
    {
        if (value.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Timestamp must be UTC.", paramName);
        }

        return value;
    }
}
