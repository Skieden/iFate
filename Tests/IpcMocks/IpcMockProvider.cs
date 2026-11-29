using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace iFate.Tests.IpcMocks
{
    // Lightweight local stubs for common IPC topics used by integration tests.
    internal sealed class IpcMockProvider
    {
        public bool TeleportCalled { get; private set; }
        public bool MountRequested { get; private set; }

        public void Reset() { TeleportCalled = false; MountRequested = false; }

        public bool TryTeleport(int aetheryteId)
        {
            TeleportCalled = true;
            return true;
        }

        public bool TryRequestMount()
        {
            MountRequested = true;
            return true;
        }
    }
}
