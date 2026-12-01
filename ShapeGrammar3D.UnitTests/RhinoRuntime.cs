using System.Reflection;

namespace ShapeGrammar3D.UnitTests;

/// <summary>Build-time path of the plug-in output folder (set in the .csproj).</summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class PluginOutputDirAttribute : Attribute
{
    public PluginOutputDirAttribute(string path) => Path = path;
    public string Path { get; }
}

/// <summary>
/// Lets the tests run in a plain test host (no Rhino window):
///  - ShapeGrammar3D.gha is loaded from the plug-in's own bin folder;
///  - RhinoCommon / Grasshopper are loaded from the local Rhino 8 install, because the
///    plug-in references them with ExcludeAssets="runtime";
///  - the Rhino System folder is put on PATH so RhinoCommon finds its native library.
/// Override the Rhino folder with the RHINO_SYSTEM_DIR environment variable.
/// MSTest's discovery step may print "Unable to load types ... RhinoCommon": it inspects the
/// test classes before this resolver is active. The tests are still found and run.
/// </summary>
[TestClass]
public static class RhinoRuntime
{
    public static readonly string SystemDir =
        Environment.GetEnvironmentVariable("RHINO_SYSTEM_DIR")
        ?? @"C:\Program Files\Rhino 8\System";

    [AssemblyInitialize]
    public static void Init(TestContext _) => StartRhino();

    /// <summary>
    /// Runs when the test assembly is loaded, i.e. before the test framework enumerates
    /// the test classes (whose signatures mention Rhino types).
    /// </summary>
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void InstallResolver()
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        if (!path.Contains(SystemDir, StringComparison.OrdinalIgnoreCase))
            Environment.SetEnvironmentVariable("PATH", SystemDir + ";" + path);

        string pluginDir = typeof(RhinoRuntime).Assembly
            .GetCustomAttribute<PluginOutputDirAttribute>()?.Path ?? string.Empty;

        AppDomain.CurrentDomain.AssemblyResolve += (_, args) =>
        {
            string simpleName = new AssemblyName(args.Name).Name ?? string.Empty;
            if (simpleName == "ShapeGrammar3D")
            {
                string gha = Path.Combine(pluginDir, "ShapeGrammar3D.gha");
                return File.Exists(gha) ? Assembly.LoadFrom(gha) : null;
            }

            string[] dirs =
            {
                SystemDir,
                Path.GetFullPath(Path.Combine(SystemDir, @"..\Plug-ins\Grasshopper")),
            };
            foreach (var dir in dirs)
            {
                string candidate = Path.Combine(dir, simpleName + ".dll");
                if (File.Exists(candidate)) return Assembly.LoadFrom(candidate);
            }
            return null;
        };
    }

    private static IDisposable? _core;

    // Kept in its own method so RhinoCommon is resolved only after the handler above exists.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void StartRhino()
    {
        // Native geometry (curves, meshes, Breps) needs a running RhinoCore.
        _core = new Rhino.Runtime.InProcess.RhinoCore(
            new[] { "/NOSPLASH" }, Rhino.Runtime.InProcess.WindowStyle.NoWindow);
    }

    [AssemblyCleanup]
    public static void Cleanup()
    {
        _core?.Dispose();
        _core = null;
    }
}
