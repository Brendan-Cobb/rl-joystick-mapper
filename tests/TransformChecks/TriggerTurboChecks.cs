using RlRemapper;

internal static class TriggerTurboChecks
{
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    public static void Run()
    {
        // Defaults leave triggers exactly as before.
        for (int i = -100; i <= 100; i++) { double v = i / 100.0; Check(Transform.Trigger(v, 0, 1) == Transform.Trigger(v), $"Trigger default changed at {v}"); }
        // Pull is 0..1 of travel: axis -1 = released, +1 = fully pulled.
        double Pull(double p) => p * 2 - 1;
        Check(Transform.Trigger(Pull(.09), .1, .9) == 0, "Below start deadzone must be 0");
        Check(Transform.Trigger(Pull(.5), .1, .9) == 128, "Midpoint must be half");
        Check(Transform.Trigger(Pull(.91), .1, .9) == 255, "Past full-press point must be 255");
        int last = 0;
        for (int i = 0; i <= 1000; i++) { int t = Transform.Trigger(Pull(i / 1000.0), .1, .85); Check(t >= last, "Trigger must never go down as you pull"); last = t; }
        foreach (var (dz, max) in new[] { (.5, .5), (.6, .4), (-.1, 1.0), (0, 1.1) })
        {
            bool rejected = false; try { new Settings { RightTriggerDeadzone = dz, RightTriggerMaxZone = max }.Validate(); } catch (ArgumentException) { rejected = true; }
            Check(rejected, $"Trigger {dz}/{max} must be rejected");
        }
        foreach (int ms in new[] { 29, 501 })
        {
            bool rejected = false; try { new Settings { TurboTapMs = ms }.Validate(); } catch (ArgumentException) { rejected = true; }
            Check(rejected, $"Turbo {ms} ms must be rejected");
        }
        Check(new Settings().TurboButtons == TurboButtons.None, "Turbo must be off by default");

        // Turbo: 80 ms taps → 40 ms pressed, 40 ms released, starting pressed, at 1000 polls a second.
        var turbo = new TurboState();
        int presses = 0; bool wasDown = false;
        for (int ms = 0; ms < 1000; ms++)
        {
            ushort buttons = 0x1000 | 0x2000; byte lt = 0, rt = 200; // A (turbo) + B (no turbo) held, RT pulled
            turbo.Apply(ref buttons, ref lt, ref rt, TurboButtons.A | TurboButtons.RT, ms, 80);
            bool down = (buttons & 0x1000) != 0;
            Check(down == (ms % 80 < 40), $"A turbo wrong at {ms} ms");
            Check((rt == 200) == down, $"RT turbo wrong at {ms} ms");
            Check((buttons & 0x2000) != 0 && lt == 0, "Buttons without turbo must pass through");
            if (down && !wasDown) presses++; wasDown = down;
        }
        Check(presses == 13, $"Expected 13 taps in a second at 80 ms, got {presses}");
        // Releasing resets: the next press starts pressed immediately.
        ushort none = 0; byte z = 0, z2 = 0; turbo.Apply(ref none, ref z, ref z2, TurboButtons.A, 1000, 80);
        ushort again = 0x1000; turbo.Apply(ref again, ref z, ref z2, TurboButtons.A, 1061, 80);
        Check(again == 0x1000, "A fresh press must start pressed");
        Console.WriteLine("Trigger deadzone and turbo checks passed.");
    }
}
