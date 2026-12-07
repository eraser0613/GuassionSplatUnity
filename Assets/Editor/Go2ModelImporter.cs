using System;
using System.IO;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Imports the baked, static visual only. No animation or physics components.</summary>
[ScriptedImporter(1, "go2mesh")]
public sealed class Go2ModelImporter : ScriptedImporter
{
    public override void OnImportAsset(AssetImportContext context)
    {
        using var reader = new BinaryReader(File.OpenRead(context.assetPath));
        if (new string(reader.ReadChars(4)) != "GO2M") throw new InvalidDataException("Invalid Go2 mesh header");
        int count = reader.ReadInt32(), materialCount = reader.ReadInt32();
        if (count <= 0 || count > 2000000 || materialCount <= 0 || materialCount > 64)
            throw new InvalidDataException("Invalid Go2 mesh dimensions");
        var vertices = new Vector3[count];
        var normals = new Vector3[count];
        for (int i = 0; i < count; i++)
        {
            vertices[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            normals[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        }
        var mesh = new Mesh { name = "Go2 Standing Mesh", indexFormat = IndexFormat.UInt32 };
        mesh.vertices = vertices;
        mesh.normals = normals;
        mesh.subMeshCount = materialCount;
        var materials = new Material[materialCount];
        for (int group = 0; group < materialCount; group++)
        {
            var color = new Color(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            int indexCount = reader.ReadInt32();
            if (indexCount <= 0 || indexCount > 12000000 || indexCount % 3 != 0)
                throw new InvalidDataException("Invalid Go2 triangle count");
            var indices = new int[indexCount];
            for (int i = 0; i < indexCount; i++) indices[i] = reader.ReadInt32();
            mesh.SetTriangles(indices, group, false);
            var material = new Material(Shader.Find("Standard")) { name = "Go2 Material " + group, color = color };
            material.SetFloat("_Glossiness", color.maxColorComponent < 0.1f ? 0.3f : 0.42f);
            material.SetFloat("_Metallic", 0.12f);
            materials[group] = material;
            context.AddObjectToAsset("material" + group, material);
        }
        mesh.RecalculateBounds();
        var visual = new GameObject("Go2 Static Visual");
        visual.AddComponent<MeshFilter>().sharedMesh = mesh;
        visual.AddComponent<MeshRenderer>().sharedMaterials = materials;
        context.AddObjectToAsset("mesh", mesh);
        context.AddObjectToAsset("visual", visual);
        context.SetMainObject(visual);
    }
}
