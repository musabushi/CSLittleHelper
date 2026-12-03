using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Reflection;
using Krypton.Toolkit;

namespace CSLittleHelper;

internal enum ThemeMode
{
    Light,
    Dark,
}

/// <summary>
/// Central design tokens for the application. Every colour, font and glyph used
/// by the UI lives here so the visual language stays consistent and can be
/// adjusted in one place.
///
/// Colours are mutable at runtime so the whole app can switch between the light
/// and dark palette. <see cref="SetMode"/> swaps every colour token and raises
/// <see cref="Changed"/>; <see cref="ApplyTo"/> walks an existing control tree
/// and translates the colours controls captured when they were built.
/// </summary>
internal static class Theme
{
    private static readonly FieldInfo[] ColorFields = typeof(Theme)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(field => field.FieldType == typeof(Color))
        .ToArray();

    private static readonly Dictionary<string, Color> LightPalette = new(StringComparer.Ordinal);
    private static readonly Dictionary<Color, Color> BackMap = new();
    private static readonly Dictionary<Color, Color> ForeMap = new();
    private static readonly HashSet<string> ForegroundTokens =
    [
        nameof(Text), nameof(TextSecondary), nameof(TextMuted), nameof(SidebarText),
        nameof(SidebarMuted), nameof(ScaniaRed), nameof(Success), nameof(SuccessText),
        nameof(Warning), nameof(WarningText), nameof(Danger), nameof(DangerText),
        nameof(InfoText), nameof(Accent), nameof(AccentHover), nameof(AccentPressed)
    ];

    static Theme()
    {
        foreach (var field in ColorFields)
        {
            LightPalette[field.Name] = (Color)(field.GetValue(null) ?? Color.Empty);
        }
    }

    /// <summary>Current palette.</summary>
    public static ThemeMode Mode { get; private set; } = ThemeMode.Light;

    /// <summary>Raised after the palette has been swapped.</summary>
    public static event Action? Changed;

    /// <summary>
    /// Switches every colour token to the requested palette and rebuilds the
    /// translation maps used to update controls that are already on screen.
    /// </summary>
    public static void SetMode(ThemeMode mode)
    {
        if (mode == Mode)
        {
            return;
        }

        var source = mode == ThemeMode.Dark ? LightPalette : DarkPalette;
        var target = mode == ThemeMode.Dark ? DarkPalette : LightPalette;

        BackMap.Clear();
        ForeMap.Clear();
        foreach (var field in ColorFields)
        {
            if (!target.TryGetValue(field.Name, out var value))
            {
                continue;
            }

            field.SetValue(null, value);

            if (!source.TryGetValue(field.Name, out var previous) || previous == value)
            {
                continue;
            }

            BackMap[previous] = value;
            if (ForegroundTokens.Contains(field.Name))
            {
                ForeMap[previous] = value;
            }
        }

        Mode = mode;
        Changed?.Invoke();
    }

    public static Color TranslateBack(Color color) =>
        color.A == 0 || !BackMap.TryGetValue(color, out var mapped) ? color : mapped;

    public static Color TranslateFore(Color color) =>
        color.A == 0 || !ForeMap.TryGetValue(color, out var mapped) ? color : mapped;

    /// <summary>
    /// Recursively updates a live control tree so controls that captured a
    /// palette colour in their constructor follow the active theme.
    /// </summary>
    public static void ApplyTo(Control control)
    {
        foreach (Control child in control.Controls)
        {
            ApplyTo(child);
        }

        switch (control)
        {
            case CardPanel card:
                card.FillColor = TranslateBack(card.FillColor);
                card.BorderColor = TranslateBack(card.BorderColor);
                break;
            case KryptonDataGridView kryptonGrid:
                KryptonScania.Apply(kryptonGrid);
                break;
            case BufferedGrid buffered:
                buffered.BackgroundColor = Surface;
                buffered.GridColor = Border;
                buffered.DefaultCellStyle = new DataGridViewCellStyle
                {
                    WrapMode = DataGridViewTriState.True,
                    Padding = new Padding(12, 6, 12, 6),
                    Font = BodyMedium,
                    ForeColor = Text,
                    BackColor = Surface,
                    SelectionBackColor = Selection,
                    SelectionForeColor = Text,
                };
                buffered.AlternatingRowsDefaultCellStyle =
                    new DataGridViewCellStyle { BackColor = SurfaceAlt };
                buffered.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
                {
                    BackColor = SurfaceAlt,
                    ForeColor = TextSecondary,
                    Font = CaptionStrong,
                    Padding = new Padding(12, 7, 12, 7),
                    SelectionBackColor = SurfaceAlt,
                    SelectionForeColor = TextSecondary,
                };
                break;
            case DataGridView grid:
                grid.BackgroundColor = Surface;
                grid.GridColor = Border;
                grid.DefaultCellStyle.BackColor = Surface;
                grid.DefaultCellStyle.ForeColor = Text;
                grid.DefaultCellStyle.SelectionBackColor = Selection;
                grid.DefaultCellStyle.SelectionForeColor = Text;
                break;
            case KryptonTextBox textBox:
                KryptonScania.Apply(textBox);
                break;
            case KryptonComboBox comboBox:
                KryptonScania.Apply(comboBox);
                break;
            case ComboBox comboBox:
                StyleComboBox(comboBox);
                break;
        }

        if (control.BackColor != Color.Transparent && control.BackColor.A != 0)
        {
            control.BackColor = TranslateBack(control.BackColor);
        }

        if (control.ForeColor.A != 0)
        {
            control.ForeColor = TranslateFore(control.ForeColor);
        }

        if (control is LinkLabel link)
        {
            link.LinkColor = TranslateFore(link.LinkColor);
            link.ActiveLinkColor = TranslateFore(link.ActiveLinkColor);
            link.VisitedLinkColor = TranslateFore(link.VisitedLinkColor);
        }

        control.Invalidate();
    }

