using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class WordConfiguration : IEntityTypeConfiguration<Word>
{
    public void Configure(EntityTypeBuilder<Word> builder)
    {
        builder.ToTable("words");

        builder.HasKey(word => word.Id);

        builder.Property(word => word.Id)
            .HasColumnName("id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .ValueGeneratedNever();

        builder.Property(word => word.LanguageId)
            .HasColumnName("language_id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .IsRequired();

        builder.Property(word => word.EntryKind)
            .HasColumnName("entry_kind")
            .HasMaxLength(30)
            .HasConversion(EnumConversions.LexicalEntryKindConverter)
            .HasDefaultValue(LexicalEntryKind.Word)
            .IsRequired();

        builder.Property(word => word.Text)
            .HasColumnName("text")
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(word => word.NormalizedText)
            .HasColumnName("normalized_text")
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(word => word.SortText)
            .HasColumnName("sort_text")
            .HasMaxLength(200);

        builder.Property(word => word.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone)
            .IsRequired();

        builder.Property(word => word.UpdatedAtUtc)
            .HasColumnName("updated_at_utc")
            .HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone)
            .IsRequired();

        builder.HasMany(word => word.Senses)
            .WithOne()
            .HasForeignKey(sense => sense.WordId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(word => word.Forms)
            .WithOne()
            .HasForeignKey(wordForm => wordForm.WordId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(word => word.GrammarProfiles)
            .WithOne()
            .HasForeignKey(grammarProfile => grammarProfile.WordId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(word => word.Pronunciations)
            .WithOne()
            .HasForeignKey(pronunciation => pronunciation.WordId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(word => word.Senses)
            .HasField("_senses")
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Navigation(word => word.Forms)
            .HasField("_forms")
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Navigation(word => word.GrammarProfiles)
            .HasField("_grammarProfiles")
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Navigation(word => word.Pronunciations)
            .HasField("_pronunciations")
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(word => new { word.LanguageId, word.NormalizedText })
            .IsUnique();

        builder.HasIndex(word => new { word.LanguageId, word.SortText });

        builder.HasOne<Language>()
            .WithMany()
            .HasForeignKey(word => word.LanguageId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
