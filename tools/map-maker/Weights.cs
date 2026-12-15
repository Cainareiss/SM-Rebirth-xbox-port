using System.Buffers.Binary;
using System.Text.Json;
using static TorchSharp.torch;

namespace MapMaker;

/// <summary>The numbers a model was trained to, read by name from a file of them (safetensors: its header's length, its header, and the numbers).</summary>
internal sealed class Weights : IDisposable
{
    private readonly FileStream _file;
    private readonly JsonDocument _header;
    private readonly long _start;
    private readonly Device _device;

    /// <summary>Opens a file, its numbers to be held on <paramref name="device"/>.</summary>
    public Weights(string path, Device device)
    {
        _file = File.OpenRead(path);
        _device = device;
        byte[] length = new byte[sizeof(long)];
        _file.ReadExactly(length);
        byte[] header = new byte[BinaryPrimitives.ReadInt64LittleEndian(length)];
        _file.ReadExactly(header);
        _header = JsonDocument.Parse(header);
        _start = _file.Position;
        string? format = _header.RootElement.GetProperty("__metadata__").GetProperty("format").GetString();
        if (format != "map-gen-model-export-v27")
            throw new InvalidDataException($"{path} is a model of the format {format}, not the one this was written to.");
    }

    /// <summary>The numbers of a name, as they are kept: whole, halved (bfloat16) or as yes and no.</summary>
    public Tensor this[string name]
    {
        get
        {
            JsonElement entry = _header.RootElement.GetProperty(name);
            long[] shape = [.. entry.GetProperty("shape").EnumerateArray().Select(size => size.GetInt64())];
            JsonElement offsets = entry.GetProperty("data_offsets");
            byte[] bytes = new byte[offsets[1].GetInt64() - offsets[0].GetInt64()];
            _file.Position = _start + offsets[0].GetInt64();
            _file.ReadExactly(bytes);
            string kind = entry.GetProperty("dtype").GetString()!;
            switch (kind)
            {
                case "F32":
                {
                    float[] values = new float[bytes.Length / sizeof(float)];
                    Buffer.BlockCopy(bytes, 0, values, 0, bytes.Length);
                    return tensor(values, shape).to(_device);
                }

                case "BF16":
                {
                    // The upper half of a whole one's bits.
                    float[] values = new float[bytes.Length / sizeof(ushort)];
                    for (int at = 0; at < values.Length; at++)
                        values[at] = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(at * sizeof(ushort))) << 16);
                    return tensor(values, shape).to(ScalarType.BFloat16).to(_device);
                }

                case "BOOL":
                    return tensor(Array.ConvertAll(bytes, value => value != 0), shape).to(_device);

                default:
                    throw new InvalidDataException($"{name} is kept as {kind}.");
            }
        }
    }

    public void Dispose()
    {
        _header.Dispose();
        _file.Dispose();
    }
}
