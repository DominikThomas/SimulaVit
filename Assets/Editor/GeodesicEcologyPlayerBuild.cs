using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;

public static class GeodesicEcologyPlayerBuild
{
    public static void BuildWindows()
    {
        string destination = Environment.GetEnvironmentVariable("SIMULAVIT_ECOLOGY_PLAYER_BUILD");
        if (string.IsNullOrEmpty(destination) || !Path.IsPathFullyQualified(destination))
            throw new ArgumentException("Set SIMULAVIT_ECOLOGY_PLAYER_BUILD to the absolute build exe path.");
        if (File.Exists(destination)) throw new IOException("Build into a fresh output directory.");

        bool snapshot = Environment.GetEnvironmentVariable("SIMULAVIT_SNAPSHOT_BUILD") == "1";
        string product = PlayerSettings.productName;
        try
        {
            // Give Unity's OS-managed preferences a separate identity. Project paths are per-run.
            PlayerSettings.productName = snapshot ? "SimulaVit Snapshot" : "SimulaVit Ecology";
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/PlanetScene.unity" },
                locationPathName = destination,
                target = BuildTarget.StandaloneWindows64,
                extraScriptingDefines = new[] { snapshot ? "SIMULAVIT_SNAPSHOT_PLAYER" : "SIMULAVIT_ECOLOGY_PLAYER" },
                options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException($"Ecology Player build failed: {report.summary.result}");
        }
        finally
        {
            PlayerSettings.productName = product;
        }
    }
}
