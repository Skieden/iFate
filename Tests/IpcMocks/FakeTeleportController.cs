using System;
using System.Numerics;

namespace iFate.Tests.IpcMocks
{
    internal sealed class FakeTeleportController : iFate.Services.ITeleportController
    {
        public bool ShouldTeleportSucceed { get; set; } = true;
        public bool MountRequested { get; private set; }

        public bool EnsureMounted()
        {
            MountRequested = true;
            return true; // indicate mounted (tests can toggle behaviour)
        }

        public bool TeleportTo(uint aetheryteId)
        {
            return this.ShouldTeleportSucceed;
        }
    }
}
