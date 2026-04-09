using System.Collections.Generic;
using iFate.Content;

namespace iFate.Services
{
    public interface IQuestionableIpc
    {
        bool AnyIpcAvailable();

        IEnumerable<string> ProbeAvailableIpcs();

        /// <summary>
        /// Returns a detailed probe result for candidates including whether they expose action/function invocation.
        /// </summary>
        IEnumerable<QuestionableIpcInfo> ProbeAvailableIpcsDetailed();

        bool RunFullAutoForBook(AnimusBookDefinition book);

        IpcResult<bool> IsQuestAccepted(int questId);
        IpcResult<bool> IsQuestComplete(int questId);
        IpcResult<bool> StartQuest(int questId);
        IpcResult<int?> GetCurrentQuestId();
        IpcResult<object?> GetCurrentStepData(int questId);
        IpcResult<bool> IsRunning();
        IpcResult<bool> Stop();
        IpcResult<bool> StartGathering(int gatherId);
        IpcResult<bool> AddQuestPriority(int questId);
        IpcResult<bool> AcceptQuest(int questId);
        IpcResult<bool> HandInQuest(int questId);

        /// <summary>
        /// Probe available IPCs and write a detailed JSON report to the plugin config directory.
        /// Returns the full path to the written file.
        /// </summary>
        string DumpProbeResultsToFile(string? fileName = null);
    }
}
