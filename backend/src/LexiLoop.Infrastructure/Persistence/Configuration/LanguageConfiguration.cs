using LexiLoop.Domain.Models.Languages;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class LanguageConfiguration : IEntityTypeConfiguration<Language>
{
    public void Configure(EntityTypeBuilder<Language> builder)
    {
        builder.ToTable("languages");
        builder.HasKey(language => language.Id);

        builder.Property(language => language.Id).HasColumnName("id").HasColumnType(EntityConfigurationConstants.Uuid).ValueGeneratedNever();
        builder.Property(language => language.Code).HasColumnName("code").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(language => language.Name).HasColumnName("name").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(language => language.NativeName).HasColumnName("native_name").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(language => language.IsActive).HasColumnName("is_active").IsRequired();
        builder.Property(language => language.SortOrder).HasColumnName("sort_order").IsRequired();
        builder.Property(language => language.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();
        builder.Property(language => language.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();

        builder.HasIndex(language => language.Code).IsUnique();

        builder.HasData(
            new
            {
                Id = SeedData.EnglishLanguageId,
                Code = "en",
                Name = "English",
                NativeName = "English",
                IsActive = true,
                SortOrder = 1,
                CreatedAtUtc = SeedData.SeededAtUtc,
                UpdatedAtUtc = SeedData.SeededAtUtc
            },
            new
            {
                Id = SeedData.GermanLanguageId,
                Code = "de",
                Name = "German",
                NativeName = "Deutsch",
                IsActive = true,
                SortOrder = 2,
                CreatedAtUtc = SeedData.SeededAtUtc,
                UpdatedAtUtc = SeedData.SeededAtUtc
            });
    }
}
