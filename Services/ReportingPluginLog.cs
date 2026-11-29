using System.Globalization;
using System.Text.RegularExpressions;
using Dalamud.Plugin.Services;
using Serilog;
using Serilog.Events;

namespace iFate.Services;

public sealed class ReportingPluginLog : IPluginLog
{
    private static readonly Regex MessageTemplateTokenRegex = new(@"\{[^{}]+\}", RegexOptions.Compiled);
    private static readonly TimeSpan RepeatedTraceWindow = TimeSpan.FromSeconds(5);

    private readonly IPluginLog inner;
    private readonly RuntimeDiagnostics diagnostics;
    private readonly ActivityJournal? activityJournal;
    private readonly string source;
    private readonly object traceGate = new();
    private string? lastMirroredTraceMessage;
    private DateTime lastMirroredTraceUtc = DateTime.MinValue;
    private int suppressedTraceCount;

    public ReportingPluginLog(IPluginLog inner, RuntimeDiagnostics diagnostics, ActivityJournal? activityJournal = null, string source = "Plugin")
    {
        this.inner = inner;
        this.diagnostics = diagnostics;
        this.activityJournal = activityJournal;
        this.source = string.IsNullOrWhiteSpace(source) ? "Plugin" : source.Trim();
    }

    public ILogger Logger => this.inner.Logger;

    public LogEventLevel MinimumLogLevel
    {
        get => this.inner.MinimumLogLevel;
        set => this.inner.MinimumLogLevel = value;
    }

    public void Verbose(string messageTemplate, params object[] propertyValues)
        => this.inner.Verbose(messageTemplate, propertyValues);

    public void Verbose(Exception? exception, string messageTemplate, params object[] propertyValues)
    {
        this.inner.Verbose(exception, messageTemplate, propertyValues);
        if (exception is not null) this.diagnostics.ReportWarning(this.source, FormatMessageTemplate(messageTemplate, propertyValues), exception);
    }

    public void Debug(string messageTemplate, params object[] propertyValues)
        => this.inner.Debug(messageTemplate, propertyValues);

    public void Debug(Exception? exception, string messageTemplate, params object[] propertyValues)
    {
        this.inner.Debug(exception, messageTemplate, propertyValues);
        if (exception is not null) this.diagnostics.ReportWarning(this.source, FormatMessageTemplate(messageTemplate, propertyValues), exception);
    }

    public void Info(string messageTemplate, params object[] propertyValues)
    {
        this.inner.Info(messageTemplate, propertyValues);
        this.MirrorTrace(FormatMessageTemplate(messageTemplate, propertyValues));
    }

    public void Info(Exception? exception, string messageTemplate, params object[] propertyValues)
    {
        this.inner.Info(exception, messageTemplate, propertyValues);
        if (exception is not null) this.diagnostics.ReportWarning(this.source, FormatMessageTemplate(messageTemplate, propertyValues), exception);
        this.MirrorTrace(FormatMessageTemplate(messageTemplate, propertyValues));
    }

    public void Information(string messageTemplate, params object[] propertyValues)
    {
        this.inner.Information(messageTemplate, propertyValues);
        this.MirrorTrace(FormatMessageTemplate(messageTemplate, propertyValues));
    }

    public void Information(Exception? exception, string messageTemplate, params object[] propertyValues)
    {
        this.inner.Information(exception, messageTemplate, propertyValues);
        if (exception is not null) this.diagnostics.ReportWarning(this.source, FormatMessageTemplate(messageTemplate, propertyValues), exception);
        this.MirrorTrace(FormatMessageTemplate(messageTemplate, propertyValues));
    }

    public void Warning(string messageTemplate, params object[] propertyValues)
    {
        this.inner.Warning(messageTemplate, propertyValues);
        this.diagnostics.ReportWarning(this.source, FormatMessageTemplate(messageTemplate, propertyValues));
    }

    public void Warning(Exception? exception, string messageTemplate, params object[] propertyValues)
    {
        this.inner.Warning(exception, messageTemplate, propertyValues);
        this.diagnostics.ReportWarning(this.source, FormatMessageTemplate(messageTemplate, propertyValues), exception);
    }

