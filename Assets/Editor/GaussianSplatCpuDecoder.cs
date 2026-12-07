#if UNITY_EDITOR
using System;
using GaussianSplatting.Runtime;
using Unity.Mathematics;
using UnityEngine;

internal sealed class GaussianSplatCpuDecoder
{
    readonly GaussianSplatAsset asset;
    readonly byte[] positionData;
    readonly byte[] otherData;
    readonly byte[] colorData;
    readonly byte[] chunkData;
    readonly int positionStride;
    readonly int otherStride;
    readonly int colorStride;

    int cachedChunkIndex = -1;
    ChunkBounds cachedChunk;

    public int Count => asset.splatCount;

    public GaussianSplatCpuDecoder(GaussianSplatAsset sourceAsset)
    {
        asset = sourceAsset != null ? sourceAsset : throw new ArgumentNullException(nameof(sourceAsset));
        if (asset.posData == null || asset.otherData == null || asset.colorData == null)
            throw new InvalidOperationException("Gaussian asset is missing position, scale, or color data.");
        if (asset.colorFormat == GaussianSplatAsset.ColorFormat.BC7)
            throw new NotSupportedException("BC7 Gaussian color data cannot be decoded by the collision generator. Reimport using Norm8x4, Float16x4, or Float32x4.");

        positionData = asset.posData.bytes;
        otherData = asset.otherData.bytes;
        colorData = asset.colorData.bytes;
        chunkData = asset.chunkData != null ? asset.chunkData.bytes : null;
        positionStride = GaussianSplatAsset.GetVectorSize(asset.posFormat);
        otherStride = GaussianSplatAsset.GetOtherSizeNoSHIndex(asset.scaleFormat) +
                      (asset.shFormat > GaussianSplatAsset.SHFormat.Norm6 ? 2 : 0);
        colorStride = GaussianSplatAsset.GetColorSize(asset.colorFormat);

        ValidateLength(positionData, (long)Count * positionStride, "position");
        ValidateLength(otherData, (long)Count * otherStride, "other");
        ValidateLength(colorData, GaussianSplatAsset.CalcColorDataSize(Count, asset.colorFormat), "color");
        if (chunkData != null)
            ValidateLength(chunkData, GaussianSplatAsset.CalcChunkDataSize(Count), "chunk");
    }

    public void Decode(int index, out Vector3 position, out Vector3 scale, out Quaternion rotation, out float opacity)
    {
        if ((uint)index >= (uint)Count)
            throw new ArgumentOutOfRangeException(nameof(index));

        position = ReadVector(positionData, index * positionStride, asset.posFormat);

        int otherOffset = index * otherStride;
        rotation = DecodeRotation(ReadUInt32(otherData, otherOffset));
        scale = ReadVector(otherData, otherOffset + 4, asset.scaleFormat);
        opacity = ReadOpacity(index);

        if (chunkData == null)
            return;

        ChunkBounds chunk = GetChunk(index / GaussianSplatAsset.kChunkSize);
        position = new Vector3(
            Mathf.Lerp(chunk.positionMin.x, chunk.positionMax.x, position.x),
            Mathf.Lerp(chunk.positionMin.y, chunk.positionMax.y, position.y),
            Mathf.Lerp(chunk.positionMin.z, chunk.positionMax.z, position.z));

        scale = new Vector3(
            Mathf.Lerp(chunk.scaleMin.x, chunk.scaleMax.x, scale.x),
            Mathf.Lerp(chunk.scaleMin.y, chunk.scaleMax.y, scale.y),
            Mathf.Lerp(chunk.scaleMin.z, chunk.scaleMax.z, scale.z));
        scale = new Vector3(Pow8(scale.x), Pow8(scale.y), Pow8(scale.z));

        opacity = Mathf.Lerp(chunk.opacityMin, chunk.opacityMax, opacity);
        opacity = GaussianUtils.InvSquareCentered01(opacity);
    }

    float ReadOpacity(int splatIndex)
    {
        int textureIndex = SplatIndexToTextureIndex((uint)splatIndex);
        int offset = textureIndex * colorStride;
        return asset.colorFormat switch
        {
            GaussianSplatAsset.ColorFormat.Float32x4 => BitConverter.ToSingle(colorData, offset + 12),
            GaussianSplatAsset.ColorFormat.Float16x4 => math.f16tof32(ReadUInt16(colorData, offset + 6)),
            GaussianSplatAsset.ColorFormat.Norm8x4 => colorData[offset + 3] / 255f,
            _ => throw new NotSupportedException($"Unsupported Gaussian color format: {asset.colorFormat}")
        };
    }

