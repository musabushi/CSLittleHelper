using System.Management.Automation;

namespace CSLittleHelper;

/// <summary>
/// Invokes a PowerShell pipeline while allowing cancellation to stop the active pipeline.
/// </summary>
internal static class PowerShellPipelineInvoker
{
    internal static PSDataCollection<PSObject> Invoke(PowerShell powerShell, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(powerShell);
        cancellationToken.ThrowIfCancellationRequested();

        var asyncResult = powerShell.BeginInvoke();
        using var cancellationRegistration = cancellationToken.Register(
            static state =>
        {
            try
            {
                ((PowerShell)state!).Stop();
            }
            catch
            {
                // The pipeline may have completed or stopped already.
            }
        }, powerShell);

        try
        {
            while (!asyncResult.IsCompleted)
            {
                cancellationToken.ThrowIfCancellationRequested();
                asyncResult.AsyncWaitHandle.WaitOne(50);
            }

            cancellationToken.ThrowIfCancellationRequested();
            return powerShell.EndInvoke(asyncResult);
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
    }
}
