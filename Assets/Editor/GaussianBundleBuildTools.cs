#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using GaussianSplatting.Runtime;
using UnityEditor;
using UnityEngine;

public static class GaussianBundleBuildTools
{
    private const string GaussianAssetFolder = "Assets/GaussianAssets";
    private const string BuildDataFolder = "Builds/GaussianExample/data";

    [MenuItem("3DGS/Build Gaussian Bundles")]
    public static void BuildGaussianBundlesMenu()
    {
        BuildGaussianBundles();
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

    static string SanitizeBundleName(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return name.Replace(' ', '_').ToLowerInvariant();
    }
}
#endif