    /// <summary>
    /// Standard combo boxes draw their drop-down list with system colours, which
    /// leaves light text on a white popup in the dark theme. Owner drawing keeps
    /// both themes readable.
    /// </summary>
    private static void StyleComboBox(ComboBox combo)
    {
        combo.BackColor = Surface;
        combo.ForeColor = Text;
        if (combo.DrawMode == DrawMode.OwnerDrawFixed)
        {
            return;
        }

        combo.DrawMode = DrawMode.OwnerDrawFixed;
        combo.ItemHeight = Math.Max(combo.ItemHeight, combo.Font.Height + 6);
        combo.DrawItem += (_, e) =>
        {
            if (e.Index < 0)
            {
                return;
            }

            var selected = (e.State & DrawItemState.Selected) != 0;
            using (var back = new SolidBrush(selected ? Selection : Surface))
            {
                e.Graphics.FillRectangle(back, e.Bounds);
            }

            TextRenderer.DrawText(e.Graphics, combo.Items[e.Index]?.ToString() ?? string.Empty,
                combo.Font, e.Bounds, selected ? Text : TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        };
    }

    // ---- Dark palette -----------------------------------------------------
    // Apple-inspired dark theme: deep surfaces, vibrant accent, subtle borders,
    // generous whitespace. High contrast for readability, minimal chrome.
    private static readonly Dictionary<string, Color> DarkPalette = new(StringComparer.Ordinal)
    {
        ["Page"] = Color.FromArgb(10, 10, 12),
        ["Surface"] = Color.FromArgb(20, 20, 24),
        ["SurfaceAlt"] = Color.FromArgb(28, 28, 32),
        ["SurfaceSunken"] = Color.FromArgb(14, 14, 18),
        ["Border"] = Color.FromArgb(56, 56, 64),
        ["BorderStrong"] = Color.FromArgb(80, 80, 92),
        ["BorderHover"] = Color.FromArgb(110, 110, 128),
        ["BorderFocus"] = Color.FromArgb(48, 144, 255),
        ["Divider"] = Color.FromArgb(44, 44, 52),

        ["Text"] = Color.FromArgb(244, 244, 247),
        ["TextSecondary"] = Color.FromArgb(192, 192, 200),
        ["TextMuted"] = Color.FromArgb(144, 144, 156),
        ["TextOnDark"] = Color.FromArgb(255, 255, 255),
        ["TextOnDarkMuted"] = Color.FromArgb(176, 176, 192),

        ["Sidebar"] = Color.FromArgb(0, 0, 0),          // surface-black #000000
        ["SidebarHover"] = Color.FromArgb(20, 20, 26),
        ["SidebarActive"] = Color.FromArgb(28, 28, 36),
        ["SidebarLine"] = Color.FromArgb(32, 32, 40),
        ["SidebarText"] = Color.FromArgb(192, 192, 200),
        ["SidebarTextActive"] = Color.FromArgb(255, 255, 255),
        ["SidebarMuted"] = Color.FromArgb(132, 132, 148),

        ["Navy"] = Color.FromArgb(8, 8, 10),
        ["NavyRaised"] = Color.FromArgb(18, 18, 26),
        ["NavyHover"] = Color.FromArgb(28, 28, 38),
        ["NavyActive"] = Color.FromArgb(38, 38, 52),
        ["NavyLine"] = Color.FromArgb(32, 32, 40),
        ["NavyLight"] = Color.FromArgb(55, 55, 70),
        ["Accent"] = Color.FromArgb(0, 102, 204),       // Action Blue #0066cc
        ["AccentHover"] = Color.FromArgb(0, 113, 227),  // primary-focus #0071e3
        ["AccentPressed"] = Color.FromArgb(0, 90, 180),
        ["AccentLight"] = Color.FromArgb(28, 48, 72),
        ["AccentSoft"] = Color.FromArgb(20, 36, 56),
        ["ScaniaRed"] = Color.FromArgb(255, 70, 70),
        ["ScaniaRedSoft"] = Color.FromArgb(60, 20, 20),
        ["ScaniaRedHover"] = Color.FromArgb(255, 90, 90),

        ["Success"] = Color.FromArgb(95, 211, 154),
        ["SuccessSoft"] = Color.FromArgb(18, 48, 31),
        ["SuccessBorder"] = Color.FromArgb(44, 107, 76),
        ["SuccessText"] = Color.FromArgb(143, 230, 188),
        ["Warning"] = Color.FromArgb(233, 184, 91),
        ["WarningSoft"] = Color.FromArgb(51, 40, 15),
        ["WarningBorder"] = Color.FromArgb(107, 86, 38),
        ["WarningText"] = Color.FromArgb(243, 208, 138),
        ["Danger"] = Color.FromArgb(240, 126, 114),
        ["DangerSoft"] = Color.FromArgb(58, 30, 28),
        ["DangerHover"] = Color.FromArgb(74, 38, 34),
        ["DangerBorder"] = Color.FromArgb(110, 58, 52),
        ["DangerText"] = Color.FromArgb(247, 175, 166),
        ["InfoSoft"] = Color.FromArgb(21, 42, 60),
        ["InfoBorder"] = Color.FromArgb(44, 79, 110),
        ["InfoText"] = Color.FromArgb(169, 206, 236),

        ["RowHover"] = Color.FromArgb(30, 44, 59),
        ["Selection"] = Color.FromArgb(36, 66, 95),
        ["SelectionBorder"] = Color.FromArgb(77, 163, 240),
        ["SurfaceHover"] = Color.FromArgb(34, 48, 63),
        ["LogBack"] = Color.FromArgb(11, 18, 26),
        ["LogBorder"] = Color.FromArgb(38, 53, 69),
        ["LogText"] = Color.FromArgb(211, 221, 231),
        ["LogMuted"] = Color.FromArgb(126, 143, 163),
        ["LogCritical"] = Color.FromArgb(255, 143, 133),
        ["LogError"] = Color.FromArgb(255, 179, 122),
        ["LogWarning"] = Color.FromArgb(240, 208, 133),

        ["Shadow1"] = Color.FromArgb(48, 0, 0, 0),
        ["Shadow2"] = Color.FromArgb(64, 0, 0, 0),
        ["Shadow3"] = Color.FromArgb(80, 0, 0, 0),
        ["ShadowOverlay"] = Color.FromArgb(96, 0, 0, 0),
    };

    // ---- Surfaces ---------------------------------------------------------
    public static Color Page = Color.FromArgb(248, 248, 250);
    public static Color Surface = Color.White;
    public static Color SurfaceAlt = Color.FromArgb(244, 244, 246);
    public static Color SurfaceSunken = Color.FromArgb(238, 238, 240);
    public static Color Border = Color.FromArgb(226, 226, 232);
    public static Color BorderStrong = Color.FromArgb(211, 211, 219);
    public static Color BorderHover = Color.FromArgb(189, 189, 199);
    public static Color BorderFocus = Color.FromArgb(108, 99, 255);
    public static Color Divider = Color.FromArgb(230, 230, 236);

    // ---- Text -------------------------------------------------------------
    public static Color Text = Color.FromArgb(29, 29, 34);
    public static Color TextSecondary = Color.FromArgb(99, 99, 111);
    public static Color TextMuted = Color.FromArgb(163, 163, 170);
    public static Color TextOnDark = Color.FromArgb(255, 255, 255);
    public static Color TextOnDarkMuted = Color.FromArgb(180, 180, 190);

    // ---- Sidebar / chrome -------------------------------------------------
    public static Color Sidebar = Color.FromArgb(250, 250, 252);
    public static Color SidebarHover = Color.FromArgb(240, 240, 244);
    public static Color SidebarActive = Color.FromArgb(232, 232, 238);
    public static Color SidebarLine = Color.FromArgb(226, 226, 232);
    public static Color SidebarText = Color.FromArgb(55, 55, 64);
    public static Color SidebarTextActive = Color.FromArgb(28, 28, 34);
    public static Color SidebarMuted = Color.FromArgb(120, 120, 130);

    // ---- Brand ------------------------------------------------------------
    public static Color Navy = Color.FromArgb(248, 248, 250);
    public static Color NavyRaised = Color.FromArgb(240, 240, 244);
    public static Color NavyHover = Color.FromArgb(232, 232, 238);
    public static Color NavyActive = Color.FromArgb(226, 226, 232);
    public static Color NavyLine = Color.FromArgb(211, 211, 219);
    public static Color NavyLight = Color.FromArgb(250, 250, 250);
    public static Color Accent = Color.FromArgb(108, 99, 255);
    public static Color AccentHover = Color.FromArgb(96, 87, 230);
    public static Color AccentPressed = Color.FromArgb(85, 77, 205);
    public static Color AccentLight = Color.FromArgb(234, 232, 253);
    public static Color AccentSoft = Color.FromArgb(229, 226, 250);
    public static Color ScaniaRed = Color.FromArgb(213, 43, 30);
    public static Color ScaniaRedSoft = Color.FromArgb(254, 236, 234);
    public static Color ScaniaRedHover = Color.FromArgb(254, 242, 240);

    // ---- Semantic ---------------------------------------------------------
    public static Color Success = Color.FromArgb(18, 105, 62);
    public static Color SuccessSoft = Color.FromArgb(222, 242, 232);
    public static Color SuccessBorder = Color.FromArgb(158, 216, 186);
    public static Color SuccessText = Color.FromArgb(14, 78, 47);
    public static Color Warning = Color.FromArgb(145, 88, 0);
    public static Color WarningSoft = Color.FromArgb(254, 244, 220);
    public static Color WarningBorder = Color.FromArgb(236, 204, 132);
    public static Color WarningText = Color.FromArgb(94, 58, 4);
    public static Color Danger = Color.FromArgb(165, 34, 28);
    public static Color DangerSoft = Color.FromArgb(254, 234, 232);
    public static Color DangerHover = Color.FromArgb(254, 240, 238);
    public static Color DangerBorder = Color.FromArgb(236, 176, 170);
    public static Color DangerText = Color.FromArgb(108, 24, 18);
    public static Color InfoSoft = Color.FromArgb(226, 240, 252);
    public static Color InfoBorder = Color.FromArgb(168, 208, 236);
    public static Color InfoText = Color.FromArgb(24, 58, 90);

    // ---- Interaction ------------------------------------------------------
    public static Color RowHover = Color.FromArgb(232, 242, 252);
    public static Color Selection = Color.FromArgb(212, 230, 248);
    public static Color SelectionBorder = Color.FromArgb(0, 98, 160);
    public static Color SurfaceHover = Color.FromArgb(240, 245, 251);
    public static Color LogBack = Color.FromArgb(16, 24, 33);
    public static Color LogBorder = Color.FromArgb(32, 44, 56);
    public static Color LogText = Color.FromArgb(208, 218, 228);
    public static Color LogMuted = Color.FromArgb(110, 130, 150);
    public static Color LogCritical = Color.FromArgb(255, 135, 125);
    public static Color LogError = Color.FromArgb(255, 165, 105);
    public static Color LogWarning = Color.FromArgb(238, 200, 115);

    // ---- Elevation/Shadow -------------------------------------------------
    public static Color Shadow1 = Color.FromArgb(14, 20, 35, 60);
    public static Color Shadow2 = Color.FromArgb(18, 18, 32, 55);
    public static Color Shadow3 = Color.FromArgb(22, 16, 28, 50);
    public static Color ShadowOverlay = Color.FromArgb(40, 8, 20, 40);

    // ---- Type scale -------------------------------------------------------
    public static readonly Font Body = new("Segoe UI", 9F);
    public static readonly Font BodyMedium = new("Segoe UI", 9.5F);
    public static readonly Font BodyStrong = new("Segoe UI", 9.5F, FontStyle.Bold);
    public static readonly Font Small = new("Segoe UI", 8.5F);
    public static readonly Font Caption = new("Segoe UI", 8F);
    public static readonly Font CaptionStrong = new("Segoe UI", 8F, FontStyle.Bold);
    public static readonly Font Heading = new("Segoe UI", 12F, FontStyle.Bold);
    public static readonly Font Title = new("Segoe UI", 18F, FontStyle.Bold);
    public static readonly Font TitleMedium = new("Segoe UI", 14F, FontStyle.Bold);
    public static readonly Font Brand = new("Segoe UI", 16F, FontStyle.Bold);
    public static readonly Font NavItemText = new("Segoe UI", 11F);
    public static readonly Font NavItemSectionHeader = new("Segoe UI", 10F, FontStyle.Bold);
    public static readonly Font Mono = new("Consolas", 8.5F);
    public static readonly Font MonoSmall = new("Consolas", 8F);

    // ---- Icon fonts -------------------------------------------------------
    public static readonly Font IconSmall = new("Segoe Fluent Icons", 12F);
    public static readonly Font IconMedium = new("Segoe Fluent Icons", 16F);
    public static readonly Font IconLarge = new("Segoe Fluent Icons", 20F);
    public static readonly Font IconXLarge = new("Segoe Fluent Icons", 24F);

    // ---- Spacing ----------------------------------------------------------
    public const int SpacingXs = 4;
    public const int SpacingSm = 8;
    public const int SpacingMd = 12;
    public const int SpacingLg = 16;
    public const int SpacingXl = 24;
    public const int Spacing2Xl = 32;
    public const int Spacing3Xl = 48;

    // ---- Radius -----------------------------------------------------------
    public const int RadiusXs = 4;
    public const int RadiusSm = 6;
    public const int RadiusMd = 8;
    public const int RadiusLg = 12;
    public const int RadiusXl = 16;
    public const int Radius2Xl = 24;
    public const int RadiusFull = 9999;

    // ---- Control dimensions -----------------------------------------------
    public const int ButtonHeight = 38;
    public const int ButtonHeightSm = 32;
    public const int ButtonHeightLg = 44;
    public const int InputHeight = 38;
    public const int InputHeightSm = 32;
    public const int NavItemHeight = 44;
    public const int NavWidth = 252;
    public const int SidebarWidth = 264;
    public const int TopBarHeight = 78;
    public const int PageHeaderHeight = 88;
    public const int StatusBarHeight = 34;

    // ---- Legacy aliases (for backward compatibility) --------------------
    public const int CardRadius = RadiusLg;
    public const int ControlRadius = RadiusMd;
    public const int TextBoxHeight = InputHeight;

    // ---- Elevation levels -------------------------------------------------
    public static int ElevationNone => 0;

    public static int ElevationSm => 1;

    public static int ElevationMd => 2;

    public static int ElevationLg => 3;

    public static int ElevationXl => 4;

    // ---- Glyphs (Segoe Fluent Icons) --------------------------------------
    public const string GlyphSearch = "\uE721";
    public const string GlyphClear = "\uE74D";
    public const string GlyphRefresh = "\uE72C";
    public const string GlyphCopy = "\uE8C8";
    public const string GlyphSave = "\uE74E";
    public const string GlyphLock = "\uE72E";
    public const string GlyphUnlock = "\uE730";
    public const string GlyphPerson = "\uE77B";
    public const string GlyphAccount = "\uE8B8";
    public const string GlyphMessage = "\uE8BD";
    public const string GlyphDevices = "\uE772";
    public const string GlyphComputer = "\uE7F4";
    public const string GlyphPackage = "\uE8F1";
    public const string GlyphDiagnostic = "\uE7F3";
    public const string GlyphCompare = "\uE8AB";
    public const string GlyphPowerShell = "\uE756";
    public const string GlyphFolder = "\uE8B7";
    public const string GlyphWMI = "\uE8E5";
    public const string GlyphPing = "\uE774";
    public const string GlyphCog = "\uE713";
    public const string GlyphChevronDown = "\uE76C";
    public const string GlyphChevronRight = "\uE76D";
    public const string GlyphAdd = "\uE710";
    public const string GlyphDelete = "\uE74D";
    public const string GlyphSettings = "\uE713";
    public const string GlyphExport = "\uE74E";
    public const string GlyphError = "\uEA39";
    public const string GlyphWarning = "\uE7BA";
    public const string GlyphInfo = "\uE946";
    public const string GlyphCheck = "\uE930";
    public const string GlyphPlay = "\uE768";
    public const string GlyphStop = "\uE711";
    public const string GlyphNew = "\uE710";
    public const string GlyphUser = "\uE77B";
    public const string GlyphServer = "\uE7F4";
    public const string GlyphShield = "\uE72E";
    public const string GlyphPower = "\uE7E8";
    public const string GlyphChart = "\uE8F2";
    public const string GlyphTerminal = "\uE756";
    public const string GlyphDocument = "\uE8A5";
    public const string GlyphCogSmall = "\uE713";
    public const string GlyphEventLog = "\uE8E5";
    public const string GlyphNetwork = "\uE774";
    public const string GlyphTasks = "\uE787";
    public const string GlyphProcess = "\uE8FD";
    public const string GlyphCertificate = "\uE8A6";
    public const string GlyphUpdate = "\uE8EE";
    public const string GlyphDriver = "\uE8B3";
    public const string GlyphCloud = "\uE753";
    public const string GlyphBulk = "\uE8EF";
    public const string GlyphSun = "\uE706";
    public const string GlyphMoon = "\uE708";

    // ---- Graphics helpers -------------------------------------------------
    public static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return path;
        }

