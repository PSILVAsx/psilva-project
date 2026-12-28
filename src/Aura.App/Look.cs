namespace Aura.App;

/// <summary>As cores da AURA nas janelas comuns do Windows: o mesmo escuro azulado e a mesma luz da tela principal.</summary>
internal static class Look
{
    private static readonly Color Back = Color.FromArgb(9, 14, 32), Raised = Color.FromArgb(18, 27, 54), Line = Color.FromArgb(28, 40, 74), Text = Color.FromArgb(233, 240, 255), Light = Color.FromArgb(88, 180, 255);
    public static readonly Color Warn = Color.FromArgb(255, 185, 92), Calm = Text;

    public static void Apply(Control c)
    {
        (c.BackColor, c.ForeColor) = (Back, Text);
        switch (c)
        {
            case Button b: b.FlatStyle = FlatStyle.Flat; b.BackColor = Raised; b.FlatAppearance.BorderColor = Line; b.FlatAppearance.MouseOverBackColor = Line; b.Padding = new(6, 2, 6, 2); break;
            case ComboBox box: box.FlatStyle = FlatStyle.Flat; box.BackColor = Raised; break;
            case TextBox t: t.BorderStyle = BorderStyle.FixedSingle; t.BackColor = Raised; break;
            case ListBox l: l.BorderStyle = BorderStyle.None; l.BackColor = Raised; break;
            case LinkLabel k: (k.LinkColor, k.ActiveLinkColor, k.VisitedLinkColor) = (Light, Text, Light); break;
            case DataGridView g:
                g.EnableHeadersVisualStyles = false; g.BackgroundColor = Back; g.GridColor = Line; g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal; g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
                g.DefaultCellStyle = new(g.DefaultCellStyle) { BackColor = Back, ForeColor = Text, SelectionBackColor = Line, SelectionForeColor = Text, Padding = new(4, 3, 4, 3) };
                g.ColumnHeadersDefaultCellStyle = new(g.ColumnHeadersDefaultCellStyle) { BackColor = Back, ForeColor = Light, SelectionBackColor = Back, SelectionForeColor = Light, Padding = new(4, 5, 4, 5), WrapMode = DataGridViewTriState.False };
                g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize; break;
        }
        foreach (Control inner in c.Controls) Apply(inner);
    }
}
