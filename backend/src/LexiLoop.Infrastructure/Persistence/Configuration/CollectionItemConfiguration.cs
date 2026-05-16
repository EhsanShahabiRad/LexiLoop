using LexiLoop.Domain.Models.Collections;
using LexiLoop.Domain.Models.Learning;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class CollectionItemConfiguration : IEntityTypeConfiguration<CollectionItem>
{
    public void Configure(EntityTypeBuilder<CollectionItem> builder)
    {
        builder.ToTable("collection_items");

        builder.HasKey(collectionItem => collectionItem.Id);

        builder.Property(collectionItem => collectionItem.Id)
            .HasColumnName("id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .ValueGeneratedNever();

        builder.Property(collectionItem => collectionItem.CollectionId)
            .HasColumnName("collection_id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .IsRequired();

        builder.Property(collectionItem => collectionItem.UserMeaningId)
            .HasColumnName("user_meaning_id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .IsRequired();

        builder.Property(collectionItem => collectionItem.AddedAtUtc)
            .HasColumnName("added_at_utc")
            .HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone)
            .IsRequired();

        builder.HasIndex(collectionItem => new { collectionItem.CollectionId, collectionItem.UserMeaningId })
            .IsUnique();

        builder.HasOne<Collection>()
            .WithMany()
            .HasForeignKey(collectionItem => collectionItem.CollectionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<UserMeaning>()
            .WithMany()
            .HasForeignKey(collectionItem => collectionItem.UserMeaningId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
