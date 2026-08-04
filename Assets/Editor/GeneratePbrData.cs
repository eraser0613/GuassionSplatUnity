using System.IO;
using Unity.Collections;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using GaussianSplatting.Runtime;

/// <summary>
/// One-click tool: generate uniform PBR data (normal/albedo/roughness/metallic) for an existing 3DGS asset.
/// Select Window > Generate PBR Data for lcccut_lod2 to create synthetic PBR data.
/// </summary>
public class GeneratePbrData : EditorWindow
{
    [MenuItem("Window/Generate PBR Data for lcccut_lod2")]
    public static void Generate()
    {
        string assetPath = "Assets/GaussianAssets/lcccut_lod2.asset";
        GaussianSplatAsset asset = AssetDatabase.LoadAssetAtPath<GaussianSplatAsset>(assetPath);
        if (asset == null)
        {
            Debug.LogError("Asset not found: " + assetPath);
            return;
        }

        int splatCount = asset.splatCount;
        string dir = Path.GetDirectoryName(assetPath).Replace("\\", "/");
        GaussianSplatAsset.VectorFormat posFmt = asset.posFormat; // Norm11 = 4 bytes per splat

        // --- Normal data: all pointing up (0, 1, 0), encoded in the same format as position ---
        EditorUtility.DisplayProgressBar("Generate PBR Data", "Creating normal data...", 0.0f);
        string normalPath = dir + "/lcccut_lod2_nor.bytes";
        {
            int stride = GaussianSplatAsset.GetVectorSize(posFmt);
            byte[] normalData = new byte[splatCount * stride];
            float3 normal = new float3(0.5f, 1.0f, 0.5f); // (0,1,0) remapped to [0,1]
            uint encoded = EncodeFloat3ToNorm11(normal);
            for (int i = 0; i < splatCount; i++)
            {
                normalData[i * stride + 0] = (byte)(encoded & 0xFF);
                normalData[i * stride + 1] = (byte)((encoded >> 8) & 0xFF);
                normalData[i * stride + 2] = (byte)((encoded >> 16) & 0xFF);
                normalData[i * stride + 3] = (byte)((encoded >> 24) & 0xFF);
            }
            File.WriteAllBytes(normalPath, normalData);
        }

        // --- Albedo data: uniform gray (0.5, 0.5, 0.5), R16G16B16A16_SFloat = 8 bytes/pixel, Morton-swizzled ---
        EditorUtility.DisplayProgressBar("Generate PBR Data", "Creating albedo data...", 0.3f);
        string albedoPath = dir + "/lcccut_lod2_alb.bytes";
        {
            var (texW, texH) = GaussianSplatAsset.CalcTextureSize(splatCount);
            // R16G16B16A16_SFloat = 8 bytes per pixel
            byte[] albedoData = new byte[texW * texH * 8];
            float4 albedo = new float4(0.5f, 0.5f, 0.5f, 1.0f);
            for (int i = 0; i < splatCount; i++)
            {
                int texIdx = SplatIndexToTextureIndex(i);
                WriteFloat4Half(albedoData, texIdx * 8, albedo);
            }
            File.WriteAllBytes(albedoPath, albedoData);
        }

        // --- Material data: roughness=0.5, metallic=0.0, R16G16_SFloat = 4 bytes/pixel, Morton-swizzled ---
        EditorUtility.DisplayProgressBar("Generate PBR Data", "Creating material data...", 0.6f);
        string materialPath = dir + "/lcccut_lod2_mat.bytes";
        {
            var (texW, texH) = GaussianSplatAsset.CalcTextureSize(splatCount);
            // R16G16_SFloat = 4 bytes per pixel
            byte[] materialData = new byte[texW * texH * 4];
            for (int i = 0; i < splatCount; i++)
            {
                int texIdx = SplatIndexToTextureIndex(i);
                ushort r = FloatToHalf(0.5f);
                ushort m = FloatToHalf(0.0f);
                materialData[texIdx * 4 + 0] = (byte)(r & 0xFF);
                materialData[texIdx * 4 + 1] = (byte)(r >> 8);
                materialData[texIdx * 4 + 2] = (byte)(m & 0xFF);
                materialData[texIdx * 4 + 3] = (byte)(m >> 8);
            }
            File.WriteAllBytes(materialPath, materialData);
        }

        EditorUtility.DisplayProgressBar("Generate PBR Data", "Importing assets...", 0.9f);
        AssetDatabase.Refresh();
        System.Threading.Thread.Sleep(500); // Wait for AssetDatabase to refresh

        // Import as TextAsset .bytes
        AssetDatabase.ImportAsset(normalPath, ImportAssetOptions.ForceUpdate);
        AssetDatabase.ImportAsset(albedoPath, ImportAssetOptions.ForceUpdate);
        AssetDatabase.ImportAsset(materialPath, ImportAssetOptions.ForceUpdate);

        TextAsset normalAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(normalPath);
        TextAsset albedoAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(albedoPath);
        TextAsset materialAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(materialPath);

        if (normalAsset == null || albedoAsset == null || materialAsset == null)
        {
            EditorUtility.ClearProgressBar();
            Debug.LogError("Failed to import PBR data assets. Try again after AssetDatabase refresh completes.");
            return;
        }

        // Update the asset with PBR data references via SerializedObject
        SerializedObject so = new SerializedObject(asset);
        so.FindProperty("m_NormalData").objectReferenceValue = normalAsset;
        so.FindProperty("m_AlbedoData").objectReferenceValue = albedoAsset;
        so.FindProperty("m_MaterialData").objectReferenceValue = materialAsset;
        so.ApplyModifiedProperties();
        EditorUtility.SetDirty(asset);
        AssetDatabase.SaveAssets();

        EditorUtility.ClearProgressBar();
        Debug.Log($"[GeneratePbrData] Done! Created:\n  {normalPath}\n  {albedoPath}\n  {materialPath}\n  Asset now has hasPbrData={asset.hasPbrData}");
    }