        radius = Math.Max(0, Math.Min(radius, Math.Min(bounds.Width, bounds.Height) / 2));
        if (radius == 0) { path.AddRectangle(bounds);
            return path; }
        var d = radius * 2;
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>
    /// Finds the colour a control is actually sitting on. Custom painted
    /// controls need this instead of <see cref="Control.BackColor"/>, because
    /// transparent containers report <see cref="Color.Transparent"/> and
    /// leaving the corners unpainted shows stale pixels from earlier frames.
    /// </summary>
    public static Color ResolveBackdrop(Control control)
    {
        for (var parent = control.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is CardPanel card)
            {
                return card.FillColor;
            }

            var color = parent.BackColor;
            if (color.A == 255)
            {
                return color;
            }
        }

        return Page;
    }

    public static void FillRounded(Graphics g, Rectangle bounds, int radius, Color color)
    {
        using var path = RoundedRect(bounds, radius);
        using var brush = new SolidBrush(color);
        g.FillPath(brush, path);
    }

    public static void DrawRounded(Graphics g, Rectangle bounds, int radius, Color color, float width = 1f)
    {
        var inset = new Rectangle(bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1);
        using var path = RoundedRect(inset, radius);
        using var pen = new Pen(color, width);
        g.DrawPath(pen, path);
    }

    public static void DrawShadow(Graphics g, Rectangle bounds, int radius, int elevation = 1)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var shadowColor = elevation switch
        {
            1 => Shadow1,
            2 => Shadow2,
            3 => Shadow3,
            _ => Shadow3,
        };
        for (int i = elevation; i >= 1; i--)
        {
            var offset = i * 2;
            var shadow = new Rectangle(bounds.X + offset, bounds.Y + offset + 1, bounds.Width - offset * 2, bounds.Height - offset * 2);
            using var path = RoundedRect(shadow, radius);
            using var brush = new SolidBrush(shadowColor);
            g.FillPath(brush, path);
        }
    }

    public static void DrawSoftShadow(Graphics g, Rectangle bounds, int radius, int layers = 3)
    {
        DrawShadow(g, bounds, radius, layers);
    }

    public static void DrawElevation(Graphics g, Rectangle bounds, int radius, int elevation)
    {
        if (elevation <= 0)
        {
            return;
        }

        g.SmoothingMode = SmoothingMode.AntiAlias;
        
        // Modern layered shadow with blur-like effect
        var layers = elevation switch
        {
            1 => new (int offset, int blur, int alpha)[] { (1, 3, 8), (2, 6, 5) },
            2 => new (int offset, int blur, int alpha)[] { (1, 3, 10), (3, 8, 7), (6, 14, 4) },
            3 => new (int offset, int blur, int alpha)[] { (2, 4, 12), (6, 12, 8), (12, 24, 5) },
            4 => new (int offset, int blur, int alpha)[] { (4, 8, 14), (12, 24, 10), (24, 48, 6) },
            _ => Array.Empty<(int, int, int)>(),
        };

        foreach (var (offset, blur, alpha) in layers)
        {
            var shadow = new Rectangle(
                bounds.X + offset, 
                bounds.Y + offset, 
                bounds.Width - offset * 2, 
                bounds.Height - offset * 2);
            
            using var path = RoundedRect(shadow, radius);
            using var brush = new SolidBrush(Color.FromArgb(alpha, 6, 18, 38));
            g.FillPath(brush, path);
        }
    }

    public static (Color Fill, Color Border, Color Fore) Tone(AlertTone tone) => tone switch
    {
        AlertTone.Success => (SuccessSoft, SuccessBorder, Success),
        AlertTone.Warning => (WarningSoft, WarningBorder, Warning),
        AlertTone.Danger => (DangerSoft, DangerBorder, Danger),
        AlertTone.Accent => (InfoSoft, InfoBorder, Accent),
        _ => (SurfaceAlt, Border, TextSecondary),
    };
}

