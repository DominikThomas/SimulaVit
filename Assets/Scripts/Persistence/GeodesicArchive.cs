using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

// v1 is a little-endian Unity/Mono format. Field order, element layout and array
// sizes are part of the schema. No object graphs, type names or native handles.
internal sealed class GeodesicArchive
{
    internal const string Extension = ".simv.geo.gz";
    private const int Magic = 0x474D5653;
    private const int Version = 1;
    private const int MaxBytes = 768 * 1024 * 1024;
    private readonly MemoryStream data;
    internal bool Reading { get; }
    internal bool Checking { get; }
    internal bool Applying => Reading && !Checking;
    internal int Remaining => (int)(data.Length - data.Position);

    internal GeodesicArchive(MemoryStream data, bool reading, bool checking = false)
    {
        this.data = data;
        Reading = reading;
        Checking = checking;
        Require(BitConverter.IsLittleEndian, "Unsupported snapshot byte order.");
    }

    internal static void Require(bool valid, string message)
    {
        if (!valid) throw new InvalidDataException(message);
    }

    private Span<byte> Take(int size)
    {
        int start = (int)data.Position;
        Require(size >= 0 && size <= MaxBytes - start, "Snapshot exceeds the v1 size limit.");
        if (Reading) Require(size <= Remaining, "Snapshot is incomplete.");
        else data.SetLength(start + size);
        data.Position += size;
        return data.GetBuffer().AsSpan(start, size);
    }

    internal T Value<T>(T value) where T : unmanaged
    {
        Span<byte> bytes = Take(Unity.Collections.LowLevel.Unsafe.UnsafeUtility.SizeOf<T>());
        if (Reading) return MemoryMarshal.Read<T>(bytes);
        MemoryMarshal.Write(bytes, ref value);
        return value;
    }

    internal void Control(ref float value)
    {
        float saved = Value(value);
        Require(float.IsFinite(saved), "Nonfinite simulation setting.");
        if (Applying) value = saved;
    }

    internal void Control<T>(ref T value) where T : unmanaged
    {
        T saved = Value(value);
        if (Applying) value = saved;
    }

    internal void Field<T>(ref T value) where T : unmanaged
    {
        T result = Value(value);
        if (Reading) value = result;
    }

    internal Span<T> Block<T>(Span<T> source, int count) where T : unmanaged
    {
        int size = checked(count * Unity.Collections.LowLevel.Unsafe.UnsafeUtility.SizeOf<T>());
        Require(Value(size) == size && (Checking || source.Length >= count), "Invalid snapshot array length.");
        Span<byte> bytes = Take(size);
        if (Applying || (Checking && !source.IsEmpty)) bytes.CopyTo(MemoryMarshal.AsBytes(source));
        else if (!Reading) MemoryMarshal.AsBytes(source.Slice(0, count)).CopyTo(bytes);
        return MemoryMarshal.Cast<byte, T>(bytes);
    }

    internal void Inventory(double[] source, int count, bool signed = false)
    {
        foreach (double value in Block(source.AsSpan(), count))
            Require(double.IsFinite(value) && (signed || value >= 0), "Invalid environmental inventory.");
    }

    internal void Temperatures(float[] source, int count)
    {
        foreach (float value in Block(source.AsSpan(), count))
            Require(float.IsFinite(value) && value >= 0, "Invalid thermal field.");
    }

    internal T Metadata<T>(T source)
    {
        if (!Reading)
        {
            byte[] json = Encoding.UTF8.GetBytes(JsonUtility.ToJson(source));
            Value(json.Length);
            json.AsSpan().CopyTo(Take(json.Length));
            return source;
        }
        int size = Value(0);
        Require(size > 0 && size <= 1024 * 1024, "Invalid world settings length.");
        return JsonUtility.FromJson<T>(Encoding.UTF8.GetString(Take(size)));
    }

    internal static void Write(string path, MemoryStream body, int subdivision)
    {
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        using var writer = new BinaryWriter(file);
        writer.Write(Magic);
        writer.Write(Version);
        writer.Write(subdivision);
        writer.Write((int)body.Length);
        using var sha = SHA256.Create();
        writer.Write(sha.ComputeHash(body.GetBuffer(), 0, (int)body.Length));
        using (var zip = new GZipStream(file, System.IO.Compression.CompressionLevel.Fastest, true))
            zip.Write(body.GetBuffer(), 0, (int)body.Length);
        file.Flush(true);
    }

    internal static int Header(BinaryReader reader)
    {
        Require(reader.ReadInt32() == Magic, "Invalid geodesic save header.");
        Require(reader.ReadInt32() == Version, "Unsupported geodesic save version. Use a matching game build.");
        int level = reader.ReadInt32();
        Require(level >= 0 && level <= GeodesicGridTopology.MaxSupportedSubdivision, "Invalid planet subdivision.");
        return level;
    }

    internal static MemoryStream Read(string path, out int subdivision)
    {
        using var file = File.OpenRead(path);
        using var reader = new BinaryReader(file);
        subdivision = Header(reader);
        int size = reader.ReadInt32();
        Require(size > 0 && size <= MaxBytes && size <= 1100L * file.Length, "Invalid geodesic save size.");
        byte[] expected = reader.ReadBytes(32);
        // Some Mono GZipStream versions accept a missing trailer. Verify the
        // gzip ISIZE as well as the digest of the complete uncompressed data.
        long compressedStart = file.Position;
        Require(file.Length >= compressedStart + 18, "Truncated geodesic save.");
        file.Position = file.Length - sizeof(int);
        Require(reader.ReadInt32() == size, "Incomplete geodesic save. Try another snapshot.");
        file.Position = compressedStart;
        using var zip = new GZipStream(file, CompressionMode.Decompress);
        using var sha = SHA256.Create();
        var body = new MemoryStream(size);
        body.SetLength(size);
        byte[] bytes = body.GetBuffer();
        for (int offset = 0; offset < size;)
        {
            int read = zip.Read(bytes, offset, size - offset);
            Require(read > 0, "Truncated geodesic save. Try another snapshot.");
            offset += read;
        }
        Require(zip.ReadByte() == -1 && expected.AsSpan().SequenceEqual(sha.ComputeHash(bytes, 0, size)),
            "Geodesic save checksum failed. Try another snapshot.");
        return body;
    }

    // The production streams use Mono's subtractive System.Random. Restore the
    // two indices and 56 words without sampling, including lazily created streams.
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static FieldInfo RandomField(string name) =>
        typeof(System.Random).GetField("_" + name, Private) ?? typeof(System.Random).GetField(name, Private)
        ?? typeof(System.Random).GetField(char.ToUpperInvariant(name[0]) + name.Substring(1), Private)
        ?? throw new NotSupportedException("Unsupported System.Random layout. Use the Windows Mono build.");

    internal void RandomStream(ref System.Random random)
    {
        if (!Value(random != null)) { if (Reading) random = null; return; }
        if (Reading) random = new System.Random(0);
        var first = RandomField("inext");
        var second = RandomField("inextp");
        var seed = RandomField("seedArray");
        int i = Value((int)first.GetValue(random)), j = Value((int)second.GetValue(random));
        int[] words = (int[])seed.GetValue(random);
        Require(words.Length == 56 && (uint)i < 56 && (uint)j < 56, "Invalid Mono random stream.");
        var state = Block(words.AsSpan(), 56);
        foreach (int word in state) Require(word >= 0 && word < int.MaxValue, "Invalid random stream word.");
        if (!Applying) return;
        first.SetValue(random, i);
        second.SetValue(random, j);
    }
}
