using LexiLoop.Domain.Models.Collections;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class CollectionTagConfiguration : IEntityTypeConfiguration<CollectionTag>
{
    public void Configure(EntityTypeBuilder<CollectionTag> builder)
    {
        builder.ToTable("collection_tags");

        builder.HasKey(collectionTag => collectionTag.Id);

        builder.Property(collectionTag => collectionTag.Id)
            .HasColumnName("id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .ValueGeneratedNever();

        builder.Property(collectionTag => collectionTag.CollectionId)
            .HasColumnName("collection_id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .IsRequired();

        builder.Property(collectionTag => collectionTag.Name)
            .HasColumnName("name")
            .HasColumnType(EntityConfigurationConstants.Text)
            .IsRequired();

        builder.Property(collectionTag => collectionTag.NormalizedName)
            .HasColumnName("normalized_name")
            .HasColumnType(EntityConfigurationConstants.Text)
            .IsRequired();

        builder.Property(collectionTag => collectionTag.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone)
            .IsRequired();

        builder.HasIndex(collectionTag => new { collectionTag.CollectionId, collectionTag.NormalizedName })
            .IsUnique();

        builder.HasOne<Collection>()
            .WithMany(collection => collection.CollectionTags)
            .HasForeignKey(collectionTag => collectionTag.CollectionId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
