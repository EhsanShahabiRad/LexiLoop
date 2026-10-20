using LexiLoop.Domain.Models.Dictionary;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class DictionarySourceConfiguration : IEntityTypeConfiguration<DictionarySource>
{
    public void Configure(EntityTypeBuilder<DictionarySource> builder)
    {
        builder.ToTable("dictionary_sources");
        builder.HasKey(source => source.Id);

        builder.Property(source => source.Id).HasColumnName("id").HasColumnType(EntityConfigurationConstants.Uuid).ValueGeneratedNever();
        builder.Property(source => source.Name).HasColumnName("name").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(source => source.Kind).HasColumnName("kind").HasColumnType(EntityConfigurationConstants.Text).HasConversion(EnumConversions.DictionarySourceKindConverter).IsRequired();
        builder.Property(source => source.Version).HasColumnName("version").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(source => source.SourceUrl).HasColumnName("source_url").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(source => source.LicenseName).HasColumnName("license_name").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(source => source.LicenseUrl).HasColumnName("license_url").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(source => source.Attribution).HasColumnName("attribution").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(source => source.Notes).HasColumnName("notes").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(source => source.IsActive).HasColumnName("is_active").IsRequired();
        builder.Property(source => source.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();
        builder.Property(source => source.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();

        builder.HasIndex(source => new { source.Name, source.Version }).IsUnique();
    }
}
