using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;

internal static class GeodesicAuthorityDigest
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    // Both storage kinds participate in replay. Reflection and boxing are diagnostic-only.
    internal static readonly FieldInfo[] PackedArrays = typeof(ReplicatorPopulationState).GetFields(Fields)
        .Where(f => (f.FieldType.IsArray || (f.FieldType.IsGenericType &&
            f.FieldType.GetGenericTypeDefinition() == typeof(Unity.Collections.NativeArray<>)))
            && f.Name != "nativeVisualGrowth" && f.Name != "nativeColor"
            && f.Name != "PrecisePassiveWanderDeadline" && f.Name != "PrecisePassiveVerticalDeadline")
        .OrderBy(f => f.Name, StringComparer.Ordinal).ToArray();

    internal static System.Collections.IEnumerable LiveValues(FieldInfo field, ReplicatorPopulationState state)
    {
        if (state.Count == 0) yield break;
        int remaining = state.Count;
        foreach (object value in (System.Collections.IEnumerable)field.GetValue(state))
        {
            yield return value;
            if (--remaining == 0) yield break;
        }
    }

    private static readonly FieldInfo[] RandomStreams = typeof(GeodesicBiologyRuntime).GetFields(Fields)
        .Where(f => f.FieldType == typeof(System.Random)).OrderBy(f => f.Name, StringComparer.Ordinal).ToArray();

    private static readonly Dictionary<Type, FieldInfo[]> SnapshotFields = new();

    internal static string Compute(ReplicatorPopulationState packed, List<Replicator> agents,
        GeodesicBiologyRuntime biology, GeodesicOceanResourceField resource, GeodesicSurfaceTemperatureField thermal,
        GeodesicOceanTemperatureField ocean, GeodesicAtmosphereField atmosphere, PlanetGenerator planet, bool includeRequests)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(packed.Count);
        foreach (var agent in agents) writer.Write(agent.DiagnosticId);
        foreach (var field in PackedArrays)
        {
            foreach (object value in LiveValues(field, packed)) WriteValue(writer, value);
        }
        HashFields(writer, biology, "births", "deaths", "fermentationAllowed", "passiveMovementTime", "passiveKinematicsAccumulator", "reactionAccumulator");
        if (packed.PrecisePassiveWanderDeadline != null)
        {
            writer.Write(Read<double>(biology, "precisePassiveMovementTime"));
            for (int i = 0; i < packed.Count; i++)
            {
                writer.Write(packed.PrecisePassiveWanderDeadline[i]);
                writer.Write(packed.PrecisePassiveVerticalDeadline[i]);
            }
        }
        if (includeRequests)
        {
            HashFields(writer, biology, "requests", "lightByNode", "oxygenByNode", "temperatureByNode");
            foreach (var field in RandomStreams) WriteValue(writer, field.GetValue(biology));
        }
        HashFields(writer, resource, "concentrationsByResourceThenNode");
        HashFields(writer, thermal, "surfaceTemperatureKelvinByCell", "targetTemperatureKelvinByCell");
        HashFields(writer, ocean, "subsurfaceTemperatureKelvinByNode");
        HashFields(writer, atmosphere, "inventory", "cumulativeNetTransferToOcean");
        HashFields(writer, resource.SuspendedMinerals, "inventories", "produced", "deposited", "downward");
        HashFields(writer, planet.GetComponent<GeodesicOceanSedimentField>(), "elementalSulfurS0ByCell", "oxidizedIronFe3ByCell", "ironSulphideFeSByCell");
        writer.Flush();
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(stream.GetBuffer(), 0, (int)stream.Length)).Replace("-", "");
    }

    private static void HashFields(BinaryWriter writer, object instance, params string[] names)
    {
        foreach (string name in names) WriteValue(writer, Read<object>(instance, name));
    }

    internal static void WriteValue(BinaryWriter writer, object value)
    {
        switch (value)
        {
            case null: writer.Write(-1); return;
            case double number: writer.Write(number); return;
            case float number: writer.Write(number); return;
            case int number: writer.Write(number); return;
            case uint number: writer.Write(number); return;
            case long number: writer.Write(number); return;
            case ulong number: writer.Write(number); return;
            case byte number: writer.Write(number); return;
            case bool flag: writer.Write(flag); return;
            case Enum kind: writer.Write(Convert.ToInt32(kind)); return;
            case double[] values:
                writer.Write(values.Length);
                foreach (double number in values) writer.Write(number);
                return;
            case float[] values:
                writer.Write(values.Length);
                foreach (float number in values) writer.Write(number);
                return;
            case int[] values:
                writer.Write(values.Length);
                foreach (int number in values) writer.Write(number);
                return;
            case Array array:
                writer.Write(array.Length);
                foreach (var item in array) WriteValue(writer, item);
                return;
        }
        Type type = value.GetType();
        if (!type.IsValueType && type != typeof(System.Random)) throw new InvalidOperationException(type.FullName);
        if (type == typeof(System.Random)) writer.Write(1);
        if (!SnapshotFields.TryGetValue(type, out FieldInfo[] fields))
        {
            fields = type.GetFields(Fields).OrderBy(f => f.Name, StringComparer.Ordinal).ToArray();
            SnapshotFields.Add(type, fields);
        }
        foreach (var field in fields) WriteValue(writer, field.GetValue(value));
    }

    private static T Read<T>(object instance, string name) =>
        (T)instance.GetType().GetField(name, Fields).GetValue(instance);
}
