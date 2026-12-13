using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RlRemapper;

/// <summary>
/// Left-stick values for the on-screen preview. The remapping thread records every
/// poll into a fixed ring (four number writes and one counter write, no locks, no
/// allocation), so the window can draw every input the game received, not just one
/// per screen refresh. A torn read can only affect one drawn point.
/// </summary>
internal static class LiveStick
{
    public const int Capacity = 4096; // ~4 s at 1000 Hz; must be a power of two
    static readonly double[] rawX = new double[Capacity], rawY = new double[Capacity], outX = new double[Capacity], outY = new double[Capacity];
    static long count, stamp;
    public static void Publish(double rx, double ry, double ox, double oy)
    {
        long n = count;
        int i = (int)(n & (Capacity - 1));
        rawX[i] = rx; rawY[i] = ry; outX[i] = ox; outY[i] = oy;
        Volatile.Write(ref count, n + 1);
        stamp = Environment.TickCount64;
    }
    public static void Clear() => Volatile.Write(ref stamp, 0);
    /// <summary>Total inputs recorded so far.</summary>
    public static long Count => Volatile.Read(ref count);
    /// <summary>Null when the remapper is not running or has not polled recently.</summary>
    public static (double RawX, double RawY, double OutX, double OutY)? Read()
    {
        long at = Volatile.Read(ref stamp), n = Count;
        if (at == 0 || n == 0 || Environment.TickCount64 - at > 500) return null;
        int i = (int)((n - 1) & (Capacity - 1));
        return (rawX[i], rawY[i], outX[i], outY[i]);
    }
    /// <summary>Appends every game-output point recorded after <paramref name="since"/> and returns the new position.</summary>
    public static long ReadOutputs(long since, List<PointF> into)
    {
        long n = Count;
        for (long k = Math.Max(since, n - Capacity + 64); k < n; k++)
        {
            int i = (int)(k & (Capacity - 1));
            into.Add(new PointF((float)outX[i], (float)outY[i]));
        }
        return n;
    }
}

