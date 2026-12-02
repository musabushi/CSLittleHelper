using System.ComponentModel;
using System.Security;

namespace CSLittleHelper;

internal sealed class ClientCenterConnectionSettings : IDisposable
{
    private readonly SecureString? _password;

    public string? UserName { get; }

    public int Port { get; }

    public bool UseSsl { get; }

    public bool UsesExplicitCredentials => UserName is not null;

    public string Description => UsesExplicitCredentials
        ? $"{UserName} · WinRM {Port}{(UseSsl ? " HTTPS" : " HTTP")}" 
        : $"Current Windows account · WinRM {Port}{(UseSsl ? " HTTPS" : " HTTP")}";

    public ClientCenterConnectionSettings(string? userName, SecureString? password, int port, bool useSsl)
    {
        if (port is < 1 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(port));
        }

        if (userName is not null && password is null)
        {
            throw new ArgumentException("A password is required for explicit credentials.");
        }

        UserName = userName;
        _password = password;
        Port = port;
        UseSsl = useSsl;
    }

    public SecureString? CopyPassword() => _password?.Copy();

    public void Dispose() => _password?.Dispose();
}

internal sealed class ClientCenterConnectionDialog : Form
{
    private readonly ClientCenterConnectionSettings _current;
    private readonly CheckBox _useCurrentAccount = new() { Text = "Use current Windows account", AutoSize = true };
    private readonly TextBox _userName = new() { Dock = DockStyle.Fill, PlaceholderText = @"GLOBAL\username" };
    private readonly TextBox _password = new() { Dock = DockStyle.Fill, UseSystemPasswordChar = true };
    private readonly NumericUpDown _port = new() { Minimum = 1, Maximum = 65535, Value = 5985, Width = 110 };
    private readonly CheckBox _useSsl = new() { Text = "Use HTTPS (SSL)", AutoSize = true };

    public ClientCenterConnectionSettings? Result { get; private set; }

    /// <summary>True when the dialog is set to use the current Windows account.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool UseCurrentAccount
    {
        get => _useCurrentAccount.Checked;
        set
        {
            _useCurrentAccount.Checked = value;
            UpdateCredentialInputs();
        }
    }

