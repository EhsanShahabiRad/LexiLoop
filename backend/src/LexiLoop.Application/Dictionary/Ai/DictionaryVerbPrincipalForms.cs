using System.Text;
using System.Text.RegularExpressions;
using LexiLoop.Domain.Models.Dictionary;

namespace LexiLoop.Application.Dictionary.Ai;

public static class DictionaryVerbPrincipalForms
{
    public static IReadOnlyList<DictionaryAiAtomicForm> From(DictionaryAiGrammarProfile profile, string lemma)
    {
        var forms = new List<DictionaryAiAtomicForm>();
        foreach (var feature in profile.PrincipalParts.Where(f => f.AssessmentStatus == "known"
            && f.Key is "infinitive" or "present_3sg" or "preterite" or "past_participle"))
        foreach (var value in feature.Values)
        {
            if (value.Length is < 1 or > 256 || !value.IsNormalized(NormalizationForm.FormC)
                || !Regex.IsMatch(value,@"\A[\p{L}\p{M}]+\z")
                || feature.Key == "infinitive" && Word.Normalize(value) != Word.Normalize(lemma)) continue;
            forms.Add(feature.Key == "present_3sg"
                ? new(value,feature.Key,"indicative","present","third","singular")
                : new(value,feature.Key,null,null,null,null));
        }
        return forms.Distinct().ToArray();
    }
}
