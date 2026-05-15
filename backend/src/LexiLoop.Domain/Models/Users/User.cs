
using LexiLoop.Domain.Model.Common;
using LexiLoop.Domain.Models.Users;

namespace LexiLoop.Domain.Model.Users
{
    public class User: AggregateRoot
    {
        public string FirebaseUid { get; protected set; }
        public string Email { get; private set; }
        public string? DisplayName { get; private set; }
        public string? PhotoUrl { get; private set; }
        public bool IsEmailVerified { get; private set; }
        public UserRole Role { get; private set; }
        public Guid? PreferredSourceLanguageId { get; private set; }
        public Guid? PreferredTargetLanguageId { get; private set; }
        public DateTime LastLogin { get; private set; }
        public DateTime CreatedAt { get; private set; }
        public DateTime UpdatedAt { get; private set; }
    }
}