internal sealed class Runner
{
    readonly Func<Settings> settings;
    readonly Action<string> status;
    readonly bool waitForPhysical;
    readonly VirtualController output;
    public Runner(Func<Settings> settings, Action<string> status, VirtualController output, bool waitForPhysical = false) { this.output = output; this.settings = settings; this.status = status; this.waitForPhysical = waitForPhysical; }
    public void Run(CancellationToken token)
    {
        IntPtr js = IntPtr.Zero;
        bool sdl = false;
        try
        {
            // SDL XInput backend remains accessible to a HidHide-whitelisted process.
            Environment.SetEnvironmentVariable("SDL_JOYSTICK_RAWINPUT", "0");
            Environment.SetEnvironmentVariable("SDL_GAMECONTROLLER_IGNORE_DEVICES", null);
            if (Sdl.SDL_Init(Sdl.Joystick) != 0) throw new InvalidOperationException("SDL joystick initialization failed.");
            sdl = true;
            var cfg = settings(); cfg.Validate();
            // In Player 1 preparation mode the physical pad is unplugged. Allocate
            // the virtual target first so it can claim the first free XInput slot.
            output.EnsureConnected();
            js = Sdl.OpenPhysical(cfg.ControllerIndex);
            if (waitForPhysical)
            {
                uint slot = output.Slot;
                if (slot != 0) throw new InvalidOperationException($"Virtual controller received slot {slot + 1}, not Player 1. Another controller is reserving the first slot; disconnect it and try again.");
                status("Player 1 virtual controller ready; reconnect the physical controller");
                while (js == IntPtr.Zero && !token.IsCancellationRequested)
                {
                    token.WaitHandle.WaitOne(250);
                    Sdl.SDL_JoystickUpdate(); js = Sdl.OpenPhysical(cfg.ControllerIndex);
                }
                if (token.IsCancellationRequested) return;
                HidHide.ConfigureReconnected(settings().DevicePath);
            }
            if (js == IntPtr.Zero) throw new InvalidOperationException("No physical controller found. Check HidHide whitelist and controller index.");
            string name = Marshal.PtrToStringUTF8(Sdl.SDL_JoystickName(js)) ?? "controller";
            // Record exact SDL GUID for reconnect; never attach to our own ViGEm device.
            string guid = "";
            for (int i = 0, n = 0; i < Sdl.SDL_NumJoysticks(); i++)
                if (!Sdl.Virtual(Sdl.Guid(i)) && n++ == cfg.ControllerIndex) { guid = Sdl.Guid(i); break; }
            status($"Running: {name}");
            using var wait = new PrecisionWait();
            var clock = Stopwatch.StartNew();
            long next = clock.ElapsedTicks;
            Settings? parsed = null;
            (int Index, ushort Mask)[] buttons = [];
            double[]? outerProfile = null;
            var turbo = new TurboState();
            // Only send when something changed (the virtual controller keeps its state), plus a
            // refresh every half second just in case. Saves up to ~1000 driver calls a second.
            XusbReport last = default; long lastSent = long.MinValue / 2; long refresh = Stopwatch.Frequency / 2;
            while (!token.IsCancellationRequested)
            {
                cfg = settings(); // immutable snapshot published by GUI; no disk I/O per frame
                if (!ReferenceEquals(cfg, parsed)) { buttons = cfg.ParseButtons(); outerProfile = cfg.ParseOuterProfile(); parsed = cfg; }
                Sdl.SDL_JoystickUpdate();
                if (Sdl.SDL_JoystickGetAttached(js) == 0)
                {
                    output.Neutralize(); last = default; lastSent = long.MinValue / 2;
                    Sdl.SDL_JoystickClose(js); js = IntPtr.Zero;
                    status("Disconnected; waiting for controller");
                    while (!token.IsCancellationRequested && js == IntPtr.Zero)
                    {
                        Sdl.SDL_JoystickUpdate(); js = Sdl.OpenPhysical(0, guid);
                        if (js == IntPtr.Zero) token.WaitHandle.WaitOne(250);
                    }
                    next = clock.ElapsedTicks;
                    if (js != IntPtr.Zero) status("Reconnected");
                    continue;
                }
                double rawX = Sdl.Axis(js, cfg.StickXAxis), rawY = Sdl.Axis(js, cfg.StickYAxis);
                var (cx, cy) = Transform.CorrectStick(rawX, rawY, cfg, outerProfile);
                var (x, y) = Transform.ApplyStick(cx, cy, cfg);
                if (cfg.DiagonalSnapDeg > 0) (x, y) = Transform.SnapDiagonals(x, y, cfg.DiagonalSnapDeg, cfg.SquareOutputStrength);
                (x, y) = Transform.Sensitivity(x, y, cfg.Sensitivity);
                LiveStick.Publish(rawX, rawY, x, y);
                double rx = Sdl.Axis(js, cfg.RightStickXAxis), ry = Sdl.Axis(js, cfg.RightStickYAxis);
                if (Math.Sqrt(rx * rx + ry * ry) < cfg.InnerDeadzone) rx = ry = 0;
                var report = new XusbReport {
                    LeftX = Transform.Stick(x), LeftY = Transform.Stick(-y), RightX = Transform.Stick(rx), RightY = Transform.Stick(-ry),
                    LeftTrigger = cfg.LeftTriggerAxis < Sdl.SDL_JoystickNumAxes(js) ? Transform.Trigger(Sdl.Axis(js, cfg.LeftTriggerAxis), cfg.LeftTriggerDeadzone, cfg.LeftTriggerMaxZone) : (byte)0,
                    RightTrigger = cfg.RightTriggerAxis < Sdl.SDL_JoystickNumAxes(js) ? Transform.Trigger(Sdl.Axis(js, cfg.RightTriggerAxis), cfg.RightTriggerDeadzone, cfg.RightTriggerMaxZone) : (byte)0
                };
                int count = Sdl.SDL_JoystickNumButtons(js);
                foreach (var (index, mask) in buttons) if (index < count && Sdl.SDL_JoystickGetButton(js, index) != 0) report.Buttons |= mask;
                if (Sdl.SDL_JoystickNumHats(js) > 0)
                {
                    byte hat = Sdl.SDL_JoystickGetHat(js, 0);
                    if ((hat & 1) != 0) report.Buttons |= 1;
                    if ((hat & 4) != 0) report.Buttons |= 2;
                    if ((hat & 8) != 0) report.Buttons |= 4;
                    if ((hat & 2) != 0) report.Buttons |= 8;
                }
                turbo.Apply(ref report.Buttons, ref report.LeftTrigger, ref report.RightTrigger, cfg.TurboButtons, clock.ElapsedTicks, Stopwatch.Frequency * cfg.TurboTapMs / 1000);
                long now = clock.ElapsedTicks;
                if (report.Buttons != last.Buttons || report.LeftTrigger != last.LeftTrigger || report.RightTrigger != last.RightTrigger
                    || report.LeftX != last.LeftX || report.LeftY != last.LeftY || report.RightX != last.RightX || report.RightY != last.RightY
                    || now - lastSent >= refresh)
                { output.Send(report); last = report; lastSent = now; }
                long period = Stopwatch.Frequency / cfg.PollRateHz;
                next += period;
                long remaining = next - clock.ElapsedTicks;
                if (remaining > Stopwatch.Frequency / 500) token.WaitHandle.WaitOne((int)(remaining * 1000 / Stopwatch.Frequency) - 1);
                if (cfg.LowCpuMode) wait.Until(clock, next, token);
                else while (clock.ElapsedTicks < next && !token.IsCancellationRequested) Thread.SpinWait(32); // most precise
                if (clock.ElapsedTicks - next > period) next = clock.ElapsedTicks; // no catch-up burst
            }
        }
        finally
        {
            LiveStick.Clear();
            if (js != IntPtr.Zero) Sdl.SDL_JoystickClose(js);
            if (sdl) Sdl.SDL_Quit();
            output.Neutralize();
        }
    }
}
