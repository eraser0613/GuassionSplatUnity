#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using GaussianSplatting.Runtime;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class GaussianBundleBuildTools
{
    private const string GaussianAssetFolder = "Assets/GaussianAssets";
    private const string BuildDataFolder = "Builds/GaussianExample/data";
    private const string BuildExePath = "Builds/GaussianExample/GaussianExample.exe";

    [MenuItem("3DGS/Build Gaussian Bundles")]
    public static void BuildGaussianBundlesMenu()
    {
        BuildGaussianBundles();
    }

    [MenuItem("3DGS/Build Windows Player")]
    public static void BuildWindowsPlayerMenu()
    {
        BuildWindowsPlayer();
    }

    public static void BuildGaussianBundles()
    {
        string outputPath = Path.GetFullPath(BuildDataFolder);
        Directory.CreateDirectory(outputPath);

        string[] guids = AssetDatabase.FindAssets("t:GaussianSplatAsset", new[] { GaussianAssetFolder });
        var bundleBuilds = new List<AssetBundleBuild>();

        foreach (string guid in guids)
        {
            string assetPath = AssetDatabase.GUIDToAssetPath(guid);
            GaussianSplatAsset asset = AssetDatabase.LoadAssetAtPath<GaussianSplatAsset>(assetPath);
            if (asset == null)
                continue;

            string safeName = SanitizeBundleName(Path.GetFileNameWithoutExtension(assetPath));
            bundleBuilds.Add(new AssetBundleBuild
            {
                assetBundleName = safeName + ".bundle",
                assetNames = new[] { assetPath }
            });
        }

        if (bundleBuilds.Count == 0)
        {
            Debug.LogWarning($"[GaussianBundleBuildTools] No GaussianSplatAsset found in {GaussianAssetFolder}");
            return;
        }

        BuildPipeline.BuildAssetBundles(
            outputPath,
            bundleBuilds.ToArray(),
            BuildAssetBundleOptions.ChunkBasedCompression,
            EditorUserBuildSettings.activeBuildTarget);

        Debug.Log($"[GaussianBundleBuildTools] Built {bundleBuilds.Count} Gaussian bundles to {outputPath}");
    }

    public static BuildReport BuildWindowsPlayer()
    {
        string targetPath = Path.GetFullPath(BuildExePath);
        Directory.CreateDirectory(Path.GetDirectoryName(targetPath));

        string[] scenes = GetEnabledScenes();
        var options = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = targetPath,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        Debug.Log($"[GaussianBundleBuildTools] Build result: {report.summary.result}, output: {targetPath}");
        return report;
    }

    static string[] GetEnabledScenes()
    {
        var scenes = new List<string>();
        foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
        {
            if (scene.enabled)
                scenes.Add(scene.path);
        }

        return scenes.ToArray();
    }

    static string SanitizeBundleName(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return name.Replace(' ', '_').ToLowerInvariant();
    }
}
#endif
