// Preview <output folder> [width] [height] [scale]
// Draws the window the way ImGui would in the game, with the looks saved in the plugin's settings and made-up belongings.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

var lib = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>().First(a => a.Key == "DalamudLibPath").Value!;
AssemblyLoadContext.Default.Resolving += (context, name) =>
    Path.Combine(lib, name.Name + ".dll") is var file && File.Exists(file) ? context.LoadFromAssemblyPath(Path.GetFullPath(file)) : null;
Run(args);

// In a method of its own, so that nothing from Dalamud is needed before the resolver is there.
[MethodImpl(MethodImplOptions.NoInlining)]
static void Run(string[] args) => Preview.Draw(args);