    ChunkBounds GetChunk(int chunkIndex)
    {
        if (cachedChunkIndex == chunkIndex)
            return cachedChunk;

        int offset = chunkIndex * 64;
        cachedChunk = new ChunkBounds
        {
            opacityMin = ReadHalfFromPackedUInt(chunkData, offset + 12, false),
            opacityMax = ReadHalfFromPackedUInt(chunkData, offset + 12, true),
            positionMin = new Vector3(
                BitConverter.ToSingle(chunkData, offset + 16),
                BitConverter.ToSingle(chunkData, offset + 24),
                BitConverter.ToSingle(chunkData, offset + 32)),
            positionMax = new Vector3(
                BitConverter.ToSingle(chunkData, offset + 20),
                BitConverter.ToSingle(chunkData, offset + 28),
                BitConverter.ToSingle(chunkData, offset + 36)),
            scaleMin = new Vector3(
                ReadHalfFromPackedUInt(chunkData, offset + 40, false),
                ReadHalfFromPackedUInt(chunkData, offset + 44, false),
                ReadHalfFromPackedUInt(chunkData, offset + 48, false)),
            scaleMax = new Vector3(
                ReadHalfFromPackedUInt(chunkData, offset + 40, true),
                ReadHalfFromPackedUInt(chunkData, offset + 44, true),
                ReadHalfFromPackedUInt(chunkData, offset + 48, true))
        };
        cachedChunkIndex = chunkIndex;
        return cachedChunk;
    }

    static Vector3 ReadVector(byte[] data, int offset, GaussianSplatAsset.VectorFormat format)
    {
        switch (format)
        {
            case GaussianSplatAsset.VectorFormat.Float32:
                return new Vector3(
                    BitConverter.ToSingle(data, offset),
                    BitConverter.ToSingle(data, offset + 4),
                    BitConverter.ToSingle(data, offset + 8));
            case GaussianSplatAsset.VectorFormat.Norm16:
                return new Vector3(
                    ReadUInt16(data, offset) / 65535f,
                    ReadUInt16(data, offset + 2) / 65535f,
                    ReadUInt16(data, offset + 4) / 65535f);
            case GaussianSplatAsset.VectorFormat.Norm11:
            {
                uint packed = ReadUInt32(data, offset);
                return new Vector3(
                    (packed & 2047) / 2047f,
                    ((packed >> 11) & 1023) / 1023f,
                    ((packed >> 21) & 2047) / 2047f);
            }
            case GaussianSplatAsset.VectorFormat.Norm6:
            {
                uint packed = ReadUInt16(data, offset);
                return new Vector3(
                    (packed & 63) / 63f,
                    ((packed >> 6) & 31) / 31f,
                    ((packed >> 11) & 31) / 31f);
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(format), format, null);
        }
    }

    static Quaternion DecodeRotation(uint packed)
    {
        float x = (packed & 1023) / 1023f * Mathf.Sqrt(2f) - 1f / Mathf.Sqrt(2f);
        float y = ((packed >> 10) & 1023) / 1023f * Mathf.Sqrt(2f) - 1f / Mathf.Sqrt(2f);
        float z = ((packed >> 20) & 1023) / 1023f * Mathf.Sqrt(2f) - 1f / Mathf.Sqrt(2f);
        int largestIndex = Mathf.RoundToInt(((packed >> 30) & 3) / 3f * 3f);
        float largest = Mathf.Sqrt(Mathf.Max(0f, 1f - x * x - y * y - z * z));

        return largestIndex switch
        {
            0 => new Quaternion(largest, x, y, z),
            1 => new Quaternion(x, largest, y, z),
            2 => new Quaternion(x, y, largest, z),
            _ => new Quaternion(x, y, z, largest)
        };
    }

    static int SplatIndexToTextureIndex(uint index)
    {
        uint2 xy = GaussianUtils.DecodeMorton2D_16x16(index);
        uint tileWidth = GaussianSplatAsset.kTextureWidth / 16;
        index >>= 8;
        uint x = (index % tileWidth) * 16 + xy.x;
        uint y = (index / tileWidth) * 16 + xy.y;
        return (int)(y * GaussianSplatAsset.kTextureWidth + x);
    }

    static float ReadHalfFromPackedUInt(byte[] data, int offset, bool upper)
    {
        uint packed = ReadUInt32(data, offset);
        return math.f16tof32(upper ? packed >> 16 : packed & 0xffff);
    }

    static ushort ReadUInt16(byte[] data, int offset)
    {
        return (ushort)(data[offset] | data[offset + 1] << 8);
    }

    static uint ReadUInt32(byte[] data, int offset)
    {
        return (uint)(data[offset] |
                      data[offset + 1] << 8 |
                      data[offset + 2] << 16 |
                      data[offset + 3] << 24);
    }

    static float Pow8(float value)
    {
        float squared = value * value;
        float fourth = squared * squared;
        return fourth * fourth;
    }

    static void ValidateLength(byte[] data, long expectedLength, string label)
    {
        if (data == null || data.LongLength < expectedLength)
            throw new InvalidOperationException($"Gaussian {label} data is truncated. Expected at least {expectedLength} bytes.");
    }

    struct ChunkBounds
    {
        public Vector3 positionMin;
        public Vector3 positionMax;
        public Vector3 scaleMin;
        public Vector3 scaleMax;
        public float opacityMin;
        public float opacityMax;
    }
}
#endif
