// Preview <output folder, or none> [size, 1 is as large as the design] [only pictures whose name starts with this, or with one of several with commas in between, or all others with a - in front]
// Names that start with "g-" are those of the other design, the gallery. They are only drawn when asked for, and not together with others.
// Draws the window the way ImGui would in the game, with the looks saved in the plugin's settings and made-up belongings.
// Also reports texts that run into each other or over the edge of a button.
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