    public ClientCenterConnectionDialog(
        ClientCenterConnectionSettings current,
        string? title = null,
        string? introText = null,
        string? primaryText = null,
        string? cancelText = null)
    {
        _current = current;
        Text = title ?? "Configuration Manager connection";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(540, 348);
        Font = Theme.Body;
        BackColor = Theme.Page;
        DoubleBuffered = true;

        _useCurrentAccount.Checked = !current.UsesExplicitCredentials;
        _userName.Text = current.UserName ?? string.Empty;
        _port.Value = current.Port;
        _useSsl.Checked = current.UseSsl;
        _useCurrentAccount.CheckedChanged += (_, _) => UpdateCredentialInputs();

        foreach (var input in new Control[] { _userName, _password })
        {
            if (input is TextBox box)
            {
                box.BorderStyle = BorderStyle.FixedSingle;
                box.Font = Theme.BodyMedium;
                box.BackColor = Theme.Surface;
                box.ForeColor = Theme.Text;
            }
        }

        _port.Font = Theme.Body;
        _port.BackColor = Theme.Surface;
        _port.ForeColor = Theme.Text;
        _port.BorderStyle = BorderStyle.FixedSingle;
        _useCurrentAccount.ForeColor = Theme.Text;
        _useCurrentAccount.Font = Theme.BodyMedium;
        _useSsl.ForeColor = Theme.TextSecondary;
        _useSsl.Font = Theme.Body;

        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(20, 16, 20, 12),
            ColumnCount = 2,
            RowCount = 7,
            BackColor = Theme.Surface,
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 124));
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));

        var intro = new Label
        {
            Text = introText ?? "Sign in with your personal Scania admin account, which must have CDA_GlobalClients_Admin access on the target computer.",
            Dock = DockStyle.Fill,
            ForeColor = Theme.TextSecondary,
            Font = Theme.Body,
            TextAlign = ContentAlignment.MiddleLeft,
        };
        content.Controls.Add(intro, 0, 0);
        content.SetColumnSpan(intro, 2);
        content.Controls.Add(_useCurrentAccount, 0, 1);
        content.SetColumnSpan(_useCurrentAccount, 2);

        AddRow(content, 2, "Username", _userName);
        AddRow(content, 3, "Password", _password);
        var transport = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
            Padding = new Padding(0, 6, 0, 0),
        };
        transport.Controls.Add(_port);
        transport.Controls.Add(_useSsl);
        AddRow(content, 4, "WinRM port", transport);

        var securityNote = new Label
        {
            Text = "The password stays in memory only while this app is open. It is not written to a file or project.",
            Dock = DockStyle.Fill,
            ForeColor = Theme.TextMuted,
            Font = Theme.Small,
            TextAlign = ContentAlignment.MiddleLeft,
        };
        content.Controls.Add(securityNote, 0, 5);
        content.SetColumnSpan(securityNote, 2);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Padding = new Padding(0, 7, 0, 0),
        };
        var save = new ModernButton { Text = primaryText ?? "Save for this session", Kind = ButtonKind.Primary, Width = 172, Height = Theme.ButtonHeight, Margin = new Padding(8, 0, 0, 0) };
        var cancel = new ModernButton { Text = cancelText ?? "Cancel", Width = 150, Height = Theme.ButtonHeight, DialogResult = DialogResult.Cancel, Margin = new Padding(0) };
        save.Click += SaveConnection;
        buttons.Controls.AddRange([save, cancel]);
        content.Controls.Add(buttons, 0, 6);
        content.SetColumnSpan(buttons, 2);

        Controls.Add(content);
        AcceptButton = save;
        CancelButton = cancel;
        UpdateCredentialInputs();
    }

    private static void AddRow(TableLayoutPanel layout, int row, string caption, Control control)
    {
        var label = new Label
        {
            Text = caption,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Theme.TextSecondary,
            Font = Theme.Body,
        };
        layout.Controls.Add(label, 0, row);
        layout.Controls.Add(control, 1, row);
    }

    private void UpdateCredentialInputs()
    {
        var enabled = !_useCurrentAccount.Checked;
        _userName.Enabled = enabled;
        _password.Enabled = enabled;
    }

    private void SaveConnection(object? sender, EventArgs e)
    {
        try
        {
            if (_useCurrentAccount.Checked)
            {
                Result = new ClientCenterConnectionSettings(null, null, (int)_port.Value, _useSsl.Checked);
            }
            else
            {
                var userName = _userName.Text.Trim();
                if (!userName.Contains('\\') || userName.StartsWith('\\') || userName.EndsWith('\\'))
                {
                    MessageBox.Show(this, @"Enter the username as DOMAIN\username, for example GLOBAL\adminname.",
                        "Username required", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    _userName.Focus();
                    return;
                }

                SecureString? securePassword = null;
                if (_password.Text.Length > 0)
                {
                    securePassword = new SecureString();
                    foreach (var character in _password.Text)
                    {
                        securePassword.AppendChar(character);
                    }

                    securePassword.MakeReadOnly();
                    _password.Clear();
                }
                else if (StringComparer.OrdinalIgnoreCase.Equals(userName, _current.UserName))
                {
                    securePassword = _current.CopyPassword();
                }

                if (securePassword is null || securePassword.Length == 0)
                {
                    securePassword?.Dispose();
                    MessageBox.Show(this, "Enter the password for the selected account.", "Password required",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    _password.Focus();
                    return;
                }

                Result = new ClientCenterConnectionSettings(userName, securePassword, (int)_port.Value, _useSsl.Checked);
            }

            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            Result?.Dispose();
            Result = null;
            MessageBox.Show(this, ex.Message, "Connection settings", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
