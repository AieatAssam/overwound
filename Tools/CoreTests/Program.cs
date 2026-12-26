// dotnet run: core tests. dotnet run -- audio <folder>: render and measure the sound engine.
if (args.Length > 1 && args[0] == "audio") { AudioRender.Run(args[1]); return 0; }
return new NUnitLite.AutoRun(System.Reflection.Assembly.GetExecutingAssembly()).Execute(args);
