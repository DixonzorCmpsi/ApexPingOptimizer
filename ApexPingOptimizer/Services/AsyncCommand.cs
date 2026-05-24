using System.Windows;

namespace ApexPingOptimizer.Services;

/// <summary>
/// Wraps async UI handlers with uniform exception handling. Async-void event handlers
/// otherwise crash the WPF process on any unhandled exception; this guarantees that
/// failures surface to the user instead of taking the app down.
/// </summary>
public static class AsyncCommand
{
    public static async void Run(Func<Task> action, Action<string>? onError = null, string contextLabel = "")
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            var msg = string.IsNullOrEmpty(contextLabel)
                ? $"Operation failed: {ex.Message}"
                : $"{contextLabel} failed: {ex.Message}";
            if (onError is not null) onError(msg);
            else MessageBox.Show(msg, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
