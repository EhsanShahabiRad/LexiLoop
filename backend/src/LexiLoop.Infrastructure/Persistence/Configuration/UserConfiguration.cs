using LexiLoop.Domain.Models.Languages;
using LexiLoop.Domain.Models.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users");

        builder.HasKey(user => user.Id);

        builder.Property(user => user.Id)
            .HasColumnName("id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .ValueGeneratedNever();

        builder.Property(user => user.FirebaseUid)
            .HasColumnName("firebase_uid")
            .HasColumnType(EntityConfigurationConstants.Text)
            .IsRequired();

        builder.Property(user => user.Email)
            .HasColumnName("email")
            .HasColumnType(EntityConfigurationConstants.Text)
            .IsRequired();

        builder.Property(user => user.DisplayName)
            .HasColumnName("display_name")
            .HasColumnType(EntityConfigurationConstants.Text);

        builder.Property(user => user.PhotoUrl)
            .HasColumnName("photo_url")
            .HasColumnType(EntityConfigurationConstants.Text);

        builder.Property(user => user.IsEmailVerified)
            .HasColumnName("is_email_verified")
            .IsRequired();

        builder.Property(user => user.Role)
            .HasColumnName("role")
            .HasColumnType(EntityConfigurationConstants.Text)
            .HasConversion(EnumConversions.UserRoleConverter)
            .IsRequired();

        builder.Property(user => user.PreferredSourceLanguageId)
            .HasColumnName("preferred_source_language_id")
            .HasColumnType(EntityConfigurationConstants.Uuid);

        builder.Property(user => user.PreferredTargetLanguageId)
            .HasColumnName("preferred_target_language_id")
            .HasColumnType(EntityConfigurationConstants.Uuid);

        builder.Property(user => user.LastLoginAtUtc)
            .HasColumnName("last_login_at_utc")
            .HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone);

        builder.Property(user => user.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone)
            .IsRequired();

        builder.Property(user => user.UpdatedAtUtc)
            .HasColumnName("updated_at_utc")
            .HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone)
            .IsRequired();

        builder.HasIndex(user => user.FirebaseUid)
            .IsUnique();

        builder.HasIndex(user => user.Email)
            .IsUnique();

        builder.HasOne<Language>()
            .WithMany()
            .HasForeignKey(user => user.PreferredSourceLanguageId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Language>()
            .WithMany()
            .HasForeignKey(user => user.PreferredTargetLanguageId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
