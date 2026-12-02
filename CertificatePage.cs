using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Text;

namespace CSLittleHelper;

/// <summary>
/// Certificate Manager page.
/// </summary>
internal sealed class CertificatePage : Panel
{
    private readonly Func<CertificateService?> _getService;
    private readonly Func<string?> _getCurrentComputer;
    private readonly Action<string> _setStatus;
    private readonly Func<Task> _initializeServices;

    private readonly ComboBox _storeCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    private readonly ComboBox _locationCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    private readonly ModernButton _loadCertsButton = new() { Text = "Load Certificates", Kind = ButtonKind.Primary, Glyph = "\uE72C", Width = 150, Height = Theme.ButtonHeight };
    private readonly ModernButton _loadExpiringButton = new() { Text = "Expiring (30d)", Glyph = "\uE7BA", Width = 130, Height = Theme.ButtonHeight };
    private readonly ModernButton _loadSmsButton = new() { Text = "SMS Certs", Glyph = "\uE72C", Width = 110, Height = Theme.ButtonHeight };
    private readonly ModernButton _exportButton = new() { Text = "Export", Glyph = "\uE74E", Width = 90, Height = Theme.ButtonHeight };
    private readonly BufferedGrid _grid = new();
    private readonly Label _statusLabel = new() { Text = "Select store/location and click Load Certificates.", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };
    private CancellationTokenSource? _cts;

