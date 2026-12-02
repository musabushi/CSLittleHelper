using Serilog;

namespace CSLittleHelper;

/// <summary>
/// Centralized logging helper for the application.
/// </summary>
internal static class LogHelper
{
    public static void Info(string messageTemplate, params object[] propertyValues)
    {
        Log.Information(messageTemplate, propertyValues);
    }

    public static void Debug(string messageTemplate, params object[] propertyValues)
    {
        Log.Debug(messageTemplate, propertyValues);
    }

    public static void Warning(string messageTemplate, params object[] propertyValues)
    {
        Log.Warning(messageTemplate, propertyValues);
    }

    public static void Error(string messageTemplate, params object[] propertyValues)
    {
        Log.Error(messageTemplate, propertyValues);
    }

    public static void Error(Exception exception, string messageTemplate, params object[] propertyValues)
    {
        Log.Error(exception, messageTemplate, propertyValues);
    }

    public static void Fatal(string messageTemplate, params object[] propertyValues)
    {
        Log.Fatal(messageTemplate, propertyValues);
    }
}