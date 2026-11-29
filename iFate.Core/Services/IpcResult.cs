namespace iFate.Services
{
    public sealed record IpcResult<T>(bool Success, T? Value, string? Error = null)
    {
        public static IpcResult<T> FromSuccess(T? value) => new(true, value, null);
        public static IpcResult<T> FromFailure(string? error = null) => new(false, default, error);
    }
}
