using System.ComponentModel;
using System.Drawing.Design;
using System.Windows.Forms.Design;

namespace RlRemapper;

/// <summary>Outputs that can be given turbo. Button values match the Xbox report bits; triggers use bits 16 and 17.</summary>
[Flags]
public enum TurboButtons
{
    None = 0,
    A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000,
    LB = 0x0100, RB = 0x0200, LT = 1 << 16, RT = 1 << 17,
    L3 = 0x0040, R3 = 0x0080, Back = 0x0020, Start = 0x0010,
    DpadUp = 0x0001, DpadDown = 0x0002, DpadLeft = 0x0004, DpadRight = 0x0008,
}

/// <summary>
/// Turbo: while a chosen output is held it is pressed and released over and over, starting
/// pressed the moment you press it. Runs in the input loop: a few comparisons per poll, and
/// nothing at all when no button has turbo.
/// </summary>
public sealed class TurboState
{
    readonly long[] heldSince = Enumerable.Repeat(-1L, 18).ToArray();

    /// <param name="now">Current time in ticks.</param>
    /// <param name="tapTicks">One full tap (press + release) in ticks; half pressed, half released.</param>
    public void Apply(ref ushort buttons, ref byte leftTrigger, ref byte rightTrigger, TurboButtons turbo, long now, long tapTicks)
    {
        if (turbo == TurboButtons.None) return;
        long half = Math.Max(1, tapTicks / 2);
        for (int bit = 0; bit < 18; bit++)
        {
            if (((int)turbo & (1 << bit)) == 0) continue;
            bool held = bit switch { 16 => leftTrigger > 0, 17 => rightTrigger > 0, _ => (buttons & (1 << bit)) != 0 };
            if (!held) { heldSince[bit] = -1; continue; }
            if (heldSince[bit] < 0) heldSince[bit] = now;
            if ((now - heldSince[bit]) / half % 2 == 0) continue; // pressed half
            if (bit == 16) leftTrigger = 0;
            else if (bit == 17) rightTrigger = 0;
            else buttons &= (ushort)~(1 << bit);
        }
    }
}

/// <summary>Drop-down of checkboxes for choosing turbo buttons on the Advanced page.</summary>
public sealed class TurboButtonsEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.DropDown;
    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
    {
        if (provider.GetService(typeof(IWindowsFormsEditorService)) is not IWindowsFormsEditorService service) return value;
        var current = value is TurboButtons t ? t : TurboButtons.None;
        using var list = new CheckedListBox { CheckOnClick = true, BorderStyle = BorderStyle.None, Height = 16 * 17 };
        var options = Enum.GetValues<TurboButtons>().Where(v => v != TurboButtons.None).ToArray();
        foreach (var option in options) list.Items.Add(option, current.HasFlag(option));
        service.DropDownControl(list);
        var result = TurboButtons.None;
        foreach (TurboButtons option in list.CheckedItems) result |= option;
        return result;
    }
}