/// <summary>
/// Scania color helpers for Krypton controls.
/// Use like: KryptonScania.Apply(btn, ButtonKind.Primary);
/// </summary>
internal static class KryptonScania
{
    public static void Apply(KryptonButton btn, ButtonKind kind = ButtonKind.Secondary)
    {
        btn.StateCommon.Border.Rounding = Theme.RadiusMd;
        btn.StateCommon.Content.Padding = new Padding(16, 8, 16, 8);
        btn.StateCommon.Content.ShortText.Font = Theme.BodyMedium;
        btn.StateCommon.Content.ShortText.Trim = PaletteTextTrim.EllipsisCharacter;

        if (kind == ButtonKind.Primary)
        {
            btn.OverrideDefault.Back.Color1 = Theme.Accent;
            btn.OverrideDefault.Back.ColorStyle = PaletteColorStyle.Solid;
            btn.OverrideDefault.Border.Color1 = Color.Empty;
            btn.OverrideDefault.Content.ShortText.Color1 = Color.White;
            btn.StateTracking.Back.Color1 = Theme.AccentHover;
            btn.StatePressed.Back.Color1 = Theme.AccentPressed;
        }
        else if (kind == ButtonKind.Danger)
        {
            btn.OverrideDefault.Back.Color1 = Theme.Surface;
            btn.OverrideDefault.Border.Color1 = Theme.DangerBorder;
            btn.OverrideDefault.Border.DrawBorders = PaletteDrawBorders.All;
            btn.OverrideDefault.Border.Width = 1;
            btn.OverrideDefault.Content.ShortText.Color1 = Theme.Danger;
            btn.StateTracking.Back.Color1 = Theme.DangerSoft;
            btn.StateTracking.Border.Color1 = Theme.Danger;
            btn.StateTracking.Border.DrawBorders = PaletteDrawBorders.All;
            btn.StatePressed.Back.Color1 = Theme.DangerHover;
            btn.StatePressed.Border.Color1 = Theme.Danger;
        }
        else if (kind == ButtonKind.Ghost)
        {
            btn.OverrideDefault.Back.Color1 = Color.Transparent;
            btn.OverrideDefault.Border.Color1 = Color.Empty;
            btn.OverrideDefault.Content.ShortText.Color1 = Theme.TextSecondary;
            btn.StateTracking.Back.Color1 = Theme.SurfaceSunken;
            btn.StatePressed.Back.Color1 = Theme.SurfaceAlt;
        }
        else // Secondary
        {
            btn.OverrideDefault.Back.Color1 = Theme.Surface;
            btn.OverrideDefault.Border.Color1 = Theme.BorderStrong;
            btn.OverrideDefault.Border.DrawBorders = PaletteDrawBorders.All;
            btn.OverrideDefault.Border.Width = 1;
            btn.OverrideDefault.Content.ShortText.Color1 = Theme.Text;
            btn.StateTracking.Back.Color1 = Theme.SurfaceAlt;
            btn.StateTracking.Border.Color1 = Theme.BorderHover;
            btn.StateTracking.Border.DrawBorders = PaletteDrawBorders.All;
            btn.StatePressed.Back.Color1 = Theme.SurfaceSunken;
            btn.StatePressed.Border.Color1 = Theme.BorderStrong;
        }
        
        btn.StateDisabled.Back.Color1 = Theme.SurfaceAlt;
        btn.StateDisabled.Border.Color1 = Theme.Border;
        btn.StateDisabled.Border.DrawBorders = PaletteDrawBorders.All;
        btn.StateDisabled.Content.ShortText.Color1 = Theme.TextMuted;
    }

