using System.Text;
using System.Text.Json;
using LexiLoop.Infrastructure.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Dictionary.Evaluation;

public sealed record DictionaryEvaluationApproval(Guid Id, decimal MaximumEur, int Repetitions,
    DateOnly FxDate, decimal UsdPerEur, string FxSourceUrl, bool OperatorControlsConfirmed)
{
    public decimal MaximumUsd => decimal.Floor(MaximumEur * UsdPerEur * 0.70m * 1_000_000m) / 1_000_000m;

    public void Validate(DateTime utcNow)
    {
        var age = DateOnly.FromDateTime(utcNow).DayNumber - FxDate.DayNumber;
        if (Id == Guid.Empty || MaximumEur is <= 0 or > 5 || Repetitions != 3
            || age is < 0 or > 7 || UsdPerEur is < 0.5m or > 2m || !OperatorControlsConfirmed
            || FxSourceUrl != "https://www.ecb.europa.eu/stats/eurofxref/eurofxref-daily.xml")
            throw new InvalidOperationException("The isolated approval, current ECB conversion and operator confirmation are required.");
    }
}

public sealed record DictionaryEvaluationApprovalState(Guid ApprovalId, string BaselineId,
    decimal MaximumUsd, decimal SettledUsd, int CompletedRepetitions,
    decimal ActiveMaximumUsd, bool Stopped, bool AllPassed, string ReferenceJson);

public sealed class DictionaryEvaluationApprovalJournal : IDisposable
{
    private readonly FileStream stream;
    private readonly object sync = new();
    private DictionaryEvaluationApprovalState state;
    private readonly bool unverifiedPilot;

    public DictionaryEvaluationApprovalJournal(string path, DictionaryEvaluationApproval approval,
        string referenceJson, DateTime utcNow) : this(path, approval, referenceJson, utcNow, false) { }

