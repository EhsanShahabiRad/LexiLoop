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

        builder.Property(word => word.Id).HasColumnName("id").HasColumnType(EntityConfigurationConstants.Uuid).ValueGeneratedNever();
        builder.Property(word => word.LanguageId).HasColumnName("language_id").HasColumnType(EntityConfigurationConstants.Uuid).IsRequired();
        builder.Property(word => word.Text).HasColumnName("text").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(word => word.NormalizedText).HasColumnName("normalized_text").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(word => word.SearchText).HasColumnName("search_text").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(word => word.SortText).HasColumnName("sort_text").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(word => word.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();
        builder.Property(word => word.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();

        builder.HasMany(word => word.Lexemes)
            .WithOne(lexeme => lexeme.Word)
            .HasForeignKey(lexeme => lexeme.WordId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(word => word.Lexemes).HasField("_lexemes").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(word => new { word.LanguageId, word.NormalizedText }).IsUnique();
        builder.HasIndex(word => new { word.LanguageId, word.SearchText });
        builder.HasIndex(word => new { word.LanguageId, word.SortText });

        builder.HasOne<Language>().WithMany().HasForeignKey(word => word.LanguageId).OnDelete(DeleteBehavior.Restrict);
    }
}
