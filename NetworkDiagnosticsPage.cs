using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace CSLittleHelper;

/// <summary>
/// Network Diagnostics page.
/// </summary>
internal sealed class NetworkDiagnosticsPage : Panel
{
    private readonly Func<NetworkDiagnosticsService?> _getService;
    private readonly Func<string?> _getCurrentComputer;
    private readonly Action<string> _setStatus;
    private readonly Func<Task> _initializeServices;

    private readonly ModernButton _pingButton = new() { Text = "Ping", Kind = ButtonKind.Primary, Glyph = "\uE8E1", Width = 110, Height = Theme.ButtonHeight };
    private readonly ModernButton _portTestButton = new() { Text = "Test Common Ports", Glyph = "\uE8E1", Width = 140, Height = Theme.ButtonHeight };
    private readonly ModernButton _dnsButton = new() { Text = "DNS Lookup", Glyph = "\uE774", Width = 120, Height = Theme.ButtonHeight };
    private readonly ModernButton _traceRouteButton = new() { Text = "Trace Route", Glyph = "\uE9D9", Width = 120, Height = Theme.ButtonHeight };
    private readonly TextBox _portInput = new() { PlaceholderText = "Port (e.g., 445)", Width = 100 };
    private readonly ModernButton _customPortButton = new() { Text = "Test Port", Glyph = "\uE8E1", Width = 100, Height = Theme.ButtonHeight };
    private readonly RichTextBox _output = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, WordWrap = false, DetectUrls = false,
        ScrollBars = RichTextBoxScrollBars.Both, BorderStyle = BorderStyle.None,
        BackColor = Theme.LogBack, ForeColor = Theme.LogText, Font = Theme.Mono, Margin = new Padding(0),
    };

    private readonly Label _statusLabel = new() { Text = "Ready. Select a test to run.", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };
    private CancellationTokenSource? _cts;

    public NetworkDiagnosticsPage(Func<NetworkDiagnosticsService?> getService, Func<string?> getCurrentComputer, Action<string> setStatus, Func<Task> initializeServices)
    {
        _getService = getService;
        _getCurrentComputer = getCurrentComputer;
        _setStatus = setStatus;
        _initializeServices = initializeServices;

        Dock = DockStyle.Fill;
        BackColor = Theme.Page;
        Build();
    }

    private void Build()
    {
        var mainLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Theme.Page,
            Padding = new Padding(0),
        };
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 100));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));

        // Top toolbar
        var toolbarCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(16, 12, 16, 12) };
        var toolbarLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            BackColor = Theme.Surface,
        };
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
        toolbarLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        toolbarLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

        var testPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, BackColor = Theme.Surface, Padding = new Padding(0) };
        _pingButton.Click += async (_, _) => await RunPingAsync();
        _portTestButton.Click += async (_, _) => await RunPortTestAsync();
        _dnsButton.Click += async (_, _) => await RunDnsLookupAsync();
        _traceRouteButton.Click += async (_, _) => await RunTraceRouteAsync();
        testPanel.Controls.AddRange([_pingButton, _portTestButton, _dnsButton, _traceRouteButton]);

        var customPortPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Theme.Surface, Padding = new Padding(0) };
        var portLabel = new Label { Text = "Custom port:", Dock = DockStyle.Fill, Font = Theme.Body, ForeColor = Theme.Text, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(0, 6, 8, 0), AutoSize = true };
        _customPortButton.Click += async (_, _) => await RunCustomPortTestAsync();
        customPortPanel.Controls.AddRange([portLabel, _portInput, _customPortButton]);

        var spacer = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface };

        toolbarLayout.Controls.Add(testPanel, 0, 0);
        toolbarLayout.Controls.Add(spacer, 1, 0);
        toolbarLayout.Controls.Add(customPortPanel, 0, 1);
        toolbarLayout.SetColumnSpan(customPortPanel, 2);

        toolbarCard.Controls.Add(toolbarLayout);
        mainLayout.Controls.Add(toolbarCard, 0, 0);

        // Output
        var outputCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(0), Margin = new Padding(0, 10, 0, 0) };
        _output.Dock = DockStyle.Fill;
        outputCard.Controls.Add(_output);
        mainLayout.Controls.Add(outputCard, 0, 1);

        // Status bar
        var statusPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Padding = new Padding(4, 4, 4, 0) };
        _statusLabel.AutoSize = false;
        _statusLabel.Dock = DockStyle.Fill;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _statusLabel.Padding = new Padding(4, 0, 0, 0);
        statusPanel.Controls.Add(_statusLabel);
        mainLayout.Controls.Add(statusPanel, 0, 2);

        Controls.Add(mainLayout);
    }

    private async Task RunPingAsync()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _setStatus("Pinging target...");
        _pingButton.Enabled = false;
        _output.Clear();

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var result = await service.PingAsync(ct: ct);
            AppendOutput($"PING {result.Target} ({result.Replies.FirstOrDefault()?.Address ?? "?"}):");
            AppendOutput($"");

            foreach (var reply in result.Replies)
            {
                var color = reply.Status == "Success" ? Theme.Success : Theme.Danger;
                AppendOutput($"Reply from {reply.Address}: bytes=32 time={reply.RoundtripTime}ms TTL={reply.TTL} Status={reply.Status}", color);
            }

            AppendOutput($"");
            AppendOutput($"Ping statistics for {result.Target}:");
            AppendOutput($"    Packets: Sent = {result.Replies.Count}, Received = {result.Replies.Count(r => r.Status == "Success")}, Lost = {result.Replies.Count(r => r.Status != "Success")} ({100 * result.Replies.Count(r => r.Status != "Success") / result.Replies.Count}% loss)");
            if (result.Replies.Any(r => r.Status == "Success"))
            {
                var times = result.Replies.Where(r => r.Status == "Success").Select(r => r.RoundtripTime).ToList();
                AppendOutput($"Approximate round trip times in milli-seconds:");
                AppendOutput($"    Minimum = {times.Min()}ms, Maximum = {times.Max()}ms, Average = {times.Average():F0}ms");
            }

            _statusLabel.Text = $"Ping completed: {result.Replies.Count(r => r.Status == "Success")}/{result.Replies.Count} successful.";
            _setStatus("Ping completed.");
        }
        catch (OperationCanceledException)
        {
            AppendOutput("Ping cancelled.", Theme.Warning);
            _setStatus("Ping cancelled.");
        }
        catch (Exception ex)
        {
            AppendOutput($"Error: {ex.Message}", Theme.Danger);
            _setStatus($"Ping failed: {ex.Message}");
        }
        finally
        {
            _pingButton.Enabled = true;
        }
    }

    private async Task RunPortTestAsync()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _setStatus("Testing common ports...");
        _portTestButton.Enabled = false;
        _output.Clear();

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var results = await service.TestCommonPortsAsync(ct);
            AppendOutput($"Port test results for {_getCurrentComputer()}:");
            AppendOutput($"");

            foreach (var result in results)
            {
                var color = result.Success ? Theme.Success : Theme.Danger;
                AppendOutput($"Port {result.Port,5} ({result.ServiceName,-15}) : {(result.Success ? "OPEN" : "CLOSED")}  ({result.LatencyMs}ms)", color);
            }

            _statusLabel.Text = $"Port test completed: {results.Count(r => r.Success)} open, {results.Count(r => !r.Success)} closed.";
            _setStatus("Port test completed.");
        }
        catch (OperationCanceledException)
        {
            AppendOutput("Port test cancelled.", Theme.Warning);
            _setStatus("Port test cancelled.");
        }
        catch (Exception ex)
        {
            AppendOutput($"Error: {ex.Message}", Theme.Danger);
            _setStatus($"Port test failed: {ex.Message}");
        }
        finally
        {
            _portTestButton.Enabled = true;
        }
    }

    private async Task RunCustomPortTestAsync()
    {
        if (!int.TryParse(_portInput.Text, out var port) || port < 1 || port > 65535)
        {
            _setStatus("Please enter a valid port number (1-65535).");
            return;
        }

        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _setStatus($"Testing port {port}...");
        _customPortButton.Enabled = false;

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var result = await service.TestPortAsync(port, ct: ct);
            var color = result.Success ? Theme.Success : Theme.Danger;
            AppendOutput($"Port {result.Port} ({result.ServiceName}) : {(result.Success ? "OPEN" : "CLOSED")}  ({result.LatencyMs}ms)", color);

            _statusLabel.Text = $"Port {port} test completed: {(result.Success ? "OPEN" : "CLOSED")}.";
            _setStatus($"Port {port} test completed.");
        }
        catch (OperationCanceledException)
        {
            AppendOutput("Port test cancelled.", Theme.Warning);
            _setStatus("Port test cancelled.");
        }
        catch (Exception ex)
        {
            AppendOutput($"Error: {ex.Message}", Theme.Danger);
            _setStatus($"Port test failed: {ex.Message}");
        }
        finally
        {
            _customPortButton.Enabled = true;
        }
    }

    private async Task RunDnsLookupAsync()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _setStatus("Performing DNS lookup...");
        _dnsButton.Enabled = false;
        _output.Clear();

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var result = await service.DnsLookupAsync(ct);
            AppendOutput($"DNS Lookup for {result.HostName}:");
            AppendOutput($"");

            if (result.Addresses.Count > 0)
            {
                AppendOutput($"Addresses:");
                foreach (var addr in result.Addresses)
                {
                    AppendOutput($"    {addr}", Theme.Success);
                }
            }
            else
            {
                AppendOutput($"No addresses found.", Theme.Warning);
            }

            if (!string.IsNullOrEmpty(result.Error))
            {
                AppendOutput($"Error: {result.Error}", Theme.Danger);
            }

            _statusLabel.Text = $"DNS lookup completed: {result.Addresses.Count} addresses found.";
            _setStatus("DNS lookup completed.");
        }
        catch (OperationCanceledException)
        {
            AppendOutput("DNS lookup cancelled.", Theme.Warning);
            _setStatus("DNS lookup cancelled.");
        }
        catch (Exception ex)
        {
            AppendOutput($"Error: {ex.Message}", Theme.Danger);
            _setStatus($"DNS lookup failed: {ex.Message}");
        }
        finally
        {
            _dnsButton.Enabled = true;
        }
    }

    private async Task RunTraceRouteAsync()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _setStatus("Running trace route...");
        _traceRouteButton.Enabled = false;
        _output.Clear();

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var result = await service.TraceRouteAsync(ct: ct);
            AppendOutput($"Trace route to {result.Target}:");
            AppendOutput($"");

            foreach (var hop in result.Hops)
            {
                if (hop.Address == "*" || hop.Status == "Timeout")
                {
                    AppendOutput($" {hop.Hop,2}  *  *  *  Request timed out.", Theme.Warning);
                }
                else
                {
                    AppendOutput($" {hop.Hop,2}  {hop.Address,-15}  {hop.RoundtripTime,4}ms", Theme.Text);
                }
            }

            _statusLabel.Text = $"Trace route completed: {result.Hops.Count} hops.";
            _setStatus("Trace route completed.");
        }
        catch (OperationCanceledException)
        {
            AppendOutput("Trace route cancelled.", Theme.Warning);
            _setStatus("Trace route cancelled.");
        }
        catch (Exception ex)
        {
            AppendOutput($"Error: {ex.Message}", Theme.Danger);
            _setStatus($"Trace route failed: {ex.Message}");
        }
        finally
        {
            _traceRouteButton.Enabled = true;
        }
    }

    private void AppendOutput(string text, Color? color = null)
    {
        _output.SelectionStart = _output.TextLength;
        _output.SelectionLength = 0;
        _output.SelectionColor = color ?? Theme.LogText;
        _output.AppendText(text + Environment.NewLine);
        _output.ScrollToCaret();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _cts?.Cancel();
            _cts?.Dispose();
        }

        base.Dispose(disposing);
    }
}