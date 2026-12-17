using LexiLoop.Domain.Models.Languages;
using LexiLoop.Domain.Models.Learning;
using LexiLoop.Domain.Models.Dictionary;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class UserMeaningConfiguration : IEntityTypeConfiguration<UserMeaning>
{
    public void Configure(EntityTypeBuilder<UserMeaning> builder)
    {
        builder.ToTable("user_meanings", table => table.HasCheckConstraint(
            "ck_user_meanings_leitner_box", "leitner_box >= 1 AND leitner_box <= 5"));

        builder.HasKey(userMeaning => userMeaning.Id);

        builder.Property(userMeaning => userMeaning.Id)
            .HasColumnName("id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .ValueGeneratedNever();

        builder.Property(userMeaning => userMeaning.LanguagePairId)
            .HasColumnName("language_pair_id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .IsRequired();

        builder.Property(userMeaning => userMeaning.SenseTranslationId)
            .HasColumnName("sense_translation_id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .IsRequired();

        builder.Property(userMeaning => userMeaning.LearningStatus)
            .HasColumnName("learning_status")
            .HasColumnType(EntityConfigurationConstants.Text)
            .HasConversion(EnumConversions.LearningStatusConverter)
            .IsRequired();

        builder.Property(userMeaning => userMeaning.ReviewCount)
            .HasColumnName("review_count")
            .IsConcurrencyToken()
            .IsRequired();

        builder.Property(userMeaning => userMeaning.LeitnerBox)
            .HasColumnName("leitner_box")
            .HasDefaultValue(1)
            .IsRequired();

        builder.Property(userMeaning => userMeaning.CorrectCount)
            .HasColumnName("correct_count")
            .IsRequired();

        builder.Property(userMeaning => userMeaning.IncorrectCount)
            .HasColumnName("incorrect_count")
            .IsRequired();

        builder.Property(userMeaning => userMeaning.LastReviewedAtUtc)
            .HasColumnName("last_reviewed_at_utc")
            .HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone);

        builder.Property(userMeaning => userMeaning.NextReviewAtUtc)
            .HasColumnName("next_review_at_utc")
            .HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone);

        builder.Property(userMeaning => userMeaning.AddedAtUtc)
            .HasColumnName("added_at_utc")
            .HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone)
            .IsRequired();

        builder.Property(userMeaning => userMeaning.UpdatedAtUtc)
            .HasColumnName("updated_at_utc")
            .HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone)
            .IsRequired();

        builder.HasIndex(userMeaning => new { userMeaning.LanguagePairId, userMeaning.SenseTranslationId })
            .IsUnique();

        builder.HasOne<UserLanguagePair>()
            .WithMany()
            .HasForeignKey(userMeaning => userMeaning.LanguagePairId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<SenseTranslation>()
            .WithMany()
            .HasForeignKey(userMeaning => userMeaning.SenseTranslationId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
