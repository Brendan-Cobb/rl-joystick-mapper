using System.Runtime.InteropServices;

namespace RlRemapper;

/// <summary>
/// Sliders and dropdowns that ignore the scroll wheel. The wheel is handed to the
/// scrolling page around them instead, so scrolling the settings never changes a value.
/// </summary>
internal static class WheelForwarding
{
    const int WM_MOUSEWHEEL = 0x020A;
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    public static bool Forward(Control control, ref Message m)
    {
        if (m.Msg != WM_MOUSEWHEEL) return false;
        for (var parent = control.Parent; parent != null; parent = parent.Parent)
            if (parent is ScrollableControl { AutoScroll: true } && parent.IsHandleCreated)
            {
                SendMessage(parent.Handle, m.Msg, m.WParam, m.LParam);
                break;
            }
        return true;
    }
}

internal sealed class NoWheelTrackBar : TrackBar
{
    protected override void WndProc(ref Message m) { if (!WheelForwarding.Forward(this, ref m)) base.WndProc(ref m); }
}

internal sealed class NoWheelComboBox : ComboBox
{
    protected override void WndProc(ref Message m) { if (!WheelForwarding.Forward(this, ref m)) base.WndProc(ref m); }
}
