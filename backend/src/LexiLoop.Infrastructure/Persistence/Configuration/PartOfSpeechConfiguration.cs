using LexiLoop.Domain.Models.Dictionary;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class PartOfSpeechConfiguration : IEntityTypeConfiguration<PartOfSpeech>
{
    public void Configure(EntityTypeBuilder<PartOfSpeech> builder)
    {
        builder.ToTable("parts_of_speech");

        builder.HasKey(partOfSpeech => partOfSpeech.Id);

        builder.Property(partOfSpeech => partOfSpeech.Id)
            .HasColumnName("id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .ValueGeneratedNever();

        builder.Property(partOfSpeech => partOfSpeech.Name)
            .HasColumnName("name")
            .HasMaxLength(40)
            .IsRequired();

        builder.Property(partOfSpeech => partOfSpeech.Code)
            .HasColumnName("code")
            .HasMaxLength(40)
            .IsRequired();

        builder.Property(partOfSpeech => partOfSpeech.SortOrder)
            .HasColumnName("sort_order")
            .HasDefaultValue(0)
            .IsRequired();

        builder.Property(partOfSpeech => partOfSpeech.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone)
            .IsRequired();

        builder.Property(partOfSpeech => partOfSpeech.UpdatedAtUtc)
            .HasColumnName("updated_at_utc")
            .HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone)
            .IsRequired();

        builder.HasIndex(partOfSpeech => partOfSpeech.Name)
            .IsUnique();

        builder.HasIndex(partOfSpeech => partOfSpeech.Code)
            .IsUnique();

        builder.HasData(
            new
            {
                Id = SeedData.NounPartOfSpeechId,
                Name = "Noun",
                Code = "noun",
                SortOrder = 1,
                CreatedAtUtc = SeedData.SeededAtUtc,
                UpdatedAtUtc = SeedData.SeededAtUtc
            },
            new
            {
                Id = SeedData.VerbPartOfSpeechId,
                Name = "Verb",
                Code = "verb",
                SortOrder = 2,
                CreatedAtUtc = SeedData.SeededAtUtc,
                UpdatedAtUtc = SeedData.SeededAtUtc
            },
            new
            {
                Id = SeedData.AdjectivePartOfSpeechId,
                Name = "Adjective",
                Code = "adjective",
                SortOrder = 3,
                CreatedAtUtc = SeedData.SeededAtUtc,
                UpdatedAtUtc = SeedData.SeededAtUtc
            },
            new
            {
                Id = SeedData.AdverbPartOfSpeechId,
                Name = "Adverb",
                Code = "adverb",
                SortOrder = 4,
                CreatedAtUtc = SeedData.SeededAtUtc,
                UpdatedAtUtc = SeedData.SeededAtUtc
            },
            new
            {
                Id = SeedData.UnknownPartOfSpeechId,
                Name = "Unknown",
                Code = "unknown",
                SortOrder = 99,
                CreatedAtUtc = SeedData.SeededAtUtc,
                UpdatedAtUtc = SeedData.SeededAtUtc
            });
    }
}
