# Timeline and Occult references

The timeline parser/clock, IPC client and assistance state machine are independent iFate implementations.

The cactbot text grammar and factual ACT field-index mappings follow:
- https://github.com/OverlayPlugin/cactbot/blob/main/docs/TimelineGuide.md
- https://github.com/OverlayPlugin/cactbot/blob/main/resources/netlog_defs.ts

The generated field-index schema is accompanied by the upstream MIT notice in Resources/Notices/cactbot.txt. No cactbot JavaScript runs inside iFate.

Public IPC/native contracts:
- https://github.com/marzent/IINACT/blob/main/IINACT/IpcProviders.cs
- https://github.com/marzent/IINACT/blob/main/OverlayPlugin.Core/Handlers/Ipc/IHandlerFactory.cs
- https://github.com/aers/FFXIVClientStructs/blob/main/FFXIVClientStructs/FFXIV/Client/Game/InstanceContent/PublicContentOccultCrescent.cs
- https://github.com/aers/FFXIVClientStructs/blob/main/FFXIVClientStructs/FFXIV/Client/UI/Agent/AgentMKDSupportJobList.cs

Behavioural reference and action/status identifiers:
- https://github.com/jFrayGit/EchoXIV/blob/main/EchoNav/EchoNav.Plugin/Game/PhantomJobs.cs
- https://github.com/jFrayGit/EchoXIV/blob/main/EchoNav/EchoNav.Plugin/Nav/CofferCollector.cs

Validation uses downloaded upstream timeline fixtures in the local work directory; those files are not bundled.
