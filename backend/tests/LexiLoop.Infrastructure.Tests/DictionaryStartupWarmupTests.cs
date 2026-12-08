using System.Reflection;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryStartupWarmupTests
{
    private sealed class Clock : TimeProvider
    {
        internal DateTimeOffset Now = new(2026,12,8,0,0,0,TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }
    private static void Begin(DictionaryQueryDispatchGate gate,OpenAiDictionaryCallLimiter limiter,params DateTimeOffset[] calls) =>
        typeof(DictionaryQueryDispatchGate).GetMethod("BeginWarmup",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(gate,[limiter,calls]);
    private static bool Warm(DictionaryQueryDispatchGate gate) => (bool)typeof(DictionaryQueryDispatchGate)
        .GetProperty("WarmupComplete",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(gate)!;
    private static IDisposable? Reserve(OpenAiDictionaryCallLimiter limiter) => (IDisposable?)typeof(OpenAiDictionaryCallLimiter)
        .GetMethod("ReserveJob",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(limiter,null);
    private static IDisposable Enter(OpenAiDictionaryCallLimiter limiter) => (IDisposable)typeof(OpenAiDictionaryCallLimiter)
        .GetMethod("Enter",BindingFlags.NonPublic|BindingFlags.Instance,null,Type.EmptyTypes,null)!.Invoke(limiter,null)!;

    [Fact]
    public void TenSecondBoundaryDoesNotBypassTheDatabaseHostLease()
    {
        var clock=new Clock();using var gate=new DictionaryQueryDispatchGate(clock);var limiter=new OpenAiDictionaryCallLimiter(clock);
        Assert.False(Warm(gate));Begin(gate,limiter);Assert.False(Warm(gate));
        clock.Now+=TimeSpan.FromMilliseconds(9999);Assert.False(Warm(gate));Assert.False(gate.Ready);
        clock.Now+=TimeSpan.FromMilliseconds(1);Assert.True(Warm(gate));Assert.False(gate.Ready);
    }

    [Fact]
    public void FullRestoredMinuteRemainsRateLimitedAfterTheShorterWarmup()
    {
        var clock=new Clock();var start=clock.Now;using var gate=new DictionaryQueryDispatchGate(clock);var limiter=new OpenAiDictionaryCallLimiter(clock);
        Begin(gate,limiter,Enumerable.Repeat(start.AddSeconds(-5),20).ToArray());
        clock.Now=start.AddSeconds(10);Assert.True(Warm(gate));Assert.Null(Reserve(limiter));
        clock.Now=start.AddSeconds(55).AddTicks(-1);Assert.Null(Reserve(limiter));
        clock.Now=start.AddSeconds(55);using var reservation=Reserve(limiter);Assert.NotNull(reservation);
    }

    [Fact]
    public void RestoreRetainsKnownCallsSortsHistoryAndClampsFutureTimestamps()
    {
        var clock=new Clock();using var gate=new DictionaryQueryDispatchGate(clock);var limiter=new OpenAiDictionaryCallLimiter(clock);
        for(var i=0;i<18;i++) {using var slot=Enter(limiter);}
        Begin(gate,limiter,clock.Now.AddSeconds(2),clock.Now.AddSeconds(-61),clock.Now.AddSeconds(-59));
        var blocked=Assert.Throws<TargetInvocationException>(()=>Enter(limiter));
        Assert.Equal("rate_limit",Assert.IsType<LexiLoop.Application.Dictionary.Ai.DictionaryAiProviderException>(blocked.InnerException).ReasonCode);
        clock.Now+=TimeSpan.FromSeconds(1);using(var permitted=Enter(limiter)){}
        Assert.Throws<TargetInvocationException>(()=>Enter(limiter));
    }

    [Fact]
    public async Task JournalRestoreCountsOnlyDispatchedCallsAndUsesConservativeSettlementTimes()
    {
        var clock=new Clock();using var gate=new DictionaryQueryDispatchGate(clock);
        await using var db=new LexiLoopDbContext(new DbContextOptionsBuilder<LexiLoopDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        DictionaryQueryAttempt Count(DateTimeOffset dispatch,DateTimeOffset? settle)
        {
            var attempt=new DictionaryQueryAttempt(Guid.NewGuid(),Guid.NewGuid(),DictionaryQueryRequestKind.InputCount,1,
                null,null,0,0,"synthetic","synthetic",dispatch.UtcDateTime);attempt.Dispatch(dispatch.UtcDateTime);
            if(settle.HasValue)attempt.SettleCount(10,settle.Value.UtcDateTime);return attempt;
        }
        db.DictionaryQueryAttempts.Add(Count(clock.Now.AddSeconds(-90),clock.Now.AddSeconds(-5)));
        db.DictionaryQueryAttempts.Add(Count(clock.Now.AddSeconds(-100),null));
        db.DictionaryQueryAttempts.Add(Count(clock.Now.AddSeconds(-60),clock.Now.AddSeconds(-60)));
        db.DictionaryQueryAttempts.Add(new DictionaryQueryAttempt(Guid.NewGuid(),Guid.NewGuid(),DictionaryQueryRequestKind.InputCount,1,
            null,null,0,0,"synthetic","synthetic",clock.Now.UtcDateTime));
        for(var i=0;i<25;i++)db.DictionaryQueryAttempts.Add(Count(clock.Now.AddSeconds(-50+i),clock.Now.AddSeconds(-50+i)));
        await db.SaveChangesAsync();
        var task=(Task<DateTimeOffset[]>)typeof(DictionaryQueryDispatchGate).GetMethod("RecentDispatchesAsync",BindingFlags.NonPublic|BindingFlags.Instance)!
            .Invoke(gate,[db,CancellationToken.None])!;var restored=await task;
        Assert.Equal(20,restored.Length);Assert.Equal(clock.Now,restored[0]);
        Assert.Equal(clock.Now.AddSeconds(-5),restored[1]);
        Assert.Equal(clock.Now.AddSeconds(-43),restored[^1]);Assert.Single(restored,timestamp=>timestamp==clock.Now);
    }
}
