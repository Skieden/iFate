namespace iFate.Services;
public static class CompletionIdentityPolicy
{
    public static uint ResolveTerritory(uint recordedTerritory,string? key)
    {
        if(recordedTerritory!=0) return recordedTerritory;
        if(string.IsNullOrWhiteSpace(key)) return 0;
        var separator=key.IndexOf(':');
        return separator>0 && uint.TryParse(key.AsSpan(0,separator),out var zone) ? zone : 0;
    }
}
