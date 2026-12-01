using System.Text.Json;
using LexiLoop.Application.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Services;

namespace LexiLoop.Infrastructure.Dictionary.Evaluation;

public static class DictionaryQueryEvaluationSnapshotVerifier
{
    public static async Task<DictionaryQueryEvaluationReference> PrepareAsync(DictionaryQueryEvaluationReference reference,
        CancellationToken token = default)
    {
        if (DictionaryQueryEvaluationReferences.Validate(reference, DateTime.UtcNow, false).Count != 0)
            throw new InvalidOperationException("The linguistic reference must be complete before snapshot verification.");
        var database = await DictionaryEvaluationDatabase.CreateAsync(token);
        var now = DateTime.UtcNow;
        var linguistic = reference.LinguisticReference;
        var proofs = new List<DictionaryQueryEvaluationSnapshotProof>();
        foreach (var test in linguistic.Cases.Where(item => item.Request is not null))
            foreach (var snapshot in test.SnapshotIds)
            {
                string? previous = null;
                for (var iteration = 0; iteration < 2; iteration++)
                {
                    var target = await database.CreateQuerySnapshotAsync(linguistic, test, snapshot, now, token);
                    await using var db = new LexiLoopDbContext(target.Options);
                    var store = new EfDictionaryLookupService(db, new FakeCurrentUserService());
                    var query = test.Request!;
                    var matches = await store.FindAsync(new(query.Text, query.QueryLanguage, "de", "en",
                        "de-verb-v1", DateTime.UtcNow), token);
                    var response = new DictionaryResolutionResultDto(query.Text, query.QueryLanguage, "de", "en", "found", matches);
                    var projected = await DictionaryEvaluationProjection.ReadAsync(db, response, token);
                    var description = await target.DescribeAsync(test.Id, snapshot, token);
                    if (await target.PersonalRowsAsync(token) != 0)
                        throw new InvalidOperationException("A synthetic snapshot contains personal state.");
                    var expected = snapshot is "cold" or "preloaded_missing_core" ? 0
                        : snapshot == "preloaded_mixed_homograph" ? 1 : test.RequiredLexemes.Count;
                    if (projected.Count != expected)
                        throw new InvalidOperationException("The frozen snapshot cannot reproduce its expected canonical lookup: "
                            + test.Id + "/" + snapshot + ".");
                    var logical = JsonSerializer.Serialize(new
                    {
                        description.Tables, description.Lexemes, description.Senses, description.Translations,
                        Owners = projected.OrderBy(item => item.Lemma).ThenBy(item => item.VariantCode).Select(owner => new
                        {
                            owner.Lemma, owner.PartOfSpeech, owner.EntryKind, owner.VariantCode,
                            Senses = owner.Senses.Select(sense => new
                            {
                                sense.Definition, Translations = sense.EnglishTranslations.Order(),
                                Synonyms = sense.Synonyms.Order(), Antonyms = sense.Antonyms.Order()
                            }).OrderBy(sense => sense.Definition),
                            Ipa = owner.Ipa.Order(), Forms = owner.AtomicForms.OrderBy(form => form.FormText),
                            owner.Grammar?.Classification, owner.Grammar?.PrincipalParts, owner.Grammar?.ActiveParadigms,
                            Valency = owner.Senses.Select(sense => sense.Valency is null ? null
                                : sense.Valency with { SenseRef = sense.Definition ?? string.Empty }).OrderBy(item => item?.SenseRef),
                            owner.CompleteDimensions
                        })
                    });
                    if (previous is not null && previous != logical)
                        throw new InvalidOperationException("The snapshot's logical contents were not reproducible.");
                    previous = logical;
                }
                proofs.Add(new(DictionaryQueryEvaluationReferences.ProofVersion, test.Id, snapshot, DateTime.UtcNow, 28, true, true));
            }
        var completed = reference with
        {
            Status = "frozen_query_reference_baseline", FrozenAtUtc = DateTime.UtcNow, SnapshotProofs = proofs
        };
        if (DictionaryQueryEvaluationReferences.Validate(completed, DateTime.UtcNow).Count != 0)
            throw new InvalidOperationException("The completed snapshot evidence did not satisfy the freeze contract.");
        return completed;
    }
}
