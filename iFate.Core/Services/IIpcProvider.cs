using System;

namespace iFate.Services
{
    /// <summary>
    /// Abstraction over Dalamud plugin IPC retrieval to enable test seams without a direct Dalamud dependency.
    /// Implementations should return the raw subscriber instance (usually an ICallGateSubscriber&lt;...&gt;) as object.
    /// </summary>
    public interface IIpcProvider
    {
        /// <summary>
        /// Get a raw subscriber by label. If the target IPC is generic, provide the generic type arguments in <paramref name="genericArgs"/>.
        /// Returns null when subscriber is not available.
        /// </summary>
        object? GetSubscriber(string label, params Type[] genericArgs);
    }
}