    public CertificatePage(Func<CertificateService?> getService, Func<string?> getCurrentComputer, Action<string> setStatus, Func<Task> initializeServices)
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
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));

        // Top toolbar
        var toolbarCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(16, 10, 16, 10) };
        var toolbarLayout = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Theme.Surface, Padding = new Padding(0) };

        var storeLabel = new Label { Text = "Store:", Dock = DockStyle.Fill, Font = Theme.Body, ForeColor = Theme.Text, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(0, 6, 8, 0), AutoSize = true };
        _storeCombo.Items.AddRange(Enum.GetNames(typeof(System.Security.Cryptography.X509Certificates.StoreName)));
        _storeCombo.SelectedIndex = _storeCombo.Items.IndexOf("My");

        var locationLabel = new Label { Text = "Location:", Dock = DockStyle.Fill, Font = Theme.Body, ForeColor = Theme.Text, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(16, 6, 8, 0), AutoSize = true };
        _locationCombo.Items.AddRange(Enum.GetNames(typeof(System.Security.Cryptography.X509Certificates.StoreLocation)));
        _locationCombo.SelectedIndex = _locationCombo.Items.IndexOf("LocalMachine");

        _loadCertsButton.Click += async (_, _) => await LoadCertificatesAsync();
        _loadExpiringButton.Click += async (_, _) => await LoadExpiringAsync();
        _loadSmsButton.Click += async (_, _) => await LoadSmsCertificatesAsync();
        _exportButton.Click += async (_, _) => await ExportCertificateAsync();

        toolbarLayout.Controls.AddRange([storeLabel, _storeCombo, locationLabel, _locationCombo, _loadCertsButton, _loadExpiringButton, _loadSmsButton, _exportButton]);
        toolbarCard.Controls.Add(toolbarLayout);
        mainLayout.Controls.Add(toolbarCard, 0, 0);

        // Grid
        var gridCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(0), Margin = new Padding(0, 10, 0, 0) };
        _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Subject", HeaderText = "Subject", FillWeight = 30, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Issuer", HeaderText = "Issuer", FillWeight = 25, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Thumbprint", HeaderText = "Thumbprint", FillWeight = 20, SortMode = DataGridViewColumnSortMode.Automatic, DefaultCellStyle = new DataGridViewCellStyle { Font = Theme.Mono } });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "NotBefore", HeaderText = "Valid From", FillWeight = 12, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "NotAfter", HeaderText = "Valid To", FillWeight = 12, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "HasPrivateKey", HeaderText = "Private Key", FillWeight = 8, SortMode = DataGridViewColumnSortMode.Automatic });
        gridCard.Controls.Add(_grid);
        mainLayout.Controls.Add(gridCard, 0, 1);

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

    private async Task LoadCertificatesAsync()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        var storeName = Enum.Parse<System.Security.Cryptography.X509Certificates.StoreName>(_storeCombo.SelectedItem?.ToString() ?? "My");
        var storeLocation = Enum.Parse<System.Security.Cryptography.X509Certificates.StoreLocation>(_locationCombo.SelectedItem?.ToString() ?? "LocalMachine");

        _setStatus($"Loading certificates from {storeLocation}\\{storeName}...");
        _loadCertsButton.Enabled = false;
        _grid.Rows.Clear();

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var certs = await service.GetCertificatesAsync(storeName, storeLocation, ct);

            _grid.Rows.Clear();
            foreach (var cert in certs.OrderBy(c => c.Subject))
            {
                var expiringSoon = cert.NotAfter < DateTime.Now.AddDays(30);
                var rowColor = expiringSoon ? Theme.Warning : Theme.Text;
                var rowIndex = _grid.Rows.Add(cert.Subject, cert.Issuer, cert.Thumbprint, cert.NotBefore.ToString("yyyy-MM-dd"), cert.NotAfter.ToString("yyyy-MM-dd"), cert.HasPrivateKey ? "Yes" : "No");
                _grid.Rows[rowIndex].DefaultCellStyle.ForeColor = rowColor;
            }

            var expiringCount = certs.Count(c => c.NotAfter < DateTime.Now.AddDays(30));
            _statusLabel.Text = $"{certs.Count} certificates loaded ({expiringCount} expiring within 30 days).";
            _setStatus($"Loaded {certs.Count} certificates.");
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Load cancelled.";
            _setStatus("Load cancelled.");
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
            _setStatus($"Failed to load certificates: {ex.Message}");
        }
        finally
        {
            _loadCertsButton.Enabled = true;
        }
    }

    private async Task LoadExpiringAsync()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _setStatus("Loading expiring certificates...");
        _loadExpiringButton.Enabled = false;
        _grid.Rows.Clear();

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var certs = await service.GetExpiringCertificatesAsync(30, ct);

            _grid.Rows.Clear();
            foreach (var cert in certs.OrderBy(c => c.NotAfter))
            {
                var rowIndex = _grid.Rows.Add(cert.Subject, cert.Issuer, cert.Thumbprint, cert.NotBefore.ToString("yyyy-MM-dd"), cert.NotAfter.ToString("yyyy-MM-dd"), cert.HasPrivateKey ? "Yes" : "No");
                _grid.Rows[rowIndex].DefaultCellStyle.ForeColor = Theme.Warning;
            }

            _statusLabel.Text = $"{certs.Count} certificates expiring within 30 days.";
            _setStatus($"Loaded {certs.Count} expiring certificates.");
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Load cancelled.";
            _setStatus("Load cancelled.");
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
            _setStatus($"Failed to load expiring certificates: {ex.Message}");
        }
        finally
        {
            _loadExpiringButton.Enabled = true;
        }
    }

    private async Task LoadSmsCertificatesAsync()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _setStatus("Loading SMS certificates...");
        _loadSmsButton.Enabled = false;
        _grid.Rows.Clear();

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var certs = await service.GetSmsCertificatesAsync(ct);

            _grid.Rows.Clear();
            foreach (var cert in certs.OrderBy(c => c.Subject))
            {
                var rowIndex = _grid.Rows.Add(cert.Subject, cert.Issuer, cert.Thumbprint, cert.NotBefore.ToString("yyyy-MM-dd"), cert.NotAfter.ToString("yyyy-MM-dd"), cert.HasPrivateKey ? "Yes" : "No");
                _grid.Rows[rowIndex].DefaultCellStyle.ForeColor = Theme.Accent;
            }

            _statusLabel.Text = $"{certs.Count} SMS certificates loaded.";
            _setStatus($"Loaded {certs.Count} SMS certificates.");
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Load cancelled.";
            _setStatus("Load cancelled.");
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
            _setStatus($"Failed to load SMS certificates: {ex.Message}");
        }
        finally
        {
            _loadSmsButton.Enabled = true;
        }
    }

    private async Task ExportCertificateAsync()
    {
        if (_grid.CurrentRow is null || _grid.CurrentRow.IsNewRow)
        {
            _setStatus("Please select a certificate to export.");
            return;
        }

        var thumbprint = _grid.CurrentRow.Cells["Thumbprint"].Value?.ToString() ?? string.Empty;
        if (string.IsNullOrEmpty(thumbprint))
        {
            _setStatus("No thumbprint available for selected certificate.");
            return;
        }

        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _setStatus($"Exporting certificate {thumbprint}...");
        _exportButton.Enabled = false;

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var base64 = await service.ExportCertificateAsync(thumbprint, "Base64", ct);
            var path = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), $"Cert_{thumbprint}_{DateTime.Now:yyyyMMdd_HHmmss}.cer");
            await System.IO.File.WriteAllTextAsync(path, base64, Encoding.UTF8);
            _setStatus($"Certificate exported to {path}");
        }
        catch (OperationCanceledException)
        {
            _setStatus("Export cancelled.");
        }
        catch (Exception ex)
        {
            _setStatus($"Export failed: {ex.Message}");
        }
        finally
        {
            _exportButton.Enabled = true;
        }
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