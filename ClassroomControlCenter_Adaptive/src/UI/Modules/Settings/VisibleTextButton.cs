using System.Drawing;
using System.Windows.Forms;

namespace test1;

/// <summary>Кнопка сохранения с явной отрисовкой текста, независимой от визуальных стилей Windows.</summary>
internal sealed class VisibleTextButton : Button
{
    public VisibleTextButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        UseVisualStyleBackColor = false;
        Text = "Сохранить";
        ForeColor = Color.White;
        BackColor = Color.FromArgb(55, 125, 245);
        TextAlign = ContentAlignment.MiddleCenter;
        AutoSize = false;
        AutoEllipsis = false;
        UseMnemonic = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var bounds = ClientRectangle;
        if (bounds.Width <= 0 || bounds.Height <= 0) return;

        using (var brush = new SolidBrush(Enabled ? BackColor : SystemColors.ControlDark))
            e.Graphics.FillRectangle(brush, bounds);

        var textColor = Enabled ? ForeColor : SystemColors.ControlLightLight;
        TextRenderer.DrawText(
            e.Graphics, Text, Font, bounds, textColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

        if (Focused && ShowFocusCues)
        {
            var focus = Rectangle.Inflate(bounds, -4, -4);
            ControlPaint.DrawFocusRectangle(e.Graphics, focus, textColor, BackColor);
        }
    }
}
