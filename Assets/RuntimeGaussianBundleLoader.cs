using System.IO;
using GaussianSplatting.Runtime;
using UnityEngine;

public class RuntimeGaussianBundleLoader : MonoBehaviour
{
    public GaussianSplatRenderer splatRenderer;
    public string dataFolderName = "data";

    public string StatusMessage { get; private set; } = "请选择 .bundle 模型文件";
    public string LoadedBundlePath { get; private set; }

    private AssetBundle loadedBundle;
    private GaussianSplatAsset loadedAsset;

    void Start()
    {
        if (splatRenderer == null)
            splatRenderer = FindObjectOfType<GaussianSplatRenderer>();
    }

    public string DefaultDataFolderPath
    {
        get
        {
            string exeDir = Directory.GetParent(Application.dataPath)?.FullName;
            if (string.IsNullOrEmpty(exeDir))
                exeDir = Application.dataPath;
            return Path.Combine(exeDir, dataFolderName);
        }
    }

    public string OpenBundleFileDialog()
    {
        string initialDir = Directory.Exists(DefaultDataFolderPath)
            ? DefaultDataFolderPath
            : Directory.GetParent(Application.dataPath)?.FullName;

        return StandaloneFileDialog.OpenBundleFile(initialDir);
    }

    public bool LoadBundleFile(string filePath, out GaussianSplatAsset asset, out string message)
    {
        asset = null;

        if (string.IsNullOrWhiteSpace(filePath))
        {
            message = "未选择 bundle 文件";
            StatusMessage = message;
            return false;
        }

        if (!File.Exists(filePath))
        {
            message = $"文件不存在: {filePath}";
            StatusMessage = message;
            return false;
        }

        if (splatRenderer == null)
        {
            splatRenderer = FindObjectOfType<GaussianSplatRenderer>();
            if (splatRenderer == null)
            {
                message = "未找到 GaussianSplatRenderer";
                StatusMessage = message;
                return false;
            }
        }

        UnloadCurrentBundle();

        loadedBundle = AssetBundle.LoadFromFile(filePath);
        if (loadedBundle == null)
        {
            message = $"加载 bundle 失败: {filePath}";
            StatusMessage = message;
            return false;
        }

        string[] assetNames = loadedBundle.GetAllAssetNames();
        foreach (string assetName in assetNames)
        {
            loadedAsset = loadedBundle.LoadAsset<GaussianSplatAsset>(assetName);
            if (loadedAsset != null)
                break;
        }

        if (loadedAsset == null)
        {
            loadedBundle.Unload(true);
            loadedBundle = null;
            message = $"bundle 中没有 GaussianSplatAsset: {Path.GetFileName(filePath)}";
            StatusMessage = message;
            return false;
        }

        splatRenderer.m_Asset = loadedAsset;
        LoadedBundlePath = filePath;
        asset = loadedAsset;
        message = $"已加载模型: {Path.GetFileNameWithoutExtension(filePath)} ({loadedAsset.splatCount:N0} splats)";
        StatusMessage = message;
        return true;
    }

    public void UnloadCurrentBundle()
    {
        if (loadedBundle == null)
            return;

        loadedBundle.Unload(false);
        loadedBundle = null;
        loadedAsset = null;
        LoadedBundlePath = null;
    }

    void OnDestroy()
    {
        UnloadCurrentBundle();
    }
}