    public static void ApplyPrimary(KryptonButton btn, string text, string glyph = null)
    {
        btn.Values.Text = text;
        if (!string.IsNullOrEmpty(glyph))
        {
            btn.Values.Image = GetGlyphImage(glyph, 14);
        }

        Apply(btn, ButtonKind.Primary);
    }

    public static void ApplySecondary(KryptonButton btn, string text, string glyph = null)
    {
        btn.Values.Text = text;
        if (!string.IsNullOrEmpty(glyph))
        {
            btn.Values.Image = GetGlyphImage(glyph, 14);
        }

        Apply(btn, ButtonKind.Secondary);
    }

    public static void ApplyGhost(KryptonButton btn, string text, string glyph = null)
    {
        btn.Values.Text = text;
        if (!string.IsNullOrEmpty(glyph))
        {
            btn.Values.Image = GetGlyphImage(glyph, 14);
        }

        Apply(btn, ButtonKind.Ghost);
    }

    public static void ApplyDanger(KryptonButton btn, string text, string glyph = null)
    {
        btn.Values.Text = text;
        if (!string.IsNullOrEmpty(glyph))
        {
            btn.Values.Image = GetGlyphImage(glyph, 14);
        }

        Apply(btn, ButtonKind.Danger);
    }

    private static Image? GetGlyphImage(string glyph, int size)
    {
        if (string.IsNullOrEmpty(glyph))
        {
            return null;
        }

        var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var font = new Font("Segoe Fluent Icons", size * 0.75f);
            var brush = new SolidBrush(Color.White);
            var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(glyph, font, brush, new RectangleF(0, 0, size, size), sf);
        }

