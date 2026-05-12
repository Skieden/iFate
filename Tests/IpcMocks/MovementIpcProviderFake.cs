using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

namespace iFate.Tests.IpcMocks
{
    internal sealed class MovementIpcProviderFake : iFate.Services.IIpcProvider
    {
        public object? LastRequested { get; private set; }
        // Implement interface returning raw subscriber objects (null means no subscriber available)
        public object? GetSubscriber(string label, params Type[] genericArgs)
        {
            this.LastRequested = label;
            return null;
        }
        // No-op to ensure file written
    }
}
