namespace iFate.Services;

/// <summary>Observed gains are separate from spending, so shopping never makes earned currency negative.</summary>
public sealed class FarmingWalletMeter(uint initialBalance)
{
    private uint previous = initialBalance;
    public long Gained { get; private set; }
    public void Observe(uint balance, bool paused)
    {
        if (!paused && balance > this.previous) this.Gained += balance - this.previous;
        this.previous = balance;
    }
}
