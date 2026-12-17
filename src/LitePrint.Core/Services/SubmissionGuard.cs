namespace LitePrint.Core;

/// <summary>防止连续重复提交：同一时刻只允许一个打印任务，提交完成后的冷却期内拒绝新的提交。</summary>
public sealed class SubmissionGuard
{
    private int _busy;
    private long _lastEndTicks;
    public int CooldownMs { get; set; } = 1500;

    public bool IsBusy => Volatile.Read(ref _busy) == 1;

    public bool TryBegin()
    {
        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return false;
        long now = Environment.TickCount64;
        long last = Interlocked.Read(ref _lastEndTicks);
        if (now - last < CooldownMs)
        {
            Interlocked.Exchange(ref _busy, 0);
            return false;
        }
        return true;
    }

    /// <summary>结束提交并开始冷却计时。</summary>
    public void End()
    {
        Interlocked.Exchange(ref _lastEndTicks, Environment.TickCount64);
        Interlocked.Exchange(ref _busy, 0);
    }

    /// <summary>取消/失败时结束，不进入冷却。</summary>
    public void Abort()
    {
        Interlocked.Exchange(ref _busy, 0);
    }
}