        return bmp;
    }

    public static void Apply(KryptonTextBox txt)
    {
        txt.StateCommon.Back.Color1 = Theme.Surface;
        txt.StateCommon.Border.Color1 = Theme.BorderStrong;
        txt.StateCommon.Border.DrawBorders = PaletteDrawBorders.All;
        txt.StateCommon.Border.Rounding = Theme.RadiusMd;
        txt.StateCommon.Border.Width = 1;
        txt.StateCommon.Content.Color1 = Theme.Text;
        txt.StateCommon.Content.Padding = new Padding(12, 8, 12, 8);
        txt.StateCommon.Content.Font = Theme.BodyMedium;
        txt.StateActive.Border.Color1 = Theme.Accent;
        txt.StateActive.Border.Width = 2;
        txt.StateDisabled.Back.Color1 = Theme.SurfaceAlt;
        txt.StateDisabled.Border.Color1 = Theme.Border;
        txt.StateDisabled.Content.Color1 = Theme.TextMuted;
    }

    public static void Apply(KryptonComboBox cmb)
    {
        cmb.StateCommon.ComboBox.Back.Color1 = Theme.Surface;
        cmb.StateCommon.ComboBox.Border.Color1 = Theme.BorderStrong;
        cmb.StateCommon.ComboBox.Border.DrawBorders = PaletteDrawBorders.All;
        cmb.StateCommon.ComboBox.Border.Rounding = Theme.RadiusMd;
        cmb.StateCommon.ComboBox.Border.Width = 1;
        cmb.StateCommon.ComboBox.Content.Color1 = Theme.Text;
        cmb.StateCommon.ComboBox.Content.Font = Theme.BodyMedium;
        cmb.StateCommon.ComboBox.Content.Padding = new Padding(12, 8, 12, 8);
        cmb.StateActive.ComboBox.Border.Color1 = Theme.Accent;
        cmb.StateActive.ComboBox.Border.Width = 2;
        cmb.StateDisabled.ComboBox.Back.Color1 = Theme.SurfaceAlt;
        cmb.StateDisabled.ComboBox.Border.Color1 = Theme.Border;
        cmb.StateDisabled.ComboBox.Content.Color1 = Theme.TextMuted;
    }

    public static void Apply(KryptonDataGridView grid)
    {
        grid.StateCommon.Background.Color1 = Theme.Surface;
        grid.StateCommon.Background.Color2 = Theme.Surface;
        grid.StateCommon.DataCell.Back.Color1 = Theme.Surface;
        grid.StateCommon.DataCell.Border.Color1 = Theme.Border;
        grid.StateCommon.DataCell.Border.DrawBorders = PaletteDrawBorders.All;
        grid.StateCommon.DataCell.Content.Color1 = Theme.Text;
        grid.StateCommon.DataCell.Content.Font = Theme.Body;
        
        // Header column styling
        grid.StateCommon.HeaderColumn.Back.Color1 = Theme.Navy;
        grid.StateCommon.HeaderColumn.Back.Color2 = Theme.NavyRaised;
        grid.StateCommon.HeaderColumn.Back.ColorStyle = PaletteColorStyle.Linear;
        grid.StateCommon.HeaderColumn.Back.ColorAngle = 90f;
        grid.StateCommon.HeaderColumn.Border.Color1 = Theme.NavyLine;
        grid.StateCommon.HeaderColumn.Border.DrawBorders = PaletteDrawBorders.Bottom;
        grid.StateCommon.HeaderColumn.Border.Width = 1;
        grid.StateCommon.HeaderColumn.Content.Color1 = Color.White;
        grid.StateCommon.HeaderColumn.Content.Font = Theme.BodyStrong;
        grid.StateCommon.HeaderColumn.Content.Padding = new Padding(12, 8, 12, 8);
        
        // Row header styling
        grid.StateCommon.HeaderRow.Back.Color1 = Theme.Navy;
        grid.StateCommon.HeaderRow.Border.Color1 = Theme.NavyLine;
        grid.StateCommon.HeaderRow.Border.DrawBorders = PaletteDrawBorders.Right;
        
        grid.RowHeadersVisible = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
    }

    public static (Color Fill, Color Border, Color Fore) Tone(AlertTone tone) => tone switch
    {
        AlertTone.Success => (Theme.SuccessSoft, Theme.SuccessBorder, Theme.Success),
        AlertTone.Warning => (Theme.WarningSoft, Theme.WarningBorder, Theme.Warning),
        AlertTone.Danger => (Theme.DangerSoft, Theme.DangerBorder, Theme.Danger),
        AlertTone.Accent => (Theme.InfoSoft, Theme.InfoBorder, Theme.Accent),
        _ => (Theme.SurfaceAlt, Theme.Border, Theme.TextSecondary),
    };
}

internal enum AlertTone
{
    Neutral,
    Accent,
    Success,
    Warning,
    Danger,
}