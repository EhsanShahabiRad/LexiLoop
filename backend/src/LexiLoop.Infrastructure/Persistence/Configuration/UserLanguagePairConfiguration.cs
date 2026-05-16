using LexiLoop.Domain.Models.Languages;
using LexiLoop.Domain.Models.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class UserLanguagePairConfiguration : IEntityTypeConfiguration<UserLanguagePair>
{
    public void Configure(EntityTypeBuilder<UserLanguagePair> builder)
    {
        builder.ToTable("user_language_pairs");

        builder.HasKey(languagePair => languagePair.Id);

        builder.Property(languagePair => languagePair.Id)
            .HasColumnName("id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .ValueGeneratedNever();

        builder.Property(languagePair => languagePair.UserId)
            .HasColumnName("user_id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .IsRequired();

        builder.Property(languagePair => languagePair.SourceLanguageId)
            .HasColumnName("source_language_id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .IsRequired();

        builder.Property(languagePair => languagePair.TargetLanguageId)
            .HasColumnName("target_language_id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .IsRequired();

        builder.Property(languagePair => languagePair.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone)
            .IsRequired();

        builder.Property(languagePair => languagePair.UpdatedAtUtc)
            .HasColumnName("updated_at_utc")
            .HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone)
            .IsRequired();

        builder.HasIndex(languagePair => new
            {
                languagePair.UserId,
                languagePair.SourceLanguageId,
                languagePair.TargetLanguageId
            })
            .IsUnique();

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(languagePair => languagePair.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Language>()
            .WithMany()
            .HasForeignKey(languagePair => languagePair.SourceLanguageId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Language>()
            .WithMany()
            .HasForeignKey(languagePair => languagePair.TargetLanguageId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
