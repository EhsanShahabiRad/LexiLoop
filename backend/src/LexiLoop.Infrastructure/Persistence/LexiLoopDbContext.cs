using LexiLoop.Domain.Models.Collections;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using LexiLoop.Domain.Models.Learning;
using LexiLoop.Domain.Models.Users;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Persistence;

public class LexiLoopDbContext(DbContextOptions<LexiLoopDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();

    public DbSet<Language> Languages => Set<Language>();

    public DbSet<UserLanguagePair> UserLanguagePairs => Set<UserLanguagePair>();

    public DbSet<Word> Words => Set<Word>();

    public DbSet<PartOfSpeech> PartsOfSpeech => Set<PartOfSpeech>();

    public DbSet<Meaning> Meanings => Set<Meaning>();

    public DbSet<UserMeaning> UserMeanings => Set<UserMeaning>();

    public DbSet<Collection> Collections => Set<Collection>();

    public DbSet<CollectionItem> CollectionItems => Set<CollectionItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(LexiLoopDbContext).Assembly);
    }
}
