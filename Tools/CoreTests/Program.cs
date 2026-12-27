// dotnet run: core tests. dotnet run -- audio <folder>: render and measure the sound engine.
if (args.Length > 1 && args[0] == "audio") { AudioRender.Run(args[1]); return 0; }
// dotnet run -- lategame <save folder>: turns an existing save into one that is ready to bounce, for playing the app by hand.
if (args.Length > 1 && args[0] == "lategame")
{
    var store = new Overwound.Core.SaveStore(args[1], 8); var f = store.Load(); if (f == null) { System.Console.WriteLine("no save there"); return 1; }
    var g = f.State; for (int i = 0; i < 6; i++) { g.Rings[i].Level = 48 - i * 3; g.Rings[i].Echoes = i < 2 ? 2 : 1; }
    g.Pulses = 2.8e7; g.RunPulses = g.LifetimePulses = 4.2e8; g.RunSeconds = 4000; g.BpmSteps = 6; g.Preservation = 2; g.WearBeats = 520; g.FirstTapUsed = true;
    return store.Write(f) ? 0 : 1;
}
return new NUnitLite.AutoRun(System.Reflection.Assembly.GetExecutingAssembly()).Execute(args);
