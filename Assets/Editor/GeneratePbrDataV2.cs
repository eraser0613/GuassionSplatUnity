using System.IO;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using GaussianSplatting.Runtime;

/// <summary>
/// Generates PBR data for lcccut_lod2.
/// Normals extracted from 3DGS rotation+scale (shortest ellipsoid axis).
/// Albedo from the Morton-swizzled color texture (SH DC).
/// </summary>
public class GeneratePbrDataV2 : EditorWindow
{
    [MenuItem("Window/Generate PBR Data v2 for lcccut_lod2")]
    public static void Generate()
    {
        string assetPath = "Assets/GaussianAssets/lcccut_lod2.asset";
        GaussianSplatAsset asset = AssetDatabase.LoadAssetAtPath<GaussianSplatAsset>(assetPath);
        if (asset == null) { Debug.LogError("Asset not found: " + assetPath); return; }

        int N = asset.splatCount;
        string dir = Path.GetDirectoryName(assetPath).Replace("\\", "/");

        EditorUtility.DisplayProgressBar("Generate PBR Data v2", "Loading raw data...", 0.0f);
        byte[] otherBytes = asset.otherData.bytes;
        byte[] colorBytes = asset.colorData.bytes;

        int posStride = GaussianSplatAsset.GetVectorSize(asset.posFormat);
        int scaleStride = GaussianSplatAsset.GetVectorSize(asset.scaleFormat);
        int otherStride = 4 + scaleStride; // packed quat(4) + scale(variable)

        var (texW, texH) = GaussianSplatAsset.CalcTextureSize(N);
        int colorPixelSize = GaussianSplatAsset.GetColorSize(asset.colorFormat);
        // color format: 2 = Norm8x4 → 4 bytes RGBA UNorm

        // ========== Normal Data ==========
        EditorUtility.DisplayProgressBar("Generate PBR Data v2", "Computing normals from splat geometry...", 0.1f);
        string normalPath = dir + "/lcccut_lod2_nor_v2.bytes";
        byte[] normalData = new byte[N * posStride];

        for (int i = 0; i < N; i++)
        {
            // Decode packed quaternion (4 bytes, 10.10.10.2 format)
            uint rotEnc = System.BitConverter.ToUInt32(otherBytes, i * otherStride);
            float qx = (rotEnc & 1023) / 1023.0f;
            float qy = ((rotEnc >> 10) & 1023) / 1023.0f;
            float qz = ((rotEnc >> 20) & 1023) / 1023.0f;
            float wIdx = ((rotEnc >> 30) & 3) / 3.0f;
            int bigIdx = (int)(wIdx * 3.0f + 0.5f);

            // Unpack 3 smallest components from [0,1] to [-1/sqrt2, 1/sqrt2]
            float3 three = (new float3(qx, qy, qz) - 0.5f) * 2.0f / 1.41421356f;
            float missing = math.sqrt(math.max(1.0f - math.dot(three, three), 0.0f));

            float4 q = bigIdx switch
            {
                0 => new float4(missing, three.x, three.y, three.z),
                1 => new float4(three.x, missing, three.y, three.z),
                2 => new float4(three.x, three.y, missing, three.z),
                _ => new float4(three.x, three.y, three.z, missing)
            };
            quaternion quat = math.normalize(new quaternion(q.x, q.y, q.z, q.w));

            // Decode scale (Norm11 format from other data bytes 4-7)
            uint sclEnc = System.BitConverter.ToUInt32(otherBytes, i * otherStride + 4);
            float3 scl = new float3(
                (sclEnc & 2047) / 2047.0f,
                ((sclEnc >> 11) & 1023) / 1023.0f,
                ((sclEnc >> 21) & 2047) / 2047.0f);

            // Normal is the axis with smallest scale
            float3x3 rotMat = new float3x3(quat);
            float3 ax0 = rotMat.c0;
            float3 ax1 = rotMat.c1;
            float3 ax2 = rotMat.c2;
            float l0 = scl.x, l1 = scl.y, l2 = scl.z;

            float3 normal;
            if (l0 < l1 && l0 < l2)
                normal = ax0;
            else if (l1 < l0 && l1 < l2)
                normal = ax1;
            else
                normal = ax2;

            // Ensure normal points in a consistent direction (upward bias)
            if (normal.y < 0) normal = -normal;

            // Remap [-1,1] to [0,1] and encode Norm11
            normal = math.saturate(normal * 0.5f + 0.5f);
            uint normEnc = (uint)(normal.x * 2047.5f) | ((uint)(normal.y * 1023.5f) << 11) | ((uint)(normal.z * 2047.5f) << 21);
            normalData[i * posStride + 0] = (byte)(normEnc & 0xFF);
            normalData[i * posStride + 1] = (byte)((normEnc >> 8) & 0xFF);
            normalData[i * posStride + 2] = (byte)((normEnc >> 16) & 0xFF);
            normalData[i * posStride + 3] = (byte)((normEnc >> 24) & 0xFF);

            if (i % 500000 == 0 && i > 0)
                EditorUtility.DisplayProgressBar("Generate PBR Data v2", $"Normals... ({i}/{N})", 0.1f + 0.3f * i / N);
        }
        File.WriteAllBytes(normalPath, normalData);

        // ========== Albedo Data (from color texture) ==========
        EditorUtility.DisplayProgressBar("Generate PBR Data v2", "Extracting albedo from color texture...", 0.6f);
        string albedoPath = dir + "/lcccut_lod2_alb_v2.bytes";
        byte[] albedoData = new byte[texW * texH * 8]; // R16G16B16A16_SFloat

        for (int i = 0; i < N; i++)
        {
            int texIdx = SplatIndexToTextureIndex(i);
            int colOff = texIdx * colorPixelSize;

            // Read color (RGBA8 UNorm = 4 bytes)
            float r = colorBytes[colOff] / 255.0f;
            float g = colorBytes[colOff + 1] / 255.0f;
            float b = colorBytes[colOff + 2] / 255.0f;
            float a = colorBytes[colOff + 3] / 255.0f;

            // Inverse of the opacity gamma applied during import (InvSquareCentered01)
            // a = InvSquareCentered01(raw) → we want raw = SquareCentered01(a)
            // But for albedo we just use the color rgb directly
            float3 albedo = new float3(r, g, b);

            // Write as R16G16B16A16 half float
            int off = texIdx * 8;
            ushort rh = FloatToHalf(albedo.x);
            ushort gh = FloatToHalf(albedo.y);
            ushort bh = FloatToHalf(albedo.z);
            ushort ah = FloatToHalf(1.0f);
            albedoData[off + 0] = (byte)(rh & 0xFF); albedoData[off + 1] = (byte)(rh >> 8);
            albedoData[off + 2] = (byte)(gh & 0xFF); albedoData[off + 3] = (byte)(gh >> 8);
            albedoData[off + 4] = (byte)(bh & 0xFF); albedoData[off + 5] = (byte)(bh >> 8);
            albedoData[off + 6] = (byte)(ah & 0xFF); albedoData[off + 7] = (byte)(ah >> 8);

            if (i % 500000 == 0 && i > 0)
                EditorUtility.DisplayProgressBar("Generate PBR Data v2", $"Albedo... ({i}/{N})", 0.6f + 0.2f * i / N);
        }
        File.WriteAllBytes(albedoPath, albedoData);

        // ========== Material Data (uniform roughness=0.4, metallic=0.0) ==========
        EditorUtility.DisplayProgressBar("Generate PBR Data v2", "Material data...", 0.85f);
        string materialPath = dir + "/lcccut_lod2_mat_v2.bytes";
        byte[] materialData = new byte[texW * texH * 4];
        ushort rv = FloatToHalf(0.4f), mv = FloatToHalf(0.0f);
        for (int i = 0; i < N; i++)
        {
            int off = SplatIndexToTextureIndex(i) * 4;
            materialData[off + 0] = (byte)(rv & 0xFF);
            materialData[off + 1] = (byte)(rv >> 8);
            materialData[off + 2] = (byte)(mv & 0xFF);
            materialData[off + 3] = (byte)(mv >> 8);
        }
        File.WriteAllBytes(materialPath, materialData);

        // ========== Import & Assign ==========
        EditorUtility.DisplayProgressBar("Generate PBR Data v2", "Importing...", 0.95f);
        AssetDatabase.Refresh();
        System.Threading.Thread.Sleep(500);

        AssetDatabase.ImportAsset(normalPath, ImportAssetOptions.ForceUpdate);
        AssetDatabase.ImportAsset(albedoPath, ImportAssetOptions.ForceUpdate);
        AssetDatabase.ImportAsset(materialPath, ImportAssetOptions.ForceUpdate);

        TextAsset normT = AssetDatabase.LoadAssetAtPath<TextAsset>(normalPath);
        TextAsset albT = AssetDatabase.LoadAssetAtPath<TextAsset>(albedoPath);
        TextAsset matT = AssetDatabase.LoadAssetAtPath<TextAsset>(materialPath);

        if (normT == null || albT == null || matT == null)
        {
            EditorUtility.ClearProgressBar();
            Debug.LogError("Failed to import PBR assets.");
            return;
        }

        SerializedObject so = new SerializedObject(asset);
        so.FindProperty("m_NormalData").objectReferenceValue = normT;
        so.FindProperty("m_AlbedoData").objectReferenceValue = albT;
        so.FindProperty("m_MaterialData").objectReferenceValue = matT;
        so.ApplyModifiedProperties();
        EditorUtility.SetDirty(asset);
        AssetDatabase.SaveAssets();

        EditorUtility.ClearProgressBar();
        Debug.Log($"[PBR v2] Done! hasPbrData={asset.hasPbrData}");
    }

    // --- Helpers ---
    static int SplatIndexToTextureIndex(int idx)
    {
        uint i = (uint)idx;
        uint2 xy = DecodeMorton2D_16x16(i);
        uint w = GaussianSplatAsset.kTextureWidth / 16u;
        i >>= 8;
        uint x = (i % w) * 16u + xy.x;
        uint y = (i / w) * 16u + xy.y;
        return (int)(y * GaussianSplatAsset.kTextureWidth + x);
    }

    static uint2 DecodeMorton2D_16x16(uint t)
    {
        t = (t & 0xFF) | ((t & 0xFE) << 7);
        t &= 0x5555;
        t = (t ^ (t >> 1)) & 0x3333;
        t = (t ^ (t >> 2)) & 0x0f0f;
        return new uint2(t & 0xF, t >> 8);
    }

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
        if (exp >= 31) return (ushort)(sign | 0x7C00);
        return (ushort)(sign | ((uint)exp << 10) | mant);
    }
}
