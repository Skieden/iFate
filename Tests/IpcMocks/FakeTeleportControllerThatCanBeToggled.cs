using System;

namespace iFate.Tests.IpcMocks
{
    internal sealed class FakeTeleportControllerThatCanBeToggled : iFate.Services.ITeleportController
    {
        public bool MountAvailable { get; set; } = true;
        public bool ShouldTeleportSucceed { get; set; } = true;
        public bool MountRequested { get; private set; }

        public bool EnsureMounted()
        {
            MountRequested = true;
            return MountAvailable;
        }

        public bool TeleportTo(uint aetheryteId)
        {
            return this.ShouldTeleportSucceed;
        }
    }
}
