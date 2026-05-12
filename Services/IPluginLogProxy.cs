using System;

namespace iFate.Services;

public interface IPluginLogProxy
{
    void Information(string message, params object[] args);
    void Warning(Exception? ex, string message, params object[] args);
    void Warning(string message, params object[] args);
}
