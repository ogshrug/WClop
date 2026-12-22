namespace WClop.Core.Processes;

/// <summary>What went wrong, for a result card or a batch row. The log has the full details.</summary>
public static class FailureText
{
    public static string For(Exception exception) => exception switch
    {
        // Only for WClop's own tools: a pipeline script's output is the user's, and says what's wrong with it.
        ToolFailedException { Result.FileName: var file } when IsBundled(file) =>
            "This file couldn't be processed. It may be damaged or in an unusual format; the log has the details.",
        TimeoutException => "This took too long, so it was stopped. The log has the details.",
        ToolNotFoundException missing =>
            $"{ToolLocator.ExecutableName(missing.Tool)} is missing. Reinstalling WClop puts it back.",
        _ => exception.Message,
    };

    private static bool IsBundled(string file) =>
        Enum.GetValues<Tool>().Any(t => ToolLocator.ExecutableName(t).Equals(Path.GetFileName(file), StringComparison.OrdinalIgnoreCase));
}
