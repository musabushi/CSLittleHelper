namespace CSLittleHelper;

/// <summary>
/// Native PowerShell editor. Using the Windows rich text editor keeps normal
/// editing behavior available, including selection, clipboard shortcuts,
/// undo, and multi-line paste.
/// </summary>
internal sealed class ScriptEditor : RichTextBox
{
    public ScriptEditor()
    {
        BorderStyle = BorderStyle.None;
        BackColor = Theme.Surface;
        ForeColor = Theme.Text;
        Font = new Font("Cascadia Code", 10F, FontStyle.Regular, GraphicsUnit.Point);
        AcceptsTab = true;
        DetectUrls = false;
        HideSelection = false;
        ScrollBars = RichTextBoxScrollBars.Both;
        WordWrap = false;
        EnableAutoDragDrop = true;
        ShortcutsEnabled = true;
    }
}
