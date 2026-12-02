using System.Drawing;
using System.Windows.Forms;

namespace CSLittleHelper;

/// <summary>
/// Login dialog shown at app startup. Accepts a Scania email address and password.
/// On success the credentials are stored on the form so MainForm can pass them
/// to ServiceNow (Basic auth) or other authenticated services.
/// </summary>
internal sealed partial class LoginForm : Form
{
    private readonly TextBox _emailBox = new() { Width = 320 };
    private readonly TextBox _passwordBox = new() { Width = 320, UseSystemPasswordChar = true };
    private readonly Button _loginButton = new() { Text = "Sign in", Width = 120, DialogResult = DialogResult.OK };
    private readonly Label _errorLabel = new() { ForeColor = Color.FromArgb(213, 43, 30), AutoSize = true, Visible = false };

    public string? Email { get; private set; }
    public string? Password { get; private set; }

    public LoginForm()
    {
        Text = "CS Little Helper — Sign in";
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(420, 300);
        MinimumSize = Size;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Theme.Page;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 6,
            Padding = new Padding(Theme.SpacingXl, Theme.SpacingXl, Theme.SpacingXl, Theme.SpacingXl)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var title = new Label
        {
            Text = "CS Little Helper",
            Font = Theme.Heading,
            ForeColor = Theme.Text,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
        var subtitle = new Label
        {
            Text = "Sign in with your Scania account",
            Font = Theme.Caption,
            ForeColor = Theme.TextMuted,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };

        var emailLabel = new Label { Text = "Email (e.g. musa.bushi@scania.com)", Dock = DockStyle.Fill, ForeColor = Theme.TextSecondary, Font = Theme.Small };
        _emailBox.Text = Environment.UserName + "@scania.com";
        _emailBox.Dock = DockStyle.Fill;

        var passwordLabel = new Label { Text = "Password", Dock = DockStyle.Fill, ForeColor = Theme.TextSecondary, Font = Theme.Small };
        _passwordBox.Dock = DockStyle.Fill;

        _errorLabel.Dock = DockStyle.Fill;
        _errorLabel.TextAlign = ContentAlignment.MiddleLeft;

        _loginButton.Click += (_, _) =>
        {
            Email = _emailBox.Text.Trim();
            Password = _passwordBox.Text;

            if (string.IsNullOrEmpty(Email) || string.IsNullOrEmpty(Password))
            {
                _errorLabel.Text = "Please enter both email and password.";
                _errorLabel.Visible = true;
                return;
            }

            DialogResult = DialogResult.OK;
            Close();
        };

        // Enter key triggers login
        AcceptButton = _loginButton;

        var buttonPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true
        };
        buttonPanel.Controls.Add(_loginButton);

        layout.Controls.Add(title, 0, 0);
        layout.Controls.Add(subtitle, 0, 1);
        layout.Controls.Add(emailLabel, 0, 2);
        layout.Controls.Add(_emailBox, 0, 3);
        layout.Controls.Add(passwordLabel, 0, 4);
        layout.Controls.Add(_passwordBox, 0, 5);
        // Note: error label and button panel are added below for proper layout

        // Rebuild with proper flow
        layout.Controls.Clear();
        layout.RowStyles.Clear();
        layout.RowCount = 7;
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));  // title
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));  // subtitle
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));  // email label
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));  // email box
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));  // password label
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));  // password box
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));  // buttons + error

        var buttonRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1
        };
        buttonRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        buttonRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        buttonRow.Controls.Add(_errorLabel, 0, 0);
        buttonRow.Controls.Add(_loginButton, 1, 0);

        layout.Controls.Add(title, 0, 0);
        layout.Controls.Add(subtitle, 0, 1);
        layout.Controls.Add(emailLabel, 0, 2);
        layout.Controls.Add(_emailBox, 0, 3);
        layout.Controls.Add(passwordLabel, 0, 4);
        layout.Controls.Add(_passwordBox, 0, 5);
        layout.Controls.Add(buttonRow, 0, 6);

        Controls.Add(layout);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        _emailBox.Focus();
    }
}
