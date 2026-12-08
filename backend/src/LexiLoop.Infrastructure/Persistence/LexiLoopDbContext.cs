using LexiLoop.Domain.Models.Collections;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using LexiLoop.Domain.Models.Learning;
using LexiLoop.Domain.Models.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;

namespace LexiLoop.Infrastructure.Persistence;

public class LexiLoopDbContext(DbContextOptions<LexiLoopDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();

    public DbSet<Language> Languages => Set<Language>();

    public DbSet<UserLanguagePair> UserLanguagePairs => Set<UserLanguagePair>();

    public DbSet<DictionarySource> DictionarySources => Set<DictionarySource>();

    public DbSet<PartOfSpeech> PartsOfSpeech => Set<PartOfSpeech>();

    public DbSet<Word> Words => Set<Word>();

    public DbSet<WordLexeme> WordLexemes => Set<WordLexeme>();

    public DbSet<WordSense> WordSenses => Set<WordSense>();

    public DbSet<WordSenseDefinition> WordSenseDefinitions => Set<WordSenseDefinition>();

    public DbSet<SenseTranslation> SenseTranslations => Set<SenseTranslation>();

    public DbSet<WordForm> WordForms => Set<WordForm>();

    public DbSet<WordGrammarProfile> WordGrammarProfiles => Set<WordGrammarProfile>();

    public DbSet<ExampleSentence> ExampleSentences => Set<ExampleSentence>();

    public DbSet<Pronunciation> Pronunciations => Set<Pronunciation>();

    public DbSet<LexicalRelation> LexicalRelations => Set<LexicalRelation>();

    public DbSet<DictionaryComponentState> DictionaryComponentStates => Set<DictionaryComponentState>();

    public DbSet<DictionaryAiWorkItem> DictionaryAiWorkItems => Set<DictionaryAiWorkItem>();

    public DbSet<DictionaryCorrectionProposal> DictionaryCorrectionProposals => Set<DictionaryCorrectionProposal>();

    public DbSet<DictionaryCorrectionProposalRevision> DictionaryCorrectionProposalRevisions => Set<DictionaryCorrectionProposalRevision>();
    public DbSet<DictionaryCorrectionReviewRevision> DictionaryCorrectionReviewRevisions => Set<DictionaryCorrectionReviewRevision>();
    public DbSet<DictionaryCorrectionReviewEvent> DictionaryCorrectionReviewEvents => Set<DictionaryCorrectionReviewEvent>();

    public DbSet<DictionaryQueryOperation> DictionaryQueryOperations => Set<DictionaryQueryOperation>();

    public DbSet<DictionaryQueryPage> DictionaryQueryPages => Set<DictionaryQueryPage>();

    public DbSet<DictionaryQueryCandidate> DictionaryQueryCandidates => Set<DictionaryQueryCandidate>();

    public DbSet<DictionaryQueryJob> DictionaryQueryJobs => Set<DictionaryQueryJob>();

    public DbSet<DictionaryQueryAttempt> DictionaryQueryAttempts => Set<DictionaryQueryAttempt>();

    public DbSet<DictionaryQueryResult> DictionaryQueryResults => Set<DictionaryQueryResult>();

    public DbSet<UserMeaning> UserMeanings => Set<UserMeaning>();

    public DbSet<Collection> Collections => Set<Collection>();

    public DbSet<CollectionTag> CollectionTags => Set<CollectionTag>();

    public DbSet<CollectionItem> CollectionItems => Set<CollectionItem>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Conventions.Remove(typeof(ForeignKeyIndexConvention));
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(LexiLoopDbContext).Assembly);
    }
}