    // Same as GaussianSplatAssetCreator.EncodeFloat3ToNorm11
    static uint EncodeFloat3ToNorm11(float3 v)
    {
        return (uint)(v.x * 2047.5f) | ((uint)(v.y * 1023.5f) << 11) | ((uint)(v.z * 2047.5f) << 21);
    }

    // Same as GaussianSplatAssetCreator.SplatIndexToTextureIndex
    static int SplatIndexToTextureIndex(int idx)
    {
        uint i = (uint)idx;
        uint2 xy = DecodeMorton2D_16x16(i);
        uint width = GaussianSplatAsset.kTextureWidth / 16u;
        i >>= 8;
        uint x = (i % width) * 16u + xy.x;
        uint y = (i / width) * 16u + xy.y;
        return (int)(y * GaussianSplatAsset.kTextureWidth + x);
    }

    // Same as GaussianUtils.DecodeMorton2D_16x16
    static uint2 DecodeMorton2D_16x16(uint t)
    {
        t = (t & 0xFF) | ((t & 0xFE) << 7);
        t &= 0x5555;
        t = (t ^ (t >> 1)) & 0x3333;
        t = (t ^ (t >> 2)) & 0x0f0f;
        return new uint2(t & 0xF, t >> 8);
    }

    // Write float4 as R16G16B16A16_SFloat (4 x half = 8 bytes)
    static void WriteFloat4Half(byte[] data, int offset, float4 v)
    {
        ushort rh = FloatToHalf(v.x);
        ushort gh = FloatToHalf(v.y);
        ushort bh = FloatToHalf(v.z);
        ushort ah = FloatToHalf(v.w);
        data[offset + 0] = (byte)(rh & 0xFF);
        data[offset + 1] = (byte)(rh >> 8);
        data[offset + 2] = (byte)(gh & 0xFF);
        data[offset + 3] = (byte)(gh >> 8);
        data[offset + 4] = (byte)(bh & 0xFF);
        data[offset + 5] = (byte)(bh >> 8);
        data[offset + 6] = (byte)(ah & 0xFF);
        data[offset + 7] = (byte)(ah >> 8);
    }

    // C# half-precision float conversion (matches IEEE 754 binary16)
    static ushort FloatToHalf(float f)
    {
        uint bits = System.BitConverter.ToUInt32(System.BitConverter.GetBytes(f), 0);
        uint sign = (bits >> 16) & 0x8000;
        int exp = (int)((bits >> 23) & 0xFF) - 127 + 15;
        uint mant = (bits >> 13) & 0x3FF;

        if (exp <= 0)
        {
            if (exp < -10) return (ushort)sign;
            mant = (mant | 0x400) >> (1 - exp);
            return (ushort)(sign | mant);
        }
        if (exp >= 31)
            return (ushort)(sign | 0x7C00);
        return (ushort)(sign | ((uint)exp << 10) | mant);
    }
}
