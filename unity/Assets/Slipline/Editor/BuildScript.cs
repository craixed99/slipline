using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Slipline.EditorTools
{
    /// <summary>
    /// Command-line builds for CI (GameCI unity-builder calls these through -executeMethod).
    ///   WebGL: playable preview in iPhone Safari, deployed to GitHub Pages.
    ///   iOS:   Xcode project for a signed TestFlight build on a macOS runner.
    /// The output folder comes from -customBuildPath when given (GameCI passes it).
    /// </summary>
    public static class BuildScript
    {
        public static void BuildWebGL() => Build(BuildTarget.WebGL, "Builds/WebGL");
        public static void BuildIOS() => Build(BuildTarget.iOS, "Builds/iOS");

        static void Build(BuildTarget target, string defaultPath)
        {
            ProjectSetup.Run();
            if (target == BuildTarget.WebGL) CompileWebCodeFor(Arg("-webCode") ?? "RuntimeSpeed");
            string path = Arg("-customBuildPath") ?? defaultPath;
            var options = new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = path,
                target = target,
                options = Arg("-developmentBuild") != null ? BuildOptions.Development : BuildOptions.None,
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            var s = report.summary;
            Debug.Log($"Slipline build {target}: {s.result}, {s.totalSize / (1024 * 1024)} MB, {s.totalErrors} errors, {s.totalTime}");
            if (Application.isBatchMode) EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
        }

        /// <summary>
        /// Unless told otherwise, Unity compiles the web version so that building is quick, not the game. The setting belongs
        /// to the web module, which an editor for iOS builds need not have; that is why it is looked up by name.
        /// </summary>
        /// <param name="aim">BuildTimes, RuntimeSpeed or DiskSize; the last two also with LTO at the end</param>
        static void CompileWebCodeFor(string aim)
        {
            const string Settings = "UnityEditor.WebGL.UserBuildSettings";
            var type = Type.GetType(Settings + ", UnityEditor.WebGL.Extensions")
                       ?? AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(Settings)).FirstOrDefault(t => t != null);
            var setting = type?.GetProperty("codeOptimization");
            if (setting == null) throw new InvalidOperationException("Slipline: this Unity has no " + Settings + ".codeOptimization.");
            object before = setting.GetValue(null);
            setting.SetValue(null, Enum.Parse(setting.PropertyType, aim));
            Debug.Log($"Slipline: web code is compiled for {setting.GetValue(null)} (was {before}), unused code removed: {PlayerSettings.GetManagedStrippingLevel(NamedBuildTarget.WebGL)}");
        }

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            if (i < 0) return null;
            return i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1] : "";
        }
    }
}