    private DictionaryEvaluationApprovalJournal(string path, DictionaryEvaluationApproval approval,
        string referenceJson, DateTime utcNow, bool unverifiedPilot)
    {
        this.unverifiedPilot = unverifiedPilot;
        approval.Validate(utcNow);
        var baselineId = DictionaryUnverifiedPilotApproval.Mode;
        if (!unverifiedPilot)
        {
            var queryReference = DictionaryQueryEvaluationReferences.IsQueryReference(referenceJson);
            var queryAudit = queryReference ? DictionaryQueryEvaluationReferences.Read(referenceJson, utcNow) : null;
            var audit = queryReference ? null : DictionaryEvaluationReferences.Read(referenceJson, utcNow);
            baselineId = queryAudit?.Reference?.LinguisticReference.BaselineId ?? audit?.Reference?.BaselineId;
            if (baselineId is null || (queryReference ? queryAudit?.Ready != true : audit?.Ready != true))
                throw new InvalidOperationException("A complete frozen reference is required before allocating a budget.");
        }
        var absolute = Path.GetFullPath(path);
        var temporaryRoot = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        if (!absolute.StartsWith(temporaryRoot, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The private evaluation journal must be inside the temporary directory.");
        var directory = Path.GetDirectoryName(absolute)!;
        for (var current = new DirectoryInfo(directory); current is not null && current.Exists; current = current.Parent)
            if ((current.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Reparse points are not permitted for private evaluation output.");
        Directory.CreateDirectory(directory);
        if (File.Exists(absolute) && (File.GetAttributes(absolute) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("Reparse points are not permitted for the approval journal.");
        stream = new(absolute, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None,
            4096, FileOptions.WriteThrough);
        try
        {
            if (stream.Length > 33_554_432) throw new InvalidOperationException("The private approval journal is oversized.");
            using var reader = new StreamReader(stream, Encoding.UTF8, false, 4096, true);
            DictionaryEvaluationApprovalState? previous = null;
            while (reader.ReadLine() is { } line)
            {
                if (string.IsNullOrWhiteSpace(line)) throw new InvalidOperationException("The approval journal is incomplete.");
                previous = JsonSerializer.Deserialize<DictionaryEvaluationApprovalState>(line)
                    ?? throw new InvalidOperationException("The approval journal is incomplete.");
            }
            if (unverifiedPilot && previous is not null)
                throw new InvalidOperationException("An existing aggregate journal cannot grant a new unverified pilot allocation.");
            state = previous ?? new(approval.Id, baselineId, approval.MaximumUsd,
                0, 0, 0, false, !unverifiedPilot, referenceJson);
            if (state.ApprovalId != approval.Id || state.BaselineId != baselineId
                || state.ReferenceJson != referenceJson || state.MaximumUsd != approval.MaximumUsd)
                throw new InvalidOperationException("The approval cannot be reused with changed budgets or references.");
            if (state.Stopped || state.ActiveMaximumUsd != 0)
                throw new InvalidOperationException("The previous approval is stopped or has an unknown in-flight allocation; no fresh budget is granted.");
            stream.Seek(0, SeekOrigin.End);
            if (previous is null) Append(state);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    public DictionaryEvaluationApprovalState Current
    {
        get { lock (sync) return state; }
    }

    public static DictionaryEvaluationApprovalJournal OpenUnverifiedPilot(string path,
        DictionaryUnverifiedPilotApproval approval, DateTime utcNow)
    {
        approval.Validate(utcNow);
        return new(path, approval.Policy.Budget,
            JsonSerializer.Serialize(approval, DictionaryEvaluationReferences.Json), utcNow, true);
    }

    public OpenAiDictionaryRunBudget BeginUnverifiedPilot()
    {
        lock (sync)
        {
            if (!unverifiedPilot || state.Stopped || state.ActiveMaximumUsd != 0
                || state.CompletedRepetitions != 0 || state.AllPassed || state.SettledUsd != 0)
                throw new InvalidOperationException("Only one explicit unverified pilot allocation may start.");
            Append(state with { ActiveMaximumUsd = state.MaximumUsd });
            return new(state.MaximumUsd);
        }
    }

    public OpenAiDictionaryRunBudget BeginRepetition(int repetition)
    {
        lock (sync)
        {
            if (state.Stopped || state.ActiveMaximumUsd != 0 || !state.AllPassed
                || repetition != state.CompletedRepetitions + 1 || repetition is < 1 or > 3)
                throw new InvalidOperationException("Only the next separately capped approved repetition may start.");
            var maximum = decimal.Floor(state.MaximumUsd / 3 * 1_000_000m) / 1_000_000m;
            if (maximum <= 0 || state.SettledUsd + maximum > state.MaximumUsd)
                throw new InvalidOperationException("The aggregate approved budget is exhausted.");
            Append(state with { ActiveMaximumUsd = maximum });
            return new(maximum);
        }
    }

    public OpenAiDictionaryRunBudget BeginActivation()
    {
        lock (sync)
        {
            if (state.Stopped || state.ActiveMaximumUsd != 0 || !state.AllPassed || state.CompletedRepetitions != 3)
                throw new InvalidOperationException("Activation requires all three measured repetitions to pass.");
            var maximum = state.MaximumUsd - state.SettledUsd;
            if (maximum <= 0) throw new InvalidOperationException("No approved budget remains for isolated activation.");
            Append(state with { ActiveMaximumUsd = maximum });
            return new(maximum);
        }
    }

    public void CompleteRepetition(OpenAiDictionaryRunBudget.Snapshot budget, bool passed)
    {
        lock (sync)
        {
            if (unverifiedPilot)
                throw new InvalidOperationException("An unverified pilot is not a measured repetition.");
            if (state.ActiveMaximumUsd != budget.MaximumUsd || state.ActiveMaximumUsd <= 0
                || budget.PendingReservations != 0 || budget.UnknownReservations != 0
                || budget.AccountedUsd != budget.SettledUsd || budget.SettledUsd > state.ActiveMaximumUsd)
            {
                Append(state with { Stopped = true, AllPassed = false });
                throw new InvalidOperationException("Unknown billing retains the full allocation and stops the whole approval.");
            }
            Append(state with
            {
                SettledUsd = state.SettledUsd + budget.SettledUsd,
                ActiveMaximumUsd = 0,
                CompletedRepetitions = state.CompletedRepetitions + 1,
                Stopped = !passed,
                AllPassed = state.AllPassed && passed
            });
        }
    }

    public void Stop()
    {
        lock (sync) Append(state with { Stopped = true, AllPassed = false });
    }

    private void Append(DictionaryEvaluationApprovalState next)
    {
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(next) + "\n");
        stream.Write(bytes);
        stream.Flush(true);
        state = next;
    }

    public void Dispose()
    {
        lock (sync)
        {
            try
            {
                if (state.ActiveMaximumUsd != 0 && !state.Stopped)
                    Append(state with { Stopped = true, AllPassed = false });
            }
            finally { stream.Dispose(); }
        }
    }
}

