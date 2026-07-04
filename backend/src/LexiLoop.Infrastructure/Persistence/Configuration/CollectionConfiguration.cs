using LexiLoop.Domain.Models.Collections;
using LexiLoop.Domain.Models.Languages;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class CollectionConfiguration : IEntityTypeConfiguration<Collection>
{
    public void Configure(EntityTypeBuilder<Collection> builder)
    {
        builder.ToTable("collections");

        builder.HasKey(collection => collection.Id);

        builder.Property(collection => collection.Id)
            .HasColumnName("id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .ValueGeneratedNever();

        builder.Property(collection => collection.LanguagePairId)
            .HasColumnName("language_pair_id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .IsRequired();

        builder.Property(collection => collection.Name)
            .HasColumnName("name")
            .HasMaxLength(120)
            .IsRequired();

        builder.Property(collection => collection.NormalizedName)
            .HasColumnName("normalized_name")
            .HasMaxLength(120)
            .IsRequired();

        builder.Property(collection => collection.Kind)
            .HasColumnName("kind")
            .HasMaxLength(30)
            .HasConversion(EnumConversions.CollectionKindConverter)
            .HasDefaultValue(CollectionKind.Custom)
            .IsRequired();

        builder.Property(collection => collection.Color)
            .HasColumnName("color")
            .HasMaxLength(20);

        builder.Property(collection => collection.IsSystem)
            .HasColumnName("is_system")
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(collection => collection.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone)
            .IsRequired();

        builder.Property(collection => collection.UpdatedAtUtc)
            .HasColumnName("updated_at_utc")
            .HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone)
            .IsRequired();

        builder.Ignore(collection => collection.Tags);

        builder.HasMany(collection => collection.CollectionTags)
            .WithOne()
            .HasForeignKey(collectionTag => collectionTag.CollectionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(collection => collection.CollectionTags)
            .HasField("_tags")
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(collection => new { collection.LanguagePairId, collection.NormalizedName })
            .IsUnique();

        builder.HasOne<UserLanguagePair>()
            .WithMany()
            .HasForeignKey(collection => collection.LanguagePairId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
