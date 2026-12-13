using RlRemapper;
if (args.Length == 2 && args[0] == "--export-visualizer-cases")
{
    RadialChecks.ExportVisualizerCases(args[1]);
    return;
}
if (args.Length == 2 && args[0] == "--inspect-hide-paths")
{
    foreach (var path in ControllerDeviceTree.HidePaths(args[1])) Console.WriteLine(path);
    return;
}
static void Equal(double actual, double expected) { if (Math.Abs(actual - expected) > 0.000001) throw new Exception($"Expected {expected}, got {actual}"); }
var fresh = Settings.CreateDefault();
fresh.Validate();
if (fresh.MappingMode != StickMappingMode.Axial || !fresh.SquareStick) throw new Exception("Fresh installs must use Axial with Square output.");
Equal(fresh.InnerDeadzone, .05);
Equal(fresh.XSnapWidth, .15); Equal(fresh.YSnapWidth, .15);
Equal(fresh.CenterBlendWidth, .05);
Equal(fresh.XMaxZone, .95); Equal(fresh.YMaxZone, .95);
Equal(fresh.SnapAngleDeg, 14); Equal(fresh.AngularMaxZone, .9); Equal(fresh.DiagonalSnapDeg, 0);
if (fresh.RotationCorrection || fresh.ShapeCalibrated || fresh.TurboButtons != TurboButtons.None || fresh.TurboTapMs != 90 || !fresh.LinkSnapWidths) throw new Exception("Fresh-install personal settings wrong.");
Equal(fresh.XAntiDeadzone, 0); Equal(fresh.YAntiDeadzone, 0);
Equal(fresh.XMaxOutput, 1); Equal(fresh.YMaxOutput, 1);
Equal(fresh.SquareRoundness, 0);
var corner = Transform.ApplyStick(Math.Sqrt(.5), Math.Sqrt(.5), fresh);
if (corner.X < .98 || Math.Abs(corner.X - corner.Y) > 1e-9) throw new Exception($"Fresh full diagonal should reach the corner evenly, got {corner}");
var legacy = System.Text.Json.JsonSerializer.Deserialize<Settings>("{}")!;
if (legacy.MappingMode != StickMappingMode.Angular || !legacy.SquareStick) throw new Exception("Older saved profiles must retain legacy defaults.");
Equal(legacy.InnerDeadzone, .05); Equal(legacy.XMaxZone, 1);
var saved = fresh.Snapshot();
saved.XSnapWidth = .15;
var restored = saved.Snapshot();
Equal(restored.XSnapWidth, .15);
Equal(restored.CenterBlendWidth, .05);
Console.WriteLine("Fresh-install preset and saved-profile compatibility checks passed.");
var (x,y) = Transform.Apply(.02,.01,.05,0,8); Equal(x,0); Equal(y,0);
(x,y) = Transform.Apply(.99,.05,0,0,8); Equal(y,0); Equal(x,Math.Sqrt(.99*.99+.05*.05));
(x,y) = Transform.Apply(.3,.3,0,.75,8); Equal(x,.3); Equal(y,.3);
(x,y) = Transform.Apply(1,1,0,0,8); (x,y) = Transform.Square(x,y); Equal(x,Math.Sqrt(2)); Equal(y,Math.Sqrt(2));
(x,y) = Transform.Apply(-1,0,0,0,8); Equal(x,-1); Equal(y,0);
Equal(Transform.Stick(-1),-32767); Equal(Transform.Trigger(-1),0); Equal(Transform.Trigger(1),255);
var devices = HidHide.ParseGamingDevices("""[{"friendlyName":"Physical","devices":[{"present":true,"gamingDevice":true,"deviceInstancePath":"HID\\VID_1234&PID_5678"},{"present":false,"gamingDevice":true,"deviceInstancePath":"HID\\VID_9999"},{"present":true,"gamingDevice":true,"deviceInstancePath":"HID\\VID_045E&PID_028E"},{"present":true,"gamingDevice":false,"deviceInstancePath":"HID\\VID_1234&PID_5678&MI_01&Col01"}]}]""");
if (devices.Count != 1 || devices[0].Name != "Physical") throw new Exception("Device selection did not exclude absent and virtual controllers");
var hidePaths = ControllerDeviceTree.HidePaths("HID\\Gamepad", new[] {
    new ControllerDeviceTree.Node("USB\\GamepadChild", "HIDClass"),
    new ControllerDeviceTree.Node("USB\\GamepadMI00", "XnaComposite"),
    new ControllerDeviceTree.Node("USB\\CompositeWithKeyboard", "USB") });
if (!hidePaths.SequenceEqual(new[] { "HID\\Gamepad", "USB\\GamepadMI00" }))
    throw new Exception("XInput hiding must include its gamepad parent but exclude the outer USB composite.");
hidePaths = ControllerDeviceTree.HidePaths("HID\\DirectInput", new[] { new ControllerDeviceTree.Node("USB\\CompositeWithKeyboard", "USB") });
if (!hidePaths.SequenceEqual(new[] { "HID\\DirectInput" })) throw new Exception("Non-XInput hiding must remain limited to the selected interface.");
Console.WriteLine("Transform and HidHide device selection checks passed");
AxialChecks.Run();
RadialChecks.Run();

AngularChecks.Run();
RotationChecks.Run();
SetupChecks.Run();
SquareStrengthChecks.Run();
TriggerTurboChecks.Run();
DiagonalSnapChecks.Run();
SensitivityChecks.Run();