    public void Error(string messageTemplate, params object[] propertyValues)
    {
        this.inner.Error(messageTemplate, propertyValues);
        this.diagnostics.ReportError(this.source, FormatMessageTemplate(messageTemplate, propertyValues));
    }

    public void Error(Exception? exception, string messageTemplate, params object[] propertyValues)
    {
        this.inner.Error(exception, messageTemplate, propertyValues);
        this.diagnostics.ReportError(this.source, FormatMessageTemplate(messageTemplate, propertyValues), exception);
    }

    public void Fatal(string messageTemplate, params object[] propertyValues)
    {
        this.inner.Fatal(messageTemplate, propertyValues);
        this.diagnostics.ReportError(this.source, FormatMessageTemplate(messageTemplate, propertyValues));
    }

    public void Fatal(Exception? exception, string messageTemplate, params object[] propertyValues)
    {
        this.inner.Fatal(exception, messageTemplate, propertyValues);
        this.diagnostics.ReportError(this.source, FormatMessageTemplate(messageTemplate, propertyValues), exception);
    }

    public void Write(LogEventLevel level, Exception? exception, string messageTemplate, params object[] propertyValues)
    {
        this.inner.Write(level, exception, messageTemplate, propertyValues);

        if (level >= LogEventLevel.Error)
        {
            this.diagnostics.ReportError(this.source, FormatMessageTemplate(messageTemplate, propertyValues), exception);
            return;
        }

        if (level >= LogEventLevel.Warning || exception is not null)
        {
            this.diagnostics.ReportWarning(this.source, FormatMessageTemplate(messageTemplate, propertyValues), exception);
        }
    }

    private void MirrorTrace(string message)
    {
        if (this.activityJournal is null || string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        lock (this.traceGate)
        {
            var now = DateTime.UtcNow;
            if (string.Equals(this.lastMirroredTraceMessage, message, StringComparison.Ordinal)
                && (now - this.lastMirroredTraceUtc) <= RepeatedTraceWindow)
            {
                this.suppressedTraceCount++;
                return;
            }

            this.FlushSuppressedTraceUnsafe();
            this.activityJournal.Record(ActivityJournalOrigin.System, "Trace", message, this.source);
            this.lastMirroredTraceMessage = message;
            this.lastMirroredTraceUtc = now;
        }
    }

    private void FlushSuppressedTraceUnsafe()
    {
        if (this.suppressedTraceCount <= 0 || string.IsNullOrWhiteSpace(this.lastMirroredTraceMessage))
        {
            return;
        }

        this.activityJournal?.Record(
            ActivityJournalOrigin.System,
            "Trace",
            $"Suppressed repeated trace x{this.suppressedTraceCount}: {this.lastMirroredTraceMessage}",
            this.source);
        this.suppressedTraceCount = 0;
    }

    private static string FormatMessageTemplate(string messageTemplate, object[] propertyValues)
    {
        if (string.IsNullOrWhiteSpace(messageTemplate) || propertyValues.Length == 0)
        {
            return messageTemplate;
        }

        var valueIndex = 0;
        var rendered = MessageTemplateTokenRegex.Replace(
            messageTemplate,
            match => valueIndex < propertyValues.Length
                ? FormatTokenValue(propertyValues[valueIndex++], match.Value)
                : match.Value);

        if (valueIndex >= propertyValues.Length)
        {
            return rendered;
        }

        var remainingValues = string.Join(", ", propertyValues.Skip(valueIndex).Select(value => value?.ToString() ?? "null"));
        return $"{rendered} | {remainingValues}";
    }

    private static string FormatTokenValue(object? value, string token)
    {
        if (value is null)
        {
            return "null";
        }

        var formatSeparatorIndex = token.IndexOf(':');
        if (formatSeparatorIndex >= 0 && value is IFormattable formattable)
        {
            var format = token[(formatSeparatorIndex + 1)..^1];
            if (!string.IsNullOrWhiteSpace(format))
            {
                try
                {
                    return formattable.ToString(format, CultureInfo.InvariantCulture) ?? (value.ToString() ?? string.Empty);
                }
                catch
                {
                }
            }
        }

        return value.ToString() ?? string.Empty;
    }
}
